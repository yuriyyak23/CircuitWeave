using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed class HardwareMemoryStages(IHardwareMemoryFrontend frontend, IManagedWorkScheduler managedWork)
{
    public Task<HwValidationResult> ExtractBoundedRamAsync(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        HwToolchainIdentity toolchain, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        if (initialBytes.Length is < 2 or > 4096 ||
            (initialBytes.Length & (initialBytes.Length - 1)) != 0)
            throw new ArgumentException("Expected a bounded power-of-two RAM initial image.", nameof(initialBytes));
        byte[] frozenImage = initialBytes.ToArray();
        var frozenSource = source with { ParameterTypes = Array.AsReadOnly(source.ParameterTypes.ToArray()) };
        return managedWork.RunCpuBoundAsync(ct => frontend.ExtractBoundedRam(frozenSource, moduleName,
            semanticId, clockPort, readDataPort, frozenImage, toolchain, ct), cancellationToken);
    }
}
