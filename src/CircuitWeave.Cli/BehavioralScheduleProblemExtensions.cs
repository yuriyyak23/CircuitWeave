using CircuitWeave.Bindings;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>Connects exact Roslyn schedule projections to the Core-owned scheduling model.</summary>
public static class BehavioralScheduleProblemExtensions
{
    public static ScheduleProblemBuildResult BuildStraightLineScheduleProblem(
        this BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request,
        HardwareBindingEntry binding,
        string clockDomain,
        long clockPeriodPicoseconds,
        IReadOnlyList<ScheduleOperationTimingBinding> timingBindings,
        IReadOnlyList<ScheduleResourceCapacity> resources,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frontend);
        BehavioralScheduleProjectionResult projection = frontend.ProjectStraightLineSchedule(
            request, binding, cancellationToken);
        if (!projection.Accepted)
            return ScheduleProblemBuildResult.Reject(projection.Refusal ??
                "Frontend refused the straight-line schedule projection.");
        return ScheduleProblemBuilder.BuildStraightLinePure(projection.Projection,
            clockDomain, clockPeriodPicoseconds, timingBindings, resources);
    }
}
