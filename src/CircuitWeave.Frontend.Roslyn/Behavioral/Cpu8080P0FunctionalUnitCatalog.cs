using System.Collections.Immutable;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Target measurements for one physical FU pool at the selected clock.</summary>
public sealed record Cpu8080P0ResourceTiming(int ResultLatencyCycles, long CombinationalDelayPicoseconds,
    int OccupancyCycles, int IssueIntervalCycles, int Capacity);

/// <summary>Typed resource templates for the bounded 8080 CPU slice.</summary>
public static class Cpu8080P0FunctionalUnitCatalog
{
    public static BehavioralScheduleFunctionalUnitCatalog Dedicated { get; } =
        Create("dedicated");

    public static BehavioralScheduleFunctionalUnitCatalog Shared { get; } =
        Create("shared");

    /// <summary>Build a value graph for an admitted pure slice using explicit target rows.</summary>
    public static ScheduleProblemBuildResult BuildProblem(BehavioralScheduleProjectionResult? admission,
        string variant, string clockDomain, long clockPeriodPicoseconds,
        ImmutableDictionary<string, Cpu8080P0ResourceTiming>? target)
    {
        if (admission?.Projection is not { } projection || admission.Refusal is not null)
            return ScheduleProblemBuildResult.Reject(admission?.Refusal ?? "Missing admitted pure BIR projection.");
        var binding = BindTarget(projection.Operations, variant, target);
        if (!binding.Accepted)
            return ScheduleProblemBuildResult.Reject(binding.Refusal!);

        return ScheduleProblemBuilder.BuildStraightLinePure(projection, clockDomain, clockPeriodPicoseconds,
            binding.TimingBindings, binding.Resources, memoryPorts: []);
    }

    internal static BehavioralScheduleCatalogBindingResult BindTarget(
        IReadOnlyList<CircuitWeave.Contracts.BehavioralScheduleOperationV1> operations, string variant,
        ImmutableDictionary<string, Cpu8080P0ResourceTiming>? target)
    {
        if (variant is not ("dedicated" or "shared"))
            return BehavioralScheduleCatalogBindingResult.Reject("Unknown 8080 FU variant.");
        var catalog = variant == "dedicated" ? Dedicated : Shared;
        if (target is null || target.Count == 0 ||
            target.Any(pair => pair.Value is null || !catalog.Units.Any(unit => unit.ResourceId == pair.Key)))
            return BehavioralScheduleCatalogBindingResult.Reject("Expected explicit target rows for the selected 8080 FU variant.");

        var units = catalog.Units.Select(unit => target.TryGetValue(unit.ResourceId, out var pin)
            ? unit with
            {
                ResultLatencyCycles = pin.ResultLatencyCycles,
                CombinationalDelayPicoseconds = pin.CombinationalDelayPicoseconds,
                OccupancyCycles = pin.OccupancyCycles,
                IssueIntervalCycles = pin.IssueIntervalCycles,
                Capacity = pin.Capacity
            }
            : unit).ToImmutableArray();
        return (catalog with { Units = units }).BindOperations(operations);
    }

    private static BehavioralScheduleFunctionalUnitCatalog Create(string variant)
    {
        ImmutableArray<BehavioralScheduleFunctionalUnitSpec> units = variant == "shared"
            ? Cpu8080P0SharedResourceCatalog.Units
            : Cpu8080P0DedicatedResourceCatalog.Units;
        return new("cw.cpu8080.p0.fu/v1", variant, units);
    }
}
