using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>
/// Joins byte-pinned Csc analyzer inputs to a process-bound managed assembly-load observation and
/// the same run's generated-output receipt. This is diagnostic readback only: a loaded image is not
/// proof of analyzer/generator callback execution, and an empty output inventory is not accepted
/// zero-output evidence.
/// </summary>
public static class CSharpHlsAnalyzerLoadOutputJoinDiagnosticReaderV1
{
    public const string ResultSchema = "circuitweave.csc-analyzer-load-output-join-diagnostic/v1";
    public const string Qualification = "DiagnosticOnly";
    public const string Admission = "NotAdmitted";
    public const int MaximumArtifactBytes = 32 * 1024 * 1024;
    public const int MaximumAnalyzers = 256;
    public const int MaximumAssemblies = 4096;

    public static bool TryRead(
        ReadOnlySpan<byte> runManifestBytes,
        ReadOnlySpan<byte> cscInputsBytes,
        ReadOnlySpan<byte> cscArgvBytes,
        ReadOnlySpan<byte> launchObservationBytes,
        ReadOnlySpan<byte> cscResponseBytes,
        ReadOnlySpan<byte> loadObservationBytes,
        ReadOnlySpan<byte> outputReceiptBytes,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> analyzerImages,
        CSharpHlsAnalyzerLoadOutputJoinExpectedPinsV1 expected,
        out CSharpHlsAnalyzerLoadOutputJoinDiagnosticResultV1? result,
        out string error)
    {
        result = null;
        error = string.Empty;
        if (expected is null || analyzerImages is null || !ValidExpected(expected))
            return Refuse("Expected pins or analyzer image map are malformed.", out error);
        if (!PinnedBytes(runManifestBytes, expected.RunManifestByteLength, expected.RunManifestSha256, "run manifest", out error) ||
            !PinnedBytes(cscInputsBytes, expected.CscInputsByteLength, expected.CscInputsSha256, "Csc inputs", out error) ||
            !PinnedBytes(cscArgvBytes, expected.CscArgvByteLength, expected.CscArgvSha256, "Csc argv", out error) ||
            !PinnedBytes(launchObservationBytes, expected.LaunchObservationByteLength, expected.LaunchObservationSha256, "launch observation", out error) ||
            !PinnedBytes(cscResponseBytes, expected.CscResponseByteLength, expected.CscResponseSha256, "Csc response", out error) ||
            !PinnedBytes(loadObservationBytes, expected.LoadObservationByteLength, expected.LoadObservationSha256, "load observation", out error) ||
            !PinnedBytes(outputReceiptBytes, expected.OutputReceiptByteLength, expected.OutputReceiptSha256, "output receipt", out error))
            return false;
        try
        {
            using JsonDocument runDoc = Parse(runManifestBytes);
            using JsonDocument inputsDoc = Parse(cscInputsBytes);
            using JsonDocument loadDoc = Parse(loadObservationBytes);
            using JsonDocument outputDoc = Parse(outputReceiptBytes);
            JsonElement run = runDoc.RootElement;
            CheckObject(run, ["schema", "runId", "sourcePinDisposition", "msbuildImportObservation", "restoreRequest", "restoreReceipt", "buildRequest", "projectAssets", "project", "sdkProjectCaptureObservation", "sdkProjectCaptureRequest", "sdkProjectCapture", "buildLog", "cscCommand", "cscArgv", "cscInputs", "cscAnalyzerCrosswalk", "cscLaunchProbeInputs", "cscLaunchObservation", "cscLoadHookInput", "cscLoadHookAssembly", "cscManagedAssemblyLoadObservation", "cscRuntimeLoadJoin", "cscLaunchObservationLog", "cscLaunchResponse", "generatorObservation", "generatedOutputCapture", "buildReceipt", "compiledAssembly", "roslynResult", "candidateHandoff"]);
            Match(Text(run, "schema", 128), "circuitweave.8080-captured-run/v5", "run schema");
            Match(Text(run, "runId", 128), expected.RunId, "run ID");
            MatchArtifact(run, "cscInputs", "csc-inputs/csc-input-capture.json", null, expected.CscInputsSha256);
            MatchArtifact(run, "cscArgv", "csc-argv.json", expected.CscArgvByteLength, expected.CscArgvSha256);
            MatchArtifact(run, "cscLaunchObservation", "csc-launch-observation.json", expected.LaunchObservationByteLength, expected.LaunchObservationSha256);
            MatchArtifact(run, "cscLaunchResponse", "csc-launch-response.rsp", expected.CscResponseByteLength, expected.CscResponseSha256);
            MatchArtifact(run, "cscManagedAssemblyLoadObservation", "csc-managed-assembly-load-observation.json", expected.LoadObservationByteLength, expected.LoadObservationSha256);
            Match(Int(Get(run, "cscManagedAssemblyLoadObservation"), "processId", 1, int.MaxValue), expected.CscProcessId, "run load-observation process ID");
            JsonElement generated = Get(run, "generatedOutputCapture");
            Match(Text(generated, "qualification", 64), Qualification, "output qualification");
            Match(Text(generated, "admission", 64), Admission, "output admission");
            Match(Text(generated, "generatorCallbackObservation", 64), "NotEstablished", "callback disposition");
            Match(Text(generated, "acceptedZeroOutput", 64), "NotEstablished", "zero-output disposition");
            MatchArtifact(Get(generated, "receipt"), "csc-generated-output-capture.receipt.json", expected.OutputReceiptByteLength, expected.OutputReceiptSha256);

            using JsonDocument argvDoc = Parse(cscArgvBytes);
            if (argvDoc.RootElement.ValueKind != JsonValueKind.Array || argvDoc.RootElement.GetArrayLength() is < 1 or > 4096 ||
                argvDoc.RootElement.EnumerateArray().Any(a => a.ValueKind != JsonValueKind.String || a.GetString() is not { Length: > 0 and <= 32768 }))
                throw new InvalidDataException("Captured Csc argv is malformed or outside bounds.");
            Match(Int(Get(run, "cscArgv"), "argumentCount", 1, 4096), argvDoc.RootElement.GetArrayLength(), "Csc argv count");
            using JsonDocument launchDoc = Parse(launchObservationBytes);
            JsonElement launch = launchDoc.RootElement;
            CheckObject(launch, ["schema", "status", "evidenceLimit", "targetPath", "targetSha256", "argumentsMatchDiagnosticTask", "childExitCode", "observationLog", "response", "cscProcessObservation", "managedAssemblyLoadObservation"]);
            Match(Text(launch, "schema", 128), "circuitweave.8080-csc-launch-observation/v1", "launch observation schema");
            Match(Text(launch, "status", 64), "PinnedLaunchObserved", "launch observation status");
            if (Get(launch, "argumentsMatchDiagnosticTask").ValueKind != JsonValueKind.True) throw new InvalidDataException("Launch argv-to-diagnostic-task check is not true.");
            Match(Int(launch, "childExitCode", int.MinValue, int.MaxValue), 0, "launch child exit code");
            MatchArtifact(Get(launch, "response"), "csc-launch-response.rsp", expected.CscResponseByteLength, expected.CscResponseSha256);
            MatchArtifact(Get(launch, "managedAssemblyLoadObservation"), "csc-managed-assembly-load-observation.json", expected.LoadObservationByteLength, expected.LoadObservationSha256);
            Match(Int(Get(launch, "managedAssemblyLoadObservation"), "processId", 1, int.MaxValue), expected.CscProcessId, "launch observed process ID");

            JsonElement inputs = inputsDoc.RootElement;
            CheckObject(inputs, ["schema", "buildRequestSha256", "buildLogSha256", "buildLogArtifact", "cscCommandSha256", "cscCommandArtifact", "cscArgvSha256", "cscArgvArtifact", "projectSha256", "targetFramework", "configuration", "languageVersion", "defines", "nullable", "implicitUsings", "outputType", "compileItemMode", "compiler", "generatedSources", "additionalFiles", "sourceInputs", "metadataReferences", "analyzers"]);
            Match(Text(inputs, "schema", 128), "circuitweave.8080-csc-input-capture/v1", "Csc input schema");
            JsonElement analyzerRows = Get(inputs, "analyzers");
            if (analyzerRows.ValueKind != JsonValueKind.Array || analyzerRows.GetArrayLength() is < 1 or > MaximumAnalyzers)
                throw new InvalidDataException("Analyzer inventory is empty or outside its bound.");
            if (analyzerImages.Count != analyzerRows.GetArrayLength())
                throw new InvalidDataException("Analyzer image byte map does not exactly cover the input inventory.");

            List<AnalyzerRow> rows = [];
            HashSet<string> paths = new(StringComparer.Ordinal);
            foreach (JsonElement row in analyzerRows.EnumerateArray())
            {
                string path = SafeRelativePath(Text(row, "Path", 4096));
                int length = Int(row, "bytes", 0, MaximumArtifactBytes);
                string sha = Hash(row, "Sha256");
                if (!paths.Add(path) || !analyzerImages.TryGetValue(path, out ReadOnlyMemory<byte> image) || image.Length != length || !Eq(Sha(image.Span), sha))
                    throw new InvalidDataException("Analyzer byte inventory is missing, duplicated, or mismatched: " + path);
                rows.Add(new(path, length, sha));
            }

            JsonElement load = loadDoc.RootElement;
            CheckObject(load, ["schema", "qualification", "hashScope", "terminal", "processId", "processPath", "commandLine", "assemblyCount", "maximumAssemblyCount", "truncated", "assemblies", "binderEvents", "binderEventsTruncated"]);
            string loadSchema = Text(load, "schema", 128);
            if (loadSchema is not ("circuitweave.csc-managed-assembly-load-observation/v2" or
                    "circuitweave.csc-managed-assembly-load-observation/v3"))
                throw new InvalidDataException("Load observation schema is unsupported.");
            Match(Text(load, "qualification", 64), Qualification, "load observation qualification");
            Match(Int(load, "processId", 1, int.MaxValue), expected.CscProcessId, "Csc process ID");
            if (Text(load, "hashScope", 1024) != "FileBytesHashed identifies bytes read from Assembly.Location during the load observer; it does not attest bytes mapped by the CLR.")
                throw new InvalidDataException("Unexpected load-observation hash scope.");
            if (Get(load, "truncated").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Load observation is truncated or malformed.");
            JsonElement terminal = Get(load, "terminal");
            Match(Text(terminal, "event", 32), "ProcessExit", "process terminal event");
            Match(Int(terminal, "environmentExitCodeAtEvent", int.MinValue, int.MaxValue), 0, "observed child exit code");
            JsonElement assemblies = Get(load, "assemblies");
            if (assemblies.ValueKind != JsonValueKind.Array || assemblies.GetArrayLength() is < 1 or > MaximumAssemblies ||
                Int(load, "assemblyCount", 0, MaximumAssemblies) != assemblies.GetArrayLength() ||
                Int(load, "maximumAssemblyCount", 1, MaximumAssemblies) < assemblies.GetArrayLength())
                throw new InvalidDataException("Assembly inventory count is inconsistent or out of bounds.");
            if (Get(load, "binderEventsTruncated").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Load observer binder event inventory is truncated or malformed.");
            JsonElement binderEvents = Get(load, "binderEvents");
            if (binderEvents.ValueKind != JsonValueKind.Array || binderEvents.GetArrayLength() > 10000)
                throw new InvalidDataException("Binder event inventory is outside its bound.");
            if (loadSchema == "circuitweave.csc-managed-assembly-load-observation/v3")
                CSharpHlsCscManagedLoadObservationV3.Validate(load);

            Dictionary<string, List<LoadedImage>> loadedBySha = new(StringComparer.Ordinal);
            foreach (JsonElement assembly in assemblies.EnumerateArray())
            {
                if (Text(assembly, "fileCaptureStatus", 64) != "FileBytesHashed") continue;
                string sha = Hash(assembly, "fileSha256");
                int length = Int(assembly, "fileByteLength", 0, MaximumArtifactBytes);
                string identity = Text(assembly, "identity", 2048);
                if (!loadedBySha.TryGetValue(sha, out List<LoadedImage>? matches)) loadedBySha.Add(sha, matches = []);
                matches.Add(new(identity, length));
            }
            List<CSharpHlsLoadedAnalyzerImageV1> joined = [];
            foreach (AnalyzerRow row in rows)
            {
                if (!loadedBySha.TryGetValue(row.Sha256, out List<LoadedImage>? candidates)) continue;
                LoadedImage[] exact = candidates.Where(candidate => candidate.ByteLength == row.ByteLength).ToArray();
                if (exact.Length == 0) continue;
                joined.Add(new(row.Path, row.ByteLength, row.Sha256, exact.Select(x => x.Identity).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()));
            }

            JsonElement output = outputDoc.RootElement;
            CheckObject(output, ["schema", "qualification", "admission", "probePid", "childPid", "childExitCode", "executablePath", "executableSha256", "arguments", "argvSha256", "responseSha256", "generatedFilesOutRoot", "captureDirectory", "files"]);
            Match(Text(output, "schema", 128), "hybridcpu.csc-generated-output-capture/v1", "output receipt schema");
            Match(Text(output, "qualification", 64), Qualification, "output receipt qualification");
            Match(Text(output, "admission", 64), Admission, "output receipt admission");
            Match(Int(output, "childPid", 1, int.MaxValue), expected.CscProcessId, "output receipt process ID");
            Match(Int(output, "childExitCode", int.MinValue, int.MaxValue), 0, "output receipt exit code");
            Match(Hash(output, "responseSha256"), expected.CscResponseSha256, "output receipt response SHA-256");
            Match(Hash(output, "executableSha256"), Hash(launch, "targetSha256"), "output/launch compiler image SHA-256");
            Match(Text(output, "executablePath", 4096), Text(load, "processPath", 4096), "output/load compiler path");
            JsonElement receiptArguments = Get(output, "arguments");
            if (receiptArguments.ValueKind != JsonValueKind.Array || receiptArguments.GetArrayLength() is < 1 or > 256 ||
                receiptArguments.EnumerateArray().Any(a => a.ValueKind != JsonValueKind.String || a.GetString() is not { Length: > 0 and <= 32768 }))
                throw new InvalidDataException("Output receipt argv is malformed or outside bounds.");
            string[] forwardedArguments = receiptArguments.EnumerateArray().Select(a => a.GetString()!).ToArray();
            Match(Hash(output, "argvSha256"), Sha(JsonSerializer.SerializeToUtf8Bytes(forwardedArguments)), "output receipt argv digest");
            string loadCommandLine = Text(load, "commandLine", 32768);
            string observedExecutable = Text(load, "processPath", 4096);
            string commandPrefix = observedExecutable + " ";
            if (!loadCommandLine.StartsWith(commandPrefix, StringComparison.Ordinal) || loadCommandLine[commandPrefix.Length..] != string.Join(' ', forwardedArguments))
                throw new InvalidDataException("Output receipt argv does not match the observed Csc child command line.");
            JsonElement files = Get(output, "files");
            if (files.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Output receipt file inventory is malformed.");
            bool empty = files.GetArrayLength() == 0;
            if (!empty) throw new InvalidDataException("This version accepts only the current empty output receipt profile.");

            result = new(ResultSchema, Qualification, Admission, expected.RunId, expected.CscProcessId,
                rows.Count, joined.Count, joined, "GeneratorCallbackObservation=NotEstablished;AcceptedZeroOutput=NotEstablished;HashScope=Assembly.Location file bytes, not mapped images;ProcessIdentity=PID only, no creation time;RunBinding=caller supplied;OutputInventoryProfile=empty only;nonempty receipts unsupported by this reader;FilesystemNotReobservedAfterCapture;empty inventory is receipt-pinned only");
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or OverflowException or ArgumentException or IOException)
        {
            return Refuse(ex.Message, out error);
        }
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> bytes)
    {
        JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicateProperties(doc.RootElement)) { doc.Dispose(); throw new InvalidDataException("Artifact contains duplicate JSON properties."); }
        return doc;
    }
    private static bool ValidExpected(CSharpHlsAnalyzerLoadOutputJoinExpectedPinsV1 p) =>
        !string.IsNullOrWhiteSpace(p.RunId) && p.RunId.Length <= 128 &&
        IsSha(p.RunManifestSha256) && IsSha(p.CscInputsSha256) && IsSha(p.CscArgvSha256) && IsSha(p.LaunchObservationSha256) &&
        IsSha(p.CscResponseSha256) && IsSha(p.LoadObservationSha256) && IsSha(p.OutputReceiptSha256) &&
        p.RunManifestByteLength is >= 2 and <= MaximumArtifactBytes && p.CscInputsByteLength is >= 2 and <= MaximumArtifactBytes &&
        p.CscArgvByteLength is >= 2 and <= MaximumArtifactBytes && p.LaunchObservationByteLength is >= 2 and <= MaximumArtifactBytes &&
        p.CscResponseByteLength is >= 2 and <= MaximumArtifactBytes &&
        p.LoadObservationByteLength is >= 2 and <= MaximumArtifactBytes && p.OutputReceiptByteLength is >= 2 and <= MaximumArtifactBytes && p.CscProcessId > 0;
    private static bool PinnedBytes(ReadOnlySpan<byte> bytes, int expectedLength, string expectedSha, string label, out string error)
    {
        if (bytes.Length != expectedLength || !Eq(Sha(bytes), expectedSha)) return Refuse(label + " length/SHA-256 differs from caller pin.", out error);
        error = string.Empty; return true;
    }
    private static void MatchArtifact(JsonElement owner, string? expectedPath, int? bytes, string sha)
    {
        if (expectedPath is not null) Match(Text(owner, "path", 4096), expectedPath, "artifact path");
        if (bytes is not null) Match(Int(owner, "bytes", 0, MaximumArtifactBytes), bytes.Value, "artifact byte length");
        Match(Hash(owner, "sha256"), sha, "artifact SHA-256");
    }
    private static void MatchArtifact(JsonElement owner, string propertyName, string? expectedPath, int? bytes, string sha) =>
        MatchArtifact(Get(owner, propertyName), expectedPath, bytes, sha);
    private static void CheckObject(JsonElement element, string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected JSON object.");
        HashSet<string> expected = new(allowed, StringComparer.Ordinal);
        int count = 0;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!expected.Remove(property.Name)) throw new InvalidDataException("Unknown property: " + property.Name);
            count++;
        }
        if (count != allowed.Length) throw new InvalidDataException("Required property missing.");
    }
    private static string SafeRelativePath(string value)
    {
        if (value.Length is < 1 or > 4096 || value.StartsWith('/') || value.Contains('\\') || value.Contains(':') || value.Any(char.IsControl))
            throw new InvalidDataException("Unsafe analyzer relative path.");
        string[] segments = value.Split('/');
        if (segments.Any(s => s.Length == 0 || s is "." or "..")) throw new InvalidDataException("Unsafe analyzer relative path.");
        return value;
    }
    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject()) if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (JsonElement value in element.EnumerateArray()) if (HasDuplicateProperties(value)) return true;
        return false;
    }
    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Missing property: " + name);
    private static string Text(JsonElement parent, string name, int maximum) => Get(parent, name).ValueKind == JsonValueKind.String && Get(parent, name).GetString() is { Length: > 0 } value && value.Length <= maximum ? value : throw new InvalidDataException("Invalid text: " + name);
    private static string Hash(JsonElement parent, string name) { string value = Text(parent, name, 64); if (!IsSha(value)) throw new InvalidDataException("Invalid SHA-256: " + name); return value; }
    private static int Int(JsonElement parent, string name, int min, int max) => Get(parent, name).TryGetInt32(out int value) && value >= min && value <= max ? value : throw new InvalidDataException("Invalid integer: " + name);
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();
    private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
    private static bool Refuse(string message, out string error) { error = message; return false; }
    private static void Match<T>(T actual, T expected, string label) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Mismatch: " + label); }
    private sealed record AnalyzerRow(string Path, int ByteLength, string Sha256);
    private sealed record LoadedImage(string Identity, int ByteLength);
}

public sealed record CSharpHlsAnalyzerLoadOutputJoinExpectedPinsV1(
    string RunId, string RunManifestSha256, int RunManifestByteLength,
    string CscInputsSha256, int CscInputsByteLength,
    string CscArgvSha256, int CscArgvByteLength,
    string LaunchObservationSha256, int LaunchObservationByteLength,
    string CscResponseSha256, int CscResponseByteLength,
    string LoadObservationSha256, int LoadObservationByteLength,
    string OutputReceiptSha256, int OutputReceiptByteLength,
    int CscProcessId);

public sealed record CSharpHlsAnalyzerLoadOutputJoinDiagnosticResultV1(
    string Schema, string Qualification, string Admission, string RunId, int CscProcessId,
    int AnalyzerInputCount, int LoadedAnalyzerImageCount,
    IReadOnlyList<CSharpHlsLoadedAnalyzerImageV1> LoadedAnalyzerImages, string ClaimLimits);

public sealed record CSharpHlsLoadedAnalyzerImageV1(string CscRelativePath, int ByteLength, string Sha256, IReadOnlyList<string> ObservedAssemblyIdentities);
