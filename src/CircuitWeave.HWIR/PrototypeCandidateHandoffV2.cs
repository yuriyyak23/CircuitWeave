using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>
/// A bounded CandidateOnly package that keeps the semantically checked candidate
/// bytes and their exact-source/Roslyn binding in one artifact. This is not
/// canonical HWIR v0.1 and cannot be consumed as a strict validated design.
/// </summary>
public sealed record PrototypeCandidateHandoffV2(
    string Schema,
    string Status,
    string CandidatePayloadSha256,
    string SourceBindingSha256,
    string CandidatePayloadBase64,
    string SourceBindingBase64);

public static class PrototypeCandidateHandoffV2Codec
{
    public const string Schema = "circuitweave.hwir-prototype-handoff/v2";
    private const int MaxPayloadBytes = 8 * 1024 * 1024;
    private const int MaxBindingBytes = 16 * 1024;
    private const int MaxEnvelopeBytes = 12 * 1024 * 1024;

    public static PrototypeCandidateHandoffV2 Create(HwPrototypeValidatedDesign candidate,
        PrototypeCandidateBindingV2 binding)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(binding);
        if (candidate.Status != "CandidateOnly" || binding.Status != "CandidateOnly" ||
            binding.CanonicalHwirStatus != "NotRun" || binding.SourceRevision != "NotEstablished" ||
            candidate.CandidateDesignDigest != binding.CandidateDesignDigest)
            throw Refuse("Candidate and source binding do not share the same non-promotable candidate identity.");

        byte[] candidateBytes = PrototypeCandidatePayloadV1Codec.Serialize(
            PrototypeCandidatePayloadV1Codec.Create(candidate));
        byte[] bindingBytes = PrototypeCandidateBindingV2Codec.Serialize(binding);
        PrototypeCandidateHandoffV2 handoff = new PrototypeCandidateHandoffV2(Schema, "CandidateOnly",
            Sha256(candidateBytes), Sha256(bindingBytes), Convert.ToBase64String(candidateBytes),
            Convert.ToBase64String(bindingBytes));
        Validate(handoff);
        return handoff;
    }

    public static byte[] Serialize(PrototypeCandidateHandoffV2 handoff)
    {
        Validate(handoff);
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", handoff.Schema);
            writer.WriteString("status", handoff.Status);
            writer.WriteString("candidatePayloadSha256", handoff.CandidatePayloadSha256);
            writer.WriteString("sourceBindingSha256", handoff.SourceBindingSha256);
            writer.WriteString("candidatePayloadBase64", handoff.CandidatePayloadBase64);
            writer.WriteString("sourceBindingBase64", handoff.SourceBindingBase64);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static (PrototypeCandidateHandoffV2 Handoff, HwPrototypeValidatedDesign Candidate,
        PrototypeCandidateBindingV2 Binding) Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxEnvelopeBytes) throw Refuse("Handoff size is outside bounds.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 6)
                throw Refuse("Handoff must contain exactly six properties.");
            string Read(string name) => root.TryGetProperty(name, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Refuse($"Missing {name}.");
            PrototypeCandidateHandoffV2 handoff = new PrototypeCandidateHandoffV2(Read("schema"), Read("status"),
                Read("candidatePayloadSha256"), Read("sourceBindingSha256"),
                Read("candidatePayloadBase64"), Read("sourceBindingBase64"));
            Validate(handoff);
            if (!Serialize(handoff).AsSpan().SequenceEqual(bytes))
                throw Refuse("Handoff envelope is not canonical JSON.");

            byte[] candidateBytes = Convert.FromBase64String(handoff.CandidatePayloadBase64);
            byte[] bindingBytes = Convert.FromBase64String(handoff.SourceBindingBase64);
            (PrototypeCandidatePayloadV1 Artifact, HwPrototypeValidatedDesign Candidate) candidateResult = PrototypeCandidatePayloadV1Codec.Deserialize(candidateBytes);
            PrototypeCandidateBindingV2 binding = PrototypeCandidateBindingV2Codec.Deserialize(bindingBytes);
            if (binding.Status != "CandidateOnly" || binding.SourceRevision != "NotEstablished" ||
                binding.CanonicalHwirStatus != "NotRun" ||
                candidateResult.Candidate.CandidateDesignDigest != binding.CandidateDesignDigest)
                throw Refuse("Candidate bytes and source binding do not describe the same CandidateOnly result.");
            return (handoff, candidateResult.Candidate, binding);
        }
        catch (HwCanonicalException) { throw; }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException)
        {
            throw Refuse("Malformed candidate handoff: " + e.Message);
        }
    }

    private static void Validate(PrototypeCandidateHandoffV2 value)
    {
        if (value.Schema != Schema || value.Status != "CandidateOnly" ||
            !Digest(value.CandidatePayloadSha256) || !Digest(value.SourceBindingSha256) ||
            string.IsNullOrEmpty(value.CandidatePayloadBase64) || string.IsNullOrEmpty(value.SourceBindingBase64) ||
            value.CandidatePayloadBase64.Length > (MaxPayloadBytes + 2) / 3 * 4 + 4096 ||
            value.SourceBindingBase64.Length > (MaxBindingBytes + 2) / 3 * 4)
            throw Refuse("Handoff identity or bounds are invalid.");
        byte[] payload;
        byte[] binding;
        try
        {
            payload = Convert.FromBase64String(value.CandidatePayloadBase64);
            binding = Convert.FromBase64String(value.SourceBindingBase64);
        }
        catch (FormatException) { throw Refuse("Handoff payloads are not valid base64."); }
        if (Convert.ToBase64String(payload) != value.CandidatePayloadBase64 ||
            Convert.ToBase64String(binding) != value.SourceBindingBase64 ||
            payload.Length > MaxPayloadBytes + 4096 || binding.Length is 0 or > MaxBindingBytes ||
            Sha256(payload) != value.CandidatePayloadSha256 || Sha256(binding) != value.SourceBindingSha256)
            throw Refuse("Handoff payload sizes or digests are invalid.");
    }

    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Digest(string value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static HwCanonicalException Refuse(string message) => new("HWI0413", message);
}
