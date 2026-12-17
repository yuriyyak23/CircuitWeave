using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>A snapshot after a rising edge. Null NextBlock denotes idle. Inputs follow
/// the scalar port order of the admitted BIR and are sampled only at launch.</summary>
public interface IRamTransactionState
{
    string BirSha256 { get; }
    RamLoopBound LoopBound { get; }
    string? NextBlock { get; }
    int EnabledEdges { get; }
    int MaximumEnabledEdges { get; }
    bool OutValid { get; }
    byte Result { get; }
    ulong ResultBits => Result;
    ImmutableDictionary<string, int> FieldOrdinals => ImmutableDictionary<string, int>.Empty;
    ImmutableDictionary<string, ulong> CommittedFields => ImmutableDictionary<string, ulong>.Empty;
    ImmutableDictionary<string, RamBankSnapshot> Banks { get; }

    /// <summary>Reset dominates hold. A failed edge leaves this snapshot unchanged.</summary>
    IRamTransactionState RisingEdge(bool reset, bool enable, ReadOnlySpan<ulong> inputs,
        CancellationToken token = default);
}

/// <summary>Static SSA version and dynamic writes since reset are separate counters.</summary>
public sealed record RamBankSnapshot(int SsaVersion, long Writes, ImmutableArray<byte> Elements);
