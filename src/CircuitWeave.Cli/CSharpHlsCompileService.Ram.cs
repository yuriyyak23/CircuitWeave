using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    internal const string RamPortLineageSchema = "circuitweave.ram-structural-exploration/v4";
    internal const string RamSearchPrefixSchema = "circuitweave.ram-structural-prefix/v1";

    private static CSharpHlsCompileResponse InterruptedRamSearch(RamSynthesisResult result, RamArchitectureIntent intent)
    {
        var identity = result.InterruptedIdentity ?? throw new InvalidDataException("Missing interrupted RAM identity.");
        var requested = intent.Selections();
        bool cancelled = result.Status == RamSynthesisStatus.Cancelled;
        if ((!cancelled && result.Status != RamSynthesisStatus.SearchExhausted) ||
            result.Reason != (cancelled ? "callerCancelled" : "timeBudgetExceeded") ||
            result.CompletedSelectionCount is not int completed || completed < 0 || completed > requested.Length ||
            result.InterruptedPrefix.IsDefault || result.InterruptedPrefix.Length > completed ||
            identity.ParentIntentSha256 != intent.IntentSha256())
            throw new InvalidDataException("Interrupted RAM search differs from the admitted intent.");
        int previous = -1;
        foreach (var row in result.InterruptedPrefix)
        {
            int index = requested.IndexOf(row.Selection);
            if (index <= previous || index >= completed || row.BirSha256 != identity.BirSha256 ||
                row.BirCheckpointSha256 != identity.BirCheckpointSha256 || row.Candidate is not null || row.RtlSha256 is not null)
                throw new InvalidDataException("Interrupted RAM search contains a foreign or incomplete checkpoint.");
            previous = index;
        }
        var payload = JsonSerializer.Serialize(new
        {
            schema = RamSearchPrefixSchema, status = result.Status.ToString(), reasonCode = result.Reason,
            identity.RequestSha256, identity.SnapshotSha256, identity.BirCheckpointSha256,
            identity.BirSha256, identity.ParentIntentSha256, requestedSelections = requested,
            completedSelectionCount = completed,
            rows = result.InterruptedPrefix.Select(row => new
            {
                row.Selection, row.ArchitectureCheckpointSha256, row.HwirCheckpointSha256, row.HwirSha256,
                scheduleSha256 = (string?)null, rtlSha256 = (string?)null
            }),
            publication = "NotRun", verification = "NotRun"
        }, JsonSerializerOptions.Web);
        if (Encoding.UTF8.GetByteCount(payload) > RamArchitectureIntent.MaximumReportBytes - Encoding.UTF8.GetByteCount(Environment.NewLine))
            throw new InvalidDataException("Interrupted RAM prefix exceeds the report budget.");
        return new(cancelled ? CompilerOutcome.Cancelled : CompilerOutcome.Refused, payload);
    }

    private CSharpHlsCompileResponse StructuralReport(RamExplorationReport report, RamArchitectureIntent intent,
        MemoryStageMetrics? compiler, CompilerStageStoreMetrics store, bool includePortLineage)
    {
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
        var buffer = new byte[RamArchitectureIntent.MaximumReportBytes - Encoding.UTF8.GetByteCount(Environment.NewLine)];
        using var stream = new MemoryStream(buffer, writable: true);
        try
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            if (includePortLineage)
                JsonSerializer.Serialize(stream, new
                {
                    schema = RamPortLineageSchema,
                    parentIntentSha256,
                    report = envelope,
                    mappings = report.BuildPortLineage(_token)
                }, options);
            else
                JsonSerializer.Serialize(stream, envelope, options);
        }
        catch (NotSupportedException ex)
        {
            throw new InvalidDataException("Could not encode the bounded structural RAM report.", ex);
        }
        _token.ThrowIfCancellationRequested();
        return new(report.Variants.IsEmpty ? CompilerOutcome.Refused : CompilerOutcome.CandidateOnly,
            Encoding.UTF8.GetString(buffer, 0, checked((int)stream.Position)));
    }
}
