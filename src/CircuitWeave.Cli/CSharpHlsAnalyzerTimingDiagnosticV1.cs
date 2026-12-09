using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Cli;

/// <summary>
/// Parses the bounded Roslyn /reportanalyzer generator timing block from a pinned 8080 build log.
/// This is compiler-reported diagnostic data only; it is not callback or output-set evidence.
/// </summary>
internal static class CSharpHlsAnalyzerTimingDiagnosticV1
{
    private const int MaxManifestBytes = 2 * 1024 * 1024;
    private const int MaxReceiptBytes = 2 * 1024 * 1024;
    private const int MaxCscInputsBytes = 32 * 1024 * 1024;
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const int MaxBuildLogBytes = 16 * 1024 * 1024;
    private const int MaxRows = 2048;
    private const int MaxOutputBytes = 2 * 1024 * 1024;
    private const string Schema = "circuitweave.csharp-hls-analyzer-timing-diagnostic/v1";

    private static readonly Regex TotalPattern = new(
        @"^\s*Общее время выполнения генератора:\s*(?<time><?\d+(?:[.,]\d+)?)\s*с\..*\(Идентификатор задачи TaskId:(?<task>[0-9]+)\)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex HeaderPattern = new(
        @"^\s*Время\s*\(с\)\s+%\s+Генератор\s+\(Идентификатор задачи TaskId:(?<task>[0-9]+)\)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex RowPattern = new(
        @"^(?<indent>\s*)(?<time><?[0-9]+(?:[.,][0-9]+)?)\s+(?<percent><?[0-9]+)\s+(?<name>.+?)\s+\(Идентификатор задачи TaskId:(?<task>[0-9]+)\)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex CscDonePattern = new(
        @"^\s*Выполнение задачи ""Csc"" завершено\..*\(Идентификатор задачи TaskId:(?<task>[0-9]+)\)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private sealed record TimingRow(string TimeRaw, string PercentRaw, string Name, int IndentColumns);

    public static int Run(string[] args)
    {
        const string usage = "Usage: csharp-hls analyzer-timing-diagnostic-v1 --run-manifest <manifest.json> --run-manifest-sha256 <external-sha256> --output <new-report.json>";
        if (args.Length != 8)
        {
            Console.Error.WriteLine(usage);
            return 2;
        }

        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown, duplicated or valueless analyzer-timing option.");
            }
            if (!options.TryGetValue("--run-manifest", out string? manifestPath) ||
                !options.TryGetValue("--run-manifest-sha256", out string? manifestShaText) ||
                !options.TryGetValue("--output", out string? outputPathText))
                throw new ArgumentException("Analyzer-timing command is missing a required option.");

            string manifestFullPath = ExistingAbsolute(manifestPath);
            string manifestSha = RequireSha(manifestShaText);
            string outputPath = NewAbsolute(outputPathText);
            byte[] manifestBytes = ReadBounded(manifestFullPath, MaxManifestBytes, "run manifest");
            RequirePin(manifestBytes, manifestSha, "run manifest");
            using JsonDocument manifestDoc = StrictJson(manifestBytes, "run manifest");
            JsonElement manifest = manifestDoc.RootElement;
            string manifestSchema = Text(manifest, "schema");
            if (manifestSchema is not ("circuitweave.8080-captured-run/v6" or "circuitweave.8080-captured-run/v7"))
                throw new InvalidDataException("Unsupported run manifest schema; v6 or v7 is required.");
            string runId = Text(manifest, "runId");
            string runRoot = Path.GetDirectoryName(manifestFullPath)!;

            JsonElement buildLogPin = Get(manifest, "buildLog");
            JsonElement responsePin = Get(manifest, "cscLaunchResponse");
            JsonElement inputsPin = Get(manifest, "cscInputs");
            JsonElement launchObservationPin = Get(manifest, "cscLaunchObservation");
            JsonElement receiptPin = Get(manifest, "buildReceipt");
            string buildLogRelativePath = SafeRelative(Text(buildLogPin, "path"));
            string responseRelativePath = SafeRelative(Text(responsePin, "path"));
            string inputsRelativePath = SafeRelative(Text(inputsPin, "path"));
            string launchObservationRelativePath = SafeRelative(Text(launchObservationPin, "path"));
            string receiptRelativePath = SafeRelative(Text(receiptPin, "path"));

            byte[] buildLogBytes = ReadManifestChild(runRoot, buildLogRelativePath, ByteLength(buildLogPin),
                Hash(buildLogPin, "sha256"), MaxBuildLogBytes, "build log");
            byte[] responseBytes = ReadManifestChild(runRoot, responseRelativePath, ByteLength(responsePin),
                Hash(responsePin, "sha256"), MaxResponseBytes, "Csc response");
            byte[] cscInputsBytes = ReadManifestChild(runRoot, inputsRelativePath, ByteLength(inputsPin),
                Hash(inputsPin, "sha256"), MaxCscInputsBytes, "Csc input capture");
            byte[] launchObservationBytes = ReadManifestChild(runRoot, launchObservationRelativePath,
                ByteLength(launchObservationPin), Hash(launchObservationPin, "sha256"), MaxReceiptBytes,
                "Csc launch observation");
            byte[] buildReceiptBytes = ReadManifestChild(runRoot, receiptRelativePath, null,
                Hash(receiptPin, "sha256"), MaxReceiptBytes, "build receipt");

            string buildLogSha = Hash(buildLogPin, "sha256");
            string responseSha = Hash(responsePin, "sha256");
            string cscInputsSha = Hash(inputsPin, "sha256");
            string launchObservationSha = Hash(launchObservationPin, "sha256");
            string buildLogText = DecodeUtf8(buildLogBytes, "build log");
            string responseText = DecodeUtf8(responseBytes, "Csc response");
            if (!ContainsSwitch(responseText, "/reportanalyzer") || !ContainsSwitch(responseText, "/generatedfilesout"))
                throw new InvalidDataException("Pinned Csc response does not contain both /reportanalyzer and /generatedfilesout.");

            using JsonDocument launchObservationDoc = StrictJson(launchObservationBytes, "Csc launch observation");
            JsonElement launchObservation = launchObservationDoc.RootElement;
            if (Text(launchObservation, "schema") != "circuitweave.8080-csc-launch-observation/v1" ||
                Text(launchObservation, "status") != "PinnedLaunchObserved" ||
                Int(launchObservation, "childExitCode") != 0 ||
                !Bool(launchObservation, "argumentsMatchDiagnosticTask"))
                throw new InvalidDataException("Csc launch observation does not report the pinned successful diagnostic child.");
            JsonElement observedResponse = Get(launchObservation, "response");
            if (SafeRelative(Text(observedResponse, "path")) != responseRelativePath ||
                ByteLength(observedResponse) != ByteLength(responsePin) ||
                Hash(observedResponse, "sha256") != responseSha)
                throw new InvalidDataException("Csc launch observation response path/length/SHA differs from the manifest-pinned response artifact.");

            using JsonDocument cscInputsDoc = StrictJson(cscInputsBytes, "Csc input capture");
            JsonElement cscInputs = cscInputsDoc.RootElement;
            if (Text(cscInputs, "schema") != "circuitweave.8080-csc-input-capture/v1" ||
                Text(cscInputs, "buildLogSha256") != buildLogSha ||
                Text(cscInputs, "cscCommandSha256") != Hash(manifest, "cscCommand", "sha256") ||
                Text(cscInputs, "cscArgvSha256") != Hash(manifest, "cscArgv", "sha256"))
                throw new InvalidDataException("Csc input capture is not pinned to this build log, command and argv.");
            JsonElement analyzerRows = Get(cscInputs, "analyzers");
            if (analyzerRows.ValueKind != JsonValueKind.Array || analyzerRows.GetArrayLength() is < 1 or > MaxRows)
                throw new InvalidDataException("Csc analyzer input inventory is empty, malformed or over bound.");

            using JsonDocument receiptDoc = StrictJson(buildReceiptBytes, "build receipt");
            JsonElement receipt = receiptDoc.RootElement;
            if (Text(receipt, "schema") != "circuitweave.8080-build-receipt/v1" ||
                Text(receipt, "Status") != "CandidateOnly" || Int(receipt, "ExitCode") != 0 ||
                Text(receipt, "cscLogSha256") != buildLogSha ||
                Text(receipt, "cscCommandSha256") != Text(cscInputs, "cscCommandSha256") ||
                Text(receipt, "cscArgvSha256") != Text(cscInputs, "cscArgvSha256") ||
                Text(receipt, "cscInputsManifestSha256") != cscInputsSha)
                throw new InvalidDataException("Successful build receipt does not bind the exact Csc log, argv and input capture.");

            ParsedTiming parsed = Parse(buildLogText);
            if (parsed.Rows.Count > MaxRows)
                throw new InvalidDataException("Generator timing row count exceeds the configured bound.");

            object report = new
            {
                schema = Schema,
                qualification = "CompilerReportedOnly",
                admission = "NotAdmitted",
                runId,
                runManifestSha256 = manifestSha,
                buildLogSha256 = buildLogSha,
                cscResponseSha256 = responseSha,
                cscLaunchObservationSha256 = launchObservationSha,
                cscInputCaptureSha256 = cscInputsSha,
                buildExitCode = 0,
                cscAnalyzerInputCount = analyzerRows.GetArrayLength(),
                reportAnalyzerSwitchPresent = true,
                generatedFilesOutSwitchPresent = true,
                locale = "ru-RU",
                cscTaskId = parsed.TaskId,
                totalGeneratorTimeRaw = parsed.TotalTimeRaw,
                rows = parsed.Rows,
                generatorCallbacks = "NotEstablished",
                acceptedZeroOutput = "NotEstablished",
                dependencyClosure = "NotEstablished",
                sdkClosureComplete = false,
                sourceToRtl = "Unmapped",
                scope = "Compiler-reported /reportanalyzer timing text only; rows are not callback counts and do not bind generator output bytes or establish callback execution acceptance."
            };

            byte[] outputBytes = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            if (outputBytes.Length > MaxOutputBytes)
                throw new InvalidDataException("Analyzer timing report exceeds the output byte bound.");
            WriteNewAtomic(outputPath, outputBytes);
            Console.WriteLine($"CompilerReportedOnly analyzer timing diagnostic run={runId} rows={parsed.Rows.Count} totalRaw={parsed.TotalTimeRaw} output={outputPath} bytes={outputBytes.Length} sha256={Sha(outputBytes)}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or JsonException or FormatException or OverflowException or KeyNotFoundException or
            InvalidOperationException or DecoderFallbackException)
        {
            string message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512];
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Refused",
                qualification = "CompilerReportedOnly",
                admission = "NotAdmitted",
                message
            }));
            return 2;
        }
    }

    private sealed record ParsedTiming(string TaskId, string TotalTimeRaw, IReadOnlyList<TimingRow> Rows);

    private static ParsedTiming Parse(string log)
    {
        string[] lines = log.Split('\n');
        List<(int Index, Match Match)> totals = [];
        List<(int Index, Match Match)> headers = [];
        List<(int Index, Match Match)> completions = [];
        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripCr(lines[i]);
            Match total = TotalPattern.Match(line);
            if (total.Success) totals.Add((i, total));
            Match header = HeaderPattern.Match(line);
            if (header.Success) headers.Add((i, header));
            Match completion = CscDonePattern.Match(line);
            if (completion.Success) completions.Add((i, completion));
        }

        if (totals.Count != 1 || headers.Count != 1 || completions.Count != 1)
            throw new InvalidDataException("Build log must contain exactly one complete localized generator timing summary, table and Csc completion marker.");
        (int totalIndex, Match totalMatch) = totals[0];
        (int headerIndex, Match headerMatch) = headers[0];
        (int completionIndex, Match completionMatch) = completions[0];
        string taskId = totalMatch.Groups["task"].Value;
        if (headerIndex <= totalIndex || completionIndex <= headerIndex ||
            headerMatch.Groups["task"].Value != taskId || completionMatch.Groups["task"].Value != taskId)
            throw new InvalidDataException("Generator summary, timing table and Csc completion are not in one ordered task invocation.");

        List<TimingRow> rows = [];
        for (int i = headerIndex + 1; i < completionIndex; i++)
        {
            string line = StripCr(lines[i]);
            if (string.IsNullOrWhiteSpace(line)) continue;
            Match row = RowPattern.Match(line);
            if (!row.Success)
                throw new InvalidDataException("Generator timing table contains an unrecognized or truncated row.");
            if (row.Groups["task"].Value != taskId)
                throw new InvalidDataException("Generator timing row task ID differs from the Csc invocation.");
            string name = row.Groups["name"].Value.Trim();
            if (name.Length is < 1 or > 512 || name.Any(char.IsControl))
                throw new InvalidDataException("Generator timing row name is invalid or over bound.");
            int indent = row.Groups["indent"].Value.Length;
            if (indent > 256) throw new InvalidDataException("Generator timing row indentation exceeds the configured bound.");
            rows.Add(new(row.Groups["time"].Value, row.Groups["percent"].Value, name, indent));
            if (rows.Count > MaxRows) throw new InvalidDataException("Generator timing table exceeds the row bound.");
        }
        if (rows.Count == 0)
            throw new InvalidDataException("Generator timing table contains no rows.");
        return new(taskId, totalMatch.Groups["time"].Value, rows);
    }

    private static bool ContainsSwitch(string response, string name) =>
        Regex.IsMatch(response, @"(?i)(?:^|\s)" + Regex.Escape(name) + @"(?:\s|:|=|$)", RegexOptions.CultureInvariant);

    private static byte[] ReadManifestChild(string root, string relative, int? expectedBytes, string expectedSha, int maximum, string label)
    {
        string path = ManifestChild(root, relative);
        byte[] bytes = ReadBounded(path, maximum, label);
        if (expectedBytes is int expected && bytes.Length != expected)
            throw new InvalidDataException(label + " byte length differs from the run manifest.");
        if (Sha(bytes) != expectedSha)
            throw new InvalidDataException(label + " SHA-256 differs from the run manifest.");
        return bytes;
    }

    private static byte[] ReadBounded(string path, int maximum, string label)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maximum)
            throw new InvalidDataException(label + " is empty or over its byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException(label + " changed during the read.");
        return bytes;
    }

    private static JsonDocument StrictJson(byte[] bytes, string label)
    {
        JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicateProperties(document.RootElement))
        {
            document.Dispose();
            throw new InvalidDataException(label + " contains duplicate JSON properties.");
        }
        return document;
    }

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray())
                if (HasDuplicateProperties(item)) return true;
        return false;
    }

    private static string ManifestChild(string root, string relative)
    {
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string child = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!child.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Pinned artifact path escapes the run directory.");
        return child;
    }

    private static string SafeRelative(string value)
    {
        if (value.Length is < 1 or > 4096 || Path.IsPathRooted(value) || value.Contains(':') || value.Any(char.IsControl))
            throw new InvalidDataException("Pinned artifact path is invalid.");
        string[] pieces = value.Replace('\\', '/').Split('/');
        if (pieces.Any(piece => piece.Length == 0 || piece is "." or ".."))
            throw new InvalidDataException("Pinned artifact path is unsafe or escapes its run directory.");
        return string.Join('/', pieces);
    }

    private static string ExistingAbsolute(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new ArgumentException("Run manifest path must be an existing absolute file.");
        return Path.GetFullPath(path);
    }

    private static string NewAbsolute(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Output path must be absolute.");
        string full = Path.GetFullPath(path);
        if (!Directory.Exists(Path.GetDirectoryName(full)) || File.Exists(full) || Directory.Exists(full))
            throw new InvalidDataException("Output must be a new file in an existing directory.");
        return full;
    }

    private static string DecodeUtf8(byte[] bytes, string label)
    {
        string text = new UTF8Encoding(false, true).GetString(bytes);
        if (text.Length > MaxBuildLogBytes || text.IndexOf('\0') >= 0)
            throw new InvalidDataException(label + " contains invalid text or exceeds its decoded character bound.");
        return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }

    private static void WriteNewAtomic(string path, byte[] bytes)
    {
        string parent = Path.GetDirectoryName(path)!;
        string staging = Path.Combine(parent, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream stream = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(staging, path, overwrite: false);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }

    private static string StripCr(string value) => value.EndsWith('\r') ? value[..^1] : value;
    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Missing property " + name + ".");
    private static string Text(JsonElement parent, string name) => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= 4096 ? text : throw new InvalidDataException("Invalid text property " + name + ".");
    private static string Hash(JsonElement parent, string name) => RequireSha(Text(parent, name));
    private static string Hash(JsonElement root, string parent, string name) => Hash(Get(root, parent), name);
    private static int ByteLength(JsonElement parent) => parent.TryGetProperty("bytes", out JsonElement value) && value.TryGetInt32(out int bytes) && bytes is > 0 and <= MaxBuildLogBytes ? bytes : throw new InvalidDataException("Manifest artifact byte length is missing or over bound.");
    private static int Int(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) ? number : throw new InvalidDataException("Invalid integer property " + name + ".");
    private static bool Bool(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out JsonElement value))
            throw new InvalidDataException("Missing Boolean property " + name + ".");
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("Invalid Boolean property " + name + ".")
        };
    }
    private static string RequireSha(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant() ? value : throw new InvalidDataException("Expected lowercase SHA-256.");
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void RequirePin(ReadOnlySpan<byte> bytes, string expected, string label)
    { if (Sha(bytes) != expected) throw new InvalidDataException(label + " SHA-256 differs from the external pin."); }
}
