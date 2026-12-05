using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Versioned, deterministic bridge payload for a separately reviewed P06→P02
/// adapter. Its content hash is the P02 raw-payload digest; ArtifactSetSha256
/// remains the independent ordered file-set digest. This mapper grants no
/// admission and does not authenticate the authority fields it carries.
/// </summary>
public static class P06P02ReceiptMappingV1
{
    public const string Schema = "cw.p06-p02.receipt-map/v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public sealed record Receipt(
        string Schema,
        string EvidenceId,
        string Stage,
        string Disposition,
        string SourceSha256,
        string HwirSha256,
        string RtlSha256,
        string ToolchainSha256,
        string TargetSha256,
        string LockSha256,
        string InputSha256,
        string RawOutputSha256,
        string ArtifactSetSha256,
        string ToolBinarySha256,
        string ToolVersion,
        string AuthorityId,
        string AuthorityEvidenceSha256);

    public sealed record MappedReceipt(HwEvidenceReference Reference, byte[] Payload,
        Receipt Descriptor);

    /// <summary>
    /// Maps one passed, qualified P06 stage into a content-addressed P02 receipt
    /// reference. Caller must persist Payload at Reference.Digest and provide it
    /// to the normal P02 reader/verifier; this function is not that verifier.
    /// </summary>
    public static MappedReceipt Map(VerificationEvidence evidence, ReadOnlySpan<byte> rawOutputPayload,
        string artifactRoot, IReadOnlyList<VerificationRtlFile> artifacts)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Disposition != VerificationDisposition.Passed ||
            evidence.Stage is VerificationStage.SourceIdentity or VerificationStage.HardwareAdmission or VerificationStage.CanonicalHwir ||
            evidence.ArtifactDigest is null ||
            string.IsNullOrWhiteSpace(evidence.EvidenceId) ||
            string.IsNullOrWhiteSpace(evidence.ToolVersion) ||
            string.IsNullOrWhiteSpace(evidence.AuthorityId))
            throw new InvalidOperationException("Only passed P06 stages with output artifacts and independent authority can be mapped.");

        string rawOutputSha256 = Sha256(rawOutputPayload);
        string artifactSetSha256 = HashFiles(artifactRoot, artifacts);
        if (evidence.OutputSha256 != rawOutputSha256 || evidence.ArtifactDigest != artifactSetSha256)
            throw new InvalidOperationException("P06 raw output or ordered artifact-set digest changed before P02 mapping.");

        Receipt descriptor = new(
            Schema,
            evidence.EvidenceId,
            evidence.Stage.ToString(),
            evidence.Disposition.ToString(),
            evidence.SourceDigest,
            evidence.HwirDigest,
            evidence.RtlDigest,
            evidence.ToolchainDigest,
            evidence.TargetDigest,
            evidence.LockDigest,
            evidence.InputSha256,
            rawOutputSha256,
            artifactSetSha256,
            evidence.ToolBinarySha256,
            evidence.ToolVersion,
            evidence.AuthorityId,
            evidence.AuthorityEvidenceSha256 ?? "");

        foreach (string digest in new[]
        {
            descriptor.SourceSha256, descriptor.HwirSha256, descriptor.RtlSha256,
            descriptor.ToolchainSha256, descriptor.TargetSha256, descriptor.LockSha256,
            descriptor.InputSha256, descriptor.RawOutputSha256, descriptor.ArtifactSetSha256,
            descriptor.ToolBinarySha256, descriptor.AuthorityEvidenceSha256
        })
            if (!IsSha256(digest))
                throw new InvalidOperationException("P06 receipt mapping requires complete SHA-256 pins.");

        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(descriptor, JsonOptions);
        string payloadDigest = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var reference = new HwEvidenceReference(evidence.EvidenceId, payloadDigest,
            Level(evidence.Stage), evidence.SourceDigest, evidence.HwirDigest,
            evidence.RtlDigest, evidence.ToolchainDigest);
        return new MappedReceipt(reference, payload, descriptor);
    }

    public static Receipt ReadAndValidate(ReadOnlySpan<byte> payload, HwEvidenceReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (payload.IsEmpty || !IsSha256(reference.Digest) || Sha256(payload) != reference.Digest)
            throw new InvalidOperationException("P02 reference must pin the exact mapping payload bytes.");
        Receipt? descriptor = JsonSerializer.Deserialize<Receipt>(payload, JsonOptions);
        if (descriptor is null || descriptor.Schema != Schema ||
            descriptor.EvidenceId != reference.EvidenceId ||
            descriptor.SourceSha256 != reference.SourceDigest ||
            descriptor.HwirSha256 != reference.HwirDigest ||
            descriptor.RtlSha256 != reference.RtlDigest ||
            descriptor.ToolchainSha256 != reference.ToolchainDigest ||
            descriptor.Disposition != VerificationDisposition.Passed.ToString() ||
            !Enum.TryParse(descriptor.Stage, out VerificationStage stage) ||
            Level(stage) != reference.Level)
            throw new InvalidOperationException("Receipt mapping identity, scope, or status does not match the P02 reference.");
        return descriptor;
    }

    private static HwProofLevel Level(VerificationStage stage) => stage switch
    {
        VerificationStage.GoldenVectors or VerificationStage.RtlSimulation or
        VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence or
        VerificationStage.Synthesis or VerificationStage.TimingAndArea => HwProofLevel.Functional,
        VerificationStage.CycleEquivalence => HwProofLevel.CycleAccurate,
        VerificationStage.RetireTraceEquivalence => HwProofLevel.Architectural,
        _ => HwProofLevel.SyntaxOnly
    };

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string HashFiles(string root, IReadOnlyList<VerificationRtlFile> artifacts)
    {
        if (string.IsNullOrWhiteSpace(root) || artifacts is null || artifacts.Count is < 1 or > 128 ||
            artifacts.Any(x => x is null || string.IsNullOrWhiteSpace(x.RelativePath) || !IsSha256(x.Sha256)) ||
            artifacts.Select(x => x.RelativePath).Distinct(StringComparer.Ordinal).Count() != artifacts.Count)
            throw new InvalidOperationException("Bounded, unique artifact pins are required.");
        string fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot) || (File.GetAttributes(fullRoot) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Artifact root is missing or redirected.");
        string prefix = fullRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        StringBuilder canonical = new();
        foreach (VerificationRtlFile artifact in artifacts.OrderBy(x => x.RelativePath, StringComparer.Ordinal))
        {
            if (Path.IsPathRooted(artifact.RelativePath) || artifact.RelativePath.Split('/', '\\')
                    .Any(part => part is "" or "." or ".."))
                throw new InvalidOperationException("Artifact path is not a confined relative path.");
            string path = Path.GetFullPath(Path.Combine(fullRoot, artifact.RelativePath));
            if (!path.StartsWith(prefix, StringComparison.Ordinal) || !File.Exists(path) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Artifact is missing, redirected, or outside its root.");
            string actual = Sha256(File.ReadAllBytes(path));
            if (actual != artifact.Sha256)
                throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
            canonical.Append(artifact.RelativePath).Append('\0').Append(artifact.Sha256).Append('\n');
        }
        return ImmutableVerificationEvidence.HashText(canonical.ToString());
    }
}
