using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Visualization.Export;

public sealed class StudioHwirPreviewSerializer : IStudioHwirPreviewSerializer
{
    /// <summary>
    /// An inspection-only projection, NOT the normative HWIR canonical serializer.
    /// Runtime node subtypes are preserved in JSON for Studio's structural parser.
    /// Independent verification evidence is deliberately excluded.
    /// </summary>
    public byte[] Serialize(HwDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.SchemaVersion != CircuitWeaveContractVersions.Hwir)
            throw new StudioVisualizationException("Unsupported HWIR version.");
        var payload = new
        {
            design.SchemaVersion,
            design.TopModule,
            Modules = design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => new
                {
                    m.Id,
                    m.Name,
                    Ports = m.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray(),
                    Nodes = m.Nodes.Where(n => n is not HwInstanceNode)
                        .OrderBy(n => n.Id, StringComparer.Ordinal)
                        .Cast<object>().ToArray(),
                    Instances = m.Instances.Concat(m.Nodes.OfType<HwInstanceNode>())
                        .GroupBy(i => i.Id, StringComparer.Ordinal)
                        .Select(g => g.First())
                        .OrderBy(i => i.Id, StringComparer.Ordinal)
                        .Select(i => new
                        {
                            i.Id,
                            i.ModuleReference,
                            PortConnections = SortedCopy(i.PortConnections),
                            Parameters = SortedCopy(i.Parameters),
                            i.IpBindingId,
                            i.Origin
                        }).ToArray(),
                    m.Contract,
                    m.Origin,
                    ArchitecturalTags = m.ArchitecturalTags is null ? null
                        : SortedCopy(m.ArchitecturalTags)
                }).ToArray(),
            design.Toolchain,
            // An inspection export has no authority to carry forward pass claims.
            Evidence = Array.Empty<HwEvidenceReference>()
        };
        return JsonSerializer.SerializeToUtf8Bytes(payload, StudioVisualizationJson.Options);
    }

    private static SortedDictionary<string, string> SortedCopy(
        IReadOnlyDictionary<string, string> input)
    {
        SortedDictionary<string, string> copy = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string? key, string? value) in input)
            copy.Add(key, value);
        return copy;
    }
}

public sealed class StudioDotGraphExporter : IStudioDotExporter
{
    public string Render(StudioGraphSnapshot graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.SchemaVersion is not (StudioVisualizationSchemas.Graph or StudioVisualizationSchemas.GraphV2) ||
            graph.Trust != StudioDocumentTrust.StructuralOnly)
            throw new StudioVisualizationException("Expected a supported structural-only graph.");
        StringBuilder builder = new StringBuilder("digraph circuitweave {\n")
            .AppendLine("  graph [rankdir=LR];")
            .AppendLine("  node [shape=box];");
        foreach (StudioGraphNode? node in graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
            builder.Append("  ").Append(Quote(node.Id)).Append(" [label=")
                .Append(Quote(node.DisplayName)).AppendLine("];");
        foreach (StudioGraphEdge? edge in graph.Edges.OrderBy(e => e.Id, StringComparer.Ordinal))
            builder.Append("  ").Append(Quote(edge.FromId)).Append(" -> ")
                .Append(Quote(edge.ToId)).Append(" [label=")
                .Append(Quote(edge.Label ?? edge.Kind.ToString())).AppendLine("];");
        return builder.AppendLine("}").ToString();
    }

    private static string Quote(string value)
    {
        StringBuilder builder = new StringBuilder("\"");
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\': builder.Append("\\\\"); break;
                case '"': builder.Append("\\\""); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default: builder.Append(char.IsControl(c) ? ' ' : c); break;
            }
        }
        return builder.Append('"').ToString();
    }
}

public sealed class StudioArtifactBundleExporter(
    IHardwareGraphProjector graphProjector,
    IStudioHwirPreviewSerializer hwirPreviewSerializer,
    IStudioDotExporter dotExporter,
    IStudioSourceMapProvider sourceMapProvider) : IStudioArtifactBundleExporter
{
    public const string StructuralGraphArtifactId = "structural-graph";
    public const string StructuralGraphMediaType = "application/vnd.circuitweave.structural-graph+json";
    public const int MaximumStructuralGraphBytes = 16 * 1024 * 1024;

    public StudioArtifactBundleExporter() : this(
        new HwirStudioGraphProjector(),
        new StudioHwirPreviewSerializer(),
        new StudioDotGraphExporter(),
        new HwirOriginSourceMapProvider())
    {
    }

    public StudioExportBundle Export(
        HwDesign design, StudioExportOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        StudioGraphSnapshot graph = graphProjector.Project(design, options.ProjectId, options.Title, cancellationToken);
        if (options.IncludeStructuralGraph)
        {
            if (options.StructuralGraphFormat is not (StudioVisualizationSchemas.Graph or StudioVisualizationSchemas.GraphV2))
                throw new StudioVisualizationException("Unsupported structural graph format.");
            if (options.StructuralGraphFormat == StudioVisualizationSchemas.GraphV2)
            {
                if (options.StructuralGraphCanonicalHwirSha256 is not { Length: 64 } pin || !pin.All(char.IsAsciiHexDigitLower))
                    throw new StudioVisualizationException("The hierarchy graph requires a canonical HWIR pin.");
                if (new CanonicalHwirSerializer().ComputeArtifactSha256(design) != pin)
                    throw new StudioVisualizationException("The hierarchy graph HWIR pin differs from the design.");
                graph = graph with { SchemaVersion = StudioVisualizationSchemas.GraphV2,
                    Hierarchy = HwirStudioHierarchyProjection.ProjectValidated(design, cancellationToken) };
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        byte[] preview = hwirPreviewSerializer.Serialize(design);
        cancellationToken.ThrowIfCancellationRequested();
        if (options.IncludeStructuralGraph)
        {
            string? canonicalPin = options.StructuralGraphCanonicalHwirSha256;
            if (canonicalPin is not null && (canonicalPin.Length != 64 || !canonicalPin.All(char.IsAsciiHexDigitLower)))
                throw new StudioVisualizationException("Structural graph requires a lowercase SHA-256 pin.");
            graph = graph with { Provenance = new(null, null, canonicalPin ?? Sha256(preview), null, null, null) };
        }
        StudioSourceMap sourceMap = sourceMapProvider.Build(graph);
        cancellationToken.ThrowIfCancellationRequested();
        SortedDictionary<string, byte[]> files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["hwir-preview.json"] = preview,
            ["graph.json"] = StudioVisualizationJson.Serialize(graph),
            ["graph.dot"] = Encoding.UTF8.GetBytes(dotExporter.Render(graph)),
            ["source-map.json"] = StudioVisualizationJson.Serialize(sourceMap)
        };
        List<StudioArtifactReference> artifacts =
        [
            CreateReference("hwir", StudioArtifactKind.HardwareIr,
                "hwir-preview.json", "application/json"),
            CreateReference("dot", StudioArtifactKind.DotGraph,
                "graph.dot", "text/vnd.graphviz"),
            CreateReference("source-map", StudioArtifactKind.SourceMap,
                "source-map.json", "application/json")
        ];
        if (options.IncludeStructuralGraph)
        {
            if (files["graph.json"].Length > MaximumStructuralGraphBytes ||
                graph.Nodes.Any(node => node.Properties is { Count: > 512 }))
                throw new StudioVisualizationException("Structural graph exceeds the Studio inspection limits.");
            artifacts.Add(CreateReference(StructuralGraphArtifactId, StudioArtifactKind.StructuralGraph,
                "graph.json", StructuralGraphMediaType));
        }
        StudioArtifactReference CreateReference(
            string id, StudioArtifactKind kind, string path, string mediaType)
        {
            byte[] bytes = files[path];
            return new(id, kind, path, Sha256(bytes), bytes.LongLength, mediaType);
        }

        StudioProjectManifest project = new StudioProjectManifest(
            StudioVisualizationSchemas.Project, options.ProjectId,
            options.Title + " (STRUCTURAL ONLY — NOT VERIFIED)", artifacts,
            "hwir");
        files.Add("studio.project.json", StudioVisualizationJson.Serialize(project));
        if (files.Values.Sum(f => (long)f.Length) > 32L * 1024 * 1024)
            throw new StudioVisualizationException("Bundle exceeds 32 MiB.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(project, graph, sourceMap, files);
    }

    internal static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
