using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

/// <summary>Imports bounded, explicitly unqualified semantic observations for Studio.</summary>
internal static class ImportedSemanticArtifacts
{
    public static IReadOnlyList<StudioSupplementArtifact> LoadCompact(string indexPath, string comparisonPath,
        string inventorySha, string graphSha, string cscSha)
    {
        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        static byte[] Read(string path, long limit)
        {
            var file = new FileInfo(path);
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 1 || file.Length > limit) throw new InvalidDataException("Invalid compact replay artifact.");
            for (var d = file.Directory; d is not null; d = d.Parent) if ((d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked compact replay ancestor.");
            return File.ReadAllBytes(file.FullName);
        }
        var data = Read(indexPath, 24 * 1024 * 1024); var comparisonBytes = Read(comparisonPath, 4 * 1024 * 1024);
        using var indexDoc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 32 }); using var comparisonDoc = JsonDocument.Parse(comparisonBytes);
        var index = indexDoc.RootElement; var comparison = comparisonDoc.RootElement;
        if (index.GetProperty("schema").GetString() != "hardwarebridge.csc-compact-dependencies/v1" || index.GetProperty("disposition").GetString() != "isolated-unqualified" ||
            index.GetProperty("priorInventorySha256").GetString() != inventorySha || index.GetProperty("graphSha256").GetString() != graphSha || index.GetProperty("cscAuditSha256").GetString() != cscSha ||
            index.GetProperty("comparisonSha256").GetString() != Hash(comparisonBytes) || comparison.GetProperty("schema").GetString() != "hardwarebridge.semantic-inventory-comparison/v1" ||
            comparison.GetProperty("disposition").GetString() != "diagnostic-unqualified" || comparison.GetProperty("priorInventorySha256").GetString() != inventorySha ||
            comparison.GetProperty("replayInventorySha256").GetString() != index.GetProperty("replayInventorySha256").GetString() ||
            comparison.GetProperty("differences").EnumerateObject().Any(p => p.Value.GetInt32() != 0))
            throw new InvalidDataException("Compact semantic replay identities or comparison differ.");
        return [new("csc-compact-dependencies", StudioArtifactKind.CandidateRunProvenance, "csc-compact-dependencies.json", data, Hash(data)),
            new("csc-semantic-comparison", StudioArtifactKind.CandidateRunProvenance, "semantic-comparison.json", comparisonBytes, Hash(comparisonBytes))];
    }

    public static IReadOnlyList<StudioSupplementArtifact> Load(string directory, string comparisonFile,
        string inventorySha, string graphSha, string cscSha)
    {
        directory = Path.GetFullPath(directory);
        for (var d = new DirectoryInfo(directory); d is not null; d = d.Parent)
            if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid semantic shard directory.");
        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        static byte[] Read(string path, long limit)
        {
            var file = new FileInfo(path);
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 1 || file.Length > limit)
                throw new InvalidDataException("Missing, linked or oversized semantic artifact: " + path);
            for (var d = file.Directory; d is not null; d = d.Parent)
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked semantic artifact ancestor.");
            return File.ReadAllBytes(path);
        }
        var indexBytes = Read(Path.Combine(directory, "semantic-index.json"), 4 * 1024 * 1024);
        var compareBytes = Read(comparisonFile, 4 * 1024 * 1024);
        using var indexDoc = JsonDocument.Parse(indexBytes); using var compareDoc = JsonDocument.Parse(compareBytes);
        var index = indexDoc.RootElement; var comparison = compareDoc.RootElement;
        if (index.GetProperty("schema").GetString() != "hardwarebridge.csc-semantic-shards/v1" ||
            index.GetProperty("disposition").GetString() != "isolated-unqualified" ||
            index.GetProperty("graphSha256").GetString() != graphSha || index.GetProperty("cscAuditSha256").GetString() != cscSha ||
            comparison.GetProperty("schema").GetString() != "hardwarebridge.semantic-inventory-comparison/v1" ||
            comparison.GetProperty("disposition").GetString() != "diagnostic-unqualified" ||
            comparison.GetProperty("priorInventorySha256").GetString() != inventorySha ||
            comparison.GetProperty("replayInventorySha256").GetString() != index.GetProperty("reportSha256").GetString())
            throw new InvalidDataException("Semantic observations cite different input identities.");
        var projects = index.GetProperty("projects").EnumerateArray().Select(p => p.GetProperty("project").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (projects.Count is < 1 or > 100 || projects.Count != index.GetProperty("projects").GetArrayLength()) throw new InvalidDataException("Invalid semantic projects.");
        var shards = index.GetProperty("shards"); if (shards.ValueKind != JsonValueKind.Array || shards.GetArrayLength() is < 1 or > 64) throw new InvalidDataException("Invalid semantic shard count.");
        var artifacts = new List<StudioSupplementArtifact>(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var identities = new HashSet<(string Project, string Symbol)>(); var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var shard in shards.EnumerateArray())
        {
            var name = shard.GetProperty("file").GetString()!;
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^semantic-types-[0-9]{3}\\.json$", System.Text.RegularExpressions.RegexOptions.CultureInvariant) || !names.Add(name))
                throw new InvalidDataException("Invalid or repeated semantic shard name.");
            var bytes = Read(Path.Combine(directory, name), 24 * 1024 * 1024);
            if (bytes.LongLength != shard.GetProperty("length").GetInt64() || Hash(bytes) != shard.GetProperty("sha256").GetString()) throw new InvalidDataException("Semantic shard digest differs: " + name);
            using var data = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 }); var root = data.RootElement;
            var project = root.GetProperty("project").GetString()!; var types = root.GetProperty("types");
            if (root.GetProperty("schema").GetString() != "hardwarebridge.csc-semantic-types/v1" || !projects.Contains(project) ||
                !string.Equals(project, shard.GetProperty("project").GetString(), StringComparison.OrdinalIgnoreCase) || types.GetArrayLength() != shard.GetProperty("typeCount").GetInt32())
                throw new InvalidDataException("Semantic shard metadata differs: " + name);
            covered.Add(project);
            foreach (var type in types.EnumerateArray())
            {
                var symbol = type.GetProperty("symbol").GetString();
                if (string.IsNullOrWhiteSpace(symbol) || !identities.Add((project.ToUpperInvariant(), symbol))) throw new InvalidDataException("Duplicate or invalid semantic type identity.");
            }
            artifacts.Add(new("csc-" + Path.GetFileNameWithoutExtension(name), StudioArtifactKind.CandidateRunProvenance, name, bytes, Hash(bytes)));
        }
        if (!covered.SetEquals(projects) || identities.Count != comparison.GetProperty("replayTypes").GetInt32()) throw new InvalidDataException("Semantic shards do not cover the compared projects and types.");
        artifacts.Add(new("csc-semantic-index", StudioArtifactKind.CandidateRunProvenance, "semantic-index.json", indexBytes, Hash(indexBytes)));
        artifacts.Add(new("csc-semantic-comparison", StudioArtifactKind.CandidateRunProvenance, "semantic-comparison.json", compareBytes, Hash(compareBytes)));
        return artifacts;
    }
}
