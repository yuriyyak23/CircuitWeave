using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Validates an externally pinned copy of every managed image in one Csc load observation.</summary>
public static class CSharpHlsCscRuntimeImageBundleV1Reader
{
    public const string Schema = "circuitweave.8080-csc-runtime-image-bundle/v1";
    public const string Qualification = "DiagnosticOnly";
    public const string Admission = "NotAdmitted";
    public const int MaximumManifestBytes = 2 * 1024 * 1024;
    public const int MaximumObservationBytes = 4 * 1024 * 1024;
    public const int MaximumImages = 4096;
    public const int MaximumImageBytes = 64 * 1024 * 1024;
    public const long MaximumTotalImageBytes = 1024L * 1024 * 1024;
    private const int MaximumJsonDepth = 32;

    private static readonly string[] ManifestFields =
        ["schema", "qualification", "admission", "runId", "processId", "loadObservationSha256", "images"];
    private static readonly string[] ImageFields =
        ["identity", "observedPath", "relativePath", "byteLength", "sha256"];
    private static readonly string[] ObservationFields =
        ["schema", "qualification", "hashScope", "terminal", "processId", "processPath", "commandLine",
         "assemblyCount", "maximumAssemblyCount", "truncated", "assemblies", "binderEvents", "binderEventsTruncated"];
    private static readonly string[] ObservedImageFields =
        ["identity", "location", "fileByteLength", "fileSha256", "fileCaptureStatus", "loadContextName"];

    /// <summary>
    /// Verifies an externally pinned v1 image inventory and exact byte map against the retained Csc load observation.
    /// A successful result is diagnostic only; it does not claim that every possible dependency was observed.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> manifestBytes, string expectedManifestSha256,
        ReadOnlySpan<byte> observationBytes, string expectedObservationSha256,
        string expectedRunId, int expectedProcessId,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images,
        out CSharpHlsCscRuntimeImageBundleV1Result? result, out string error)
    {
        result = null;
        error = string.Empty;
        try
        {
            if (manifestBytes.Length is < 2 or > MaximumManifestBytes ||
                observationBytes.Length is < 2 or > MaximumObservationBytes)
                throw new InvalidDataException("Bundle or load observation is empty or over its byte limit.");
            RequireSha(expectedManifestSha256, "external bundle SHA-256");
            RequireSha(expectedObservationSha256, "external observation SHA-256");
            if (!Eq(Hash(manifestBytes), expectedManifestSha256)) throw new InvalidDataException("Bundle bytes do not match the external SHA-256 pin.");
            if (!Eq(Hash(observationBytes), expectedObservationSha256)) throw new InvalidDataException("Load observation bytes do not match the external SHA-256 pin.");
            if (string.IsNullOrWhiteSpace(expectedRunId) || expectedRunId.Length > 128 || expectedProcessId <= 0 || images is null)
                throw new InvalidDataException("Expected run/process identity or image map is invalid.");

            using JsonDocument md = Parse(manifestBytes, "runtime image bundle");
            JsonElement manifest = md.RootElement;
            Closed(manifest, ManifestFields, "runtime image bundle");
            Match(Text(manifest, "schema"), Schema, "bundle schema");
            Match(Text(manifest, "qualification"), Qualification, "bundle qualification");
            Match(Text(manifest, "admission"), Admission, "bundle admission");
            Match(Text(manifest, "runId"), expectedRunId, "run ID");
            Match(Int(manifest, "processId", 1, int.MaxValue), expectedProcessId, "Csc process ID");
            Match(Text(manifest, "loadObservationSha256"), expectedObservationSha256, "load-observation SHA-256");

            using JsonDocument od = Parse(observationBytes, "Csc load observation");
            JsonElement observation = od.RootElement;
            Closed(observation, ObservationFields, "Csc load observation");
            Match(Text(observation, "schema"), "circuitweave.csc-managed-assembly-load-observation/v3", "load-observation schema");
            Match(Text(observation, "qualification"), Qualification, "load-observation qualification");
            Match(Int(observation, "processId", 1, int.MaxValue), expectedProcessId, "observed process ID");
            Match(Int(observation.GetProperty("terminal"), "environmentExitCodeAtEvent", 0, 0), 0, "Csc exit code");
            Match(Text(observation.GetProperty("terminal"), "event"), "ProcessExit", "terminal event");
            if (observation.GetProperty("truncated").ValueKind != JsonValueKind.False ||
                observation.GetProperty("binderEventsTruncated").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Truncated load or binder observations cannot be used for an image bundle.");

            JsonElement observedRows = observation.GetProperty("assemblies");
            JsonElement bundleRows = manifest.GetProperty("images");
            int observedCount = Int(observation, "assemblyCount", 0, MaximumImages);
            if (observedCount == 0 || observedCount != observedRows.GetArrayLength() || observedCount != bundleRows.GetArrayLength() ||
                images.Count != observedCount || observedCount > MaximumImages)
                throw new InvalidDataException("Bundle inventory does not exactly cover the untruncated load observation.");

            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenIdentityPath = new HashSet<string>(StringComparer.Ordinal);
            long totalBytes = 0;
            for (int i = 0; i < observedCount; i++)
            {
                JsonElement observed = observedRows[i];
                JsonElement row = bundleRows[i];
                Closed(observed, ObservedImageFields, "observed image");
                Closed(row, ImageFields, "bundle image");
                string identity = Text(observed, "identity");
                string observedPath = Text(observed, "location");
                string relativePath = Text(row, "relativePath");
                long length = Int64(row, "byteLength", 1, MaximumImageBytes);
                string sha = Text(row, "sha256");
                RequireSha(sha, "image SHA-256");
                Match(Text(row, "identity"), identity, "observed assembly identity");
                Match(Text(row, "observedPath"), observedPath, "observed assembly path");
                Match(Text(observed, "fileCaptureStatus"), "FileBytesHashed", "observed image byte status");
                Match(Int64(observed, "fileByteLength", 1, MaximumImageBytes), length, "observed image byte length");
                Match(Text(observed, "fileSha256"), sha, "observed image SHA-256");
                ValidateRelativePath(relativePath);
                if (!seenPaths.Add(relativePath) || !seenIdentityPath.Add(identity + "\n" + observedPath))
                    throw new InvalidDataException("Bundle contains duplicate paths or observed image rows.");
                if (!images.TryGetValue(relativePath, out ReadOnlyMemory<byte> bytes))
                    throw new InvalidDataException("Bundle image bytes are missing: " + relativePath);
                if (bytes.Length != length || !Eq(Hash(bytes.Span), sha))
                    throw new InvalidDataException("Bundle image bytes differ from the observation: " + relativePath);
                string peIdentity;
                try { peIdentity = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(bytes); }
                catch (Exception ex) when (ex is BadImageFormatException or IOException or InvalidOperationException)
                { throw new InvalidDataException("Bundle image is not a readable managed PE: " + relativePath, ex); }
                if (!IdentityEquals(peIdentity, identity))
                    throw new InvalidDataException("Bundle PE identity differs from the observed managed assembly identity.");
                totalBytes = checked(totalBytes + length);
                if (totalBytes > MaximumTotalImageBytes) throw new InvalidDataException("Bundle total image bytes exceed the diagnostic limit.");
            }
            if (images.Keys.Any(path => !seenPaths.Contains(path)))
                throw new InvalidDataException("Image map contains unreferenced files.");

            result = new(Schema, "RetainedImagesVerifiedNotAdmitted", expectedRunId, expectedProcessId,
                observedCount, totalBytes, expectedObservationSha256, "DependencyClosureNotEstablished");
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or ArgumentException or
            KeyNotFoundException or InvalidOperationException or OverflowException or FormatException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> bytes, string label)
    {
        JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = MaximumJsonDepth,
            AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        { doc.Dispose(); throw new InvalidDataException(label + " must be a JSON object."); }
        Duplicates(doc.RootElement, label);
        return doc;
    }
    private static void Duplicates(JsonElement element, string label)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException(label + " contains duplicate properties.");
                Duplicates(property.Value, label);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray()) Duplicates(item, label);
    }
    private static void Closed(JsonElement obj, string[] fields, string label)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException(label + " must be an object.");
        HashSet<string> allowed = new HashSet<string>(fields, StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty p in obj.EnumerateObject())
            if (!allowed.Contains(p.Name) || !seen.Add(p.Name)) throw new InvalidDataException(label + " has an unknown or duplicate field.");
        if (seen.Count != allowed.Count) throw new InvalidDataException(label + " is missing a required field.");
    }
    private static string Text(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Missing or invalid string: " + name);
        string text = value.GetString()!;
        if (text.Length is < 1 or > 4096) throw new InvalidDataException("String length is invalid: " + name);
        return text;
    }
    private static int Int(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) || number < min || number > max)
            throw new InvalidDataException("Missing or invalid integer: " + name);
        return number;
    }
    private static long Int64(JsonElement obj, string name, long min, long max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt64(out long number) || number < min || number > max)
            throw new InvalidDataException("Missing or invalid integer: " + name);
        return number;
    }
    private static void ValidateRelativePath(string path)
    {
        if (path.Length > 4096 || Path.IsPathRooted(path) || path.Contains('\\') ||
            path.Split('/').Any(part => part.Length == 0 || part is "." or "..") ||
            path.Any(ch => char.IsControl(ch) || ch == ':'))
            throw new InvalidDataException("Bundle path is not a canonical safe relative path.");
    }
    private static void RequireSha(string value, string label)
    {
        if (value.Length != 64 || value.Any(ch => !Uri.IsHexDigit(ch)) || value.Any(char.IsUpper))
            throw new InvalidDataException("Invalid lowercase " + label + ".");
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Eq(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);
    private static bool IdentityEquals(string left, string right) =>
        string.Equals(CanonicalIdentity(left), CanonicalIdentity(right), StringComparison.OrdinalIgnoreCase);
    private static string CanonicalIdentity(string value) => value.Replace(", ", ",", StringComparison.Ordinal).Trim();
    private static void Match(string actual, string expected, string label)
    { if (!Eq(actual, expected)) throw new InvalidDataException("Mismatch: " + label + "."); }
    private static void Match(int actual, int expected, string label)
    { if (actual != expected) throw new InvalidDataException("Mismatch: " + label + "."); }
    private static void Match(long actual, long expected, string label)
    { if (actual != expected) throw new InvalidDataException("Mismatch: " + label + "."); }
}

public sealed record CSharpHlsCscRuntimeImageBundleV1Result(string Schema, string Status, string RunId,
    int CscProcessId, int ImageCount, long TotalBytes, string LoadObservationSha256, string DependencyClosure);
