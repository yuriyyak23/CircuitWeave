using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Cli;

/// <summary>Reads a HardwareBridge retained analyzer bundle as DiagnosticOnly evidence. It never admits a producer request.</summary>
internal static class CSharpHlsRetainedAnalyzerCaptureDiagnosticReaderV1
{
    private const int MaxReceiptBytes = 2 * 1024 * 1024;
    private const int MaxEvidenceBytes = 2 * 1024 * 1024;
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const int MaxAnalyzerBytes = 64 * 1024 * 1024;
    private const long MaxTotalAnalyzerBytes = 256 * 1024 * 1024;
    private const int MaxRows = 256;
    private const int MaxJsonDepth = 32;
    private const string InputSchema = "hybridcpu.csc-analyzer-retained-capture-input/v1";
    private const string ReceiptSchema = "hybridcpu.hardwarebridge.csc-analyzer-retained-capture/v1";
    private const string RunSchema = "circuitweave.8080-captured-run/v5";
    private const string CscSchema = "circuitweave.8080-csc-input-capture/v1";
    private const string CrosswalkSchema = "circuitweave.8080-csc-analyzer-crosswalk-observation/v1";

    public static int Run(string[] args)
    {
        const string usage = "Usage: csharp-hls verify-retained-analyzer-capture --bundle <bundle-dir> --receipt-sha256 <external-sha256> --output <new-report.json>";
        if (args.Length != 8) { Console.Error.WriteLine(usage); return 2; }
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--bundle" or "--receipt-sha256" or "--output") || !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated retained-capture reader option.");
            string bundle = ExistingDirectory(options["--bundle"]);
            EnsureNoReparsePath(bundle);
            string receiptPin = RequireSha(options["--receipt-sha256"]);
            string outputPath = NewAbsolute(options["--output"]);
            byte[] receiptBytes = ReadChild(bundle, "capture-receipt.json", MaxReceiptBytes);
            RequirePin(Sha(receiptBytes), receiptPin, "Receipt does not match the external SHA-256 pin.");
            using JsonDocument receiptDoc = StrictJson(receiptBytes, "HB retained capture receipt");
            JsonElement receipt = receiptDoc.RootElement;
            RequireExactProperties(receipt, ["schema", "status", "qualification", "runId", "runManifestSha256", "cscInputsSha256", "crosswalkSha256", "responseSha256", "launchObservationSha256", "crosswalkAcceptance", "dependencyClosure", "analyzers", "claims"], "HB retained capture receipt");
            if (Str(receipt, "schema") != ReceiptSchema || Str(receipt, "status") != "RetainedDiagnosticCaptureComplete" ||
                Str(receipt, "qualification") != "DiagnosticOnly")
                throw new InvalidDataException("Unsupported or non-diagnostic HB retained capture receipt.");

            byte[] inputBytes = ReadChild(bundle, "input-manifest.json", MaxReceiptBytes);
            using JsonDocument inputDoc = StrictJson(inputBytes, "HB retained capture input manifest");
            JsonElement input = inputDoc.RootElement;
            RequireExactProperties(input, ["schema", "runId", "runDirectory", "runManifest", "cscInputs", "crosswalk", "response", "launchObservation", "analyzers"], "HB retained capture input manifest");
            if (Str(input, "schema") != InputSchema || Str(input, "runId") != Str(receipt, "runId"))
                throw new InvalidDataException("HB input manifest does not match receipt schema/run identity.");

            byte[] runBytes = ReadChild(bundle, "run-manifest.json", MaxEvidenceBytes);
            byte[] cscBytes = ReadChild(bundle, "csc-input-capture.json", MaxEvidenceBytes);
            byte[] crossBytes = ReadChild(bundle, "analyzer-crosswalk.json", MaxEvidenceBytes);
            byte[] responseBytes = ReadChild(bundle, "csc-response.rsp", MaxResponseBytes);
            byte[] launchBytes = ReadChild(bundle, "csc-launch-observation.jsonl", MaxEvidenceBytes);
            VerifyInputPin(input, "runManifest", runBytes, Str(receipt, "runManifestSha256"), MaxEvidenceBytes);
            VerifyInputPin(input, "cscInputs", cscBytes, Str(receipt, "cscInputsSha256"), MaxEvidenceBytes);
            VerifyInputPin(input, "crosswalk", crossBytes, Str(receipt, "crosswalkSha256"), MaxEvidenceBytes);
            VerifyInputPin(input, "response", responseBytes, Str(receipt, "responseSha256"), MaxResponseBytes);
            VerifyInputPin(input, "launchObservation", launchBytes, Str(receipt, "launchObservationSha256"), MaxEvidenceBytes);

            using JsonDocument runDoc = StrictJson(runBytes, "Core run manifest");
            JsonElement run = runDoc.RootElement;
            if (Str(run, "schema") != RunSchema || Str(run, "runId") != Str(receipt, "runId"))
                throw new InvalidDataException("Retained Core run manifest identity does not match the HB receipt.");
            ValidateOriginalPaths(input, run);
            RequireRunPin(run, "cscInputs", cscBytes);
            RequireRunPin(run, "cscAnalyzerCrosswalk", crossBytes);
            RequireRunPin(run, "cscLaunchResponse", responseBytes);
            RequireRunPin(run, "cscLaunchObservationLog", launchBytes);

            using JsonDocument cscDoc = StrictJson(cscBytes, "Csc input capture");
            JsonElement csc = cscDoc.RootElement;
            if (Str(csc, "schema") != CscSchema) throw new InvalidDataException("Unsupported Csc input capture schema.");
            JsonElement cscRows = csc.GetProperty("analyzers");
            using JsonDocument crossDoc = StrictJson(crossBytes, "Csc analyzer crosswalk");
            JsonElement cross = crossDoc.RootElement;
            RequireExactProperties(cross, ["schema", "status", "accepted", "runId", "projectSha256", "sdkProjectCaptureSha256", "cscInputsManifestSha256", "cscArgvSha256", "generatorInputs"], "Csc analyzer crosswalk");
            if (Str(cross, "schema") != CrosswalkSchema || Str(cross, "runId") != Str(receipt, "runId") ||
                Str(cross, "cscInputsManifestSha256") != Sha(cscBytes))
                throw new InvalidDataException("Refused crosswalk is not bound to the exact retained run/Csc input bytes.");
            JsonElement generatorInputs = cross.GetProperty("generatorInputs");
            RequireExactProperties(generatorInputs, ["Schema", "Status", "Accepted", "AnalyzerCoverage", "DependencyClosure", "Analyzers", "Refusals"], "crosswalk generator inputs");
            string crossStatus = Str(cross, "status");
            if (cross.GetProperty("accepted").ValueKind != JsonValueKind.False ||
                generatorInputs.GetProperty("Accepted").ValueKind != JsonValueKind.False ||
                crossStatus != "Refused" || Str(generatorInputs, "Status") != "Refused" ||
                crossStatus != Str(receipt, "crosswalkAcceptance"))
                throw new InvalidDataException("Retained capture requires matching Refused crosswalk statuses and explicit false acceptance at both levels.");
            if (Str(receipt, "crosswalkAcceptance") != crossStatus)
                throw new InvalidDataException("HB receipt changed the crosswalk's original status.");
            string dependencyClosure = NullableStr(generatorInputs, "DependencyClosure");
            if (NullableStr(receipt, "dependencyClosure") != dependencyClosure)
                throw new InvalidDataException("HB receipt changed the crosswalk's dependency-closure status.");

            string[] declaredPaths = ExtractAnalyzers(responseBytes);
            JsonElement maps = input.GetProperty("analyzers");
            JsonElement receiptRows = receipt.GetProperty("analyzers");
            JsonElement crossRows = generatorInputs.GetProperty("Analyzers");
            if (cscRows.ValueKind != JsonValueKind.Array || maps.ValueKind != JsonValueKind.Array ||
                receiptRows.ValueKind != JsonValueKind.Array || crossRows.ValueKind != JsonValueKind.Array ||
                cscRows.GetArrayLength() is < 1 or > MaxRows || maps.GetArrayLength() != cscRows.GetArrayLength() ||
                receiptRows.GetArrayLength() != cscRows.GetArrayLength() || crossRows.GetArrayLength() != cscRows.GetArrayLength() ||
                declaredPaths.Length != cscRows.GetArrayLength())
                throw new InvalidDataException("Response, Csc, crosswalk, input manifest and receipt analyzer row counts differ or exceed bounds.");

            long totalBytes = 0;
            List<object> verifiedRows = [];
            for (int i = 0; i < cscRows.GetArrayLength(); i++)
            {
                JsonElement cscRow = cscRows[i], map = maps[i], receiptRow = receiptRows[i], crossRow = crossRows[i];
                RequireExactProperties(cscRow, ["Path", "bytes", "Sha256"], "Csc analyzer row");
                RequireExactProperties(map, ["declaredPath", "cscInputPath", "retainedRelativePath", "byteLength", "sha256"], "retained analyzer map row");
                RequireExactProperties(receiptRow, ["declaredPath", "retainedRelativePath", "byteLength", "sha256", "artifact", "artifactSha256"], "retained analyzer receipt row");
                RequireExactProperties(crossRow, ["CscPath", "ByteLength", "Sha256", "Classification", "ProjectInputMatched", "ProjectPath"], "crosswalk analyzer row");
                string path = Str(cscRow, "Path"), sha = RequireSha(Str(cscRow, "Sha256"));
                long length = Int(cscRow, "bytes");
                if (!SafeRelative(path)) throw new InvalidDataException("Csc analyzer path is not a safe relative path.");
                string artifact = $"analyzer-{i:D4}.dll";
                if (length <= 0 || length > MaxAnalyzerBytes || (totalBytes = checked(totalBytes + length)) > MaxTotalAnalyzerBytes)
                    throw new InvalidDataException("Analyzer size exceeds retained capture bounds.");
                if (Str(map, "cscInputPath") != path || Str(map, "declaredPath") != declaredPaths[i] ||
                    Str(map, "retainedRelativePath") != "csc-inputs/" + path.Replace('\\', '/') ||
                    Int(map, "byteLength") != length || Str(map, "sha256") != sha ||
                    Str(crossRow, "CscPath") != path || Int(crossRow, "ByteLength") != length || Str(crossRow, "Sha256") != sha ||
                    Str(receiptRow, "declaredPath") != declaredPaths[i] || Int(receiptRow, "byteLength") != length ||
                    Str(receiptRow, "sha256") != sha || Str(receiptRow, "artifact") != artifact ||
                    Str(receiptRow, "artifactSha256") != sha || Str(receiptRow, "retainedRelativePath") != Str(map, "retainedRelativePath"))
                    throw new InvalidDataException("Retained analyzer row does not match response, Csc, crosswalk and receipt ordering.");
                byte[] analyzerBytes = ReadChild(bundle, artifact, MaxAnalyzerBytes);
                if (analyzerBytes.LongLength != length || Sha(analyzerBytes) != sha)
                    throw new InvalidDataException("Retained analyzer bytes do not match exact Csc length/SHA.");
                verifiedRows.Add(new { ordinal = i, cscInputPath = path, declaredPath = declaredPaths[i], byteLength = length, sha256 = sha, artifact, artifactSha256 = sha });
            }

            ValidateLaunchObservation(launchBytes, responseBytes);
            JsonElement claims = receipt.GetProperty("claims");
            RequireExactProperties(claims, ["cscLaunch", "cscResponseConsumption", "analyzerExecution", "generatedSourceBytes", "productionAdmission"], "HB retained capture claims");
            if (Str(claims, "cscLaunch") != "ObservedInRetainedRun" ||
                Str(claims, "cscResponseConsumption") != "NotEstablished" ||
                Str(claims, "analyzerExecution") != "NotEstablished" ||
                Str(claims, "generatedSourceBytes") != "EvidenceUnavailable" ||
                Str(claims, "productionAdmission") != "NotEstablished")
                throw new InvalidDataException("HB receipt claims exceed its DiagnosticOnly retained capture scope.");

            var report = new
            {
                schema = "circuitweave.csharp-hls-hb-retained-analyzer-capture-verification/v1",
                status = "PassedDiagnosticOnly", qualification = "DiagnosticOnly", admission = "NotAdmitted",
                runId = Str(receipt, "runId"), receiptSha256 = receiptPin, inputManifestSha256 = Sha(inputBytes),
                inputManifestPathProvenance = "SelfAssertedNotExternallyPinned",
                originalRetainedPathBytes = "NotRehashedFromOriginalRun; only flattened bundle artifacts are byte-verified",
                runManifestSha256 = Sha(runBytes), cscInputsSha256 = Sha(cscBytes), crosswalkSha256 = Sha(crossBytes),
                responseSha256 = Sha(responseBytes), launchObservationSha256 = Sha(launchBytes),
                cscAnalyzerRowsCoverage = "Complete", crosswalkAcceptance = crossStatus, crosswalkAccepted = false,
                dependencyClosure, sdkClosureComplete = false, analyzerCount = verifiedRows.Count, totalAnalyzerBytes = totalBytes,
                analyzerRows = verifiedRows,
                claims = new { cscResponseConsumption = "NotEstablished", analyzerExecution = "NotEstablished", generatedSourceBytes = "EvidenceUnavailable", productionAdmission = "NotEstablished" }
            };
            byte[] output = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            PublishNew(outputPath, output);
            Console.WriteLine($"DiagnosticOnly retained Csc analyzer bundle verified run={Str(receipt, "runId")} analyzers={verifiedRows.Count} crosswalk={crossStatus} dependencyClosure={dependencyClosure} admission=NotAdmitted output={outputPath} bytes={output.Length} sha256={Sha(output)}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or JsonException or
            UnauthorizedAccessException or OverflowException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512] }));
            return 2;
        }
    }

    private static void VerifyInputPin(JsonElement input, string name, byte[] bytes, string receiptSha, int limit)
    {
        JsonElement pin = input.GetProperty(name);
        RequireExactProperties(pin, ["path", "byteLength", "sha256"], "input pin " + name);
        if (Int(pin, "byteLength") != bytes.LongLength || RequireSha(Str(pin, "sha256")) != Sha(bytes) || Str(pin, "sha256") != receiptSha || bytes.Length > limit)
            throw new InvalidDataException("Copied " + name + " bytes do not match the bounded input/receipt pin.");
    }

    private static void ValidateOriginalPaths(JsonElement input, JsonElement run)
    {
        string runDirectory = Str(input, "runDirectory");
        if (!Path.IsPathFullyQualified(runDirectory)) throw new InvalidDataException("Input manifest runDirectory is not absolute.");
        RequireInputPath(input, "runManifest", runDirectory, "run-manifest.json");
        RequireInputPath(input, "cscInputs", runDirectory, Str(run.GetProperty("cscInputs"), "path"));
        RequireInputPath(input, "crosswalk", runDirectory, Str(run.GetProperty("cscAnalyzerCrosswalk"), "path"));
        RequireInputPath(input, "response", runDirectory, Str(run.GetProperty("cscLaunchResponse"), "path"));
        RequireInputPath(input, "launchObservation", runDirectory, Str(run.GetProperty("cscLaunchObservationLog"), "path"));
    }

    private static void RequireInputPath(JsonElement input, string pinName, string runDirectory, string relativePath)
    {
        if (Path.IsPathRooted(relativePath) || relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(x => x is "." or ".."))
            throw new InvalidDataException("Core run manifest contains an unsafe artifact path: " + pinName);
        string expected = Path.GetFullPath(Path.Combine(runDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        string recorded = Path.GetFullPath(Str(input.GetProperty(pinName), "path"));
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(recorded, expected, comparison))
            throw new InvalidDataException("HB input manifest path does not preserve the original Core run artifact path: " + pinName);
    }

    private static void RequireRunPin(JsonElement run, string name, byte[] bytes)
    {
        JsonElement pin = run.GetProperty(name);
        if (Str(pin, "sha256") != Sha(bytes) || pin.TryGetProperty("bytes", out JsonElement size) && Int(size) != bytes.LongLength)
            throw new InvalidDataException("Copied bytes differ from Core run-manifest pin: " + name);
    }

    private static void ValidateLaunchObservation(byte[] bytes, byte[] response)
    {
        string[] lines = new UTF8Encoding(false, true).GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != 3) throw new InvalidDataException("Retained launch observation must have three records.");
        using JsonDocument document = StrictJson(new UTF8Encoding(false, true).GetBytes("[" + string.Join(',', lines) + "]"), "Csc launch JSONL");
        JsonElement[] rows = document.RootElement.EnumerateArray().ToArray();
        string[] records = ["launch", "response-snapshot", "result"];
        string responseSha = Sha(response);
        for (int i = 0; i < rows.Length; i++)
            if (Str(rows[i], "schema") != "hybridcpu.csc-launch-probe/v1" || Str(rows[i], "record") != records[i])
                throw new InvalidDataException("Unsupported launch-observation record schema/order.");
        JsonElement launch = rows[0], snapshot = rows[1], result = rows[2];
        if (Int(snapshot, "responseBytes") != response.LongLength || Int(result, "responseBytes") != response.LongLength ||
            Str(snapshot, "responseSha256") != responseSha || Str(result, "responseSha256") != responseSha ||
            Str(snapshot, "responseCopyPath") != Str(result, "responseCopyPath") ||
            !Bool(launch, "targetPathPinMatched") || !Bool(launch, "targetHashPinMatched") ||
            !ArgumentBindsResponse(launch) ||
            Str(result, "status") != "Exited" || Int(result, "childExitCode") != 0)
            throw new InvalidDataException("Launch observation does not bind the exact stable response bytes and successful child result.");
    }

    private static bool ArgumentBindsResponse(JsonElement launch)
    {
        if (!launch.TryGetProperty("arguments", out JsonElement arguments) || arguments.ValueKind != JsonValueKind.Array ||
            !launch.TryGetProperty("responseFilePath", out JsonElement responsePath) || responsePath.ValueKind != JsonValueKind.String)
            return false;
        string path = responsePath.GetString()!;
        string[] matches = arguments.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString()!).Where(x => x.StartsWith('@')).ToArray();
        return matches.Length == 1 && string.Equals(matches[0][1..], path, StringComparison.OrdinalIgnoreCase);
    }

    private static string[] ExtractAnalyzers(byte[] response)
    {
        string text = new UTF8Encoding(false, true).GetString(response);
        List<string> paths = [];
        foreach (Match match in Regex.Matches(text, "(?:^|\\s)[/-]analyzer:(?:\\\"([^\\\"]+)\\\"|([^\\s]+))", RegexOptions.IgnoreCase | RegexOptions.Multiline))
            paths.Add((match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).TrimEnd('\r'));
        if (paths.Count == 0) throw new InvalidDataException("Csc response has no analyzer switches.");
        return paths.ToArray();
    }

    private static JsonDocument StrictJson(byte[] bytes, string label)
    {
        JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
        if (HasDuplicate(document.RootElement)) { document.Dispose(); throw new InvalidDataException(label + " has duplicate JSON object members."); }
        return document;
    }

    private static bool HasDuplicate(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject()) if (!names.Add(property.Name) || HasDuplicate(property.Value)) return true;
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (JsonElement item in value.EnumerateArray()) if (HasDuplicate(item)) return true;
        return false;
    }

    private static void RequireExactProperties(JsonElement value, string[] expected, string label)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException(label + " has missing or unknown properties.");
    }

    private static byte[] ReadChild(string root, string name, int maximumBytes)
    {
        if (Path.GetFileName(name) != name) throw new InvalidDataException("Bundle child name is not a single file name.");
        string path = Path.Combine(root, name);
        EnsureNoReparsePath(path);
        FileAttributes initialAttributes = File.GetAttributes(path);
        if ((initialAttributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Bundle child is missing, a reparse point, or outside byte bounds: " + name);
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || stream.Length < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("Bundle child is a reparse point or outside byte bounds: " + name);
        long openedLength = stream.Length;
        byte[] bytes = new byte[checked((int)openedLength)];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new InvalidDataException("Bundle child was truncated while being read: " + name);
            offset += read;
        }
        if (stream.ReadByte() != -1 || stream.Length != openedLength ||
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Bundle child changed while being read: " + name);
        return bytes;
    }

    private static void PublishNew(string path, byte[] bytes)
    {
        string parent = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(parent);
        EnsureNoReparsePath(parent);
        string staging = Path.Combine(parent, "." + Path.GetFileName(path) + ".staging-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (FileStream stream = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(flushToDisk: true); }
            File.Move(staging, path);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }

    private static string ExistingDirectory(string path) => Path.IsPathFullyQualified(path) && Directory.Exists(path) ? Path.GetFullPath(path) : throw new ArgumentException("Bundle must be an existing absolute directory.");
    private static string NewAbsolute(string path) => Path.IsPathFullyQualified(path) && !File.Exists(path) && !Directory.Exists(path) ? Path.GetFullPath(path) : throw new ArgumentException("Output must be a new absolute file path.");
    private static void EnsureNoReparsePath(string path)
    {
        string full = Path.GetFullPath(path);
        FileAttributes attributes = File.GetAttributes(full);
        if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Reparse-point path is refused.");
        DirectoryInfo? directory = Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full).Directory;
        for (; directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Path contains a reparse-point ancestor.");
    }
    private static string Str(JsonElement value, string name) => value.GetProperty(name).GetString() ?? throw new InvalidDataException(name + " is null.");
    private static string NullableStr(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.String ? property.GetString()! : string.Empty;
    private static long Int(JsonElement value, string name) => Int(value.GetProperty(name));
    private static long Int(JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number) ? number : throw new InvalidDataException("Expected bounded integer field.");
    private static bool Bool(JsonElement value, string name) => value.GetProperty(name).ValueKind == JsonValueKind.True;
    private static string RequireSha(string value) => value.Length == 64 && value.All(Uri.IsHexDigit) ? value.ToLowerInvariant() : throw new InvalidDataException("Invalid SHA-256 value.");
    private static bool SafeRelative(string value) => value.Length is > 0 and <= 4096 && !Path.IsPathRooted(value) &&
        value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).All(x => x is not ("." or ".."));
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void RequirePin(string actual, string expected, string message) { if (actual != RequireSha(expected)) throw new InvalidDataException(message); }
}
