using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

/// <summary>Exact immutable pins and result fields covered by an independent verifier signature.</summary>
public sealed record CSharpHlsVerifierAttestationBindingV1(
    string RequestSha256,
    string CaptureSha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SourceSha256,
    string CanonicalHwirSha256,
    string ValidatorDigest,
    string RtlSha256,
    string VerifierScriptSha256,
    string ToolIdentitySha256,
    string PositiveSourceToHwirLogSha256,
    string PositiveHwirToRtlLogSha256,
    string NegativeMutantLogSha256,
    int VectorCount,
    string Result);

/// <summary>Signed assertion made by the independent finite-domain RTL verifier.</summary>
public sealed record CSharpHlsVerifierAttestationV1(
    string Schema,
    string KeyId,
    string RequestSha256,
    string CaptureSha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SourceSha256,
    string CanonicalHwirSha256,
    string ValidatorDigest,
    string RtlSha256,
    string VerifierScriptSha256,
    string ToolIdentitySha256,
    string PositiveSourceToHwirLogSha256,
    string PositiveHwirToRtlLogSha256,
    string NegativeMutantLogSha256,
    int VectorCount,
    string Result,
    string IssuedUtc,
    string SignatureBase64);

/// <summary>
/// Signs and verifies bounded independent-verifier claims. Trust is anchored by the caller's
/// separately pinned ECDSA P-256 public-key bytes; a valid signature does not itself qualify a target.
/// </summary>
public static class CSharpHlsVerifierAttestationV1Codec
{
    /// <summary>Versioned independent-verifier receipt schema identifier.</summary>
    public const string Schema = "circuitweave.csharp-hls-independent-verifier-attestation/v1";
    private const int MaximumKeyIdLength = 128;
    private const int MaximumPemBytes = 16 * 1024;
    private const int MaximumAttestationBytes = 16 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        MaxDepth = 4,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record SignedPayload(
        string Schema,
        string KeyId,
        string RequestSha256,
        string CaptureSha256,
        string ProducerImageSha256,
        string ProducerSourceSnapshotSha256,
        string SourceSha256,
        string CanonicalHwirSha256,
        string ValidatorDigest,
        string RtlSha256,
        string VerifierScriptSha256,
        string ToolIdentitySha256,
        string PositiveSourceToHwirLogSha256,
        string PositiveHwirToRtlLogSha256,
        string NegativeMutantLogSha256,
        int VectorCount,
        string Result,
        string IssuedUtc);

    /// <summary>Creates a canonical signed receipt from an independently established result.</summary>
    public static CSharpHlsVerifierAttestationV1 Sign(string keyId, string privateKeyPem,
        CSharpHlsVerifierAttestationBindingV1 binding, DateTimeOffset issuedUtc)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ValidateKeyId(keyId);
        if (string.IsNullOrWhiteSpace(privateKeyPem))
            throw new InvalidDataException("Verifier attestation signing key is missing.");
        ValidateBinding(binding);
        SignedPayload payload = ToPayload(keyId, binding,
            issuedUtc.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        using ECDsa signer = ECDsa.Create();
        signer.ImportFromPem(privateKeyPem);
        if (!IsP256(signer))
            throw new InvalidDataException("Verifier attestation signing key must be ECDSA P-256.");
        byte[] signature = signer.SignData(JsonSerializer.SerializeToUtf8Bytes(payload, Json), HashAlgorithmName.SHA256);
        CSharpHlsVerifierAttestationV1 result = FromPayload(payload, Convert.ToBase64String(signature));
        _ = SerializeCanonical(result);
        return result;
    }

    /// <summary>Verifies key trust, freshness, exact publication bindings, and the ECDSA signature.</summary>
    public static bool VerifyBound(CSharpHlsVerifierAttestationV1 attestation,
        string trustedKeyId, ReadOnlySpan<byte> trustedPublicKeyPem, string expectedPublicKeySha256,
        CSharpHlsVerifierAttestationBindingV1 expected, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(attestation);
        ArgumentNullException.ThrowIfNull(expected);
        try
        {
            ValidateBinding(expected);
            ValidateBinding(Binding(attestation));
        }
        catch (InvalidDataException) { return false; }

        if (trustedPublicKeyPem.Length is < 1 or > MaximumPemBytes ||
            !Digest(expectedPublicKeySha256) ||
            !FixedTimeShaEquals(trustedPublicKeyPem, expectedPublicKeySha256) ||
            !ValidKeyId(trustedKeyId) || attestation.Schema != Schema || attestation.KeyId != trustedKeyId ||
            !BindingsEqual(Binding(attestation), expected) ||
            !DateTimeOffset.TryParse(attestation.IssuedUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset issued) ||
            issued > now || now - issued > TimeSpan.FromHours(1) ||
            !string.Equals(issued.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                attestation.IssuedUtc, StringComparison.Ordinal))
            return false;

        if (attestation.SignatureBase64 is not { Length: >= 80 and <= 256 }) return false;
        byte[] signature;
        try { signature = Convert.FromBase64String(attestation.SignatureBase64); }
        catch (FormatException) { return false; }
        if (signature.Length is < 64 or > 80) return false;

        try
        {
            using ECDsa verifier = ECDsa.Create();
            verifier.ImportFromPem(Encoding.UTF8.GetString(trustedPublicKeyPem));
            return IsP256(verifier) && verifier.VerifyData(
                JsonSerializer.SerializeToUtf8Bytes(ToPayload(attestation), Json), signature, HashAlgorithmName.SHA256);
        }
        catch (CryptographicException) { return false; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Serializes one bounded receipt in deterministic camel-case field order.</summary>
    public static byte[] SerializeCanonical(CSharpHlsVerifierAttestationV1 attestation)
    {
        ArgumentNullException.ThrowIfNull(attestation);
        ValidateKeyId(attestation.KeyId);
        ValidateBinding(Binding(attestation));
        if (attestation.Schema != Schema || !CanonicalUtc(attestation.IssuedUtc) ||
            attestation.SignatureBase64 is not { Length: >= 80 and <= 256 })
            throw new InvalidDataException("Verifier attestation envelope is outside its bounds.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(attestation, Json);
        if (bytes.Length > MaximumAttestationBytes)
            throw new InvalidDataException("Verifier attestation exceeds its byte bound.");
        return bytes;
    }

    /// <summary>Reads one bounded canonical receipt and rejects unknown, duplicate, or reordered fields.</summary>
    public static CSharpHlsVerifierAttestationV1 Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > MaximumAttestationBytes)
            throw new InvalidDataException("Verifier attestation is empty or exceeds its byte bound.");
        CSharpHlsVerifierAttestationV1 value = JsonSerializer.Deserialize<CSharpHlsVerifierAttestationV1>(bytes, Json)
            ?? throw new InvalidDataException("Verifier attestation is empty.");
        if (!SerializeCanonical(value).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Verifier attestation is not in canonical encoding.");
        return value;
    }

    private static bool IsP256(ECDsa key) =>
        key.KeySize == 256 && key.ExportParameters(false).Curve.Oid.Value == "1.2.840.10045.3.1.7";
    private static CSharpHlsVerifierAttestationBindingV1 Binding(CSharpHlsVerifierAttestationV1 value) => new(
        value.RequestSha256, value.CaptureSha256, value.ProducerImageSha256, value.ProducerSourceSnapshotSha256,
        value.SourceSha256, value.CanonicalHwirSha256, value.ValidatorDigest, value.RtlSha256,
        value.VerifierScriptSha256, value.ToolIdentitySha256, value.PositiveSourceToHwirLogSha256,
        value.PositiveHwirToRtlLogSha256, value.NegativeMutantLogSha256, value.VectorCount, value.Result);

    private static SignedPayload ToPayload(CSharpHlsVerifierAttestationV1 value) => new(value.Schema, value.KeyId,
        value.RequestSha256, value.CaptureSha256, value.ProducerImageSha256, value.ProducerSourceSnapshotSha256,
        value.SourceSha256, value.CanonicalHwirSha256, value.ValidatorDigest, value.RtlSha256,
        value.VerifierScriptSha256, value.ToolIdentitySha256, value.PositiveSourceToHwirLogSha256,
        value.PositiveHwirToRtlLogSha256, value.NegativeMutantLogSha256, value.VectorCount,
        value.Result, value.IssuedUtc);

    private static SignedPayload ToPayload(string keyId, CSharpHlsVerifierAttestationBindingV1 value, string issuedUtc) =>
        new(Schema, keyId, Lower(value.RequestSha256), Lower(value.CaptureSha256), Lower(value.ProducerImageSha256),
            Lower(value.ProducerSourceSnapshotSha256), Lower(value.SourceSha256), Lower(value.CanonicalHwirSha256),
            Lower(value.ValidatorDigest), Lower(value.RtlSha256), Lower(value.VerifierScriptSha256),
            Lower(value.ToolIdentitySha256), Lower(value.PositiveSourceToHwirLogSha256),
            Lower(value.PositiveHwirToRtlLogSha256), Lower(value.NegativeMutantLogSha256), value.VectorCount,
            value.Result, issuedUtc);

    private static CSharpHlsVerifierAttestationV1 FromPayload(SignedPayload p, string signature) => new(
        p.Schema, p.KeyId, p.RequestSha256, p.CaptureSha256, p.ProducerImageSha256, p.ProducerSourceSnapshotSha256,
        p.SourceSha256, p.CanonicalHwirSha256, p.ValidatorDigest, p.RtlSha256, p.VerifierScriptSha256,
        p.ToolIdentitySha256, p.PositiveSourceToHwirLogSha256, p.PositiveHwirToRtlLogSha256,
        p.NegativeMutantLogSha256, p.VectorCount, p.Result, p.IssuedUtc, signature);

    private static void ValidateBinding(CSharpHlsVerifierAttestationBindingV1 value)
    {
        string[] digests = [value.RequestSha256, value.CaptureSha256, value.ProducerImageSha256,
            value.ProducerSourceSnapshotSha256, value.SourceSha256, value.CanonicalHwirSha256,
            value.ValidatorDigest, value.RtlSha256, value.VerifierScriptSha256, value.ToolIdentitySha256,
            value.PositiveSourceToHwirLogSha256, value.PositiveHwirToRtlLogSha256, value.NegativeMutantLogSha256];
        if (digests.Any(d => !Digest(d)) || value.VectorCount is < 1 or > 65_536 || value.Result != "PASS")
            throw new InvalidDataException("Verifier attestation bindings are invalid or exceed the finite-domain bound.");
    }

    private static bool BindingsEqual(CSharpHlsVerifierAttestationBindingV1 left,
        CSharpHlsVerifierAttestationBindingV1 right) =>
        string.Equals(Lower(left.RequestSha256), Lower(right.RequestSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.CaptureSha256), Lower(right.CaptureSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.ProducerImageSha256), Lower(right.ProducerImageSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.ProducerSourceSnapshotSha256), Lower(right.ProducerSourceSnapshotSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.SourceSha256), Lower(right.SourceSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.CanonicalHwirSha256), Lower(right.CanonicalHwirSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.ValidatorDigest), Lower(right.ValidatorDigest), StringComparison.Ordinal) &&
        string.Equals(Lower(left.RtlSha256), Lower(right.RtlSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.VerifierScriptSha256), Lower(right.VerifierScriptSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.ToolIdentitySha256), Lower(right.ToolIdentitySha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.PositiveSourceToHwirLogSha256), Lower(right.PositiveSourceToHwirLogSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.PositiveHwirToRtlLogSha256), Lower(right.PositiveHwirToRtlLogSha256), StringComparison.Ordinal) &&
        string.Equals(Lower(left.NegativeMutantLogSha256), Lower(right.NegativeMutantLogSha256), StringComparison.Ordinal) &&
        left.VectorCount == right.VectorCount && left.Result == right.Result;

    private static void ValidateKeyId(string value)
    {
        if (!ValidKeyId(value)) throw new InvalidDataException("Verifier attestation key ID is invalid.");
    }

    private static bool ValidKeyId(string? value) => value is { Length: > 0 and <= MaximumKeyIdLength } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or ':');

    private static bool CanonicalUtc(string value) => DateTimeOffset.TryParse(value,
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind,
        out DateTimeOffset parsed) && string.Equals(parsed.ToUniversalTime().ToString("O",
            System.Globalization.CultureInfo.InvariantCulture), value, StringComparison.Ordinal);

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Lower(string value) => value.ToLowerInvariant();

    private static bool FixedTimeShaEquals(ReadOnlySpan<byte> bytes, string expectedSha256)
    {
        if (!Digest(expectedSha256)) return false;
        Span<byte> expected = stackalloc byte[32];
        for (int i = 0; i < expected.Length; i++)
        {
            if (!byte.TryParse(expectedSha256.AsSpan(i * 2, 2), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out expected[i])) return false;
        }
        Span<byte> actual = stackalloc byte[32];
        SHA256.HashData(bytes, actual);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
