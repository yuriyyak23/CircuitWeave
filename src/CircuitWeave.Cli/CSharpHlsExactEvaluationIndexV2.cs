using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

internal static class CSharpHlsExactEvaluationIndexV2
{
    internal const int MaximumBytes = 1024 * 1024;
    private const int MaximumRows = 65_536;
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 8,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record Index(string Schema, string BuildRunId, string ProjectInstanceId,
        string SdkImportManifestSha256, string ClosureStatus, Import[] Imports, JsonElement[] Packages,
        Item[] Items, JsonElement[] UpdateEffects, string[] EvidenceGaps);
    private sealed record Import(int Order, string Path, string Sha256, string Role);
    private sealed record Item(string Kind, string Include, string Origin, int Order);

    // The existing SDK closure reader authenticates the pinned graph before this comparison.
    internal static IReadOnlyList<string> ReadDiagnostic(ReadOnlySpan<byte> bytes, ReadOnlyMemory<byte> validatedGraph,
        string buildRunId, string manifestSha256)
    {
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Invalid exact evaluation index size.");
        Index? index = JsonSerializer.Deserialize<Index>(bytes, Wire);
        if (index is not { Schema: "hardwarebridge.exact-evaluation/v2", ClosureStatus: "Incomplete",
            Packages.Length: 0, UpdateEffects.Length: 0 } ||
            index.BuildRunId != buildRunId || index.SdkImportManifestSha256 != manifestSha256 ||
            (long)index.Imports.Length + index.Items.Length > MaximumRows ||
            !TextWithinLimit(index.ProjectInstanceId) ||
            index.Imports.Any(row => row is null || !TextWithinLimit(row.Path) ||
                row.Sha256 is not { Length: 64 } || !row.Sha256.All(char.IsAsciiHexDigitLower)) ||
            index.Items.Any(row => row is null || !TextWithinLimit(row.Kind) ||
                !TextWithinLimit(row.Include) || !TextWithinLimit(row.Origin)))
            throw new InvalidDataException("Unsupported or incompatible diagnostic evaluation index.");

        using JsonDocument document = JsonDocument.Parse(validatedGraph, new JsonDocumentOptions
            { AllowDuplicateProperties = false, MaxDepth = 48 });
        JsonElement graph = document.RootElement;
        JsonElement closure = graph.GetProperty("sdkImportClosure");
        string project = Text(graph, "root");
        JsonElement instance = graph.GetProperty("nodes").EnumerateArray().Single(node => Text(node, "project") == project);
        JsonElement proof = closure.GetProperty("nodes").EnumerateArray().Single(node => Text(node, "path") == project);
        Dictionary<string, string> files = closure.GetProperty("files").EnumerateArray()
            .ToDictionary(file => Text(file, "path"), file => Text(file, "sha256"), StringComparer.Ordinal);
        IEnumerable<Import> imports = proof.GetProperty("imports").EnumerateArray().Select(import =>
        {
            string path = Text(import, "path");
            string role = string.IsNullOrEmpty(import.GetProperty("sdk").GetString()) ? "EvaluatedImport" : "SdkImport";
            return new Import(import.GetProperty("order").GetInt32(), path, files[path], role);
        });
        IEnumerable<Item> items = proof.GetProperty("items").EnumerateArray().Select(item => new Item(
            Text(item, "kind"), Text(item, "include"), Text(item, "definingProject"), item.GetProperty("order").GetInt32()));
        List<string> gaps = closure.GetProperty("remainingEvidence").EnumerateArray().Select(gap => gap.GetString()!).ToList();
        gaps.Add("ordered-update-effects-not-fully-observed");
        gaps.Add("removed-items-not-observed");
        if (proof.GetProperty("packages").GetArrayLength() > 0) gaps.Add("package-content-sha256-unavailable");
        if (index.ProjectInstanceId != Text(instance, "id") || !index.Imports.SequenceEqual(imports) ||
            !index.Items.SequenceEqual(items) || !index.EvidenceGaps.SequenceEqual(gaps, StringComparer.Ordinal))
            throw new InvalidDataException("Exact evaluation index differs from the pinned SDK graph.");
        return index.EvidenceGaps;
    }

    private static bool TextWithinLimit(string? value) => value is { Length: <= 4096 };
    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? throw new InvalidDataException("Missing evaluation text.");
}
