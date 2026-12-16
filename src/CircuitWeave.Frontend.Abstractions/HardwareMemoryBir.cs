using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend;

public sealed record HardwareMemoryBirRequest(HardwareBindingSource Source, string ModuleName,
    string SemanticId, string ClockPort, string ReadDataPort, ReadOnlyMemory<byte> InitialBytes,
    IReadOnlyDictionary<int, ReadOnlyMemory<byte>> AdditionalImages, HardwareMemoryAliasing MemoryAliasing,
    HwToolchainIdentity Toolchain);

public sealed record HardwareMemoryBirResult(HwValidationResult Validation, byte[]? Bir)
{
    public string? BirSha256 { get; init; }
}

/// <summary>Source extraction and materialization from an independently pinned typed BIR payload.</summary>
public interface IPersistentHardwareMemoryFrontend
{
    IRamTransactionState? OpenTransaction(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        string expectedBirSha256, CancellationToken token = default) =>
        null;
    RamAllocationPlan PlanTransaction(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        string? opcode, RamAllocationPlan? retained, CancellationToken token) =>
        throw new NotSupportedException("This frontend cannot plan cyclic memory.");
    HwValidationResult MaterializeTransaction(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        RamAllocationPlan plan, CancellationToken token) =>
        throw new NotSupportedException("This frontend cannot lower a cyclic memory plan.");
    HardwareMemoryBirResult ExtractMemoryBir(HardwareMemoryBirRequest request, CancellationToken token);
    string SelectMemoryArchitecture(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token);
    string? GetMemoryBirSha256(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token) => null;
    HwValidationResult MaterializeMemoryBir(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token);
    HwValidationResult MaterializeMemoryBir(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token, string? temporalUnit) => temporalUnit is null
            ? MaterializeMemoryBir(request, payload, token)
            : throw new NotSupportedException("This memory frontend does not support temporal RAM variants.");
}
