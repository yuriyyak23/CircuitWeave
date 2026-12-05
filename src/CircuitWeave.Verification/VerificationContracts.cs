using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Verification;

public enum VerificationStage
{
    SourceIdentity,
    HardwareAdmission,
    CanonicalHwir,
    GoldenVectors,
    RtlSimulation,
    BoundedFormal,
    RtlEquivalence,
    CycleEquivalence,
    RetireTraceEquivalence,
    Synthesis,
    TimingAndArea
}
public enum VerificationDisposition { NotRun, Failed, Passed, Blocked }

public sealed record VerificationRequirement(VerificationStage Stage, bool Mandatory,
    string? Bound, string? CoverageScope);
public sealed record VerificationEvidence(string EvidenceId, VerificationStage Stage,
    VerificationDisposition Disposition, string SourceDigest, string HwirDigest,
    string RtlDigest, string ToolchainDigest, string? CommandLine,
    int? ExitCode, string? ArtifactDigest, string? FailureReason)
{
    public string ToolBinarySha256 { get; init; } = "";
    public string LockDigest { get; init; } = "";
    public string TargetDigest { get; init; } = "";
    public string OracleSourceDigest { get; init; } = "";
    public string InputSha256 { get; init; } = "";
    public string OutputSha256 { get; init; } = "";
    /// <summary>Bounded bytes returned by the independent P06 tool run. The digest alone cannot replay or inspect raw evidence.</summary>
    public byte[] RawOutputPayload { get; init; } = [];
    public string? ToolVersion { get; init; }
    public string? DiagnosticCode { get; init; }
    /// <summary>Qualified checker authority; absent for unqualified tool output.</summary>
    public string? AuthorityId { get; init; }
    public string? AuthorityEvidenceSha256 { get; init; }
    public string? OracleAuthorityId { get; init; }
    public string? OracleAuthorityEvidenceSha256 { get; init; }
}

public sealed record VerificationLadderResult(string BindingId, VerificationDisposition Disposition,
    IReadOnlyList<VerificationEvidence> Evidence, IReadOnlyList<HwDiagnostic> Diagnostics)
{
    /// <summary>Exact mandatory stage set used for the terminal decision.</summary>
    public IReadOnlyList<VerificationStage> RequiredStages { get; init; } = [];
}
public sealed record GoldenInputVector(IReadOnlyDictionary<string,string> Inputs);
public sealed record GoldenOutputVector(IReadOnlyDictionary<string,string> Outputs);
public sealed record RetireTraceEvent(long Sequence, int ContextId, ulong Pc, ulong Instruction,
    string SlotClass, string RegisterWrite, string MemoryEffects, string Trap)
{
    // Optional for older producers; missing lane/destination is refused when comparing
    // architectural retire, never guessed from the slot or register-write text.
    public int? Lane { get; init; }
    public string? Destination { get; init; }
    public IReadOnlyList<RetireMemoryEffect>? OrderedMemoryEffects { get; init; }
}
public sealed record RetireMemoryEffect(int Ordinal, string Kind, string Address,
    int WidthBits, string Value);
public sealed record CycleTraceEvent(long Cycle, string Domain,
    IReadOnlyDictionary<string,string> Signals);

public interface IGoldenHardwareOracle
{
    Task<GoldenOutputVector> EvaluateAsync(HardwareBindingEntry binding,
        GoldenInputVector vector, CancellationToken cancellationToken = default);
}
public interface IHardwareSimulationVerifier
{
    Task<VerificationEvidence> VerifyAsync(HwValidatedDesign design, string rtlDirectory,
        IReadOnlyList<GoldenInputVector> vectors, CancellationToken cancellationToken = default);
}
public interface IHardwareFormalVerifier
{
    Task<VerificationEvidence> VerifyAsync(HwValidatedDesign design, string rtlDirectory,
        string propertySet, CancellationToken cancellationToken = default);
}
public interface IHardwareRetireTraceComparator
{
    VerificationEvidence Compare(IReadOnlyList<RetireTraceEvent> golden,
        IReadOnlyList<RetireTraceEvent> rtl);
}
public interface IHardwareCycleTraceComparator
{
    VerificationEvidence Compare(IReadOnlyList<CycleTraceEvent> golden,
        IReadOnlyList<CycleTraceEvent> rtl);
}
public interface IHardwareVerificationLadder
{
    Task<VerificationLadderResult> RunAsync(HardwareBindingEntry binding,
        HwValidatedDesign design, string rtlDirectory,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Fail-closed DI entrypoint. A parameterless ladder deliberately produces Blocked,
/// never fabricated verified evidence. P02 alone owns binding promotion.
/// </summary>
public sealed class HardwareVerificationLadder : IHardwareVerificationLadder
{
    private readonly IndependentVerificationRunner _runner;

    public HardwareVerificationLadder(IVerificationMaterialProvider? materials = null,
        IGoldenHardwareOracle? golden = null,
        IIndependentRtlSimulator? simulator = null,
        IIndependentVerificationTool? independentTools = null,
        IHardwareRetireTraceComparator? retireComparator = null,
        IHardwareCycleTraceComparator? cycleComparator = null,
        IIndependentStageAttestationGate? attestationGate = null,
        IIndependentOracleProvenanceGate? oracleProvenanceGate = null)
    {
        _runner = new IndependentVerificationRunner(materials, golden, simulator,
            independentTools, retireComparator ?? new OrderedRetireTraceComparator(),
            cycleComparator ?? new ClockedCycleTraceComparator(), attestationGate,
            oracleProvenanceGate);
    }

    public Task<VerificationLadderResult> RunAsync(HardwareBindingEntry binding,
        HwValidatedDesign design, string rtlDirectory,
        CancellationToken cancellationToken = default) =>
        _runner.RunAsync(binding, design, rtlDirectory, cancellationToken);
}
