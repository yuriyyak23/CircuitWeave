using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

/// <summary>
/// Structurally reads a run-bound target-resolved analyzer inventory.
/// It does not open analyzer paths, classify images, or grant admission.
/// </summary>
public static class CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticReader
{
    public const string Schema = "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1";
    public const string DiagnosticOnly = "DiagnosticOnly";
    public const string NotAdmitted = "NotAdmitted";
    private const int MaximumDocumentBytes = 256 * 1024;
    private const int MaximumAnalyzers = 256;
    private static readonly string[] ExpectedTargets = ["ResolveTargetingPackAssets", "ResolveLockFileAnalyzers"];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 16
    };

    public static bool TryRead(ReadOnlySpan<byte> documentBytes, string expectedDocumentSha256,
        CSharpHlsTargetResolvedAnalyzerInventoryV1Pins expectedPins,
        IReadOnlyList<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> expectedAnalyzers,
        out CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticResult? result, out string error)
    {
        result = null;
        error = string.Empty;
        if (documentBytes.Length is < 2 or > MaximumDocumentBytes)
            return Refuse("Target-resolved analyzer inventory is empty or exceeds 256 KiB.", out result, out error);
        if (!IsSha(expectedDocumentSha256) ||
            !string.Equals(Sha(documentBytes), expectedDocumentSha256, StringComparison.Ordinal))
            return Refuse("Inventory document SHA-256 does not match the external pin.", out result, out error);
        if (expectedPins is null || expectedAnalyzers is null || !ValidPins(expectedPins))
            return Refuse("Valid external run pins and analyzer rows are required.", out result, out error);
        if (expectedAnalyzers.Count > MaximumAnalyzers)
            return Refuse("Expected analyzer row count exceeds the bound.", out result, out error);

        CSharpHlsTargetResolvedAnalyzerInventoryV1Document document;
        try
        {
            using JsonDocument parsed = JsonDocument.Parse(documentBytes.ToArray(),
                new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (HasDuplicateProperties(parsed.RootElement))
                return Refuse("Inventory JSON contains a duplicate property.", out result, out error);
            document = JsonSerializer.Deserialize<CSharpHlsTargetResolvedAnalyzerInventoryV1Document>(documentBytes, JsonOptions)
                ?? throw new JsonException("Inventory document is null.");
        }
        catch (JsonException)
        {
            return Refuse("Inventory JSON is malformed or contains an unknown property.", out result, out error);
        }

        if (document.Schema != Schema || document.Qualification != DiagnosticOnly || document.Admission != NotAdmitted)
            return Refuse("Inventory schema, qualification or admission is unsupported.", out result, out error);
        if (!SamePins(document, expectedPins))
            return Refuse("Inventory run, manifest, capture, assets or SDK pins do not match external pins.", out result, out error);
        if (document.Targets is null || !document.Targets.SequenceEqual(ExpectedTargets, StringComparer.Ordinal) ||
            !document.ProjectAssetsUnchanged || document.RestoreRequested || document.CoreCompileRequested || document.CscRequested)
            return Refuse("Inventory target list or execution-request assertions are invalid.", out result, out error);
        if (document.Analyzers is null || document.Analyzers.Count != expectedAnalyzers.Count ||
            document.Analyzers.Count > MaximumAnalyzers)
            return Refuse("Inventory analyzer rows do not match the externally pinned count.", out result, out error);

        StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        HashSet<string> paths = new(pathComparer);
        for (int index = 0; index < document.Analyzers.Count; index++)
        {
            CSharpHlsTargetResolvedAnalyzerInventoryV1Analyzer? row = document.Analyzers[index];
            CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin? expected = expectedAnalyzers[index];
            if (row is null || expected is null || row.Ordinal != index || row.ByteLength is < 1 or > 64L * 1024 * 1024 ||
                !IsSha(row.Sha256) || !IsAbsolutePath(row.FullPath) || !paths.Add(row.FullPath))
                return Refuse("Inventory analyzer row is malformed, unordered, duplicated or unsafe.", out result, out error);
            if (!IsAbsolutePath(expected.FullPath) || expected.ByteLength is < 1 or > 64L * 1024 * 1024 ||
                !IsSha(expected.Sha256) || !pathComparer.Equals(row.FullPath, expected.FullPath) ||
                row.ByteLength != expected.ByteLength || !string.Equals(row.Sha256, expected.Sha256, StringComparison.Ordinal))
                return Refuse("Inventory analyzer row does not match its external path, length and SHA-256 pin.", out result, out error);
        }

        result = new(Schema, DiagnosticOnly, NotAdmitted, document.Analyzers.Count,
            TargetListStructurallyBound: true, AnalyzerRowsStructurallyBound: true);
        return true;
    }

    private static bool ValidPins(CSharpHlsTargetResolvedAnalyzerInventoryV1Pins pins) =>
        !string.IsNullOrWhiteSpace(pins.RunId) && pins.RunId.Length <= 128 &&
        IsSha(pins.RunManifestSha256) && IsSha(pins.ProjectCaptureSha256) && IsSha(pins.ProjectAssetsSha256) &&
        IsVersion(pins.SdkVersion) && IsTfm(pins.TargetFramework) && pins.Configuration is "Debug" or "Release";

    private static bool SamePins(CSharpHlsTargetResolvedAnalyzerInventoryV1Document actual,
        CSharpHlsTargetResolvedAnalyzerInventoryV1Pins expected) =>
        actual.RunId == expected.RunId && actual.RunManifestSha256 == expected.RunManifestSha256 &&
        actual.ProjectCaptureSha256 == expected.ProjectCaptureSha256 && actual.ProjectAssetsSha256 == expected.ProjectAssetsSha256 &&
        actual.SdkVersion == expected.SdkVersion && actual.TargetFramework == expected.TargetFramework &&
        actual.Configuration == expected.Configuration;

    private static bool IsAbsolutePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || !Path.IsPathFullyQualified(path)) return false;
        string[] parts = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && parts.All(part => part is not ("." or "..") && !part.Any(char.IsControl));
    }

    private static bool IsVersion(string? value) => value is { Length: <= 32 } &&
        System.Text.RegularExpressions.Regex.IsMatch(value, "^[0-9]{1,3}\\.[0-9]{1,3}\\.[0-9]{1,5}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool IsTfm(string? value) => value is { Length: <= 32 } &&
        System.Text.RegularExpressions.Regex.IsMatch(value, "^net[0-9]+\\.[0-9]+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement value in element.EnumerateArray())
                if (HasDuplicateProperties(value)) return true;
        return false;
    }

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant();

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static bool Refuse(string message,
        out CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticResult? result, out string error)
    {
        result = null;
        error = message;
        return false;
    }
}

public sealed record CSharpHlsTargetResolvedAnalyzerInventoryV1Pins(
    string RunId, string RunManifestSha256, string ProjectCaptureSha256, string ProjectAssetsSha256,
    string SdkVersion, string TargetFramework, string Configuration);

public sealed record CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin(string FullPath, long ByteLength, string Sha256);

public sealed record CSharpHlsTargetResolvedAnalyzerInventoryV1Analyzer(int Ordinal, string FullPath, long ByteLength, string Sha256);

public sealed record CSharpHlsTargetResolvedAnalyzerInventoryV1Document(
    string Schema, string Qualification, string Admission, string RunId, string RunManifestSha256,
    string ProjectCaptureSha256, string ProjectAssetsSha256, string SdkVersion, string TargetFramework,
    string Configuration, bool ProjectAssetsUnchanged, IReadOnlyList<string> Targets, bool RestoreRequested, bool CoreCompileRequested,
    bool CscRequested, IReadOnlyList<CSharpHlsTargetResolvedAnalyzerInventoryV1Analyzer> Analyzers);

public sealed record CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticResult(
    string Schema, string Qualification, string Admission, int AnalyzerRowCount,
    bool TargetListStructurallyBound, bool AnalyzerRowsStructurallyBound);
