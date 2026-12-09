using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>
/// External trust pins supplied by a caller that is not reading the bundle itself.
/// This proposed reader never treats self-asserted bundle fields as trusted pins.
/// </summary>
public sealed record PrototypeCandidateProjectBundleExpectedPinsV1(
    string RunId,
    string RequestSha256,
    string CscCaptureSha256,
    string CandidateHandoffSha256,
    string ProducerId,
    string ProducerSha256,
    string SelectedSourcePath,
    string SelectedSourceSha256,
    string DeclaringType,
    string MethodSignature,
    string SelectedSymbolSha256);

public sealed record PrototypeCandidateProjectBundleSourceFileV1(
    string Path,
    int ByteLength,
    string Sha256,
    byte[] Bytes);

/// <summary>
/// Proposed, read-only result. It intentionally contains only the Prototype type;
/// it cannot be passed to strict passes or RTL backends as HwValidatedDesign.
/// </summary>
public sealed record PrototypeCandidateProjectBundleCandidateOnlyV1(
    string RunId,
    string RequestSha256,
    string CscCaptureSha256,
    string CandidateHandoffSha256,
    string ProducerId,
    string ProducerSha256,
    string SelectedSourcePath,
    string SelectedSourceSha256,
    string DeclaringType,
    string MethodSignature,
    string SelectedSymbolSha256,
    IReadOnlyList<PrototypeCandidateProjectBundleSourceFileV1> Sources,
    HwPrototypeValidatedDesign Candidate,
    string RawHwirSha256,
    string CanonicalHwirSha256,
    string RtlStatus,
    IReadOnlyList<string> RtlFiles,
    string SourceRevision,
    string SourceToRtl);

/// <summary>
/// Proposed/unconnected U3 reader-only boundary. It is not owner-approved and is
/// not wired to a request path, writer, host, Studio loader, or emitter. The outer
/// bundle is a CandidateOnly projection and never grants strict admission.
/// </summary>
public static class PrototypeCandidateProjectBundleReaderV1
{
    public const string Schema = "circuitweave.hwir-prototype-project-bundle/v1";
    private const int MaxBundleBytes = 32 * 1024 * 1024;
    private const int MaxSources = 256;
    private const int MaxSourceBytes = 4 * 1024 * 1024;
    private const int MaxTotalSourceBytes = 16 * 1024 * 1024;
    private const int MaxSourcePathLength = 1024;

    public static PrototypeCandidateProjectBundleCandidateOnlyV1 Read(
        ReadOnlySpan<byte> bundleBytes,
        PrototypeCandidateProjectBundleExpectedPinsV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (bundleBytes.Length is 0 or > MaxBundleBytes)
            throw Refuse("Project bundle size is outside bounds.");
        ValidateExpected(expected);

        try
        {
            using JsonDocument document = JsonDocument.Parse(bundleBytes.ToArray(),
                new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement root = document.RootElement;
            Object(root, "schema", "qualification", "requestedMode", "effectiveMode", "run",
                "sourceRevision", "sourceInventory", "selectedDeclaration", "designSet", "rtl", "sourceToRtl");
            if (String(root, "schema") != Schema ||
                String(root, "qualification") != "CandidateOnly" ||
                String(root, "requestedMode") != "Prototype" ||
                String(root, "effectiveMode") != "Prototype")
                throw Refuse("Bundle version, qualification, or requested/effective mode is unsupported.");

            JsonElement run = Property(root, "run");
            Object(run, "runId", "requestSha256", "cscCaptureSha256", "candidateHandoffSha256",
                "producerId", "producerSha256");
            string runId = String(run, "runId");
            string requestSha = Digest(run, "requestSha256");
            string cscSha = Digest(run, "cscCaptureSha256");
            string handoffSha = Digest(run, "candidateHandoffSha256");
            string producerId = String(run, "producerId");
            string producerSha = Digest(run, "producerSha256");
            if (runId != expected.RunId || requestSha != expected.RequestSha256 ||
                cscSha != expected.CscCaptureSha256 || handoffSha != expected.CandidateHandoffSha256 ||
                producerId != expected.ProducerId || producerSha != expected.ProducerSha256)
                throw Refuse("Run/request/capture/handoff/producer pins do not match caller expectations.");

            string sourceRevision = String(root, "sourceRevision");
            if (sourceRevision != "NotEstablished")
                throw Refuse("Prototype source revision cannot be promoted by this reader.");

            IReadOnlyList<PrototypeCandidateProjectBundleSourceFileV1> sources = ReadSources(
                Property(root, "sourceInventory"));
            JsonElement declaration = Property(root, "selectedDeclaration");
            Object(declaration, "sourcePath", "sourceSha256", "declaringType", "methodSignature", "symbolSha256", "rootModule");
            string sourcePath = String(declaration, "sourcePath");
            string sourceSha = Digest(declaration, "sourceSha256");
            string declaringType = String(declaration, "declaringType");
            string methodSignature = String(declaration, "methodSignature");
            string symbolSha = Digest(declaration, "symbolSha256");
            string rootModule = String(declaration, "rootModule");
            SafeRelativePath(sourcePath);
            if (sourcePath != expected.SelectedSourcePath || sourceSha != expected.SelectedSourceSha256 ||
                declaringType != expected.DeclaringType || methodSignature != expected.MethodSignature ||
                symbolSha != expected.SelectedSymbolSha256)
                throw Refuse("Selected declaration/source/symbol pins do not match caller expectations.");
            PrototypeCandidateProjectBundleSourceFileV1[] selectedSources = sources
                .Where(source => source.Path == sourcePath && source.Sha256 == sourceSha).ToArray();
            if (selectedSources.Length != 1)
                throw Refuse("Selected source must match exactly one byte-pinned inventory row.");

            JsonElement designSet = Property(root, "designSet");
            Object(designSet, "topModule", "innerHwirBase64", "rawHwirSha256", "canonicalHwirSha256", "candidateDesignDigest", "candidatePayloadBase64");
            string topModule = String(designSet, "topModule");
            string rawHwirSha = Digest(designSet, "rawHwirSha256");
            string canonicalHwirSha = Digest(designSet, "canonicalHwirSha256");
            string candidateDigest = Digest(designSet, "candidateDesignDigest");
            byte[] innerHwir = Base64(designSet, "innerHwirBase64", 8 * 1024 * 1024);
            if (Sha(innerHwir) != rawHwirSha)
                throw Refuse("Exact inner HWIR bytes do not match the raw payload SHA-256.");

            byte[] payloadBytes = Base64(designSet, "candidatePayloadBase64", 12 * 1024 * 1024);
            (PrototypeCandidatePayloadV1 Artifact, HwPrototypeValidatedDesign Candidate) payload =
                PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes);
            byte[] payloadHwir = Base64String(payload.Artifact.PayloadBase64, 8 * 1024 * 1024);
            if (!payloadHwir.AsSpan().SequenceEqual(innerHwir) ||
                payload.Artifact.PayloadSha256 != rawHwirSha ||
                payload.Artifact.CandidateDesignDigest != candidateDigest ||
                payload.Candidate.CandidateDesignDigest != candidateDigest ||
                payload.Candidate.Design.TopModule != topModule || topModule != rootModule)
                throw Refuse("Candidate payload, exact HWIR bytes, top, or candidate digest disagree.");

            string computedCanonicalSha = new CanonicalHwirSerializer().ComputeSha256(payload.Candidate.Design);
            if (computedCanonicalSha != canonicalHwirSha || canonicalHwirSha == rawHwirSha ||
                canonicalHwirSha == candidateDigest)
                throw Refuse("Canonical HWIR and candidate digest domains do not match the decoded design.");

            JsonElement rtl = Property(root, "rtl");
            Object(rtl, "status", "files");
            if (String(rtl, "status") != "NotRun" ||
                Property(rtl, "files").ValueKind != JsonValueKind.Array ||
                Property(rtl, "files").GetArrayLength() != 0)
                throw Refuse("This Proposed CandidateOnly reader refuses RTL promotion or unpinned RTL files.");
            string sourceToRtl = String(root, "sourceToRtl");
            if (sourceToRtl != "Unmapped")
                throw Refuse("Source-to-RTL lineage cannot be promoted by this reader.");

            return new PrototypeCandidateProjectBundleCandidateOnlyV1(
                runId, requestSha, cscSha, handoffSha, producerId, producerSha,
                sourcePath, sourceSha, declaringType, methodSignature, symbolSha,
                sources, payload.Candidate, rawHwirSha, canonicalHwirSha, "NotRun",
                Array.Empty<string>(), "NotEstablished", "Unmapped");
        }
        catch (HwCanonicalException) { throw; }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException or InvalidOperationException)
        {
            throw Refuse("Malformed Prototype project bundle: " + e.Message);
        }
    }

    private static IReadOnlyList<PrototypeCandidateProjectBundleSourceFileV1> ReadSources(JsonElement inventory)
    {
        Object(inventory, "files");
        JsonElement files = Property(inventory, "files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() is < 1 or > MaxSources)
            throw Refuse("Source inventory count is outside bounds.");
        List<PrototypeCandidateProjectBundleSourceFileV1> result = new(files.GetArrayLength());
        HashSet<string> paths = new(StringComparer.Ordinal);
        int total = 0;
        foreach (JsonElement row in files.EnumerateArray())
        {
            Object(row, "path", "byteLength", "sha256", "contentBase64");
            string path = String(row, "path");
            SafeRelativePath(path);
            if (!paths.Add(path)) throw Refuse("Source inventory has a duplicate path.");
            int byteLength = Integer(row, "byteLength");
            if (byteLength is < 1 or > MaxSourceBytes) throw Refuse("Source file length is outside bounds.");
            byte[] bytes = Base64(row, "contentBase64", MaxSourceBytes);
            string sha = Digest(row, "sha256");
            if (bytes.Length != byteLength || Sha(bytes) != sha)
                throw Refuse("Source inventory byte length or digest mismatch.");
            total = checked(total + bytes.Length);
            if (total > MaxTotalSourceBytes) throw Refuse("Source inventory exceeds total byte bound.");
            result.Add(new(path, byteLength, sha, bytes));
        }
        return result;
    }

    private static void ValidateExpected(PrototypeCandidateProjectBundleExpectedPinsV1 value)
    {
        if (string.IsNullOrWhiteSpace(value.RunId) || string.IsNullOrWhiteSpace(value.ProducerId) ||
            value.ProducerId.Length > 128 || value.ProducerId.Any(char.IsControl) ||
            !IsDigest(value.RequestSha256) || !IsDigest(value.CscCaptureSha256) ||
            !IsDigest(value.CandidateHandoffSha256) || !IsDigest(value.ProducerSha256) ||
            !IsDigest(value.SelectedSourceSha256) || !IsDigest(value.SelectedSymbolSha256) ||
            string.IsNullOrWhiteSpace(value.DeclaringType) || string.IsNullOrWhiteSpace(value.MethodSignature))
            throw Refuse("Caller expectations are incomplete or malformed.");
        SafeRelativePath(value.SelectedSourcePath);
    }

    private static void Object(JsonElement element, params string[] exactNames)
    {
        if (element.ValueKind != JsonValueKind.Object) throw Refuse("Expected an object.");
        HashSet<string> expected = new(exactNames, StringComparer.Ordinal);
        HashSet<string> actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!actual.Add(property.Name)) throw Refuse("Duplicate JSON property.");
        if (!actual.SetEquals(expected)) throw Refuse("Object has missing or unknown properties.");
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) ? value : throw Refuse($"Missing {name}.");

    private static string String(JsonElement element, string name)
    {
        JsonElement value = Property(element, name);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
            throw Refuse($"{name} must be a non-empty string.");
        return value.GetString()!;
    }

    private static int Integer(JsonElement element, string name)
    {
        JsonElement value = Property(element, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int parsed)
            ? parsed : throw Refuse($"{name} must be a bounded integer.");
    }

    private static string Digest(JsonElement element, string name)
    {
        string value = String(element, name);
        if (!IsDigest(value)) throw Refuse($"{name} is not a lowercase SHA-256 digest.");
        return value;
    }

    private static byte[] Base64(JsonElement element, string name, int maximumBytes) =>
        Base64String(String(element, name), maximumBytes);

    private static byte[] Base64String(string value, int maximumBytes)
    {
        if (value.Length > ((maximumBytes + 2L) / 3L) * 4L)
            throw Refuse("Base64 payload exceeds its encoded-size bound.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(value); }
        catch (FormatException) { throw Refuse("Base64 payload is malformed."); }
        if (bytes.Length > maximumBytes || Convert.ToBase64String(bytes) != value)
            throw Refuse("Base64 payload is oversized or noncanonical.");
        return bytes;
    }

    private static void SafeRelativePath(string path)
    {
        if (path.Length is 0 or > MaxSourcePathLength || path.StartsWith('/') ||
            path.Contains('\\') || path.Contains(':') || path.Any(char.IsControl))
            throw Refuse("Source path must be a bounded canonical relative path.");
        string[] components = path.Split('/');
        if (components.Any(component => component.Length == 0 || component is "." or ".."))
            throw Refuse("Source path contains an empty or traversal component.");
    }

    private static bool IsDigest(string value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static HwCanonicalException Refuse(string message) => new("HWI0425", message);
}
