using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Visualization.Export;

/// <summary>
/// A structural, read-only projection. No Roslyn admission or HWIR semantics are proven here.
/// </summary>
public sealed class HwirStudioGraphProjector : IHardwareGraphProjector
{
    public StudioGraphSnapshot Project(HwDesign design, string projectId, string title)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.SchemaVersion != CircuitWeaveContractVersions.Hwir)
            throw new StudioVisualizationException("Unsupported HWIR schema.");
        if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(title))
            throw new StudioVisualizationException("Project ID and title are required.");
        if (design.Modules is null || design.Modules.Count == 0 || design.Modules.Count > 10_000)
            throw new StudioVisualizationException("HWIR modules are absent or too numerous.");

        HashSet<string> moduleIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (HwModule? m in design.Modules)
            if (m is null || string.IsNullOrWhiteSpace(m.Id) || !moduleIds.Add(m.Id))
                throw new StudioVisualizationException("Module IDs must be nonempty and unique.");
        if (string.IsNullOrWhiteSpace(design.TopModule) || !moduleIds.Contains(design.TopModule))
            throw new StudioVisualizationException("The HWIR top module does not exist.");
        Dictionary<string, HwModule> modulesById = design.Modules.ToDictionary(m => m.Id, StringComparer.Ordinal);

        Dictionary<string, StudioGraphNode> nodes = new Dictionary<string, StudioGraphNode>(StringComparer.Ordinal);
        Dictionary<string, StudioGraphEdge> edges = new Dictionary<string, StudioGraphEdge>(StringComparer.Ordinal);
        void Node(StudioGraphNode node)
        {
            if (!nodes.TryAdd(node.Id, node))
                throw new StudioVisualizationException("Duplicate Studio graph node: " + node.Id);
        }
        void Edge(StudioGraphEdge edge)
        {
            if (!edges.TryAdd(edge.Id, edge))
                throw new StudioVisualizationException("Duplicate Studio graph edge: " + edge.Id);
        }
        void Ownership(string moduleId, string nodeId, StudioGraphEdgeKind kind = StudioGraphEdgeKind.Data) =>
            Edge(new("owns:" + nodeId, "module:" + moduleId, nodeId, kind));

        foreach (HwModule? module in design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            string moduleNodeId = "module:" + module.Id;
            Node(new StudioGraphNode(moduleNodeId, module.Name, StudioGraphNodeKind.Module,
                null, null, Source(module.Origin), Props(module.Origin, module.ArchitecturalTags)));
        }

        foreach (HwModule? module in design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            if (module.Ports is null || module.Nodes is null || module.Instances is null)
                throw new StudioVisualizationException("Null HWIR port/node/instance collection.");
            Dictionary<string, string> signals = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (HwPortContract? port in module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                if (port is null || string.IsNullOrWhiteSpace(port.Name) ||
                    port.Type is null || port.Type.Width <= 0 ||
                    port.Type.Width > 1_000_000)
                    throw new StudioVisualizationException("Invalid HWIR port.");
                string id = $"port:{module.Id}:{port.Name}";
                if (!signals.TryAdd(port.Name, id))
                    throw new StudioVisualizationException("Duplicate port name.");
                StudioGraphNodeKind kind = port.Direction switch
                {
                    HwPortDirection.Input => StudioGraphNodeKind.InputPort,
                    HwPortDirection.Output => StudioGraphNodeKind.OutputPort,
                    _ => StudioGraphNodeKind.Unknown
                };
                Node(new(id, port.Name, kind, module.Id, port.Type.Width.ToString()));
                Ownership(module.Id, id);
            }

            Dictionary<string, HwInstanceNode> instantiated = new Dictionary<string, HwInstanceNode>(StringComparer.Ordinal);
            // HWIR v0.1 permits instances in either Nodes or Instances; duplicates must agree.
            foreach (HwInstanceNode? inst in module.Instances.Concat(module.Nodes.OfType<HwInstanceNode>()))
            {
                if (inst is null || string.IsNullOrWhiteSpace(inst.Id) ||
                    string.IsNullOrWhiteSpace(inst.ModuleReference))
                    throw new StudioVisualizationException("Invalid HWIR instance.");
                if (instantiated.TryGetValue(inst.Id, out HwInstanceNode? other))
                {
                    if (other.ModuleReference != inst.ModuleReference ||
                        other.IpBindingId != inst.IpBindingId || other.Origin != inst.Origin ||
                        !SameMap(other.PortConnections, inst.PortConnections) || !SameMap(other.Parameters, inst.Parameters))
                        throw new StudioVisualizationException("Conflicting duplicate HWIR instance.");
                    continue;
                }
                instantiated.Add(inst.Id, inst);
            }

            foreach (HwNode? node in module.Nodes.Where(n => n is not HwInstanceNode)
                         .OrderBy(n => n.Id, StringComparer.Ordinal))
            {
                if (node is null || string.IsNullOrWhiteSpace(node.Id))
                    throw new StudioVisualizationException("Invalid HWIR node.");
                string id = $"hwir:{module.Id}:{node.Id}";
                if (!signals.TryAdd(node.Id, id))
                    throw new StudioVisualizationException("A HWIR node conflicts with an input/output port.");
                (StudioGraphNodeKind kind, string? name, string? width) = Describe(node);
                Node(new(id, name, kind, module.Id, width,
                    Source(node.Origin), Props(node.Origin, null)));
                Ownership(module.Id, id);
            }

            // Create only known, local data/clock connections. Unknown references remain
            // absent rather than becoming fabricated implicit nets.
            foreach (HwNode? node in module.Nodes.Where(n => n is not HwInstanceNode))
            {
                string to = $"hwir:{module.Id}:{node.Id}";
                IEnumerable<(string id, string, StudioGraphEdgeKind Data)> references = node switch
                {
                    HwOperationNode op => op.Operands.Select((id, i) =>
                        (id, i.ToString(), StudioGraphEdgeKind.Data)),
                    HwMuxNode mux => new[]
                    {
                        (mux.Condition, "condition", StudioGraphEdgeKind.Data),
                        (mux.WhenTrue, "true", StudioGraphEdgeKind.Data),
                        (mux.WhenFalse, "false", StudioGraphEdgeKind.Data)
                    },
                    HwRegisterNode reg => new[]
                    {
                        (reg.NextValue, "next", StudioGraphEdgeKind.Data),
                        (reg.Clock, "clock", StudioGraphEdgeKind.Clock)
                    },
                    HwChannelNode ch => new[]
                    {
                        (ch.Valid, "valid", StudioGraphEdgeKind.Protocol),
                        (ch.Ready, "ready", StudioGraphEdgeKind.Protocol)
                    },
                    HwOutputDriveNode drive => new[] { (drive.Value, "source", StudioGraphEdgeKind.Data) },
                    _ => []
                };
                foreach ((string? signal, string? label, StudioGraphEdgeKind kind) in references)
                {
                    if (signals.TryGetValue(signal, out string? from))
                        Edge(new($"ref:{module.Id}:{node.Id}:{label}", from, to, kind, label));
                }
                if (node is HwOutputDriveNode output && signals.TryGetValue(output.OutputPort, out string? outputId))
                    Edge(new($"drive:{module.Id}:{node.Id}", to, outputId, StudioGraphEdgeKind.Drives, output.OutputPort));
            }

            foreach (HwInstanceNode? inst in instantiated.Values.OrderBy(i => i.Id, StringComparer.Ordinal))
            {
                string id = $"instance:{module.Id}:{inst.Id}";
                Node(new(id, inst.Id, inst.IpBindingId is null
                    ? StudioGraphNodeKind.Instance : StudioGraphNodeKind.IpBlock,
                    module.Id, null, Source(inst.Origin), Props(inst.Origin, null)));
                Ownership(module.Id, id, StudioGraphEdgeKind.Instantiates);
                if (moduleIds.Contains(inst.ModuleReference))
                {
                    if (inst.IpBindingId is not null)
                        throw new StudioVisualizationException("Internal module also has external IP identity.");
                    Edge(new("target:" + id, id, "module:" + inst.ModuleReference,
                        StudioGraphEdgeKind.Instantiates));
                    HwModule child = modulesById[inst.ModuleReference];
                    foreach (HwPortContract? port in child.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
                    {
                        if (!inst.PortConnections.TryGetValue(port.Name, out string? local) || !signals.TryGetValue(local, out string? signal))
                            continue;
                        if (port.Direction == HwPortDirection.Input)
                            Edge(new($"pin:{module.Id}:{inst.Id}:{port.Name}", signal, id, StudioGraphEdgeKind.Data, port.Name));
                        else if (port.Direction == HwPortDirection.Output)
                            Edge(new($"pin:{module.Id}:{inst.Id}:{port.Name}", id, signal, StudioGraphEdgeKind.Drives, port.Name));
                    }
                }
                else if (string.IsNullOrWhiteSpace(inst.IpBindingId))
                    throw new StudioVisualizationException("Unresolved internal module without external IP ID.");
            }

            if (nodes.Count > 100_000 || edges.Count > 500_000)
                throw new StudioVisualizationException("Studio graph size limit exceeded.");
        }

        return new(
            StudioVisualizationSchemas.Graph, projectId, "module:" + design.TopModule,
            title, nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToArray(),
            edges.Values.OrderBy(e => e.Id, StringComparer.Ordinal).ToArray(),
            null, StudioDocumentTrust.StructuralOnly,
            "Structural HWIR projection only. Golden equivalence, RTL synthesis and verification NOT RUN.");
    }

    private static bool SameMap(IReadOnlyDictionary<string, string>? left, IReadOnlyDictionary<string, string>? right) =>
        left is not null && right is not null && left.Count == right.Count &&
        left.All(pair => right.TryGetValue(pair.Key, out string? value) && value == pair.Value);

    private static (StudioGraphNodeKind Kind, string Name, string? Width) Describe(HwNode node) =>
        node switch
        {
            HwOperationNode n => (StudioGraphNodeKind.Operation, n.Opcode, n.ResultType.Width.ToString()),
            HwConstantNode n => (StudioGraphNodeKind.Operation, "constant", n.Type.Width.ToString()),
            HwMuxNode n => (StudioGraphNodeKind.Operation, "mux", n.ResultType.Width.ToString()),
            HwWireNode n => (StudioGraphNodeKind.Operation, "wire", n.WireType.Width.ToString()),
            HwRegisterNode n => (StudioGraphNodeKind.Register, n.Id, n.Type.Width.ToString()),
            HwMemoryNode n => (StudioGraphNodeKind.Memory, n.Id, n.Contract.WordWidth.ToString()),
            HwChannelNode n => (StudioGraphNodeKind.Channel, n.Id, n.PayloadType.Width.ToString()),
            HwAssertionNode n => (StudioGraphNodeKind.Operation, "assert", null),
            _ => (StudioGraphNodeKind.Unknown, node.Id, null)
        };

    private static StudioSourceLocation? Source(HwSourceOrigin? origin) =>
        origin is null ? null : new(
            origin.Repository, origin.Commit, origin.Path,
            origin.Line, origin.Column, origin.Type + "." + origin.Member);

    private static IReadOnlyDictionary<string, string>? Props(
        HwSourceOrigin? origin, IReadOnlyDictionary<string, string>? tags)
    {
        if (origin is null && (tags is null || tags.Count == 0)) return null;
        SortedDictionary<string, string> props = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (tags is not null)
            foreach ((string? key, string? value) in tags)
                props["arch:" + key] = value;
        if (origin is not null)
        {
            props["assembly"] = origin.Assembly;
            props["sourceIdentityDigest"] = origin.IdentityDigest;
            props["sourceRole"] = origin.Role.ToString();
        }
        return props;
    }
}

public sealed class HwirOriginSourceMapProvider : IStudioSourceMapProvider
{
    public StudioSourceMap Build(StudioGraphSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Trust == StudioDocumentTrust.VerifiedEvidence)
            throw new StudioVisualizationException("An unqualified projection cannot mint verified source links.");
        StudioSourceMapping[] entries = snapshot.Nodes
            .Where(n => n.Source is not null)
            .OrderBy(n => n.Id, StringComparer.Ordinal)
            .Select(n => new StudioSourceMapping(
                n.Id, n.Source!,
                n.Properties?.GetValueOrDefault("assembly") ?? "",
                n.Properties?.GetValueOrDefault("sourceIdentityDigest") ?? "",
                n.Properties?.GetValueOrDefault("sourceRole") ?? "",
                n.Id.StartsWith("hwir:", StringComparison.Ordinal) ? n.Id[5..] : null))
            .ToArray();
        return new(StudioVisualizationSchemas.SourceMap, snapshot.SnapshotId, "partial", entries);
    }
}
