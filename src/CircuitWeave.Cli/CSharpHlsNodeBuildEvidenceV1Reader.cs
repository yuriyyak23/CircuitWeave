using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Exact externally supplied byte pins for one diagnostic node build observation.</summary>
public sealed record CSharpHlsNodeBuildEvidenceV1Pins(
    string RunId, string NodeKey,
    string RunManifestSha256, int RunManifestByteLength,
    string ProjectSha256, int ProjectByteLength,
    string ProjectAssetsSha256, int ProjectAssetsByteLength,
    string TargetInputCaptureSha256, int TargetInputCaptureByteLength,
    string CscInputCaptureSha256, int CscInputCaptureByteLength,
    string ResponseSha256, int ResponseByteLength);

/// <summary>Read-only diagnostic validation. This result never admits or promotes evidence.</summary>
public sealed record CSharpHlsNodeBuildEvidenceV1Result(
    string Schema, string Qualification, string Admission, string RunId, string NodeKey,
    string ProjectSha256, string ProjectAssetsSha256, string TargetInputCaptureSha256,
    string CscInputCaptureSha256, string ResponseSha256, int CompileCount, int DefineCount,
    int ReferenceCount, int PackageAssetCount, int GlobalCount, int CompilerOptionCount,
    int PhaseCount, string Limitations);

/// <summary>Strict reader for the additive node-build-evidence/v1 diagnostic contract.</summary>
public static class CSharpHlsNodeBuildEvidenceV1Reader
{
    public const string Contract = "circuitweave.csharp-hls-node-build-evidence/v1";
    private const int MaxDocumentBytes = 16 * 1024 * 1024;
    private const int MaxRows = 100_000;
    private static readonly string[] RequiredPhases = ["ProjectEvaluated", "ResolveLockFileAnalyzers", "ResolveTargetingPackAssets", "BeforeCoreCompile", "CscInvocation"];

    public static bool TryRead(ReadOnlyMemory<byte> observationBytes, ReadOnlyMemory<byte> runManifestBytes,
        ReadOnlyMemory<byte> projectBytes, ReadOnlyMemory<byte> projectAssetsBytes,
        ReadOnlyMemory<byte> targetInputCaptureBytes, ReadOnlyMemory<byte> cscInputCaptureBytes,
        ReadOnlyMemory<byte> responseBytes, CSharpHlsNodeBuildEvidenceV1Pins pins,
        out CSharpHlsNodeBuildEvidenceV1Result? result, out string error)
    {
        result = null;
        try
        {
            if (observationBytes.Length is < 2 or > MaxDocumentBytes) throw new InvalidDataException("Invalid bounded observation size.");
            CheckPin(runManifestBytes.Span, pins.RunManifestSha256, pins.RunManifestByteLength, "run manifest");
            CheckPin(projectBytes.Span, pins.ProjectSha256, pins.ProjectByteLength, "project");
            CheckPin(projectAssetsBytes.Span, pins.ProjectAssetsSha256, pins.ProjectAssetsByteLength, "project assets");
            CheckPin(targetInputCaptureBytes.Span, pins.TargetInputCaptureSha256, pins.TargetInputCaptureByteLength, "target input capture");
            CheckPin(cscInputCaptureBytes.Span, pins.CscInputCaptureSha256, pins.CscInputCaptureByteLength, "Csc input capture");
            CheckPin(responseBytes.Span, pins.ResponseSha256, pins.ResponseByteLength, "Csc response");

            using JsonDocument document = JsonDocument.Parse(observationBytes, new JsonDocumentOptions { MaxDepth = 32, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            JsonElement root = document.RootElement;
            Object(root, "schema", "qualification", "admission", "runId", "nodeKey", "captureBoundary", "runManifest", "project", "projectAssets", "targetInputCapture", "cscInputCapture", "phases", "finalCompilerInputs", "cscInvocation");
            Match(Text(root, "schema", 128), Contract, "schema");
            Match(Text(root, "qualification", 32), "DiagnosticOnly", "qualification");
            Match(Text(root, "admission", 32), "NotAdmitted", "admission");
            Match(Text(root, "runId", 128), pins.RunId, "runId");
            Match(Text(root, "nodeKey", 256), pins.NodeKey, "nodeKey");
            Match(Text(root, "captureBoundary", 64), "same-build-invocation", "captureBoundary");
            Artifact(root.GetProperty("runManifest"), pins.RunManifestSha256, pins.RunManifestByteLength, "run manifest");
            Artifact(root.GetProperty("project"), pins.ProjectSha256, pins.ProjectByteLength, "project");
            Artifact(root.GetProperty("projectAssets"), pins.ProjectAssetsSha256, pins.ProjectAssetsByteLength, "project assets");
            Artifact(root.GetProperty("targetInputCapture"), pins.TargetInputCaptureSha256, pins.TargetInputCaptureByteLength, "target input capture");
            Artifact(root.GetProperty("cscInputCapture"), pins.CscInputCaptureSha256, pins.CscInputCaptureByteLength, "Csc input capture");

            JsonElement phases = root.GetProperty("phases");
            if (phases.ValueKind != JsonValueKind.Array || phases.GetArrayLength() != RequiredPhases.Length) throw new InvalidDataException("Missing or extra build phases.");
            int priorSequence = 0;
            string? secondResolver = null;
            int phaseIndex = 0;
            foreach (JsonElement phase in phases.EnumerateArray())
            {
                Object(phase, "name", "sequence", "status", "outputsComplete");
                string name = Text(phase, "name", 64);
                if (!RequiredPhases.Contains(name, StringComparer.Ordinal)) throw new InvalidDataException("Unknown build phase.");
                if (phaseIndex == 1) secondResolver = name;
                string expected = phaseIndex switch { 0 => RequiredPhases[0], 1 => "resolver", 2 => "resolver", 3 => RequiredPhases[3], _ => RequiredPhases[4] };
                if (expected != "resolver" && name != expected) throw new InvalidDataException("Build phases are missing or out of order.");
                if (phaseIndex == 2 && (name == secondResolver || !new[] { RequiredPhases[1], RequiredPhases[2] }.Contains(name, StringComparer.Ordinal))) throw new InvalidDataException("Resolver phases are duplicated or out of order.");
                int sequence = Integer(phase, "sequence", 1, int.MaxValue);
                if (sequence <= priorSequence) throw new InvalidDataException("Build phase sequence is not strictly increasing.");
                priorSequence = sequence;
                Match(Text(phase, "status", 16), "Success", "phase status");
                if (!Bool(phase, "outputsComplete")) throw new InvalidDataException("Build phase outputs are incomplete.");
                phaseIndex++;
            }
            if (secondResolver is null) throw new InvalidDataException("Resolver phase is missing.");

            JsonElement inputs = root.GetProperty("finalCompilerInputs");
            Object(inputs, "compile", "defines", "references", "packageAssets", "globals", "compilerOptions");
            int compileCount = Rows(inputs, "compile", true, "path", "sha256", "byteLength");
            int defineCount = StringRows(inputs, "defines");
            int referenceCount = Rows(inputs, "references", true, "path", "sha256", "byteLength");
            int packageAssetCount = Rows(inputs, "packageAssets", true, "path", "sha256", "byteLength");
            int globalCount = Map(inputs, "globals");
            int optionCount = Map(inputs, "compilerOptions");
            if (compileCount == 0 || referenceCount == 0 || globalCount == 0 || optionCount == 0) throw new InvalidDataException("Final compiler inputs are incomplete.");

            JsonElement csc = root.GetProperty("cscInvocation");
            Object(csc, "nodeKey", "startSequence", "exitCode", "response");
            Match(Text(csc, "nodeKey", 256), pins.NodeKey, "Csc nodeKey");
            if (Integer(csc, "startSequence", 1, int.MaxValue) <= priorSequence) throw new InvalidDataException("Csc invocation did not follow all build phases.");
            Match(Integer(csc, "exitCode", 0, 0), 0, "Csc exitCode");
            Artifact(csc.GetProperty("response"), pins.ResponseSha256, pins.ResponseByteLength, "Csc response");
            result = new(Contract, "DiagnosticOnly", "NotAdmitted", pins.RunId, pins.NodeKey, pins.ProjectSha256,
                pins.ProjectAssetsSha256, pins.TargetInputCaptureSha256, pins.CscInputCaptureSha256, pins.ResponseSha256,
                compileCount, defineCount, referenceCount, packageAssetCount, globalCount, optionCount, phaseIndex,
                "DiagnosticOnly/NotAdmitted; FinalCompilerInputsNotCorrelatedToCscCapture; FinalCompilerInputRowBytesNotVerified. Structural contract fixture only: finalCompilerInputs rows are not correlated to Csc-input capture or response-derived argv, the row paths/digests/lengths are not checked against supplied artifact bytes, and Csc consumption is not proven. No provenance completeness, source-to-RTL lineage, or release readiness claim.");
            error = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or OverflowException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void CheckPin(ReadOnlySpan<byte> bytes, string sha, int length, string name)
    {
        if (length < 1 || length > 67108864 || bytes.Length != length || !IsSha(sha) || !string.Equals(Sha(bytes), sha, StringComparison.Ordinal)) throw new InvalidDataException("Byte pin mismatch: " + name + ".");
    }
    private static void Artifact(JsonElement e, string sha, int length, string name)
    {
        Object(e, "sha256", "byteLength");
        Match(Text(e, "sha256", 64), sha, name + " SHA-256");
        Match(Integer(e, "byteLength", 1, 67108864), length, name + " byte length");
    }
    private static int Rows(JsonElement parent, string name, bool nonemptyRows, params string[] fields)
    {
        JsonElement rows = Get(parent, name);
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaxRows) throw new InvalidDataException("Invalid bounded rows: " + name + ".");
        foreach (JsonElement row in rows.EnumerateArray())
        {
            Object(row, fields);
            foreach (string field in fields)
            {
                if (field == "path") _ = Text(row, field, 4096);
                else if (field == "sha256") { if (!IsSha(Text(row, field, 64))) throw new InvalidDataException("Invalid row digest."); }
                else if (field == "byteLength") _ = Integer(row, field, 1, 67108864);
            }
        }
        return rows.GetArrayLength();
    }
    private static int StringRows(JsonElement parent, string name)
    {
        JsonElement rows = Get(parent, name);
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaxRows) throw new InvalidDataException("Invalid bounded rows: " + name + ".");
        foreach (JsonElement row in rows.EnumerateArray()) if (row.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(row.GetString()) || row.GetString()!.Length > 4096) throw new InvalidDataException("Invalid string row: " + name + ".");
        return rows.GetArrayLength();
    }
    private static int Map(JsonElement parent, string name)
    {
        JsonElement map = Get(parent, name);
        if (map.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid bounded map: " + name + ".");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        int count = 0;
        foreach (JsonProperty property in map.EnumerateObject())
        {
            if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate map entry: " + name + ".");
            if (property.Name.Length is 0 or > 4096 || property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number)) throw new InvalidDataException("Invalid map entry: " + name + ".");
            if (++count > MaxRows) throw new InvalidDataException("Invalid bounded map: " + name + ".");
        }
        return count;
    }
    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Missing property: " + name + ".");
    private static string Text(JsonElement parent, string name, int max) { JsonElement value = Get(parent, name); if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()) || value.GetString()!.Length > max) throw new InvalidDataException("Invalid text: " + name + "."); return value.GetString()!; }
    private static int Integer(JsonElement parent, string name, int min, int max) { JsonElement value = Get(parent, name); if (!value.TryGetInt32(out int parsed) || parsed < min || parsed > max) throw new InvalidDataException("Invalid integer: " + name + "."); return parsed; }
    private static bool Bool(JsonElement parent, string name) => Get(parent, name).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Invalid Boolean: " + name + ".") };
    private static void Object(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected object.");
        HashSet<string> allowed = new HashSet<string>(names, StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty p in element.EnumerateObject()) if (!allowed.Contains(p.Name) || !seen.Add(p.Name)) throw new InvalidDataException("Unknown or duplicate property: " + p.Name + ".");
        if (seen.Count != allowed.Count) throw new InvalidDataException("Missing required object property.");
    }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();
    private static void Match<T>(T actual, T expected, string label) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Mismatch: " + label + "."); }
}
