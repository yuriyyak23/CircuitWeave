using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>
/// Performs a bounded, diagnostic-only check of the universal HardwareBridge Csc generated-output
/// receipt. It verifies the receipt bytes and the child/output facts against caller-supplied pins;
/// it is not connected to request creation, generator admission, or status promotion.
/// </summary>
public static class CSharpHlsGeneratedOutputCaptureReceiptDiagnosticReaderV1
{
    public const string Schema = "hybridcpu.csc-generated-output-capture/v1";
    public const string Qualification = "DiagnosticOnly";
    public const string Admission = "NotAdmitted";
    public const string AcceptedZeroOutput = "NotEstablished";
    public const int MaximumReceiptBytes = 1024 * 1024;
    public const int MaximumArguments = 256;
    public const int MaximumArgumentCharacters = 32 * 1024;

    /// <summary>
    /// Verifies one HB receipt against independently supplied pins. Run/project/Csc-input hashes
    /// are caller context: HB v1 does not serialize them, so the caller must separately establish
    /// that those pins and the expected paths/PIDs came from the exact run manifest and host receipt.
    /// This method cannot authenticate that relationship and never treats an empty file list as
    /// accepted generator zero-output evidence.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> receiptBytes,
        CSharpHlsGeneratedOutputCaptureExpectedPinsV1 expected,
        out CSharpHlsGeneratedOutputCaptureDiagnosticResultV1? result,
        out string error)
    {
        result = null;
        error = string.Empty;
        if (receiptBytes.Length is < 2 or > MaximumReceiptBytes)
            return Refuse("Receipt length is outside the 1 MiB bound.", out error);
        if (expected is null || !ValidExpected(expected))
            return Refuse("Caller-supplied expected pins are malformed.", out error);
        string receiptSha = Sha(receiptBytes);
        if (!Eq(receiptSha, expected.ReceiptSha256) || receiptBytes.Length != expected.ReceiptByteLength)
            return Refuse("Receipt byte length or SHA-256 differs from the external pin.", out error);

        try
        {
            using JsonDocument document = JsonDocument.Parse(receiptBytes.ToArray(), new JsonDocumentOptions
            {
                MaxDepth = 8,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            JsonElement root = document.RootElement;
            if (HasDuplicateProperties(root)) throw new InvalidDataException("Receipt contains duplicate properties.");
            CheckObject(root, ["schema", "qualification", "admission", "probePid", "childPid", "childExitCode",
                "executablePath", "executableSha256", "arguments", "argvSha256", "responseSha256",
                "generatedFilesOutRoot", "captureDirectory", "files"]);
            Match(Text(root, "schema", 128), Schema, "schema");
            Match(Text(root, "qualification", 64), Qualification, "qualification");
            Match(Text(root, "admission", 64), Admission, "admission");
            Match(Int(root, "probePid", 1, int.MaxValue), expected.ProbeProcessId, "probe PID");
            Match(Int(root, "childPid", 1, int.MaxValue), expected.CscProcessId, "Csc child PID");
            Match(Int(root, "childExitCode", int.MinValue, int.MaxValue), expected.CscExitCode, "Csc child exit code");

            string executablePath = SafeAbsolutePath(Text(root, "executablePath", 4096), "compiler executable path");
            string executableSha = Hash(root, "executableSha256");
            Match(executableSha, expected.CscImageSha256, "compiler image SHA-256");
            Match(executablePath, SafeAbsolutePath(expected.CscExecutablePath, "expected compiler executable path"), "compiler executable path");

            JsonElement argsElement = Get(root, "arguments");
            if (argsElement.ValueKind != JsonValueKind.Array || argsElement.GetArrayLength() is < 1 or > MaximumArguments)
                throw new InvalidDataException("Argument array is outside its bounded range.");
            string[] arguments = argsElement.EnumerateArray().Select(value =>
            {
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= MaximumArgumentCharacters } arg ||
                    arg.IndexOf('\0') >= 0)
                    throw new InvalidDataException("Compiler argument is malformed or exceeds its bound.");
                return arg;
            }).ToArray();
            string argvSha = Sha(JsonSerializer.SerializeToUtf8Bytes(arguments));
            Match(Hash(root, "argvSha256"), argvSha, "serialized argv digest");
            Match(argvSha, expected.ChildArgvSha256, "external child argv digest");
            Match(Hash(root, "responseSha256"), expected.CscResponseSha256, "response-file SHA-256");

            string outputRoot = SafeAbsolutePath(Text(root, "generatedFilesOutRoot", 4096), "generated output root");
            string captureDirectory = SafeAbsolutePath(Text(root, "captureDirectory", 4096), "capture directory");
            Match(outputRoot, SafeAbsolutePath(expected.GeneratedFilesOutRoot, "expected generated output root"), "generated output root");
            Match(captureDirectory, SafeAbsolutePath(expected.CaptureDirectory, "expected capture directory"), "capture directory");
            if (SameOrWithin(outputRoot, captureDirectory) || SameOrWithin(captureDirectory, outputRoot))
                throw new InvalidDataException("Generated output root and capture directory must be disjoint.");

            JsonElement files = Get(root, "files");
            if (files.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Generated files inventory must be an array.");
            if (files.GetArrayLength() != 0)
                throw new InvalidDataException("This diagnostic reader accepts only the captured empty-file-set profile.");

            result = new(Schema, Qualification, Admission, AcceptedZeroOutput,
                expected.RunId, expected.ProjectNodeId, expected.ProjectCaptureSha256, expected.CscInputsSha256,
                expected.CscArgvSha256, expected.ChildArgvSha256, expected.CscImageSha256, expected.CscResponseSha256,
                receiptSha, expected.ReceiptByteLength, expected.ProbeProcessId, expected.CscProcessId,
                expected.CscExitCode, outputRoot, captureDirectory, 0,
                "ReceiptMatchedExternalPins;PidOnlyNoCreationTime;FilesystemNotReobserved;RunBindingMustBeEstablishedByCaller");
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or OverflowException or
            ArgumentException or IOException or NotSupportedException)
        {
            return Refuse(ex.Message, out error);
        }
    }

    private static bool ValidExpected(CSharpHlsGeneratedOutputCaptureExpectedPinsV1 value) =>
        !string.IsNullOrWhiteSpace(value.RunId) && value.RunId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(value.ProjectNodeId) && value.ProjectNodeId.Length <= 1024 && !value.ProjectNodeId.Any(char.IsControl) &&
        IsSha(value.ProjectCaptureSha256) && IsSha(value.CscInputsSha256) && IsSha(value.CscArgvSha256) && IsSha(value.ChildArgvSha256) &&
        IsSha(value.CscImageSha256) && IsSha(value.CscResponseSha256) && IsSha(value.ReceiptSha256) &&
        value.ReceiptByteLength is >= 2 and <= MaximumReceiptBytes &&
        value.ProbeProcessId > 0 && value.CscProcessId > 0 && value.ProbeProcessId != value.CscProcessId &&
        value.CscExitCode == 0 &&
        !string.IsNullOrWhiteSpace(value.CscExecutablePath) &&
        !string.IsNullOrWhiteSpace(value.GeneratedFilesOutRoot) &&
        !string.IsNullOrWhiteSpace(value.CaptureDirectory);

    private static string SafeAbsolutePath(string value, string label)
    {
        if (value.Length is < 1 or > 4096 || value.IndexOf('\0') >= 0 || !Path.IsPathFullyQualified(value))
            throw new InvalidDataException("Invalid absolute " + label + ".");
        string[] segments = value.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(segment => segment is "." or ".."))
            throw new InvalidDataException("Traversal segment in " + label + ".");
        string full = Path.GetFullPath(value);
        if (!string.Equals(full, value, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Non-normalized absolute " + label + ".");
        return full;
    }

    private static bool SameOrWithin(string parent, string candidate)
    {
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string normalizedParent = Path.TrimEndingDirectorySeparator(parent);
        return string.Equals(normalizedParent, candidate, comparison) ||
            candidate.StartsWith(normalizedParent + Path.DirectorySeparatorChar, comparison);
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
            foreach (JsonElement value in element.EnumerateArray()) if (HasDuplicateProperties(value)) return true;
        return false;
    }

    private static void CheckObject(JsonElement element, string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected an object.");
        HashSet<string> names = new(allowed, StringComparer.Ordinal);
        int count = 0;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!names.Remove(property.Name)) throw new InvalidDataException("Unknown or duplicate property: " + property.Name);
            count++;
        }
        if (count != allowed.Length) throw new InvalidDataException("Required receipt property is missing.");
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
    private static bool Refuse(string message, out string error) { error = message; return false; }
    private static void Match<T>(T actual, T expected, string label) where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Receipt mismatch: " + label);
    }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();
    private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}

/// <summary>Independently supplied scope and host pins for one HB receipt; the receipt itself carries no run ID.</summary>
public sealed record CSharpHlsGeneratedOutputCaptureExpectedPinsV1(
    string RunId, string ProjectNodeId, string ProjectCaptureSha256, string CscInputsSha256, string CscArgvSha256, string ChildArgvSha256,
    string CscImageSha256, string CscResponseSha256, string ReceiptSha256, int ReceiptByteLength,
    int ProbeProcessId, int CscProcessId, int CscExitCode, string CscExecutablePath,
    string GeneratedFilesOutRoot, string CaptureDirectory);

/// <summary>Diagnostic receipt match; does not establish run binding or accepted zero-output evidence.</summary>
public sealed record CSharpHlsGeneratedOutputCaptureDiagnosticResultV1(
    string Schema, string Qualification, string Admission, string AcceptedZeroOutput,
    string CallerRunId, string CallerProjectNodeId, string CallerProjectCaptureSha256, string CallerCscInputsSha256,
    string CscArgvSha256, string ChildArgvSha256, string CscImageSha256, string CscResponseSha256,
    string ReceiptSha256, int ReceiptByteLength, int ProbeProcessId, int CscProcessId,
    int CscExitCode, string GeneratedFilesOutRoot, string CaptureDirectory,
    int GeneratedFileCount, string ScopeDisposition);
