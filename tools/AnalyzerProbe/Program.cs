using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
if (args.Length != 2 || args.Any(p => !Path.IsPathFullyQualified(p))) throw new ArgumentException("Expected absolute MSBuild item JSON and output paths.");
var bytes = File.ReadAllBytes(args[0]);
using var input = JsonDocument.Parse(bytes.AsMemory().Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? bytes.AsMemory(3) : bytes.AsMemory());
var items = input.RootElement.GetProperty("Items");
var loader = new Loader();
var references = new List<object>();
foreach (var item in items.GetProperty("Analyzer").EnumerateArray())
    loader.AddDependencyLocation(Path.GetFullPath(item.GetProperty("Identity").GetString()!));
foreach (var item in items.GetProperty("Analyzer").EnumerateArray())
{
    var path = Path.GetFullPath(item.GetProperty("Identity").GetString()!);
    loader.AddDependencyLocation(path);
    var errors = new List<string>();
    var reference = new AnalyzerFileReference(path, loader);
    reference.AnalyzerLoadFailed += (_, e) => errors.Add(e.Message);
    var generators = reference.GetGenerators(LanguageNames.CSharp);
    var analyzers = reference.GetAnalyzers(LanguageNames.CSharp);
    references.Add(new { path, sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
        generators = generators.Select(g => g.GetType().FullName).Order().ToArray(),
        analyzerCount = analyzers.Length, loadErrors = errors });
}
var result = new { schema = "circuitweave.analyzer-discovery/v1", disposition = "diagnostic-unqualified",
    msbuildItemsSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
    scope = "Analyzer discovery from one ResolveReferences probe. Does not execute generators, capture analyzer config or prove complete compiler inputs.",
    additionalFilesCount = items.GetProperty("AdditionalFiles").GetArrayLength(), editorConfigFilesCount = items.GetProperty("EditorConfigFiles").GetArrayLength(), references };
using var output = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None);
JsonSerializer.Serialize(output, result, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine($"Discovered {references.Count} analyzer assemblies.");
sealed class Loader : IAnalyzerAssemblyLoader
{
    private readonly Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);
    public Loader() => AssemblyLoadContext.Default.Resolving += (_, name) =>
        name.Name is not null && paths.TryGetValue(name.Name, out var path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
    public void AddDependencyLocation(string fullPath) => paths[Path.GetFileNameWithoutExtension(fullPath)] = fullPath;
    public Assembly LoadFromPath(string fullPath) => AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
}
