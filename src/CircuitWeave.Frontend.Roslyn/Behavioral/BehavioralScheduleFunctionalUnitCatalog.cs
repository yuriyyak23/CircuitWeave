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
    int? ResultLatencyCycles,
    int? OccupancyCycles,
    int? IssueIntervalCycles,
    int? Capacity)
{
    public long? CombinationalDelayPicoseconds { get; init; }

    public bool Matches(BehavioralScheduleOperationV1 operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        bool prefixMatch = OperationIdPrefixes.Count == 0 ||
            OperationIdPrefixes.Any(prefix => operation.OperationId.StartsWith(prefix, StringComparison.Ordinal));
        return prefixMatch && Signatures.Contains(operation.Signature, StringComparer.Ordinal);
    }

    public ScheduleOperationTimingBinding Timing(BehavioralScheduleOperationV1 operation) =>
        new(operation.Signature, ResultLatencyCycles, CombinationalDelayPicoseconds, true, ResourceId,
            OccupancyCycles ?? throw new InvalidOperationException("Missing FU occupancy."));

    public ScheduleResourceCapacity CapacityRow() =>
        new(ResourceId, Capacity ?? throw new InvalidOperationException("Missing FU capacity."),
            IssueIntervalCycles ?? throw new InvalidOperationException("Missing FU issue interval."));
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
        return BindOperations(projection?.Operations);
    }

    internal BehavioralScheduleCatalogBindingResult BindOperations(IReadOnlyList<BehavioralScheduleOperationV1>? operations)
    {
        if (operations is not { Count: >= 1 and <= 128 })
            return BehavioralScheduleCatalogBindingResult.Reject("FU catalog binding requires an admitted BIR projection.");
        if (Units.IsDefaultOrEmpty)
            return BehavioralScheduleCatalogBindingResult.Reject("FU catalog has no target resource rows.");
        HashSet<string> unitIds = new(StringComparer.Ordinal);
        foreach (BehavioralScheduleFunctionalUnitSpec? candidate in Units)
        {
            if (candidate is null || string.IsNullOrWhiteSpace(candidate.ResourceId) ||
                string.IsNullOrWhiteSpace(candidate.Family) ||
                candidate.OperationIdPrefixes is null || candidate.Signatures is null ||
                candidate.OperationIdPrefixes.Any(string.IsNullOrWhiteSpace) ||
                candidate.Signatures.Count == 0 || candidate.Signatures.Any(string.IsNullOrWhiteSpace) ||
                !unitIds.Add(candidate.ResourceId))
                return BehavioralScheduleCatalogBindingResult.Reject("FU catalog contains invalid or duplicate resource rows.");
            // An unpinned template is valid until an operation actually selects it.
            if (candidate.ResultLatencyCycles is null && candidate.CombinationalDelayPicoseconds is null &&
                candidate.OccupancyCycles is null && candidate.IssueIntervalCycles is null &&
                candidate.Capacity is null)
                continue;
            if (candidate.ResultLatencyCycles is null or < 0 ||
                candidate.CombinationalDelayPicoseconds is null or < 0 ||
                candidate.OccupancyCycles is null or < 1 or > 32 ||
                candidate.IssueIntervalCycles is null or < 1 or > 32 ||
                candidate.Capacity is null or < 1)
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"Missing or invalid timing or capacity profile for FU '{candidate.ResourceId}'.");
        }

        Dictionary<string, ScheduleOperationTimingBinding> timing = new(StringComparer.Ordinal);
        Dictionary<string, ScheduleResourceCapacity> resources = new(StringComparer.Ordinal);
        HashSet<string> operationIds = new(StringComparer.Ordinal);
        foreach (BehavioralScheduleOperationV1? operation in operations)
        {
            if (operation is null || string.IsNullOrWhiteSpace(operation.OperationId) ||
                string.IsNullOrWhiteSpace(operation.Signature))
                return BehavioralScheduleCatalogBindingResult.Reject("FU binding requires an operation ID and signature.");
            if (!operationIds.Add(operation.OperationId))
                return BehavioralScheduleCatalogBindingResult.Reject($"FU binding has duplicate operation ID '{operation.OperationId}'.");
            BehavioralScheduleFunctionalUnitSpec[] matches = Units.Where(unit => unit.Matches(operation)).ToArray();
            if (matches.Length == 0)
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"FU catalog has no binding for '{operation.Signature}' ({operation.OperationId}).");
            if (matches.Length > 1)
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"FU catalog has ambiguous bindings for '{operation.Signature}' ({operation.OperationId}).");

            BehavioralScheduleFunctionalUnitSpec unit = matches[0];
            if (unit.ResultLatencyCycles is null)
                return BehavioralScheduleCatalogBindingResult.Reject(
                    $"Missing or invalid target timing or capacity for '{unit.ResourceId}'.");
            ScheduleOperationTimingBinding row = unit.Timing(operation);
            if (timing.TryGetValue(row.Signature, out ScheduleOperationTimingBinding? existing) && existing != row)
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
