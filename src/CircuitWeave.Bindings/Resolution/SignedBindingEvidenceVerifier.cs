using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings.Resolution;

/// <summary>
/// Immutable, externally issued authority receipt. No PASS flag or in-bundle public
/// key is accepted. The trusted issuer must independently review the actual proof
/// artifact and exact source/target/tool scope before signing.
/// </summary>
public sealed record SignedBindingEvidenceAuthorityReceipt(
    string SchemaVersion, string AuthorityId, string AuthorityOrigin,
    string EvidenceId, string Stage, string BindingId,
    string PayloadDigest, string ManifestDigest, string LockDigest,
    string TargetDigest, string SourceDigest, string SourceSymbolDigest,
    string SemanticContractDigest, string ImplementationDigest,
    string HwirDigest, string RtlDigest, string ToolchainDigest,
    string ToolDigest, string ToolVersion, string ProofDigest,
    string Scope, string SignatureBase64)
{
    public const string Schema = "cw.binding.authority/v1";
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowTrailingCommas = false
    };

    public static SignedBindingEvidenceAuthorityReceipt Unsigned(
        IndependentBindingEvidence evidence, string authorityId,
        string authorityOrigin, string proofDigest, string scope) =>
        new(Schema, authorityId, authorityOrigin, evidence.EvidenceId,
            evidence.Stage, evidence.BindingId, evidence.PayloadDigest,
            evidence.ManifestDigest, evidence.LockDigest, evidence.TargetDigest,
            evidence.SourceDigest, evidence.SourceSymbolDigest,
            evidence.SemanticContractDigest, evidence.ImplementationDigest,
            evidence.HwirDigest, evidence.RtlDigest, evidence.ToolchainDigest,
            evidence.ToolDigest, evidence.ToolVersion, proofDigest, scope, "");

    /// <summary>
    /// Domain-separated, deterministic message signed by an OUTSIDE P02 authority.
    /// The caller must never sign its own evidence or persist private keys in artifacts.
    /// </summary>
    public byte[] SigningBytes() => Encoding.UTF8.GetBytes(
        "CircuitWeave/binding-authority/v1\n" +
        JsonSerializer.Serialize(this with { SignatureBase64 = "" }, Strict));

    public byte[] CanonicalBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Strict);

    public static SignedBindingEvidenceAuthorityReceipt? ParseCanonical(byte[] bytes)
    {
        try
        {
            SignedBindingEvidenceAuthorityReceipt? result =
                JsonSerializer.Deserialize<SignedBindingEvidenceAuthorityReceipt>(bytes, Strict);
            return result is not null && bytes.AsSpan().SequenceEqual(result.CanonicalBytes())
                ? result : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>Authority receipts/proof artifacts are supplied from a separately owned trust root.</summary>
public sealed record BindingEvidenceAuthorityFiles(string ReceiptFile, string ProofFile);

/// <summary>
/// Production P02 consumer for externally signed independent authority decisions.
/// The public key is injected from approved configuration, NEVER read from the proof
/// bundle; the private signing key and proof validator are outside CircuitWeave Core.
/// Cryptographic receipt validation is not itself a formal solver or oracle.
/// </summary>
public sealed class SignedBindingEvidenceVerifier : IIndependentBindingEvidenceVerifier
{
    private readonly FileSystemBindingEvidenceArtifactReader reader;
    private readonly string trustedPublicKeyPem;
    private readonly string authorityId;
    private readonly string authorityOrigin;
    private readonly IReadOnlyDictionary<string, BindingEvidenceAuthorityFiles> files;

    public SignedBindingEvidenceVerifier(FileSystemBindingEvidenceArtifactReader reader,
        string trustedPublicKeyPem, string authorityId, string authorityOrigin,
        IReadOnlyDictionary<string, BindingEvidenceAuthorityFiles> files)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(trustedPublicKeyPem);
        ArgumentException.ThrowIfNullOrWhiteSpace(authorityId);
        ArgumentException.ThrowIfNullOrWhiteSpace(authorityOrigin);
        ArgumentNullException.ThrowIfNull(files);
        using ECDsa checkKey = ECDsa.Create();
        checkKey.ImportFromPem(trustedPublicKeyPem);
        if (files.Count is 0 or > 32)
            throw new ArgumentException("Bounded authority file map required.", nameof(files));
        this.reader = reader;
        this.trustedPublicKeyPem = trustedPublicKeyPem;
        this.authorityId = authorityId;
        this.authorityOrigin = authorityOrigin;
        this.files = files.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
    }

    public IndependentEvidenceReceipt? Verify(
        HardwareBindingEntry binding, HardwareBindingsLock bindingLock,
        HwEvidenceReference reference, IndependentBindingEvidence evidence)
    {
        if (binding is null || bindingLock is null || reference is null ||
            evidence is null || !files.TryGetValue(reference.EvidenceId, out BindingEvidenceAuthorityFiles? location))
            return null;
        try
        {
            byte[] receiptBytes = FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
                location.ReceiptFile, 64 * 1024);
            SignedBindingEvidenceAuthorityReceipt? receipt =
                SignedBindingEvidenceAuthorityReceipt.ParseCanonical(receiptBytes);
            if (receipt is null || receipt.SchemaVersion != SignedBindingEvidenceAuthorityReceipt.Schema ||
                receipt.AuthorityId != authorityId ||
                receipt.AuthorityOrigin != authorityOrigin ||
                receipt.AuthorityId == evidence.ToolId ||
                receipt.AuthorityOrigin == evidence.Origin ||
                receipt.EvidenceId != evidence.EvidenceId ||
                receipt.Stage != evidence.Stage ||
                receipt.BindingId != evidence.BindingId ||
                receipt.BindingId != binding.BindingId ||
                receipt.PayloadDigest != evidence.PayloadDigest ||
                receipt.ManifestDigest != evidence.ManifestDigest ||
                receipt.LockDigest != evidence.LockDigest ||
                receipt.TargetDigest != evidence.TargetDigest ||
                receipt.SourceDigest != evidence.SourceDigest ||
                receipt.SourceSymbolDigest != evidence.SourceSymbolDigest ||
                receipt.SemanticContractDigest != evidence.SemanticContractDigest ||
                receipt.ImplementationDigest != evidence.ImplementationDigest ||
                receipt.HwirDigest != evidence.HwirDigest ||
                receipt.RtlDigest != evidence.RtlDigest ||
                receipt.ToolchainDigest != evidence.ToolchainDigest ||
                receipt.ToolDigest != evidence.ToolDigest ||
                receipt.ToolVersion != evidence.ToolVersion ||
                receipt.Scope != "scalar-combinational" ||
                !BindingResolutionDigests.IsSha256(receipt.ProofDigest) ||
                receipt.ManifestDigest != bindingLock.ManifestDigest ||
                receipt.TargetDigest != bindingLock.TargetDigest ||
                receipt.ToolchainDigest != bindingLock.ToolchainDigest)
                return null;

            byte[] proof = FileSystemBindingEvidenceArtifactReader.ReadPinnedBytes(
                location.ProofFile, 16 * 1024 * 1024);
            if (BindingResolutionDigests.Sha256(proof) != receipt.ProofDigest ||
                // Bare PASS/claim payloads are never independent proof artifacts.
                proof.AsSpan().SequenceEqual("PASS"u8) ||
                proof.AsSpan().SequenceEqual("{\"result\":\"PASS\"}"u8))
                return null;

            byte[] signature = Convert.FromBase64String(receipt.SignatureBase64);
            using ECDsa publicKey = ECDsa.Create();
            publicKey.ImportFromPem(trustedPublicKeyPem);
            if (!publicKey.VerifyData(receipt.SigningBytes(), signature,
                    HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                return null;

            // Re-read actual parent bytes after signature validation. Mutated source,
            // target, tool executable, lock or RTL invalidates the signed snapshot.
            IndependentBindingEvidence? current = reader.Read(reference);
            if (current is null || !SameObservedBytes(current, evidence))
                return null;

            return new IndependentEvidenceReceipt(true, evidence.EvidenceId,
                evidence.Stage, evidence.PayloadDigest, evidence.LockDigest,
                evidence.TargetDigest, evidence.ToolDigest, evidence.ToolVersion,
                authorityId, authorityOrigin);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            CryptographicException or FormatException or ArgumentException or JsonException)
        {
            return null;
        }
    }

    private static bool SameObservedBytes(
        IndependentBindingEvidence x, IndependentBindingEvidence y) =>
        x.Payload.Span.SequenceEqual(y.Payload.Span) &&
        x.SourceFile.Bytes.Span.SequenceEqual(y.SourceFile.Bytes.Span) &&
        x.HwirArtifact.Bytes.Span.SequenceEqual(y.HwirArtifact.Bytes.Span) &&
        x.RtlArtifact.Bytes.Span.SequenceEqual(y.RtlArtifact.Bytes.Span) &&
        x.ToolBinary.Bytes.Span.SequenceEqual(y.ToolBinary.Bytes.Span) &&
        x.CanonicalManifestBytes.Span.SequenceEqual(y.CanonicalManifestBytes.Span) &&
        x.CanonicalLockBytes.Span.SequenceEqual(y.CanonicalLockBytes.Span) &&
        JsonSerializer.Serialize(x.Target) == JsonSerializer.Serialize(y.Target);
}
