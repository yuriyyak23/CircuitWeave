using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Externally issued stage/oracle qualification. A signed claim is only admissible
/// when the independently controlled public key is configured by Core operators.
/// Private keys and issuer qualification policy never belong to artifact bundles.
/// </summary>
public sealed record SignedVerificationAuthorityDocument(
    string SchemaVersion, string Kind, string AuthorityId,
    string BindingId, string Stage, string SourceDigest, string SourceSymbolDigest,
    string LockDigest, string OracleSourceDigest, string HwirDigest,
    string RtlDigest, string TargetDigest, string ToolDigest,
    string ToolchainDigest, string ToolVersion, string ExactCommandLine,
    string ToolOutputDigest, string ArtifactDigest, string Scope, string? Bound,
    string ProofDigest, string OracleAssemblyDigest, string OracleRuntimeType,
    string SignatureBase64)
{
    public const string Schema = "cw.verification.authority/v1";
    private static readonly JsonSerializerOptions Strict = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false
    };

    public byte[] SigningBytes() => Encoding.UTF8.GetBytes(
        "CircuitWeave/verification-authority/v1\n" +
        JsonSerializer.Serialize(this with { SignatureBase64 = "" }, Strict));

    public byte[] CanonicalBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Strict);

    public static SignedVerificationAuthorityDocument? ParseCanonical(byte[] input)
    {
        try
        {
            SignedVerificationAuthorityDocument? record = JsonSerializer.Deserialize<SignedVerificationAuthorityDocument>(input, Strict);
            return record is not null && input.AsSpan().SequenceEqual(record.CanonicalBytes())
                ? record : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

public sealed record VerificationAuthorityFilePair(string ReceiptFile, string ProofFile);

/// <summary>
/// P06's two independent attestation seams. This is a verifier of externally
/// signed authority receipts, not a tool runner, compiler, Golden oracle or solver.
/// A tool output saying "proven" and an artifact hash are never sufficient.
/// </summary>
public sealed class SignedIndependentVerificationGates :
    IIndependentStageAttestationGate, IIndependentOracleProvenanceGate
{
    private const string OracleKey = "oracle-provenance";
    private readonly string publicKeyPem;
    private readonly string authorityId;
    private readonly string? rtlWorkspaceRoot;
    private readonly IReadOnlyDictionary<string, VerificationAuthorityFilePair> files;

    // A missing trusted workspace root is fail-closed, not an implicit trust in
    // metadata-only RTL hashes. Kept optional for existing consumer ABI.
    public SignedIndependentVerificationGates(string publicKeyPem, string authorityId,
        IReadOnlyDictionary<string, VerificationAuthorityFilePair> files,
        string? rtlWorkspaceRoot = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPem);
        ArgumentException.ThrowIfNullOrWhiteSpace(authorityId);
        ArgumentNullException.ThrowIfNull(files);
        using ECDsa key = ECDsa.Create();
        key.ImportFromPem(publicKeyPem);
        if (files.Count is 0 or > 16)
            throw new ArgumentException("Bounded independently owned stage receipt files required.");
        this.publicKeyPem = publicKeyPem;
        this.authorityId = authorityId;
        this.rtlWorkspaceRoot = rtlWorkspaceRoot;
        this.files = files.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
    }

    public Task<QualifiedOracleAttestation?> VerifyAsync(IGoldenHardwareOracle oracle,
        VerificationMaterial material, HardwareBindingEntry binding,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (oracle is null || binding?.Source is null || material is null)
            return Task.FromResult<QualifiedOracleAttestation?>(null);
        try
        {
            CheckedReceipt? signed = ReadVerified(OracleKey, cancellationToken);
            SignedVerificationAuthorityDocument? document = signed?.Claim;
            string assemblyPath = oracle.GetType().Assembly.Location;
            string runtimeType = oracle.GetType().AssemblyQualifiedName ?? "";
            if (document is null || document.Kind != OracleKey ||
                !Path.IsPathFullyQualified(assemblyPath) ||
                !ImmutableVerificationEvidence.IsSha256(document.OracleAssemblyDigest) ||
                document.OracleAssemblyDigest != HashCancellable(
                    FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
                        assemblyPath, 256 * 1024 * 1024, cancellationToken), cancellationToken) ||
                document.OracleRuntimeType != runtimeType ||
                document.ToolDigest != "" || document.ToolVersion != "" ||
                document.ExactCommandLine != "" ||
                document.BindingId != binding.BindingId ||
                document.SourceDigest != ImmutableVerificationEvidence.ReadPinnedFile(material.SourceFile, cancellationToken: cancellationToken) ||
                document.SourceSymbolDigest != binding.Source.SymbolDigest ||
                document.OracleSourceDigest !=
                    ImmutableVerificationEvidence.ReadPinnedFile(material.OracleSourceFile, cancellationToken: cancellationToken) ||
                document.Scope != "exact-golden-method" ||
                document.Bound is not null ||
                !SnapshotMatches(document, material, cancellationToken))
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            cancellationToken.ThrowIfCancellationRequested();
            if (!SnapshotMatches(document, material, cancellationToken))
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            return Task.FromResult<QualifiedOracleAttestation?>(new QualifiedOracleAttestation(
                authorityId, signed!.ReceiptSha256, document.OracleSourceDigest,
                document.BindingId, document.SourceDigest, document.SourceSymbolDigest));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            VerificationRefusal or HardwareBindingLockException or HardwareManifestException or
            ArgumentException or CryptographicException or FormatException)
        {
            return Task.FromResult<QualifiedOracleAttestation?>(null);
        }
    }

    public Task<QualifiedStageAttestation?> VerifyAsync(VerificationStage stage,
        VerificationMaterial material, VerificationToolPin pin, VerificationToolRun run,
        string artifactDigest, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (material is null || pin is null || run is null ||
            !Enum.IsDefined(stage) || !ImmutableVerificationEvidence.IsSha256(artifactDigest))
            return Task.FromResult<QualifiedStageAttestation?>(null);
        try
        {
            CheckedReceipt? signed = ReadVerified(stage.ToString(), cancellationToken);
            SignedVerificationAuthorityDocument? document = signed?.Claim;
            if (document is null || document.Kind != "stage-attestation" ||
                document.Stage != stage.ToString() ||
                document.ArtifactDigest != artifactDigest ||
                document.ToolDigest != pin.Sha256 ||
                document.ToolVersion != pin.Version ||
                document.ExactCommandLine != pin.ExactCommandLine ||
                pin.Arguments is null || pin.Arguments.Count > 128 ||
                pin.Arguments.Any(a => a is null || a.Length > 8192) ||
                document.ExactCommandLine != ImmutableVerificationEvidence.CanonicalCommand(pin) ||
                document.ToolDigest != ImmutableVerificationEvidence.Sha256(
                    FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
                        pin.ExecutablePath, 16 * 1024 * 1024, cancellationToken)) ||
                document.ToolOutputDigest != ImmutableVerificationEvidence.Sha256(run.OutputPayload) ||
                document.ToolOutputDigest != run.OutputSha256 ||
                document.OracleAssemblyDigest != "" ||
                document.OracleRuntimeType != "" ||
                run.ExitCode != 0 || run.ToolVersion != pin.Version ||
                run.ExactCommandLine != pin.ExactCommandLine ||
                document.Scope is null or "" ||
                !OutputArtifactsMatch(run, material, artifactDigest, cancellationToken) ||
                !SnapshotMatches(document, material, cancellationToken))
                return Task.FromResult<QualifiedStageAttestation?>(null);
            cancellationToken.ThrowIfCancellationRequested();
            if (!OutputArtifactsMatch(run, material, artifactDigest, cancellationToken) ||
                !SnapshotMatches(document, material, cancellationToken) ||
                document.ToolOutputDigest != ImmutableVerificationEvidence.Sha256(run.OutputPayload) ||
                document.ToolDigest != ImmutableVerificationEvidence.Sha256(
                    FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
                        pin.ExecutablePath, 16 * 1024 * 1024, cancellationToken)))
                return Task.FromResult<QualifiedStageAttestation?>(null);
            return Task.FromResult<QualifiedStageAttestation?>(new QualifiedStageAttestation(
                stage, authorityId, signed!.ReceiptSha256,
                document.ToolDigest, document.ToolOutputDigest, document.ArtifactDigest,
                document.SourceDigest, document.LockDigest, document.OracleSourceDigest,
                document.HwirDigest, document.RtlDigest, document.TargetDigest,
                document.Scope, document.Bound));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            VerificationRefusal or HardwareBindingLockException or HardwareManifestException or
            ArgumentException or CryptographicException or FormatException)
        {
            return Task.FromResult<QualifiedStageAttestation?>(null);
        }
    }

    private bool SnapshotMatches(SignedVerificationAuthorityDocument claim,
        VerificationMaterial material, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rtlWorkspaceRoot) ||
            !Path.IsPathFullyQualified(rtlWorkspaceRoot) ||
            !Directory.Exists(rtlWorkspaceRoot) ||
            material.Resolutions is null ||
            material.Manifest?.Bindings is null || material.Manifest.Bindings.Count != 1 ||
            material.Target is null || material.RtlFiles is null ||
            material.RtlFiles.Count is 0 or > 128 ||
            material.RtlFiles.Any(x => x is null ||
                !ImmutableVerificationEvidence.IsSha256(x.Sha256)) ||
            material.RtlFiles.Select(x => x.RelativePath).Distinct(StringComparer.Ordinal)
                .Count() != material.RtlFiles.Count ||
            claim.BindingId != material.Manifest.Bindings.Single().BindingId)
            return false;
        // Reject workspace ancestor reparse points as well as leaf/directory
        // symlinks; HashFiles verifies each RTL parent within the root.
        for (string? ancestor = Path.GetFullPath(rtlWorkspaceRoot);
            ancestor is not null; ancestor = Path.GetDirectoryName(ancestor))
            if ((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) != 0)
                return false;
        // P06 already owns the bounded read/ordinal path and symlink verifier.
        // Do not certify a caller-provided list without re-reading on-disk RTL.
        string currentRtlSet = ImmutableVerificationEvidence.HashFiles(
            rtlWorkspaceRoot, material.RtlFiles, cancellationToken: cancellationToken);
        string lockJson = ImmutableVerificationEvidence.ReadBoundedUtf8Text(material.LockFile, cancellationToken: cancellationToken);
        HardwareBindingsLock bindingLock = HardwareBindingLockCodec.Parse(lockJson);
        if (lockJson != HardwareBindingLockCodec.CanonicalJson(bindingLock))
            return false;
        HardwareBindingLockCodec.RequireCurrent(bindingLock,
            material.Manifest, material.Resolutions, material.Target);
        string lockDigest = ImmutableVerificationEvidence.ReadPinnedFile(material.LockFile, cancellationToken: cancellationToken);
        return claim.SourceDigest == ImmutableVerificationEvidence.ReadPinnedFile(material.SourceFile, cancellationToken: cancellationToken) &&
            claim.LockDigest == lockDigest &&
            claim.OracleSourceDigest ==
                ImmutableVerificationEvidence.ReadPinnedFile(material.OracleSourceFile, cancellationToken: cancellationToken) &&
            claim.HwirDigest == ImmutableVerificationEvidence.ReadPinnedFile(material.HwirFile, cancellationToken: cancellationToken) &&
            claim.RtlDigest == currentRtlSet &&
            claim.TargetDigest == BindingResolutionDigests.Target(material.Target) &&
            claim.TargetDigest == bindingLock.TargetDigest &&
            claim.ToolchainDigest == bindingLock.ToolchainDigest &&
            claim.SourceSymbolDigest == material.Manifest.Bindings[0].Source.SymbolDigest;
    }

    private bool OutputArtifactsMatch(VerificationToolRun run,
        VerificationMaterial material, string artifactDigest, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rtlWorkspaceRoot) ||
            material.RtlFiles is null || run.OutputArtifacts is null || run.OutputArtifacts.Count is 0 or > 128 ||
            run.OutputArtifacts.Any(output => output is null ||
                material.RtlFiles.Any(input =>
                    input.RelativePath == output.RelativePath ||
                    input.Sha256 == output.Sha256)))
            return false;
        // Re-hash every independent output from the trusted owned workspace,
        // not the asserted SHA in an untrusted VerificationToolRun.
        return ImmutableVerificationEvidence.HashFiles(rtlWorkspaceRoot, run.OutputArtifacts, cancellationToken: cancellationToken)
            == artifactDigest;
    }

    private sealed record CheckedReceipt(
        SignedVerificationAuthorityDocument Claim, string ReceiptSha256);

    private static string HashCancellable(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(bytes.Length, 64 * 1024);
            hash.AppendData(bytes[..count]);
            bytes = bytes[count..];
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private CheckedReceipt? ReadVerified(string key,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!files.TryGetValue(key, out VerificationAuthorityFilePair? paths))
            return null;
        byte[] receipt = FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
            paths.ReceiptFile, 64 * 1024, cancellationToken);
        SignedVerificationAuthorityDocument? claim = SignedVerificationAuthorityDocument.ParseCanonical(receipt);
        if (claim is null || claim.SchemaVersion != SignedVerificationAuthorityDocument.Schema ||
            claim.AuthorityId != authorityId || claim.Stage != key ||
            !ImmutableVerificationEvidence.IsSha256(claim.ProofDigest) ||
            !ImmutableVerificationEvidence.IsSha256(claim.SourceDigest) ||
            !ImmutableVerificationEvidence.IsSha256(claim.RtlDigest))
            return null;
        byte[] proof = FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
            paths.ProofFile, 16 * 1024 * 1024, cancellationToken);
        if (ImmutableVerificationEvidence.Sha256(proof) != claim.ProofDigest ||
            proof.AsSpan().SequenceEqual("PASS"u8) ||
            proof.AsSpan().SequenceEqual("{\"result\":\"PASS\"}"u8))
            return null;
        cancellationToken.ThrowIfCancellationRequested();
        byte[] signature = Convert.FromBase64String(claim.SignatureBase64);
        using ECDsa publicKey = ECDsa.Create();
        publicKey.ImportFromPem(publicKeyPem);
        return publicKey.VerifyData(claim.SigningBytes(), signature,
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            ? new CheckedReceipt(claim, ImmutableVerificationEvidence.Sha256(receipt))
            : null;
    }
}
