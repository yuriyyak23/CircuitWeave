using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Extracts source-located item-update facts from an existing static review without evaluating MSBuild.</summary>
internal static class CSharpHlsImportEffectCrosswalkV1
{
    private const int MaxReviewBytes = 32 * 1024 * 1024;
    private const int MaxEffects = 256;
    private const int MaxMetadataPerEffect = 128;
    private const int MaxMetadataTotal = 4096;
    private const string OutputSchema = "circuitweave.csharp-hls-import-effect-crosswalk/v1";

    private sealed record MetadataFact(string ElementPath, string Element, int Line, string? Condition,
        string? Text, IReadOnlyList<AttributeFact> Attributes);
    private sealed record ConditionFact(string ElementPath, string Element, int Line, string Condition);
    private sealed record AttributeFact(string Name, string Value);
    private sealed record Effect(string SourcePath, string SourceFileSha256, string OwnerProjectPath,
        string OwnerProjectSha256, int Line, string ItemType, string Selector, string? Condition,
        IReadOnlyList<ConditionFact> ConditionFacts, string ConditionResult, string MatchCardinality, string UpdateOrder, string PackageResolution,
        string PackageRestoreResult, string ReviewStatus, IReadOnlyList<AttributeFact> DirectAttributes,
        IReadOnlyList<MetadataFact> ChildMetadataFacts, string UnresolvedReason);
    private sealed record Crosswalk(string Schema, string ReviewSha256, string ReviewSchema,
        string ReviewStatus, string AdmissionStatus, bool EvaluationInvoked, bool CaptureProduced,
        bool ClosureComplete, int EffectCount, IReadOnlyList<Effect> Effects, IReadOnlyList<string> Limitations);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        MaxDepth = 32
    };

    public static int Run(string[] args)
    {
        try
        {
            Dictionary<string, string> options = ParseArgs(args);
            string inputPath = Path.GetFullPath(options["--review"]);
            string expectedSha = options["--review-sha256"];
            Require(IsSha(expectedSha), "--review-sha256 must be a 64-digit SHA-256.");
            byte[] reviewBytes = ReadBounded(inputPath, MaxReviewBytes);
            string actualSha = Sha(reviewBytes);
            Require(actualSha.Equals(expectedSha, StringComparison.OrdinalIgnoreCase), "Static review bytes differ from the external SHA-256 pin.");

            using JsonDocument document = JsonDocument.Parse(reviewBytes, new JsonDocumentOptions { MaxDepth = 32, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            RejectDuplicateProperties(document.RootElement, 0);
            JsonElement root = RequireObject(document.RootElement, "static review");
            string schema = GetString(root, "schema");
            Require(schema is "circuitweave.csharp-hls-import-review/v1" or "circuitweave.csharp-hls-import-review/v2", "Unsupported static review schema.");
            Require(GetString(root, "reviewStatus") == "Unreviewed" && GetString(root, "admissionStatus") == "NotAdmitted" &&
                GetBoolean(root, "evaluationInvoked") == false && GetBoolean(root, "captureProduced") == false &&
                GetBoolean(root, "closureComplete") == false,
                "Input review is promoted, evaluated, captured, or claims complete closure.");

            JsonElement facts = GetArray(root, "facts");
            JsonElement edges = GetArray(root, "unresolvedEdges");
            JsonElement inputs = GetArray(root, "inputs");
            JsonElement projects = GetArray(root, "projects");
            Dictionary<string, string> inputShaByOwner = ReadInputPins(inputs, projects);
            List<Effect> effects = [];
            HashSet<string> consumedEdges = new(StringComparer.Ordinal);
            int metadataTotal = 0;

            JsonElement[] factRows = facts.EnumerateArray().ToArray();
            foreach (JsonElement fact in factRows)
            {
                string element = GetString(fact, "element");
                string itemType = LocalName(element);
                if (itemType is not ("ProjectReference" or "PackageReference")) continue;
                JsonElement attrs = GetArray(fact, "attributes");
                string? selector = FindAttribute(attrs, "Update");
                if (selector is null) continue;
                Require(effects.Count < MaxEffects, "Static effect count exceeds bound.");

                string source = GetString(fact, "inputPath");
                string owner = GetString(fact, "ownerProjectPath");
                string ownerSha = GetString(fact, "ownerProjectSha256");
                int line = GetInt32(fact, "line");
                string edgeKind = itemType + "Update";
                JsonElement[] matchingEdges = edges.EnumerateArray().Where(edge =>
                    GetString(edge, "kind") == edgeKind && GetString(edge, "sourcePath") == source &&
                    GetString(edge, "ownerProjectPath") == owner &&
                    GetString(edge, "ownerProjectSha256").Equals(ownerSha, StringComparison.OrdinalIgnoreCase) &&
                    GetInt32(edge, "line") == line && GetString(edge, "expression") == selector).ToArray();
                Require(matchingEdges.Length == 1, "Update fact must have exactly one matching unresolved edge.");
                string edgeKey = EdgeKey(matchingEdges[0]);
                Require(consumedEdges.Add(edgeKey), "Multiple update facts map to one unresolved edge.");

                Require(inputShaByOwner.TryGetValue(InputKey(source, owner, ownerSha), out string? sourceSha),
                    "Update fact has no matching source input pin.");
                string elementPath = GetString(fact, "elementPath");
                string? condition = GetNullableString(fact, "condition");
                List<ConditionFact> conditionFacts = [];
                List<MetadataFact> childFacts = [];
                foreach (JsonElement child in factRows)
                {
                    if (GetString(child, "inputPath") != source || GetString(child, "ownerProjectPath") != owner ||
                        !GetString(child, "ownerProjectSha256").Equals(ownerSha, StringComparison.OrdinalIgnoreCase)) continue;
                    string childPath = GetString(child, "elementPath");
                    bool ancestorOrSelf = childPath == elementPath || elementPath.StartsWith(childPath + "/", StringComparison.Ordinal);
                    string? scopedCondition = GetNullableString(child, "condition");
                    if (ancestorOrSelf && scopedCondition is not null)
                    {
                        Require(conditionFacts.Count < MaxMetadataPerEffect && metadataTotal < MaxMetadataTotal,
                            "Update scope condition facts exceed bound.");
                        conditionFacts.Add(new ConditionFact(childPath, GetString(child, "element"), GetInt32(child, "line"), scopedCondition));
                        metadataTotal++;
                    }
                    if (!childPath.StartsWith(elementPath + "/", StringComparison.Ordinal)) continue;
                    Require(childFacts.Count < MaxMetadataPerEffect && metadataTotal < MaxMetadataTotal,
                        "Update child metadata facts exceed bound.");
                    JsonElement childAttrs = GetArray(child, "attributes");
                    childFacts.Add(new MetadataFact(childPath, GetString(child, "element"), GetInt32(child, "line"),
                        GetNullableString(child, "condition"), GetNullableString(child, "text"), ReadAttributes(childAttrs)));
                    metadataTotal++;
                }
                conditionFacts.Sort((a, b) =>
                {
                    int depth = a.ElementPath.Count(ch => ch == '/').CompareTo(b.ElementPath.Count(ch => ch == '/'));
                    return depth != 0 ? depth : StringComparer.Ordinal.Compare(a.ElementPath, b.ElementPath);
                });
                childFacts.Sort((a, b) => StringComparer.Ordinal.Compare(a.ElementPath, b.ElementPath));
                string unresolvedReason = GetString(matchingEdges[0], "reason");
                List<AttributeFact> directAttributes = ReadAttributes(attrs);
                effects.Add(new Effect(source, sourceSha!, owner, ownerSha, line, itemType, selector, condition,
                    conditionFacts, "Unknown", "Unknown", "Unknown", itemType == "PackageReference" ? "Unknown" : "NotApplicable",
                    itemType == "PackageReference" ? "Unknown" : "NotApplicable", "Unreviewed", directAttributes,
                    childFacts, unresolvedReason));
            }

            foreach (JsonElement edge in edges.EnumerateArray())
            {
                string kind = GetString(edge, "kind");
                if (kind is "ProjectReferenceUpdate" or "PackageReferenceUpdate")
                    Require(consumedEdges.Contains(EdgeKey(edge)), "An unresolved Update edge has no matching source fact.");
            }

            effects.Sort((a, b) =>
            {
                int path = StringComparer.Ordinal.Compare(a.SourcePath, b.SourcePath);
                if (path != 0) return path;
                int line = a.Line.CompareTo(b.Line);
                return line != 0 ? line : StringComparer.Ordinal.Compare(a.ItemType, b.ItemType);
            });
            Crosswalk output = new(OutputSchema, actualSha, schema, "Unreviewed", "NotAdmitted", false, false, false,
                effects.Count, effects,
                ["Static source facts only: no MSBuild evaluation, item matching, condition evaluation, update ordering, package restore, target execution, capture, or admission was performed.",
                 "Condition result, matching item cardinality, update order, package resolution, and resulting child globals remain Unknown."]);
            byte[] outputBytes = JsonSerializer.SerializeToUtf8Bytes(output, JsonOptions);
            Require(outputBytes.Length is > 0 and <= MaxReviewBytes, "Crosswalk report exceeds its output bound.");
            WriteNewFile(Path.GetFullPath(options["--output"]), outputBytes);
            Console.WriteLine(JsonSerializer.Serialize(new { schema = OutputSchema, status = "Unreviewed", admissionStatus = "NotAdmitted", code = "CWHLS3013", reviewSha256 = actualSha, effectCount = effects.Count, output = Path.GetFullPath(options["--output"]), evaluationInvoked = false, captureProduced = false }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException or OverflowException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admissionStatus = "NotAdmitted", code = "CWHLS3014", message = ex.Message, evaluationInvoked = false, captureProduced = false }));
            return 2;
        }
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        if (args.Length != 8 || args[0] != "csharp-hls" || args[1] != "review-import-effects")
            throw new ArgumentException("Usage: csharp-hls review-import-effects --review <review.json> --review-sha256 <external-sha256> --output <new-report.json>.");
        Dictionary<string, string> options = new(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (args[i] is not ("--review" or "--review-sha256" or "--output") || !options.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("Unknown or duplicate review-import-effects option.");
        }
        foreach (string required in new[] { "--review", "--review-sha256", "--output" })
            Require(options.ContainsKey(required), "Missing option " + required + ".");
        return options;
    }

    private static Dictionary<string, string> ReadInputPins(JsonElement inputs, JsonElement projects)
    {
        Dictionary<string, (string Sha256, int Bytes)> projectPins = new(StringComparer.Ordinal);
        foreach (JsonElement project in projects.EnumerateArray())
        {
            string path = GetString(project, "path"), sha = GetString(project, "sha256"); int bytes = GetInt32(project, "bytes");
            Require(IsSha(sha) && bytes is > 0 and <= 1024 * 1024, "Project row byte or SHA pin is invalid.");
            Require(projectPins.TryAdd(path, (sha.ToLowerInvariant(), bytes)), "Duplicate project path pin.");
        }
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        HashSet<string> seenProjectInputs = new(StringComparer.Ordinal);
        foreach (JsonElement input in inputs.EnumerateArray())
        {
            string path = GetString(input, "path"), owner = GetString(input, "ownerProjectPath"), ownerSha = GetString(input, "ownerProjectSha256");
            Require(projectPins.TryGetValue(owner, out (string Sha256, int Bytes) projectPin) &&
                projectPin.Sha256.Equals(ownerSha, StringComparison.OrdinalIgnoreCase), "Input owner is not a pinned project row.");
            int byteLength = GetInt32(input, "bytes");
            string inputSha = GetString(input, "sha256"), base64 = GetString(input, "base64");
            Require(byteLength is > 0 and <= 1024 * 1024 && IsSha(inputSha) && IsSha(ownerSha), "Input byte or SHA pin is invalid.");
            byte[] content;
            try { content = Convert.FromBase64String(base64); }
            catch (FormatException ex) { throw new InvalidDataException("Input base64 bytes are malformed.", ex); }
            Require(content.Length == byteLength && Sha(content).Equals(inputSha, StringComparison.OrdinalIgnoreCase),
                "Input base64 bytes do not match their source length/SHA pin.");
            if (GetString(input, "kind") == "Project")
            {
                Require(path == owner && projectPin.Bytes == byteLength && projectPin.Sha256.Equals(inputSha, StringComparison.OrdinalIgnoreCase),
                    "Project input bytes do not match the project row pin.");
                Require(seenProjectInputs.Add(owner), "Duplicate project source input row.");
            }
            string key = InputKey(path, owner, ownerSha);
            Require(!result.ContainsKey(key), "Duplicate source input pin row.");
            result.Add(key, inputSha.ToLowerInvariant());
        }
        Require(seenProjectInputs.SetEquals(projectPins.Keys), "A pinned project has no matching raw project input bytes.");
        return result;
    }

    private static List<AttributeFact> ReadAttributes(JsonElement attributes)
    {
        List<AttributeFact> result = [];
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonElement attr in attributes.EnumerateArray())
        {
            string name = GetString(attr, "name"), value = GetString(attr, "value");
            Require(names.Add(name), "Duplicate XML attribute in source fact.");
            result.Add(new(name, value));
        }
        return result;
    }

    private static string? FindAttribute(JsonElement attributes, string name)
    {
        string? value = null;
        foreach (JsonElement attribute in attributes.EnumerateArray())
        {
            if (GetString(attribute, "name") != name) continue;
            Require(value is null, "Duplicate Update attribute in source fact.");
            value = GetString(attribute, "value");
        }
        return value;
    }

    private static byte[] ReadBounded(string path, int maxBytes)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Review path must be absolute.");
        RejectReparse(path);
        FileInfo info = new FileInfo(path);
        if (!info.Exists || info.Length is < 1 || info.Length > maxBytes) throw new IOException("Review file is missing or exceeds its byte bound.");
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != info.Length) throw new IOException("Review file changed before read.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (bytes.LongLength != info.Length) throw new IOException("Review file changed during read.");
        return bytes;
    }

    private static void WriteNewFile(string path, byte[] bytes)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Output path must be absolute.");
        string? parent = Path.GetDirectoryName(path);
        if (parent is null || !Directory.Exists(parent)) throw new IOException("Output parent directory must exist.");
        RejectReparse(path);
        if (File.Exists(path) || Directory.Exists(path)) throw new IOException("Output must be a new file.");
        string temporary = Path.Combine(parent, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            File.Move(temporary, path, false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void RejectReparse(string path)
    {
        string full = Path.GetFullPath(path);
        string? current = full;
        while (current is not null)
        {
            if (File.Exists(current) || Directory.Exists(current))
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse path refused.");
            current = Path.GetDirectoryName(current);
        }
    }

    private static void RejectDuplicateProperties(JsonElement element, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Review JSON exceeds nesting bound.");
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                Require(names.Add(property.Name), "Duplicate JSON property.");
                RejectDuplicateProperties(property.Value, depth + 1);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) RejectDuplicateProperties(child, depth + 1);
    }

    private static JsonElement RequireObject(JsonElement value, string label) => value.ValueKind == JsonValueKind.Object ? value : throw new InvalidDataException(label + " must be an object.");
    private static JsonElement GetArray(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) && item.ValueKind == JsonValueKind.Array ? item : throw new InvalidDataException("Missing array " + name + ".");
    private static string GetString(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) && item.ValueKind == JsonValueKind.String ? item.GetString()! : throw new InvalidDataException("Missing string " + name + ".");
    private static string? GetNullableString(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) ? item.ValueKind switch { JsonValueKind.String => item.GetString(), JsonValueKind.Null => null, _ => throw new InvalidDataException("Invalid nullable string " + name + ".") } : throw new InvalidDataException("Missing nullable string " + name + ".");
    private static bool GetBoolean(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) && (item.ValueKind is JsonValueKind.True or JsonValueKind.False) ? item.GetBoolean() : throw new InvalidDataException("Missing boolean " + name + ".");
    private static int GetInt32(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) && item.TryGetInt32(out int number) ? number : throw new InvalidDataException("Missing integer " + name + ".");
    private static string LocalName(string name) { int close = name.LastIndexOf('}'); return close >= 0 ? name[(close + 1)..] : name; }
    private static string InputKey(string path, string owner, string ownerSha) => path + "\n" + owner + "\n" + ownerSha.ToUpperInvariant();
    private static string EdgeKey(JsonElement edge) => string.Join("\n", GetString(edge, "ownerProjectPath"), GetString(edge, "ownerProjectSha256"), GetString(edge, "sourcePath"), GetInt32(edge, "line").ToString(System.Globalization.CultureInfo.InvariantCulture), GetString(edge, "kind"), GetString(edge, "expression"));
    private static bool IsSha(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
}
