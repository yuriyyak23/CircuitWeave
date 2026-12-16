using CircuitWeave.Bindings;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed partial class HardwareSchedulingStages(IHardwareSchedulingFrontend frontend, IManagedWorkScheduler managedWork)
{
    public Task<BehavioralScheduleProjectionResult> ProjectAsync(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default) =>
        managedWork.RunCpuBoundAsync(ct => frontend.ProjectStraightLineSchedule(request, binding, ct),
            cancellationToken);
}
