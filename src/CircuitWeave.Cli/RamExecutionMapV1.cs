using CircuitWeave.Frontend;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

internal sealed record RamExecutionMapV1(string Schema, IReadOnlyList<RamExecutionPhase> Phases,
    int MaximumEnabledEdges, string Clock, string Enable, bool ResetDominatesHold);

internal sealed record RamMultiCycleUseV1(string Result, int Launch, int Low, int High, int Commit);
internal sealed record RamMultiCycleUnitV1(string Id, RamUnitTiming Timing, string ResultRegister,
    IReadOnlyList<RamMultiCycleUseV1> Uses)
{
    internal static RamMultiCycleUnitV1[] FromPlan(RamAllocationPlan plan) =>
        [.. plan.Units.Where(unit => unit.Timing is not null).Select(unit => new RamMultiCycleUnitV1(
            unit.Id, unit.Timing!, unit.Id.Replace("shared_fu", "mul_result", StringComparison.Ordinal),
            unit.Uses.Select(use =>
            {
                int launch = plan.LaunchPhase(use.Phase);
                return new RamMultiCycleUseV1(use.Result, launch, launch + 1, launch + 2, use.Phase);
            }).ToArray()))];
}
