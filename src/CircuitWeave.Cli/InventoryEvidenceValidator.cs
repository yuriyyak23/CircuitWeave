using System.Security.Cryptography;
using System.Text.Json;
using HybridCPU.Compiler.HardwareBridge.Hwir;

namespace CircuitWeave.Cli;

/// <summary>Checks an unqualified inventory against its cited captured inputs, never hardware correctness.</summary>
internal static class InventoryEvidenceValidator
{
    private const int MaxReport = 128 * 1024 * 1024;
    private const int MaxMetadata = 32 * 1024 * 1024;
    private const long MaxInputFile = 128L * 1024 * 1024;
    private const int MaxFiles = 20_000;

    internal static byte[] ValidateAndAnnotate(byte[] indexBytes, string reportPath, string capturePath, string graphPath, string? importsPath = null, string? cscCrosscheckPath = null)
    {
        byte[] reportBytes = Read(reportPath, MaxReport);
        byte[] captureBytes = Read(capturePath, MaxMetadata);
        byte[] graphBytes = Read(graphPath, MaxMetadata);
        using JsonDocument index = JsonDocument.Parse(indexBytes);
        using JsonDocument report = JsonDocument.Parse(reportBytes, new JsonDocumentOptions { MaxDepth = 64 });
        using JsonDocument capture = JsonDocument.Parse(captureBytes.AsMemory().Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? captureBytes.AsMemory(3) : captureBytes);
        using JsonDocument graph = JsonDocument.Parse(graphBytes);
        JsonElement i = index.RootElement; JsonElement r = report.RootElement; JsonElement c = capture.RootElement; JsonElement g = graph.RootElement;
        if (i.TryGetProperty("captureVerification", out _) || i.TryGetProperty("capturedSourceFiles", out _) || i.TryGetProperty("generatedSourceFiles", out _) || i.TryGetProperty("msbuildImports", out _) || i.TryGetProperty("bridgeModelInventory", out _) ||
            i.GetProperty("semanticReportSha256").GetString() != Sha(reportBytes) ||
            r.GetProperty("schema").GetString() != "hardwarebridge.semantic-inventory/v1" ||
            r.GetProperty("disposition").GetString() != "incomplete-unqualified" ||
            c.GetProperty("schema").GetString() != "circuitweave.msbuild-source-byte-inventory.v1" ||
            g.GetProperty("schema").GetString() != "hardwarebridge.msbuild-project-graph/v1" ||
            r.GetProperty("sourceInventorySha256").GetString() != Sha(captureBytes) ||
            r.GetProperty("projectGraphSha256").GetString() != Sha(graphBytes) ||
            g.GetProperty("rootInventorySha256").GetString() != Sha(captureBytes) ||
            i.GetProperty("project").GetString() != c.GetProperty("project").GetString() ||
            r.GetProperty("project").GetString() != c.GetProperty("project").GetString() ||
            i.GetProperty("configuration").GetString() != c.GetProperty("properties").GetProperty("Configuration").GetString())
            throw new InvalidDataException("Inventory/report/capture/project-graph identities differ.");

        JsonElement types = r.GetProperty("types"); JsonElement symbols = i.GetProperty("symbols");
        if (types.ValueKind != JsonValueKind.Array || symbols.ValueKind != JsonValueKind.Array ||
            types.GetArrayLength() != symbols.GetArrayLength() || types.GetArrayLength() > 100_000)
            throw new InvalidDataException("Inventory does not contain the report's complete symbol projection.");
        int count = 0;
        foreach (JsonElement symbol in symbols.EnumerateArray())
        {
            JsonElement type = types[count++];
            foreach (string? field in new[] { "symbol", "assembly", "kind", "namespace", "containingType", "coverage" })
                if (!JsonElement.DeepEquals(symbol.GetProperty(field), type.GetProperty(field)))
                    throw new InvalidDataException("Inventory symbol differs from semantic report: " + field);
            foreach (string? field in new[] { "metadataName", "accessibility", "attributes", "dependencies" })
                if (symbol.TryGetProperty(field, out JsonElement extended) && !JsonElement.DeepEquals(extended, type.GetProperty(field)))
                    throw new InvalidDataException("Inventory type metadata differs from semantic report: " + field);
            JsonElement parts = symbol.GetProperty("declarations"); JsonElement sourceParts = type.GetProperty("declarations");
            JsonElement members = symbol.GetProperty("members"); JsonElement sourceMembers = type.GetProperty("members");
            if (parts.GetArrayLength() != sourceParts.GetArrayLength() || members.GetArrayLength() != sourceMembers.GetArrayLength())
                throw new InvalidDataException("Inventory member or declaration count differs from report.");
            for (int n = 0; n < parts.GetArrayLength(); n++)
            {
                if (!JsonElement.DeepEquals(parts[n].GetProperty("location"), sourceParts[n].GetProperty("location")) ||
                    !JsonElement.DeepEquals(parts[n].GetProperty("memberIds"), sourceParts[n].GetProperty("memberIds")))
                    throw new InvalidDataException("Inventory declaration differs from semantic report.");
                foreach (string? field in new[] { "modifiers", "attributes" })
                    if (parts[n].TryGetProperty(field, out JsonElement extended) && !JsonElement.DeepEquals(extended, sourceParts[n].GetProperty(field)))
                        throw new InvalidDataException("Inventory declaration metadata differs from semantic report: " + field);
            }
            for (int n = 0; n < members.GetArrayLength(); n++)
            {
                if (!JsonElement.DeepEquals(members[n].GetProperty("id"), sourceMembers[n].GetProperty("id")) ||
                    !JsonElement.DeepEquals(members[n].GetProperty("kind"), sourceMembers[n].GetProperty("kind")) ||
                    !JsonElement.DeepEquals(members[n].GetProperty("locations"), sourceMembers[n].GetProperty("locations")) ||
                    members[n].GetProperty("observedDependencyCount").GetInt32() != sourceMembers[n].GetProperty("dependencies").GetArrayLength())
                    throw new InvalidDataException("Inventory member differs from semantic report.");
                foreach (string? field in new[] { "symbol", "accessibility", "isStatic", "attributes" })
                    if (members[n].TryGetProperty(field, out JsonElement extended) && !JsonElement.DeepEquals(extended, sourceMembers[n].GetProperty(field)))
                        throw new InvalidDataException("Inventory member metadata differs from semantic report: " + field);
            }
        }

        ValidateObservedPaths(i, r);
        BridgeHwirModelInventorySummary bridgeModel = BridgeHwirModelInventory.Capture(indexBytes);
        Dictionary<string, (string Hash, long Length)> observed = new Dictionary<string, (string Hash, long Length)>(StringComparer.OrdinalIgnoreCase);
        void CheckFile(string path, string expected, long? expectedLength)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || expected.Length != 64)
                throw new InvalidDataException("Invalid captured file identity.");
            string full = Path.GetFullPath(path);
            FileInfo info = new FileInfo(full);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > MaxInputFile ||
                expectedLength is not null && info.Length != expectedLength)
                throw new InvalidDataException("Captured file missing, linked, changed size or oversized: " + full);
            if (observed.TryGetValue(full, out (string Hash, long Length) previous))
            {
                if (previous.Hash != expected || expectedLength is not null && previous.Length != expectedLength)
                    throw new InvalidDataException("Conflicting captured identities: " + full);
                return;
            }
            if (observed.Count >= MaxFiles) throw new InvalidDataException("Captured input count exceeds budget.");
            using FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
            string actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (actual != expected) throw new InvalidDataException("Captured file bytes changed: " + full);
            observed.Add(full, (actual, stream.Length));
        }
        HashSet<string> sourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasRootProjectIdentity = c.TryGetProperty("projectSha256", out JsonElement rootProjectHash);
        if (hasRootProjectIdentity)
        {
            if (rootProjectHash.ValueKind != JsonValueKind.String || rootProjectHash.GetString() is not { } expectedProjectHash)
                throw new InvalidDataException("Invalid root project identity.");
            CheckFile(c.GetProperty("project").GetString()!, expectedProjectHash, null);
        }
        JsonElement captured = c.GetProperty("files"); JsonElement reported = r.GetProperty("files");
        if (captured.GetArrayLength() != reported.GetArrayLength()) throw new InvalidDataException("Reported root source count differs.");
        int nfile = 0;
        foreach (JsonElement file in captured.EnumerateArray())
        {
            JsonElement reportedFile = reported[nfile++];
            foreach (string? field in new[] { "path", "sha256", "length" })
                if (!JsonElement.DeepEquals(file.GetProperty(field), reportedFile.GetProperty(field)))
                    throw new InvalidDataException("Reported source snapshot differs.");
            if (file.GetProperty("status").GetString() != "captured") throw new InvalidDataException("Source not captured.");
            CheckFile(file.GetProperty("path").GetString()!, file.GetProperty("sha256").GetString()!, file.GetProperty("length").GetInt64());
            if (!sourcePaths.Add(Path.GetFullPath(file.GetProperty("path").GetString()!)))
                throw new InvalidDataException("Duplicate source path in root capture.");
        }
        HashSet<string> rootSourcePaths = new HashSet<string>(sourcePaths, StringComparer.OrdinalIgnoreCase);
        HashSet<string> projectPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(c.GetProperty("project").GetString()!) };
        foreach (JsonElement project in g.GetProperty("projects").EnumerateArray())
        {
            string projectPath = project.GetProperty("project").GetString()!;
            if (!projectPaths.Add(Path.GetFullPath(projectPath))) throw new InvalidDataException("Duplicate project path in graph.");
            CheckFile(projectPath, project.GetProperty("projectSha256").GetString()!, null);
            HashSet<string> projectSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement file in project.GetProperty("files").EnumerateArray())
            {
                CheckFile(file.GetProperty("path").GetString()!, file.GetProperty("sha256").GetString()!, file.GetProperty("length").GetInt64());
                string sourcePath = Path.GetFullPath(file.GetProperty("path").GetString()!);
                if (!projectSources.Add(sourcePath)) throw new InvalidDataException("Duplicate source path in reference graph project.");
                sourcePaths.Add(sourcePath);
            }
        }
        string? importsDigest = null;
        byte[]? importsReportBytes = null;
        int? importsChecked = null;
        int? importProjectsChecked = null;
        int? importFileOccurrences = null;
        if (importsPath is not null)
        {
            if (!hasRootProjectIdentity) throw new InvalidDataException("Import evidence requires captured root project identity.");
            byte[] importBytes = Read(importsPath, MaxMetadata);
            using JsonDocument importDoc = JsonDocument.Parse(importBytes);
            JsonElement evidence = importDoc.RootElement;
            string importsSchema = evidence.GetProperty("schema").GetString()!;
            bool captureBoundProperties = importsSchema == "hardwarebridge.msbuild-import-graph/v2";
            int CheckImportEvaluation(JsonElement imports, string projectPath, JsonElement props, JsonElement expectedFiles, bool isRoot)
            {
                if (imports.GetProperty("schema").GetString() != "hardwarebridge.msbuild-import-inventory/v1" ||
                    imports.GetProperty("disposition").GetString() != "evaluation-only-unqualified" ||
                    !string.Equals(imports.GetProperty("project").GetString(), projectPath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("MSBuild import inventory identity differs from capture.");
                foreach ((string? left, string? right) in new[] { ("configuration", "Configuration"), ("targetFramework", "TargetFramework"),
                    ("defineConstants", "DefineConstants"), ("langVersion", "LangVersion") })
                    if (imports.GetProperty(left).GetString() != props.GetProperty(right).GetString())
                        throw new InvalidDataException("MSBuild import evaluation properties differ from capture: " + right);
                if (isRoot)
                {
                    string capturedHooks = props.TryGetProperty("EnableInternalTestHooks", out JsonElement hooks)
                        ? hooks.GetString() ?? string.Empty : string.Empty;
                    if (imports.GetProperty("enableInternalTestHooks").GetString() != capturedHooks)
                        throw new InvalidDataException("MSBuild root test-hook property differs from capture.");
                }
                Dictionary<string, JsonElement> expectedByPath = expectedFiles.EnumerateArray().ToDictionary(
                    x => Path.GetFullPath(x.GetProperty("path").GetString()!), x => x, StringComparer.OrdinalIgnoreCase);
                if (expectedByPath.Count != expectedFiles.GetArrayLength())
                    throw new InvalidDataException("Duplicate source path in captured Csc input list.");
                HashSet<string> expectedSources = expectedByPath.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                string[] compilePaths = imports.GetProperty("compileFiles").EnumerateArray().Select(x => Path.GetFullPath(x.GetString()!)).ToArray();
                HashSet<string> evaluatedSources = compilePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (compilePaths.Length != evaluatedSources.Count || !evaluatedSources.IsSubsetOf(expectedSources))
                    throw new InvalidDataException("MSBuild import evaluation Compile list contains duplicate or uncaptured sources.");
                if (captureBoundProperties)
                {
                    JsonElement generatedCscInputs = imports.GetProperty("cscGeneratedInputs");
                    if (generatedCscInputs.ValueKind != JsonValueKind.Array)
                        throw new InvalidDataException("Capture-bound import graph omits Csc inputs introduced by targets.");
                    HashSet<string> reportedGenerated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (JsonElement generated in generatedCscInputs.EnumerateArray())
                    {
                        string path = Path.GetFullPath(generated.GetProperty("path").GetString()!);
                        if (!reportedGenerated.Add(path) || evaluatedSources.Contains(path) || !expectedByPath.TryGetValue(path, out JsonElement expected) ||
                            generated.GetProperty("length").GetInt64() != expected.GetProperty("length").GetInt64() ||
                            generated.GetProperty("sha256").GetString() != expected.GetProperty("sha256").GetString() ||
                            generated.GetProperty("reason").GetString() != "captured-csc-input-not-present-in-target-free-evaluation")
                            throw new InvalidDataException("Target-produced Csc input identity differs from the matched capture.");
                        CheckFile(path, generated.GetProperty("sha256").GetString()!, generated.GetProperty("length").GetInt64());
                    }
                    if (!reportedGenerated.SetEquals(expectedSources.Except(evaluatedSources, StringComparer.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Target-produced Csc inputs do not close the captured source set.");
                }
                else if (compilePaths.Length != expectedSources.Count || !expectedSources.SetEquals(evaluatedSources))
                    throw new InvalidDataException("MSBuild import evaluation Compile list differs from capture.");
                JsonElement importFiles = imports.GetProperty("files");
                if (importFiles.ValueKind != JsonValueKind.Array || importFiles.GetArrayLength() is < 1 or > 4096)
                    throw new InvalidDataException("MSBuild import count is invalid.");
                HashSet<string> importPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsonElement file in importFiles.EnumerateArray())
                {
                    string path = file.GetProperty("path").GetString()!;
                    if (!importPaths.Add(Path.GetFullPath(path))) throw new InvalidDataException("Duplicate MSBuild import path.");
                    CheckFile(path, file.GetProperty("sha256").GetString()!, file.GetProperty("length").GetInt64());
                }
                if (!importPaths.Contains(Path.GetFullPath(projectPath))) throw new InvalidDataException("MSBuild import inventory omits project.");
                return importFiles.GetArrayLength();
            }
            if (importsSchema is "hardwarebridge.msbuild-import-graph/v1" or "hardwarebridge.msbuild-import-graph/v2")
            {
                if (evidence.GetProperty("disposition").GetString() != (captureBoundProperties
                        ? "evaluation-with-captured-csc-properties-unqualified"
                        : "independent-evaluations-unqualified") ||
                    evidence.GetProperty("projectGraphSha256").GetString() != Sha(graphBytes) ||
                    captureBoundProperties && evidence.GetProperty("sourceCaptureSha256").GetString() != Sha(captureBytes))
                    throw new InvalidDataException("MSBuild import graph identity differs from project graph.");
                importsChecked = CheckImportEvaluation(evidence.GetProperty("root"), c.GetProperty("project").GetString()!, c.GetProperty("properties"), c.GetProperty("files"), true);
                Dictionary<string, JsonElement> expectedProjects = g.GetProperty("projects").EnumerateArray().ToDictionary(
                    p => Path.GetFullPath(p.GetProperty("project").GetString()!), p => p, StringComparer.OrdinalIgnoreCase);
                JsonElement referenced = evidence.GetProperty("projects");
                if (referenced.ValueKind != JsonValueKind.Array || referenced.GetArrayLength() != expectedProjects.Count)
                    throw new InvalidDataException("MSBuild import graph does not cover all captured projects.");
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int total = importsChecked.Value;
                foreach (JsonElement reference in referenced.EnumerateArray())
                {
                    string path = Path.GetFullPath(reference.GetProperty("project").GetString()!);
                    if (!seen.Add(path) || !expectedProjects.TryGetValue(path, out JsonElement baseline))
                        throw new InvalidDataException("Unknown or duplicate evaluated project imports.");
                    total += CheckImportEvaluation(reference, path, baseline.GetProperty("properties"), baseline.GetProperty("files"), false);
                }
                importProjectsChecked = seen.Count + 1;
                importFileOccurrences = total;
            }
            else importsChecked = CheckImportEvaluation(evidence, c.GetProperty("project").GetString()!, c.GetProperty("properties"), c.GetProperty("files"), true);
            importsDigest = Sha(importBytes);
            importsReportBytes = importBytes;
        }
        string? cscCrosscheckDigest = null;
        int? cscSourceCount = null;
        int? cscGeneratedSourceCount = cscCrosscheckPath is null ? null : 0;
        if (cscCrosscheckPath is not null)
        {
            byte[] cscBytes = Read(cscCrosscheckPath, MaxMetadata);
            using JsonDocument cscDoc = JsonDocument.Parse(cscBytes, new JsonDocumentOptions { MaxDepth = 16 });
            JsonElement csc = cscDoc.RootElement;
            if (csc.GetProperty("schema").GetString() != "circuitweave.captured-csc-argv-crosscheck/v1" ||
                csc.GetProperty("result").GetString() != "PASS" ||
                csc.GetProperty("sourceCaptureSha256").GetString() != Sha(captureBytes) ||
                csc.GetProperty("rootSourcesMatchedToCsc").GetBoolean() != true ||
                csc.GetProperty("currentRootSourceByteHashesMatched").GetInt32() != captured.GetArrayLength())
                throw new InvalidDataException("Captured Csc crosscheck identity differs from source capture.");
            JsonElement cscSources = csc.GetProperty("sources");
            if (cscSources.ValueKind != JsonValueKind.Array || cscSources.GetArrayLength() != csc.GetProperty("csharpSourceArgumentCount").GetInt32() ||
                cscSources.GetArrayLength() > MaxFiles)
                throw new InvalidDataException("Captured Csc source set is incomplete or over budget.");
            HashSet<string> cscPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement source in cscSources.EnumerateArray())
            {
                string path = Path.GetFullPath(source.GetProperty("path").GetString()!);
                if (!cscPaths.Add(path)) throw new InvalidDataException("Duplicate Csc source path.");
                CheckFile(path, source.GetProperty("sha256").GetString()!, source.GetProperty("length").GetInt64());
            }
            if (!rootSourcePaths.IsSubsetOf(cscPaths) || cscPaths.Count - rootSourcePaths.Count != csc.GetProperty("additionalGeneratedSourceCount").GetInt32() ||
                csc.GetProperty("generatedSourcesMatchBuildOutputManifest").GetBoolean() != true)
                throw new InvalidDataException("Csc source closure differs from captured root sources.");
            string manifestPath = csc.GetProperty("buildOutputManifestPath").GetString()!;
            CheckFile(manifestPath, csc.GetProperty("buildOutputManifestSha256").GetString()!, null);
            using JsonDocument buildManifest = JsonDocument.Parse(Read(manifestPath, MaxMetadata));
            Dictionary<string, JsonElement> manifestSources = buildManifest.RootElement.GetProperty("files").EnumerateArray().ToDictionary(
                f => Path.GetFullPath(Path.Combine(buildManifest.RootElement.GetProperty("root").GetString()!, f.GetProperty("path").GetString()!)),
                f => f, StringComparer.OrdinalIgnoreCase);
            foreach (string path in cscPaths.Except(rootSourcePaths, StringComparer.OrdinalIgnoreCase))
            {
                if (!manifestSources.TryGetValue(path, out JsonElement generated) ||
                    generated.GetProperty("sha256").GetString() != cscSources.EnumerateArray().Single(s => string.Equals(Path.GetFullPath(s.GetProperty("path").GetString()!), path, StringComparison.OrdinalIgnoreCase)).GetProperty("sha256").GetString())
                    throw new InvalidDataException("Additional Csc source is not pinned by the build output manifest.");
                cscGeneratedSourceCount++;
            }
            cscSourceCount = cscSources.GetArrayLength();
            cscCrosscheckDigest = Sha(cscBytes);
        }
        List<(string Path, string Sha256, long Length, string Generator, string HintName)> generatedSources = new List<(string Path, string Sha256, long Length, string Generator, string HintName)>();
        if (r.TryGetProperty("generatorProvenance", out JsonElement generator) && generator.ValueKind == JsonValueKind.Object)
        {
            bool hasGeneratorPath = generator.TryGetProperty("path", out JsonElement generatorPath);
            bool hasGeneratorSha = generator.TryGetProperty("sha256", out JsonElement generatorSha);
            bool hasSingleGenerator = hasGeneratorPath && hasGeneratorSha;
            if (hasGeneratorPath != hasGeneratorSha) throw new InvalidDataException("Generated source generator path/hash pair is incomplete.");
            bool hasAnalyzerSet = generator.TryGetProperty("analyzers", out JsonElement analyzers);
            if (!hasSingleGenerator && !hasAnalyzerSet) throw new InvalidDataException("Generated source provenance has no pinned generator input.");
            if (hasSingleGenerator) CheckFile(generatorPath.GetString()!, generatorSha.GetString()!, null);
            if (hasAnalyzerSet)
            {
                if (analyzers.ValueKind != JsonValueKind.Array || analyzers.GetArrayLength() is < 1 or > 128)
                    throw new InvalidDataException("Generated source analyzer set is invalid.");
                HashSet<string> analyzerPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsonElement analyzer in analyzers.EnumerateArray())
                {
                    string path = analyzer.GetProperty("path").GetString() ?? "";
                    if (!analyzerPaths.Add(Path.GetFullPath(path))) throw new InvalidDataException("Duplicate generated source analyzer path.");
                    CheckFile(path, analyzer.GetProperty("sha256").GetString()!, null);
                    JsonElement names = analyzer.GetProperty("generators");
                    if (names.ValueKind != JsonValueKind.Array || names.GetArrayLength() > 64 ||
                        names.EnumerateArray().Any(name => name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString())))
                        throw new InvalidDataException("Generated source analyzer identity is invalid.");
                }
            }
            JsonElement generated = generator.GetProperty("generated");
            if (generated.ValueKind != JsonValueKind.Array || generated.GetArrayLength() > 5000)
                throw new InvalidDataException("Generated source count exceeds limit.");
            HashSet<string> generatedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement source in generated.EnumerateArray())
            {
                string path = source.GetProperty("path").GetString() ?? "";
                string sourceGenerator = source.GetProperty("generator").GetString() ?? "";
                string hint = source.GetProperty("hintName").GetString() ?? "";
                if (!SafeGeneratedPath(path) || !generatedPaths.Add(path) || sourceGenerator.Length is < 1 or > 4096 || hint.Length is < 1 or > 4096 ||
                    sourceGenerator.Any(char.IsControl) || hint.Any(char.IsControl))
                    throw new InvalidDataException("Invalid generated source identity.");
                string text = source.GetProperty("text").GetString() ?? throw new InvalidDataException("Missing generated source text.");
                byte[] data = new System.Text.UTF8Encoding(false, true).GetBytes(text);
                string hash = source.GetProperty("sha256").GetString() ?? "";
                if (data.Length > 2 * 1024 * 1024 || Sha(data) != hash)
                    throw new InvalidDataException("Generated source bytes do not match report identity.");
                generatedSources.Add((path, hash, data.Length, sourceGenerator, hint));
            }
        }
        // Framework metadata were used by this compiler process; verify the actual images too.
        foreach (JsonElement reference in r.GetProperty("runtimeMetadataReferences").EnumerateArray())
            CheckFile(reference.GetProperty("path").GetString()!, reference.GetProperty("sha256").GetString()!, null);

        using MemoryStream output = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(output))
        {
            writer.WriteStartObject();
            foreach (JsonProperty property in i.EnumerateObject()) property.WriteTo(writer);
            writer.WritePropertyName("bridgeModelInventory");
            JsonSerializer.Serialize(writer, new { schema = bridgeModel.Schema, disposition = bridgeModel.Disposition,
                sourceIndexSha256 = bridgeModel.SourceIndexSha256, semanticReportSha256 = bridgeModel.SemanticReportSha256,
                types = bridgeModel.Types, classes = bridgeModel.Classes, structs = bridgeModel.Structs,
                interfaces = bridgeModel.Interfaces, enums = bridgeModel.Enums, delegates = bridgeModel.Delegates,
                declarations = bridgeModel.Declarations, members = bridgeModel.Members });
            if (importsReportBytes is not null)
            {
                using JsonDocument imported = JsonDocument.Parse(importsReportBytes);
                writer.WritePropertyName("msbuildImports");
                imported.RootElement.WriteTo(writer);
            }
            writer.WritePropertyName("capturedSourceFiles");
            writer.WriteStartArray();
            foreach (string? path in sourcePaths.OrderBy(p => p, StringComparer.Ordinal))
            {
                (string Hash, long Length) identity = observed[path];
                writer.WriteStartObject();
                writer.WriteString("path", path);
                writer.WriteString("sha256", identity.Hash);
                writer.WriteNumber("length", identity.Length);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            if (generatedSources.Count > 0)
            {
                writer.WriteStartObject("generatedSourceProvenance");
                foreach (string? field in new[] { "path", "sha256", "manifestSha256", "status" })
                {
                    string? value = generator.GetProperty(field).GetString();
                    if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 || value.Any(char.IsControl))
                        throw new InvalidDataException("Invalid generated source provenance: " + field);
                    if (field == "manifestSha256" && (value.Length != 64 || value.Any(c => !char.IsAsciiHexDigit(c))))
                        throw new InvalidDataException("Invalid generator manifest digest.");
                    writer.WriteString(field, value);
                }
                writer.WriteEndObject();
                writer.WriteStartArray("generatedSourceFiles");
                foreach ((string Path, string Sha256, long Length, string Generator, string HintName) file in generatedSources.OrderBy(x => x.Path, StringComparer.Ordinal))
                    JsonSerializer.Serialize(writer, new { path = file.Path, sha256 = file.Sha256, length = file.Length, generator = file.Generator, hintName = file.HintName });
                writer.WriteEndArray();
            }
            writer.WritePropertyName("captureVerification");
            JsonSerializer.Serialize(writer, new {
                schema = "circuitweave.source-capture-check/v1", status = "producer-reported-listed-inputs-match",
                semanticReportSha256 = Sha(reportBytes), sourceCaptureSha256 = Sha(captureBytes), projectGraphSha256 = Sha(graphBytes),
                checkedFiles = observed.Count,
                sourceReachabilityEvidence = i.TryGetProperty("sourceReachability", out JsonElement sourceReachability) &&
                    sourceReachability.TryGetProperty("evidenceMode", out JsonElement reachabilityMode) && reachabilityMode.GetString() == "exact-report-v1"
                    ? "producer-checked-semantic-report" : null,
                metadataReferenceMode = "executing-runtime",
                metadataReferenceCount = r.GetProperty("runtimeMetadataReferences").GetArrayLength(),
                rootProject = hasRootProjectIdentity ? "matched" : "not-captured",
                importInventorySha256 = importsDigest, checkedImports = importsChecked,
                checkedImportProjects = importProjectsChecked, importFileOccurrences,
                cscCrosscheckSha256 = cscCrosscheckDigest, checkedCscSources = cscSourceCount, checkedCscGeneratedSources = cscGeneratedSourceCount,
                scope = "Captured listed files matched at publication; MSBuild evaluation, imports, generator closure, later freshness and hardware correctness are not verified."
            });
            writer.WriteEndObject();
        }
        if (output.Length > MaxMetadata) throw new InvalidDataException("Annotated source inventory exceeds artifact budget.");
        return output.ToArray();
    }

    internal static void ValidateDependencies(byte[] indexBytes, string reportPath)
    {
        byte[] reportBytes = Read(reportPath, MaxReport);
        using JsonDocument report = JsonDocument.Parse(reportBytes, new JsonDocumentOptions { MaxDepth = 64 });
        using JsonDocument index = JsonDocument.Parse(indexBytes, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = index.RootElement;
        if (root.GetProperty("schema").GetString() != "circuitweave.source-dependency-index/v1" ||
            root.GetProperty("disposition").GetString() != "incomplete-unqualified" ||
            root.GetProperty("semanticReportSha256").GetString() != Sha(reportBytes))
            throw new InvalidDataException("Dependency index identity differs from report.");
        JsonElement strings = root.GetProperty("strings"); JsonElement members = root.GetProperty("members");
        if (strings.GetArrayLength() > 1_000_000 || members.GetArrayLength() > 100_000)
            throw new InvalidDataException("Dependency index exceeds limits.");
        string Text(JsonElement number)
        {
            int n = number.GetInt32();
            if (n < 0 || n >= strings.GetArrayLength()) throw new InvalidDataException("Invalid dependency string index.");
            return strings[n].GetString() ?? throw new InvalidDataException("Invalid dependency string.");
        }
        int indexMember = 0; int edgeCount = 0;
        foreach (JsonElement type in report.RootElement.GetProperty("types").EnumerateArray())
        foreach (JsonElement member in type.GetProperty("members").EnumerateArray())
        {
                JsonElement sourceEdges = member.GetProperty("dependencies");
            if (sourceEdges.GetArrayLength() == 0) continue;
            if (indexMember >= members.GetArrayLength()) throw new InvalidDataException("Missing dependency member.");
                JsonElement row = members[indexMember++];
            if (row.GetArrayLength() != 4 || Text(row[0]) != type.GetProperty("assembly").GetString() ||
                Text(row[1]) != type.GetProperty("symbol").GetString() || Text(row[2]) != member.GetProperty("id").GetString() ||
                row[3].GetArrayLength() != sourceEdges.GetArrayLength()) throw new InvalidDataException("Dependency member differs from report.");
            for (int n = 0; n < sourceEdges.GetArrayLength(); n++)
            {
                    JsonElement edge = row[3][n]; JsonElement original = sourceEdges[n]; JsonElement loc = original.GetProperty("firstLocation");
                if (edge.GetArrayLength() != 9 || Text(edge[0]) != original.GetProperty("kind").GetString() ||
                    Text(edge[1]) != original.GetProperty("target").GetString() || Text(edge[2]) != original.GetProperty("targetDisplay").GetString() ||
                    Text(edge[3]) != original.GetProperty("targetAssembly").GetString() || Text(edge[4]) != loc.GetProperty("file").GetString() ||
                    edge[5].GetInt32() != loc.GetProperty("startLine").GetInt32() || edge[6].GetInt32() != loc.GetProperty("startColumn").GetInt32() ||
                    edge[7].GetInt32() != loc.GetProperty("endLine").GetInt32() || edge[8].GetInt32() != loc.GetProperty("endColumn").GetInt32())
                    throw new InvalidDataException("Dependency edge differs from report.");
                edgeCount++;
            }
        }
        if (indexMember != members.GetArrayLength() || edgeCount != root.GetProperty("edgeCount").GetInt32())
            throw new InvalidDataException("Dependency index is incomplete or contains extra records.");
    }

    internal static byte[] CreateCapturedSources(byte[] annotatedInventory, string reportPath)
    {
        using JsonDocument inventory = JsonDocument.Parse(annotatedInventory);
        using MemoryStream output = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(output))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "circuitweave.captured-sources/v1");
            writer.WriteString("inventorySha256", Sha(annotatedInventory));
            writer.WriteStartArray("files");
            foreach (JsonElement file in inventory.RootElement.GetProperty("capturedSourceFiles").EnumerateArray())
            {
                string path = file.GetProperty("path").GetString()!;
                long length = file.GetProperty("length").GetInt64();
                string expected = file.GetProperty("sha256").GetString()!;
                if (length > 2 * 1024 * 1024) throw new InvalidDataException("Captured source exceeds preview budget: " + path);
                byte[] data = Read(path, 2 * 1024 * 1024, allowEmpty: true);
                if (data.LongLength != length || Sha(data) != expected)
                    throw new InvalidDataException("Captured source changed before publication: " + path);
                writer.WriteStartObject();
                writer.WriteString("path", path);
                writer.WriteBase64String("bytes", data);
                writer.WriteEndObject();
                if (output.Length > MaxMetadata) throw new InvalidDataException("Captured sources exceed artifact budget.");
            }
            writer.WriteEndArray();
            if (inventory.RootElement.TryGetProperty("generatedSourceFiles", out JsonElement generatedFiles))
            {
                byte[] reportBytes = Read(reportPath, MaxReport);
                if (Sha(reportBytes) != inventory.RootElement.GetProperty("semanticReportSha256").GetString())
                    throw new InvalidDataException("Semantic report changed before generated source publication.");
                using JsonDocument report = JsonDocument.Parse(reportBytes, new JsonDocumentOptions { MaxDepth = 64 });
                Dictionary<string, JsonElement> generated = report.RootElement.GetProperty("generatorProvenance").GetProperty("generated").EnumerateArray()
                    .ToDictionary(x => x.GetProperty("path").GetString()!, x => x, StringComparer.OrdinalIgnoreCase);
                writer.WriteStartArray("generatedFiles");
                foreach (JsonElement identity in generatedFiles.EnumerateArray())
                {
                    string path = identity.GetProperty("path").GetString()!;
                    if (!generated.TryGetValue(path, out JsonElement source)) throw new InvalidDataException("Generated source missing from report.");
                    byte[] data = new System.Text.UTF8Encoding(false, true).GetBytes(source.GetProperty("text").GetString()!);
                    if (data.LongLength != identity.GetProperty("length").GetInt64() || Sha(data) != identity.GetProperty("sha256").GetString())
                        throw new InvalidDataException("Generated source changed before publication.");
                    writer.WriteStartObject(); writer.WriteString("path", path); writer.WriteBase64String("bytes", data); writer.WriteEndObject();
                    if (output.Length > MaxMetadata) throw new InvalidDataException("Captured sources exceed artifact budget.");
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        if (output.Length > MaxMetadata) throw new InvalidDataException("Captured sources exceed artifact budget.");
        return output.ToArray();
    }

    private static bool SafeGeneratedPath(string path) => path.Length is > 0 and <= 4096 && !Path.IsPathRooted(path) &&
        !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Replace('\\', '/').Split('/').All(part => part.Length > 0 && part is not ("." or ".."));

    // Checks every asserted predecessor against the pinned semantic report. This
    // checks source observations only and never establishes hardware connectivity.
    private static void ValidateObservedPaths(JsonElement index, JsonElement report)
    {
        if (!index.TryGetProperty("sourceReachability", out JsonElement summary) ||
            !summary.TryGetProperty("evidenceMode", out JsonElement mode)) return; // Legacy unverified annotation.
        if (mode.GetString() != "exact-report-v1" || summary.GetProperty("disposition").GetString() != "producer-supplied-unverified")
            throw new InvalidDataException("Unsupported source reachability evidence mode.");
        static string Text(JsonElement e, string name) => e.GetProperty(name).GetString() ?? throw new InvalidDataException("Missing source path identity: " + name);
        static (string, string) Identity(JsonElement e) => (Text(e, "assembly"), Text(e, "symbol"));
        Dictionary<(string, string), JsonElement> types = report.GetProperty("types").EnumerateArray().ToDictionary(Identity, e => e.Clone());
        Dictionary<(string, string), JsonElement> symbols = index.GetProperty("symbols").EnumerateArray().ToDictionary(Identity, e => e.Clone());
        Dictionary<string, (string, string)[]> byName = types.Keys.GroupBy(k => k.Item2, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        Dictionary<(string Assembly, string Member), List<(string, string)>> memberOwners = new Dictionary<(string Assembly, string Member), List<(string, string)>>();
        foreach (((string, string) key, JsonElement type) in types)
        foreach (JsonElement member in type.GetProperty("members").EnumerateArray())
        {
                (string, string) memberKey = (key.Item1, Text(member, "id"));
            if (!memberOwners.TryGetValue(memberKey, out List<(string, string)>? owners)) memberOwners[memberKey] = owners = [];
            owners.Add(key);
        }
        (string, string) root = (Text(summary, "rootAssembly"), Text(summary, "rootSymbol"));
        if (!symbols.TryGetValue(root, out JsonElement rootSymbol) || !rootSymbol.TryGetProperty("sourceReachability", out JsonElement rootPath) || rootPath.GetProperty("depth").GetInt32() != 0)
            throw new InvalidDataException("Source reachability root differs.");
        int checkedCount = 0;
        foreach (((string, string) key, JsonElement symbol) in symbols)
        {
            if (!symbol.TryGetProperty("sourceReachability", out JsonElement path)) continue;
            checkedCount++;
            int depth = path.GetProperty("depth").GetInt32();
            if (depth == 0) { if (key != root) throw new InvalidDataException("Duplicate source reachability root."); continue; }
            if (depth < 1 || depth > symbols.Count) throw new InvalidDataException("Invalid source reachability depth.");
            (string, string) parentKey = (Text(path, "parentAssembly"), Text(path, "parentSymbol"));
            if (!types.TryGetValue(parentKey, out JsonElement parentType) || !types.TryGetValue(key, out JsonElement childType) ||
                !symbols.TryGetValue(parentKey, out JsonElement parentSymbol) || !parentSymbol.TryGetProperty("sourceReachability", out JsonElement parentPath) ||
                parentPath.GetProperty("depth").GetInt32() != depth - 1)
                throw new InvalidDataException("Invalid source reachability parent.");
            string edge = Text(path, "edgeKind");
            if (edge == "nested-source-type")
            {
                if (key.Item1 != parentKey.Item1 || childType.GetProperty("containingType").GetString() != parentKey.Item2)
                    throw new InvalidDataException("Source reachability nesting differs from report.");
            }
            else if (edge == "observed-type-reference")
            {
                if (!byName.TryGetValue(key.Item2, out (string, string)[]? matches) || matches.Length != 1 || matches[0] != key ||
                    !parentType.GetProperty("dependencies").EnumerateArray().Any(d => d.GetString() == key.Item2))
                    throw new InvalidDataException("Source reachability type edge differs from report.");
            }
            else if (edge == "observed-member-reference")
            {
                string from = Text(path, "fromMember"); string target = Text(path, "targetMember"); string referenceKind = Text(path, "referenceKind");
                JsonElement[] members = parentType.GetProperty("members").EnumerateArray().Where(m => Text(m, "id") == from).ToArray();
                if (members.Length != 1 || !memberOwners.TryGetValue((key.Item1, target), out List<(string, string)>? owners) || owners.Count != 1 || owners[0] != key ||
                    !members[0].GetProperty("dependencies").EnumerateArray().Any(d => Text(d, "kind") == referenceKind && Text(d, "target") == target &&
                        (d.GetProperty("targetAssembly").GetString() ?? "").Split(',', 2)[0].Trim() == key.Item1))
                    throw new InvalidDataException("Source reachability member edge differs from report.");
            }
            else throw new InvalidDataException("Uncheckable source reachability edge.");
        }
        if (checkedCount != summary.GetProperty("typeCount").GetInt32()) throw new InvalidDataException("Source reachability count differs.");
    }

    private static byte[] Read(string path, int max, bool allowEmpty = false)
    {
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException("Evidence path must be absolute.");
        FileInfo info = new FileInfo(path);
        if (!info.Exists || (!allowEmpty && info.Length < 1) || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Evidence file missing, linked or oversized.");
        using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using MemoryStream output = new MemoryStream();
        byte[] buffer = new byte[65536];
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            if (output.Length + read > max) throw new InvalidDataException("Evidence grew beyond limit.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
    private static string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
}
