using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;

// Independent re-execution against pinned graph bytes; no writes to model or references.
if (args is ["--self-test-inventory"])
{
    InventoryCompleteness.SelfTest();
    return;
}
if (args.Length is not (3 or 4 or 5 or 6 or 7 or 8 or 9) || args.Any(x => !Path.IsPathFullyQualified(x)))
    throw new ArgumentException("Expected absolute capture, graph, output, optional ReferencePath probe and optional semantic report and per-project ReferencePath probe paths.");
static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
var captureBytes = File.ReadAllBytes(args[0]);
var graphBytes = File.ReadAllBytes(args[1]);
using var graphDoc = JsonDocument.Parse(graphBytes);
var graph = graphDoc.RootElement;
if (graph.GetProperty("schema").GetString() != "hardwarebridge.msbuild-project-graph/v1" ||
    graph.GetProperty("rootInventorySha256").GetString() != Sha(captureBytes))
    throw new InvalidDataException("Graph and capture identity mismatch.");
using var captureDoc = JsonDocument.Parse(captureBytes.AsMemory().Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? captureBytes.AsMemory(3) : captureBytes.AsMemory());
var root = captureDoc.RootElement;
var modelDirectory = Directory.GetParent(Path.GetDirectoryName(Path.GetFullPath(root.GetProperty("project").GetString()!))!)!.FullName;
var output = Path.GetFullPath(args[2]);
if (output.StartsWith(Path.TrimEndingDirectorySeparator(modelDirectory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Output inside model repository is forbidden.");
var entries = graph.GetProperty("projects").EnumerateArray().ToDictionary(x => Path.GetFullPath(x.GetProperty("project").GetString()!), x => x.Clone(), StringComparer.OrdinalIgnoreCase);
string? referenceProbeSha256 = null;
string[] referencePaths;
if (args.Length >= 4)
{
    var probeBytes = File.ReadAllBytes(args[3]);
    referenceProbeSha256 = Sha(probeBytes);
    using var probeDoc = JsonDocument.Parse(probeBytes);
    var probe = probeDoc.RootElement;
    if (probe.GetProperty("schema").GetString() != "circuitweave.root-referencepath-probe/v1" ||
        probe.GetProperty("configuration").GetString() != "Debug" || !probe.GetProperty("enableInternalTestHooks").GetBoolean() ||
        !string.Equals(Path.GetFullPath(probe.GetProperty("project").GetString()!), Path.GetFullPath(root.GetProperty("project").GetString()!), StringComparison.OrdinalIgnoreCase) ||
        Sha(File.ReadAllBytes(probe.GetProperty("project").GetString()!)) != probe.GetProperty("projectSha256").GetString() ||
        Sha(File.ReadAllBytes(probe.GetProperty("assets").GetString()!)) != probe.GetProperty("assetsSha256").GetString())
        throw new InvalidDataException("ReferencePath probe or its project/assets identity differs.");
    var items = probe.GetProperty("references").EnumerateArray().Where(r => r.GetProperty("sourceTarget").GetString() == "ResolveAssemblyReference").ToArray();
    referencePaths = items.Select(r => Path.GetFullPath(r.GetProperty("path").GetString()!)).ToArray();
    if (referencePaths.Length == 0 || referencePaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != referencePaths.Length)
        throw new InvalidDataException("Framework references are empty or duplicated.");
    for (int i = 0; i < items.Length; i++)
        if (!items[i].GetProperty("exists").GetBoolean() || Sha(File.ReadAllBytes(referencePaths[i])) != items[i].GetProperty("sha256").GetString())
            throw new InvalidDataException("ReferencePath assembly changed: " + referencePaths[i]);
}
else referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
var referenceIdentities = referencePaths.Select(path => new { path, sha256 = Sha(File.ReadAllBytes(path)) }).ToArray();
var refs = referencePaths.Select(p => MetadataReference.CreateFromFile(p)).ToArray();
var rootCapturedReferences = new List<MetadataReference>();
if (root.TryGetProperty("cscReferences", out var rootCscReferences))
{
    var seenRootReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var item in rootCscReferences.EnumerateArray())
    {
        var path = Path.GetFullPath(item.GetProperty("path").GetString()!);
        if (!seenRootReferences.Add(path) || !File.Exists(path)) throw new InvalidDataException("Captured root Csc reference missing or duplicated: " + path);
        var bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != item.GetProperty("length").GetInt64() || Sha(bytes) != item.GetProperty("sha256").GetString())
            throw new InvalidDataException("Captured root Csc reference bytes changed: " + path);
        rootCapturedReferences.Add(MetadataReference.CreateFromFile(path));
    }
}
var projectFrameworkReferences = new Dictionary<string, MetadataReference[]>(StringComparer.OrdinalIgnoreCase);
string? projectProbeSha256 = null;
if (args.Length >= 6)
{
    var bytes = File.ReadAllBytes(args[5]);
    projectProbeSha256 = Sha(bytes);
    using var doc = JsonDocument.Parse(bytes);
    var probe = doc.RootElement;
    if (probe.GetProperty("schema").GetString() != "circuitweave.project-referencepath-probes/v1" ||
        probe.GetProperty("projectGraphSha256").GetString() != Sha(graphBytes) ||
        probe.GetProperty("rootProbeSha256").GetString() != referenceProbeSha256)
        throw new InvalidDataException("Per-project ReferencePath probe identity differs.");
    foreach (var project in probe.GetProperty("projects").EnumerateArray())
    {
        var path = Path.GetFullPath(project.GetProperty("project").GetString()!);
        if (!entries.TryGetValue(path, out var entry) ||
            Sha(File.ReadAllBytes(path)) != project.GetProperty("projectSha256").GetString() ||
            project.GetProperty("projectSha256").GetString() != entry.GetProperty("projectSha256").GetString() ||
            Sha(File.ReadAllBytes(project.GetProperty("assets").GetString()!)) != project.GetProperty("assetsSha256").GetString())
            throw new InvalidDataException("Per-project project or assets identity differs: " + path);
        var seenReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var references = new List<MetadataReference>();
        foreach (var item in project.GetProperty("framework").EnumerateArray())
        {
            var reference = Path.GetFullPath(item.GetProperty("path").GetString()!);
            if (!seenReferences.Add(reference) || !item.GetProperty("exists").GetBoolean() ||
                item.GetProperty("sourceTarget").GetString() != "ResolveAssemblyReference" ||
                Sha(File.ReadAllBytes(reference)) != item.GetProperty("sha256").GetString())
                throw new InvalidDataException("Per-project framework reference changed: " + reference);
            references.Add(MetadataReference.CreateFromFile(reference));
        }
        if (references.Count == 0 || !projectFrameworkReferences.TryAdd(path, references.ToArray()))
            throw new InvalidDataException("Empty or duplicate per-project references: " + path);
    }
    if (projectFrameworkReferences.Count != entries.Count)
        throw new InvalidDataException("Per-project probe does not cover the project graph.");
}
else if (entries.Values.Any(x => x.TryGetProperty("cscReferences", out _)))
{
    foreach (var pair in entries)
    {
        if (!pair.Value.TryGetProperty("cscReferences", out var capturedReferences))
            throw new InvalidDataException("Captured Csc reference closure is incomplete: " + pair.Key);
        var references = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in capturedReferences.EnumerateArray())
        {
            var path = Path.GetFullPath(item.GetProperty("path").GetString()!);
            if (!seen.Add(path) || !File.Exists(path)) throw new InvalidDataException("Captured Csc reference missing or duplicated: " + path);
            var bytes = File.ReadAllBytes(path);
            if (bytes.LongLength != item.GetProperty("length").GetInt64() || Sha(bytes) != item.GetProperty("sha256").GetString())
                throw new InvalidDataException("Captured Csc reference bytes changed: " + path);
            references.Add(MetadataReference.CreateFromFile(path));
        }
        if (references.Count == 0 || !projectFrameworkReferences.TryAdd(pair.Key, references.ToArray()))
            throw new InvalidDataException("Captured Csc references empty or duplicated: " + pair.Key);
    }
}

var projectAnalyzerProbes = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
string? projectAnalyzerProbeSha256 = null;
if (args.Length >= 8)
{
    var bytes = File.ReadAllBytes(args[7]); projectAnalyzerProbeSha256 = Sha(bytes);
    using var document = JsonDocument.Parse(bytes);
    var data = document.RootElement;
    if (data.GetProperty("schema").GetString() != "circuitweave.project-analyzer-probes/v1" || data.GetProperty("projectGraphSha256").GetString() != Sha(graphBytes))
        throw new InvalidDataException("Project analyzer probe graph mismatch.");
    foreach (var item in data.GetProperty("projects").EnumerateArray())
    {
        var path = Path.GetFullPath(item.GetProperty("project").GetString()!);
        if (!entries.TryGetValue(path, out var entry) || entry.GetProperty("projectSha256").GetString() != item.GetProperty("projectSha256").GetString() ||
            Sha(File.ReadAllBytes(path)) != item.GetProperty("projectSha256").GetString() ||
            Sha(File.ReadAllBytes(item.GetProperty("assets").GetString()!)) != item.GetProperty("assetsSha256").GetString() ||
            Sha(File.ReadAllBytes(item.GetProperty("discovery").GetString()!)) != item.GetProperty("discoverySha256").GetString() ||
            !projectAnalyzerProbes.TryAdd(path, item.Clone()))
            throw new InvalidDataException("Project analyzer probe identity mismatch: " + path);
    }
    if (projectAnalyzerProbes.Count != entries.Count) throw new InvalidDataException("Project analyzer probe incomplete.");
}
var built = new Dictionary<string, CSharpCompilation>(StringComparer.OrdinalIgnoreCase);
var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var results = new List<object>();
CSharpCompilation Build(string input)
{
    var path = Path.GetFullPath(input);
    if (built.TryGetValue(path, out var cached)) return cached;
    if (!entries.TryGetValue(path, out var entry) || !active.Add(path)) throw new InvalidDataException("Missing or cyclic project: " + path);
    if (Sha(File.ReadAllBytes(path)) != entry.GetProperty("projectSha256").GetString()) throw new InvalidDataException("Project changed: " + path);
    var properties = entry.GetProperty("properties");
    if (!LanguageVersionFacts.TryParse(properties.GetProperty("LangVersion").GetString(), out var language)) throw new InvalidDataException("Unsupported language version.");
    var defines = (properties.GetProperty("DefineConstants").GetString() ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var parse = new CSharpParseOptions(language, preprocessorSymbols: defines);
    var trees = new List<SyntaxTree>();
    var sourceIdentities = new List<object>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var file in entry.GetProperty("files").EnumerateArray())
    {
        var sourcePath = Path.GetFullPath(file.GetProperty("path").GetString()!);
        if (!seen.Add(sourcePath)) throw new InvalidDataException("Duplicate source: " + sourcePath);
        var bytes = File.ReadAllBytes(sourcePath);
        var digest = Sha(bytes);
        if (bytes.LongLength != file.GetProperty("length").GetInt64() || digest != file.GetProperty("sha256").GetString()) throw new InvalidDataException("Source changed: " + sourcePath);
        using var stream = new MemoryStream(bytes, false);
        trees.Add(CSharpSyntaxTree.ParseText(SourceText.From(stream, encoding: null, checksumAlgorithm: SourceHashAlgorithm.Sha256), parse, sourcePath));
        sourceIdentities.Add(new { path = sourcePath, sha256 = digest, length = bytes.LongLength });
    }
    var usings = new List<string>();
    foreach (var item in entry.GetProperty("globalUsings").EnumerateArray())
    {
        var name = item.GetProperty("identity").GetString() ?? "";
        var alias = item.GetProperty("alias").ValueKind == JsonValueKind.String ? item.GetProperty("alias").GetString() : null;
        var isStatic = item.GetProperty("static").ValueKind == JsonValueKind.String && string.Equals(item.GetProperty("static").GetString(), "true", StringComparison.OrdinalIgnoreCase);
        if (SyntaxFactory.ParseName(name).ContainsDiagnostics || alias is { Length: > 0 } && !SyntaxFacts.IsValidIdentifier(alias)) throw new InvalidDataException("Invalid global using.");
        usings.Add("global using " + (isStatic ? "static " : "") + (string.IsNullOrEmpty(alias) ? "" : alias + " = ") + name + ";");
    }
    var dependencies = entry.GetProperty("projectReferences").EnumerateArray().Select(x => Build(x.GetString()!).ToMetadataReference()).ToArray();
    var usingTree = CSharpSyntaxTree.ParseText(string.Join("\n", usings), parse, "<MSBuild-evaluated-global-usings>");
    var nullable = properties.GetProperty("Nullable").GetString() == "enable" ? NullableContextOptions.Enable : NullableContextOptions.Disable;
    var nameOfAssembly = properties.GetProperty("AssemblyName").GetString();
    var compilation = CSharpCompilation.Create(string.IsNullOrWhiteSpace(nameOfAssembly) ? Path.GetFileNameWithoutExtension(path) : nameOfAssembly,
        trees.Append(usingTree), (projectFrameworkReferences.TryGetValue(path, out var projectRefs) ? projectRefs : refs).Concat(dependencies), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: nullable));
    var actual = compilation.SyntaxTrees.Where(t => t != usingTree).Select(t => t.FilePath).ToArray();
    if (actual.Length != seen.Count || !seen.SetEquals(actual)) throw new InvalidDataException("Compilation tree set differs: " + path);
    object? generatorObservation = null;
    if (projectAnalyzerProbes.TryGetValue(path, out var analyzerProbe))
    {
        using var discovery = JsonDocument.Parse(File.ReadAllBytes(analyzerProbe.GetProperty("discovery").GetString()!));
        var data = discovery.RootElement;
        if (data.GetProperty("schema").GetString() != "circuitweave.analyzer-discovery/v1" || data.GetProperty("additionalFilesCount").GetInt32() != 0)
            throw new InvalidDataException("Unsupported project analyzer discovery or additional files.");
        var analyzerEntries = data.GetProperty("references").EnumerateArray().Select(x => x.Clone()).ToArray();
        var loader = new AuditAnalyzerLoader();
        foreach (var item in analyzerEntries)
        {
            var analyzerPath = Path.GetFullPath(item.GetProperty("path").GetString()!);
            if (Sha(File.ReadAllBytes(analyzerPath)) != item.GetProperty("sha256").GetString() || item.GetProperty("loadErrors").GetArrayLength() != 0)
                throw new InvalidDataException("Project analyzer changed: " + analyzerPath);
            loader.AddDependencyLocation(analyzerPath);
        }
        var generators = new List<ISourceGenerator>(); var failures = new List<string>();
        foreach (var item in analyzerEntries)
        {
            var reference = new AnalyzerFileReference(Path.GetFullPath(item.GetProperty("path").GetString()!), loader);
            reference.AnalyzerLoadFailed += (_, e) => failures.Add(e.Message);
            var found = reference.GetGenerators(LanguageNames.CSharp);
            if (found.Length != item.GetProperty("generators").GetArrayLength()) throw new InvalidDataException("Project generator discovery changed.");
            generators.AddRange(found);
        }
        if (failures.Count != 0) throw new InvalidDataException("Project generator loading failed.");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(generators, parseOptions: parse);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var result, out var diagnostics);
        var run = driver.GetRunResult();
        var outputs = run.Results.SelectMany(r => r.GeneratedSources.Select(source => new { hintName = source.HintName,
            sha256 = Sha(System.Text.Encoding.UTF8.GetBytes(source.SourceText.ToString())) })).ToArray();
        generatorObservation = new { generatorCount = generators.Count, outputCount = outputs.Length, outputs,
            diagnostics = diagnostics.Select(x => x.ToString()).ToArray(), failures = run.Results.Where(r => r.Exception is not null).Select(r => r.Exception!.ToString()).ToArray(),
            scope = "Diagnostic run without MSBuild analyzer config; not compiler-equivalent." };
        compilation = (CSharpCompilation)result;
    }
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).GroupBy(d => d.Id)
        .Select(g => new { id = g.Key, count = g.Count(), example = g.First().ToString() }).ToArray();
    built[path] = compilation;
    results.Add(new { project = path, projectSha256 = entry.GetProperty("projectSha256").GetString(), files = sourceIdentities,
        actualSyntaxTreePaths = actual, generatorObservation, diagnostics = errors });
    active.Remove(path);
    return compilation;
}
foreach (var reference in root.GetProperty("projectReferences").EnumerateArray()) Build(reference.GetString()!);
if (built.Count != entries.Count)
    throw new InvalidDataException("Graph contains unreachable projects: " + string.Join("; ", entries.Keys.Except(built.Keys, StringComparer.OrdinalIgnoreCase)));
object? rootObservation = null;
if (args.Length >= 4 || rootCapturedReferences.Count > 0)
{
    var rootPath = Path.GetFullPath(root.GetProperty("project").GetString()!);
    if (Sha(File.ReadAllBytes(rootPath)) != root.GetProperty("projectSha256").GetString()) throw new InvalidDataException("Root project changed.");
    var properties = root.GetProperty("properties");
    if (!LanguageVersionFacts.TryParse(properties.GetProperty("LangVersion").GetString(), out var language))
        throw new InvalidDataException("Unsupported root language version.");
    var defines = (properties.GetProperty("DefineConstants").GetString() ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var parse = new CSharpParseOptions(language, preprocessorSymbols: defines);
    var rootTrees = new List<SyntaxTree>();
    var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var file in root.GetProperty("files").EnumerateArray())
    {
        var sourcePath = Path.GetFullPath(file.GetProperty("path").GetString()!);
        if (!seenPaths.Add(sourcePath) || file.GetProperty("status").GetString() != "captured") throw new InvalidDataException("Duplicate or uncaptured root source: " + sourcePath);
        var bytes = File.ReadAllBytes(sourcePath);
        if (bytes.LongLength != file.GetProperty("length").GetInt64() || Sha(bytes) != file.GetProperty("sha256").GetString()) throw new InvalidDataException("Root source changed: " + sourcePath);
        using var source = new MemoryStream(bytes, false);
        rootTrees.Add(CSharpSyntaxTree.ParseText(SourceText.From(source, encoding: null, checksumAlgorithm: SourceHashAlgorithm.Sha256), parse, sourcePath));
    }
    var globalUsings = new List<string>();
    foreach (var item in root.GetProperty("globalUsings").EnumerateArray())
    {
        var name = item.GetProperty("identity").GetString() ?? "";
        var alias = item.GetProperty("alias").ValueKind == JsonValueKind.String ? item.GetProperty("alias").GetString() : null;
        var isStatic = item.GetProperty("static").ValueKind == JsonValueKind.String && string.Equals(item.GetProperty("static").GetString(), "true", StringComparison.OrdinalIgnoreCase);
        if (SyntaxFactory.ParseName(name).ContainsDiagnostics || alias is { Length: > 0 } && !SyntaxFacts.IsValidIdentifier(alias)) throw new InvalidDataException("Invalid root using.");
        globalUsings.Add("global using " + (isStatic ? "static " : "") + (string.IsNullOrEmpty(alias) ? "" : alias + " = ") + name + ";");
    }
    var usingTree = CSharpSyntaxTree.ParseText(string.Join("\n", globalUsings), parse, "<MSBuild-evaluated-global-usings>");
    var nullable = properties.GetProperty("Nullable").GetString() == "enable" ? NullableContextOptions.Enable : NullableContextOptions.Disable;
    var generatedTrees = new List<SyntaxTree>();
    if (root.TryGetProperty("generatedSources", out var capturedGeneratedSources))
    {
        foreach (var item in capturedGeneratedSources.EnumerateArray())
        {
            var sourcePath = Path.GetFullPath(item.GetProperty("path").GetString()!);
            var bytes = File.ReadAllBytes(sourcePath);
            if (bytes.LongLength != item.GetProperty("length").GetInt64() || Sha(bytes) != item.GetProperty("sha256").GetString())
                throw new InvalidDataException("Captured generated source bytes changed: " + sourcePath);
            using var source = new MemoryStream(bytes, false);
            generatedTrees.Add(CSharpSyntaxTree.ParseText(SourceText.From(source, encoding: null, checksumAlgorithm: SourceHashAlgorithm.Sha256), parse, sourcePath));
        }
    }
    string? generatorReportSha256 = null;
    if (args.Length >= 5)
    {
        var reportBytes = File.ReadAllBytes(args[4]);
        generatorReportSha256 = Sha(reportBytes);
        using var reportDoc = JsonDocument.Parse(reportBytes);
        var report = reportDoc.RootElement;
        if (report.GetProperty("schema").GetString() != "hardwarebridge.semantic-inventory/v1" ||
            report.GetProperty("sourceInventorySha256").GetString() != Sha(captureBytes) ||
            report.GetProperty("projectGraphSha256").GetString() != Sha(graphBytes)) throw new InvalidDataException("Generator report input identity differs.");
        var generator = report.GetProperty("generatorProvenance");
        if (generator.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null))
            throw new InvalidDataException("Generator provenance must be an object or null.");
        if (generator.ValueKind == JsonValueKind.Object)
        {
            if (Sha(File.ReadAllBytes(generator.GetProperty("path").GetString()!)) != generator.GetProperty("sha256").GetString())
                throw new InvalidDataException("Generator binary changed.");
            var generatedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in generator.GetProperty("generated").EnumerateArray())
            {
                var path = item.GetProperty("path").GetString()!;
                var text = item.GetProperty("text").GetString()!;
                if (!generatedPaths.Add(path) || Sha(System.Text.Encoding.UTF8.GetBytes(text)) != item.GetProperty("sha256").GetString())
                    throw new InvalidDataException("Duplicate or altered generated source: " + path);
                generatedTrees.Add(CSharpSyntaxTree.ParseText(text, parse, path));
            }
        }
    }
    CapturedGlobalOptions? globalOptions = null;
    string? globalOptionsManifestSha256 = null;
    if (args.Length == 9)
    {
        var manifestBytes = File.ReadAllBytes(args[8]); globalOptionsManifestSha256 = Sha(manifestBytes);
        using var manifest = JsonDocument.Parse(manifestBytes); var data = manifest.RootElement;
        if (data.GetProperty("schema").GetString() != "circuitweave.root-generator-global-options/v1" ||
            !string.Equals(Path.GetFullPath(data.GetProperty("project").GetString()!), rootPath, StringComparison.OrdinalIgnoreCase) ||
            Sha(File.ReadAllBytes(rootPath)) != data.GetProperty("projectSha256").GetString() ||
            Sha(File.ReadAllBytes(data.GetProperty("assets").GetString()!)) != data.GetProperty("assetsSha256").GetString() ||
            Sha(File.ReadAllBytes(data.GetProperty("sourceEditorConfig").GetString()!)) != data.GetProperty("sourceEditorConfigSha256").GetString())
            throw new InvalidDataException("Root analyzer config input identity differs.");
        var configPath = data.GetProperty("generatedGlobalConfig").GetString()!; var bytes = File.ReadAllBytes(configPath);
        if (Sha(bytes) != data.GetProperty("generatedGlobalConfigSha256").GetString()) throw new InvalidDataException("Generated analyzer config changed.");
        globalOptions = CapturedGlobalOptions.Read(System.Text.Encoding.UTF8.GetString(bytes));
    }
    object? generatorObservation = null;
    if (args.Length >= 7)
    {
        var discoveryBytes = File.ReadAllBytes(args[6]);
        using var discovery = JsonDocument.Parse(discoveryBytes);
        if (discovery.RootElement.GetProperty("schema").GetString() != "circuitweave.analyzer-discovery/v1" ||
            discovery.RootElement.GetProperty("additionalFilesCount").GetInt32() != 0)
            throw new InvalidDataException("Unsupported analyzer discovery or additional files.");
        var analyzerEntries = discovery.RootElement.GetProperty("references").EnumerateArray().Select(x => x.Clone()).ToArray();
        var loader = new AuditAnalyzerLoader();
        var generatorGroups = new List<(string Path, string Sha256, ISourceGenerator[] Generators)>();
        foreach (var item in analyzerEntries)
        {
            var path = Path.GetFullPath(item.GetProperty("path").GetString()!);
            if (Sha(File.ReadAllBytes(path)) != item.GetProperty("sha256").GetString() || item.GetProperty("loadErrors").GetArrayLength() != 0)
                throw new InvalidDataException("Analyzer changed or discovery had errors: " + path);
            loader.AddDependencyLocation(path);
        }
        var generators = new List<ISourceGenerator>();
        var failures = new List<string>();
        foreach (var item in analyzerEntries)
        {
            var reference = new AnalyzerFileReference(Path.GetFullPath(item.GetProperty("path").GetString()!), loader);
            reference.AnalyzerLoadFailed += (_, e) => failures.Add(e.Message);
            var found = reference.GetGenerators(LanguageNames.CSharp);
            if (found.Length != item.GetProperty("generators").GetArrayLength()) throw new InvalidDataException("Generator discovery changed.");
            generators.AddRange(found);
            generatorGroups.Add((Path.GetFullPath(item.GetProperty("path").GetString()!), item.GetProperty("sha256").GetString()!, found.ToArray()));
        }
        if (failures.Count != 0) throw new InvalidDataException("Generator loading failed: " + string.Join("; ", failures));
        var rootProjectPath = Path.GetFullPath(root.GetProperty("project").GetString()!);
        IEnumerable<MetadataReference> rootReferences = args.Length < 4 && rootCapturedReferences.Count > 0 ? rootCapturedReferences :
            projectFrameworkReferences.TryGetValue(rootProjectPath, out var capturedRootReferences) ? capturedRootReferences : refs;
        var inputCompilation = CSharpCompilation.Create(properties.GetProperty("AssemblyName").GetString(), rootTrees.Append(usingTree),
            rootReferences.Concat(built.Values.Select(c => c.ToMetadataReference())),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: nullable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(generators, parseOptions: parse, optionsProvider: globalOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(inputCompilation, out var generatedCompilation, out var generatorDiagnostics);
        var run = driver.GetRunResult();
        var attributed = new Dictionary<string, (string Generator, string Path, string Sha256, string Text, string TextSha256)>(StringComparer.Ordinal);
        var independentlyAttributedOutputs = new List<(string HintName, string Sha256)>();
        foreach (var group in generatorGroups)
        {
            if (group.Generators.Length == 0) continue;
            GeneratorDriver individualDriver = CSharpGeneratorDriver.Create(group.Generators, parseOptions: parse, optionsProvider: globalOptions);
            individualDriver = individualDriver.RunGeneratorsAndUpdateCompilation(inputCompilation, out _, out _);
            foreach (var generatorResult in individualDriver.GetRunResult().Results)
            foreach (var source in generatorResult.GeneratedSources)
            {
                string sourceText = source.SourceText.ToString();
                string sourceSha = Sha(System.Text.Encoding.UTF8.GetBytes(sourceText));
                if (!attributed.TryAdd(source.HintName, (Path.GetFileNameWithoutExtension(group.Path), group.Path, group.Sha256, sourceText, sourceSha)))
                    throw new InvalidDataException("Generator output hint is not uniquely attributable to an analyzer assembly: " + source.HintName);
                independentlyAttributedOutputs.Add((source.HintName, sourceSha));
            }
        }
        var aggregateOutputKeys = run.Results.SelectMany(generatorResult => generatorResult.GeneratedSources.Select(source =>
            (source.HintName, Sha(System.Text.Encoding.UTF8.GetBytes(source.SourceText.ToString()))))).OrderBy(x => x.HintName, StringComparer.Ordinal).ToArray();
        if (!aggregateOutputKeys.SequenceEqual(independentlyAttributedOutputs.OrderBy(x => x.HintName, StringComparer.Ordinal)))
            throw new InvalidDataException("Per-analyzer generated source attribution differs from the aggregate generator run.");
        var outputs = run.Results.SelectMany(generatorResult => generatorResult.GeneratedSources.Select(source => {
            string sha = Sha(System.Text.Encoding.UTF8.GetBytes(source.SourceText.ToString()));
            var owner = attributed[source.HintName];
            if (owner.TextSha256 != sha) throw new InvalidDataException("Attributed generator source bytes differ from aggregate output.");
            return new { generator = owner.Generator, generatorAssembly = owner.Path, generatorAssemblySha256 = owner.Sha256,
                hintName = source.HintName, sha256 = sha };
        })).ToArray();
        var priorHashes = generatedTrees.Select(t => Sha(System.Text.Encoding.UTF8.GetBytes(t.GetText().ToString()))).Order(StringComparer.Ordinal).ToArray();
        var allHashes = outputs.Select(x => x.sha256).Order(StringComparer.Ordinal).ToArray();
        var generatedErrors = generatedCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).GroupBy(d => d.Id)
            .Select(g => new { id = g.Key, count = g.Count(), example = g.First().ToString() }).ToArray();
        // Use the exact outputs from this run in the completeness compilation below.
        // Prior generated text remains a comparison input only; it must not conceal
        // active enum/interface/delegate declarations or generator drift.
        generatedTrees.Clear();
        generatedTrees.AddRange(run.Results.SelectMany(result => result.GeneratedSources)
            .Select(source => CSharpSyntaxTree.ParseText(source.SourceText, parse, source.HintName)));
        generatorObservation = new { discoveryPath = Path.GetFullPath(args[6]), discoverySha256 = Sha(discoveryBytes),
            globalOptionsManifestPath = args.Length == 9 ? Path.GetFullPath(args[8]) : null,
            globalOptionsManifestSha256, globalOptionCount = globalOptions?.Count,
            globalOptions = globalOptions?.Snapshot(), generatorCount = generators.Count,
            outputCount = outputs.Length, priorGeneratedCount = priorHashes.Length, outputHashesEqualPrior = priorHashes.Length == 0 ? (bool?)null : priorHashes.SequenceEqual(allHashes), outputs,
            generatedSources = run.Results.SelectMany(generatorResult => generatorResult.GeneratedSources.Select(source => { var owner = attributed[source.HintName];
                return new { generator = owner.Generator, generatorAssembly = owner.Path, generatorAssemblySha256 = owner.Sha256,
                    hintName = source.HintName, text = source.SourceText.ToString(), sha256 = owner.TextSha256 }; })).ToArray(),
            analyzerAssemblies = analyzerEntries.Select(item => new { path = item.GetProperty("path").GetString(), sha256 = item.GetProperty("sha256").GetString(), generators = item.GetProperty("generators").Clone() }).ToArray(),
            generatorDiagnostics = generatorDiagnostics.Select(d => d.ToString()).ToArray(),
            failures = run.Results.Where(r => r.Exception is not null).Select(r => r.Exception!.ToString()).ToArray(),
            compilationErrors = generatedErrors, scope = "Diagnostic run optionally uses captured global MSBuild properties; per-file editorconfig and additional files are not applied; not final compiler-equivalent generator execution." };
    }
    var rootInventoryProjectPath = Path.GetFullPath(root.GetProperty("project").GetString()!);
    IEnumerable<MetadataReference> rootInventoryReferences = args.Length < 4 && rootCapturedReferences.Count > 0 ? rootCapturedReferences :
        projectFrameworkReferences.TryGetValue(rootInventoryProjectPath, out var capturedInventoryRootReferences) ? capturedInventoryRootReferences : refs;
    var compilation = CSharpCompilation.Create(properties.GetProperty("AssemblyName").GetString(), rootTrees.Append(usingTree).Concat(generatedTrees),
        rootInventoryReferences.Concat(built.Values.Select(c => c.ToMetadataReference())),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: nullable));
    var processor = compilation.GetTypeByMetadataName("YAKSys_Hybrid_CPU.Processor") ?? throw new InvalidDataException("Processor symbol not resolved.");
    var declarations = processor.DeclaringSyntaxReferences.Select(reference => {
        var span = reference.GetSyntax().GetLocation().GetLineSpan();
        return new { path = span.Path, line = span.StartLinePosition.Line + 1, column = span.StartLinePosition.Character + 1 };
    }).OrderBy(x => x.path, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.line).ToArray();
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).GroupBy(d => d.Id)
        .Select(g => new { id = g.Key, count = g.Count(), example = g.First().ToString() }).ToArray();
    var groups = new Dictionary<INamedTypeSymbol, List<SyntaxNode>>(SymbolEqualityComparer.Default);
    var owners = new Dictionary<SyntaxTree, CSharpCompilation>();
    void Collect(CSharpCompilation owner, IEnumerable<SyntaxTree> syntaxTrees)
    {
        foreach (var tree in syntaxTrees)
        {
            owners.Add(tree, owner);
            var model = owner.GetSemanticModel(tree);
            foreach (var declaration in tree.GetRoot().DescendantNodes().Where(InventoryCompleteness.IsSourceTypeSyntax))
            {
                if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol ||
                    symbol.TypeKind is not (TypeKind.Class or TypeKind.Struct or TypeKind.Interface or TypeKind.Enum or TypeKind.Delegate)) continue;
                if (!groups.TryGetValue(symbol, out var list)) groups.Add(symbol, list = []);
                list.Add(declaration);
            }
        }
    }
    Collect(compilation, rootTrees.Concat(generatedTrees));
    foreach (var projectCompilation in built.Values)
        Collect(projectCompilation, projectCompilation.SyntaxTrees.Where(t => t.FilePath != "<MSBuild-evaluated-global-usings>"));
    var completeness = InventoryCompleteness.Check(built.Values.Prepend(compilation), groups);
    var capturedFiles = root.GetProperty("files").EnumerateArray()
        .Concat(entries.Values.SelectMany(entry => entry.GetProperty("files").EnumerateArray()))
        .GroupBy(file => Path.GetFullPath(file.GetProperty("path").GetString()!), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => {
            var hashes = group.Select(file => file.GetProperty("sha256").GetString()).Distinct(StringComparer.Ordinal).ToArray();
            if (hashes.Length != 1) throw new InvalidDataException("Conflicting captured file identities: " + group.Key);
            return hashes[0]!;
        }, StringComparer.OrdinalIgnoreCase);
    object SourceProvenance(SyntaxTree tree)
    {
        bool captured = Path.IsPathFullyQualified(tree.FilePath) && capturedFiles.TryGetValue(Path.GetFullPath(tree.FilePath), out _);
        return new { origin = captured ? "captured-source-bytes" : "generated-source-text",
            sourceSha256 = captured ? capturedFiles[Path.GetFullPath(tree.FilePath)] : null,
            textUtf8Sha256 = Sha(System.Text.Encoding.UTF8.GetBytes(tree.GetText().ToString())),
            project = owners[tree] == compilation ? rootPath : built.Single(pair => pair.Value == owners[tree]).Key };
    }
    string SymbolId(ISymbol s) => s.GetDocumentationCommentId() ?? (s.Kind + ":" + s.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat));
    string SymbolName(ISymbol s) => s.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    object[] MemberDependencies(ISymbol member)
    {
        var edges = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var reference in member.DeclaringSyntaxReferences)
        {
            var syntax = reference.GetSyntax();
            if (!owners.TryGetValue(syntax.SyntaxTree, out var owner) || member is INamedTypeSymbol) continue;
            var model = owner.GetSemanticModel(syntax.SyntaxTree);
            foreach (var node in syntax.DescendantNodesAndSelf(n => n == syntax || !InventoryCompleteness.IsSourceTypeSyntax(n)))
            {
                string? kind = node switch { InvocationExpressionSyntax => "invocation", ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax => "construction", IdentifierNameSyntax => "member-reference", _ => null };
                if (kind is null) continue;
                var target = model.GetSymbolInfo(node).Symbol;
                if (target is IMethodSymbol method && kind is "invocation" or "construction") target = (method.ReducedFrom ?? method).OriginalDefinition;
                else if (kind == "member-reference" && target is IFieldSymbol or IPropertySymbol or IEventSymbol) target = target.OriginalDefinition;
                else continue;
                if (target is null || SymbolEqualityComparer.Default.Equals(target, member)) continue;
                var id = SymbolId(target); var assembly = target.ContainingAssembly?.Identity.ToString() ?? "";
                var span = node.GetLocation().GetLineSpan();
                edges.TryAdd(kind + "|" + assembly + "|" + id, new { kind, target = id, targetAssembly = assembly,
                    targetDisplay = target.Name,
                    targetContainingType = target.ContainingType is null ? null : SymbolName(target.ContainingType.OriginalDefinition),
                    targetImplicitlyDeclared = target.IsImplicitlyDeclared,
                    firstLocation = new { file = span.Path, startLine = span.StartLinePosition.Line + 1, startColumn = span.StartLinePosition.Character + 1,
                        endLine = span.EndLinePosition.Line + 1, endColumn = span.EndLinePosition.Character + 1 } });
            }
        }
        return edges.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Value).ToArray();
    }
    string[] TypeDependencies(INamedTypeSymbol symbol, IEnumerable<SyntaxNode> declarations)
    {
        var dependencies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in declarations)
        {
            var model = owners[declaration.SyntaxTree].GetSemanticModel(declaration.SyntaxTree);
            foreach (var syntax in declaration.DescendantNodes(n => n == declaration || !InventoryCompleteness.IsSourceTypeSyntax(n)).OfType<TypeSyntax>())
                if (model.GetTypeInfo(syntax).Type is INamedTypeSymbol named && named.TypeKind != TypeKind.Error &&
                    !SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, symbol.OriginalDefinition)) dependencies.Add(SymbolName(named));
        }
        return dependencies.Order(StringComparer.Ordinal).ToArray();
    }
    var observedTypes = groups.Select(pair => new {
        id = InventoryCompleteness.Identity(pair.Key),
        symbol = pair.Key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), assembly = pair.Key.ContainingAssembly.Name,
        metadataName = pair.Key.MetadataName, namespaceName = pair.Key.ContainingNamespace?.IsGlobalNamespace == true ? "" : pair.Key.ContainingNamespace?.ToDisplayString() ?? "",
        accessibility = pair.Key.DeclaredAccessibility.ToString(),
        coverage = new { inventory = "partial-semantic", hardwareRole = "unclassified", hwir = "not-established", rtl = "not-established",
            simulation = "not-run", independentVerification = "not-run", studio = "not-published" },
        containingTypeId = pair.Key.ContainingType is null ? null : InventoryCompleteness.Identity(pair.Key.ContainingType),
        dependencies = TypeDependencies(pair.Key, pair.Value),
        attributes = pair.Key.GetAttributes().Select(a => {
            var span = a.ApplicationSyntaxReference?.GetSyntax().GetLocation().GetLineSpan();
            return new { type = a.AttributeClass?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), text = a.ApplicationSyntaxReference?.GetSyntax().ToString(),
                location = span is null ? null : new { file = span.Value.Path, startLine = span.Value.StartLinePosition.Line + 1, startColumn = span.Value.StartLinePosition.Character + 1,
                    endLine = span.Value.EndLinePosition.Line + 1, endColumn = span.Value.EndLinePosition.Character + 1 } };
        }).ToArray(),
        kind = pair.Key.TypeKind.ToString(), members = pair.Key.GetMembers().Where(m => !m.IsImplicitlyDeclared).Select(m => new {
            id = m.GetDocumentationCommentId() ?? (m.Kind + ":" + m.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)),
            symbol = m.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), kind = m.Kind.ToString(),
            accessibility = m.DeclaredAccessibility.ToString(), isStatic = m.IsStatic,
            dependencies = MemberDependencies(m),
            attributes = m.GetAttributes().Select(a => a.ApplicationSyntaxReference?.GetSyntax().ToString() ?? a.AttributeClass?.ToDisplayString()).ToArray(),
            locations = m.Locations.Where(l => l.IsInSource).Select(l => {
                var span = l.GetLineSpan();
                return new { path = span.Path, line = span.StartLinePosition.Line + 1, column = span.StartLinePosition.Character + 1,
                    endLine = span.EndLinePosition.Line + 1, endColumn = span.EndLinePosition.Character + 1 };
            }).ToArray()
        }).ToArray(), declarations = pair.Value.Select(d => {
            SyntaxToken identifier = d switch
            {
                TypeDeclarationSyntax type => type.Identifier,
                EnumDeclarationSyntax enumeration => enumeration.Identifier,
                DelegateDeclarationSyntax @delegate => @delegate.Identifier,
                _ => throw new InvalidDataException("Unsupported named type declaration syntax.")
            };
            SyntaxTokenList modifiers = d switch
            {
                TypeDeclarationSyntax type => type.Modifiers,
                EnumDeclarationSyntax enumeration => enumeration.Modifiers,
                DelegateDeclarationSyntax @delegate => @delegate.Modifiers,
                _ => default
            };
            SyntaxList<AttributeListSyntax> attributeLists = d switch
            {
                TypeDeclarationSyntax type => type.AttributeLists,
                EnumDeclarationSyntax enumeration => enumeration.AttributeLists,
                DelegateDeclarationSyntax @delegate => @delegate.AttributeLists,
                _ => default
            };
            var loc = identifier.GetLocation().GetLineSpan();
            var declarationMemberIds = pair.Key.GetMembers().Where(m => !m.IsImplicitlyDeclared && m.Locations.Any(memberLocation =>
                memberLocation.IsInSource && memberLocation.SourceTree == d.SyntaxTree && d.FullSpan.Contains(memberLocation.SourceSpan)))
                .Select(m => m.GetDocumentationCommentId() ?? (m.Kind + ":" + m.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)))
                .Order(StringComparer.Ordinal).ToArray();
            return new { path = loc.Path, line = loc.StartLinePosition.Line + 1, column = loc.StartLinePosition.Character + 1,
                endLine = loc.EndLinePosition.Line + 1, endColumn = loc.EndLinePosition.Character + 1, memberIds = declarationMemberIds,
                provenance = SourceProvenance(d.SyntaxTree),
                modifiers = modifiers.ToString(), attributes = attributeLists.Select(a => a.ToString()).ToArray() };
        }).OrderBy(d => d.path, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.line).ThenBy(d => d.column).ToArray()
    }).OrderBy(t => t.assembly, StringComparer.Ordinal).ThenBy(t => t.symbol, StringComparer.Ordinal).ToArray();
    rootObservation = new { project = rootPath, sourceCount = rootTrees.Count, generatorExecuted = generatorObservation is not null, importedGeneratedSourceCount = generatedTrees.Count, generatorReportSha256, generatorObservation,
        processor = new { symbol = processor.ToDisplayString(), kind = processor.TypeKind.ToString(), declarations }, completeness, types = observedTypes, diagnostics = errors };
}
var result = new { schema = "circuitweave.project-reference-roslyn-replay/v1", disposition = "independent-replay-unqualified",
    rootCaptureSha256 = Sha(captureBytes), projectGraphSha256 = Sha(graphBytes), roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version?.ToString(),
    referenceMode = projectFrameworkReferences.Count == entries.Count && entries.Values.Any(x => x.TryGetProperty("cscReferences", out _)) ? "per-project-captured-csc-references" : args.Length >= 6 ? "per-project-referencepath-framework" : args.Length >= 4 ? "root-referencepath-framework" : "executing-runtime", referenceProbeSha256,
    projectProbeSha256, projectAnalyzerProbeSha256, scope = "Independent replay from captured graph; each project may use identity-checked Csc metadata references, captured project ReferencePath, root ReferencePath, or runtime references in descending preference. Project dependencies are source compilation references. Root inventory compilation imports prior generated text; an optional diagnostic generator run is reported separately without MSBuild analyzer configuration. Does not attest original execution, property propagation, generator closure or compiler execution.", runtimeMetadataReferences = referenceIdentities, projects = results, rootObservation };
using var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
JsonSerializer.Serialize(target, result, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine($"Replayed {built.Count} project compilations and {results.Count} observed syntax-tree lists; unqualified.");

sealed class AuditAnalyzerLoader : IAnalyzerAssemblyLoader
{
    private readonly Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);
    public AuditAnalyzerLoader() => AssemblyLoadContext.Default.Resolving += (_, name) =>
        name.Name is not null && paths.TryGetValue(name.Name, out var path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
    public void AddDependencyLocation(string fullPath) => paths[Path.GetFileNameWithoutExtension(fullPath)] = fullPath;
    public Assembly LoadFromPath(string fullPath) => AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
}

sealed class CapturedGlobalOptions : AnalyzerConfigOptionsProvider
{
    private readonly Values values;
    private static readonly Values empty = new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
    private CapturedGlobalOptions(Dictionary<string, string> entries) => values = new(entries);
    public int Count => values.Count;
    public object Snapshot() => values.Entries.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
        .Select(pair => new { key = pair.Key, value = pair.Value }).ToArray();
    public static CapturedGlobalOptions Read(string text)
    {
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool global = false;
        foreach (var line in text.Split('\n'))
        {
            var value = line.Trim(); if (value.Length == 0 || value.StartsWith('#')) continue;
            if (value.StartsWith('[')) throw new InvalidDataException("Generated global analyzer config contains a section.");
            var equals = value.IndexOf('='); if (equals < 1) throw new InvalidDataException("Invalid global analyzer config line.");
            var key = value[..equals].Trim(); var content = value[(equals + 1)..].Trim();
            if (key.Equals("is_global", StringComparison.OrdinalIgnoreCase)) { if (content != "true") throw new InvalidDataException("Not a global analyzer config."); global = true; continue; }
            if (!entries.TryAdd(key, content)) throw new InvalidDataException("Duplicate analyzer config key.");
        }
        if (!global) throw new InvalidDataException("Missing global analyzer config marker.");
        return new(entries);
    }
    public override AnalyzerConfigOptions GlobalOptions => values;
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => empty;
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => empty;
    private sealed class Values : AnalyzerConfigOptions
    {
        public Dictionary<string, string> Entries { get; }
        public Values(Dictionary<string, string> entries) => Entries = entries;
        public int Count => Entries.Count;
        public override bool TryGetValue(string key, out string value) => Entries.TryGetValue(key, out value!);
    }
}
