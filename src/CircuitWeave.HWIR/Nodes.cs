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

/// <summary>64 KiB byte RAM: address bits 15..12 select a bank, bits 11..0 a byte.</summary>
public sealed record HwBankedRam1R1WNode : HwNode
{
    public const int BankCount = 16;
    public const int BankSize = 4096;
    public HwMemoryContract Contract { get; }
    public string Clock { get; }
    public string ReadAddress { get; }
    public string ReadEnable { get; }
    public string WriteAddress { get; }
    public string WriteData { get; }
    public string WriteEnable { get; }
    public ImmutableArray<ImmutableArray<byte>> InitialBanks { get; }

    public HwBankedRam1R1WNode(string id, HwMemoryContract contract, string clock,
        string readAddress, string readEnable, string writeAddress, string writeData,
        string writeEnable, ImmutableArray<ImmutableArray<byte>> initialBanks,
        HwSourceOrigin? origin = null) : base(id, origin)
    {
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.Depth != BankCount * BankSize || contract.WordWidth != 8 ||
            contract.ReadPorts != 1 || contract.WritePorts != 1 || contract.ReadLatency != 1 ||
            string.IsNullOrWhiteSpace(contract.ClockDomain) || contract.ByteEnable)
            throw new ArgumentException("Unsupported banked RAM contract.", nameof(contract));
        if (initialBanks.IsDefault || initialBanks.Length != BankCount)
            throw new ArgumentException("Expected 16 initialized banks.", nameof(initialBanks));
        var copy = ImmutableArray.CreateBuilder<ImmutableArray<byte>>(BankCount);
        foreach (var bank in initialBanks)
        {
            if (bank.IsDefault || bank.Length != BankSize)
                throw new ArgumentException("Each bank must contain 4096 bytes.", nameof(initialBanks));
            copy.Add(ImmutableArray.CreateRange(bank.ToArray()));
        }
        Contract = contract;
        Clock = clock;
        ReadAddress = readAddress;
        ReadEnable = readEnable;
        WriteAddress = writeAddress;
        WriteData = writeData;
        WriteEnable = writeEnable;
        InitialBanks = copy.MoveToImmutable();
    }
}

public sealed record HwChannelNode(string Id, HwBitVectorType PayloadType,
    string Valid, string Ready, string ClockDomain,
    HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwAssertionNode(string Id, string Expression, string ClockDomain,
    string Scope, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);

public sealed record HwInstanceNode(string Id, string ModuleReference,
    IReadOnlyDictionary<string, string> PortConnections,
    IReadOnlyDictionary<string, string> Parameters,
    string? IpBindingId = null, HwSourceOrigin? Origin = null) : HwNode(Id, Origin);
