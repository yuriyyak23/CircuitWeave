using System.Collections.Immutable;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Caller-pinned P0 variant and target measurements for catalog-based compilation.</summary>
public sealed record Cpu8080P0AllocationCatalog(string Variant,
    ImmutableDictionary<string, Cpu8080P0ResourceTiming> Target) : IScheduleAllocationCatalog
{
    public BehavioralScheduleCatalogBindingResult BindForAllocation(
        CircuitWeave.Contracts.BehavioralScheduleProjectionV1 projection) =>
        Cpu8080P0FunctionalUnitCatalog.BindForAllocation(new(projection, null), Variant, Target);
}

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

    /// <summary>
    /// Binds a pure projection for physical allocation. Explicitly pinned data
    /// muxes are available to the allocator even before it rewrites a Boolean
    /// select over comparisons. No speculative operations enter the source BIR.
    /// </summary>
    public static BehavioralScheduleCatalogBindingResult BindForAllocation(
        BehavioralScheduleProjectionResult? admission, string variant,
        ImmutableDictionary<string, Cpu8080P0ResourceTiming>? target)
    {
        if (admission?.Projection is not { } projection || admission.Refusal is not null)
            return BehavioralScheduleCatalogBindingResult.Reject(admission?.Refusal ?? "Missing admitted pure BIR projection.");
        return BindTarget(projection.Operations, variant, target, includeOperandMuxes: true);
    }

    internal static BehavioralScheduleCatalogBindingResult BindTarget(
        IReadOnlyList<CircuitWeave.Contracts.BehavioralScheduleOperationV1> operations, string variant,
        ImmutableDictionary<string, Cpu8080P0ResourceTiming>? target, bool includeOperandMuxes = false)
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
        var binding = (catalog with { Units = units }).BindOperations(operations);
        if (!binding.Accepted || !includeOperandMuxes ||
            !binding.TimingBindings.Any(row => row.Signature == SelectSignature("bool")))
            return binding;

        // BindOperations validates even unused target rows. Only supplement
        // the routing catalog, never the resources of the logical STA graph.
        var timing = binding.TimingBindings.ToBuilder();
        var resources = binding.Resources.ToBuilder();
        foreach (string type in Cpu8080P0ResourceCatalog.ComparisonTypes)
        {
            string signature = SelectSignature(type);
            if (timing.Any(row => row.Signature == signature)) continue;
            string equal = BehavioralScheduleOperationSignature.Create("Equal", "bool", [type, type]);
            string less = BehavioralScheduleOperationSignature.Create("LessThan", "bool", [type, type]);
            if (!binding.TimingBindings.Any(row => row.Signature == equal || row.Signature == less)) continue;
            var matches = units.Where(unit => unit.Signatures.Contains(signature, StringComparer.Ordinal)).ToArray();
            if (matches is not [var unit] || unit.Family != "select" ||
                resources.Any(row => row.Id == unit.ResourceId))
                return BehavioralScheduleCatalogBindingResult.Reject("Invalid or conflicting operand mux signature.");
            if (unit.ResultLatencyCycles is null) continue;
            timing.Add(new(signature, unit.ResultLatencyCycles,
                unit.CombinationalDelayPicoseconds, true, unit.ResourceId, unit.OccupancyCycles!.Value));
            resources.Add(unit.CapacityRow());
        }
        return new(timing.OrderBy(row => row.Signature, StringComparer.Ordinal).ToImmutableArray(),
            resources.OrderBy(row => row.Id, StringComparer.Ordinal).ToImmutableArray(), null);

        static string SelectSignature(string type) =>
            BehavioralScheduleOperationSignature.Create("Select", type, ["bool", type, type]);
    }

    private static BehavioralScheduleFunctionalUnitCatalog Create(string variant)
    {
        ImmutableArray<BehavioralScheduleFunctionalUnitSpec> units = variant == "shared"
            ? Cpu8080P0SharedResourceCatalog.Units
            : Cpu8080P0DedicatedResourceCatalog.Units;
        return new("cw.cpu8080.p0.fu/v1", variant, units);
    }
}
