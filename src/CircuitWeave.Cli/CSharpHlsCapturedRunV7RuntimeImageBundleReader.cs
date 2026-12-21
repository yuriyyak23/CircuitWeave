using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Reads v7 8080 run manifests whose complete observed Csc image inventory is retained in a pinned bundle.</summary>
public static class CSharpHlsCapturedRunV7RuntimeImageBundleReader
{
    public const string RunManifestSchema = "circuitweave.8080-captured-run/v7";
    public const string RuntimeJoinSchema = "circuitweave.8080-csc-runtime-load-join/v1";
    private const int MaximumManifestBytes = 2 * 1024 * 1024;
    private const int MaximumRuntimeJoinBytes = 2 * 1024 * 1024;
    private const int MaximumJsonDepth = 32;
    private static readonly string[] ManifestFields =
    [
        "schema", "runId", "sourcePinDisposition", "msbuildImportObservation", "restoreRequest", "restoreReceipt",
        "buildRequest", "projectAssets", "project", "sdkProjectCaptureObservation", "sdkProjectCaptureRequest",
        "sdkProjectCapture", "buildLog", "cscCommand", "cscArgv", "cscInputs", "cscAnalyzerCrosswalk",
        "cscLaunchProbeInputs", "cscLaunchObservation", "cscLoadHookInput", "cscLoadHookAssembly",
        "cscManagedAssemblyLoadObservation", "cscRuntimeLoadJoin", "cscLaunchObservationLog", "cscLaunchResponse",
        "cscTargetInputCapture", "cscRuntimeImageBundle", "generatorObservation", "generatedOutputCapture",
        "buildReceipt", "compiledAssembly", "roslynResult", "candidateHandoff"
    ];
    private static readonly string[] RuntimeJoinFields =
    [
        "schema", "qualification", "status", "limitation", "buildRequestSha256", "cscCommandSha256", "cscToolSha256",
        "cscChildPid", "responseSha256", "observationSha256", "observationArtifact", "cscAnalyzerInputCount",
        "cscAnalyzerInputSha256s", "observedAnalyzerInputCount", "observedAnalyzerInputSha256s", "generatorCallbacks",
        "generatedOutputManifestSha256", "generatedOutputFiles", "generatedOutputBytes", "generatedOutputCaptureStatus",
        "generatedOutputCaptureReceipt", "generatedOutputCaptureAttemptReceipt", "generatedOutputEvidenceRefusal",
        "generatorCallbackObservation", "acceptedZeroOutput"
    ];

    /// <summary>Validates v7 outer manifest pins, runtime-load join, and the complete byte bundle. It remains diagnostic only.</summary>
    public static bool TryRead(ReadOnlySpan<byte> runManifestBytes, string expectedRunManifestSha256,
        ReadOnlySpan<byte> bundleManifestBytes, ReadOnlySpan<byte> loadObservationBytes,
        ReadOnlySpan<byte> runtimeJoinBytes,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images,
        out CSharpHlsCscRuntimeImageBundleV1Result? result, out string error)
    {
        result = null;
        error = string.Empty;
        try
        {
            if (runManifestBytes.Length is < 2 or > MaximumManifestBytes || runtimeJoinBytes.Length is < 2 or > MaximumRuntimeJoinBytes)
                throw new InvalidDataException("Run manifest or runtime-load join is empty or over its byte limit.");
            RequireSha(expectedRunManifestSha256, "external run-manifest SHA-256");
            Match(Hash(runManifestBytes), expectedRunManifestSha256, "external run-manifest SHA-256");
            using JsonDocument md = Parse(runManifestBytes, "v7 run manifest");
            JsonElement manifest = md.RootElement;
            Closed(manifest, ManifestFields, "v7 run manifest");
            Match(Text(manifest, "schema"), RunManifestSchema, "run-manifest schema");
            string runId = Text(manifest, "runId");
            JsonElement bundlePin = manifest.GetProperty("cscRuntimeImageBundle");
            Closed(bundlePin, ["path", "sha256", "bytes"], "runtime image bundle artifact pin");
            CheckArtifactPin(bundleManifestBytes, bundlePin, "runtime image bundle");
            JsonElement observationPin = manifest.GetProperty("cscManagedAssemblyLoadObservation");
            Closed(observationPin, ["path", "sha256", "bytes", "processId"], "managed-load observation artifact pin");
            CheckArtifactPin(loadObservationBytes, observationPin, "managed-load observation");
            JsonElement joinPin = manifest.GetProperty("cscRuntimeLoadJoin");
            Closed(joinPin, ["path", "sha256", "bytes", "status"], "runtime-load join artifact pin");
            CheckArtifactPin(runtimeJoinBytes, joinPin, "runtime-load join");

            using JsonDocument jd = Parse(runtimeJoinBytes, "runtime-load join");
            JsonElement join = jd.RootElement;
            Closed(join, RuntimeJoinFields, "runtime-load join");
            Match(Text(join, "schema"), RuntimeJoinSchema, "runtime-load join schema");
            Match(Text(join, "qualification"), "DiagnosticOnly", "runtime-load join qualification");
            Match(Text(join, "observationArtifact"), Text(observationPin, "path"), "runtime observation artifact path");
            Match(Text(join, "observationSha256"), Text(observationPin, "sha256"), "runtime observation digest");
            int processId = Int(join, "cscChildPid", 1, int.MaxValue);
            Match(Int(observationPin, "processId", 1, int.MaxValue), processId, "manifest observation process ID");

            if (!CSharpHlsCscRuntimeImageBundleV1Reader.TryRead(bundleManifestBytes,
                    Text(bundlePin, "sha256"), loadObservationBytes, Text(observationPin, "sha256"),
                    runId, processId, images, out result, out error)) return false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or ArgumentException or
            KeyNotFoundException or InvalidOperationException or OverflowException or FormatException)
        {
            result = null;
            error = ex.Message;
            return false;
        }
    }

    private static void CheckArtifactPin(ReadOnlySpan<byte> bytes, JsonElement pin, string label)
    {
        if (Int(pin, "bytes", 1, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumManifestBytes) != bytes.Length)
            throw new InvalidDataException(label + " byte length differs from run-manifest pin.");
        Match(Hash(bytes), Text(pin, "sha256"), label + " SHA-256");
        string path = Text(pin, "path");
        if (Path.IsPathRooted(path) || path.Contains('\\') || path.Split('/').Any(x => x.Length == 0 || x is "." or ".."))
            throw new InvalidDataException(label + " artifact path is not a safe run-relative path.");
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
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!allowed.Contains(property.Name) || !seen.Add(property.Name)) throw new InvalidDataException(label + " has an unknown or duplicate field.");
        if (seen.Count != allowed.Count) throw new InvalidDataException(label + " is missing a required field.");
    }
    private static string Text(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Missing or invalid string: " + name);
        string text = value.GetString()!;
        if (text.Length is < 1 or > 4096) throw new InvalidDataException("Invalid string length: " + name);
        return text;
    }
    private static int Int(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) || number < min || number > max)
            throw new InvalidDataException("Missing or invalid integer: " + name);
        return number;
    }
    private static void RequireSha(string value, string label)
    { if (value.Length != 64 || value.Any(c => !Uri.IsHexDigit(c) || char.IsUpper(c))) throw new InvalidDataException("Invalid " + label + "."); }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Match(string actual, string expected, string label)
    { if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw new InvalidDataException("Mismatch: " + label + "."); }
    private static void Match(int actual, int expected, string label)
    { if (actual != expected) throw new InvalidDataException("Mismatch: " + label + "."); }
}
