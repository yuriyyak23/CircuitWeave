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

    public Task<HwValidationResult> ExtractBoundedRamAsync(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages,
        HardwareMemoryAliasing memoryAliasing, HwToolchainIdentity toolchain,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(additionalImages);
        if (additionalImages.Count == 0)
            return ExtractBoundedRamAsync(source, moduleName, semanticId, clockPort,
                readDataPort, initialBytes, toolchain, cancellationToken);
        if (memoryAliasing != HardwareMemoryAliasing.Disjoint)
            throw new ArgumentException("Nonempty additional RAM images require an explicit disjoint-aliasing declaration.",
                nameof(memoryAliasing));
        ValidateImage(initialBytes, nameof(initialBytes));
        if (additionalImages.Count is < 1 or > 3)
            throw new ArgumentException("Expected one to three additional RAM images.", nameof(additionalImages));
        var frozenImages = new Dictionary<int, ReadOnlyMemory<byte>>();
        foreach (var (ordinal, image) in additionalImages)
        {
            if (ordinal < 0 || !frozenImages.TryAdd(ordinal, image.ToArray()))
                throw new ArgumentException("Additional RAM image ordinals must be unique and nonnegative.", nameof(additionalImages));
            ValidateImage(image, nameof(additionalImages));
        }
        byte[] frozenImage = initialBytes.ToArray();
        var frozenSource = source with { ParameterTypes = Array.AsReadOnly(source.ParameterTypes.ToArray()) };
        return managedWork.RunCpuBoundAsync(ct => frontend.ExtractBoundedRam(frozenSource, moduleName,
            semanticId, clockPort, readDataPort, frozenImage, frozenImages, memoryAliasing, toolchain, ct), cancellationToken);
    }

    private static void ValidateImage(ReadOnlyMemory<byte> image, string parameterName)
    {
        if (image.Length is < 2 or > 4096 || (image.Length & (image.Length - 1)) != 0)
            throw new ArgumentException("Expected a bounded power-of-two RAM initial image.", parameterName);
    }
}
