using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.IP;

public sealed record HardwareIpQuery(HwHardwareContract Requirement, HwTargetDescription Target,
    bool RequireIndependentEquivalence);
public sealed record HardwareIpCandidate(string Provider, string Version, string CoreId,
    string TopModule, string LicenseSpdx, HwHardwareContract ProvidedContract,
    string SourceDigest, IReadOnlyList<string> Dependencies)
{
    // An IP-local extension; does not modify shared Contracts, HWIR or Bindings.
    // Presence of this metadata alone is NOT proof of equivalence.
    public IpCandidateQualification? Qualification { get; init; }
}
public sealed record HardwareIpCompatibility(
    bool Functional, bool Temporal, bool Structural, bool Technology, bool License, bool Evidence,
    IReadOnlyList<HwDiagnostic> Diagnostics)
{
    public bool Accepted => Functional && Temporal && Structural && Technology && License && Evidence;
}
public sealed record HardwareResolvedIp(HardwareIpCandidate Candidate, string LockDigest,
    string WrapperModule, IReadOnlyList<HwEvidenceReference> Evidence);
public sealed record HardwareIpProviderLock(string Provider, string Version, string CoreId,
    string SourceDigest, string LicenseSpdx, IReadOnlyList<string> DependencyDigests);

public sealed record IpDependencyPin(string Id, string Version, string Sha256);
public sealed record IpDependencyPayload(string Id, string Version, ReadOnlyMemory<byte> Bytes);
/// <summary>Explicit locally obtained bytes. No network, implicit file lookup, or path resolution.</summary>
public sealed record IpLocalArtifactBundle(ReadOnlyMemory<byte> SourceBytes,
    IReadOnlyList<IpDependencyPayload> Dependencies);
public sealed record IpTargetPin(string Name, string Family, string Backend, string Technology,
    string ToolchainDigest);
public sealed record IpLocalManifest(string SchemaVersion, string Provider, string Version,
    string CoreId, string TopModule, string LicenseSpdx, HwHardwareContract Contract,
    string SourceDigest, IReadOnlyList<IpDependencyPin> Dependencies,
    IpTargetPin Target, IReadOnlyList<HwEvidenceReference> EvidencePins);
public sealed record IpCandidateQualification(IpLocalManifest Manifest, string ManifestDigest);
public sealed record IpQualifiedProviderLock(string SchemaVersion, string ManifestDigest,
    HardwareIpProviderLock Provider, IpTargetPin Target, IReadOnlyList<IpDependencyPin> Dependencies,
    IReadOnlyList<HwEvidenceReference> Evidence);

/// <summary>The implementation MUST independently check the evidence payload and its
/// source/RTL/target linkage; an evidence reference alone is not an attestation.</summary>
public interface IHardwareIpEvidenceAuthority
{
    bool IsVerified(HwEvidenceReference evidence, IpLocalManifest manifest, HwTargetDescription target);
}

public static class IpDiagnosticCodes
{
    public const string InvalidManifest = "IP1101";
    public const string UnknownField = "IP1102";
    public const string InvalidDigest = "IP1103";
    public const string UnknownLicense = "IP1104";
    public const string UnsupportedTarget = "IP1105";
    public const string ProviderUnavailable = "IP1106";
    public const string UnknownProvider = "IP1107";
    public const string DuplicateProvider = "IP1108";
    public const string SemanticMismatch = "IP1110";
    public const string PortMismatch = "IP1111";
    public const string TimingMismatch = "IP1112";
    public const string ResetMismatch = "IP1113";
    public const string MemoryMismatch = "IP1114";
    public const string UnrepresentableHandshake = "IP1115";
    public const string UnrepresentableClockEdge = "IP1116";
    public const string UnrepresentableCollision = "IP1117";
    public const string SourceMismatch = "IP1118";
    public const string DependencyMismatch = "IP1119";
    public const string ManifestMismatch = "IP1120";
    public const string EvidenceRequired = "IP1121";
    public const string EvidenceMismatch = "IP1122";
    public const string EvidenceUnverified = "IP1123";
    public const string LockMismatch = "IP1124";
    public const string CatalogMismatch = "IP1125";
}

public sealed class IpQualificationException(string code, string message) : InvalidOperationException(message)
{
    public string Code { get; } = code;
    public HwDiagnostic Diagnostic => new(Code, HwDiagnosticSeverity.Error, Message);
}

public interface IHardwareIpProvider
{
    string ProviderId { get; }
    IReadOnlyList<HardwareIpCandidate> Query(HardwareIpQuery query);
    HardwareResolvedIp Resolve(HardwareIpCandidate candidate, HwTargetDescription target);
}
public interface IHardwareIpCompatibilityChecker
{
    HardwareIpCompatibility Compare(HwHardwareContract expected, HardwareIpCandidate candidate,
        HwTargetDescription target, IReadOnlyList<HwEvidenceReference> evidence);
}
public interface IHardwareIpProviderRegistry
{
    IHardwareIpProvider Resolve(string providerId);
}

/// <summary>Strict comparison of representable metadata. An injected, independent evidence
/// authority must attest the referenced proof; the default always refuses evidence.</summary>
public sealed class FailClosedIpCompatibilityChecker(IHardwareIpEvidenceAuthority? authority = null)
    : IHardwareIpCompatibilityChecker
{
    public HardwareIpCompatibility Compare(HwHardwareContract expected, HardwareIpCandidate candidate,
        HwTargetDescription target, IReadOnlyList<HwEvidenceReference> evidence)
        => IpCompatibilityEngine.Compare(expected, candidate, target, evidence, authority);
}
