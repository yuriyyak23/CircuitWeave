using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsProcessIsolationArtifactPinV1(string Id, string Kind, long ByteLength, string Sha256);

/// <summary>Independent transaction values supplied by the parent host, never read from the receipt.</summary>
public sealed record CSharpHlsProcessIsolationReceiptPinsV1(
    string RunId, string RequestedMode, string EffectiveMode, string RequestSha256, string SnapshotSha256,
    string SessionSha256, string ProducerId, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string HostImageSha256, string HostSourceSnapshotSha256, int ProcessId, long CreationTimeFileTimeUtc,
    string ReadGrantSetSha256, string WriteGrantSetSha256, int ActiveProcessLimit, long JobMemoryLimitBytes,
    int TimeoutMilliseconds, string ManifestSha256, string BoundedReceiptSha256,
    IReadOnlyList<CSharpHlsProcessIsolationArtifactPinV1> Artifacts);

public sealed record CSharpHlsProcessIsolationReceiptViewV1(string RunId, string RequestedMode,
    string EffectiveMode, string RequestSha256, string SnapshotSha256, string SessionSha256,
    string ProducerId, int ProcessId, long CreationTimeFileTimeUtc, int ArtifactCount,
    string Disposition, string Admission, string Authentication);

/// <summary>
/// Read-only bounded structural reader. A matching receipt remains CandidateOnly and does not
/// authenticate a live process; only an in-memory parent transaction can supply trusted pins.
/// </summary>
public static class CSharpHlsProcessIsolationReceiptReaderV1
{
    public const string Schema = "circuitweave.csharp-hls-process-isolation-receipt/v1";
    public const string AuthenticationNotEstablished = "AuthenticationNotEstablished";
    public const int MaximumBytes = 256 * 1024;
    public const int MaximumArtifacts = 128;
    private const long MaximumArtifactBytes = 64L * 1024 * 1024;
    private const string ArtifactSetDomain = "CircuitWeave/CSharpHls/ProcessIsolationArtifactSet/v1\n";

    public static bool TryRead(ReadOnlySpan<byte> receiptBytes, CSharpHlsProcessIsolationReceiptPinsV1 pins,
        out CSharpHlsProcessIsolationReceiptViewV1? receipt, out string error)
    {
        receipt = null;
        error = string.Empty;
        if (pins is null) return Refuse("Externally supplied transaction pins are required.", out error);
        if (receiptBytes.Length is < 2 or > MaximumBytes) return Refuse("Receipt length is outside the 256 KiB bound.", out error);
        if (!ValidPins(pins)) return Refuse("One or more external transaction pins are malformed.", out error);

        try
        {
            using JsonDocument doc = JsonDocument.Parse(receiptBytes.ToArray(), new JsonDocumentOptions
            { MaxDepth = 12, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            JsonElement root = doc.RootElement;
            CheckObject(root, ["schemaVersion", "disposition", "runId", "requestedMode", "effectiveMode", "requestSha256", "snapshotSha256", "sessionSha256", "producerId", "producerImageSha256", "producerSourceSnapshotSha256", "hostImageSha256", "hostSourceSnapshotSha256", "process", "isolation", "execution", "publication"]);
            Match(Text(root, "schemaVersion"), Schema, "schema");
            Match(Text(root, "disposition"), "CandidateOnly", "disposition");
            string run = Text(root, "runId"), requested = Text(root, "requestedMode"), effective = Text(root, "effectiveMode");
            Match(requested, "Prototype", "requested mode"); Match(effective, requested, "effective mode");
            string request = Hash(root, "requestSha256"), snapshot = Hash(root, "snapshotSha256"), session = Hash(root, "sessionSha256");
            string producer = Text(root, "producerId"), producerImage = Hash(root, "producerImageSha256"), producerSource = Hash(root, "producerSourceSnapshotSha256");
            string hostImage = Hash(root, "hostImageSha256"), hostSource = Hash(root, "hostSourceSnapshotSha256");

            JsonElement process = Get(root, "process"); CheckObject(process, ["processId", "creationTimeFileTimeUtc"]);
            int processId = Int(process, "processId", 1, int.MaxValue);
            long creation = Long(process, "creationTimeFileTimeUtc", 1, long.MaxValue);

            JsonElement iso = Get(root, "isolation");
            CheckObject(iso, ["model", "capabilityCount", "readGrantSetSha256", "writeGrantSetSha256", "activeProcessLimit", "jobMemoryLimitBytes", "timeoutMilliseconds", "appContainerProfileDeleted", "jobClosed", "aclsRestored", "externalWorkingDirectoryAliasRemoved"]);
            Match(Text(iso, "model"), "WindowsAppContainerCapabilityFree", "isolation model");
            Match(Int(iso, "capabilityCount", 0, 0), 0, "capability count");
            string readGrant = Hash(iso, "readGrantSetSha256"), writeGrant = Hash(iso, "writeGrantSetSha256");
            int active = Int(iso, "activeProcessLimit", 1, 64);
            long memory = Long(iso, "jobMemoryLimitBytes", 1, 8L * 1024 * 1024 * 1024);
            int timeout = Int(iso, "timeoutMilliseconds", 1, 1_800_000);
            foreach (string field in new[] { "appContainerProfileDeleted", "jobClosed", "aclsRestored", "externalWorkingDirectoryAliasRemoved" })
                Match(Bool(iso, field), true, "cleanup " + field);

            JsonElement execution = Get(root, "execution"); CheckObject(execution, ["exitCode", "timedOut", "cancelled"]);
            Match(Int(execution, "exitCode", 0, 0), 0, "exit code");
            Match(Bool(execution, "timedOut"), false, "timeout"); Match(Bool(execution, "cancelled"), false, "cancellation");

            JsonElement pub = Get(root, "publication"); CheckObject(pub, ["manifestSha256", "boundedReceiptSha256", "artifactSetSha256", "artifacts"]);
            string manifest = Hash(pub, "manifestSha256"), bounded = Hash(pub, "boundedReceiptSha256"), artifactSet = Hash(pub, "artifactSetSha256");
            JsonElement rows = Get(pub, "artifacts");
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaximumArtifacts)
                throw new InvalidDataException("Artifact count is outside its bounded range.");
            List<CSharpHlsProcessIsolationArtifactPinV1> actualArtifacts = new List<CSharpHlsProcessIsolationArtifactPinV1>();
            string? previous = null;
            foreach (JsonElement row in rows.EnumerateArray())
            {
                CheckObject(row, ["id", "kind", "byteLength", "sha256"]);
                string id = Text(row, "id"), kind = Text(row, "kind");
                if (!SafeToken(id, 128) || !SafeToken(kind, 64) || (previous is not null && StringComparer.Ordinal.Compare(previous, id) >= 0))
                    throw new InvalidDataException("Artifact rows are invalid, duplicated or not sorted by ordinal ID.");
                previous = id;
                actualArtifacts.Add(new(id, kind, Long(row, "byteLength", 1, MaximumArtifactBytes), Hash(row, "sha256")));
            }
            string computedArtifactSet = ComputeArtifactSetSha256(actualArtifacts);
            Match(artifactSet, computedArtifactSet, "artifact-set digest");

            Match(run, pins.RunId, "run ID"); Match(requested, pins.RequestedMode, "requested mode pin"); Match(effective, pins.EffectiveMode, "effective mode pin");
            Match(request, pins.RequestSha256, "request digest"); Match(snapshot, pins.SnapshotSha256, "snapshot digest"); Match(session, pins.SessionSha256, "session digest");
            Match(producer, pins.ProducerId, "producer ID"); Match(producerImage, pins.ProducerImageSha256, "producer image"); Match(producerSource, pins.ProducerSourceSnapshotSha256, "producer source");
            Match(hostImage, pins.HostImageSha256, "host image"); Match(hostSource, pins.HostSourceSnapshotSha256, "host source");
            Match(processId, pins.ProcessId, "process ID"); Match(creation, pins.CreationTimeFileTimeUtc, "process creation time");
            Match(readGrant, pins.ReadGrantSetSha256, "read grant set"); Match(writeGrant, pins.WriteGrantSetSha256, "write grant set");
            Match(active, pins.ActiveProcessLimit, "active process limit"); Match(memory, pins.JobMemoryLimitBytes, "job memory limit"); Match(timeout, pins.TimeoutMilliseconds, "timeout limit");
            Match(manifest, pins.ManifestSha256, "manifest digest"); Match(bounded, pins.BoundedReceiptSha256, "bounded receipt digest");
            if (!actualArtifacts.SequenceEqual(pins.Artifacts)) throw new InvalidDataException("Artifacts differ from independently pinned publication rows.");

            receipt = new(run, requested, effective, request, snapshot, session, producer, processId, creation,
                actualArtifacts.Count, "CandidateOnly", "NotAdmitted", AuthenticationNotEstablished);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or OverflowException or KeyNotFoundException)
        { return Refuse(ex.Message, out error); }
    }

    public static string ComputeArtifactSetSha256(IEnumerable<CSharpHlsProcessIsolationArtifactPinV1> artifacts)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        CSharpHlsProcessIsolationArtifactPinV1[] ordered = artifacts.OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();
        StringBuilder sb = new StringBuilder(ArtifactSetDomain);
        string? prior = null;
        foreach (CSharpHlsProcessIsolationArtifactPinV1? a in ordered)
        {
            if (!SafeToken(a.Id, 128) || !SafeToken(a.Kind, 64) || a.ByteLength is < 1 or > MaximumArtifactBytes || !IsSha(a.Sha256) || (prior is not null && prior == a.Id))
                throw new ArgumentException("Artifact set contains an invalid or duplicate row.", nameof(artifacts));
            prior = a.Id;
            sb.Append(a.Id).Append('\t').Append(a.Kind).Append('\t').Append(a.ByteLength.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(a.Sha256).Append('\n');
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static bool ValidPins(CSharpHlsProcessIsolationReceiptPinsV1 p) =>
        !string.IsNullOrWhiteSpace(p.RunId) && p.RunId.Length <= 128 && p.RequestedMode == "Prototype" && p.EffectiveMode == p.RequestedMode &&
        IsSha(p.RequestSha256) && IsSha(p.SnapshotSha256) && IsSha(p.SessionSha256) && !string.IsNullOrWhiteSpace(p.ProducerId) && p.ProducerId.Length <= 256 &&
        IsSha(p.ProducerImageSha256) && IsSha(p.ProducerSourceSnapshotSha256) && IsSha(p.HostImageSha256) && IsSha(p.HostSourceSnapshotSha256) &&
        p.ProcessId > 0 && p.CreationTimeFileTimeUtc > 0 && IsSha(p.ReadGrantSetSha256) && IsSha(p.WriteGrantSetSha256) &&
        p.ActiveProcessLimit is > 0 and <= 64 && p.JobMemoryLimitBytes is > 0 and <= 8L * 1024 * 1024 * 1024 && p.TimeoutMilliseconds is > 0 and <= 1_800_000 &&
        IsSha(p.ManifestSha256) && IsSha(p.BoundedReceiptSha256) && p.Artifacts is { Count: > 0 and <= MaximumArtifacts };

    private static bool Refuse(string message, out string error) { error = message; return false; }
    private static void CheckObject(JsonElement e, string[] expected)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected object.");
        HashSet<string> allowed = new HashSet<string>(expected, StringComparer.Ordinal); HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in e.EnumerateObject()) if (!allowed.Contains(property.Name) || !seen.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate property: " + property.Name);
        if (seen.Count != allowed.Count) throw new InvalidDataException("Required property is missing.");
    }
    private static JsonElement Get(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Missing property: " + name);
    private static string Text(JsonElement e, string name) => Get(e, name).ValueKind == JsonValueKind.String && Get(e, name).GetString() is { Length: > 0 and <= 256 } value ? value : throw new InvalidDataException("Invalid text: " + name);
    private static string Hash(JsonElement e, string name) { string value = Text(e, name); if (!IsSha(value)) throw new InvalidDataException("Invalid SHA-256: " + name); return value; }
    private static int Int(JsonElement e, string name, int min, int max) => Get(e, name).TryGetInt32(out int value) && value >= min && value <= max ? value : throw new InvalidDataException("Invalid integer: " + name);
    private static long Long(JsonElement e, string name, long min, long max) => Get(e, name).TryGetInt64(out long value) && value >= min && value <= max ? value : throw new InvalidDataException("Invalid integer: " + name);
    private static bool Bool(JsonElement e, string name) => Get(e, name).ValueKind is JsonValueKind.True or JsonValueKind.False ? Get(e, name).GetBoolean() : throw new InvalidDataException("Invalid boolean: " + name);
    private static void Match<T>(T actual, T expected, string name) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Receipt mismatch: " + name); }
    private static bool SafeToken(string value, int max) => value.Length is > 0 && value.Length <= max && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-');
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
