using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Reads the additive HardwareBridge same-run target/Csc sidecar. Success is diagnostic only.</summary>
public static class CSharpHlsSameRunTargetInputsV1Reader
{
    public const string Schema = "circuitweave.csharp-hls-csc-target-input-capture/v1";
    public const string Qualification = "DiagnosticOnly";
    public const string Admission = "NotAdmitted";
    public const int MaximumArtifactBytes = 32 * 1024 * 1024;
    public const int MaximumImageBytes = 64 * 1024 * 1024;
    public const int MaximumRows = 256;
    private const long MaximumTotalImageBytes = 256L * 1024 * 1024;

    private static readonly string[] ManifestProperties =
    [
        "schema", "runId", "sourcePinDisposition", "msbuildImportObservation", "restoreRequest", "restoreReceipt",
        "buildRequest", "projectAssets", "project", "sdkProjectCaptureObservation", "sdkProjectCaptureRequest",
        "sdkProjectCapture", "buildLog", "cscCommand", "cscArgv", "cscInputs", "cscAnalyzerCrosswalk",
        "cscLaunchProbeInputs", "cscLaunchObservation", "cscLoadHookInput", "cscLoadHookAssembly",
        "cscManagedAssemblyLoadObservation", "cscRuntimeLoadJoin", "cscLaunchObservationLog", "cscLaunchResponse",
        "cscTargetInputCapture", "generatorObservation", "generatedOutputCapture", "buildReceipt", "compiledAssembly",
        "roslynResult", "candidateHandoff"
    ];

    /// <summary>Checks exact run pins, target order/outcomes, captured bytes, and Csc correlation.</summary>
    public static bool TryRead(
        ReadOnlySpan<byte> runManifestBytes,
        ReadOnlySpan<byte> projectCaptureBytes,
        ReadOnlySpan<byte> projectAssetsBytes,
        ReadOnlySpan<byte> cscInputCaptureBytes,
        ReadOnlySpan<byte> targetInputCaptureBytes,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> capturedImages,
        CSharpHlsSameRunTargetInputsPinsV1 pins,
        out CSharpHlsSameRunTargetInputsResultV1? result,
        out string error)
    {
        result = null;
        error = string.Empty;
        if (pins is null || capturedImages is null || !ValidPins(pins))
            return Refuse("Caller-owned run/artifact pins or bounded image map are missing or invalid.", out error);
        if (!Pinned(runManifestBytes, pins.RunManifestByteLength, pins.RunManifestSha256, "run manifest", out error) ||
            !Pinned(projectCaptureBytes, pins.ProjectCaptureByteLength, pins.ProjectCaptureSha256, "project capture", out error) ||
            !Pinned(projectAssetsBytes, pins.ProjectAssetsByteLength, pins.ProjectAssetsSha256, "project assets", out error) ||
            !Pinned(cscInputCaptureBytes, pins.CscInputCaptureByteLength, pins.CscInputCaptureSha256, "Csc input capture", out error) ||
            !Pinned(targetInputCaptureBytes, pins.TargetInputCaptureByteLength, pins.TargetInputCaptureSha256, "same-run target input capture", out error))
            return false;

        try
        {
            ValidateImageMap(capturedImages);
            using JsonDocument manifestDoc = Parse(runManifestBytes, "run manifest");
            using JsonDocument projectDoc = Parse(projectCaptureBytes, "project capture");
            using JsonDocument assetsDoc = Parse(projectAssetsBytes, "project assets");
            using JsonDocument cscDoc = Parse(cscInputCaptureBytes, "Csc input capture");
            using JsonDocument targetDoc = Parse(targetInputCaptureBytes, "same-run target input capture");
            JsonElement manifest = manifestDoc.RootElement;
            CheckClosed(manifest, ManifestProperties, "run manifest");
            Match(Text(manifest, "schema", 128), "circuitweave.8080-captured-run/v6", "run manifest schema");
            Match(Text(manifest, "runId", 128), pins.RunId, "run ID");
            VerifyManifestArtifact(manifest, "sdkProjectCapture", "sdk-project-capture.json", pins.ProjectCaptureByteLength, pins.ProjectCaptureSha256);
            VerifyManifestArtifact(manifest, "projectAssets", "project.assets.json", pins.ProjectAssetsByteLength, pins.ProjectAssetsSha256);
            VerifyManifestArtifact(manifest, "cscInputs", "csc-inputs/csc-input-capture.json", pins.CscInputCaptureByteLength, pins.CscInputCaptureSha256);
            VerifyManifestArtifact(manifest, "cscTargetInputCapture", "csc-target-input-capture.json", pins.TargetInputCaptureByteLength, pins.TargetInputCaptureSha256);

            JsonElement project = projectDoc.RootElement;
            Match(Text(project, "schemaVersion", 128), "circuitweave.csharp-hls-sdk-project-capture/v7", "project capture schema");
            Match(Text(project, "status", 128), "CapturedSdkEvaluatedCompileItems", "project capture status");
            string projectSha = Hash(project, "projectSha256");
            Match(projectSha, Hash(Get(manifest, "project"), "sha256"), "project identity");
            long imageTotal = 0;

            JsonElement csc = cscDoc.RootElement;
            Match(Text(csc, "schema", 128), "circuitweave.8080-csc-input-capture/v1", "Csc input schema");
            Match(Hash(csc, "projectSha256"), projectSha, "Csc/project identity");
            Match(Text(csc, "targetFramework", 32), Text(project, "targetFramework", 32), "Csc target framework");
            Match(Text(csc, "configuration", 16), Text(project, "configuration", 16), "Csc configuration");

            JsonElement observation = targetDoc.RootElement;
            CheckClosed(observation,
                ["schema", "qualification", "admission", "runId", "nodeKey", "captureBoundary", "project", "projectAssets", "targetFramework", "configuration", "sdkVersion", "producerIdentity", "targets", "cscInvocation"],
                "target input capture");
            Match(Text(observation, "schema", 128), Schema, "target input schema");
            Match(Text(observation, "qualification", 64), Qualification, "target input qualification");
            Match(Text(observation, "admission", 64), Admission, "target input admission");
            Match(Text(observation, "runId", 128), pins.RunId, "target input run ID");
            string nodeKey = Text(observation, "nodeKey", 256);
            Match(Text(observation, "captureBoundary", 64), "same-build-invocation", "capture boundary");
            VerifyCaptureFile(Get(observation, "project"), "project", projectSha, capturedImages, ref imageTotal);
            JsonElement projectAssets = Get(observation, "projectAssets");
            VerifyCaptureFile(projectAssets, "project assets", pins.ProjectAssetsSha256, capturedImages, ref imageTotal);
            Match(Text(observation, "targetFramework", 32), Text(project, "targetFramework", 32), "target framework");
            Match(Text(observation, "configuration", 16), Text(project, "configuration", 16), "configuration");
            Match(Text(observation, "sdkVersion", 32), Text(project, "sdkVersion", 32), "SDK version");
            VerifyProducer(Get(observation, "producerIdentity"), capturedImages, ref imageTotal);

            JsonElement targets = Get(observation, "targets");
            HashSet<string> requiredTargets = new(["ResolveTargetingPackAssets", "ResolveLockFileAnalyzers"], StringComparer.Ordinal);
            if (targets.ValueKind != JsonValueKind.Array || targets.GetArrayLength() != requiredTargets.Count)
                throw new InvalidDataException("Same-run observation must contain both supported target executions.");
            int previousCompletion = -1;
            HashSet<string> seenTargets = new(StringComparer.Ordinal);
            List<ImageRow> targetAnalyzers = [];
            List<ImageRow> targetDependencies = [];
            HashSet<string> itemIdentities = new(StringComparer.Ordinal);
            HashSet<string> itemCapturePaths = new(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < requiredTargets.Count; i++)
            {
                JsonElement target = targets[i];
                CheckClosed(target, ["name", "startSequence", "completionSequence", "result", "exitCode", "outputsComplete", "items"], "target execution");
                string targetName = Text(target, "name", 64);
                if (!requiredTargets.Contains(targetName) || !seenTargets.Add(targetName))
                    throw new InvalidDataException("Target observation has an unsupported or duplicate target name.");
                int start = Int(target, "startSequence", 0, int.MaxValue);
                int completion = Int(target, "completionSequence", 1, int.MaxValue);
                if (start <= previousCompletion || completion <= start)
                    throw new InvalidDataException("Target execution ordering is missing, overlapping, or ambiguous.");
                Match(Text(target, "result", 32), "Success", "target result");
                Match(Int(target, "exitCode", int.MinValue, int.MaxValue), 0, "target exit code");
                Match(Bool(target, "outputsComplete"), true, "target output completeness");
                JsonElement items = Get(target, "items");
                if (items.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Target outputs are missing.");
                foreach (JsonElement item in items.EnumerateArray())
                {
                    CheckClosed(item, ["itemKind", "itemIdentity", "fullPath", "capturedPath", "byteLength", "sha256"], "target item");
                    string kind = Text(item, "itemKind", 64);
                    string identity = Text(item, "itemIdentity", 1024);
                    string path = AbsolutePath(Text(item, "fullPath", 4096));
                    string capturedPath = SafeBundlePath(Text(item, "capturedPath", 4096));
                    if (!itemIdentities.Add(targetName + "\0" + kind + "\0" + identity) || !itemCapturePaths.Add(capturedPath))
                        throw new InvalidDataException("Duplicate target item identity or capturedPath.");
                    ImageRow image = new(path, capturedPath, Long(item, "byteLength", 1, MaximumImageBytes), Hash(item, "sha256"));
                    VerifyImage(capturedPath, image, capturedImages, ref imageTotal);
                    (kind switch
                    {
                        "Analyzer" => targetAnalyzers,
                        "AnalyzerDependency" => targetDependencies,
                        _ => throw new InvalidDataException("Unsupported target item kind.")
                    }).Add(image with { Identity = identity, Target = targetName });
                }
                previousCompletion = completion;
            }
            if (targetAnalyzers.Count is < 1 or > MaximumRows || targetDependencies.Count > MaximumRows)
                throw new InvalidDataException("Target analyzer output is empty or target rows exceed the limit.");

            JsonElement cscInvocation = Get(observation, "cscInvocation");
            CheckClosed(cscInvocation, ["nodeKey", "startSequence", "pid", "childExitCode", "responseSha256", "analyzerRootCount", "analyzerRoots"], "Csc invocation");
            Match(Text(cscInvocation, "nodeKey", 256), nodeKey, "same node key");
            int cscStart = Int(cscInvocation, "startSequence", 1, int.MaxValue);
            if (previousCompletion >= cscStart) throw new InvalidDataException("Targets did not complete before Csc.");
            int processId = Int(cscInvocation, "pid", 1, int.MaxValue);
            Match(Int(cscInvocation, "childExitCode", int.MinValue, int.MaxValue), 0, "Csc child exit code");
            Match(Hash(cscInvocation, "responseSha256"), Hash(Get(manifest, "cscLaunchResponse"), "sha256"), "Csc response identity");
            Match(Int(cscInvocation, "analyzerRootCount", 0, MaximumRows), targetRowsCount(Get(cscInvocation, "analyzerRoots")), "Csc analyzer root count");

            Dictionary<string, ImageRow> roots = ReadCscRoots(Get(csc, "analyzers"), Get(cscInvocation, "analyzerRoots"), capturedImages, ref imageTotal);
            int matchedRoots = roots.Values.Count(root => targetAnalyzers.Any(target =>
                target.ByteLength == root.ByteLength && target.Sha256 == root.Sha256 &&
                capturedImages[root.CapturedPath].Span.SequenceEqual(capturedImages[target.CapturedPath].Span)));
            if (matchedRoots != roots.Count) throw new InvalidDataException("Csc analyzer images do not all match same-run target Analyzer outputs.");
            int observedPid = Int(Get(manifest, "cscManagedAssemblyLoadObservation"), "processId", 1, int.MaxValue);
            if (observedPid != processId)
                throw new InvalidDataException("Csc PID differs from the run-pinned managed-load observation.");

            result = new(Schema, Qualification, Admission, pins.RunId, pins.RunManifestSha256, pins.TargetInputCaptureSha256,
                nodeKey, processId, roots.Count, targetAnalyzers.Count, targetDependencies.Count, matchedRoots,
                previousCompletion < cscStart,
                "Same-build target and Csc linkage is validated as an unsigned diagnostic observation only; dependencies are not proof of runtime binding, generator callbacks/zero-output acceptance are not established, sdkClosureComplete is unchanged, and no admission is granted.");
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or OverflowException or ArgumentException or IOException)
        {
            return Refuse(ex.Message, out error);
        }
    }

    private static Dictionary<string, ImageRow> ReadCscRoots(JsonElement cscRows, JsonElement observedRows,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images, ref long total)
    {
        if (cscRows.ValueKind != JsonValueKind.Array || cscRows.GetArrayLength() is < 1 or > MaximumRows ||
            observedRows.ValueKind != JsonValueKind.Array || observedRows.GetArrayLength() != cscRows.GetArrayLength())
            throw new InvalidDataException("Csc analyzer roots are absent, oversized, or do not match the observed root count.");
        Dictionary<string, ImageRow> result = new(StringComparer.Ordinal);
        for (int i = 0; i < cscRows.GetArrayLength(); i++)
        {
            JsonElement row = cscRows[i];
            CheckClosed(row, ["Path", "bytes", "Sha256"], "Csc analyzer root");
            string cscPath = SafeRelative(Text(row, "Path", 4096));
            long length = Long(row, "bytes", 1, MaximumImageBytes);
            string sha = Hash(row, "Sha256");
            JsonElement observed = observedRows[i];
            CheckClosed(observed, ["fullPath", "capturedPath", "byteLength", "sha256"], "observed Csc analyzer root");
            string capturedPath = SafeBundlePath(Text(observed, "capturedPath", 4096));
            ImageRow image = new(AbsolutePath(Text(observed, "fullPath", 4096)), capturedPath,
                Long(observed, "byteLength", 1, MaximumImageBytes), Hash(observed, "sha256"));
            Match(image.ByteLength, length, "Csc analyzer length"); Match(image.Sha256, sha, "Csc analyzer SHA-256");
            VerifyImage(capturedPath, image, images, ref total);
            if (!result.TryAdd(cscPath, image)) throw new InvalidDataException("Duplicate Csc analyzer root path.");
        }
        return result;
    }

    private static void VerifyProducer(JsonElement producer, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images, ref long total)
    {
        CheckClosed(producer, ["id", "path", "capturedPath", "byteLength", "sha256"], "producer identity");
        Match(Text(producer, "id", 128), "hardwarebridge.csc-launch-probe/v1", "producer identity");
        string capture = SafeBundlePath(Text(producer, "capturedPath", 4096));
        ImageRow image = new(AbsolutePath(Text(producer, "path", 4096)), capture, Long(producer, "byteLength", 1, MaximumImageBytes), Hash(producer, "sha256"));
        VerifyImage(capture, image, images, ref total);
    }

    private static void VerifyCaptureFile(JsonElement row, string label, string expectedSha, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images, ref long total)
    {
        CheckClosed(row, ["path", "capturedPath", "byteLength", "sha256"], label);
        _ = AbsolutePath(Text(row, "path", 4096));
        string captured = SafeBundlePath(Text(row, "capturedPath", 4096));
        ImageRow image = new(captured, captured, Long(row, "byteLength", 1, MaximumArtifactBytes), Hash(row, "sha256"));
        Match(image.Sha256, expectedSha, label + " SHA-256");
        VerifyImage(captured, image, images, ref total);
    }

    private static void VerifyImage(string key, ImageRow image, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images, ref long total)
    {
        if (!images.TryGetValue(key, out ReadOnlyMemory<byte> bytes) || bytes.Length != image.ByteLength || Sha(bytes.Span) != image.Sha256)
            throw new InvalidDataException("Captured image byte length/SHA differs from its sidecar row: " + key);
        total = checked(total + bytes.Length);
        if (total > MaximumTotalImageBytes) throw new InvalidDataException("Captured image aggregate exceeds its bound.");
    }

    private static void ValidateImageMap(IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images)
    {
        if (images.Count is < 1 or > MaximumRows * 3 + 4) throw new InvalidDataException("Captured image map count exceeds its bound.");
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach ((string key, ReadOnlyMemory<byte> bytes) in images)
        {
            string safe = SafeBundlePath(key);
            if (!paths.Add(safe) || bytes.Length is < 1 or > MaximumImageBytes)
                throw new InvalidDataException("Captured image map has an unsafe path or out-of-range byte length.");
            total = checked(total + bytes.Length);
            if (total > MaximumTotalImageBytes) throw new InvalidDataException("Captured image map aggregate exceeds its bound.");
        }
    }

    private static int targetRowsCount(JsonElement rows) => rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() <= MaximumRows ? rows.GetArrayLength() : throw new InvalidDataException("Csc analyzer root list is malformed.");
    private static JsonDocument Parse(ReadOnlySpan<byte> bytes, string label)
    {
        if (bytes.Length is < 2 or > MaximumArtifactBytes) throw new InvalidDataException(label + " is empty or over size limit.");
        JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicateProperties(document.RootElement)) { document.Dispose(); throw new InvalidDataException(label + " contains duplicate properties."); }
        return document;
    }
    private static void VerifyManifestArtifact(JsonElement manifest, string property, string path, int bytes, string sha)
    {
        JsonElement row = Get(manifest, property); Match(Text(row, "path", 4096), path, property + " path"); Match(Hash(row, "sha256"), sha, property + " SHA-256");
        if (row.TryGetProperty("bytes", out JsonElement actualBytes)) Match(Int(actualBytes, 0, MaximumArtifactBytes), bytes, property + " length");
    }
    private static bool ValidPins(CSharpHlsSameRunTargetInputsPinsV1 p) => !string.IsNullOrWhiteSpace(p.RunId) && p.RunId.Length <= 128 &&
        IsSha(p.RunManifestSha256) && IsSha(p.ProjectCaptureSha256) && IsSha(p.ProjectAssetsSha256) && IsSha(p.CscInputCaptureSha256) && IsSha(p.TargetInputCaptureSha256) &&
        p.RunManifestByteLength is >= 2 and <= MaximumArtifactBytes && p.ProjectCaptureByteLength is >= 2 and <= MaximumArtifactBytes && p.ProjectAssetsByteLength is >= 2 and <= MaximumArtifactBytes &&
        p.CscInputCaptureByteLength is >= 2 and <= MaximumArtifactBytes && p.TargetInputCaptureByteLength is >= 2 and <= MaximumArtifactBytes;
    private static bool Pinned(ReadOnlySpan<byte> bytes, int length, string sha, string label, out string error)
    { if (bytes.Length != length || Sha(bytes) != sha) return Refuse(label + " byte length/SHA-256 differs from caller pin.", out error); error = string.Empty; return true; }
    private static string SafeBundlePath(string value)
    {
        string normalized = value.Replace('\\', '/');
        if (normalized.Length is < 1 or > 4096 || normalized.StartsWith('/', StringComparison.Ordinal) || normalized.Contains(':') || normalized.Any(char.IsControl) ||
            normalized.Split('/').Any(piece => piece.Length == 0 || piece is "." or "..")) throw new InvalidDataException("Captured bundle path is unsafe or escapes its root.");
        return normalized;
    }
    private static string SafeRelative(string value)
    {
        if (value.Length is < 1 or > 4096 || Path.IsPathRooted(value) || value.Contains(':') || value.Any(char.IsControl)) throw new InvalidDataException("Csc analyzer path is unsafe.");
        string[] pieces = value.Replace('\\', '/').Split('/'); if (pieces.Any(piece => piece.Length == 0 || piece is "." or "..")) throw new InvalidDataException("Csc analyzer path escapes its root."); return string.Join('/', pieces);
    }
    private static string AbsolutePath(string value)
    {
        if (value.Length is < 1 or > 4096 || !Path.IsPathFullyQualified(value) || value.Any(char.IsControl) || value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(part => part is "." or ".."))
            throw new InvalidDataException("Target image path is not a bounded absolute path."); return value;
    }
    private static void CheckClosed(JsonElement value, string[] allowed, string label)
    { if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Any(property => !allowed.Contains(property.Name, StringComparer.Ordinal))) throw new InvalidDataException(label + " is not a closed object."); }
    private static bool HasDuplicateProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object) { HashSet<string> names = new(StringComparer.Ordinal); foreach (JsonProperty property in value.EnumerateObject()) if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true; }
        else if (value.ValueKind == JsonValueKind.Array) foreach (JsonElement item in value.EnumerateArray()) if (HasDuplicateProperties(item)) return true; return false;
    }
    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Missing property " + name + ".");
    private static string Text(JsonElement parent, string name, int maximum) => Text(Get(parent, name), maximum, name);
    private static string Text(JsonElement value, int maximum, string name) => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= maximum ? text : throw new InvalidDataException("Invalid text " + name + ".");
    private static string Hash(JsonElement parent, string name) { string value = Text(parent, name, 64); return IsSha(value) ? value : throw new InvalidDataException("Invalid SHA-256 " + name + "."); }
    private static int Int(JsonElement parent, string name, int min, int max) => Int(Get(parent, name), min, max);
    private static int Int(JsonElement value, int min, int max) => value.TryGetInt32(out int number) && number >= min && number <= max ? number : throw new InvalidDataException("Invalid bounded integer.");
    private static long Long(JsonElement parent, string name, long min, long max) => Get(parent, name).TryGetInt64(out long value) && value >= min && value <= max ? value : throw new InvalidDataException("Invalid bounded integer " + name + ".");
    private static bool Bool(JsonElement parent, string name) => Get(parent, name).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Invalid Boolean " + name + ".") };
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();
    private static bool Refuse(string message, out string error) { error = message; return false; }
    private static void Match<T>(T actual, T expected, string label) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Mismatch: " + label + "."); }
    private sealed record ImageRow(string Path, string CapturedPath, long ByteLength, string Sha256, string Identity = "", string Target = "");
}

/// <summary>Externally pinned artifacts for one finalized same-run target/Csc capture.</summary>
public sealed record CSharpHlsSameRunTargetInputsPinsV1(string RunId,
    string RunManifestSha256, int RunManifestByteLength, string ProjectCaptureSha256, int ProjectCaptureByteLength,
    string ProjectAssetsSha256, int ProjectAssetsByteLength, string CscInputCaptureSha256, int CscInputCaptureByteLength,
    string TargetInputCaptureSha256, int TargetInputCaptureByteLength);

/// <summary>Validated target/Csc byte relationship, always diagnostic and not admitted.</summary>
public sealed record CSharpHlsSameRunTargetInputsResultV1(string Schema, string Qualification, string Admission, string RunId,
    string RunManifestSha256, string TargetInputCaptureSha256, string NodeKey, int CscProcessId, int CscAnalyzerRootCount,
    int TargetAnalyzerImageCount, int AnalyzerDependencyImageCount, int CscRootsMatchedByBytes, bool TargetsCompletedBeforeCsc, string Limitations);
