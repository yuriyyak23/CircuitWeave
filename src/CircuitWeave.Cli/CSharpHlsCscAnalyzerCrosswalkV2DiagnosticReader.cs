using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

/// <summary>
/// Reads the proposed v2 analyzer-role crosswalk as diagnostic evidence only.
/// This type is intentionally not called by a request factory or producer host.
/// Role values are structurally checked assertions; this reader does not classify PE types.
/// </summary>
public static class CSharpHlsCscAnalyzerCrosswalkV2DiagnosticReader
{
    public const string Schema = "circuitweave.csharp-hls-csc-analyzer-crosswalk/v2";
    public const string DiagnosticOnly = "DiagnosticOnly";
    public const string NotAdmitted = "NotAdmitted";
    private const int MaximumDocumentBytes = 256 * 1024;
    private const int MaximumAnalyzers = 256;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 16
    };

    public static bool TryRead(
        ReadOnlySpan<byte> documentBytes,
        string expectedDocumentSha256,
        CSharpHlsCscAnalyzerCrosswalkV2Pins expectedPins,
        IReadOnlyList<CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin> expectedCscAnalyzers,
        out CSharpHlsCscAnalyzerCrosswalkV2DiagnosticResult? result,
        out string error)
    {
        result = null;
        error = string.Empty;
        if (documentBytes.Length is < 2 or > MaximumDocumentBytes)
            return Refuse("Crosswalk document is empty or exceeds the 256 KiB bound.", out result, out error);
        if (!IsSha(expectedDocumentSha256))
            return Refuse("Expected crosswalk document SHA-256 is invalid.", out result, out error);
        if (!IsSha(Convert.ToHexStringLower(SHA256.HashData(documentBytes))) ||
            !string.Equals(Convert.ToHexStringLower(SHA256.HashData(documentBytes)), expectedDocumentSha256,
                StringComparison.Ordinal))
            return Refuse("Crosswalk document SHA-256 does not match the external pin.", out result, out error);
        if (expectedPins is null || expectedCscAnalyzers is null)
            return Refuse("Expected external pins and Csc analyzer rows are required.", out result, out error);
        if (!ValidPins(expectedPins))
            return Refuse("One or more expected external pins are malformed.", out result, out error);
        if (expectedCscAnalyzers.Count is < 1 or > MaximumAnalyzers)
            return Refuse("Expected Csc analyzer row count is outside the bounded range.", out result, out error);

        CSharpHlsCscAnalyzerCrosswalkV2Document document;
        try
        {
            using JsonDocument parsed = JsonDocument.Parse(documentBytes.ToArray(),
                new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (HasDuplicateProperties(parsed.RootElement))
                return Refuse("Crosswalk JSON contains a duplicate property.", out result, out error);
            document = JsonSerializer.Deserialize<CSharpHlsCscAnalyzerCrosswalkV2Document>(documentBytes, JsonOptions)
                ?? throw new JsonException("Crosswalk document is null.");
        }
        catch (JsonException)
        {
            return Refuse("Crosswalk JSON is malformed or contains an unknown property.", out result, out error);
        }

        if (document.Schema != Schema)
            return Refuse("Crosswalk schema version is not supported.", out result, out error);
        if (document.Qualification != DiagnosticOnly || document.Admission != NotAdmitted)
            return Refuse("Crosswalk qualification/admission must remain DiagnosticOnly/NotAdmitted.", out result, out error);
        if (document.DependencyClosure != "NotEstablished")
            return Refuse("Dependency closure must remain NotEstablished in this diagnostic contract.", out result, out error);
        if (document.Pins is null || !SamePins(document.Pins, expectedPins))
            return Refuse("Crosswalk run, node, project, Csc-input, argv or launch pins do not match the external pins.", out result, out error);
        if (document.CscAnalyzerRowsCoverage != "Complete" ||
            document.EvaluatedProjectAnalyzerCoverage is not ("Complete" or "Incomplete"))
            return Refuse("Crosswalk coverage values are invalid or omit Csc analyzer rows.", out result, out error);
        if (document.Analyzers is null || document.Analyzers.Count != expectedCscAnalyzers.Count ||
            document.Analyzers.Count > MaximumAnalyzers)
            return Refuse("Crosswalk analyzer rows do not cover the expected Csc input row count.", out result, out error);

        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < document.Analyzers.Count; index++)
        {
            CSharpHlsCscAnalyzerCrosswalkV2Analyzer? row = document.Analyzers[index];
            CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin? expected = expectedCscAnalyzers[index];
            if (row is null || expected is null || row.Ordinal != index || row.ByteLength <= 0 || !IsSha(row.Sha256) ||
                !IsSafeRelativePath(row.Path) || !paths.Add(row.Path))
                return Refuse("Crosswalk analyzer row is malformed, unordered, duplicated or unsafe.", out result, out error);
            if (row.Role is not ("DiagnosticAnalyzer" or "SourceGenerator" or "GeneratorSupportDependency"))
                return Refuse("Crosswalk analyzer role is unknown.", out result, out error);
            if (!IsSafeRelativePath(expected.Path) || expected.ByteLength <= 0 || !IsSha(expected.Sha256) ||
                row.Path != expected.Path || row.ByteLength != expected.ByteLength ||
                !string.Equals(row.Sha256, expected.Sha256, StringComparison.Ordinal))
                return Refuse("Crosswalk analyzer row does not match the externally pinned Csc analyzer row.", out result, out error);
        }

        result = new CSharpHlsCscAnalyzerCrosswalkV2DiagnosticResult(
            Schema, DiagnosticOnly, NotAdmitted, document.CscAnalyzerRowsCoverage,
            document.EvaluatedProjectAnalyzerCoverage, "NotEstablished", document.Analyzers.Count,
            RoleAssertionsStructurallyBound: true);
        return true;

    }

    private static bool Refuse(string message,
        out CSharpHlsCscAnalyzerCrosswalkV2DiagnosticResult? result, out string error)
    {
        result = null;
        error = message;
        return false;
    }

    private static bool ValidPins(CSharpHlsCscAnalyzerCrosswalkV2Pins pins) =>
        !string.IsNullOrWhiteSpace(pins.RunId) && pins.RunId.Length <= 128 &&
        IsSha(pins.RunManifestSha256) && !string.IsNullOrWhiteSpace(pins.ProjectNodeId) && pins.ProjectNodeId.Length <= 1024 &&
        IsSha(pins.ProjectCaptureSha256) && IsSha(pins.CscInputCaptureSha256) &&
        IsSha(pins.CscArgvSha256) && IsSha(pins.LaunchObservationSha256);

    private static bool SamePins(CSharpHlsCscAnalyzerCrosswalkV2Pins actual, CSharpHlsCscAnalyzerCrosswalkV2Pins expected) =>
        actual.RunId == expected.RunId && actual.RunManifestSha256 == expected.RunManifestSha256 &&
        actual.ProjectNodeId == expected.ProjectNodeId && actual.ProjectCaptureSha256 == expected.ProjectCaptureSha256 &&
        actual.CscInputCaptureSha256 == expected.CscInputCaptureSha256 && actual.CscArgvSha256 == expected.CscArgvSha256 &&
        actual.LaunchObservationSha256 == expected.LaunchObservationSha256;

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement value in element.EnumerateArray())
                if (HasDuplicateProperties(value)) return true;
        }
        return false;
    }

    private static bool IsSafeRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.Length <= 4096 && !Path.IsPathRooted(path) &&
        path.Split(['/', '\\']).All(part => part.Length > 0 && part is not ("." or ".."));

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(character => char.IsAsciiHexDigit(character)) && value == value.ToLowerInvariant();
}

public sealed record CSharpHlsCscAnalyzerCrosswalkV2Pins(
    string RunId,
    string RunManifestSha256,
    string ProjectNodeId,
    string ProjectCaptureSha256,
    string CscInputCaptureSha256,
    string CscArgvSha256,
    string LaunchObservationSha256);

public sealed record CSharpHlsCscAnalyzerCrosswalkV2AnalyzerPin(string Path, long ByteLength, string Sha256);

public sealed record CSharpHlsCscAnalyzerCrosswalkV2Analyzer(
    int Ordinal,
    string Path,
    long ByteLength,
    string Sha256,
    string Role);

public sealed record CSharpHlsCscAnalyzerCrosswalkV2Document(
    string Schema,
    string Qualification,
    string Admission,
    CSharpHlsCscAnalyzerCrosswalkV2Pins Pins,
    string CscAnalyzerRowsCoverage,
    string EvaluatedProjectAnalyzerCoverage,
    string DependencyClosure,
    IReadOnlyList<CSharpHlsCscAnalyzerCrosswalkV2Analyzer> Analyzers);

public sealed record CSharpHlsCscAnalyzerCrosswalkV2DiagnosticResult(
    string Schema,
    string Qualification,
    string Admission,
    string CscAnalyzerRowsCoverage,
    string EvaluatedProjectAnalyzerCoverage,
    string DependencyClosure,
    int AnalyzerRowCount,
    bool RoleAssertionsStructurallyBound);
