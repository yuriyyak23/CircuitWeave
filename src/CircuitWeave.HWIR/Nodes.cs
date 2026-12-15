using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Immutable typed HWIR data. Backend dialect types must not leak here.</summary>
public abstract record HwNode(string Id, HwSourceOrigin? Origin);

public sealed record HwConstantNode(string Id, HwBitVectorType Type, string BitPattern,
    HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwOperationNode(string Id, string Opcode, IReadOnlyList<string> Operands,
    HwBitVectorType ResultType, HwOverflowMode Overflow = HwOverflowMode.Wrap,
    HwFaultSemantics Faults = HwFaultSemantics.None,
    HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwMuxNode(string Id, string Condition, string WhenTrue, string WhenFalse,
    HwBitVectorType ResultType, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

/// <summary>Dense, zero-based combinational ROM read; out-of-range addresses return zero.</summary>
public sealed record HwRomReadNode(string Id, string Address, HwBitVectorType ResultType,
    ImmutableArray<string> Words, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

/// <summary>Explicit internal combinational net; its driver is specified by an instance output mapping.</summary>
public sealed record HwWireNode(string Id, HwBitVectorType WireType, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwRegisterNode(string Id, HwBitVectorType Type, string Clock,
    string NextValue, string? Enable, HwResetContract? Reset,
    HwSourceOrigin? Origin = null, HwRegisterEnablePolicy? EnablePolicy = null,
    string? InitialValue = null) : HwNode(Id, Origin);

public sealed record HwMemoryNode(string Id, HwMemoryContract Contract,
    HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

/// <summary>Executable synchronous 1R/1W byte RAM. Id is its registered read-data result (initially zero).</summary>
public sealed record HwRam1R1WNode(string Id, HwMemoryContract Contract, string Clock,
    string ReadAddress, string ReadEnable, string WriteAddress, string WriteData,
    string WriteEnable, ImmutableArray<byte> InitialBytes, HwSourceOrigin? Origin = null)
    : HwNode(Id, Origin);

public sealed record HwChannelNode(string Id, HwBitVectorType PayloadType,
    string Valid, string Ready, string ClockDomain,
    HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwAssertionNode(string Id, string Expression, string ClockDomain,
    string Scope, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwInstanceNode(string Id, string ModuleReference,
    IReadOnlyDictionary<string, string> PortConnections,
    IReadOnlyDictionary<string, string> Parameters,
    string? IpBindingId = null, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);
