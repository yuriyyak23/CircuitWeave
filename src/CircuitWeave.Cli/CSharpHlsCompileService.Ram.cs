using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

internal sealed partial class CSharpHlsCompileService
{
    private CSharpHlsCompileResponse StructuralV3(RamExplorationReport report, RamArchitectureIntent intent,
        MemoryStageMetrics? compiler, CompilerStageStoreMetrics store)
    {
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
            JsonSerializer.Serialize(stream, envelope, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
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
