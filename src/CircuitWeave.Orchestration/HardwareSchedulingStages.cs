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

    internal Task<CircuitWeave.HWIR.HwValidationResult> BuildScalarTransactionAsync(
        CircuitWeave.HWIR.HwDesign design, HardwareScheduleRequest constraints, string moduleName, bool fsm,
        CancellationToken token) =>
        managedWork.RunCpuBoundAsync(ct => ScalarTransactionVariant.Build(design, constraints, moduleName, fsm, ct), token);
}
