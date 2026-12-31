using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Resolves target timing and capacity for one admitted scalar root.</summary>
public interface IScheduleAllocationCatalog
{
    BehavioralScheduleCatalogBindingResult BindForAllocation(BehavioralScheduleProjectionV1 projection);
}

/// <summary>Explicit target rows or a refusal. Retains the frontend namespace for compatibility.</summary>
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
