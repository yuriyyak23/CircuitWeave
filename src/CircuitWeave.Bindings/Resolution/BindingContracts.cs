using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings.Resolution;

/// <summary>Bytes are supplied by the injected, independently trusted source verifier. Hashes are rechecked locally.</summary>
public sealed record VerifiedBindingArtifact(string Sha256, ReadOnlyMemory<byte> Bytes);

/// <summary>
/// The verifier must establish actual owned executable body, reference closure, compiler symbol
/// identity, assembly provenance and semantic contract. This DTO is not itself an attestation.
/// </summary>
public sealed record IndependentBindingSourceVerification(
    HwSourceSymbolIdentity Source,
    HwHardwareContract Contract,
    HwSourceClosure Closure,
    HwTargetDescription Target,
    string TargetDigest,
    string LanguageProfile,
    string ToolchainDigest,
    string SemanticContractDigest,
    VerifiedBindingArtifact SourceFile,
    VerifiedBindingArtifact PrimaryAssembly,
    VerifiedBindingArtifact PrimaryBody,
    IReadOnlyList<VerifiedBindingArtifact> OwnedBodyReferences,
    IReadOnlyList<VerifiedBindingArtifact> MetadataReferences,
    string Origin,
    string VerifierId,
    string? ProviderId = null,
    string? ProviderVersion = null,
    VerifiedBindingArtifact? Provider = null);

/// <summary>
/// External implementation must verify the method from compiled/source-owned symbols,
/// not merely echo the selector or certify its own generated output.
/// </summary>
public interface IIndependentBindingSourceVerifier
{
    IndependentBindingSourceVerification? Verify(
        HardwareBindingEntry binding, HwSourceClosure requestedClosure,
        CancellationToken cancellationToken);
}

/// <summary>
/// Typed refusal from a Core-owned, independently re-derived source verifier.
/// The P02 resolver always returns Refused on this exception (no success receipt).
/// </summary>
public sealed class IndependentBindingSourceRefusal(string code, string reason)
    : Exception(code + ": " + reason)
{
    public string Code { get; } = code;
}

public static class IndependentBindingSourceDiagnosticCodes
{
    public const string UnpinnedCapture = "HWB0311";
    public const string PePdbMismatch = "HWB0312";
    public const string OwnedGraphMismatch = "HWB0313";
    public const string CscOptionsMismatch = "HWB0314";
}

public sealed record BindingEvidenceInput(string Name, string Sha256);

/// <summary>
/// Raw immutable evidence plus metadata read from a content-addressed path.
/// Untrusted 'PASS' JSON is never a verification receipt.
/// </summary>
public sealed record IndependentBindingEvidence(
    string EvidenceId,
    string Stage,
    string Origin,
    string ToolId,
    string ToolVersion,
    string ToolDigest,
    string BindingId,
    string ManifestDigest,
    string LockDigest,
    string TargetDigest,
    string SourceDigest,
    string SourceSymbolDigest,
    string SemanticContractDigest,
    string ImplementationDigest,
    string HwirDigest,
    string RtlDigest,
    string ToolchainDigest,
    string PayloadPath,
    string PayloadDigest,
    ReadOnlyMemory<byte> Payload,
    IReadOnlyList<BindingEvidenceInput> DeterministicInputs,
    VerifiedBindingArtifact SourceFile,
    VerifiedBindingArtifact HwirArtifact,
    VerifiedBindingArtifact RtlArtifact,
    VerifiedBindingArtifact ToolBinary,
    HwTargetDescription Target,
    ReadOnlyMemory<byte> CanonicalManifestBytes,
    ReadOnlyMemory<byte> CanonicalLockBytes);

/// <summary>Reader must obtain actual immutable bytes; no built-in file I/O or network trust is assumed.</summary>
public interface IBindingEvidenceArtifactReader
{
    IndependentBindingEvidence? Read(HwEvidenceReference reference);
}

/// <summary>
/// Result of an EXTERNAL verification operation. Only a trusted independent verifier
/// may issue this result; Bindings never constructs success receipts or signatures.
/// </summary>
public sealed record IndependentEvidenceReceipt(
    bool Passed,
    string EvidenceId,
    string Stage,
    string PayloadDigest,
    string LockDigest,
    string TargetDigest,
    string ToolDigest,
    string ToolVersion,
    string VerifierId,
    string VerifierOrigin);

public interface IIndependentBindingEvidenceVerifier
{
    IndependentEvidenceReceipt? Verify(
        HardwareBindingEntry binding, HardwareBindingsLock bindingLock,
        HwEvidenceReference reference, IndependentBindingEvidence evidence);
}

public sealed record BindingEvidenceGateResult(
    HwAdmissionVerdict Verdict, IReadOnlyList<HwDiagnostic> Diagnostics);
