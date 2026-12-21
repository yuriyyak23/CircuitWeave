using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>
/// A bounded, versioned byte handoff for semantic Prototype candidates. The inner
/// payload uses the deterministic v0.1 field encoding, but the outer artifact is
/// deliberately distinct from canonical HWIR and cannot be passed to strict consumers.
/// </summary>
public sealed record PrototypeCandidatePayloadV1(
    string Schema,
    string Status,
    string PayloadEncoding,
    string CandidateDesignDigest,
    string PayloadSha256,
    string SourceRevision,
    string PayloadBase64);

public static class PrototypeCandidatePayloadV1Codec
{
    public const string Schema = "circuitweave.hwir-prototype-payload/v1";
    public const string PayloadEncoding = "hwir-v0.1-candidate-json/base64";
    private const int MaxPayloadBytes = 8 * 1024 * 1024;
    private const int MaxEnvelopeBytes = 12 * 1024 * 1024;

    public static PrototypeCandidatePayloadV1 Create(HwPrototypeValidatedDesign candidate)
    {
        byte[] payload = CanonicalHwirCodec.EncodePrototypeCandidate(candidate);
        if (payload.Length > MaxPayloadBytes) throw Refuse("Candidate payload exceeds bounds.");
        PrototypeCandidatePayloadV1 result = new PrototypeCandidatePayloadV1(Schema, "CandidateOnly", PayloadEncoding,
            candidate.CandidateDesignDigest, Sha256(payload), "NotEstablished",
            Convert.ToBase64String(payload));
        Validate(result);
        return result;
    }

    public static byte[] Serialize(PrototypeCandidatePayloadV1 artifact)
    {
        Validate(artifact);
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", artifact.Schema);
            writer.WriteString("status", artifact.Status);
            writer.WriteString("payloadEncoding", artifact.PayloadEncoding);
            writer.WriteString("candidateDesignDigest", artifact.CandidateDesignDigest);
            writer.WriteString("payloadSha256", artifact.PayloadSha256);
            writer.WriteString("sourceRevision", artifact.SourceRevision);
            writer.WriteString("payloadBase64", artifact.PayloadBase64);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static (PrototypeCandidatePayloadV1 Artifact, HwPrototypeValidatedDesign Candidate)
        Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxEnvelopeBytes) throw Refuse("Candidate envelope size is outside bounds.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 7)
                throw Refuse("Candidate envelope must contain exactly seven properties.");
            string Read(string name) => root.TryGetProperty(name, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Refuse($"Missing {name}.");
            PrototypeCandidatePayloadV1 artifact = new PrototypeCandidatePayloadV1(Read("schema"), Read("status"),
                Read("payloadEncoding"), Read("candidateDesignDigest"), Read("payloadSha256"),
                Read("sourceRevision"), Read("payloadBase64"));
            Validate(artifact);
            if (!Serialize(artifact).AsSpan().SequenceEqual(bytes))
                throw Refuse("Candidate envelope is not canonical JSON.");

            byte[] payload = Convert.FromBase64String(artifact.PayloadBase64);
            if (!Convert.ToBase64String(payload).Equals(artifact.PayloadBase64, StringComparison.Ordinal))
                throw Refuse("Candidate payload base64 is not canonical.");
            if (!string.Equals(Sha256(payload), artifact.PayloadSha256, StringComparison.Ordinal))
                throw Refuse("Candidate payload SHA-256 mismatch.");
            HwDesign design = CanonicalHwirCodec.Deserialize(payload);
            HwPrototypeValidationResult validation = new FailClosedHardwareIrValidator()
                .ValidatePrototypeCandidate(design);
            if (!validation.Accepted || validation.Validated is not { } candidate ||
                candidate.CandidateDesignDigest != artifact.CandidateDesignDigest)
                throw Refuse("Candidate payload failed semantic revalidation or digest binding.");
            return (artifact, candidate);
        }
        catch (HwCanonicalException) { throw; }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException)
        {
            throw Refuse("Malformed candidate envelope: " + e.Message);
        }
    }

    private static void Validate(PrototypeCandidatePayloadV1 value)
    {
        if (value.Schema != Schema || value.Status != "CandidateOnly" ||
            value.PayloadEncoding != PayloadEncoding || value.SourceRevision != "NotEstablished" ||
            !Digest(value.CandidateDesignDigest) || !Digest(value.PayloadSha256) ||
            string.IsNullOrEmpty(value.PayloadBase64) || value.PayloadBase64.Length > (MaxPayloadBytes + 2) / 3 * 4)
            throw Refuse("Candidate envelope identity, status, or bounds are invalid.");
        byte[] payload;
        try { payload = Convert.FromBase64String(value.PayloadBase64); }
        catch (FormatException) { throw Refuse("Candidate payload is not valid base64."); }
        if (!Convert.ToBase64String(payload).Equals(value.PayloadBase64, StringComparison.Ordinal) ||
            payload.Length > MaxPayloadBytes || !string.Equals(Sha256(payload), value.PayloadSha256, StringComparison.Ordinal))
            throw Refuse("Candidate payload length or SHA-256 is invalid.");
    }

    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Digest(string value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static HwCanonicalException Refuse(string message) => new("HWI0412", message);
}
