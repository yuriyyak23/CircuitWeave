using CircuitWeave.Bindings;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed class HardwareFrontendStages(IHardwareFrontend frontend, IHardwareIrValidator validator,
    IManagedWorkScheduler managedWork)
{
    public Task<HardwareFrontendResult> ExtractAsync(HardwareSourceRequest source, HardwareBindingEntry binding,
        CancellationToken cancellationToken) =>
        managedWork.RunCpuBoundAsync(ct => frontend.Extract(source, binding, ct), cancellationToken);

    public Task<HwValidationResult> ValidateAsync(HwDesign design, CancellationToken cancellationToken) =>
        managedWork.RunCpuBoundAsync(ct => validator.Validate(design, ct), cancellationToken);
}
