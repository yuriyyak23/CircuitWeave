using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>
/// Validates the independently pinned HardwareBridge SDK/import closure envelope.
/// This is a diagnostic integrity check. The producer explicitly reports remaining
/// evidence gaps, so this reader never asserts admission or a complete closure.
/// </summary>
internal static class CSharpHlsSdkImportClosureV1Reader
{
    internal const long MaximumInventoryBytes = 4L * 1024 * 1024 * 1024;
    private const int MaxBytes = 64 * 1024 * 1024;
    // Per-node bounds of HardwareBridge ItemOperationTrace.
    private const int MaximumItemOperationEffects = 4096;
    private const int MaximumItemSnapshotItems = 65_536;
    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal sealed record Result(string Status, string ManifestSha256, string RootProject,
        string SdkDirectory, int NodeCount, int FileCount, int PackageCount,
        bool SdkClosureComplete, string[] RemainingEvidence);

    internal static Result Read(ReadOnlySpan<byte> closureBytes, string expectedSha256,
        ReadOnlySpan<byte> manifestBytes, string expectedManifestSha256, string expectedRunId,
        JsonElement evaluation)
    {
        if (evaluation.ValueKind != JsonValueKind.Object ||
            Text(evaluation, "schemaVersion") != "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2")
            throw new InvalidDataException("SDK import closure requires the version 2 evaluation contract.");
        if (closureBytes.Length > MaxBytes || manifestBytes.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("SDK closure or input manifest exceeds its byte limit.");
        CheckDigest(closureBytes, expectedSha256, "closure");
        CheckDigest(manifestBytes, expectedManifestSha256, "input pin manifest");
        using JsonDocument closureDoc = JsonDocument.Parse(closureBytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 64 });
        JsonElement graph = closureDoc.RootElement;
        RequireObject(graph, "schema", "disposition", "root", "rootProjectSha256", "sdkDirectory",
            "globalProperties", "nodes", "inventoryAudit", "scope", "buildRunId", "sdkImportClosure");
        if (Text(graph, "schema") != "hardwarebridge.evaluated-project-graph/v2" ||
            Text(graph, "disposition") != "evaluation-only-unqualified" ||
            string.IsNullOrWhiteSpace(expectedRunId) || expectedRunId.Length > 128 || expectedRunId.Any(char.IsControl) ||
            Text(graph, "buildRunId") != expectedRunId)
            throw new InvalidDataException("Missing or incompatible evaluated graph and build run identity.");
        JsonElement root = graph.GetProperty("sdkImportClosure");
        string[] fields = ["manifestSha256", "rootProject", "sdkDirectory", "globalProperties", "nodes",
            "verifiedFileCount", "environmentSha256", "runtime", "ancestorProbes", "directoryMembership",
            "files", "sdkImportsVerified", "sdkClosureComplete", "remainingEvidence"];
        if (root.TryGetProperty("evaluationEvidence", out _)) fields = [.. fields, "evaluationEvidence"];
        RequireObject(root, fields);
        Match(Text(root, "manifestSha256"), expectedManifestSha256, "manifest SHA");
        if (root.GetProperty("sdkImportsVerified").ValueKind != JsonValueKind.True)
            throw new InvalidDataException("SDK imports are not reported verified.");
        if (root.GetProperty("sdkClosureComplete").ValueKind != JsonValueKind.False)
            throw new InvalidDataException("Only explicitly incomplete closure evidence is supported.");
        string rootProject = CanonicalPath(Text(root, "rootProject"));
        string sdk = CanonicalPath(Text(root, "sdkDirectory"));
        if (!IsDigest(Text(root, "environmentSha256")))
            throw new InvalidDataException("Invalid evaluation environment identity.");

        using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32 });
        JsonElement manifest = manifestDoc.RootElement;
        RequireObject(manifest, "schema", "contractVersion", "owner", "approvalStatus", "contractPath",
            "contractSha256", "rootProject", "sdkDirectory", "globalProperties", "pins");
        if (Text(manifest, "schema") != "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation-contract/v1" ||
            Text(manifest, "contractVersion") != "1.0.0-rc.1" ||
            Text(manifest, "owner") != "HardwareBridge" ||
            Text(manifest, "approvalStatus") != "pending-owner-review" ||
            !PathEquals(CanonicalPath(Text(manifest, "rootProject")), rootProject) ||
            !PathEquals(CanonicalPath(Text(manifest, "sdkDirectory")), sdk))
            throw new InvalidDataException("Closure identity differs from the independently pinned manifest.");
        if (!DictionaryEqual(root.GetProperty("globalProperties"), manifest.GetProperty("globalProperties")))
            throw new InvalidDataException("Closure global properties differ from the independently pinned invocation.");
        // HB accepts Platform and RuntimeIdentifier as literal global selections.
        // Preserve these pins through evaluation even when the SDK supplies defaults
        // for properties that were not explicitly selected.
        foreach (JsonProperty property in root.GetProperty("globalProperties").EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Invalid global selection.");
            if (property.Name is "Configuration" or "Platform" or "TargetFramework" or "RuntimeIdentifier")
            {
                string? value = property.Value.GetString();
                if (string.IsNullOrWhiteSpace(value) || value.IndexOfAny([';', '|', '\r', '\n', '\0']) >= 0)
                    throw new InvalidDataException("Ambiguous global selection.");
            }
        }

        // HB rejects physical aliases but joins every referenced path with exact wire spelling.
        HashSet<string> physicalPaths = new HashSet<string>(PathComparer);
        Dictionary<string, (long Length, string Sha)> pins = new(StringComparer.Ordinal);
        JsonElement files = root.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() > 20000)
            throw new InvalidDataException("Invalid SDK closure file inventory.");
        long total = 0;
        foreach (JsonElement row in files.EnumerateArray())
        {
            RequireObject(row, "path", "byteLength", "sha256");
            string path = CanonicalPath(Text(row, "path"));
            long length = row.GetProperty("byteLength").GetInt64();
            string sha = Text(row, "sha256");
            if (length is < 0 or > 128L * 1024 * 1024 || (total += length) > MaximumInventoryBytes ||
                !IsDigest(sha) || !physicalPaths.Add(path) || !pins.TryAdd(path, (length, sha)))
                throw new InvalidDataException("Duplicate or malformed closure file pin.");
        }
        if (root.GetProperty("verifiedFileCount").GetInt32() != pins.Count)
            throw new InvalidDataException("Closure file count differs from its inventory.");
        Dictionary<string, (long Length, string Sha)> manifestPins = new(StringComparer.Ordinal);
        foreach (JsonElement row in manifest.GetProperty("pins").EnumerateArray())
        {
            RequireObject(row, "path", "byteLength", "sha256");
            string path = CanonicalPath(Text(row, "path"));
            long length = row.GetProperty("byteLength").GetInt64();
            string sha = Text(row, "sha256");
            if (length < 0 || !IsDigest(sha) || !manifestPins.TryAdd(path, (length, sha)))
                throw new InvalidDataException("Duplicate or malformed manifest pin.");
        }
        if (pins.Count != manifestPins.Count || pins.Any(p =>
            !manifestPins.TryGetValue(p.Key, out (long Length, string Sha) expected) || expected != p.Value))
            throw new InvalidDataException("Closure file inventory differs from the independently pinned manifest.");

        JsonElement contract = evaluation.GetProperty("contract");
        string contractPath = CanonicalPath(Text(manifest, "contractPath"));
        if (!PathEquals(contractPath, Text(contract, "path")) ||
            !pins.TryGetValue(contractPath, out (long Length, string Sha) normative) ||
            normative.Sha != Text(manifest, "contractSha256") || normative.Sha != Text(contract, "sha256"))
            throw new InvalidDataException("SDK inventory does not pin the evaluated normative contract.");
        ValidateRuntime(root.GetProperty("runtime"), pins);
        ValidateProbes(root.GetProperty("ancestorProbes"), pins);
        ValidateMembership(root.GetProperty("directoryMembership"), sdk, pins.Keys);
        JsonElement nodes = root.GetProperty("nodes");
        if (nodes.ValueKind != JsonValueKind.Array || nodes.GetArrayLength() is < 1 or > 100)
            throw new InvalidDataException("Invalid evaluated graph node count.");
        ValidateRequiredNegativeProbes(root.GetProperty("ancestorProbes"), nodes, root.GetProperty("globalProperties"));
        Dictionary<string, JsonElement> nodeByPath = new(PathComparer);
        int packageCount = 0;
        bool? hasObservations = null;
        int observationRows = 0;
        foreach (JsonElement node in nodes.EnumerateArray())
        {
            bool observed = node.TryGetProperty("observations", out _);
            if (hasObservations.HasValue && hasObservations.Value != observed)
                throw new InvalidDataException("Mixed observation coverage in SDK graph.");
            hasObservations = observed;
            ValidateNode(node, pins, out int packages);
            if (observed)
            {
                observationRows = checked(observationRows + packages +
                    node.GetProperty("observations").GetProperty("updateEffects").GetArrayLength());
                if (observationRows > 65_536) throw new InvalidDataException("Too many graph observations.");
            }
            string path = CanonicalPath(Text(node, "path"));
            if (!nodeByPath.TryAdd(path, node)) throw new InvalidDataException("Duplicate evaluated graph node.");
            packageCount = checked(packageCount + packages);
        }
        if (!nodeByPath.ContainsKey(rootProject)) throw new InvalidDataException("Closure root project is absent from graph.");
        // A pinned file can be present without being reachable from this invocation.
        // Match each edge to the actual evaluated instance, including its global properties.
        HashSet<string> visiting = new HashSet<string>(PathComparer);
        HashSet<string> visited = new HashSet<string>(PathComparer);
        void Visit(string path)
        {
            if (visited.Contains(path)) return;
            if (!visiting.Add(path)) throw new InvalidDataException("Cyclic SDK project references.");
            HashSet<string> children = new HashSet<string>(PathComparer);
            foreach (JsonElement edge in nodeByPath[path].GetProperty("references").EnumerateArray())
            {
                string child = CanonicalPath(Text(edge, "path"));
                if (!children.Add(child) || !nodeByPath.TryGetValue(child, out JsonElement target) ||
                    !DictionaryEqual(edge.GetProperty("globalProperties"), target.GetProperty("globalProperties")))
                    throw new InvalidDataException("Missing, duplicated or mismatched SDK project instance.");
                Visit(child);
            }
            visiting.Remove(path);
            visited.Add(path);
        }
        Visit(rootProject);
        if (visited.Count != nodeByPath.Count)
            throw new InvalidDataException("Unreachable SDK project instance.");
        if (!PathEquals(Text(graph, "root"), rootProject) || !PathEquals(Text(graph, "sdkDirectory"), sdk) ||
            Text(graph, "rootProjectSha256") != pins[rootProject].Sha ||
            !DictionaryEqual(graph.GetProperty("globalProperties"), root.GetProperty("globalProperties")) ||
            !DictionaryEqual(evaluation.GetProperty("evaluator").GetProperty("globalProperties"), root.GetProperty("globalProperties")) ||
            !PathEquals(Text(evaluation.GetProperty("evaluator"), "sdkDirectory"), sdk))
            throw new InvalidDataException("Inconsistent graph, root, SDK or global properties.");
        Dictionary<string, JsonElement> graphNodes = graph.GetProperty("nodes").EnumerateArray()
            .ToDictionary(n => CanonicalPath(Text(n, "project")), PathComparer);
        if (graphNodes.Count != nodeByPath.Count || graphNodes.Values.Select(n => Text(n, "id"))
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != graphNodes.Count)
            throw new InvalidDataException("Ambiguous evaluated graph identity.");
        // HB MatchExactNodes compares the wire spelling, including on Windows.
        // PathComparer still rejects aliases in the physical inventory.
        Dictionary<string, JsonElement> exactNodes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonElement exact in evaluation.GetProperty("graph").GetProperty("nodes").EnumerateArray())
            if (exactNodes.Count >= nodeByPath.Count ||
                !exactNodes.TryAdd(CanonicalPath(Text(exact, "projectInputId")), exact))
                throw new InvalidDataException("Duplicate or excess exact project instance.");
        foreach ((string? path, JsonElement node) in nodeByPath)
        {
            if (!graphNodes.TryGetValue(path, out JsonElement observed) || Text(observed, "project") != path ||
                !DictionaryEqual(node.GetProperty("globalProperties"), observed.GetProperty("globalProperties")))
                throw new InvalidDataException("Graph and closure node disagree.");
            RequireObject(observed, "id", "project", "globalProperties", "properties", "compileFiles",
                "projectAssets", "evaluatedItems", "references");
            JsonElement properties = observed.GetProperty("properties");
            RequireObject(properties, "configuration", "targetFramework", "targetFrameworks", "defineConstants",
                "enableInternalTestHooks", "assemblyName");
            if (Text(properties, "configuration") != Text(node, "configuration") ||
                Text(properties, "targetFramework") != Text(node, "targetFramework"))
                throw new InvalidDataException("Graph node configuration differs from the SDK closure.");
            JsonElement globals = observed.GetProperty("globalProperties");
            if (globals.TryGetProperty("Configuration", out JsonElement configuration) &&
                configuration.GetString() != Text(properties, "configuration") ||
                globals.TryGetProperty("TargetFramework", out JsonElement framework) &&
                framework.GetString() != Text(properties, "targetFramework"))
                throw new InvalidDataException("Evaluated node differs from its global selection.");
            JsonElement assets = observed.GetProperty("projectAssets");
            JsonElement pinnedAssets = node.GetProperty("projectAssets");
            if (assets.ValueKind != pinnedAssets.ValueKind)
                throw new InvalidDataException("Graph and SDK asset coverage differ.");
            if (assets.ValueKind != JsonValueKind.Null)
            {
                RequireObject(assets, "path", "length", "sha256");
                if (!PathEquals(Text(assets, "path"), Text(pinnedAssets, "path")) ||
                    Text(assets, "sha256") != Text(pinnedAssets, "sha256") ||
                    assets.GetProperty("length").GetInt64() != pinnedAssets.GetProperty("byteLength").GetInt64())
                    throw new InvalidDataException("Graph asset identity differs from the SDK closure.");
            }
            JsonElement evaluatedItems = observed.GetProperty("evaluatedItems");
            RequireObject(evaluatedItems, "Reference", "PackageReference", "FrameworkReference", "Analyzer");
            foreach (JsonProperty group in evaluatedItems.EnumerateObject())
            {
                JsonElement[] entries = group.Value.EnumerateArray().ToArray();
                foreach (JsonElement entry in entries)
                {
                    RequireObject(entry, "identity", "fullPath", "version", "hintPath", "aliases",
                        "privateAssets", "includeAssets", "excludeAssets", "fileSha256");
                    if (group.Name == "Analyzer"
                        ? !pins.TryGetValue(CanonicalPath(Text(entry, "fullPath")), out (long Length, string Sha) analyzer) ||
                            analyzer.Sha != Text(entry, "fileSha256")
                        : entry.GetProperty("fileSha256").ValueKind != JsonValueKind.Null)
                        throw new InvalidDataException("Unexpected or unpinned analyzer identity.");
                }
                if (group.Name is not ("Analyzer" or "PackageReference")) continue;
                JsonElement[] projected = node.GetProperty("items").EnumerateArray().Where(item => Text(item, "kind") == group.Name)
                    .OrderBy(item => Text(item, "include"), StringComparer.OrdinalIgnoreCase).ToArray();
                if (projected.Length != entries.Length || projected.Where((item, index) =>
                    Text(item, "include") != Text(entries[index], "identity") ||
                    group.Name == "Analyzer" && !PathEquals(Text(item, "path"), Text(entries[index], "fullPath"))).Any())
                    throw new InvalidDataException("Evaluated package or analyzer inventory differs from the SDK closure.");
            }
            string id = path + "|" + string.Join(";", observed.GetProperty("globalProperties").EnumerateObject()
                .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => p.Name + "=" + p.Value.GetString()));
            if (!exactNodes.Remove(path, out JsonElement evaluatedNode) || Text(observed, "project") != path)
                throw new InvalidDataException("Exact project path differs from the evaluated graph.");
            IOrderedEnumerable<string> sources = evaluatedNode.GetProperty("compileItems").EnumerateArray()
                .Select(f => Text(f, "path")).Order(StringComparer.OrdinalIgnoreCase);
            if (!sources.SequenceEqual(observed.GetProperty("compileFiles").EnumerateArray().Select(x => x.GetString())))
                throw new InvalidDataException("HB graph compile file inventory differs from exact evaluation.");
            IOrderedEnumerable<string> references = node.GetProperty("references").EnumerateArray()
                .Select(edge => Text(graphNodes[Text(edge, "path")], "id")).Order(StringComparer.OrdinalIgnoreCase);
            if (Text(observed, "id") != id ||
                !references.SequenceEqual(observed.GetProperty("references").EnumerateArray().Select(x => x.GetString())))
                throw new InvalidDataException("HB graph identity or reference set mismatch.");
        }
        if (root.TryGetProperty("evaluationEvidence", out JsonElement evidence))
            ValidateEvaluationEvidence(root, evidence, pins);
        ValidateEvaluationCorrelation(evaluation, nodeByPath, pins, rootProject);

        JsonElement remaining = root.GetProperty("remainingEvidence");
        if (remaining.ValueKind != JsonValueKind.Array || remaining.GetArrayLength() == 0)
            throw new InvalidDataException("Incomplete closure must disclose remaining evidence gaps.");
        string[] gaps = remaining.EnumerateArray().Select(x =>
        {
            if (x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString()))
                throw new InvalidDataException("Invalid remaining evidence row.");
            return x.GetString()!;
        }).ToArray();
        string[] requiredGaps = ["evaluation-filesystem-negative-probes", "resolver-runtime-and-environment",
            "target-time-input-closure", "Core-package-and-Update-verifier"];
        if (!gaps.SequenceEqual(requiredGaps, StringComparer.Ordinal))
            throw new InvalidDataException("Unsupported SDK observation boundary.");
        return new("DiagnosticOnly", expectedManifestSha256, rootProject, sdk,
            nodes.GetArrayLength(), pins.Count, packageCount, false, gaps);
    }

    // This is the camelCase projection of CoreHlsEvaluationBindingV1. It is
    // intentionally independent of the generator signer and policy authorities.
    internal static void CorrelateCsc(byte[] report, byte[] graphBytes, byte[] requestBytes,
        CSharpHlsRequestV2 request, string buildRunId, string capturePin, string requestPin, string manifestPin)
    {
        using JsonDocument binding = JsonDocument.Parse(report, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 8 });
        JsonDocumentOptions strict = new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 64 };
        using JsonDocument graph = JsonDocument.Parse(graphBytes, strict);
        using JsonDocument wire = JsonDocument.Parse(requestBytes, strict);
        JsonElement root = binding.RootElement;
        RequireObject(root, "schema", "buildRunId", "evaluationSha256", "manifestSha256", "captureSha256",
            "snapshotSha256", "requestSha256", "compilerGraphSha256", "runManifestSha256", "nodes",
            "sdkClosureComplete", "admission");
        if (Text(root, "schema") != "hardwarebridge/evaluation-csc-binding/v1" ||
            Text(root, "admission") != "NotAdmitted" || root.GetProperty("sdkClosureComplete").ValueKind != JsonValueKind.False ||
            Text(root, "buildRunId") != buildRunId || Text(root, "manifestSha256") != manifestPin ||
            Text(root, "captureSha256") != capturePin || request.CaptureSha256 != capturePin ||
            Text(root, "requestSha256") != requestPin || !IsDigest(Text(root, "runManifestSha256")))
            throw new InvalidDataException("Evaluation/Csc binding has incompatible execution or admission identity.");
        CheckDigest(graphBytes, Text(root, "evaluationSha256"), "evaluated graph");
        JsonElement snapshot = wire.RootElement.GetProperty("snapshot");
        (string Snapshot, string? Graph) identity = CSharpHlsCompileService.BridgeIdentity(request, snapshot, includeGraph: true);
        if (Text(root, "compilerGraphSha256") != identity.Graph || Text(root, "snapshotSha256") != identity.Snapshot)
            throw new InvalidDataException("HB compiler graph or snapshot identity mismatch.");
        Dictionary<string, (string? Sha, string Framework, string Configuration)> projects = new Dictionary<string, (string? Sha, string Framework, string Configuration)>(StringComparer.Ordinal)
        {
            [""] = (request.Snapshot.ProjectSha256, request.Snapshot.TargetFramework, request.Configuration)
        };
        Queue<CSharpHlsProjectNodeSnapshotV1> pending = new Queue<CSharpHlsProjectNodeSnapshotV1>(request.Snapshot.ProjectReferences ?? []);
        while (pending.TryDequeue(out CSharpHlsProjectNodeSnapshotV1? child))
        {
            if (projects.Count >= 100 || string.IsNullOrEmpty(child.ProjectId) ||
                !projects.TryAdd(child.ProjectId, (child.ProjectSha256, child.TargetFramework, child.Configuration)))
                throw new InvalidDataException("Ambiguous compiler project identity.");
            foreach (CSharpHlsProjectNodeSnapshotV1 nested in child.ProjectReferences) pending.Enqueue(nested);
        }
        // Read has already matched this inventory against the independent SDK manifest.
        JsonElement closure = graph.RootElement.GetProperty("sdkImportClosure");
        Dictionary<string, string> inventory = closure.GetProperty("files").EnumerateArray().ToDictionary(
            file => CanonicalPath(Text(file, "path")), file => Text(file, "sha256"), PathComparer);
        // Match HB's leased project selection before considering framework,
        // assets or configuration. These cannot disambiguate identical files.
        string rootPath = CanonicalPath(Text(graph.RootElement, "root"));
        Dictionary<string, string?> projectFiles = new Dictionary<string, string?>(PathComparer);
        foreach ((string? path, string? digest) in inventory)
        {
            if (PathEquals(path, rootPath) || !path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) continue;
            string key = Path.Combine(Path.GetDirectoryName(path)!, digest);
            if (!projectFiles.TryAdd(key, path)) projectFiles[key] = null;
        }
        Dictionary<string, JsonElement> nodes = closure.GetProperty("nodes").EnumerateArray().ToDictionary(
            n => CanonicalPath(Text(n, "path")), PathComparer);
        Dictionary<string, JsonElement> instances = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        Dictionary<string, JsonElement> evaluatedNodes = graph.RootElement.GetProperty("nodes").EnumerateArray()
            .ToDictionary(n => CanonicalPath(Text(n, "project")), PathComparer);
        Dictionary<string, JsonElement> snapshots = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        void CollectSnapshots(JsonElement current, string id)
        {
            if (!snapshots.TryAdd(id, current))
                throw new InvalidDataException("Duplicate captured project instance.");
            if (current.TryGetProperty("projectReferences", out JsonElement children))
                foreach (JsonElement child in children.EnumerateArray())
                    CollectSnapshots(child, Text(child, "projectId"));
        }
        CollectSnapshots(snapshot, "");
        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> launches = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement row in root.GetProperty("nodes").EnumerateArray())
        {
            RequireObject(row, "projectId", "nodeKey", "projectSha256", "assetsSha256", "launchRunId", "compilerSha256",
                "responseSha256", "cscLogSha256", "targetInputReceiptSha256", "observationSha256", "cscInputsSha256");
            string? id = row.GetProperty("projectId").GetString();
            string key = Text(row, "nodeKey"), launch = Text(row, "launchRunId");
            if (id == "" || !projects.Remove(id ?? "", out (string? Sha, string Framework, string Configuration) project) || project.Sha != Text(row, "projectSha256") ||
                !IsDigest(project.Sha!) || string.IsNullOrWhiteSpace(key) || key.Length > 256 || key.Any(char.IsControl) ||
                !keys.Add(key) || launch.Length != 32 || !launch.All(char.IsAsciiHexDigitLower) ||
                !launches.Add(launch) || row.EnumerateObject().Any(p =>
                    p.Name.EndsWith("Sha256", StringComparison.Ordinal) && !IsDigest(p.Value.GetString()!)))
                throw new InvalidDataException("Missing, duplicated or malformed compiler launch.");
            JsonElement captured = snapshots[id ?? ""];
            string sourceRoot = Path.TrimEndingDirectorySeparator(CanonicalPath(Text(captured, "sourceRoot")));
            string? projectPath = rootPath;
            if (id is not null && !projectFiles.Remove(Path.Combine(sourceRoot, project.Sha!), out projectPath) ||
                projectPath is null || !PathEquals(Path.GetDirectoryName(projectPath)!, sourceRoot) ||
                !nodes.Remove(projectPath, out JsonElement matched) || Text(matched, "projectSha256") != project.Sha ||
                Text(matched, "targetFramework") != project.Framework || Text(matched, "configuration") != project.Configuration ||
                Text(matched.GetProperty("projectAssets"), "sha256") != Text(row, "assetsSha256") ||
                Text(matched, "sdkVersion") != request.Toolchain.SdkVersion)
                throw new InvalidDataException("Missing, ambiguous or stale compiler project instance.");
            if (!instances.TryAdd(id ?? "", matched) || !evaluatedNodes.TryGetValue(projectPath, out JsonElement evaluated))
                throw new InvalidDataException("Missing or repeated evaluated project instance.");
            Dictionary<string, string> sources = new Dictionary<string, string>(PathComparer);
            foreach (JsonElement source in captured.GetProperty("sources").EnumerateArray())
            {
                string path = Path.GetFullPath(Text(source, "path"), sourceRoot);
                string digest = Text(source, "sha256");
                if (!IsDigest(digest) || !sources.TryAdd(path, digest))
                    throw new InvalidDataException("Duplicate or invalid captured source.");
            }
            if (captured.TryGetProperty("generatedSources", out JsonElement generated) && generated.ValueKind == JsonValueKind.Array)
                foreach (JsonElement source in generated.EnumerateArray())
                    sources.Remove(Path.GetFullPath(Text(source, "path"), sourceRoot));
            // CompileFiles is a sorted inventory. Csc argument order is checked
            // separately by the execution reader.
            foreach (JsonElement file in evaluated.GetProperty("compileFiles").EnumerateArray())
                if (file.ValueKind != JsonValueKind.String || !sources.Remove(file.GetString()!, out string? digest) ||
                    !inventory.TryGetValue(file.GetString()!, out string? pinned) || pinned != digest)
                    throw new InvalidDataException("Evaluated Compile input is missing, duplicated or stale.");
            if (sources.Count != 0)
                throw new InvalidDataException("Captured Compile inputs remain outside the evaluated project inventory.");
        }
        // Match every incoming project edge to the captured child instance.
        // Equal file hashes do not establish which parent selected the project.
        foreach ((string? id, JsonElement captured) in snapshots)
        {
            if (!instances.TryGetValue(id, out JsonElement parent))
                throw new InvalidDataException("Missing evaluated project binding.");
            Dictionary<string, JsonElement> edges = parent.GetProperty("references").EnumerateArray()
                .ToDictionary(e => CanonicalPath(Text(e, "path")), PathComparer);
            if (captured.TryGetProperty("projectReferences", out JsonElement children))
            foreach (JsonElement child in children.EnumerateArray())
            {
                if (!instances.TryGetValue(Text(child, "projectId"), out JsonElement instance) ||
                    !edges.Remove(Text(instance, "path"), out JsonElement edge) ||
                    !DictionaryEqual(edge.GetProperty("globalProperties"), instance.GetProperty("globalProperties")))
                    throw new InvalidDataException("Captured project reference differs from evaluated selection.");
                    Dictionary<string, string?> globals = instance.GetProperty("globalProperties").EnumerateObject()
                    .ToDictionary(p => p.Name, p => p.Value.GetString(), StringComparer.OrdinalIgnoreCase);
                if (child.TryGetProperty("globalPropertiesToAdd", out JsonElement additions))
                    foreach (JsonElement addition in additions.EnumerateArray())
                        if (!globals.TryGetValue(Text(addition, "name"), out string? value) || value != Text(addition, "value"))
                            throw new InvalidDataException("Incoming project property differs from evaluation.");
                if (child.TryGetProperty("globalPropertiesToRemove", out JsonElement removals))
                    foreach (JsonElement removal in removals.EnumerateArray())
                        if (globals.ContainsKey(removal.GetString()!))
                            throw new InvalidDataException("Removed project property remains in evaluation.");
            }
            if (edges.Count != 0) throw new InvalidDataException("Unbound evaluated project reference.");
        }
        if (nodes.Count != 0 || projects.Count != 0)
            throw new InvalidDataException("Csc launch coverage does not match the evaluated project graph.");
    }

    private static void ValidateEvaluationEvidence(JsonElement closure, JsonElement evidence,
        IReadOnlyDictionary<string, (long Length, string Sha)> pins)
    {
        RequireObject(evidence, "schema", "msbuildPath", "sdksPath", "processSha256", "environmentSha256",
            "negativeProbes", "sdkResolutions");
        string sdk = Text(closure, "sdkDirectory");
        string process = Text(closure.GetProperty("runtime"), "processPath");
        string msbuild = Text(evidence, "msbuildPath");
        if (Text(evidence, "schema") != "hardwarebridge.evaluation-evidence/v1" ||
            msbuild.Length > 4096 || msbuild != Path.Combine(sdk, "MSBuild.dll") || !pins.ContainsKey(msbuild) ||
            Text(evidence, "sdksPath") != Path.Combine(sdk, "Sdks") ||
            !pins.TryGetValue(Path.Combine(sdk, "Microsoft.Build.dll"), out var buildImage) ||
            !closure.GetProperty("runtime").GetProperty("assemblies").EnumerateArray().Any(image =>
                Text(image, "identity").StartsWith("Microsoft.Build,", StringComparison.Ordinal) &&
                Text(image, "sha256") == buildImage.Sha) ||
            Text(evidence, "processSha256") != pins[process].Sha ||
            Text(evidence, "environmentSha256") != Text(closure, "environmentSha256"))
            throw new InvalidDataException("Evaluator process, SDK or environment pin mismatch.");

        JsonElement negatives = evidence.GetProperty("negativeProbes");
        JsonElement resolutions = evidence.GetProperty("sdkResolutions");
        if (negatives.ValueKind != JsonValueKind.Array || resolutions.ValueKind != JsonValueKind.Array ||
            (long)negatives.GetArrayLength() + resolutions.GetArrayLength() > 65_536)
            throw new InvalidDataException("Invalid evaluation observation budget.");
        HashSet<string> directories = new(PathComparer);
        foreach (string file in pins.Keys)
        {
            for (string? parent = Path.GetDirectoryName(file); parent is not null && directories.Add(parent);
                 parent = Path.GetDirectoryName(parent)) { }
        }
        directories.UnionWith(closure.GetProperty("directoryMembership").EnumerateArray().Select(row => Text(row, "path")));
        var requiredMissing = closure.GetProperty("ancestorProbes").EnumerateArray()
            .Where(row => !row.GetProperty("exists").GetBoolean()).Select(row => Text(row, "path")).ToHashSet(StringComparer.Ordinal);
        string? previous = null;
        foreach (JsonElement probe in negatives.EnumerateArray())
        {
            string path = CanonicalPath(probe.GetString() ?? throw new InvalidDataException("Missing probe path."));
            if (path.Length > 4096 || string.CompareOrdinal(previous, path) >= 0 ||
                pins.ContainsKey(path) || directories.Contains(path))
                throw new InvalidDataException("Conflicting or unordered negative probe.");
            requiredMissing.Remove(path);
            previous = path;
        }
        if (requiredMissing.Count != 0) throw new InvalidDataException("Missing negative ancestor observation.");

        var rows = resolutions.EnumerateArray();
        foreach (JsonElement node in closure.GetProperty("nodes").EnumerateArray())
        {
            if (!node.TryGetProperty("observations", out _))
                throw new InvalidDataException("Evaluation evidence requires observed items.");
            foreach (JsonElement import in node.GetProperty("imports").EnumerateArray())
            {
                string name = Text(import, "sdk");
                if (name.Length == 0) continue;
                if (!rows.MoveNext()) throw new InvalidDataException("Missing SDK resolution.");
                JsonElement row = rows.Current;
                RequireObject(row, "project", "order", "name", "version", "path");
                string path = CanonicalPath(Text(row, "path"));
                if (path.Length > 4096 || name.Length > 4096 || name.Any(char.IsControl) ||
                    Text(row, "version").Length > 4096 || Text(row, "version").Any(char.IsControl) ||
                    Text(row, "project").Length > 4096 || Text(row, "project") != Text(node, "path") ||
                    row.GetProperty("order").GetInt32() != import.GetProperty("order").GetInt32() ||
                    Text(row, "name") != name || !IsUnder(path, Text(import, "path")))
                    throw new InvalidDataException("SDK resolution differs from the ordered import.");
            }
        }
        if (rows.MoveNext()) throw new InvalidDataException("Unexpected SDK resolution.");
    }

    private static void ValidateObservations(JsonElement observations, JsonElement node,
        IReadOnlyDictionary<string, (long Length, string Sha)> pins)
    {
        RequireObject(observations, "schema", "packages", "updateEffects");
        if (Text(observations, "schema") != "hardwarebridge.item-observations/v1")
            throw new InvalidDataException("Unsupported item observation schema.");

        JsonElement packages = observations.GetProperty("packages");
        JsonElement expected = node.GetProperty("packages");
        JsonElement assets = node.GetProperty("projectAssets");
        if (packages.ValueKind != JsonValueKind.Array || packages.GetArrayLength() != expected.GetArrayLength())
            throw new InvalidDataException("Observed package coverage differs from the SDK closure.");
        for (int i = 0; i < packages.GetArrayLength(); i++)
        {
            JsonElement row = packages[i];
            JsonElement package = expected[i];
            RequireObject(row, "id", "version", "target", "archivePath", "contentSha256", "assetsSha256");
            string id = Text(row, "id");
            string version = Text(row, "version");
            string archive = CanonicalPath(Text(row, "archivePath"));
            if (id.Length > 4096 || version.Length > 4096 || archive.Length > 4096 ||
                Text(row, "target").Length > 4096 || id != Text(package, "id") || version != Text(package, "version") ||
                Text(row, "target") != Text(package, "target") ||
                !string.Equals(Path.GetFileName(archive), id + "." + version + ".nupkg", StringComparison.OrdinalIgnoreCase) ||
                !pins.TryGetValue(archive, out (long Length, string Sha) pin) || pin.Sha != Text(row, "contentSha256") ||
                assets.ValueKind != JsonValueKind.Object || Text(assets, "sha256") != Text(row, "assetsSha256"))
                throw new InvalidDataException("Observed package archive or assets identity differs from the SDK closure.");
        }

        HashSet<string> sources = new(StringComparer.Ordinal) { Text(node, "path") };
        foreach (JsonElement import in node.GetProperty("imports").EnumerateArray())
            sources.Add(Text(import, "path"));
        JsonElement effects = observations.GetProperty("updateEffects");
        if (effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() > MaximumItemOperationEffects)
            throw new InvalidDataException("Invalid ordered item observation inventory.");
        int sequence = 0;
        long remainingSnapshotItems = MaximumItemSnapshotItems;
        foreach (JsonElement effect in effects.EnumerateArray())
        {
            RequireObject(effect, "sequence", "operation", "kind", "source", "line", "column", "expression",
                "beforeCount", "afterCount", "beforeSha256", "afterSha256");
            string operation = Text(effect, "operation");
            string kind = Text(effect, "kind");
            string expression = Text(effect, "expression");
            long before = effect.GetProperty("beforeCount").GetInt64();
            long after = effect.GetProperty("afterCount").GetInt64();
            string beforeSha = Text(effect, "beforeSha256");
            string afterSha = Text(effect, "afterSha256");
            if (effect.GetProperty("sequence").GetInt32() != sequence++ || operation is not ("Update" or "Remove") ||
                string.IsNullOrWhiteSpace(kind) || kind.Length > 4096 || string.IsNullOrWhiteSpace(expression) || expression.Length > 4096 ||
                Text(effect, "source").Length > 4096 || !sources.Contains(CanonicalPath(Text(effect, "source"))) ||
                effect.GetProperty("line").GetInt32() <= 0 ||
                effect.GetProperty("column").GetInt32() <= 0 || !IsDigest(beforeSha) || !IsDigest(afterSha) ||
                before < 0 || after < 0 || before > remainingSnapshotItems || after > remainingSnapshotItems - before ||
                operation == "Update" && after != before ||
                operation == "Remove" && (after > before || after == before && beforeSha != afterSha))
                throw new InvalidDataException("Invalid ordered item observation.");
            remainingSnapshotItems -= before + after;
        }
    }

    private static void ValidateNode(JsonElement node, IReadOnlyDictionary<string, (long Length, string Sha)> pins,
        out int packageCount)
    {
        string[] fields = ["path", "projectSha256", "globalProperties", "targetFramework", "configuration",
            "sdkVersion", "msbuildVersion", "references", "items", "imports", "projectAssets", "packageLock",
            "packages", "projectTargets"];
        if (node.TryGetProperty("observations", out _)) fields = [.. fields, "observations"];
        RequireObject(node, fields);
        string path = CanonicalPath(Text(node, "path"));
        if (!pins.TryGetValue(path, out (long Length, string Sha) projectPin) || projectPin.Sha != Text(node, "projectSha256"))
            throw new InvalidDataException("Project node bytes are not pinned.");
        JsonElement imports = node.GetProperty("imports");
        if (imports.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid ordered imports.");
        int order = 0;
        foreach (JsonElement import in imports.EnumerateArray())
        {
            RequireObject(import, "order", "path", "owner", "condition", "sdk");
            if (import.GetProperty("order").GetInt32() != order++) throw new InvalidDataException("Import order is incomplete.");
            string importPath = CanonicalPath(Text(import, "path"));
            string owner = CanonicalPath(Text(import, "owner"));
            if (!pins.ContainsKey(importPath) || !pins.ContainsKey(owner))
                throw new InvalidDataException("Import or owner is not pinned.");
        }
        JsonElement references = node.GetProperty("references");
        if (references.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid graph references.");
        foreach (JsonElement reference in references.EnumerateArray())
        {
            RequireObject(reference, "path", "globalProperties");
            string target = CanonicalPath(Text(reference, "path"));
            if (!pins.ContainsKey(target)) throw new InvalidDataException("Graph reference is not pinned.");
        }
        JsonElement packages = node.GetProperty("packages");
        if (packages.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid package inventory.");
        packageCount = packages.GetArrayLength();
        foreach (JsonElement package in packages.EnumerateArray())
        {
            RequireObject(package, "id", "version", "contentHash", "target", "roles");
            if (string.IsNullOrWhiteSpace(Text(package, "id")) || string.IsNullOrWhiteSpace(Text(package, "version")) ||
                string.IsNullOrWhiteSpace(Text(package, "target")) ||
                Convert.FromBase64String(Text(package, "contentHash")).Length != 64)
                throw new InvalidDataException("Invalid package identity or content hash.");
            HashSet<string> roleNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement role in package.GetProperty("roles").EnumerateArray())
            {
                RequireObject(role, "role", "assets");
                if (!roleNames.Add(Text(role, "role")))
                    throw new InvalidDataException("Duplicate package role.");
                HashSet<string> assets = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonElement asset in role.GetProperty("assets").EnumerateArray())
                {
                    string? relative = asset.GetString();
                    if (string.IsNullOrWhiteSpace(relative) || relative.Contains('\\') ||
                        relative.Contains(':') || relative.Split('/').Any(part => part is "" or "." or "..") ||
                        !assets.Add(relative))
                        throw new InvalidDataException("Invalid or duplicate package asset path.");
                }
            }
        }
        ValidateAssetPin(node.GetProperty("projectAssets"), pins);
        ValidateAssetPin(node.GetProperty("packageLock"), pins);
        if (node.TryGetProperty("observations", out JsonElement observations))
            ValidateObservations(observations, node, pins);
        foreach (JsonElement project in node.GetProperty("projectTargets").EnumerateArray())
        {
            RequireObject(project, "identity", "target", "path", "sha256");
            string target = CanonicalPath(Text(project, "path"));
            if (!pins.TryGetValue(target, out (long Length, string Sha) pin) || pin.Sha != Text(project, "sha256"))
                throw new InvalidDataException("Project library target is outside pinned graph.");
        }
        JsonElement items = node.GetProperty("items");
        if (items.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid evaluated item inventory.");
        Dictionary<string, int> itemOrders = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (JsonElement item in items.EnumerateArray())
        {
            RequireObject(item, "kind", "order", "include", "path", "metadata", "definingProject",
                "includeExpression", "updateExpression", "removeExpression", "condition", "metadataHistory");
            string kind = Text(item, "kind");
            if (kind is not ("ProjectReference" or "PackageReference" or "Analyzer" or "AdditionalFiles" or "AnalyzerConfigFiles") ||
                item.GetProperty("path").ValueKind != (kind == "PackageReference" ? JsonValueKind.Null : JsonValueKind.String))
                throw new InvalidDataException("Unexpected evaluated item kind or path.");
            int itemOrder = item.GetProperty("order").GetInt32();
            if (itemOrder < 0 || itemOrders.GetValueOrDefault(kind) != itemOrder)
                throw new InvalidDataException("Evaluated item order is duplicated or incomplete.");
            itemOrders[kind] = itemOrder + 1;
            if (item.TryGetProperty("path", out JsonElement itemPath) && itemPath.ValueKind == JsonValueKind.String &&
                !pins.ContainsKey(CanonicalPath(itemPath.GetString()!)))
                throw new InvalidDataException("Evaluated item path is outside pinned closure.");
            if (!item.TryGetProperty("metadataHistory", out JsonElement history) || history.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Evaluated item lacks metadata history.");
            if (!pins.ContainsKey(CanonicalPath(Text(item, "definingProject"))))
                throw new InvalidDataException("Unpinned item definition.");
            foreach (JsonElement row in item.GetProperty("metadata").EnumerateArray())
                RequireObject(row, "name", "value");
            Dictionary<string, string> metadata = item.GetProperty("metadata").EnumerateArray()
                .ToDictionary(row => Text(row, "name"), row => Text(row, "value"), StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement chain in history.EnumerateArray())
            {
                if (chain.ValueKind != JsonValueKind.Array || chain.GetArrayLength() is < 1 or > 128)
                    throw new InvalidDataException("Invalid metadata predecessor chain.");
                string name = Text(chain[0], "name");
                foreach (JsonElement change in chain.EnumerateArray())
                {
                    RequireObject(change, "name", "value", "owner", "condition", "unevaluated", "line", "itemCondition");
                    if (!pins.ContainsKey(CanonicalPath(Text(change, "owner"))) ||
                        !StringComparer.OrdinalIgnoreCase.Equals(name, Text(change, "name")) ||
                        change.GetProperty("line").GetInt32() < 0)
                        throw new InvalidDataException("Invalid item metadata provenance.");
                }
                if (!metadata.Remove(name, out string? value) || value != Text(chain[chain.GetArrayLength() - 1], "value"))
                    throw new InvalidDataException("Metadata history does not end at the evaluated value.");
            }
            if (metadata.Count != 0) throw new InvalidDataException("Missing metadata history.");
        }
    }

    private static void ValidateAssetPin(JsonElement asset, IReadOnlyDictionary<string, (long Length, string Sha)> pins)
    {
        if (asset.ValueKind == JsonValueKind.Null) return;
        RequireObject(asset, "path", "byteLength", "sha256");
        string path = CanonicalPath(Text(asset, "path"));
        if (!pins.TryGetValue(path, out (long Length, string Sha) pin) || pin.Length != asset.GetProperty("byteLength").GetInt64() ||
            pin.Sha != Text(asset, "sha256")) throw new InvalidDataException("Assets or lock identity is not pinned.");
    }

    private static void ValidateRuntime(JsonElement runtime, IReadOnlyDictionary<string, (long Length, string Sha)> pins)
    {
        RequireObject(runtime, "framework", "architecture", "processPath", "assemblies");
        string process = CanonicalPath(Text(runtime, "processPath"));
        if (!pins.ContainsKey(process)) throw new InvalidDataException("Evaluation process image is not pinned.");
        JsonElement assemblies = runtime.GetProperty("assemblies");
        if (assemblies.ValueKind != JsonValueKind.Array || assemblies.GetArrayLength() == 0 ||
            assemblies.GetArrayLength() > pins.Count || string.IsNullOrWhiteSpace(Text(runtime, "framework")) ||
            string.IsNullOrWhiteSpace(Text(runtime, "architecture")))
            throw new InvalidDataException("Missing or oversized runtime inventory.");
        HashSet<string> paths = new HashSet<string>(PathComparer);
        HashSet<string> identities = new(StringComparer.Ordinal);
        HashSet<Guid> moduleIds = new HashSet<Guid>();
        foreach (JsonElement assembly in assemblies.EnumerateArray())
        {
            RequireObject(assembly, "identity", "mvid", "path", "sha256");
            string path = CanonicalPath(Text(assembly, "path"));
            if (!pins.TryGetValue(path, out (long Length, string Sha) pin) || pin.Sha != Text(assembly, "sha256") ||
                !paths.Add(path) || string.IsNullOrWhiteSpace(Text(assembly, "identity")) ||
                !identities.Add(Text(assembly, "identity")) ||
                !Guid.TryParseExact(Text(assembly, "mvid"), "D", out Guid mvid) || mvid == Guid.Empty ||
                !moduleIds.Add(mvid))
                throw new InvalidDataException("Runtime assembly identity is unpinned or ambiguous.");
        }
    }

    private static void ValidateProbes(JsonElement probes, IReadOnlyDictionary<string, (long Length, string Sha)> pins)
    {
        if (probes.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid ancestor probes.");
        HashSet<string> seen = new(PathComparer);
        foreach (JsonElement probe in probes.EnumerateArray())
        {
            RequireObject(probe, "path", "exists");
            string path = CanonicalPath(Text(probe, "path"));
            bool exists = probe.GetProperty("exists").ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new InvalidDataException("Invalid probe result.")
            };
            if (!seen.Add(path) || exists != pins.ContainsKey(path))
                throw new InvalidDataException("Negative probe inventory disagrees with pinned files.");
        }
    }

    private static void ValidateMembership(JsonElement rows, string sdkDirectory, IEnumerable<string> files)
    {
        if (rows.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid SDK directory membership.");
        Dictionary<string, string> directories = new Dictionary<string, string>(PathComparer);
        foreach (JsonElement row in rows.EnumerateArray())
        {
            RequireObject(row, "path", "sha256");
            string path = CanonicalPath(Text(row, "path"));
            if ((!PathEquals(sdkDirectory, path) && !IsUnder(sdkDirectory, path)) ||
                !IsDigest(Text(row, "sha256")) || !directories.TryAdd(path, Text(row, "sha256")))
                throw new InvalidDataException("Invalid SDK directory membership digest.");
        }
        if (!directories.ContainsKey(sdkDirectory)) throw new InvalidDataException("Missing SDK root inventory.");
        ILookup<string, string> children = files.Where(path => IsUnder(sdkDirectory, path))
            .Concat(directories.Keys.Where(path => !PathEquals(path, sdkDirectory)))
            .ToLookup(path => Path.GetDirectoryName(path)!, PathComparer);
        if (children.Any(group => !directories.ContainsKey(group.Key)))
            throw new InvalidDataException("SDK inventory has an unobserved parent.");
        foreach ((string? directory, string? digest) in directories)
        {
            // Same sorted JSON array as HB DirectoryDigest. Avoid a second
            // full UTF-8 inventory allocation for a large SDK directory.
            string[] entries = children[directory].Order(PathComparer).ToArray();
            for (int i = 1; i < entries.Length; i++)
                if (PathEquals(entries[i - 1], entries[i]))
                    throw new InvalidDataException("Duplicate SDK directory entry.");
            using SHA256 sha = SHA256.Create();
            using CryptoStream sink = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            JsonSerializer.Serialize(sink, entries);
            sink.FlushFinalBlock();
            if (Convert.ToHexStringLower(sha.Hash!) != digest)
                throw new InvalidDataException("SDK membership differs from the pinned file and directory inventory.");
        }
    }

    private static void ValidateEvaluationCorrelation(JsonElement evaluation,
        IReadOnlyDictionary<string, JsonElement> nodes,
        IReadOnlyDictionary<string, (long Length, string Sha)> pins, string rootProject)
    {
        JsonElement graph = evaluation.GetProperty("graph");
        JsonElement evalNodes = graph.GetProperty("nodes");
        if (evalNodes.GetArrayLength() != nodes.Count) throw new InvalidDataException("Evaluation/closure node count differs.");
        foreach (JsonElement evaluated in evalNodes.EnumerateArray())
        {
            string path = CanonicalPath(Text(evaluated, "projectInputId"));
            if (!nodes.TryGetValue(path, out JsonElement closed) ||
                !pins.TryGetValue(path, out (long Length, string Sha) pin) || pin.Sha != nodes[path].GetProperty("projectSha256").GetString() ||
                !JsonElement.DeepEquals(evaluated.GetProperty("globalProperties"), closed.GetProperty("globalProperties")) ||
                Text(evaluated, "targetFramework") != Text(closed, "targetFramework") ||
                Text(evaluated, "configuration") != Text(closed, "configuration"))
                throw new InvalidDataException("Evaluated node differs from independently pinned closure.");
            JsonElement[] exactFiles = evaluated.GetProperty("compileItems").EnumerateArray().ToArray();
            if (exactFiles.Any(f => !pins.TryGetValue(CanonicalPath(Text(f, "path")), out (long Length, string Sha) file) ||
                file.Sha != Text(f, "sha256") || file.Length != f.GetProperty("byteLength").GetInt64()))
                throw new InvalidDataException("Compile file differs from the pinned SDK evaluation.");
            JsonElement edges = evaluated.GetProperty("projectReferences");
            JsonElement closedEdges = closed.GetProperty("references");
            if (edges.GetArrayLength() != closedEdges.GetArrayLength())
                throw new InvalidDataException("Project graph edge count differs.");
            // The graph writer sorts by full path. The exact evaluator retains source order.
            Dictionary<string, JsonElement> references = closedEdges.EnumerateArray().ToDictionary(row => CanonicalPath(Text(row, "path")), StringComparer.Ordinal);
            for (int i = 0; i < edges.GetArrayLength(); i++)
            {
                string edgePath = CanonicalPath(Text(edges[i], "path"));
                if (!references.Remove(edgePath, out JsonElement reference) ||
                    !nodes.TryGetValue(edgePath, out JsonElement child) ||
                    !DictionaryEqual(child.GetProperty("globalProperties"), reference.GetProperty("globalProperties")))
                    throw new InvalidDataException("Project graph edge identity or globals differ.");
            }
            JsonElement evalImports = evaluated.GetProperty("orderedImports");
            JsonElement closedImports = closed.GetProperty("imports");
            if (evalImports.GetArrayLength() != closedImports.GetArrayLength())
                throw new InvalidDataException("Ordered import count differs.");
            for (int i = 0; i < evalImports.GetArrayLength(); i++)
            {
                JsonElement a = evalImports[i], b = closedImports[i];
                if (a.GetProperty("order").GetInt32() != b.GetProperty("order").GetInt32() ||
                    CanonicalPath(Text(a, "path")) != CanonicalPath(Text(b, "path")) ||
                    CanonicalPath(Text(a, "owner")) != CanonicalPath(Text(b, "owner")) ||
                    Text(a, "condition") != Text(b, "condition"))
                    throw new InvalidDataException("Ordered import evidence differs.");
            }
            JsonElement assets = evaluated.GetProperty("assetsInputId");
            JsonElement closedAssets = closed.GetProperty("projectAssets");
            if (assets.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) ||
                (assets.ValueKind == JsonValueKind.Null) != (closedAssets.ValueKind == JsonValueKind.Null))
                throw new InvalidDataException("Assets presence differs across evaluation evidence.");
            if (assets.ValueKind == JsonValueKind.String &&
                CanonicalPath(assets.GetString()!) != CanonicalPath(Text(closedAssets, "path")))
                throw new InvalidDataException("Project assets path differs.");
            JsonElement evaluatedPackages = evaluated.GetProperty("packageIdentities");
            JsonElement closedPackages = closed.GetProperty("packages");
            if (closed.TryGetProperty("observations", out JsonElement observations) &&
                (!JsonElement.DeepEquals(evaluatedPackages, closedPackages) ||
                 !JsonElement.DeepEquals(evaluated.GetProperty("updateProvenance"), observations.GetProperty("updateEffects"))))
                throw new InvalidDataException("Evaluation package or item observations differ from the pinned SDK graph.");
            if (evaluatedPackages.GetArrayLength() != closedPackages.GetArrayLength())
                throw new InvalidDataException("Package identity count differs.");
            // A repeated evaluation row must not cover an omitted package.
            static (string Id, string Version, string Target) Identity(JsonElement package) =>
                (Text(package, "id"), Text(package, "version"), Text(package, "target"));
            HashSet<(string Id, string Version, string Target)> pending = closedPackages.EnumerateArray().Select(Identity).ToHashSet();
            if (pending.Count != closedPackages.GetArrayLength() ||
                evaluatedPackages.EnumerateArray().Any(package => !pending.Remove(Identity(package))))
                throw new InvalidDataException("Package identities must match the evaluated graph one-to-one.");
        }
        string evalRoot = CanonicalPath(Text(evalNodes.EnumerateArray().Single(x =>
            Text(x, "id") == Text(graph, "rootNodeId")), "projectInputId"));
        if (!PathEquals(evalRoot, rootProject)) throw new InvalidDataException("Evaluation root project differs.");
    }

    private static void ValidateRequiredNegativeProbes(JsonElement probes, JsonElement nodes, JsonElement properties)
    {
        Dictionary<string, string?> globals = properties.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString(),
            StringComparer.OrdinalIgnoreCase);
        string extensions = globals.GetValueOrDefault("MSBuildProjectExtensionsPath") ??
            globals.GetValueOrDefault("BaseIntermediateOutputPath") ?? "obj";
        if (string.IsNullOrWhiteSpace(extensions) || extensions.IndexOfAny(['$', '@', '%', '*', '?', ';']) >= 0)
            throw new InvalidDataException("Generated imports require a literal extensions path.");
        HashSet<string> observed = probes.EnumerateArray().Select(p => CanonicalPath(Text(p, "path")))
            .ToHashSet(PathComparer);
        string[] names = ["global.json", "Directory.Build.props", "Directory.Build.targets",
            "Directory.Packages.props", "NuGet.Config"];
        foreach (JsonElement node in nodes.EnumerateArray())
        {
            for (DirectoryInfo? directory = new FileInfo(CanonicalPath(Text(node, "path"))).Directory;
                 directory is not null; directory = directory.Parent)
            foreach (string name in names)
                if (!observed.Contains(Path.Combine(directory.FullName, name)))
                    throw new InvalidDataException("Required ancestor probe is absent.");
            string project = CanonicalPath(Text(node, "path"));
            string directoryPath = Path.GetDirectoryName(project)!;
            string generated = Path.Combine(Path.GetFullPath(extensions, directoryPath), Path.GetFileName(project));
            if (!observed.Contains(generated + ".nuget.g.props") ||
                !observed.Contains(generated + ".nuget.g.targets") ||
                !observed.Contains(Path.Combine(directoryPath, "packages.lock.json")))
                throw new InvalidDataException("Missing generated NuGet import or default lock probe.");
            JsonElement lockIdentity = node.GetProperty("packageLock");
            if (lockIdentity.ValueKind == JsonValueKind.Object &&
                !observed.Contains(CanonicalPath(Text(lockIdentity, "path"))))
                throw new InvalidDataException("Package-lock probe is absent.");
        }
    }

    private static bool DictionaryEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != JsonValueKind.Object || right.ValueKind != JsonValueKind.Object) return false;
        if (left.EnumerateObject().Concat(right.EnumerateObject()).Any(p =>
            string.IsNullOrWhiteSpace(p.Name) || p.Value.ValueKind != JsonValueKind.String)) return false;
        Dictionary<string, string?> a = left.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString(), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string?> b = right.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString(), StringComparer.OrdinalIgnoreCase);
        return a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out string? v) && p.Value == v);
    }

    private static void RequireObject(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != names.Length ||
            names.Any(name => !value.TryGetProperty(name, out _)))
            throw new InvalidDataException("Unexpected SDK closure object shape.");
    }
    private static string Text(JsonElement value, string name) =>
        value.TryGetProperty(name, out JsonElement item) && item.ValueKind == JsonValueKind.String
            ? item.GetString()! : throw new InvalidDataException("Missing string field " + name + ".");
    private static string CanonicalPath(string path) => !path.Any(char.IsControl) && Path.IsPathFullyQualified(path) &&
        Path.GetFullPath(path) == path ? path : throw new InvalidDataException("Path is not canonical and absolute.");
    private static bool PathEquals(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
    private static bool IsUnder(string root, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static bool IsDigest(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static void Match(string actual, string expected, string label)
    { if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw new InvalidDataException(label + " mismatch."); }
    private static void CheckDigest(ReadOnlySpan<byte> bytes, string expected, string label)
    {
        if (!IsDigest(expected) || !CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(bytes), Convert.FromHexString(expected)))
            throw new InvalidDataException(label + " SHA-256 mismatch.");
    }
}
