using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Research-only, versioned bridge fixture for evaluating a future P06→P02
/// adapter. This is intentionally internal and is not wired to the production
/// coordinator or any admission gate. Its content hash is only a proposed P02
/// payload digest; it cannot grant admission or authenticate a signer.
/// </summary>
internal static class P06P02ReceiptMappingV1
{
    public const string Schema = "cw.p06-p02.receipt-map/v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public sealed record Receipt(
        string Schema,
        string BindingId,
        string SourceSymbolSha256,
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
        string RawOutputPayloadBase64,
        string ArtifactSetSha256,
        string ToolBinarySha256,
        string ToolVersion,
        string AuthorityId,
        string AuthorityEvidenceSha256,
        string AuthorityEvidenceBase64,
        VerificationEvidence P06Evidence);

    public sealed record MappedReceipt(HwEvidenceReference Reference, byte[] Payload,
        Receipt Descriptor);

    /// <summary>
    /// Maps one passed P06 stage into a research receipt reference. The result
    /// must never bypass the normal P02 reader/verifier and is not production-ready.
    /// </summary>
    public static MappedReceipt Map(VerificationEvidence evidence, string bindingId,
        string sourceSymbolSha256, ReadOnlySpan<byte> rawOutputPayload,
        ReadOnlySpan<byte> authorityEvidencePayload, string artifactRoot,
        IReadOnlyList<VerificationRtlFile> artifacts, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Disposition != VerificationDisposition.Passed ||
            evidence.Stage is VerificationStage.SourceIdentity or VerificationStage.HardwareAdmission or VerificationStage.CanonicalHwir ||
            evidence.ArtifactDigest is null ||
            string.IsNullOrWhiteSpace(bindingId) || !IsSha256(sourceSymbolSha256) ||
            !ImmutableVerificationEvidence.IsAuthenticId(evidence) ||
            string.IsNullOrWhiteSpace(evidence.EvidenceId) ||
            string.IsNullOrWhiteSpace(evidence.ToolVersion) ||
            string.IsNullOrWhiteSpace(evidence.AuthorityId) ||
            authorityEvidencePayload.IsEmpty ||
            Sha256(authorityEvidencePayload) != evidence.AuthorityEvidenceSha256)
            throw new InvalidOperationException("Only passed P06 stages with output artifacts and authority references can be mapped.");

        if (rawOutputPayload.IsEmpty || rawOutputPayload.Length > 16_777_216)
            throw new InvalidOperationException("Raw P06 output bytes are absent, oversized, or do not match the retained evidence.");
        string rawOutputSha256 = Sha256(rawOutputPayload);
        if (
            !rawOutputPayload.SequenceEqual(evidence.RawOutputPayload) ||
            evidence.OutputSha256 != rawOutputSha256)
            throw new InvalidOperationException("Raw P06 output bytes are absent, oversized, or do not match the retained evidence.");
        string artifactSetSha256 = HashFiles(artifactRoot, artifacts, cancellationToken);
        if (evidence.ArtifactDigest != artifactSetSha256)
            throw new InvalidOperationException("P06 raw output or ordered artifact-set digest changed before P02 mapping.");

        Receipt descriptor = new(
            Schema,
            bindingId,
            sourceSymbolSha256,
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
            Convert.ToBase64String(rawOutputPayload),
            artifactSetSha256,
            evidence.ToolBinarySha256,
            evidence.ToolVersion,
            evidence.AuthorityId,
            evidence.AuthorityEvidenceSha256 ?? "",
            Convert.ToBase64String(authorityEvidencePayload),
            evidence);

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
        HwEvidenceReference reference = new HwEvidenceReference(evidence.EvidenceId, payloadDigest,
            Level(evidence.Stage), evidence.SourceDigest, evidence.HwirDigest,
            evidence.RtlDigest, evidence.ToolchainDigest);
        return new MappedReceipt(reference, payload, descriptor);
    }

    public static Receipt ReadAndValidate(ReadOnlySpan<byte> payload, HwEvidenceReference reference,
        string expectedBindingId, string expectedSourceSymbolSha256)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (payload.IsEmpty || !IsSha256(reference.Digest) || Sha256(payload) != reference.Digest)
            throw new InvalidOperationException("P02 reference must pin the exact mapping payload bytes.");
        Receipt? descriptor = JsonSerializer.Deserialize<Receipt>(payload, JsonOptions);
        if (descriptor is null ||
            !payload.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(descriptor, JsonOptions)) ||
            descriptor.Schema != Schema || descriptor.BindingId != expectedBindingId ||
            descriptor.SourceSymbolSha256 != expectedSourceSymbolSha256 ||
            descriptor.EvidenceId != reference.EvidenceId ||
            descriptor.SourceSha256 != reference.SourceDigest ||
            descriptor.HwirSha256 != reference.HwirDigest ||
            descriptor.RtlSha256 != reference.RtlDigest ||
            descriptor.ToolchainSha256 != reference.ToolchainDigest ||
            descriptor.Disposition != VerificationDisposition.Passed.ToString() ||
            !Enum.TryParse(descriptor.Stage, ignoreCase: false, out VerificationStage stage) ||
            !Enum.IsDefined(stage) || Enum.GetName(stage) != descriptor.Stage || !IsMappableStage(stage) ||
            Level(stage) != reference.Level ||
            !ImmutableVerificationEvidence.IsAuthenticId(descriptor.P06Evidence) ||
            descriptor.P06Evidence.EvidenceId != descriptor.EvidenceId ||
            descriptor.P06Evidence.Stage != stage ||
            descriptor.P06Evidence.Disposition != VerificationDisposition.Passed ||
            descriptor.P06Evidence.SourceDigest != descriptor.SourceSha256 ||
            descriptor.P06Evidence.HwirDigest != descriptor.HwirSha256 ||
            descriptor.P06Evidence.RtlDigest != descriptor.RtlSha256 ||
            descriptor.P06Evidence.ToolchainDigest != descriptor.ToolchainSha256 ||
            descriptor.P06Evidence.TargetDigest != descriptor.TargetSha256 ||
            descriptor.P06Evidence.LockDigest != descriptor.LockSha256 ||
            descriptor.P06Evidence.InputSha256 != descriptor.InputSha256 ||
            descriptor.P06Evidence.ToolBinarySha256 != descriptor.ToolBinarySha256 ||
            descriptor.P06Evidence.OutputSha256 != descriptor.RawOutputSha256 ||
            !IsRawOutputPayloadValid(descriptor.RawOutputPayloadBase64, descriptor.RawOutputSha256) ||
            descriptor.P06Evidence.ArtifactDigest != descriptor.ArtifactSetSha256 ||
            descriptor.P06Evidence.AuthorityId != descriptor.AuthorityId ||
            descriptor.P06Evidence.AuthorityEvidenceSha256 != descriptor.AuthorityEvidenceSha256 ||
            !IsSha256(descriptor.AuthorityEvidenceSha256) ||
            !IsSha256(descriptor.SourceSymbolSha256) ||
            !IsAuthorityPayloadValid(descriptor.AuthorityEvidenceBase64, descriptor.AuthorityEvidenceSha256))
            throw new InvalidOperationException("Receipt mapping identity, scope, or status does not match the P02 reference.");
        return descriptor;
    }

    private static bool IsMappableStage(VerificationStage stage) => stage is
        VerificationStage.GoldenVectors or VerificationStage.RtlSimulation or
        VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence or
        VerificationStage.CycleEquivalence or VerificationStage.RetireTraceEquivalence or
        VerificationStage.Synthesis or VerificationStage.TimingAndArea;

    private static bool IsAuthorityPayloadValid(string base64, string sha256)
    {
        try { return Sha256(Convert.FromBase64String(base64)) == sha256; }
        catch (FormatException) { return false; }
    }

    private static bool IsRawOutputPayloadValid(string base64, string sha256)
    {
        if (base64 is null || base64.Length is < 1 or > 22_369_624) return false;
        try
        {
            byte[] bytes = Convert.FromBase64String(base64);
            return bytes.Length is > 0 and <= 16_777_216 && Sha256(bytes) == sha256;
        }
        catch (FormatException) { return false; }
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

    private static string HashFiles(string root, IReadOnlyList<VerificationRtlFile> artifacts,
        CancellationToken cancellationToken)
    {
        StringComparer pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (string.IsNullOrWhiteSpace(root) || artifacts is null || artifacts.Count is < 1 or > 128 ||
            artifacts.Any(x => x is null || string.IsNullOrWhiteSpace(x.RelativePath) || !IsSha256(x.Sha256)) ||
            artifacts.Select(x => x.RelativePath).Distinct(pathComparer).Count() != artifacts.Count)
            throw new InvalidOperationException("Bounded, unique artifact pins are required.");
        string fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot) || HasReparseAncestor(fullRoot))
            throw new InvalidOperationException("Artifact root is missing or redirected.");
        string prefix = fullRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        StringBuilder canonical = new();
        foreach (VerificationRtlFile artifact in artifacts.OrderBy(x => x.RelativePath, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Path.IsPathRooted(artifact.RelativePath) || artifact.RelativePath.Split('/', '\\')
                    .Any(part => part is "" or "." or ".."))
                throw new InvalidOperationException("Artifact path is not a confined relative path.");
            string path = Path.GetFullPath(Path.Combine(fullRoot, artifact.RelativePath));
            if (!path.StartsWith(prefix, StringComparison.Ordinal) || !File.Exists(path) ||
                HasReparseAncestor(Path.GetDirectoryName(path)!) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                new FileInfo(path).Length > 32 * 1024 * 1024)
                throw new InvalidOperationException("Artifact is missing, redirected, or outside its root.");
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long initialLength = stream.Length;
            if (initialLength > 32 * 1024 * 1024)
                throw new InvalidOperationException("Artifact is missing, redirected, or outside its root.");
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[8192];
            long total = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = stream.Read(buffer);
                if (count == 0) break;
                total += count;
                if (total > 32 * 1024 * 1024)
                    throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
                hash.AppendData(buffer, 0, count);
            }
            if (total != initialLength || stream.Length != initialLength)
                throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
            cancellationToken.ThrowIfCancellationRequested();
            string actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (actual != artifact.Sha256)
                throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
            canonical.Append(artifact.RelativePath).Append('\0').Append(artifact.Sha256).Append('\n');
        }
        return ImmutableVerificationEvidence.HashText(canonical.ToString());
    }

    private static bool HasReparseAncestor(string path)
    {
        string? current = Path.GetFullPath(path);
        while (current is not null)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
            current = Path.GetDirectoryName(current);
        }
        return false;
    }
}
