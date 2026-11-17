// Data-only external artifact candidates. Tool execution and independent proof authority
// remain outside Studio publication.
namespace CircuitWeave.Visualization.Publishing.External;

/// <summary>Producer-declared raw output identity; this is not evidence of equivalence.</summary>
public sealed record ExternalToolPublicationItem(string Role, string RelativePath,
    string Sha256, string? FormatVersion, string? ProofScopeId);

/// <summary>
/// Native executable identity recorded by the approved upstream producer.
/// This bridge validates its shape, not the bytes of an unprovided executable.
/// </summary>
public sealed record ExternalNativeToolPin(string ToolId, string Version,
    string ExecutableSha256, string SpdxLicense, string DistributionPolicy);

/// <summary>Already-produced bytes; never a filesystem path to execute or open.</summary>
public sealed record ExternalRawPublicationArtifact(ExternalToolPublicationItem Identity,
    long ByteLength, byte[] Bytes, ExternalNativeToolPin Tool,
    string Disposition = "candidateUnqualified", bool Verified = false);

/// <summary>One exact backend RTL input dependency.</summary>
public sealed record ExternalRtlPublicationPin(string RelativePath, string Sha256);

/// <summary>
/// Reference only. No attestation bytes are loaded, and no signature or scope is verified.
/// </summary>
public sealed record ExternalIndependentAttestationLink(string AuthorityId,
    string RelativePath, string Sha256);

/// <summary>Data-only formal candidate declaration; never an accepted proof.</summary>
public sealed record ExternalFormalArtifactLink(string ArtifactId, string Sha256);
public sealed record ExternalFormalWitnessLink(string ArtifactId, string Sha256,
    long ByteLength, string PropertyId);
public sealed record ExternalFormalRunCandidate(string SchemaVersion, string ProjectId,
    string BuildId, string ToolId, string ToolVersion, string ToolExecutableSha256,
    string ProofScopeId, string Mode, string Engine, string TopModule,
    string PropertySetSha256, IReadOnlyList<string> PropertyIds,
    IReadOnlyList<string> AssumptionIds, string? MutationSuiteSha256,
    string ClaimedStatus, int ExitCode, string SourceDigest,
    string BindingsLockDigest, string HwirDigest, string TargetDigest,
    string ToolchainDigest, IReadOnlyList<ExternalFormalArtifactLink> ReferenceRtlArtifacts,
    IReadOnlyList<ExternalFormalArtifactLink> ImplementationRtlArtifacts,
    string ReportArtifactId, string ReportSha256, long ReportByteLength,
    IReadOnlyList<ExternalFormalWitnessLink> Witnesses,
    string Disposition = "candidateUnqualified");

/// <summary>
/// The exact compile identity and raw-tool graph to bind to a single publication.
/// Project/build/source/lock/HWIR/RTL/target/toolchain pins must match the compiler
/// result at publication time; status strings cannot change the disposition.
/// </summary>
public sealed record ExternalPublicationBatch(
    string ProjectId, string BuildId, string SourceDigest,
    string BindingsLockDigest, string HwirDigest, string TargetDigest,
    string ToolchainDigest, IReadOnlyList<ExternalRtlPublicationPin> Rtl,
    IReadOnlyList<ExternalRawPublicationArtifact> Artifacts,
    ExternalIndependentAttestationLink? IndependentAttestation = null,
    IReadOnlyList<ExternalFormalRunCandidate>? FormalRuns = null);

/// <summary>Metadata description only; validates identity but cannot accept proof.</summary>
public interface IExternalToolPublicationProjection
{
    IReadOnlyList<ExternalToolPublicationItem> Describe(
        string CompiledSnapshotDigest, IReadOnlyList<ExternalToolPublicationItem> candidates);
}
