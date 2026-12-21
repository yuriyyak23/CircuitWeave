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
        if (index is not { ClosureStatus: "Incomplete" } ||
            index.BuildRunId != buildRunId || index.SdkImportManifestSha256 != manifestSha256 ||
            (long)index.Imports.Length + index.Items.Length + index.EvidenceGaps.Length +
                index.Packages.Length + index.UpdateEffects.Length > MaximumRows ||
            index.EvidenceGaps.Any(gap => !TextWithinLimit(gap)) ||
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
        JsonElement instance = FindRoot(graph.GetProperty("nodes"), "project");
        JsonElement proof = FindRoot(closure.GetProperty("nodes"), "path");
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (JsonElement file in closure.GetProperty("files").EnumerateArray())
            if (!files.TryAdd(Text(file, "path"), Text(file, "sha256")))
                throw new InvalidDataException("Duplicate exact evaluation input path.");

        JsonElement FindRoot(JsonElement nodes, string field)
        {
            JsonElement? root = null;
            foreach (JsonElement node in nodes.EnumerateArray())
            {
                if (Text(node, field) != project) continue;
                if (root is not null) throw new InvalidDataException("Ambiguous exact evaluation root.");
                root = node;
            }
            return root ?? throw new InvalidDataException("Missing exact evaluation root.");
        }
        IEnumerable<Import> imports = proof.GetProperty("imports").EnumerateArray().Select(import =>
        {
            string path = Text(import, "path");
            string role = string.IsNullOrEmpty(import.GetProperty("sdk").GetString()) ? "EvaluatedImport" : "SdkImport";
            if (!files.TryGetValue(path, out string? digest))
                throw new InvalidDataException("Exact evaluation import is missing from the pinned inventory.");
            return new Import(import.GetProperty("order").GetInt32(), path, digest, role);
        });
        IEnumerable<Item> items = proof.GetProperty("items").EnumerateArray().Select(item => new Item(
            Text(item, "kind"), Text(item, "include"), Text(item, "definingProject"), item.GetProperty("order").GetInt32()));
        List<string> gaps = closure.GetProperty("remainingEvidence").EnumerateArray().Select(gap => gap.GetString()!).ToList();
        if (proof.TryGetProperty("observations", out JsonElement observations))
        {
            if (index.Schema != "hardwarebridge.exact-evaluation/v3" ||
                Text(observations, "schema") != "hardwarebridge.item-observations/v1" ||
                !Matches(index.Packages, observations.GetProperty("packages")) ||
                !Matches(index.UpdateEffects, observations.GetProperty("updateEffects")))
                throw new InvalidDataException("Exact observations differ from the authenticated root.");
            gaps.Add("instrumented-evaluation-requires-independent-verification");
        }
        else
        {
            if (index.Schema != "hardwarebridge.exact-evaluation/v2" ||
                index.Packages.Length != 0 || index.UpdateEffects.Length != 0)
                throw new InvalidDataException("Legacy evaluation has no item or package observations.");
            gaps.Add("ordered-update-effects-not-fully-observed");
            gaps.Add("removed-items-not-observed");
            if (proof.GetProperty("packages").GetArrayLength() > 0) gaps.Add("package-content-sha256-unavailable");
        }
        if (index.ProjectInstanceId != Text(instance, "id") || !index.Imports.SequenceEqual(imports) ||
            !index.Items.SequenceEqual(items) || !index.EvidenceGaps.SequenceEqual(gaps, StringComparer.Ordinal))
            throw new InvalidDataException("Exact evaluation index differs from the pinned SDK graph.");
        return index.EvidenceGaps;
    }

    private static bool Matches(JsonElement[] rows, JsonElement validated)
    {
        if (rows.Length != validated.GetArrayLength()) return false;
        int position = 0;
        foreach (JsonElement row in validated.EnumerateArray())
            if (!JsonElement.DeepEquals(rows[position++], row)) return false;
        return true;
    }

    private static bool TextWithinLimit(string? value) => value is { Length: <= 4096 };
    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? throw new InvalidDataException("Missing evaluation text.");
}
