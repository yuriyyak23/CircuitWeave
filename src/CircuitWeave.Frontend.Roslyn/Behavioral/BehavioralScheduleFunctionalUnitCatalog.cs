using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One target-owned functional-unit admission row.</summary>
public sealed record BehavioralScheduleFunctionalUnitSpec(
    string ResourceId,
    string Family,
    IReadOnlyList<string> OperationIdPrefixes,
    IReadOnlyList<string> Signatures,
    int ResultLatencyCycles,
    int OccupancyCycles,
    int IssueIntervalCycles,
    int Capacity)
{
    public bool Matches(BehavioralScheduleOperationV1 operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        bool prefixMatch = OperationIdPrefixes.Count == 0 ||
            OperationIdPrefixes.Any(prefix => operation.OperationId.StartsWith(prefix, StringComparison.Ordinal));
        return prefixMatch && Signatures.Contains(operation.Signature, StringComparer.Ordinal);
    }

    public ScheduleOperationTimingBinding Timing(BehavioralScheduleOperationV1 operation) =>
        new(operation.Signature, ResultLatencyCycles, null, true, ResourceId, OccupancyCycles);

    public ScheduleResourceCapacity CapacityRow() =>
        new(ResourceId, Capacity, IssueIntervalCycles);
}

/// <summary>
/// BIR-bound FU catalog input for the bounded CPU scheduling profile.
/// Binding requires an admitted projection and never invents a schedule.
/// </summary>
public sealed record BehavioralScheduleFunctionalUnitCatalog(
    string CatalogId,
    string Variant,
    ImmutableArray<BehavioralScheduleFunctionalUnitSpec> Units)
{
    public BehavioralScheduleCatalogBindingResult Bind(BehavioralScheduleProjectionV1? projection)
    {
        if (projection is null)
            return BehavioralScheduleCatalogBindingResult.Reject("FU catalog binding requires an admitted BIR projection.");
        if (Units.IsDefaultOrEmpty)
            return BehavioralScheduleCatalogBindingResult.Reject("FU catalog has no target resource rows.");

        Dictionary<string, ScheduleOperationTimingBinding> timing = new(StringComparer.Ordinal);
        Dictionary<string, ScheduleResourceCapacity> resources = new(StringComparer.Ordinal);
        foreach (BehavioralScheduleOperationV1? operation in projection.Operations)
        {
            if (operation is null)
                return BehavioralScheduleCatalogBindingResult.Reject("FU catalog cannot bind a null BIR operation.");
            BehavioralScheduleFunctionalUnitSpec[] matches = Units.Where(unit => unit.Matches(operation)).ToArray();
            if (matches.Length != 1)
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"FU catalog has no unique binding for '{operation.Signature}' ({operation.OperationId}).");

            BehavioralScheduleFunctionalUnitSpec unit = matches[0];
            ScheduleOperationTimingBinding row = unit.Timing(operation);
            if (timing.TryGetValue(row.Signature, out ScheduleOperationTimingBinding? existing) &&
                (existing.RequiredResourceId != row.RequiredResourceId ||
                 existing.ResultLatencyCycles != row.ResultLatencyCycles ||
                 existing.ResourceOccupancyCycles != row.ResourceOccupancyCycles))
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"BIR signature '{row.Signature}' requires conflicting FU rows.");
            timing[row.Signature] = row;
            ScheduleResourceCapacity capacity = unit.CapacityRow();
            if (resources.TryGetValue(capacity.Id, out ScheduleResourceCapacity? prior) && prior != capacity)
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"FU catalog resource '{capacity.Id}' has conflicting capacity rows.");
            resources[capacity.Id] = capacity;
        }

        return new(timing.Values.OrderBy(row => row.Signature, StringComparer.Ordinal).ToImmutableArray(),
            resources.Values.OrderBy(row => row.Id, StringComparer.Ordinal).ToImmutableArray(), null);
    }
}

public sealed record BehavioralScheduleCatalogBindingResult(
    ImmutableArray<ScheduleOperationTimingBinding> TimingBindings,
    ImmutableArray<ScheduleResourceCapacity> Resources,
    string? Refusal)
{
    public bool Accepted => Refusal is null;

    public static BehavioralScheduleCatalogBindingResult Reject(string reason) =>
        new(ImmutableArray<ScheduleOperationTimingBinding>.Empty,
            ImmutableArray<ScheduleResourceCapacity>.Empty, reason);
}
