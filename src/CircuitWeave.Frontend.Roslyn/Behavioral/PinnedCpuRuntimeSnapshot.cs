using CircuitWeave.Bindings;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Reports whether a coherent live CPU snapshot can be captured for scheduling.</summary>
    public StepMemorySemanticReaderResult InspectCpuRuntimeSnapshotCapability(
        Guid attemptId, HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(stepSource);
        ArgumentNullException.ThrowIfNull(processOpSource);
        ArgumentNullException.ThrowIfNull(staSource);
        if (attemptId == Guid.Empty)
            return StepMemorySemanticReaderResult.Refuse("FG03-SNAPSHOT-ATTEMPT", "A nonempty attempt identity is required.");
        return StepMemorySemanticReaderResult.Refuse("FG03-SNAPSHOT-UNAVAILABLE",
            "A coherent CPU and memory snapshot provider is unavailable; no schedule can be issued.");
    }
}
