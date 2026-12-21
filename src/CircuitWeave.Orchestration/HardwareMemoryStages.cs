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
        HardwareBindingSource frozenSource = source with { ParameterTypes = Array.AsReadOnly(source.ParameterTypes.ToArray()) };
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
        if (additionalImages.Count == 0 && memoryAliasing == HardwareMemoryAliasing.Unspecified)
            return ExtractBoundedRamAsync(source, moduleName, semanticId, clockPort,
                readDataPort, initialBytes, toolchain, cancellationToken);
        if (memoryAliasing != (additionalImages.Count == 0 ? HardwareMemoryAliasing.AllSameStorage : HardwareMemoryAliasing.Disjoint))
            throw new ArgumentException("Nonempty additional RAM images require an explicit disjoint-aliasing declaration.",
                nameof(memoryAliasing));
        ValidateImage(initialBytes, nameof(initialBytes));
        if (additionalImages.Count > 3)
            throw new ArgumentException("Expected one to three additional RAM images.", nameof(additionalImages));
        Dictionary<int, ReadOnlyMemory<byte>> frozenImages = new Dictionary<int, ReadOnlyMemory<byte>>();
        foreach ((int ordinal, ReadOnlyMemory<byte> image) in additionalImages)
        {
            if (ordinal < 0 || !frozenImages.TryAdd(ordinal, image.ToArray()))
                throw new ArgumentException("Additional RAM image ordinals must be unique and nonnegative.", nameof(additionalImages));
            ValidateImage(image, nameof(additionalImages));
        }
        byte[] frozenImage = initialBytes.ToArray();
        HardwareBindingSource frozenSource = source with { ParameterTypes = Array.AsReadOnly(source.ParameterTypes.ToArray()) };
        return managedWork.RunCpuBoundAsync(ct => frontend.ExtractBoundedRam(frozenSource, moduleName,
            semanticId, clockPort, readDataPort, frozenImage, frozenImages, memoryAliasing, toolchain, ct), cancellationToken);
    }

    public Task<HardwareRamAnalysis> AnalyzeBoundedRamAsync(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages, HardwareMemoryAliasing memoryAliasing,
        HwToolchainIdentity toolchain, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(additionalImages);
        ValidateImage(initialBytes, nameof(initialBytes));
        if (additionalImages.Count > 3 || !(additionalImages.Count == 0 && memoryAliasing == HardwareMemoryAliasing.AllSameStorage) &&
            memoryAliasing != (additionalImages.Count == 0
                ? HardwareMemoryAliasing.Unspecified : HardwareMemoryAliasing.Disjoint))
            throw new ArgumentException("Additional RAM images require explicit disjoint storage.", nameof(additionalImages));
        Dictionary<int, ReadOnlyMemory<byte>> images = new Dictionary<int, ReadOnlyMemory<byte>>();
        foreach ((int ordinal, ReadOnlyMemory<byte> image) in additionalImages)
        {
            ValidateImage(image, nameof(additionalImages));
            if (ordinal < 0 || !images.TryAdd(ordinal, image.ToArray()))
                throw new ArgumentException("Expected unique nonnegative RAM ordinals.", nameof(additionalImages));
        }
        byte[] initial = initialBytes.ToArray();
        HardwareBindingSource pinned = source with { ParameterTypes = Array.AsReadOnly(source.ParameterTypes.ToArray()) };
        return managedWork.RunCpuBoundAsync(ct => frontend is IHardwareRamAnalysisFrontend analyzer
            ? analyzer.AnalyzeBoundedRam(pinned, moduleName, semanticId, clockPort, readDataPort,
                initial, images, memoryAliasing, toolchain, ct)
            : images.Count == 0 && memoryAliasing == HardwareMemoryAliasing.Unspecified
                ? new HardwareRamAnalysis(frontend.ExtractBoundedRam(pinned, moduleName, semanticId, clockPort,
                    readDataPort, initial, toolchain, ct))
                : new HardwareRamAnalysis(new(false, null, [new("CW-RAM-FE-001", HwDiagnosticSeverity.Error,
                    "The RAM frontend does not support deferred analysis for multiple memory regions.")])), token);
    }

    internal Task<RamMaterialization> MaterializeFsmAsync(HardwareRamFsmPlan plan, string? sharedOpcode,
        CancellationToken token) => managedWork.RunCpuBoundAsync(ct => plan.MaterializeWithPlan(sharedOpcode, ct), token);

    private static void ValidateImage(ReadOnlyMemory<byte> image, string parameterName)
    {
        if (image.Length is < 2 or > 4096 || (image.Length & (image.Length - 1)) != 0)
            throw new ArgumentException("Expected a bounded power-of-two RAM initial image.", parameterName);
    }
}
