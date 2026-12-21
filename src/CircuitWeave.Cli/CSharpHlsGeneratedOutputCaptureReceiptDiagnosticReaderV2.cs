using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Reads the proposed run-bound generated-output receipt without granting admission.</summary>
public static class CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV2
{
    public const string Schema = "circuitweave.csharp-hls-csc-generated-output-capture/v2";
    public const string Qualification = "DiagnosticOnly";
    public const string Admission = "NotAdmitted";
    public const string AcceptedZeroOutput = "NotEstablished";
    public const int MaximumReceiptBytes = 1024 * 1024;
    public const int MaximumFiles = 4096;
    public const int MaximumPathCharacters = 4096;
    public const long MaximumFileBytes = 16L * 1024 * 1024;
    public const long MaximumTotalBytes = 64L * 1024 * 1024;

    /// <summary>
    /// Checks receipt identity against external run/host pins and rehashes each captured file under
    /// the caller's run bundle. Empty inventory remains diagnostic only and never proves callbacks
    /// or accepted generator zero-output.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> receiptBytes, CSharpHlsGeneratedOutputCaptureExpectedPinsV2 expected,
        out CSharpHlsGeneratedOutputCaptureDiagnosticResultV2? result, out string error)
    {
        result = null;
        error = string.Empty;
        if (receiptBytes.Length is < 2 or > MaximumReceiptBytes)
            return Refuse("Receipt length is outside the 1 MiB bound.", out error);
        if (expected is null || !ValidExpected(expected))
            return Refuse("Caller-supplied expected pins are malformed.", out error);
        string receiptSha = Sha(receiptBytes);
        if (receiptBytes.Length != expected.ReceiptByteLength || !Eq(receiptSha, expected.ReceiptSha256))
            return Refuse("Receipt byte length or SHA-256 differs from the external pin.", out error);

        try
        {
            using JsonDocument document = JsonDocument.Parse(receiptBytes.ToArray(), new JsonDocumentOptions
            {
                MaxDepth = 12,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            JsonElement root = document.RootElement;
            if (HasDuplicateProperties(root)) throw new InvalidDataException("Receipt contains duplicate properties.");
            Closed(root, "schema", "qualification", "admission", "runId", "nodeKey", "projectCaptureSha256",
                "cscInputsSha256", "targetInputReceiptSha256", "analyzerCrosswalkSha256", "probePid", "childPid",
                "childCreationUtcFileTimeTicks", "childExitCode", "executablePath", "executableSha256", "argvSha256",
                "responseSha256", "generatedFilesOutRoot", "captureDirectory", "files");
            Match(Text(root, "schema", 128), Schema, "schema");
            Match(Text(root, "qualification", 64), Qualification, "qualification");
            Match(Text(root, "admission", 64), Admission, "admission");
            Match(Text(root, "runId", 128), expected.RunId, "run ID");
            Match(Text(root, "nodeKey", 1024), expected.NodeKey, "project node key");
            Match(Hash(root, "projectCaptureSha256"), expected.ProjectCaptureSha256, "project capture SHA-256");
            Match(Hash(root, "cscInputsSha256"), expected.CscInputsSha256, "Csc inputs SHA-256");
            Match(Hash(root, "targetInputReceiptSha256"), expected.TargetInputReceiptSha256, "target-input receipt SHA-256");
            Match(Hash(root, "analyzerCrosswalkSha256"), expected.AnalyzerCrosswalkSha256, "analyzer crosswalk SHA-256");
            Match(Int(root, "probePid", 1, int.MaxValue), expected.ProbeProcessId, "probe PID");
            Match(Int(root, "childPid", 1, int.MaxValue), expected.CscProcessId, "Csc child PID");
            Match(Long(root, "childCreationUtcFileTimeTicks", 1, long.MaxValue), expected.ChildCreationUtcFileTimeTicks,
                "Csc child creation FILETIME");
            Match(Int(root, "childExitCode", int.MinValue, int.MaxValue), expected.CscExitCode, "Csc child exit code");
            if (expected.CscExitCode != 0) throw new InvalidDataException("Only a successful Csc child can publish captured output bytes.");
            Match(RelativePath(Text(root, "executablePath", MaximumPathCharacters), "compiler executable path"),
                RelativePath(expected.ExecutablePath, "expected compiler executable path"), "compiler executable path");
            Match(Hash(root, "executableSha256"), expected.ExecutableSha256, "compiler image SHA-256");
            Match(Hash(root, "argvSha256"), expected.ArgvSha256, "Csc argv SHA-256");
            Match(Hash(root, "responseSha256"), expected.ResponseSha256, "Csc response SHA-256");
            string generatedRoot = RelativePath(Text(root, "generatedFilesOutRoot", MaximumPathCharacters), "generated output root");
            string captureDirectory = RelativePath(Text(root, "captureDirectory", MaximumPathCharacters), "capture directory");
            Match(generatedRoot, RelativePath(expected.GeneratedFilesOutRoot, "expected generated output root"), "generated output root");
            Match(captureDirectory, RelativePath(expected.CaptureDirectory, "expected capture directory"), "capture directory");
            if (SameOrWithin(generatedRoot, captureDirectory) || SameOrWithin(captureDirectory, generatedRoot))
                throw new InvalidDataException("Generated output root and capture directory must be disjoint.");

            JsonElement files = Get(root, "files");
            if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() > MaximumFiles)
                throw new InvalidDataException("Generated files inventory is missing or exceeds the file-count limit.");
            string bundleRoot = Path.GetFullPath(expected.RunBundleDirectory);
            EnsureNoReparsePath(bundleRoot);
            HashSet<string> seenRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenCapturedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<CSharpHlsGeneratedOutputFileV2> results = new List<CSharpHlsGeneratedOutputFileV2>(files.GetArrayLength());
            long totalBytes = 0;
            foreach (JsonElement file in files.EnumerateArray())
            {
                Closed(file, "path", "byteLength", "sha256", "capturedPath");
                string relativeFile = RelativePath(Text(file, "path", MaximumPathCharacters), "generated source path");
                string capturedRelative = RelativePath(Text(file, "capturedPath", MaximumPathCharacters), "captured source path");
                if (!seenRelativePaths.Add(relativeFile) || !seenCapturedPaths.Add(capturedRelative))
                    throw new InvalidDataException("Generated files inventory contains duplicate paths.");
                string expectedCapturedRelative = captureDirectory + "/" + relativeFile;
                if (!string.Equals(expectedCapturedRelative, capturedRelative, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Captured source path does not preserve the generated relative path under the declared capture directory.");
                long length = Long(file, "byteLength", 0, MaximumFileBytes);
                totalBytes = checked(totalBytes + length);
                if (totalBytes > MaximumTotalBytes) throw new InvalidDataException("Generated source inventory exceeds the total byte limit.");
                string sha = Hash(file, "sha256");
                string physicalPath = ResolveBundlePath(bundleRoot, capturedRelative);
                EnsureNoReparsePath(physicalPath);
                FileInfo info = new FileInfo(physicalPath);
                if (!info.Exists || info.Length != length)
                    throw new InvalidDataException("Captured generated source is missing or its byte length changed: " + relativeFile);
                using FileStream stream = new(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length != length || !Eq(Convert.ToHexStringLower(SHA256.HashData(stream)), sha))
                    throw new InvalidDataException("Captured generated source SHA-256 or byte length differs from its receipt: " + relativeFile);
                results.Add(new(relativeFile, length, sha, capturedRelative));
            }

            string outputState = results.Count == 0 ? "EmptyDiagnosticInventory" : "CapturedGeneratedBytesDiagnosticOnly";
            result = new(Schema, Qualification, Admission, AcceptedZeroOutput, outputState, expected.RunId, expected.NodeKey,
                expected.ProjectCaptureSha256, expected.CscInputsSha256, expected.TargetInputReceiptSha256,
                expected.AnalyzerCrosswalkSha256, expected.ProbeProcessId, expected.CscProcessId,
                expected.ChildCreationUtcFileTimeTicks, expected.CscExitCode, expected.ExecutableSha256,
                expected.ArgvSha256, expected.ResponseSha256, receiptSha, receiptBytes.Length, generatedRoot,
                captureDirectory, results.ToArray(), totalBytes, "NotEstablished",
                "RunAndInvocationPinsMatched;CapturedBytesRehashed;AdmissionNotEstablished;ZeroOutputNotAccepted");
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or OverflowException or
            ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return Refuse(ex.Message, out error);
        }
    }

    private static bool ValidExpected(CSharpHlsGeneratedOutputCaptureExpectedPinsV2 value) =>
        !string.IsNullOrWhiteSpace(value.RunId) && value.RunId.Length <= 128 && !value.RunId.Any(char.IsControl) &&
        !string.IsNullOrWhiteSpace(value.NodeKey) && value.NodeKey.Length <= 1024 && !value.NodeKey.Any(char.IsControl) &&
        IsSha(value.ProjectCaptureSha256) && IsSha(value.CscInputsSha256) && IsSha(value.TargetInputReceiptSha256) &&
        IsSha(value.AnalyzerCrosswalkSha256) && IsSha(value.ExecutableSha256) && IsSha(value.ArgvSha256) &&
        IsSha(value.ResponseSha256) && IsSha(value.ReceiptSha256) && value.ReceiptByteLength is >= 2 and <= MaximumReceiptBytes &&
        value.ProbeProcessId > 0 && value.CscProcessId > 0 && value.ProbeProcessId != value.CscProcessId &&
        value.ChildCreationUtcFileTimeTicks > 0 && value.CscExitCode == 0 &&
        !string.IsNullOrWhiteSpace(value.ExecutablePath) && !string.IsNullOrWhiteSpace(value.GeneratedFilesOutRoot) &&
        !string.IsNullOrWhiteSpace(value.CaptureDirectory) && !string.IsNullOrWhiteSpace(value.RunBundleDirectory);

    private static string ResolveBundlePath(string root, string relative)
    {
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        string fromRoot = Path.GetRelativePath(root, full);
        if (Path.IsPathRooted(fromRoot) || fromRoot == ".." ||
            fromRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            fromRoot.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Captured generated source path escapes the run bundle.");
        return full;
    }

    private static void EnsureNoReparsePath(string path)
    {
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        if (root is null) throw new InvalidDataException("Run bundle path is not rooted.");
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar,
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (!File.Exists(current) && !Directory.Exists(current))
                throw new InvalidDataException("Run bundle or captured source path is missing: " + current);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Run bundle contains a reparse point: " + current);
        }
    }

    private static string RelativePath(string value, string label)
    {
        if (value.Length is < 1 or > MaximumPathCharacters || value.IndexOf('\0') >= 0 || value.Contains('\\') ||
            value.StartsWith('/') || value.Contains(':'))
            throw new InvalidDataException("Invalid portable relative " + label + ".");
        string[] segments = value.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".."))
            throw new InvalidDataException("Traversal or non-normalized segment in " + label + ".");
        return string.Join('/', segments);
    }

    private static bool SameOrWithin(string parent, string candidate) =>
        string.Equals(parent, candidate, StringComparison.Ordinal) || IsWithin(parent, candidate);

    private static bool IsWithin(string parent, string candidate) =>
        candidate.StartsWith(parent + "/", StringComparison.Ordinal);

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement value in element.EnumerateArray()) if (HasDuplicateProperties(value)) return true;
        return false;
    }

    private static void Closed(JsonElement value, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a JSON object.");
        HashSet<string> names = new HashSet<string>(allowed, StringComparer.Ordinal);
        int count = 0;
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (!names.Remove(property.Name)) throw new InvalidDataException("Unknown or duplicate property: " + property.Name);
            count++;
        }
        if (count != allowed.Length) throw new InvalidDataException("Required JSON property is missing.");
    }

    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value)
        ? value : throw new InvalidDataException("Missing property: " + name);
    private static string Text(JsonElement parent, string name, int maximum) =>
        Get(parent, name).ValueKind == JsonValueKind.String && Get(parent, name).GetString() is { Length: > 0 } text && text.Length <= maximum
            ? text : throw new InvalidDataException("Invalid text: " + name);
    private static string Hash(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        if (!IsSha(value)) throw new InvalidDataException("Invalid SHA-256: " + name);
        return value;
    }
    private static int Int(JsonElement parent, string name, int min, int max) =>
        Get(parent, name).TryGetInt32(out int value) && value >= min && value <= max
            ? value : throw new InvalidDataException("Invalid integer: " + name);
    private static long Long(JsonElement parent, string name, long min, long max) =>
        Get(parent, name).TryGetInt64(out long value) && value >= min && value <= max
            ? value : throw new InvalidDataException("Invalid integer: " + name);
    private static bool Refuse(string message, out string error) { error = message; return false; }
    private static void Match<T>(T actual, T expected, string label) where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Receipt mismatch: " + label);
    }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();
    private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}

public sealed record CSharpHlsGeneratedOutputCaptureExpectedPinsV2(
    string RunId, string NodeKey, string ProjectCaptureSha256, string CscInputsSha256,
    string TargetInputReceiptSha256, string AnalyzerCrosswalkSha256, int ProbeProcessId, int CscProcessId,
    long ChildCreationUtcFileTimeTicks, int CscExitCode, string ExecutablePath, string ExecutableSha256,
    string ArgvSha256, string ResponseSha256, string GeneratedFilesOutRoot, string CaptureDirectory,
    string ReceiptSha256, int ReceiptByteLength, string RunBundleDirectory);

public sealed record CSharpHlsGeneratedOutputFileV2(string Path, long ByteLength, string Sha256, string CapturedPath);

public sealed record CSharpHlsGeneratedOutputCaptureDiagnosticResultV2(
    string Schema, string Qualification, string Admission, string AcceptedZeroOutput, string OutputInventoryStatus,
    string RunId, string NodeKey, string ProjectCaptureSha256, string CscInputsSha256,
    string TargetInputReceiptSha256, string AnalyzerCrosswalkSha256, int ProbeProcessId, int CscProcessId,
    long ChildCreationUtcFileTimeTicks, int CscExitCode, string ExecutableSha256, string ArgvSha256,
    string ResponseSha256, string ReceiptSha256, int ReceiptByteLength, string GeneratedFilesOutRoot,
    string CaptureDirectory, IReadOnlyList<CSharpHlsGeneratedOutputFileV2> Files, long TotalBytes,
    string CapturedFileSetCompleteness,
    string ScopeDisposition);
