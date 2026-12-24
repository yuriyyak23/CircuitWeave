using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

public sealed record HwModule(string Id, string Name,
    IReadOnlyList<HwPortContract> Ports,
    IReadOnlyList<HwNode> Nodes,
    IReadOnlyList<HwInstanceNode> Instances,
    HwHardwareContract? Contract = null,
    HwSourceOrigin? Origin = null,
    IReadOnlyDictionary<string,string>? ArchitecturalTags = null,
    IReadOnlyList<HwClockDomain>? ClockDomains = null);

public sealed record HwDesign(string SchemaVersion, string TopModule,
    IReadOnlyList<HwModule> Modules, HwToolchainIdentity Toolchain,
    IReadOnlyList<HwEvidenceReference> Evidence);

public sealed record HwValidatedDesign(HwDesign Design, string CanonicalDigest,
    IReadOnlyList<HwDiagnostic> Diagnostics)
{
    /// <summary>
    /// Admission-derived interface for the bounded transaction-FSM profile.
    /// This metadata is intentionally outside HwDesign and its canonical identity.
    /// </summary>
    public HwTransactionFsmInterface? TransactionFsm { get; internal init; }

    /// <summary>Derived from the validated register graph. Outside canonical design bytes.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public HwFixedPipelineInterface? FixedPipeline { get; internal init; }
}

/// <summary>Common enable and ordered reset-cleared valid registers, from input to output.</summary>
public sealed record HwFixedPipelineInterface(string EnablePort,
    System.Collections.Immutable.ImmutableArray<string> ValidStages);

/// <summary>Validated variable-latency transaction completion and handshake signals.</summary>
public sealed record HwTransactionFsmInterface(int MinimumEnabledEdges,
    int MaximumEnabledEdges, string ClockPort, string EnablePort, string CompletionPort);

public sealed record HwValidationResult(bool Accepted, HwValidatedDesign? Validated,
    IReadOnlyList<HwDiagnostic> Diagnostics);

/// <summary>Prototype validation output cannot be passed to strict passes or RTL backends.</summary>
public sealed record HwPrototypeValidatedDesign(HwDesign Design, string CandidateDesignDigest,
    string Status, IReadOnlyList<string> ProvenanceGaps);

public sealed record HwPrototypeValidationResult(bool Accepted,
    HwPrototypeValidatedDesign? Validated, IReadOnlyList<HwDiagnostic> Diagnostics);

public interface IHardwareIrValidator
{
    HwValidationResult Validate(HwDesign design, CancellationToken cancellationToken = default);
}

public interface IHardwareCanonicalSerializer
{
    byte[] Serialize(HwValidatedDesign design);
    HwDesign Deserialize(ReadOnlySpan<byte> payload);
    string ComputeSha256(HwDesign design);
}

public interface IHardwarePass
{
    string Id { get; }
    HwValidatedDesign Apply(HwValidatedDesign input, CancellationToken cancellationToken = default);
}

/// <summary>Bounded HWIR admission; never grants RTL equivalence or proof status.</summary>
public sealed class FailClosedHardwareIrValidator : IHardwareIrValidator
{
    /// <summary>Maximum combined number of nodes and instances in one admitted module.</summary>
    public const int MaximumModuleNodesAndInstances = 4096;

    public HwValidationResult Validate(HwDesign design, CancellationToken cancellationToken = default)
        => new BoundedHwirSemanticValidator().Validate(design, cancellationToken);

    /// <summary>Prototype-only semantic validation; provenance remains explicitly unestablished.</summary>
    public HwPrototypeValidationResult ValidatePrototypeCandidate(HwDesign design,
        CancellationToken cancellationToken = default) =>
        new BoundedHwirSemanticValidator().ValidatePrototypeCandidate(design, cancellationToken);
}

public sealed class CanonicalHwirSerializer : IHardwareCanonicalSerializer
{
    public byte[] Serialize(HwValidatedDesign design) => CanonicalHwirCodec.Serialize(design);
    public HwDesign Deserialize(ReadOnlySpan<byte> payload) => CanonicalHwirCodec.Deserialize(payload);
    public string ComputeSha256(HwDesign design) => CanonicalHwirCodec.ComputeSha256(design);

    /// <summary>Raw digest of canonical bytes for artifact integrity.</summary>
    public string ComputeArtifactSha256(HwDesign design) => CanonicalHwirCodec.ComputeArtifactSha256(design);
}
