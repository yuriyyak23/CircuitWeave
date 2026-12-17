using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.RoslynSandbox;

/// <summary>Signed host claim for one exact, completed generator observation.</summary>
public sealed record RoslynGeneratorExecutionAttestationV1(
    string Schema,
    string KeyId,
    string RequestDocumentSha256,
    string RequestDigest,
    string InputSnapshotSha256,
    string ManifestSha256,
    string HostBudgetAttestationSha256,
    string IsolationReceiptSha256,
    int GeneratedSourceCount,
    string HostId,
    string KernelRelease,
    string IssuedUtc,
    string SignatureBase64);

/// <summary>
/// Creates and verifies an ECDSA P-256 host assertion over the exact generator result and
/// sandbox receipt. Trust is anchored by the caller's separately pinned public-key bytes.
/// </summary>
public static class RoslynGeneratorExecutionAttestationV1Codec
{
    /// <summary>Versioned signed host-observation schema identifier.</summary>
    public const string Schema = "circuitweave.roslyn-generator-execution-attestation/v1";
    private const int MaximumKeyIdLength = 128;
    private const int MaximumAttestationBytes = 16 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        MaxDepth = 8
    };

    private sealed record SignedPayload(string Schema, string KeyId, string RequestDocumentSha256,
        string RequestDigest, string InputSnapshotSha256, string ManifestSha256,
        string HostBudgetAttestationSha256, string IsolationReceiptSha256, int GeneratedSourceCount,
        string HostId, string KernelRelease, string IssuedUtc);

    /// <summary>Signs only a structurally accepted, completed host result.</summary>
    public static RoslynGeneratorExecutionAttestationV1 Sign(
        string keyId, string privateKeyPem, string requestDocumentSha256,
        string inputSnapshotSha256, ReadOnlySpan<byte> manifestBytes, int generatedSourceCount,
        RoslynGeneratorSandboxRequest request, RoslynSandboxIsolationReceipt receipt,
        DateTimeOffset issuedUtc)
    {
        if (!ValidKeyId(keyId) || string.IsNullOrWhiteSpace(privateKeyPem) ||
            !Digest(requestDocumentSha256) || !Digest(inputSnapshotSha256) ||
            manifestBytes.Length is < 1 or > 24 * 1024 * 1024 ||
            generatedSourceCount is < 0 or > 2048 ||
            generatedSourceCount > request.Limits.MaxGeneratedSourceCount)
            throw new InvalidDataException("Generator attestation signing inputs are outside their bounds.");
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(receipt);
        if (receipt.Schema != RoslynSandboxReceiptVerifier.ReceiptSchema ||
            receipt.RequestDigest != request.RequestDigest || !receipt.Completed ||
            !receipt.OutputHashesVerified || !receipt.CgroupHierarchyComplete ||
            !Digest(receipt.HostBudgetAttestationSha256) ||
            string.IsNullOrWhiteSpace(receipt.HostId) || string.IsNullOrWhiteSpace(receipt.KernelRelease))
            throw new InvalidDataException("Only a completed, structurally verified sandbox receipt can be signed.");

        SignedPayload payload = new(Schema, keyId, Lower(requestDocumentSha256),
            Lower(request.RequestDigest), Lower(inputSnapshotSha256), Sha(manifestBytes),
            Lower(receipt.HostBudgetAttestationSha256), Sha(JsonSerializer.SerializeToUtf8Bytes(receipt, Json)),
            generatedSourceCount, receipt.HostId, receipt.KernelRelease,
            issuedUtc.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        using ECDsa signer = ECDsa.Create();
        signer.ImportFromPem(privateKeyPem);
        if (signer.KeySize != 256)
            throw new InvalidDataException("Generator attestation signing key must be ECDSA P-256.");
        byte[] signature = signer.SignData(bytes, HashAlgorithmName.SHA256);
        return new(payload.Schema, payload.KeyId, payload.RequestDocumentSha256, payload.RequestDigest,
            payload.InputSnapshotSha256, payload.ManifestSha256, payload.HostBudgetAttestationSha256,
            payload.IsolationReceiptSha256, payload.GeneratedSourceCount, payload.HostId,
            payload.KernelRelease, payload.IssuedUtc, Convert.ToBase64String(signature));
    }

    /// <summary>Checks the signer pin, request/manifest bindings, freshness and ECDSA signature.</summary>
    public static bool Verify(RoslynGeneratorExecutionAttestationV1 attestation,
        string trustedKeyId, ReadOnlySpan<byte> trustedPublicKeyPem, string expectedPublicKeySha256,
        string requestDocumentSha256, string inputSnapshotSha256, ReadOnlySpan<byte> manifestBytes,
        int expectedGeneratedSourceCount,
        RoslynGeneratorSandboxRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(attestation);
        ArgumentNullException.ThrowIfNull(request);
        return VerifyBound(attestation, trustedKeyId, trustedPublicKeyPem, expectedPublicKeySha256,
            requestDocumentSha256, request.RequestDigest, inputSnapshotSha256, manifestBytes,
            expectedGeneratedSourceCount, now);
    }

    /// <summary>Verifies the signed bindings when the frozen request digest was already validated at attach time.</summary>
    public static bool VerifyBound(RoslynGeneratorExecutionAttestationV1 attestation,
        string trustedKeyId, ReadOnlySpan<byte> trustedPublicKeyPem, string expectedPublicKeySha256,
        string requestDocumentSha256, string requestDigest, string inputSnapshotSha256,
        ReadOnlySpan<byte> manifestBytes, int expectedGeneratedSourceCount, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(attestation);
        if (trustedPublicKeyPem.Length is < 1 or > 16 * 1024 ||
            !Digest(expectedPublicKeySha256) || !EqualSha(Sha(trustedPublicKeyPem), expectedPublicKeySha256) ||
            !ValidKeyId(trustedKeyId) || attestation.Schema != Schema || attestation.KeyId != trustedKeyId ||
            !Digest(requestDocumentSha256) || !Digest(requestDigest) || !Digest(inputSnapshotSha256) ||
            attestation.RequestDocumentSha256 != Lower(requestDocumentSha256) ||
            attestation.RequestDigest != Lower(requestDigest) ||
            attestation.InputSnapshotSha256 != Lower(inputSnapshotSha256) ||
            attestation.ManifestSha256 != Sha(manifestBytes) ||
            !Digest(attestation.HostBudgetAttestationSha256) ||
            !Digest(attestation.IsolationReceiptSha256) ||
            expectedGeneratedSourceCount is < 0 or > 2048 ||
            attestation.GeneratedSourceCount != expectedGeneratedSourceCount ||
            string.IsNullOrWhiteSpace(attestation.HostId) || attestation.HostId.Length > 256 ||
            string.IsNullOrWhiteSpace(attestation.KernelRelease) || attestation.KernelRelease.Length > 256 ||
            !DateTimeOffset.TryParse(attestation.IssuedUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset issued) ||
            issued > now || now - issued > TimeSpan.FromHours(1))
            return false;

        if (attestation.SignatureBase64 is not { Length: >= 80 and <= 256 }) return false;
        byte[] signature;
        try { signature = Convert.FromBase64String(attestation.SignatureBase64); }
        catch (FormatException) { return false; }
        if (signature.Length is < 64 or > 80) return false;
        SignedPayload payload = ToPayload(attestation);
        byte[] signedBytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        try
        {
            using ECDsa verifier = ECDsa.Create();
            verifier.ImportFromPem(System.Text.Encoding.UTF8.GetString(trustedPublicKeyPem));
            return verifier.KeySize == 256 && verifier.VerifyData(signedBytes, signature, HashAlgorithmName.SHA256);
        }
        catch (CryptographicException) { return false; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Serializes the signed envelope in deterministic camel-case field order.</summary>
    public static byte[] SerializeCanonical(RoslynGeneratorExecutionAttestationV1 attestation)
    {
        ArgumentNullException.ThrowIfNull(attestation);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(attestation, Json);
        if (bytes.Length > MaximumAttestationBytes)
            throw new InvalidDataException("Generator execution attestation exceeds its byte bound.");
        return bytes;
    }

    /// <summary>Reads one bounded, canonical signed envelope.</summary>
    public static RoslynGeneratorExecutionAttestationV1 Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > MaximumAttestationBytes)
            throw new InvalidDataException("Generator execution attestation is empty or exceeds its byte bound.");
        RoslynGeneratorExecutionAttestationV1 value = JsonSerializer.Deserialize<RoslynGeneratorExecutionAttestationV1>(bytes, Json)
            ?? throw new InvalidDataException("Generator execution attestation is empty.");
        if (!SerializeCanonical(value).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Generator execution attestation is not in canonical encoding.");
        return value;
    }

    private static SignedPayload ToPayload(RoslynGeneratorExecutionAttestationV1 value) =>
        new(value.Schema, value.KeyId, value.RequestDocumentSha256, value.RequestDigest,
            value.InputSnapshotSha256, value.ManifestSha256, value.HostBudgetAttestationSha256,
            value.IsolationReceiptSha256, value.GeneratedSourceCount, value.HostId,
            value.KernelRelease, value.IssuedUtc);
    private static bool ValidKeyId(string? value) => value is { Length: > 0 and <= MaximumKeyIdLength } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or ':');
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Lower(string value) => value.ToLowerInvariant();
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool EqualSha(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
