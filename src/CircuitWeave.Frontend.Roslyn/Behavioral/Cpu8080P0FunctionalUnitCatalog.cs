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

    /// <summary>Optional shared target rows for opposite operand orders of the same comparator.</summary>
    public static ImmutableArray<BehavioralScheduleFunctionalUnitSpec> SharedOrderPools { get; } =
        Cpu8080P0ResourceCatalog.SharedOrderPools();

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
    /// Binds a pure projection and exposes pinned input muxes for physical allocation.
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
        if (target is null || target.Count == 0 || target.Any(pair => pair.Value is null))
            return BehavioralScheduleCatalogBindingResult.Reject("Expected explicit target rows for the selected 8080 FU variant.");

        if (variant == "shared")
        {
            var pools = SharedOrderPools.Where(pool => target.ContainsKey(pool.ResourceId)).ToArray();
            if (pools.Length != 0)
            {
                var pooledSignatures = pools.SelectMany(pool => pool.Signatures).ToHashSet(StringComparer.Ordinal);
                var separate = catalog.Units.Where(unit => !unit.Signatures.Any(pooledSignatures.Contains));
                catalog = catalog with { Units = [.. separate, .. pools] };
            }
        }
        // This also rejects a target that supplies a pool alongside any of
        // the separate resources it replaces.
        if (target.Any(pair => !catalog.Units.Any(unit => unit.ResourceId == pair.Key)))
            return BehavioralScheduleCatalogBindingResult.Reject("Unknown or conflicting resource in the selected 8080 FU variant.");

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
        if (!binding.Accepted || !includeOperandMuxes) return binding;

        // Only add explicitly pinned routes for types that can occur at
        // the inputs of a selected comparison, shift or conversion.
        var signatures = binding.TimingBindings.Select(row => row.Signature).ToHashSet(StringComparer.Ordinal);
        var routeTypes = new HashSet<string>(StringComparer.Ordinal);
        foreach (string type in Cpu8080P0ResourceCatalog.ComparisonTypes)
        {
            if (signatures.Contains(SelectSignature("bool")) &&
                Cpu8080P0ResourceCatalog.ComparisonSignatures(type).Any(signatures.Contains))
                routeTypes.Add(type);
            if (type != "bool" && signatures.Contains(SelectSignature(type)) &&
                (signatures.Contains(BehavioralScheduleOperationSignature.Create("ShiftLeft", type, [type, "int"])) ||
                 signatures.Contains(BehavioralScheduleOperationSignature.Create("ShiftRight", type, [type, "int"]))))
                routeTypes.Add("int");
        }
        foreach (var signature in signatures)
        {
            if (!signature.StartsWith("Convert.", StringComparison.Ordinal)) continue;
            // These are exact, unary signatures from the selected catalog.
            int colon = signature.IndexOf(':');
            int open = signature.IndexOf('(');
            string destination = signature[(colon + 1)..open];
            if (signatures.Contains(SelectSignature(destination)))
                routeTypes.Add(signature[(open + 1)..^1]);
        }
        var timing = binding.TimingBindings.ToBuilder();
        var resources = binding.Resources.ToBuilder();
        foreach (string type in routeTypes)
        {
            string signature = SelectSignature(type);
            if (signatures.Contains(signature)) continue;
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
