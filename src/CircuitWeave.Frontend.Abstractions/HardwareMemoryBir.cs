using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend;

public sealed record HardwareMemoryBirRequest(HardwareBindingSource Source, string ModuleName,
    string SemanticId, string ClockPort, string ReadDataPort, ReadOnlyMemory<byte> InitialBytes,
    IReadOnlyDictionary<int, ReadOnlyMemory<byte>> AdditionalImages, HardwareMemoryAliasing MemoryAliasing,
    HwToolchainIdentity Toolchain);

public sealed record HardwareMemoryBirResult(HwValidationResult Validation, byte[]? Bir);

/// <summary>Source extraction and materialization from an independently pinned typed BIR payload.</summary>
public interface IPersistentHardwareMemoryFrontend
{
    HardwareMemoryBirResult ExtractMemoryBir(HardwareMemoryBirRequest request, CancellationToken token);
    HwValidationResult MaterializeMemoryBir(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token);
}