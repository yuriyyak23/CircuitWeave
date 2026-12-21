using CircuitWeave.Contracts;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed record HardwareRootCompilation(HardwareFrontendResult Frontend, HwValidationResult? Validation)
{
    public CompilerOutcome Outcome => Validation switch
    {
        null => CompilerOutcome.NeedsContract,
        { Accepted: true, Validated: not null } => CompilerOutcome.CandidateOnly,
        _ => CompilerOutcome.Refused
    };
}

public sealed class HardwareFrontendStages(IHardwareFrontend frontend, IHardwareIrValidator validator,
    IManagedWorkScheduler managedWork)
{
    public async Task<HardwareRootCompilation> CompileAsync(HardwareSourceRequest source,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default)
    {
        HardwareFrontendResult result = await ExtractAsync(source, binding, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.Admission.Verdict != HwAdmissionVerdict.Admitted || result.CandidateDesign is null)
            return new(result, null);
        HwValidationResult validation = await ValidateAsync(result.CandidateDesign, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return new(result, validation);
    }

    public Task<HardwareFrontendResult> ExtractAsync(HardwareSourceRequest source, HardwareBindingEntry binding,
        CancellationToken cancellationToken) =>
        managedWork.RunCpuBoundAsync(ct => frontend.Extract(source, binding, ct), cancellationToken);

    public Task<HwValidationResult> ValidateAsync(HwDesign design, CancellationToken cancellationToken) =>
        managedWork.RunCpuBoundAsync(ct => validator.Validate(design, ct), cancellationToken);
}
