using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>
/// Bounded, versioned provenance handoff for prototype HWIR candidates. This is
/// deliberately not canonical HWIR v0.1 and carries no RTL admission authority.
/// </summary>
public sealed record PrototypeCandidateEnvelopeV1(
    string Schema,
    string Status,
    string CandidateDesignDigest,
    string SourceSnapshotSha256,
    string RequestSha256,
    string ProducerIdentity,
    string SourceRevision,
    string CanonicalHwirStatus);

public static class PrototypeCandidateEnvelopeV1Codec
{
    public const string Schema = "circuitweave.hwir-prototype-candidate/v1";
    private const int MaxBytes = 16 * 1024;

    public static PrototypeCandidateEnvelopeV1 Create(HwPrototypeValidatedDesign candidate,
        string sourceSnapshotSha256, string requestSha256, string producerIdentity)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        PrototypeCandidateEnvelopeV1 envelope = new PrototypeCandidateEnvelopeV1(Schema, "CandidateOnly",
            candidate.CandidateDesignDigest, sourceSnapshotSha256, requestSha256,
            producerIdentity, "NotEstablished", "NotRun");
        Validate(envelope);
        return envelope;
    }

    public static byte[] Serialize(PrototypeCandidateEnvelopeV1 envelope)
    {
        Validate(envelope);
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", envelope.Schema);
            writer.WriteString("status", envelope.Status);
            writer.WriteString("candidateDesignDigest", envelope.CandidateDesignDigest);
            writer.WriteString("sourceSnapshotSha256", envelope.SourceSnapshotSha256);
            writer.WriteString("requestSha256", envelope.RequestSha256);
            writer.WriteString("producerIdentity", envelope.ProducerIdentity);
            writer.WriteString("sourceRevision", envelope.SourceRevision);
            writer.WriteString("canonicalHwirStatus", envelope.CanonicalHwirStatus);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static PrototypeCandidateEnvelopeV1 Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw Refuse("Envelope size is outside bounds.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 8)
                throw Refuse("Envelope must contain exactly eight properties.");
            string Read(string name) => root.TryGetProperty(name, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Refuse($"Missing {name}.");
            PrototypeCandidateEnvelopeV1 result = new PrototypeCandidateEnvelopeV1(Read("schema"), Read("status"),
                Read("candidateDesignDigest"), Read("sourceSnapshotSha256"), Read("requestSha256"),
                Read("producerIdentity"), Read("sourceRevision"), Read("canonicalHwirStatus"));
            Validate(result);
            if (!Serialize(result).AsSpan().SequenceEqual(bytes))
                throw Refuse("Envelope bytes are not canonical or contain duplicate/unknown properties.");
            return result;
        }
        catch (JsonException e) { throw Refuse("Malformed envelope: " + e.Message); }
    }

    private static void Validate(PrototypeCandidateEnvelopeV1 value)
    {
        if (value.Schema != Schema || value.Status != "CandidateOnly" ||
            value.SourceRevision != "NotEstablished" || value.CanonicalHwirStatus != "NotRun" ||
            !Digest(value.CandidateDesignDigest) || !Digest(value.SourceSnapshotSha256) ||
            !Digest(value.RequestSha256) || string.IsNullOrWhiteSpace(value.ProducerIdentity) ||
            value.ProducerIdentity.Length > 512 || value.ProducerIdentity.Any(char.IsControl))
            throw Refuse("Envelope identity, hashes, or non-promotable status is invalid.");
    }

    private static bool Digest(string value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static HwCanonicalException Refuse(string message) =>
        new("HWI0410", message);
}
