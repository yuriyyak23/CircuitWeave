using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings;

/// <summary>Matches hwbindings/v0.2 authoring schema. Never treat a manifest status as proof.</summary>
public sealed record HardwareBindingsManifest
{
    public string SchemaVersion { get; init; } = CircuitWeaveContractVersions.Bindings;
    public string GeneratorTargetFramework { get; init; } = "net11.0";
    public HardwareBindingsToolchain Toolchain { get; init; } = new();
    public IReadOnlyList<HardwareBindingEntry> Bindings { get; init; } = [];
}

public sealed record HardwareBindingsToolchain
{
    public string SdkPin { get; init; } = "";
    public string LanguageVersion { get; init; } = "";
    public string HardwareLanguageProfile { get; init; } = "";
    public string Backend { get; init; } = "circt";
}

public sealed record HardwareBindingEntry
{
    public string BindingId { get; init; } = "";
    public int Revision { get; init; }
    public HwBindingStatus Status { get; init; } = HwBindingStatus.Proposed;
    public HardwareBindingSource Source { get; init; } = new();
    public HardwareBindingHardware Hardware { get; init; } = new();
    public HardwareBindingImplementation Implementation { get; init; } = new();
    public HardwareBindingPolicy Policy { get; init; } = new();
    public IReadOnlyList<HardwareBindingEvidence> Evidence { get; init; } = [];
    public string? BlockReason { get; init; }
}

public sealed record HardwareBindingSource
{
    public string Repository { get; init; } = "";
    public string Commit { get; init; } = "";
    public string Path { get; init; } = "";
    public string? Assembly { get; init; }
    public string Type { get; init; } = "";
    public string Member { get; init; } = "";
    public string MemberKind { get; init; } = "";
    public IReadOnlyList<string> ParameterTypes { get; init; } = [];
    public string ReturnType { get; init; } = "";
    public int GenericArity { get; init; }
    public string? SourceDigest { get; init; }
    public string? SymbolDigest { get; init; }
}

public sealed record HardwareBindingHardware
{
    public string ModuleName { get; init; } = "";
    public string Kind { get; init; } = "";
    public string SemanticId { get; init; } = "";
    public int? ResultWidth { get; init; }
    public string? Signedness { get; init; }
    public string? Overflow { get; init; }
    public int? LatencyCycles { get; init; }
    public int? InitiationInterval { get; init; }
    public string? Clock { get; init; }
    public string? Reset { get; init; }
}

public sealed record HardwareBindingImplementation
{
    public string Kind { get; init; } = "";
    public string? ComponentType { get; init; }
    public string? ProviderId { get; init; }
    public string? ProviderVersion { get; init; }
    public string? ModuleTop { get; init; }
}

public sealed record HardwareBindingPolicy
{
    public string LanguageProfile { get; init; } = "";
    public string Target { get; init; } = "portable";
    public IReadOnlyList<string> RequiredLadder { get; init; } = [];
}

public sealed record HardwareBindingEvidence
{
    public string EvidenceId { get; init; } = "";
    public string Digest { get; init; } = "";
    public string Level { get; init; } = "";
}


/// <summary>V0.3 authoring contract. This is not a proof-bearing resolution.</summary>
public sealed record HardwareBindingsManifestV03
{
    public string SchemaVersion { get; init; } = HardwareManifestCodec.SchemaVersionV03;
    public string GeneratorTargetFramework { get; init; } = "net11.0";
    public HardwareBindingsToolchain Toolchain { get; init; } = new();
    public IReadOnlyList<HardwareBindingEntryV03> Bindings { get; init; } = [];
}

public sealed record HardwareBindingEntryV03
{
    public string BindingId { get; init; } = "";
    public int Revision { get; init; }
    public HwBindingStatus Status { get; init; } = HwBindingStatus.Proposed;
    public HardwareBindingSource Source { get; init; } = new();
    public HardwareBindingHardwareV03 Hardware { get; init; } = new();
    public HardwareBindingImplementation Implementation { get; init; } = new();
    public HardwareBindingPolicy Policy { get; init; } = new();
    public IReadOnlyList<HardwareBindingEvidence> Evidence { get; init; } = [];
    public string? BlockReason { get; init; }
}

/// <summary>All hardware semantics are supplied explicitly; absent required fields refuse.</summary>
public sealed record HardwareBindingHardwareV03
{
    public string ModuleName { get; init; } = "";
    public string Kind { get; init; } = "";
    public string SemanticId { get; init; } = "";
    public IReadOnlyList<HardwareBindingPortV03> Ports { get; init; } = [];
    public int LatencyCycles { get; init; } = -1;
    public int InitiationInterval { get; init; } = -1;
    public string Overflow { get; init; } = "";
    public HardwareBindingFaultsV03 Faults { get; init; } = new();
    public HardwareBindingClockV03? Clock { get; init; }
    public HardwareBindingResetV03? Reset { get; init; }
    public HardwareBindingMemoryV03? Memory { get; init; }
    public IReadOnlyList<HardwareBindingChannelV03> Channels { get; init; } = [];
}

public sealed record HardwareBindingPortV03
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Direction { get; init; } = "";
    public int Width { get; init; }
    public string Signedness { get; init; } = "";
    public bool FourState { get; init; }
}
public sealed record HardwareBindingClockV03
{
    public string Signal { get; init; } = "";
    public string Edge { get; init; } = "";
}
public sealed record HardwareBindingResetV03
{
    public string Signal { get; init; } = "";
    public string Polarity { get; init; } = "";
    public string Kind { get; init; } = "";
}
public sealed record HardwareBindingFaultsV03
{
    public string Mode { get; init; } = "";
    public IReadOnlyList<string> Codes { get; init; } = [];
    public string? FaultPort { get; init; }
}
public sealed record HardwareBindingMemoryV03
{
    public int Depth { get; init; }
    public int WordWidth { get; init; }
    public string ReadDuringWrite { get; init; } = "";
    public string WriteCollision { get; init; } = "";
    public IReadOnlyList<HardwareBindingMemoryPortV03> Ports { get; init; } = [];
}
public sealed record HardwareBindingMemoryPortV03
{
    public string Name { get; init; } = "";
    public string Mode { get; init; } = "";
    public string AddressPort { get; init; } = "";
    public string? DataInPort { get; init; }
    public string? DataOutPort { get; init; }
    public string? WriteEnablePort { get; init; }
}
public sealed record HardwareBindingChannelV03
{
    public string Name { get; init; } = "";
    public string Direction { get; init; } = "";
    public string Ordering { get; init; } = "";
    public string ValidPort { get; init; } = "";
    public string ReadyPort { get; init; } = "";
    public IReadOnlyList<string> PayloadPorts { get; init; } = [];
}

/// <summary>Explicitly discriminated authoring documents. V0.2 and V0.3 stay separate.</summary>
public sealed record VersionedHardwareBindingsManifest(
    string SchemaVersion, HardwareBindingsManifest? V02, HardwareBindingsManifestV03? V03);

/// <summary>
/// V0.3 contract lock is an unqualified authoring snapshot, not the resolver/evidence lock.
/// It cannot be used as an accepted-RTL token.
/// </summary>
public sealed record HardwareBindingsContractLockV03(
    string SchemaVersion, string ManifestSchemaVersion, string Qualification,
    string ManifestDigest, string ContractDigest,
    IReadOnlyList<LockedBindingContractV03> Bindings);
public sealed record LockedBindingContractV03(string BindingId, int Revision, string HardwareDigest);
public sealed record VersionedHardwareBindingsLock(
    string SchemaVersion, HardwareBindingsLock? V01, HardwareBindingsContractLockV03? V02,
    HardwareBindingsLock? V03 = null);
