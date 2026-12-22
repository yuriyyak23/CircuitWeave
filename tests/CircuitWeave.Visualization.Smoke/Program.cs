using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception("Studio interchange smoke: " + message);
}
static void Refuses(Action run, string message)
{
    try { run(); }
    catch (StudioVisualizationException) { return; }
    throw new Exception("Expected refusal: " + message);
}
static async Task RefusesAsync(Func<Task> run, string message)
{
    try { await run(); }
    catch (StudioVisualizationException) { return; }
    throw new Exception("Expected refusal: " + message);
}

if (args is ["--channel-intent"])
{
    ChannelIntentCoreChecks.Run();
    return;
}

HwDesign fixture = StudioDemoDesign.Create();
StudioArtifactBundleExporter exporter = new StudioArtifactBundleExporter();
StudioExportOptions options = new StudioExportOptions("synthetic-cpu", "Synthetic ADD");
StudioExportBundle bundle = exporter.Export(fixture, options);
StudioExportBundle bundle2 = exporter.Export(fixture, options);

Check(bundle.Files.Count == 5, "exact five output files");
Check(bundle.Graph.Trust == StudioDocumentTrust.StructuralOnly,
    "graph must not claim verified evidence");
Check(bundle.Graph.TopModuleId == "module:scalar_demo", "Studio graph top");
Check(bundle.Graph.Nodes.Any(n => n.Id == "hwir:scalar_demo:sum"), "HWIR operation node");
Check(bundle.Graph.Edges.Any(e =>
    e.FromId == "port:scalar_demo:a" && e.ToId == "hwir:scalar_demo:sum"),
    "operands map to local known signals");
Check(bundle.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.InputPort) == 2,
    "Studio camelCase types");
Check(bundle.SourceMap.Completeness == "partial" && bundle.SourceMap.Mappings.Count == 0,
    "no source mappings invented for synthetic fixtures");
Check(bundle.Files.All(p => bundle2.Files.TryGetValue(p.Key, out byte[]? value)
    && value.SequenceEqual(p.Value)), "byte-for-byte deterministic export");

using JsonDocument graphJson = JsonDocument.Parse(bundle.Files["graph.json"]);
Check(graphJson.RootElement.GetProperty("schemaVersion").GetString()
    == "cwstudio.graph/v1", "Studio graph version");
Check(graphJson.RootElement.GetProperty("trust").GetString()
    == "structuralOnly", "Studio trust enum is exact");
Check(graphJson.RootElement.GetProperty("topModuleId").GetString()
    == "module:scalar_demo", "Studio top ID");
Check(graphJson.RootElement.GetProperty("nodes").GetArrayLength() == bundle.Graph.Nodes.Count,
    "Studio graph node count");

using JsonDocument hwir = JsonDocument.Parse(bundle.Files["hwir-preview.json"]);
Check(hwir.RootElement.GetProperty("schemaVersion").GetString() == "hwir/v0.1",
    "Studio HwirGraphImport expects this schema");
JsonElement scalar = hwir.RootElement.GetProperty("modules")[0];
Check(scalar.GetProperty("ports")[0].GetProperty("direction").GetString() == "input",
    "camelCase port direction");
Check(scalar.GetProperty("nodes")[0].GetProperty("opcode").GetString() == "add_wrap32",
    "polymorphic HWIR node retains opcode");
Check(hwir.RootElement.GetProperty("evidence").GetArrayLength() == 0,
    "no unsupported equivalence evidence minted");

using JsonDocument project = JsonDocument.Parse(bundle.Files["studio.project.json"]);
Check(project.RootElement.GetProperty("schemaVersion").GetString() == "cwstudio.project/v1",
    "Studio project schema");
Check(project.RootElement.GetProperty("defaultGraphArtifactId").GetString() == "hwir",
    "Studio project default graph references an HWIR artifact");
Check(project.RootElement.GetProperty("artifacts")[0].GetProperty("kind").GetString()
    == "hardwareIr", "Studio artifact enum JSON compatible");
Check(project.RootElement.GetProperty("artifacts")[1].GetProperty("kind").GetString()
    == "dotGraph", "Graphviz DOT has correct artifact kind");
Check(bundle.Project.Artifacts.All(a =>
    a.ByteLength == bundle.Files[a.RelativePath].LongLength &&
    string.Equals(a.Sha256, Convert.ToHexString(SHA256.HashData(
        bundle.Files[a.RelativePath])).ToLowerInvariant(), StringComparison.Ordinal)),
    "artifact digest and lengths accurate");
Check(!bundle.Project.Artifacts.Any(a => a.RelativePath == "graph.json"),
    "Studio v1 has no JSON graph artifact kind; do not mislabel it as DOT");
Check(Encoding.UTF8.GetString(bundle.Files["graph.dot"]).Contains("digraph circuitweave",
    StringComparison.Ordinal), "DOT created without running Graphviz");

HwDesign withOrigin = fixture with
{
    Modules = [fixture.Modules[0] with
    {
        Origin = new HwSourceOrigin(
            "https://example.invalid/illustrative", "0123456789abcdef",
            "example.cs", "FixtureAssembly", "Demo", "Add", "digest-only-for-demo",
            HwSourceRole.Primary)
    }]
};
StudioSourceMap provenance = exporter.Export(withOrigin, options).SourceMap;
Check(provenance.Mappings.Count == 1 &&
    provenance.Mappings[0].GraphNodeId == "module:scalar_demo" &&
    provenance.Mappings[0].Assembly == "FixtureAssembly" &&
    provenance.Mappings[0].RtlSignal is null,
    "explicit source origin retained; no RTL signal invented");

HwBitVectorType u32 = new HwBitVectorType(32);
HwPortContract[] childPorts = [new("input", HwPortDirection.Input, u32), new("output", HwPortDirection.Output, u32)];
HwPortContract[] parentPorts = [new("a", HwPortDirection.Input, u32), new("select", HwPortDirection.Input, new HwBitVectorType(1)), new("result", HwPortDirection.Output, u32)];
HwModule child = new HwModule("child", "child", childPorts, [new HwOutputDriveNode("drive", "output", "input")], []);
HwModule parent = new HwModule("parent", "parent", parentPorts,
    [new HwWireNode("wireA", u32), new HwWireNode("wireB", u32),
     new HwMuxNode("choice", "select", "wireA", "wireB", u32), new HwOutputDriveNode("driveParent", "result", "choice")],
    [new HwInstanceNode("unit", "child", new Dictionary<string, string> { ["input"] = "a", ["output"] = "wireA" }, new Dictionary<string, string>()),
     new HwInstanceNode("unit2", "child", new Dictionary<string, string> { ["input"] = "a", ["output"] = "wireB" }, new Dictionary<string, string>())]);
HwDesign hierarchy = fixture with { TopModule = "parent", Modules = [parent, child] };
StudioExportBundle hierarchyBundle = exporter.Export(hierarchy, options);
if (args.Length == 2 && args[0] == "--emit-hierarchy")
{
    if (!Path.IsPathFullyQualified(args[1])) throw new ArgumentException("Hierarchy fixture path must be absolute.");
    File.WriteAllBytes(args[1], hierarchyBundle.Files["hwir-preview.json"]);
}
Check(hierarchyBundle.Graph.Edges.Any(e => e.FromId == "port:parent:a" && e.ToId == "instance:parent:unit" && e.Label == "input") &&
    hierarchyBundle.Graph.Edges.Any(e => e.FromId == "instance:parent:unit" && e.ToId == "hwir:parent:wireA" && e.Label == "output") &&
    hierarchyBundle.Graph.Edges.Any(e => e.FromId == "hwir:parent:wireA" && e.ToId == "hwir:parent:choice" && e.Label == "true") &&
    hierarchyBundle.Graph.Edges.Any(e => e.FromId == "hwir:parent:driveParent" && e.ToId == "port:parent:result") &&
    hierarchyBundle.Graph.Edges.Any(e => e.FromId == "port:child:input" && e.ToId == "hwir:child:drive") &&
    hierarchyBundle.Graph.Edges.Any(e => e.FromId == "hwir:child:drive" && e.ToId == "port:child:output"),
    "hierarchy pin mappings and output drives retain actual directed connections");
HwInstanceNode conflictingInstance = parent.Instances[0] with { PortConnections = new Dictionary<string, string> { ["input"] = "result", ["output"] = "a" } };
Refuses(() => exporter.Export(hierarchy with { Modules = [parent with { Nodes = [..parent.Nodes, conflictingInstance] }, child] }, options),
    "duplicate instance identities with different pin mappings must not be silently merged");

Refuses(() => exporter.Export(fixture with { TopModule = "missing" }, options),
    "missing top");
Refuses(() => exporter.Export(fixture with { SchemaVersion = "future/v77" }, options),
    "unknown HWIR schema");
Refuses(() => exporter.Export(fixture with
{
    Modules = [fixture.Modules[0], fixture.Modules[0]]
}, options), "duplicate module");
Refuses(() => exporter.Export(fixture with
{
    Modules = [fixture.Modules[0] with
    {
        Ports = [new HwPortContract("bad", HwPortDirection.Input, new HwBitVectorType(0))]
    }]
}, options), "invalid port width");
Refuses(() => exporter.Export(fixture with
{
    Modules = [fixture.Modules[0] with
    {
        Instances = [new HwInstanceNode("unresolved", "missing-module",
            new Dictionary<string,string>(), new Dictionary<string,string>())]
    }]
}, options), "unresolved unbound instance");

string dir = Path.Combine(Path.GetTempPath(),
    "cw-studio-export-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try
{
    StudioArtifactWriter writer = new StudioArtifactWriter();
    await writer.WriteAsync(bundle, dir);
    Check(File.Exists(Path.Combine(dir, "studio.project.json")), "project written");
    Check(File.Exists(Path.Combine(dir, "hwir-preview.json")), "HWIR preview written");
    await RefusesAsync(() => writer.WriteAsync(bundle, dir), "no overwrite allowed");

    string clean = Path.Combine(dir, "new");
    Directory.CreateDirectory(clean);
    StudioExportBundle corrupt = bundle with
    {
        Files = bundle.Files.ToDictionary(kv => kv.Key,
            kv => kv.Key == "graph.dot" ? Encoding.UTF8.GetBytes("tampered") : kv.Value)
    };
    await RefusesAsync(() => writer.WriteAsync(corrupt, clean), "digest mismatch");
    Check(!Directory.EnumerateFileSystemEntries(clean).Any(), "preflight rejects before write");
}
finally { Directory.Delete(dir, recursive: true); }

GraphV2CoreChecks.Run();
ChannelIntentCoreChecks.Run();
Console.WriteLine("CircuitWeave→Studio interchange smoke PASS (structural only, NOT RTL proof).");
