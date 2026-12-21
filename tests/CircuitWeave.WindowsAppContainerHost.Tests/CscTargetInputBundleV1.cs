using System.Security.Cryptography;
using System.Text.Json;

/// <summary>Loads the bounded, byte-pinned image bundle referenced by an HB target-input receipt.</summary>
public static class CscTargetInputBundleV1
{
    public const int MaximumReceiptBytes = 32 * 1024 * 1024;
    public const int MaximumImageBytes = 64 * 1024 * 1024;
    public const int MaximumRows = 256;
    public const long MaximumTotalImageBytes = 256L * 1024 * 1024;

    /// <summary>Reads the finalized HB receipt and every unique referenced image, checking safe paths, lengths, and hashes.</summary>
    public static Dictionary<string, ReadOnlyMemory<byte>> Load(string receiptPath, out byte[] receiptBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(receiptPath);
        string fullReceiptPath = Path.GetFullPath(receiptPath);
        EnsureNoReparsePath(fullReceiptPath);
        FileInfo receiptInfo = new FileInfo(fullReceiptPath);
        if (!receiptInfo.Exists || receiptInfo.Length is < 2 or > MaximumReceiptBytes)
            throw new InvalidDataException("HB target-input receipt is missing, empty, or oversized.");
        receiptBytes = File.ReadAllBytes(fullReceiptPath);
        if (receiptBytes.LongLength != receiptInfo.Length || receiptBytes.Length > MaximumReceiptBytes)
            throw new InvalidDataException("HB target-input receipt changed while being read or exceeds its bound.");

        using JsonDocument document = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        string schema = Text(root, "schema", 128);
        bool v2 = schema == "circuitweave.csharp-hls-csc-target-input-capture/v2";
        Closed(root, v2
            ? ["schema", "qualification", "admission", "captureBoundary", "runId", "nodeKey", "project", "projectAssets", "targetFramework", "configuration", "sdkVersion", "producerIdentity", "targets", "analyzerRootCrosswalk", "cscInvocation"]
            : ["schema", "qualification", "admission", "captureBoundary", "runId", "nodeKey", "project", "projectAssets", "targetFramework", "configuration", "sdkVersion", "producerIdentity", "targets", "cscInvocation"]);
        Match(schema, v2 ? "circuitweave.csharp-hls-csc-target-input-capture/v2" : "circuitweave.csharp-hls-csc-target-input-capture/v1", "schema");
        Match(Text(root, "qualification", 64), "DiagnosticOnly", "qualification");
        Match(Text(root, "admission", 64), "NotAdmitted", "admission");
        Match(Text(root, "captureBoundary", 64), "same-build-invocation", "capture boundary");

        string captureRoot = Path.GetDirectoryName(fullReceiptPath) ?? throw new InvalidDataException("Receipt has no bundle directory.");
        EnsureNoReparsePath(captureRoot);
        Dictionary<string, Pin> pins = new(StringComparer.Ordinal);
        AddFile(Get(root, "project"), "project");
        AddFile(Get(root, "projectAssets"), "project assets");
        AddFile(Get(root, "producerIdentity"), "producer identity");
        JsonElement targets = Get(root, "targets");
        if (targets.ValueKind != JsonValueKind.Array || targets.GetArrayLength() is < 1 or > MaximumRows)
            throw new InvalidDataException("HB target-input target array is missing or oversized.");
        foreach (JsonElement target in targets.EnumerateArray())
        {
            Closed(target, "name", "startSequence", "completionSequence", "result", "exitCode", "outputsComplete", "items");
            JsonElement items = Get(target, "items");
            if (items.ValueKind != JsonValueKind.Array) throw new InvalidDataException("HB target-input item array is missing.");
            foreach (JsonElement item in items.EnumerateArray())
            {
                Closed(item, v2 ? ["itemKind", "itemIdentity", "fullPath", "capturedPath", "byteLength", "sha256", "nuGetPackageId", "nuGetPackageVersion"] : ["itemKind", "itemIdentity", "fullPath", "capturedPath", "byteLength", "sha256"]);
                AddFile(item, "target item");
            }
        }
        if (v2)
        {
            JsonElement crosswalk = Get(root, "analyzerRootCrosswalk");
            Closed(crosswalk, "schema", "qualification", "admission", "coverage", "cscAnalyzerRootCount", "finalAnalyzerItemCount", "matchedRootCount", "missingRootCount", "extraFinalAnalyzerItemCount", "dependencyClosure", "sdkClosureComplete", "rows");
            JsonElement rows = Get(crosswalk, "rows");
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaximumRows) throw new InvalidDataException("HB v2 analyzer crosswalk rows are missing or oversized.");
            foreach (JsonElement row in rows.EnumerateArray())
            {
                Closed(row, "cscRootPath", "cscRootByteLength", "cscRootSha256", "finalAnalyzerItemMatchCount", "status", "finalAnalyzerItem");
                if (row.TryGetProperty("finalAnalyzerItem", out JsonElement item) && item.ValueKind != JsonValueKind.Null)
                {
                    Closed(item, "itemKind", "itemIdentity", "fullPath", "capturedPath", "byteLength", "sha256", "nuGetPackageId", "nuGetPackageVersion");
                    AddFile(item, "crosswalk final Analyzer item");
                }
            }
        }
        JsonElement invocation = Get(root, "cscInvocation");
        Closed(invocation, "nodeKey", "startSequence", "pid", "childExitCode", "responseSha256", "analyzerRootCount", "analyzerRoots");
        JsonElement analyzerRoots = Get(invocation, "analyzerRoots");
        if (analyzerRoots.ValueKind != JsonValueKind.Array || analyzerRoots.GetArrayLength() > MaximumRows)
            throw new InvalidDataException("HB Csc analyzer-root array is missing or oversized.");
        foreach (JsonElement analyzer in analyzerRoots.EnumerateArray())
        {
            Closed(analyzer, "fullPath", "capturedPath", "byteLength", "sha256");
            AddFile(analyzer, "Csc analyzer root");
        }
        if (pins.Count is < 1 or > MaximumRows)
            throw new InvalidDataException("HB target-input bundle has an invalid number of unique image files.");

        long total = 0;
        Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
        foreach ((string capturedPath, Pin pin) in pins)
        {
            total = checked(total + pin.Length);
            if (total > MaximumTotalImageBytes) throw new InvalidDataException("HB target-input image bundle exceeds the total byte limit.");
            string source = ResolveImagePath(captureRoot, capturedPath);
            EnsureNoReparsePath(source);
            FileInfo info = new FileInfo(source);
            if (!info.Exists || info.Length != pin.Length) throw new InvalidDataException("HB captured image is missing or its byte length changed: " + capturedPath);
            byte[] bytes = File.ReadAllBytes(source);
            if (bytes.Length != pin.Length || Sha(bytes) != pin.Sha256)
                throw new InvalidDataException("HB captured image SHA-256 or byte length differs from its receipt: " + capturedPath);
            images.Add(capturedPath, bytes);
        }
        return images;

        void AddFile(JsonElement row, string label)
        {
            string capturedPath = SafeBundlePath(Text(row, "capturedPath", 4096));
            int length = Int(row, "byteLength", 1, MaximumImageBytes);
            string sha = Hash(row, "sha256");
            if (pins.TryGetValue(capturedPath, out Pin? prior))
            {
                if (prior.Length != length || prior.Sha256 != sha)
                    throw new InvalidDataException("HB receipt gives conflicting pins for " + capturedPath + " (" + label + ").");
            }
            else pins.Add(capturedPath, new Pin(length, sha));
            if (pins.Count > MaximumRows) throw new InvalidDataException("HB target-input bundle exceeds the row limit.");
        }
    }

    private static string ResolveImagePath(string root, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        string rel = Path.GetRelativePath(root, path);
        if (rel == "." || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(rel))
            throw new InvalidDataException("HB image path escapes the receipt bundle root.");
        return path;
    }

    private static void EnsureNoReparsePath(string path)
    {
        string full = Path.GetFullPath(path);
        FileAttributes attrs;
        try { attrs = File.GetAttributes(full); }
        catch (FileNotFoundException) { throw new InvalidDataException("HB receipt or captured image path does not exist: " + full); }
        if ((attrs & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("HB receipt bundle contains a reparse point: " + full);
        string? parent = Path.GetDirectoryName(full);
        if (parent is null || string.Equals(parent, full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return;
        EnsureNoReparsePath(parent);
    }

    private static string SafeBundlePath(string value)
    {
        string normalized = value.Replace('\\', '/');
        if (normalized.Length is < 1 or > 4096 || normalized.StartsWith('/', StringComparison.Ordinal) || normalized.Contains(':') || normalized.Any(char.IsControl) ||
            normalized.Split('/').Any(piece => piece.Length == 0 || piece is "." or ".."))
            throw new InvalidDataException("HB captured bundle path is unsafe or escapes its root.");
        return normalized;
    }

    private static void Closed(JsonElement value, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Any(property => !allowed.Contains(property.Name, StringComparer.Ordinal)))
            throw new InvalidDataException("HB target-input receipt contains an unexpected object shape.");
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject()) if (!names.Add(property.Name)) throw new InvalidDataException("HB target-input receipt contains duplicate properties.");
    }
    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("HB target-input receipt is missing " + name + ".");
    private static string Text(JsonElement parent, string name, int maximum) => Get(parent, name).ValueKind == JsonValueKind.String && Get(parent, name).GetString() is { Length: > 0 } value && value.Length <= maximum ? value : throw new InvalidDataException("HB target-input receipt has invalid " + name + ".");
    private static int Int(JsonElement parent, string name, int minimum, int maximum) => Get(parent, name).TryGetInt32(out int value) && value >= minimum && value <= maximum ? value : throw new InvalidDataException("HB target-input receipt has invalid " + name + ".");
    private static string Hash(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        if (value.Length != 64 || !value.All(char.IsAsciiHexDigit) || value != value.ToLowerInvariant()) throw new InvalidDataException("HB target-input receipt has invalid " + name + ".");
        return value;
    }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Match(string actual, string expected, string label) { if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw new InvalidDataException("HB target-input receipt mismatch: " + label + "."); }
    private sealed record Pin(int Length, string Sha256);
}
