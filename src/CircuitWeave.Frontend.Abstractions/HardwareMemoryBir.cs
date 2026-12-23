using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend;

public sealed record HardwareMemoryBirRequest(HardwareBindingSource Source, string ModuleName,
    string SemanticId, string ClockPort, string ReadDataPort, ReadOnlyMemory<byte> InitialBytes,
    IReadOnlyDictionary<int, ReadOnlyMemory<byte>> AdditionalImages, HardwareMemoryAliasing MemoryAliasing,
    HwToolchainIdentity Toolchain)
{
    /// <summary>Independently admitted semantic input snapshot for snapshot-bound BIR.
    /// A null pin selects the legacy checkpoint contract.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SemanticSnapshotSha256 { get; init; }

    /// <summary>Require the snapshot v2 checkpoint with an exact frontend input digest.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequireFrontendInputPin { get; init; }

    /// <summary>Exact storage contract for mixed alias groups. Keys are all byte[] formal
    /// ordinals. Values name the first formal of each disjoint backing. The first
    /// backing owns InitialBytes, the other representatives own AdditionalImages.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public System.Collections.Immutable.ImmutableSortedDictionary<int, int>? MemoryBackings { get; init; }

    public bool HasValidMemoryBackings()
    {
        // Apply the same alias contract before retained-stage lookup as before
        // fresh Roslyn extraction. Unknown enum values never mean one backing.
        if (Source?.ParameterTypes is null || AdditionalImages is null) return false;
        if (MemoryAliasing != HardwareMemoryAliasing.ExplicitGroups)
            return MemoryBackings is null && MemoryAliasing switch
            {
                HardwareMemoryAliasing.Unspecified or HardwareMemoryAliasing.AllSameStorage =>
                    AdditionalImages.Count == 0,
                HardwareMemoryAliasing.Disjoint => AdditionalImages.Count is >= 1 and <= 3,
                _ => false
            };
        if (MemoryBackings is not { Count: >= 3 and <= 4 } map ||
            map.KeyComparer != Comparer<int>.Default || map.Any(pair =>
                (uint)pair.Key >= Source.ParameterTypes.Count || pair.Value < 0 || pair.Value > pair.Key ||
                !map.TryGetValue(pair.Value, out int first) || first != pair.Value)) return false;
        int[] roots = map.Where(pair => pair.Key == pair.Value).Select(pair => pair.Key).ToArray();
        return roots.Length >= 2 && roots.Length < map.Count &&
            AdditionalImages.Keys.Order().SequenceEqual(roots.Skip(1));
    }

    // Equal identities denote the same non-null object. Distinct identities certify disjoint storage.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public System.Collections.Immutable.ImmutableArray<RamReceiverImage> Receivers { get; init; }
}

public sealed record RamReceiverImage(int ParameterOrdinal, string StorageId,
    System.Collections.Immutable.ImmutableSortedDictionary<string, int> Fields);

public sealed record HardwareMemoryBirResult(HwValidationResult Validation, byte[]? Bir)
{
    public string? BirSha256 { get; init; }
}

/// <summary>Source extraction and materialization from an independently pinned typed BIR payload.</summary>
public interface IPersistentHardwareMemoryFrontend
{
    /// <summary>Optional invocation-local allocation and lowering over one decoded cyclic boundary.</summary>
    HardwareRamFsmPlan? OpenTransactionPlan(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token) => null;

    IRamTransactionState? OpenTransaction(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        string expectedBirSha256, CancellationToken token = default) =>
        null;
    RamAllocationPlan PlanTransaction(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        string? opcode, RamAllocationPlan? retained, CancellationToken token) =>
        throw new NotSupportedException("This frontend cannot plan cyclic memory.");
    RamAllocationPlan PlanExploration(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        string? opcode, CancellationToken token) => PlanTransaction(request, payload, opcode, null, token);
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
