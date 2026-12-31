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
    ImmutableArray<RamBankLayout> BankLayouts => [];
    RamMemorySsaView? MemorySsa => null;
    ImmutableArray<RamFieldLayout> FieldLayouts => [];

    /// <summary>Checked phase-local BIR dataflow. An empty result means the producer
    /// does not provide this projection. Positions are local to the phase.</summary>
    ImmutableArray<RamPhaseOperation> GetPhaseOperations(CancellationToken token = default) => [];

    /// <summary>Checked transfers into block arguments on every CFG edge.</summary>
    ImmutableArray<RamPhaseTransfer> GetPhaseTransfers(CancellationToken token = default) => [];

    /// <summary>Checked conditional terminators and their phase-local predicates.</summary>
    ImmutableArray<RamPhaseBranch> GetPhaseBranches(CancellationToken token = default) => [];

    /// <summary>Prove that two source-ordered writes in one phase and bank cannot both execute.</summary>
    bool AreWriteGuardsDisjoint(int phase, int earlierOrder, int laterOrder) => false;

    /// <summary>Read one SSA value of the last logical block without exposing its mutable frame.</summary>
    bool TryReadLastValue(string block, string value, out ulong bits)
    {
        bits = 0;
        return false;
    }

    /// <summary>Reset dominates hold. A failed edge leaves this snapshot unchanged.</summary>
    IRamTransactionState RisingEdge(bool reset, bool enable, ReadOnlySpan<ulong> inputs,
        CancellationToken token = default);
}

/// <summary>Logical storage identities derived from the admitted transaction boundary.</summary>
public sealed record RamFieldLayout(string Target, int Ordinal, int Width, bool Signed, ulong InitialBits);
public sealed record RamBankLayout(string Target, string BackingRegion, int Ordinal, int Offset, int Elements,
    int InitialVersion, ImmutableArray<RamBankAccess> Accesses);
/// <summary>Read-only projection of the checked BIR. Versions are local to a target.
/// A null incoming map denotes a block without a memory phi.</summary>
public sealed record RamMemorySsaView(string BirSha256, ImmutableArray<RamBlockMemory> Blocks,
    ImmutableArray<RamVersionSource> Sources);
public sealed record RamBlockMemory(string Block, string Target, int EntryVersion, int ExitVersion,
    ImmutableSortedDictionary<string, int>? PhiInputs);
public sealed record RamVersionSource(string Target, int Version, string SourceVersionId);
public sealed record RamSourceSpan(string Path, int Start, int Length, string SourceSha256);

/// <summary>One checked BIR operation. InputOrders names direct producers in the
/// same phase, including ordered accesses to the same backing memory.</summary>
public sealed record RamPhaseOperation(int Phase, int Order, string? ResultId, string Opcode,
    string? TypeIdentity, RamSourceSpan? SourceSpan, ImmutableArray<int> InputOrders, int? Bank, bool IsWrite)
{
    /// <summary>Ordered checked scalar operands. Default denotes unavailable scalar details.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<string> ScalarOperands { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Numerics.BigInteger? ScalarConstantBits { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ScalarConversion { get; init; }
}

/// <summary>One predecessor's incoming value for a block argument. A null order
/// denotes a value available at the producer phase's entry.</summary>
public sealed record RamPhaseTransfer(int ProducerPhase, int? ProducerOrder, int ConsumerPhase,
    string ArgumentId, string IncomingValueId)
{
    /// <summary>Ordinal in the admitted BIR block argument sequence. Null means unavailable.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? ArgumentOrdinal { get; init; }
}

/// <summary>One checked conditional terminator. A null producer order denotes
/// a predicate available at phase entry.</summary>
public sealed record RamPhaseBranch(int Phase, string ConditionValueId, int? ProducerOrder,
    int TruePhase, int FalsePhase)
{
    /// <summary>Checked, bounded scalar-only loop header eligible for hypothetical fusion.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HeaderFusionEligible { get; init; }
}

public sealed record RamBankAccess(int Phase, int Order, string IndexValue, string DataValue,
    int InputVersion, int? OutputVersion)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public RamSourceSpan? SourceSpan { get; init; }
    /// <summary>BIR predicate controlling this write. Null denotes unconditional execution.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? GuardValueId { get; init; }
    /// <summary>Latest producer read in each contributing bank in this block.
    /// Default means the dependency information is unavailable.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<int> RequiredReadOrders { get; init; }
    public bool IsWrite => OutputVersion.HasValue;
}

/// <summary>Static SSA version and dynamic writes since reset are separate counters.</summary>
public sealed record RamBankSnapshot(int SsaVersion, long Writes, ImmutableArray<byte> Elements);
