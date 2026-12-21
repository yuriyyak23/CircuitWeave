using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    internal static string ArchitectureCapabilities() => JsonSerializer.Serialize(new
    {
        schema = "circuitweave.architecture-capabilities/v1",
        maximumBytes = RamArchitectureIntent.MaximumReportBytes,
        publication = "NotRun", verification = "NotRun", targetMeasurements = "NotRun",
        policy = "NotEstablished", timingUnit = "enabledEdges",
        ranked = new
        {
            resultFormat = "ram-ranked-v1", schema = "circuitweave.ram-ranked/v1",
            architecture = "ram-variants", stopAfter = "rtl", clockedRtl = "CandidateOnly",
            resume = "Bir", exactReplay = "Hwir", executionModel = "TransactionFsm",
            maximumSearchSeconds = RamArchitectureIntent.MaximumSeconds,
            priorities = "--ram-priorities", separator = ",", direction = "Minimize",
            objectives = RamStructuralComparison.Objectives, selection = "boundedParetoLexicographic",
            searchContract = "circuitweave.ram-structural-capabilities/v3",
            maximumBankElements = RamAllocationPlan.MaximumPublishedBankElements
        },
        temporal = new
        {
            resultFormat = "temporal-structural-v1", schema = "circuitweave.temporal-structural/v1",
            architecture = "temporal", stopAfter = "hwir", schedule = "interfaceOnly",
            bound = "--temporal-max-edges", minimum = 4, maximum = 18,
            opcodes = HardwareVariantCompiler.TemporalOpcodes,
            order = "enabledEdgesThenOpcode", roots = 1, checkpoint = "Unsupported"
        }
    }, JsonSerializerOptions.Web);

    private async Task<CSharpHlsCompileResponse> RankedAsync(HardwareCompiler domain,
        HardwareMemoryBirRequest memory, CompilerStageStore store, RamArchitectureIntent intent,
        string birCheckpointSha256, string order, string requestSha256, string snapshotSha256,
        string producerImageSha256, string producerSourceSnapshotSha256)
    {
        ImmutableArray<string> priorities = [.. order.Split(',')];
        (RamSynthesisResult? search, RamVariantCheckpoint? selected, CompilationResult<ClockedCompilationOutcome>? compilation) = await domain.CompileRankedRamAsync(memory, store, intent,
            priorities, birCheckpointSha256, _token).ConfigureAwait(false);
        _token.ThrowIfCancellationRequested();
        RamExplorationReport? report = search.Report;
        if (report is not null && (report.BirCheckpointSha256 != birCheckpointSha256 ||
            report.RequestSha256 != requestSha256 || report.SnapshotSha256 != snapshotSha256))
            throw new InvalidDataException("Ranked exploration differs from the requested BIR.");
        CompilationResult<ClockedCompilationOutcome>? result = compilation ?? search.BackendFailure?.Failure;
        CompilerOutcome outcome = result?.Outcome ?? CompilerOutcome.Refused;
        if (result is not null && (result.RequestSha256 != requestSha256 || result.SnapshotSha256 != snapshotSha256))
            throw new InvalidDataException("Ranked result identity mismatch.");
        return SearchResponse(outcome, new
        {
            schema = "circuitweave.ram-ranked/v1", status = outcome.ToString(),
            searchStatus = search.Status.ToString(), search.Reason, requestSha256, snapshotSha256,
            producerImageSha256, producerSourceSnapshotSha256, birCheckpointSha256,
            priorities, intent.Objectives, intent.MaximumEnabledEdges, intent.MaximumInitiationInterval,
            intent.OperatorBudget, intent.ExecutionModel, intent.TimingUnit,
            birSha256 = report?.BirSha256, banks = report?.Banks, loop = report?.Loop,
            requestedSelections = report?.RequestedSelections, structuralRows = report?.StructuralRows,
            rejected = report?.Infeasible.Select(row => new
            {
                row.Selection, row.Reason, row.Required, row.Available, reasonCode = row.SearchReason, row.IsLowerBound
            }), pareto = report?.Pareto, selected,
            invocation = result?.Invocation, diagnostics = result?.Diagnostics, stages = result?.Stages,
            hwirSha256 = result?.HwirSha256, rtlSha256 = result?.Profile.Candidate?.RtlSha256,
            partialHwir = result?.Profile.PartialHwir?.HwirSha256,
            evidenceScope = "EnumeratedStructuralCandidates", verification = "NotRun",
            targetMeasurements = "NotRun", publication = "NotRun", policy = "NotEstablished"
        });
    }

    private async Task<CSharpHlsCompileResponse> TemporalAsync(HardwareVariantCompiler compiler,
        HardwareSemanticGraph graph, HardwareVariantRequest request, int maximumEnabledEdges, string scheduleSha256)
    {
        List<object> variants = [];
        bool feasible = false;
        TemporalExploration report = await compiler.ExploreTemporalReportAsync(graph, request, maximumEnabledEdges, _token)
            .ConfigureAwait(false);
        ImmutableArray<TemporalChoice> choices = report.Choices;
        bool hasChoices = !report.Variants.IsEmpty;
        if (hasChoices)
        {
            foreach ((string? opcode, CompilationResult<ClockedCompilationOutcome>? result) in report.Variants)
            {
                _token.ThrowIfCancellationRequested();
                if (result.RequestSha256 != request.Constraints.RequestSha256 || result.SnapshotSha256 != request.SnapshotSha256)
                    throw new InvalidDataException("Temporal result identity mismatch.");
                feasible |= result.Outcome == CompilerOutcome.CandidateOnly;
                variants.Add(new
                {
                    opcode, result.Invocation, status = result.Outcome.ToString(),
                    diagnostics = result.Diagnostics.Length <= 256 ? result.Diagnostics :
                        result.Diagnostics.Take(255).Append(new("CWHLS2018", CircuitWeave.Contracts.HwDiagnosticSeverity.Warning,
                            $"{result.Diagnostics.Length - 255} additional diagnostics omitted by the report limit.")).ToImmutableArray(),
                    result.HwirSha256, architecture = result.Profile.Candidate?.Temporal,
                    slotReservation = result.Profile.Candidate?.Temporal?.SlotReservation,
                    partialHwir = result.Profile.PartialHwir?.HwirSha256
                });
            }
        }
        CompilerOutcome outcome = feasible ? CompilerOutcome.CandidateOnly : CompilerOutcome.Refused;
        return SearchResponse(outcome, new
        {
            schema = "circuitweave.temporal-structural/v1", status = outcome.ToString(),
            request.Constraints.RequestSha256, request.SnapshotSha256, request.ProducerImageSha256,
            request.ProducerSourceSnapshotSha256, scheduleSha256, graph.SemanticId, graph.BirId, choices,
            reason = feasible ? null : hasChoices ? "physicalLoweringRefused" : "noEligibleOpcode",
            maximumEnabledEdges, timingUnit = "enabledEdges", variants,
            evidenceScope = "SingleOpcodeStructuralCandidates", verification = "NotRun",
            targetMeasurements = "NotRun", publication = "NotRun", policy = "NotEstablished"
        });
    }

    private CSharpHlsCompileResponse SearchResponse(CompilerOutcome outcome, object envelope)
    {
        _token.ThrowIfCancellationRequested();
        byte[] buffer = new byte[RamArchitectureIntent.MaximumReportBytes - Encoding.UTF8.GetByteCount(Environment.NewLine)];
        using MemoryStream stream = new MemoryStream(buffer, writable: true);
        try { JsonSerializer.Serialize(stream, envelope, JsonSerializerOptions.Web); }
        catch (NotSupportedException ex)
        {
            throw new InvalidDataException("Could not encode the bounded architecture report.", ex);
        }
        _token.ThrowIfCancellationRequested();
        return new(outcome, Encoding.UTF8.GetString(buffer, 0, checked((int)stream.Position)));
    }
}
