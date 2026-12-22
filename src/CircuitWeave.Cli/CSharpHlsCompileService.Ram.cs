using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Frontend;
using CircuitWeave.Orchestration;
using System.Collections.Immutable;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    internal const string RamPortLineageSchema = "circuitweave.ram-structural-exploration/v4";
    internal const string RamComparisonSchema = "circuitweave.ram-structural-exploration/v5";
    internal const string RamFoldedSearchSchema = "circuitweave.ram-folded-search/v1";
    internal const string RamFoldedSearchSchemaV2 = "circuitweave.ram-folded-search/v2";
    internal const string RamSearchPrefixSchema = "circuitweave.ram-structural-prefix/v1";
    internal const string RamSearchPrefixSchemaV2 = "circuitweave.ram-structural-prefix/v2";

    private async Task<CSharpHlsCompileResponse> FoldedPrefixReportAsync(HardwareCompiler compiler,
        HardwareMemoryBirRequest input, CompilerStageStore store, RamArchitectureIntent intent,
        string birCheckpoint, TimeSpan budget, string? stopFile)
    {
        using CancellationTokenSource searchStop = CancellationTokenSource.CreateLinkedTokenSource(_token);
        using CancellationTokenSource monitorStop = new CancellationTokenSource();
        bool StopRequested() => stopFile is not null && File.Exists(stopFile);
        async Task WatchStopFileAsync()
        {
            if (stopFile is null) return;
            try
            {
                while (!monitorStop.IsCancellationRequested)
                {
                    if (StopRequested())
                    {
                        searchStop.Cancel();
                        return;
                    }
                    await Task.Delay(TimeSpan.FromMilliseconds(50), monitorStop.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (monitorStop.IsCancellationRequested) { }
        }
        Task monitor = WatchStopFileAsync();
        try
        {
            CancellationToken searchToken = searchStop.Token;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            RamSynthesisResult result = await compiler.SynthesizeRamAsync(input, store, intent, birCheckpoint, budget, searchToken).ConfigureAwait(false);
            if (result.Report is not { } baseline)
            {
                if (result.InterruptedIdentity is not null)
                    return InterruptedRamSearch(result, intent, includeScheduleIdentity: true);
                if (result.Status == RamSynthesisStatus.Cancelled)
                    return new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
                    { status = "Cancelled", publication = "NotRun", verification = "NotRun" }), true);
                if (result.Status == RamSynthesisStatus.SearchExhausted)
                    return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                    { status = "SearchExhausted", reasonCode = "timeBudgetExceeded", publication = "NotRun" }), true);
                throw new InvalidDataException("Missing admitted RAM search result.");
            }

            TimeSpan remaining = budget - System.Diagnostics.Stopwatch.GetElapsedTime(start);
            RamFoldedSearchProgress progress = remaining <= TimeSpan.Zero || baseline.Variants.IsEmpty
                ? new RamFoldedSearchProgress([], baseline.Variants.IsEmpty)
                : await compiler.ExploreFoldedRamAlternativesWithPrefixAsync(input, store, baseline, remaining, searchToken).ConfigureAwait(false);
            if (progress.Rows.Length > baseline.Variants.Length ||
                progress.IsComplete && progress.Rows.Length != baseline.Variants.Length)
                throw new InvalidDataException("Folded search completion differs from the admitted baseline.");
            for (int i = 0; i < progress.Rows.Length; i++)
            {
                RamFoldedSearchRow row = progress.Rows[i];
                RamVariantCheckpoint parent = baseline.Variants[i];
                if (row.Selection != parent.Selection ||
                    row.ParentArchitectureCheckpointSha256 != parent.ArchitectureCheckpointSha256 ||
                    row.ParentHwirCheckpointSha256 != parent.HwirCheckpointSha256 ||
                    row.ParentHwirSha256 != parent.HwirSha256)
                    throw new InvalidDataException("Folded search prefix differs from the admitted baseline order or lineage.");
            }
            bool fullyCompleted = progress.IsComplete;
            bool WasCancelled() => _token.IsCancellationRequested ||
                (!fullyCompleted && (progress.Cancelled || searchToken.IsCancellationRequested || StopRequested()));
            CSharpHlsCompileResponse Encode(bool cancelled) => StructuralReport(baseline, intent, compiler.MemoryMetrics,
                store.Metrics, includePortLineage: true, includeComparison: true, foldedAlternatives: progress.Rows,
                foldedComplete: fullyCompleted && !cancelled, foldedCancelled: cancelled,
                effectiveToken: fullyCompleted ? _token : searchToken);
            try
            {
                bool cancelled = WasCancelled();
                CSharpHlsCompileResponse response = Encode(cancelled);
                return !cancelled && WasCancelled() ? Encode(cancelled: true) : response;
            }
            catch (OperationCanceledException) when (searchToken.IsCancellationRequested)
            { return Encode(cancelled: true); }
        }
        finally
        {
            monitorStop.Cancel();
            await monitor.ConfigureAwait(false);
        }
    }

    private static CSharpHlsCompileResponse InterruptedRamSearch(RamSynthesisResult result, RamArchitectureIntent intent,
        bool includeScheduleIdentity)
    {
        RamInterruptedSearchIdentity identity = result.InterruptedIdentity ?? throw new InvalidDataException("Missing interrupted RAM identity.");
        ImmutableArray<string> requested = intent.Selections();
        bool cancelled = result.Status == RamSynthesisStatus.Cancelled;
        if ((!cancelled && result.Status != RamSynthesisStatus.SearchExhausted) ||
            result.Reason != (cancelled ? "callerCancelled" : "timeBudgetExceeded") ||
            result.CompletedSelectionCount is not int completed || completed < 0 || completed > requested.Length ||
            result.InterruptedPrefix.IsDefault || result.InterruptedPrefix.Length > completed ||
            identity.ParentIntentSha256 != intent.IntentSha256())
            throw new InvalidDataException("Interrupted RAM search differs from the admitted intent.");
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        if (!Pin(identity.RequestSha256) || !Pin(identity.SnapshotSha256) ||
            !Pin(identity.BirCheckpointSha256) || !Pin(identity.BirSha256))
            throw new InvalidDataException("Interrupted RAM search has invalid input pins.");
        int previous = -1;
        foreach (RamVariantCheckpoint row in result.InterruptedPrefix)
        {
            int index = requested.IndexOf(row.Selection);
            bool scheduleRequired = includeScheduleIdentity && RamStagedPolicy.Parse(row.Selection)?.Ports is not null;
            if (!Pin(row.ArchitectureCheckpointSha256) || !Pin(row.HwirCheckpointSha256) || !Pin(row.HwirSha256) ||
                row.ArchitectureCheckpointSha256 == row.HwirCheckpointSha256 ||
                (includeScheduleIdentity && (scheduleRequired ? !Pin(row.ScheduleSha256) : row.ScheduleSha256 is not null)) ||
                index <= previous || index >= completed || row.BirSha256 != identity.BirSha256 ||
                row.BirCheckpointSha256 != identity.BirCheckpointSha256 || row.Candidate is not null || row.RtlSha256 is not null)
                throw new InvalidDataException("Interrupted RAM search contains a foreign or incomplete checkpoint.");
            previous = index;
        }
        string payload = JsonSerializer.Serialize(new
        {
            schema = includeScheduleIdentity ? RamSearchPrefixSchemaV2 : RamSearchPrefixSchema,
            status = result.Status.ToString(), reasonCode = result.Reason,
            identity.RequestSha256, identity.SnapshotSha256, identity.BirCheckpointSha256,
            identity.BirSha256, identity.ParentIntentSha256, requestedSelections = requested,
            completedSelectionCount = completed,
            rows = result.InterruptedPrefix.Select(row => new
            {
                row.Selection, row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256, row.HwirSha256,
                scheduleSha256 = includeScheduleIdentity ? row.ScheduleSha256 : null, rtlSha256 = (string?)null
            }),
            publication = "NotRun", verification = "NotRun"
        }, JsonSerializerOptions.Web);
        if (Encoding.UTF8.GetByteCount(payload) > RamArchitectureIntent.MaximumReportBytes - Encoding.UTF8.GetByteCount(Environment.NewLine))
            throw new InvalidDataException("Interrupted RAM prefix exceeds the report budget.");
        return new(cancelled ? CompilerOutcome.Cancelled : CompilerOutcome.Refused, payload);
    }

    private CSharpHlsCompileResponse StructuralReport(RamExplorationReport report, RamArchitectureIntent intent,
        MemoryStageMetrics? compiler, CompilerStageStoreMetrics store, bool includePortLineage, bool includeComparison,
        System.Collections.Immutable.ImmutableArray<RamFoldedSearchRow>? foldedAlternatives = null, bool? foldedComplete = null,
        bool foldedCancelled = false, CancellationToken? effectiveToken = null)
    {
        // A cancelled v2 result encodes the frozen baseline and verified prefix only.
        CancellationToken encodeToken = foldedCancelled ? CancellationToken.None : effectiveToken ?? _token;
        string parentIntentSha256 = intent.IntentSha256();
        if (report.ParentIntentSha256 != parentIntentSha256)
            throw new InvalidDataException("RAM structural report differs from the requested search constraints.");
        var envelope = new
        {
            report.Schema, report.Status, report.Outcome.ReasonCodes,
            report.RequestSha256, report.SnapshotSha256, report.BirCheckpointSha256, report.BirSha256,
            report.RequestedSelections, report.Budget, intent.ExecutionModel, intent.TimingUnit,
            intent.MaximumEnabledEdges, intent.MaximumInitiationInterval,
            report.Loop, report.Banks, report.Fields, report.Variants, report.StructuralRows,
            report.Pareto, report.Objectives,
            rejected = report.Infeasible.Select(row => new
            {
                row.Selection, row.Reason, reasonCode = row.SearchReason, row.Required,
                row.Available, row.IsLowerBound, row.Timing, row.AtomicWriteDemand
            }),
            report.EvidenceScope, report.BudgetScope, report.Verification, report.Publication,
            targetMeasurements = "NotRun", compiler, store
        };
        // Keep the complete record (including WriteLine) within the negotiated limit.
        byte[] buffer = new byte[RamArchitectureIntent.MaximumReportBytes - Encoding.UTF8.GetByteCount(Environment.NewLine)];
        using MemoryStream stream = new MemoryStream(buffer, writable: true);
        try
        {
            JsonSerializerOptions options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            if (includeComparison)
            {
                var rows = report.Variants.Select(variant =>
                {
                    encodeToken.ThrowIfCancellationRequested();
                    RamStructuralRow row = report.StructuralRows.Single(r => r.Selection == variant.Selection);
                    if (variant.BirSha256 != report.BirSha256 || variant.BirCheckpointSha256 != report.BirCheckpointSha256 ||
                        row.Allocation is not { } allocation || allocation.BirSha256 != report.BirSha256 ||
                        (allocation.Opcode ?? "dedicated") != variant.Selection || !allocation.MatchesLoop(report.Loop))
                        throw new InvalidDataException("RAM comparison differs from the admitted selection.");
                    string? scheduleSha256 = allocation.MemorySchedule is { } schedule
                        ? Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(schedule, JsonSerializerOptions.Web)))
                        : null;
                    return new
                    {
                        selection = variant.Selection, variant.ArchitectureCheckpointSha256,
                        variant.HwirCheckpointSha256, variant.HwirSha256, scheduleSha256, variant.RtlSha256
                    };
                }).ToArray();
                var comparison = new
                {
                    schema = RamComparisonSchema,
                    lineage = new { schema = RamPortLineageSchema, parentIntentSha256, report = envelope,
                        mappings = report.BuildPortLineage(encodeToken) },
                    rows
                };
                if (foldedAlternatives is { } alternatives)
                {
                    var foldedRows = alternatives.Select(row => new
                        {
                            row.Selection, row.ParentHwirCheckpointSha256, row.ParentHwirSha256,
                            row.ParentArchitectureCheckpointSha256, disposition = row.Disposition.ToString(),
                            scheduleRefusal = row.ScheduleRefusal is { } refusal ? new
                            {
                                outcome = refusal.Outcome.ToString(), refusal.InitiationInterval,
                                refusal.ResourceMinimumII, refusal.RecurrenceMinimumII
                            } : null,
                            row.CertificateSha256, row.LoweredHwirSha256, row.MappingSha256,
                            row.CertifiedInitiationInterval, row.ParentInitiationInterval
                        });
                    if (foldedComplete is bool complete)
                        JsonSerializer.Serialize(stream, new
                        {
                            schema = RamFoldedSearchSchemaV2, baseline = comparison, alternatives = foldedRows,
                            status = foldedCancelled ? "Cancelled" : complete ? "Completed" : "SearchExhausted",
                            completedCount = alternatives.Length, totalCount = report.Variants.Length,
                            publication = "NotRun", verification = "NotRun"
                        }, options);
                    else
                        JsonSerializer.Serialize(stream, new
                        {
                            schema = RamFoldedSearchSchema, baseline = comparison, alternatives = foldedRows,
                            publication = "NotRun", verification = "NotRun"
                        }, options);
                }
                else
                    JsonSerializer.Serialize(stream, comparison, options);
            }
            else if (includePortLineage)
                JsonSerializer.Serialize(stream, new
                {
                    schema = RamPortLineageSchema,
                    parentIntentSha256,
                    report = envelope,
                    mappings = report.BuildPortLineage(encodeToken)
                }, options);
            else
                JsonSerializer.Serialize(stream, envelope, options);
        }
        catch (NotSupportedException ex)
        {
            throw new InvalidDataException("Could not encode the bounded structural RAM report.", ex);
        }
        encodeToken.ThrowIfCancellationRequested();
        return new(foldedCancelled ? CompilerOutcome.Cancelled :
            report.Variants.IsEmpty || foldedComplete == false ? CompilerOutcome.Refused : CompilerOutcome.CandidateOnly,
            Encoding.UTF8.GetString(buffer, 0, checked((int)stream.Position)));
    }
}
