using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>
/// Compares byte-pinned Csc analyzer inputs with a separately run target-resolution inventory.
/// This is diagnostic only: the inventory queried target items without CoreCompile or Csc.
/// </summary>
public static class CSharpHlsTargetCscAnalyzerReconciliationDiagnosticReaderV1
{
    /// <summary>Schema identifier for the diagnostic reconciliation projection.</summary>
    public const string Schema = "circuitweave.csharp-hls-target-csc-analyzer-reconciliation/v1";
    /// <summary>Fixed qualification assigned to every successful result.</summary>
    public const string Qualification = "DiagnosticOnly";
    /// <summary>Fixed admission status assigned to every successful result.</summary>
    public const string Admission = "NotAdmitted";
    /// <summary>Maximum byte length for each evidence artifact.</summary>
    public const int MaximumArtifactBytes = 32 * 1024 * 1024;
    /// <summary>Maximum byte length for one captured analyzer image.</summary>
    public const int MaximumAnalyzerBytes = 64 * 1024 * 1024;
    /// <summary>Maximum analyzer rows in either inventory.</summary>
    public const int MaximumAnalyzerRows = 256;
    /// <summary>Maximum combined bytes accepted for captured analyzer images.</summary>
    public const long MaximumAnalyzerTotalBytes = 256L * 1024 * 1024;

    private static readonly string[] RunProperties =
    [
        "schema", "runId", "sourcePinDisposition", "msbuildImportObservation", "restoreRequest", "restoreReceipt",
        "buildRequest", "projectAssets", "project", "sdkProjectCaptureObservation", "sdkProjectCaptureRequest",
        "sdkProjectCapture", "buildLog", "cscCommand", "cscArgv", "cscInputs", "cscAnalyzerCrosswalk",
        "cscLaunchProbeInputs", "cscLaunchObservation", "cscLoadHookInput", "cscLoadHookAssembly",
        "cscManagedAssemblyLoadObservation", "cscRuntimeLoadJoin", "cscLaunchObservationLog", "cscLaunchResponse",
        "generatorObservation", "generatedOutputCapture", "buildReceipt", "compiledAssembly", "roslynResult", "candidateHandoff"
    ];
    private static readonly string[] CaptureProperties =
    ["schemaVersion", "status", "coverage", "targetFramework", "configuration", "sdkVersion", "projectSha256", "snapshot", "buildImports", "graphRoot"];
    private static readonly string[] CscProperties =
    ["schema", "buildRequestSha256", "buildLogSha256", "buildLogArtifact", "cscCommandSha256", "cscCommandArtifact",
     "cscArgvSha256", "cscArgvArtifact", "projectSha256", "targetFramework", "configuration", "languageVersion",
     "defines", "nullable", "implicitUsings", "outputType", "compileItemMode", "compiler", "generatedSources",
     "additionalFiles", "sourceInputs", "metadataReferences", "analyzers"];
    private static readonly string[] InventoryProperties =
    ["schema", "qualification", "admission", "runId", "runManifestSha256", "projectCaptureSha256", "projectAssetsSha256",
     "sdkVersion", "targetFramework", "configuration", "targets", "restoreRequested", "coreCompileRequested", "cscRequested",
     "projectAssetsUnchanged", "analyzers"];

    /// <summary>Validates five independently pinned artifacts and reconciles their analyzer image rows.</summary>
    /// <param name="runManifestBytes">Exact current run manifest bytes.</param>
    /// <param name="projectCaptureBytes">Exact SDK evaluated-project capture bytes named by the run.</param>
    /// <param name="projectAssetsBytes">Exact project.assets.json bytes named by the run.</param>
    /// <param name="cscInputCaptureBytes">Exact Csc analyzer input capture bytes named by the run.</param>
    /// <param name="targetInventoryBytes">Exact target-resolution inventory bytes bound to the same run and captures.</param>
    /// <param name="cscAnalyzerImages">Captured Csc analyzer bytes keyed by exact relative input path.</param>
    /// <param name="pins">Caller-owned byte lengths and SHA-256 values for each artifact.</param>
    /// <param name="result">DiagnosticOnly reconciliation result on success, otherwise null.</param>
    /// <param name="error">Bounded refusal explanation on failure.</param>
    /// <returns>True only when all pins, schemas, rows and cross-artifact links validate.</returns>
    public static bool TryRead(
        ReadOnlySpan<byte> runManifestBytes,
        ReadOnlySpan<byte> projectCaptureBytes,
        ReadOnlySpan<byte> projectAssetsBytes,
        ReadOnlySpan<byte> cscInputCaptureBytes,
        ReadOnlySpan<byte> targetInventoryBytes,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> cscAnalyzerImages,
        CSharpHlsTargetCscAnalyzerReconciliationPinsV1 pins,
        out CSharpHlsTargetCscAnalyzerReconciliationResultV1? result,
        out string error)
    {
        result = null;
        error = string.Empty;
        if (pins is null || cscAnalyzerImages is null || !ValidPins(pins))
            return Refuse("Caller-owned run and artifact pins are missing or invalid.", out error);
        if (!Pinned(runManifestBytes, pins.RunManifestByteLength, pins.RunManifestSha256, "run manifest", out error) ||
            !Pinned(projectCaptureBytes, pins.ProjectCaptureByteLength, pins.ProjectCaptureSha256, "project capture", out error) ||
            !Pinned(projectAssetsBytes, pins.ProjectAssetsByteLength, pins.ProjectAssetsSha256, "project assets", out error) ||
            !Pinned(cscInputCaptureBytes, pins.CscInputCaptureByteLength, pins.CscInputCaptureSha256, "Csc input capture", out error) ||
            !Pinned(targetInventoryBytes, pins.TargetInventoryByteLength, pins.TargetInventorySha256, "target inventory", out error))
            return false;

        try
        {
            using JsonDocument runDoc = Parse(runManifestBytes, 32, "run manifest");
            using JsonDocument captureDoc = Parse(projectCaptureBytes, 32, "project capture");
            using JsonDocument assetsDoc = Parse(projectAssetsBytes, 64, "project assets");
            using JsonDocument cscDoc = Parse(cscInputCaptureBytes, 32, "Csc input capture");
            using JsonDocument inventoryDoc = Parse(targetInventoryBytes, 16, "target inventory");

            JsonElement run = runDoc.RootElement;
            CheckClosed(run, RunProperties, "run manifest");
            Match(Text(run, "schema", 128), "circuitweave.8080-captured-run/v5", "run manifest schema");
            Match(Text(run, "runId", 128), pins.RunId, "run ID");
            VerifyManifestArtifact(run, "sdkProjectCapture", "sdk-project-capture.json", pins.ProjectCaptureByteLength, pins.ProjectCaptureSha256);
            VerifyManifestArtifact(run, "projectAssets", "project.assets.json", pins.ProjectAssetsByteLength, pins.ProjectAssetsSha256);
            VerifyManifestArtifact(run, "cscInputs", "csc-inputs/csc-input-capture.json", pins.CscInputCaptureByteLength, pins.CscInputCaptureSha256);

            JsonElement capture = captureDoc.RootElement;
            CheckClosed(capture, CaptureProperties, "project capture");
            Match(Text(capture, "schemaVersion", 128), "circuitweave.csharp-hls-sdk-project-capture/v7", "project capture schema");
            Match(Text(capture, "status", 128), "CapturedSdkEvaluatedCompileItems", "project capture status");
            Match(Hash(capture, "projectSha256"), Hash(Get(run, "project"), "sha256"), "captured project SHA");

            JsonElement csc = cscDoc.RootElement;
            CheckClosed(csc, CscProperties, "Csc input capture");
            Match(Text(csc, "schema", 128), "circuitweave.8080-csc-input-capture/v1", "Csc input schema");
            Match(Hash(csc, "projectSha256"), Hash(capture, "projectSha256"), "Csc/project identity");
            Match(Text(csc, "targetFramework", 32), Text(capture, "targetFramework", 32), "Csc target framework");
            Match(Text(csc, "configuration", 16), Text(capture, "configuration", 16), "Csc configuration");

            JsonElement inventory = inventoryDoc.RootElement;
            CheckClosed(inventory, InventoryProperties, "target inventory");
            Match(Text(inventory, "schema", 128), "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1", "target inventory schema");
            Match(Text(inventory, "qualification", 64), Qualification, "target inventory qualification");
            Match(Text(inventory, "admission", 64), Admission, "target inventory admission");
            Match(Text(inventory, "runId", 128), pins.RunId, "target inventory run ID");
            Match(Hash(inventory, "runManifestSha256"), pins.RunManifestSha256, "target inventory run manifest pin");
            Match(Hash(inventory, "projectCaptureSha256"), pins.ProjectCaptureSha256, "target inventory project capture pin");
            Match(Hash(inventory, "projectAssetsSha256"), pins.ProjectAssetsSha256, "target inventory project assets pin");
            Match(Text(inventory, "sdkVersion", 32), Text(capture, "sdkVersion", 32), "target inventory SDK version");
            Match(Text(inventory, "targetFramework", 32), Text(capture, "targetFramework", 32), "target inventory framework");
            Match(Text(inventory, "configuration", 16), Text(capture, "configuration", 16), "target inventory configuration");
            string[] targets = ["ResolveTargetingPackAssets", "ResolveLockFileAnalyzers"];
            JsonElement targetList = Get(inventory, "targets");
            if (targetList.ValueKind != JsonValueKind.Array || !targetList.EnumerateArray().All(t => t.ValueKind == JsonValueKind.String) ||
                !targetList.EnumerateArray().Select(t => t.GetString()).SequenceEqual(targets, StringComparer.Ordinal))
                throw new InvalidDataException("Target inventory did not query the exact two supported targets in order.");
            MatchFalse(inventory, "restoreRequested");
            MatchFalse(inventory, "coreCompileRequested");
            MatchFalse(inventory, "cscRequested");
            MatchTrue(inventory, "projectAssetsUnchanged");

            JsonElement cscRows = Get(csc, "analyzers");
            JsonElement targetRows = Get(inventory, "analyzers");
            if (cscRows.ValueKind != JsonValueKind.Array || cscRows.GetArrayLength() is < 1 or > MaximumAnalyzerRows ||
                targetRows.ValueKind != JsonValueKind.Array || targetRows.GetArrayLength() is < 1 or > MaximumAnalyzerRows ||
                cscAnalyzerImages.Count != cscRows.GetArrayLength())
                throw new InvalidDataException("Csc or target analyzer row inventory is empty, oversized, or not fully byte supplied.");

            StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            HashSet<string> cscPaths = new(pathComparer);
            List<RootRow> roots = [];
            long totalBytes = 0;
            foreach (JsonElement row in cscRows.EnumerateArray())
            {
                CheckClosed(row, ["Path", "bytes", "Sha256"], "Csc analyzer row");
                string path = SafeRelative(Text(row, "Path", 4096));
                long length = Long(row, "bytes", 1, MaximumAnalyzerBytes);
                string sha = Hash(row, "Sha256");
                if (!cscPaths.Add(path) || !cscAnalyzerImages.TryGetValue(path, out ReadOnlyMemory<byte> image) || image.Length != length || Sha(image.Span) != sha)
                    throw new InvalidDataException("Csc analyzer path/length/SHA or supplied byte map is invalid: " + path);
                totalBytes = checked(totalBytes + length);
                if (totalBytes > MaximumAnalyzerTotalBytes) throw new InvalidDataException("Csc analyzer image total exceeds the byte bound.");
                roots.Add(new(path, length, sha));
            }
            if (cscAnalyzerImages.Keys.Any(key => !cscPaths.Contains(key)))
                throw new InvalidDataException("Csc analyzer byte map contains an unlisted path.");

            HashSet<string> targetPaths = new(pathComparer);
            List<TargetRow> candidates = [];
            foreach (JsonElement row in targetRows.EnumerateArray())
            {
                CheckClosed(row, ["ordinal", "fullPath", "byteLength", "sha256"], "target analyzer row");
                int ordinal = Int(row, "ordinal", 0, MaximumAnalyzerRows - 1);
                string fullPath = AbsolutePath(Text(row, "fullPath", 4096));
                long length = Long(row, "byteLength", 1, MaximumAnalyzerBytes);
                string sha = Hash(row, "sha256");
                if (ordinal != candidates.Count || !targetPaths.Add(fullPath))
                    throw new InvalidDataException("Target analyzer rows are unordered or duplicate a full path.");
                candidates.Add(new(ordinal, fullPath, length, sha));
            }

            List<CSharpHlsTargetCscAnalyzerReconciliationRowV1> rows = [];
            foreach (RootRow root in roots)
            {
                TargetRow[] hashMatches = candidates.Where(candidate => candidate.ByteLength == root.ByteLength && candidate.Sha256 == root.Sha256).ToArray();
                string? suffix = CscPathSuffix(root.Path);
                TargetRow[] suffixMatches = suffix is null ? [] : hashMatches.Where(candidate => EndsWithPath(candidate.FullPath, suffix)).ToArray();
                rows.Add(new(root.Path, root.ByteLength, root.Sha256, hashMatches.Length,
                    hashMatches.Select(x => x.FullPath).ToArray(), suffix,
                    suffixMatches.Length, suffixMatches.Select(x => x.FullPath).ToArray(),
                    hashMatches.Length switch { 0 => "NoByteMatch", 1 => "UniqueByteMatch", _ => "AmbiguousByteMatch" },
                    suffixMatches.Length switch { 0 => "NoSuffixPathMatch", 1 => "UniqueSuffixPathMatch", _ => "AmbiguousSuffixPathMatch" }));
            }

            int rowsWithHashMatch = rows.Count(row => row.TargetHashMatchCount > 0);
            int rowsWithUniqueHashMatch = rows.Count(row => row.TargetHashMatchCount == 1);
            int rowsWithSuffixMatch = rows.Count(row => row.TargetSuffixPathMatchCount > 0);
            result = new(Schema, Qualification, Admission, pins.RunId, pins.RunManifestSha256,
                pins.ProjectCaptureSha256, pins.ProjectAssetsSha256, pins.CscInputCaptureSha256, pins.TargetInventorySha256,
                rows.Count, candidates.Count, rowsWithHashMatch, rowsWithUniqueHashMatch, rowsWithSuffixMatch,
                [.. targets], RestoreRequested: false, CoreCompileRequested: false, CscRequested: false,
                CscConsumption: "NotEstablished", rows,
                "Target inventory only queried ResolveTargetingPackAssets and ResolveLockFileAnalyzers; it did not run CoreCompile/Csc. Match counts compare SHA-256+length declarations. Csc bytes were independently rehashed from caller-supplied captured images; target paths are inventory claims and were not reopened. No role, callback, dependency-closure, or admission claim is made.");
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or OverflowException or ArgumentException or IOException)
        {
            return Refuse(ex.Message, out error);
        }
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> bytes, int maxDepth, string label)
    {
        if (bytes.Length is < 2 or > MaximumArtifactBytes) throw new InvalidDataException(label + " is empty or over size limit.");
        JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = maxDepth, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicateProperties(doc.RootElement)) { doc.Dispose(); throw new InvalidDataException(label + " contains duplicate JSON properties."); }
        return doc;
    }

    private static bool ValidPins(CSharpHlsTargetCscAnalyzerReconciliationPinsV1 p) =>
        !string.IsNullOrWhiteSpace(p.RunId) && p.RunId.Length <= 128 &&
        IsSha(p.RunManifestSha256) && IsSha(p.ProjectCaptureSha256) && IsSha(p.ProjectAssetsSha256) &&
        IsSha(p.CscInputCaptureSha256) && IsSha(p.TargetInventorySha256) &&
        p.RunManifestByteLength is >= 2 and <= MaximumArtifactBytes && p.ProjectCaptureByteLength is >= 2 and <= MaximumArtifactBytes &&
        p.ProjectAssetsByteLength is >= 2 and <= MaximumArtifactBytes && p.CscInputCaptureByteLength is >= 2 and <= MaximumArtifactBytes &&
        p.TargetInventoryByteLength is >= 2 and <= MaximumArtifactBytes;

    private static bool Pinned(ReadOnlySpan<byte> bytes, int length, string sha, string label, out string error)
    {
        if (bytes.Length != length || Sha(bytes) != sha) return Refuse(label + " byte length/SHA-256 differs from caller pin.", out error);
        error = string.Empty; return true;
    }

    private static void VerifyManifestArtifact(JsonElement run, string name, string expectedPath, int expectedLength, string expectedSha)
    {
        JsonElement row = Get(run, name);
        Match(Text(row, "path", 4096), expectedPath, name + " artifact path");
        Match(Hash(row, "sha256"), expectedSha, name + " artifact SHA-256");
        if (row.TryGetProperty("bytes", out JsonElement bytes)) Match(Int(bytes, 0, MaximumArtifactBytes), expectedLength, name + " artifact byte length");
    }

    private static void CheckClosed(JsonElement value, string[] allowed, string label)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException(label + " must be a JSON object.");
        HashSet<string> names = new(allowed, StringComparer.Ordinal);
        int count = 0;
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (!names.Remove(property.Name)) throw new InvalidDataException(label + " has an unknown or duplicate property: " + property.Name);
            count++;
        }
        if (count != allowed.Length) throw new InvalidDataException(label + " is missing a required property.");
    }

    private static bool HasDuplicateProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) if (HasDuplicateProperties(item)) return true;
        return false;
    }

    private static bool EndsWithPath(string fullPath, string suffix)
    {
        string normalized = fullPath.Replace('\\', '/');
        string normalizedSuffix = suffix.Replace('\\', '/');
        return normalized.EndsWith("/" + normalizedSuffix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string? CscPathSuffix(string path)
    {
        const string prefix = "analyzer/";
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? path[prefix.Length..]
            : null;
    }

    private static string SafeRelative(string value)
    {
        if (value.Length is < 1 or > 4096 || Path.IsPathRooted(value) || value.Contains(':') || value.Any(char.IsControl))
            throw new InvalidDataException("Csc analyzer path is unsafe.");
        string[] pieces = value.Replace('\\', '/').Split('/');
        if (pieces.Any(piece => piece.Length == 0 || piece is "." or "..")) throw new InvalidDataException("Csc analyzer path escapes its root.");
        return string.Join('/', pieces);
    }

    private static string AbsolutePath(string value)
    {
        if (value.Length is < 1 or > 4096 || !Path.IsPathFullyQualified(value) || value.Any(char.IsControl))
            throw new InvalidDataException("Target inventory path is not a bounded absolute path.");
        string[] parts = value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(part => part is "." or "..")) throw new InvalidDataException("Target inventory path has invalid segments.");
        return value;
    }

    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Missing property " + name + ".");
    private static string Text(JsonElement parent, string name, int maximum) => Text(Get(parent, name), maximum, name);
    private static string Text(JsonElement value, int maximum, string name) => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= maximum ? text : throw new InvalidDataException("Invalid text " + name + ".");
    private static string Hash(JsonElement parent, string name) { string value = Text(parent, name, 64); if (!IsSha(value)) throw new InvalidDataException("Invalid SHA-256 " + name + "."); return value; }
    private static long Long(JsonElement parent, string name, long minimum, long maximum) => Long(Get(parent, name), minimum, maximum, name);
    private static long Long(JsonElement value, long minimum, long maximum, string name) => value.TryGetInt64(out long number) && number >= minimum && number <= maximum ? number : throw new InvalidDataException("Invalid integer " + name + ".");
    private static int Int(JsonElement parent, string name, int minimum, int maximum) => (int)Long(parent, name, minimum, maximum);
    private static int Int(JsonElement value, int minimum, int maximum) => (int)Long(value, minimum, maximum, "value");
    private static void MatchFalse(JsonElement parent, string name) { if (Get(parent, name).ValueKind != JsonValueKind.False) throw new InvalidDataException(name + " must be false."); }
    private static void MatchTrue(JsonElement parent, string name) { if (Get(parent, name).ValueKind != JsonValueKind.True) throw new InvalidDataException(name + " must be true."); }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();
    private static bool Refuse(string message, out string error) { error = message; return false; }
    private static void Match<T>(T actual, T expected, string label) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Mismatch: " + label + "."); }

    private sealed record RootRow(string Path, long ByteLength, string Sha256);
    private sealed record TargetRow(int Ordinal, string FullPath, long ByteLength, string Sha256);
}

/// <summary>Caller-owned exact byte pins for one target/Csc analyzer reconciliation.</summary>
/// <param name="RunId">Exact captured run identifier.</param>
/// <param name="RunManifestSha256">Externally supplied run-manifest SHA-256.</param>
/// <param name="RunManifestByteLength">Run-manifest byte length.</param>
/// <param name="ProjectCaptureSha256">Externally supplied SDK project-capture SHA-256.</param>
/// <param name="ProjectCaptureByteLength">Project-capture byte length.</param>
/// <param name="ProjectAssetsSha256">Externally supplied project.assets.json SHA-256.</param>
/// <param name="ProjectAssetsByteLength">project.assets.json byte length.</param>
/// <param name="CscInputCaptureSha256">Externally supplied Csc input-capture SHA-256.</param>
/// <param name="CscInputCaptureByteLength">Csc input-capture byte length.</param>
/// <param name="TargetInventorySha256">Externally supplied target-resolution inventory SHA-256.</param>
/// <param name="TargetInventoryByteLength">Target-resolution inventory byte length.</param>
public sealed record CSharpHlsTargetCscAnalyzerReconciliationPinsV1(
    string RunId,
    string RunManifestSha256, int RunManifestByteLength,
    string ProjectCaptureSha256, int ProjectCaptureByteLength,
    string ProjectAssetsSha256, int ProjectAssetsByteLength,
    string CscInputCaptureSha256, int CscInputCaptureByteLength,
    string TargetInventorySha256, int TargetInventoryByteLength);

/// <summary>One Csc analyzer root and its target-inventory byte/path match counts.</summary>
/// <param name="CscRelativePath">Exact relative path declared by Csc input capture.</param>
/// <param name="ByteLength">Length of the captured Csc analyzer bytes.</param>
/// <param name="Sha256">SHA-256 of the captured Csc analyzer bytes.</param>
/// <param name="TargetHashMatchCount">Target rows with the same byte length and SHA-256; may exceed one.</param>
/// <param name="TargetHashMatchPaths">All candidate target paths with that exact length and SHA-256.</param>
/// <param name="CscPathSuffixCandidate">Relative suffix candidate derived from the Csc path, if it has the expected prefix.</param>
/// <param name="TargetSuffixPathMatchCount">Byte-matched target paths that also end in the relative suffix candidate.</param>
/// <param name="TargetSuffixPathMatchPaths">All target paths matching the byte pins and path suffix.</param>
/// <param name="ByteMatchDisposition">Unique, ambiguous, or absent byte match state.</param>
/// <param name="PathMatchDisposition">Unique, ambiguous, or absent suffix path state.</param>
public sealed record CSharpHlsTargetCscAnalyzerReconciliationRowV1(
    string CscRelativePath, long ByteLength, string Sha256,
    int TargetHashMatchCount, IReadOnlyList<string> TargetHashMatchPaths,
    string? CscPathSuffixCandidate, int TargetSuffixPathMatchCount, IReadOnlyList<string> TargetSuffixPathMatchPaths,
    string ByteMatchDisposition, string PathMatchDisposition);

/// <summary>DiagnosticOnly result with explicit target-resolution and Csc consumption limits.</summary>
/// <param name="Schema">Versioned result schema.</param>
/// <param name="Qualification">Always DiagnosticOnly.</param>
/// <param name="Admission">Always NotAdmitted.</param>
/// <param name="RunId">Exact run identifier.</param>
/// <param name="RunManifestSha256">Pinned run-manifest SHA-256.</param>
/// <param name="ProjectCaptureSha256">Pinned SDK project-capture SHA-256.</param>
/// <param name="ProjectAssetsSha256">Pinned project.assets.json SHA-256.</param>
/// <param name="CscInputCaptureSha256">Pinned Csc input-capture SHA-256.</param>
/// <param name="TargetInventorySha256">Pinned target-resolution inventory SHA-256.</param>
/// <param name="CscAnalyzerRootCount">Number of Csc analyzer rows.</param>
/// <param name="TargetAnalyzerRowCount">Number of target-resolution analyzer rows.</param>
/// <param name="CscRootsWithByteMatches">Csc rows matching at least one target row by length and SHA-256.</param>
/// <param name="CscRootsWithUniqueByteMatches">Csc rows matching exactly one target row by length and SHA-256.</param>
/// <param name="CscRootsWithSuffixPathMatches">Csc rows with at least one byte-matched suffix-path candidate.</param>
/// <param name="TargetNames">The exact queried target names.</param>
/// <param name="RestoreRequested">False for this diagnostic target query.</param>
/// <param name="CoreCompileRequested">False; no CoreCompile target was run.</param>
/// <param name="CscRequested">False; no Csc task was requested by this target query.</param>
/// <param name="CscConsumption">Always NotEstablished.</param>
/// <param name="Rows">Per-root reconciliation rows.</param>
/// <param name="ClaimLimits">Bounded statement of what the result does and does not establish.</param>
public sealed record CSharpHlsTargetCscAnalyzerReconciliationResultV1(
    string Schema, string Qualification, string Admission, string RunId,
    string RunManifestSha256, string ProjectCaptureSha256, string ProjectAssetsSha256,
    string CscInputCaptureSha256, string TargetInventorySha256,
    int CscAnalyzerRootCount, int TargetAnalyzerRowCount, int CscRootsWithByteMatches,
    int CscRootsWithUniqueByteMatches, int CscRootsWithSuffixPathMatches,
    IReadOnlyList<string> TargetNames, bool RestoreRequested, bool CoreCompileRequested, bool CscRequested,
    string CscConsumption, IReadOnlyList<CSharpHlsTargetCscAnalyzerReconciliationRowV1> Rows, string ClaimLimits);
