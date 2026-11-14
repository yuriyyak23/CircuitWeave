using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.GraphNavigation;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidDataException(message);
}
var loader = new StudioWorkspaceLoader();
string scratch = Path.Combine(Path.GetTempPath(), "cw-consumer-negative-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
try
{
    var missing = await loader.OpenAsync(Path.Combine(scratch, "studio.project.json"));
    Check(!missing.Success, "Missing manifest accepted.");
    await File.WriteAllTextAsync(Path.Combine(scratch, "studio.project.json"), "{invalid");
    var invalid = await loader.OpenAsync(Path.Combine(scratch, "studio.project.json"));
    Check(!invalid.Success, "Invalid manifest accepted.");
    Console.WriteLine("PASS missing/invalid manifest refusal");
    foreach (string manifest in args)
    {
        var result = await loader.OpenAsync(Path.GetFullPath(manifest));
        Check(result.Success && result.Value is not null, "Consumer rejected publication: " + result.Error);
        var session = result.Value!;
        Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "Consumer promoted trust.");
        Check(session.Artifacts.All(a => a.HasDeclaredDigest), "Publication lacks artifact hashes.");
        int indexedRetireTraces = session.Artifacts.Count(a => a.Artifact.Kind == StudioArtifactKind.RetireTrace);
        int loadedRetireTraces = session.RetireTraces?.Count ?? 0;
        Check(indexedRetireTraces == loadedRetireTraces,
            $"Consumer dropped retire traces: indexed={indexedRetireTraces}, loaded={loadedRetireTraces}.");
        var loadedTraceDocuments = session.RetireTraces ?? Array.Empty<CircuitWeave.Studio.Traces.StudioRetireTraceDocument>();
        foreach (var trace in loadedTraceDocuments)
            Check(trace.Events.Count > 0, "Consumer loaded an empty retire trace document.");
        var extendedRetireEvents = loadedTraceDocuments.SelectMany(t => t.Events)
            .Where(e => e.RegisterWrite?.Contains("cwstudio.retire-extended/v1", StringComparison.Ordinal) == true)
            .ToArray();
        foreach (var ev in extendedRetireEvents)
            Check(ev.MemoryEffects?.Contains("cwstudio.ordered-memory-effects/v1", StringComparison.Ordinal) == true,
                "Consumer lost ordered architectural memory effects from the v1 presentation projection.");
        // Mutate only an isolated minimal copy; the supplied publication stays untouched.
        var declaredHwir = session.Project.Artifacts.Single(a => a.Id == session.Project.DefaultGraphArtifactId);
        var hwirBytes = await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(manifest))!, declaredHwir.RelativePath));
        var localArtifact = declaredHwir with { RelativePath = "candidate.json" };
        var localProject = session.Project with { Artifacts = new[] { localArtifact } };
        var localPointer = Path.Combine(scratch, "studio.project.json");
        var localHwir = Path.Combine(scratch, localArtifact.RelativePath);
        await File.WriteAllBytesAsync(localHwir, hwirBytes);
        await File.WriteAllTextAsync(localPointer, JsonSerializer.Serialize(localProject, StudioJson.Options));
        Check((await loader.OpenAsync(localPointer)).Success, "Minimal negative-test baseline failed.");
        File.Delete(localHwir);
        Check(!(await loader.OpenAsync(localPointer)).Success, "Missing HWIR accepted.");
        var staleBytes = hwirBytes.ToArray();
        staleBytes[0] ^= 1;
        await File.WriteAllBytesAsync(localHwir, staleBytes);
        var stale = await loader.OpenAsync(localPointer);
        Check(!stale.Success && stale.Error?.Contains("SHA-256", StringComparison.Ordinal) == true, "Stale HWIR not refused by digest.");
        byte[] badHwir = "{invalid"u8.ToArray();
        await File.WriteAllBytesAsync(localHwir, badHwir);
        localArtifact = localArtifact with { Sha256 = Convert.ToHexString(SHA256.HashData(badHwir)).ToLowerInvariant(), ByteLength = badHwir.Length };
        await File.WriteAllTextAsync(localPointer, JsonSerializer.Serialize(localProject with { Artifacts = new[] { localArtifact } }, StudioJson.Options));
        var malformed = await loader.OpenAsync(localPointer);
        Check(!malformed.Success && malformed.Error?.Contains("HWIR import failed", StringComparison.Ordinal) == true, "Digest-matched malformed HWIR accepted.");
        var graph = GraphNavigationIndex.Create(session.Graph);
        Check(graph.NodeCount == session.Graph.Nodes.Count && graph.EdgeCount == session.Graph.Edges.Count, "Index lost graph entries.");
        var children = new HashSet<string>(StringComparer.Ordinal);
        for (int offset = 0; ; offset += 7)
        {
            var page = graph.GetChildren(session.Graph.TopModuleId, offset, 7);
            foreach (var node in page.Items)
            {
                Check(children.Add(node.Id), "Pagination duplicated child.");
                Check(graph.GetPath(node.Id).Contains(session.Graph.TopModuleId), "Child lost owner path.");
            }
            if (!page.HasMore) { Check(children.Count == page.TotalCount, "Pagination lost child."); break; }
        }
        int excerpts = 0;
        if (session.SourceMap is { } map)
            excerpts = map.Mappings.Count(m => CapturedNodeSource.Excerpt(session, m.Source) is not null);
        int sourceCount = session.SourceInventory?.Symbols.Count ?? 0;
        if (session.SourceInventory is { } inventory)
        {
            var all = SourceInventorySearch.Find(inventory.Symbols, "");
            Check(all.Count == sourceCount, "Source search lost symbols.");
            foreach (var processor in inventory.Symbols.Where(s => s.Symbol.EndsWith("YAKSys_Hybrid_CPU.Processor", StringComparison.Ordinal)))
            {
                Check(SourceInventorySearch.Find(inventory.Symbols, processor.Symbol).Any(m => m.Symbol == processor), "Processor selection failed.");
                Check(processor.Declarations.Count > 0, "Processor partial locations missing.");
                Check(processor.Declarations.SelectMany(d => d.MemberIds ?? Array.Empty<string>()).All(id => processor.Members?.Any(m => m.Id == id) == true), "Partial member identity missing.");
            }
            if (session.CapturedSourceTexts is { Count: > 0 } && session.SourceMap?.Mappings.Any(m => m.Source.Symbol is not null) == true)
                Check(excerpts > 0, "No mapped captured source can be selected.");
        }
        Console.WriteLine(JsonSerializer.Serialize(new { status="PASS", manifest=Path.GetFullPath(manifest), modules=session.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module), instances=session.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Instance), nodes=graph.NodeCount, edges=graph.EdgeCount, sourceSymbols=sourceCount, capturedExcerpts=excerpts, retireTraceDocuments=loadedRetireTraces, retireTraceEvents=loadedTraceDocuments.Sum(t => t.Events.Count), extendedRetireEvents=extendedRetireEvents.Length, trust="StructuralOnly", negativeChecks=new[] { "missing-hwir", "stale-hwir-sha256", "digest-matched-invalid-hwir" }, scope="current Studio source APIs; no interactive UI or hardware equivalence" }));
    }
}
finally { Directory.Delete(scratch, true); }

