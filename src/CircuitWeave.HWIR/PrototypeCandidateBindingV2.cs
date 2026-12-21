using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>
/// Prototype-only binding of validated candidate semantics to the exact source
/// bytes and owned symbol selected by an upstream compiler. This is not HWIR
/// v0.1 and does not establish a Git revision, canonical-HWIR admission, or RTL.
/// </summary>
public sealed record PrototypeCandidateBindingV2(
    string Schema,
    string Status,
    string CandidateDesignDigest,
    string SourceSnapshotSha256,
    string RequestSha256,
    string ProducerIdentity,
    string SourceRevision,
    string CanonicalHwirStatus,
    string SourcePath,
    string DeclaringType,
    string MethodSignature,
    string SourceFileSha256,
    string SelectedSymbolSha256,
    string RoslynSymbolSha256);

public static class PrototypeCandidateBindingV2Codec
{
    public const string Schema = "circuitweave.hwir-prototype-candidate-binding/v2";
    private const int MaxBytes = 16 * 1024;
    private const string SymbolDomain = "CircuitWeave/HWIR/prototype-owned-symbol/v1\n";
    public static PrototypeCandidateBindingV2 Create(HwPrototypeValidatedDesign candidate,
        string sourceSnapshotSha256, string requestSha256, string producerIdentity,
        string sourcePath, string declaringType, string methodSignature, ReadOnlySpan<byte> sourceBytes,
        string roslynSymbolSha256 = "NotEstablished")
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Status != "CandidateOnly" || candidate.ProvenanceGaps is null ||
            !candidate.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal))
            throw Refuse("Only an explicitly unpinned prototype candidate can be bound.");
        ValidateText(sourcePath, nameof(sourcePath), 2048);
        ValidateText(declaringType, nameof(declaringType), 1024);
        ValidateText(methodSignature, nameof(methodSignature), 2048);
        string fileSha = Sha256(sourceBytes);
        string symbolSha = ComputeSelectedSymbolSha256(sourcePath, declaringType, methodSignature, fileSha);
        PrototypeCandidateBindingV2 binding = new PrototypeCandidateBindingV2(Schema, "CandidateOnly",
            candidate.CandidateDesignDigest, sourceSnapshotSha256, requestSha256, producerIdentity,
            "NotEstablished", "NotRun", sourcePath, declaringType, methodSignature, fileSha, symbolSha,
            roslynSymbolSha256);
        Validate(binding);
        return binding;
    }

    public static string ComputeSelectedSymbolSha256(string sourcePath, string declaringType,
        string methodSignature, string sourceFileSha256)
    {
        ValidateText(sourcePath, nameof(sourcePath), 2048);
        ValidateText(declaringType, nameof(declaringType), 1024);
        ValidateText(methodSignature, nameof(methodSignature), 2048);
        if (!Digest(sourceFileSha256)) throw Refuse("Source file digest is invalid.");
        string identity = string.Join("\n", sourcePath, declaringType, methodSignature, sourceFileSha256);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(SymbolDomain + identity)));
    }

    public static byte[] Serialize(PrototypeCandidateBindingV2 value)
    {
        Validate(value);
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("schema", value.Schema); w.WriteString("status", value.Status);
            w.WriteString("candidateDesignDigest", value.CandidateDesignDigest);
            w.WriteString("sourceSnapshotSha256", value.SourceSnapshotSha256);
            w.WriteString("requestSha256", value.RequestSha256); w.WriteString("producerIdentity", value.ProducerIdentity);
            w.WriteString("sourceRevision", value.SourceRevision); w.WriteString("canonicalHwirStatus", value.CanonicalHwirStatus);
            w.WriteString("sourcePath", value.SourcePath); w.WriteString("declaringType", value.DeclaringType);
            w.WriteString("methodSignature", value.MethodSignature); w.WriteString("sourceFileSha256", value.SourceFileSha256);
            w.WriteString("selectedSymbolSha256", value.SelectedSymbolSha256);
            w.WriteString("roslynSymbolSha256", value.RoslynSymbolSha256); w.WriteEndObject();
        }
        return stream.ToArray();
    }

    public static PrototypeCandidateBindingV2 Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw Refuse("Binding size is outside bounds.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 14)
                throw Refuse("Binding must contain exactly fourteen properties.");
            string Read(string key) => root.TryGetProperty(key, out JsonElement item) && item.ValueKind == JsonValueKind.String
                ? item.GetString()! : throw Refuse($"Missing {key}.");
            PrototypeCandidateBindingV2 value = new PrototypeCandidateBindingV2(Read("schema"), Read("status"),
                Read("candidateDesignDigest"), Read("sourceSnapshotSha256"), Read("requestSha256"),
                Read("producerIdentity"), Read("sourceRevision"), Read("canonicalHwirStatus"),
                Read("sourcePath"), Read("declaringType"), Read("methodSignature"),
                Read("sourceFileSha256"), Read("selectedSymbolSha256"), Read("roslynSymbolSha256"));
            Validate(value);
            if (!Serialize(value).AsSpan().SequenceEqual(bytes)) throw Refuse("Binding is not canonical JSON.");
            return value;
        }
        catch (JsonException e) { throw Refuse("Malformed binding: " + e.Message); }
    }

    private static void Validate(PrototypeCandidateBindingV2 v)
    {
        if (v.Schema != Schema || v.Status != "CandidateOnly" || v.SourceRevision != "NotEstablished" ||
            v.CanonicalHwirStatus != "NotRun" || !Digest(v.CandidateDesignDigest) ||
            !Digest(v.SourceSnapshotSha256) || !Digest(v.RequestSha256) || !Digest(v.SourceFileSha256) ||
            !Digest(v.SelectedSymbolSha256) ||
            !(v.RoslynSymbolSha256 == "NotEstablished" || Digest(v.RoslynSymbolSha256)) ||
            string.IsNullOrWhiteSpace(v.ProducerIdentity) ||
            v.ProducerIdentity.Length > 512 || v.ProducerIdentity.Any(char.IsControl))
            throw Refuse("Binding identity, hashes, or non-promotable status is invalid.");
        ValidateText(v.SourcePath, nameof(v.SourcePath), 2048);
        ValidateText(v.DeclaringType, nameof(v.DeclaringType), 1024);
        ValidateText(v.MethodSignature, nameof(v.MethodSignature), 2048);
        if (ComputeSelectedSymbolSha256(v.SourcePath, v.DeclaringType, v.MethodSignature, v.SourceFileSha256) != v.SelectedSymbolSha256)
            throw Refuse("Selected symbol digest does not bind the declared identity and source bytes.");
    }

    private static void ValidateText(string value, string name, int max)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Any(char.IsControl))
            throw Refuse($"{name} is missing or outside bounds.");
    }
    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Digest(string value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static HwCanonicalException Refuse(string message) => new("HWI0411", message);
}
