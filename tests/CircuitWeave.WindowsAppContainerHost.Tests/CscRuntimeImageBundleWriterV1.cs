using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

/// <summary>Copies and hashes Csc load-observed PE images while the owning AppContainer staging tree still exists.</summary>
internal static class CscRuntimeImageBundleWriterV1
{
    private const int MaximumObservationBytes = 4 * 1024 * 1024;
    private const int MaximumImageCount = CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImages;
    private const int MaximumImageBytes = CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes;
    private const long MaximumTotalImageBytes = CSharpHlsCscRuntimeImageBundleV1Reader.MaximumTotalImageBytes;

    public static CscRuntimeImageBundleCaptureV1 Capture(string sandboxRoot, string runArtifactsDirectory,
        string runId, ReadOnlySpan<byte> observationBytes)
    {
        sandboxRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sandboxRoot));
        runArtifactsDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runArtifactsDirectory));
        if (observationBytes.Length is < 2 or > MaximumObservationBytes || string.IsNullOrWhiteSpace(runId) || runId.Length > 128)
            throw new InvalidDataException("Runtime-image capture observation or run identity is invalid.");
        EnsureNoReparse(sandboxRoot);
        EnsureNoReparse(runArtifactsDirectory);
        if (IsUnder(runArtifactsDirectory, sandboxRoot) || IsUnder(sandboxRoot, runArtifactsDirectory))
            throw new InvalidDataException("Runtime-image bundle and live sandbox must be disjoint trees.");
        if (!Directory.Exists(runArtifactsDirectory)) throw new DirectoryNotFoundException("Run artifact directory is missing.");

        using JsonDocument document = JsonDocument.Parse(observationBytes.ToArray(), new JsonDocumentOptions { MaxDepth = 16,
            AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        RejectDuplicates(document.RootElement);
        JsonElement observation = document.RootElement;
        if (GetText(observation, "schema") != "circuitweave.csc-managed-assembly-load-observation/v3" ||
            GetText(observation, "qualification") != "DiagnosticOnly" ||
            observation.GetProperty("truncated").ValueKind != JsonValueKind.False ||
            observation.GetProperty("binderEventsTruncated").ValueKind != JsonValueKind.False ||
            GetText(observation.GetProperty("terminal"), "event") != "ProcessExit" ||
            GetInt(observation.GetProperty("terminal"), "environmentExitCodeAtEvent", 0, 0) != 0)
            throw new InvalidDataException("Runtime-image capture requires an untruncated successful v3 Csc load observation.");
        string processPath = GetText(observation, "processPath");
        if (!Path.GetFileName(processPath).Equals("csc.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Observed runtime-image process is not csc.exe.");
        int processId = GetInt(observation, "processId", 1, int.MaxValue);
        JsonElement rows = observation.GetProperty("assemblies");
        int count = GetInt(observation, "assemblyCount", 1, MaximumImageCount);
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != count)
            throw new InvalidDataException("Managed-image observation count is incomplete.");

        string finalDirectory = Path.Combine(runArtifactsDirectory, "csc-runtime-image-bundle");
        if (Directory.Exists(finalDirectory) || File.Exists(finalDirectory))
            throw new InvalidDataException("Runtime-image bundle destination already exists.");
        string staging = finalDirectory + ".staging-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            List<object> manifestRows = new List<object>(count);
            Dictionary<string, ReadOnlyMemory<byte>> imageMap = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0;
            int index = 0;
            foreach (JsonElement row in rows.EnumerateArray())
            {
                string identity = GetText(row, "identity");
                string observedPath = GetText(row, "location");
                string status = GetText(row, "fileCaptureStatus");
                if (status != "FileBytesHashed") throw new InvalidDataException("Observed Csc image has no complete file-byte hash.");
                string full = Path.GetFullPath(observedPath);
                if (!IsUnder(full, sandboxRoot)) throw new InvalidDataException("Observed image is outside the live sandbox: " + observedPath);
                EnsureNoReparse(full);
                FileInfo info = new FileInfo(full);
                long expectedLength = GetLong(row, "fileByteLength", 1, MaximumImageBytes);
                if (info.Length != expectedLength) throw new InvalidDataException("Observed image length changed before runtime-image retention.");
                byte[] bytes = File.ReadAllBytes(full);
                string expectedSha = GetSha(row, "fileSha256");
                if (bytes.LongLength != expectedLength || Hash(bytes) != expectedSha)
                    throw new InvalidDataException("Observed image bytes changed before runtime-image retention.");
                if (!IdentityEquals(CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(bytes), identity))
                    throw new InvalidDataException("Observed image PE identity differs from its retained bytes.");
                totalBytes = checked(totalBytes + bytes.LongLength);
                if (totalBytes > MaximumTotalImageBytes) throw new InvalidDataException("Runtime-image bundle exceeds the aggregate byte limit.");
                string relative = $"images/{index:D4}.dll";
                if (!seenPaths.Add(relative)) throw new InvalidDataException("Runtime-image bundle path collision.");
                string destination = Path.Combine(staging, "images", $"{index:D4}.dll");
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using (FileStream stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 * 1024, FileOptions.WriteThrough))
                {
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }
                byte[] copied = File.ReadAllBytes(destination);
                if (copied.LongLength != bytes.LongLength || Hash(copied) != expectedSha ||
                    !IdentityEquals(CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(copied), identity))
                    throw new InvalidDataException("Retained image copy failed its post-write hash or PE identity check.");
                manifestRows.Add(new { identity, observedPath, relativePath = relative, byteLength = copied.LongLength, sha256 = Hash(copied) });
                imageMap.Add(relative, copied);
                index++;
            }
            if (index != count) throw new InvalidDataException("Not every observed Csc image was retained.");
            byte[] observationCopy = observationBytes.ToArray();
            string observationSha = Hash(observationCopy);
            byte[] bundleManifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = CSharpHlsCscRuntimeImageBundleV1Reader.Schema,
                qualification = "DiagnosticOnly", admission = "NotAdmitted", runId, processId,
                loadObservationSha256 = observationSha, images = manifestRows
            });
            string manifestPath = Path.Combine(staging, "manifest.json");
            using (FileStream stream = new FileStream(manifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                16 * 1024, FileOptions.WriteThrough))
            {
                stream.Write(bundleManifest);
                stream.Flush(flushToDisk: true);
            }
            Directory.Move(staging, finalDirectory);
            staging = string.Empty;
            return new(bundleManifest, Hash(bundleManifest), observationSha, processId, count, totalBytes, imageMap,
                Path.Combine(finalDirectory, "manifest.json"));
        }
        finally
        {
            if (staging.Length != 0 && Directory.Exists(staging))
                try { Directory.Delete(staging, recursive: true); } catch { }
        }
    }

    private static void EnsureNoReparse(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) throw new FileNotFoundException("Runtime-image path is missing.", path);
        string full = Path.GetFullPath(path);
        FileAttributes attr = File.GetAttributes(full);
        if ((attr & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Runtime-image capture refuses reparse points.");
        DirectoryInfo? directory = Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full).Directory;
        for (; directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Runtime-image path has a reparse ancestor.");
    }
    private static bool IsUnder(string path, string root) => path.StartsWith(root + Path.DirectorySeparatorChar,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Runtime-image observation contains duplicate properties.");
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray()) RejectDuplicates(item);
    }
    private static string GetText(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 4096 } text ? text :
        throw new InvalidDataException("Invalid runtime-image observation text: " + name);
    private static int GetInt(JsonElement parent, string name, int min, int max) => parent.TryGetProperty(name, out JsonElement value) &&
        value.TryGetInt32(out int number) && number >= min && number <= max ? number : throw new InvalidDataException("Invalid runtime-image integer: " + name);
    private static long GetLong(JsonElement parent, string name, long min, long max) => parent.TryGetProperty(name, out JsonElement value) &&
        value.TryGetInt64(out long number) && number >= min && number <= max ? number : throw new InvalidDataException("Invalid runtime-image integer: " + name);
    private static string GetSha(JsonElement parent, string name)
    {
        string sha = GetText(parent, name);
        if (sha.Length != 64 || sha.Any(c => !Uri.IsHexDigit(c) || char.IsUpper(c))) throw new InvalidDataException("Invalid runtime-image SHA-256.");
        return sha;
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IdentityEquals(string left, string right) =>
        string.Equals(CanonicalIdentity(left), CanonicalIdentity(right), StringComparison.OrdinalIgnoreCase);
    private static string CanonicalIdentity(string value) => value.Replace(", ", ",", StringComparison.Ordinal).Trim();
}

internal sealed record CscRuntimeImageBundleCaptureV1(byte[] ManifestBytes, string ManifestSha256,
    string LoadObservationSha256, int ProcessId, int ImageCount, long TotalBytes,
    IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Images, string ManifestPath);
