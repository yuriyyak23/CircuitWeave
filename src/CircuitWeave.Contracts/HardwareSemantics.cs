namespace CircuitWeave.Contracts;

public enum HwSignedness { Unsigned, Signed, Mixed }
public enum HwOverflowMode { Wrap, CheckedTrap, Saturate }
public enum HwFaultSemantics { None, Trap, ExplicitFlag, Refused }
public enum HwModuleKind { Combinational, Clocked, Memory, ExternalIp }
public enum HwClockEdge { Rising, Falling }
public enum HwResetKind { Synchronous, Asynchronous }
public enum HwResetPolarity { ActiveHigh, ActiveLow }
public enum HwRegisterEnablePolicy { ResetDominatesHold }
public enum HwPortDirection { Input, Output, InOut }
public enum HwSignalKind { Data, Clock, Reset, Channel, Memory }
public enum HwReadDuringWrite { OldData, NewData, NoChange, Undefined }
public enum HwBindingStatus { Proposed, Blocked, Verified }
public enum HwAdmissionVerdict { Refused, Admitted }
public enum HwDiagnosticSeverity { Info, Warning, Error }
public enum HwProofLevel { SyntaxOnly, Functional, CycleAccurate, Architectural }
public enum HwSourceRole { Primary, DependencyBody, MetadataOnly }
public enum HwIpImplementation { Inferred, External, Vendor, Custom }

public readonly record struct HwBitWidth(int Value);
public sealed record HwBitVectorType(int Width, HwSignedness Signedness = HwSignedness.Unsigned, bool FourState = false);
public sealed record HwTimingContract(int LatencyCycles, int InitiationInterval, string? ClockDomain = null);
public sealed record HwResetContract(string Signal, HwResetKind Kind, HwResetPolarity Polarity, string Value);

/// <summary>Overrides the reset bit pattern and optionally the enable input of a packed register.</summary>
public sealed record HwPackedRegisterControl(string ResetBits, string? EnablePort = null);

public static class HwClockedProfiles
{
    // In this profile the module reset declares the shared signal and carries an empty
    // value. Each register owns its exact typed reset bit pattern.
    public const string PerRegisterReset = "hwp-clocked-per-register-reset-v1";
    public const string Temporal = "hwp-clocked-temporal-v1";
    /// <summary>Bounded data dependent FSM; timing values are conservative enabled-edge upper bounds.</summary>
    public const string TransactionFsm = "hwp-clocked-transaction-fsm-v1";
    public const string FixedPipeline = "hwp-clocked-fixed-pipeline-v1";
    public const string BoundedRam1R1W = "hwp-bounded-ram-1r1w-v1";
    public const string ValidInput = "in_valid";
    public const string ValidOutput = "out_valid";
}
public sealed record HwMemoryContract(
    int Depth, int WordWidth, int ReadPorts, int WritePorts, int ReadLatency,
    HwReadDuringWrite ReadDuringWrite, string? ClockDomain, bool ByteEnable);
public sealed record HwPortContract(string Name, HwPortDirection Direction, HwBitVectorType Type,
    HwSignalKind Kind = HwSignalKind.Data, string? ClockDomain = null);
public sealed record HwHardwareContract(string SemanticId, HwModuleKind Kind,
    IReadOnlyList<HwPortContract> Ports, HwTimingContract Timing,
    HwResetContract? Reset = null, HwMemoryContract? Memory = null,
    HwOverflowMode Overflow = HwOverflowMode.Wrap, HwFaultSemantics Faults = HwFaultSemantics.None);
public sealed record HwTargetDescription(string Name, string Family, string Backend, string? Technology = null,
    string? ToolchainDigest = null);
public sealed record HwDiagnostic(string Code, HwDiagnosticSeverity Severity, string Message,
    string? SourcePath = null, int? Start = null, int? Length = null);
public sealed record HwSourceOrigin(string Repository, string Commit, string Path, string Assembly,
    string Type, string Member, string IdentityDigest, HwSourceRole Role,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Line = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Column = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? SpanStart = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? SpanLength = null);
public sealed record HwArtifactIdentity(string Sha256, string SchemaVersion, string Kind);
public sealed record HwRefusal(string Code, string Reason, IReadOnlyList<HwDiagnostic> Diagnostics);
public sealed record HwBuildCapabilities(bool AllowExternalIp, bool AllowMultipleClocks,
    bool AllowExperimentalSourceExtraction, int MaxNodes);
