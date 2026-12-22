using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Visualization.Export;

/// <summary>Occurrence paths and connections from the declared HWIR instance graph.</summary>
public static class HwirStudioHierarchyProjection
{
    public const int MaximumOccurrences = 4096;
    public const int MaximumRows = 65536;
    public const int MaximumDepth = 128;
    public const int MaximumSegmentBytes = 1024;

    public static StudioHierarchy Project(HwDesign design, CancellationToken token = default)
    {
        return ProjectGraph(design, "hierarchy-validation", "Hierarchy validation", token).Hierarchy!;
    }

    /// <summary>Projects the declared graph and its occurrences from the same HWIR.</summary>
    public static StudioGraphSnapshot ProjectGraph(HwDesign design, string projectId, string title,
        CancellationToken token = default)
    {
        StudioGraphSnapshot graph = new HwirStudioGraphProjector().Project(design, projectId, title, token);
        return graph with { SchemaVersion = StudioVisualizationSchemas.GraphV2,
            Hierarchy = ProjectValidated(design, token) };
    }

    /// <summary>Prepares source and channel declaration bytes from the same independently
    /// pinned intent. The caller decides whether to attach the pair to an admitted publication.</summary>
    public static (byte[] SourceIntent, byte[] ChannelIntent) ProjectDeclaredChannels(
        HwDesign design, ReadOnlySpan<byte> sourceIntent, string sourceIntentSha256,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (sourceIntent.Length is < 1 or > 256 * 1024)
            throw Invalid("Invalid source intent size.");

        byte[] source = sourceIntent.ToArray();
        HwSequentialIntentV1 intent = HwSequentialIntentReader.ReadPinned(source, sourceIntentSha256, design, token);
        HashSet<string> channelModules = intent.Channels.Select(row => row.ModuleId).ToHashSet(StringComparer.Ordinal);
        foreach (HwModule module in design.Modules)
        {
            token.ThrowIfCancellationRequested();
            if (!FitsIdentifier(module.Id))
                throw Invalid("Channel intent HWIR module identifier exceeds its byte bound.");
            if (!channelModules.Contains(module.Id)) continue;
            foreach (HwPortContract port in module.Ports)
            {
                token.ThrowIfCancellationRequested();
                if (!FitsIdentifier(port.Name))
                    throw Invalid("Channel intent HWIR port identifier exceeds its byte bound.");
            }
        }

        var clocks = intent.Clocks.ToDictionary(clock => clock.ModuleId, clock => clock.ClockPort, StringComparer.Ordinal);
        var rows = intent.Channels.OrderBy(row => row.ModuleId, StringComparer.Ordinal)
            .ThenBy(row => row.ChannelNodeId, StringComparer.Ordinal)
            .Select(row => new
            {
                moduleId = row.ModuleId,
                channelNodeId = row.ChannelNodeId,
                clockPort = clocks[row.ModuleId],
                payloadPort = row.PayloadPort,
                validPort = row.ValidPort,
                readyPort = row.ReadyPort,
                protocol = "ready-valid",
                holdPayloadWhileStalled = row.HoldPayloadWhileStalled
            }).ToArray();
        byte[] sidecar = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-channel-intent/v1",
            canonicalHwirSha256 = intent.CanonicalHwirSha256,
            sequentialIntentSha256 = sourceIntentSha256,
            channels = rows
        });
        if (sidecar.Length > 256 * 1024)
            throw Invalid("Channel intent exceeds its byte bound.");

        token.ThrowIfCancellationRequested();
        return (source, sidecar);

        static bool FitsIdentifier(string value) =>
            !string.IsNullOrWhiteSpace(value) && Encoding.UTF8.GetByteCount(value) <= MaximumSegmentBytes;
    }

    internal static StudioHierarchy ProjectValidated(HwDesign design, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Dictionary<string, HwModule> modules = design.Modules.ToDictionary(module => module.Id, StringComparer.Ordinal);
        if (!modules.ContainsKey(design.TopModule)) throw Invalid("Missing top module.");
        // The reader validates all module definitions, including those outside the top occurrence tree.
        foreach (HwModule module in modules.Values)
        {
            token.ThrowIfCancellationRequested();
            foreach (HwPortContract port in module.Ports)
            {
                token.ThrowIfCancellationRequested();
                if (port.Direction is not (HwPortDirection.Input or HwPortDirection.Output) ||
                    !Enum.IsDefined(port.Kind))
                    throw Invalid("Hierarchy requires a supported input or output port contract.");
                RequireType(port.Type);
            }
        }
        List<StudioHierarchyInstance> instances = new List<StudioHierarchyInstance>();
        List<StudioHierarchyPortBinding> ports = new List<StudioHierarchyPortBinding>();
        List<StudioHierarchyChannel> channels = new List<StudioHierarchyChannel>();
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        Stack<(string[] Segments, string Module, string? Parent, string? Instance, string? Ip)> pending = new Stack<(string[] Segments, string Module, string? Parent, string? Instance, string? Ip)>();
        pending.Push(([design.TopModule], design.TopModule, null, null, null));
        string top = PathId([design.TopModule]);

        while (pending.TryPop(out (string[] Segments, string Module, string? Parent, string? Instance, string? Ip) occurrence))
        {
            token.ThrowIfCancellationRequested();
            string path = PathId(occurrence.Segments);
            if (!paths.Add(path) || paths.Count > MaximumOccurrences)
                throw Invalid("Duplicate or excessive instance paths.");
            instances.Add(new(path, occurrence.Parent, occurrence.Module, occurrence.Instance, occurrence.Ip));
            if (occurrence.Ip is not null) continue;
            if (!modules.TryGetValue(occurrence.Module, out HwModule? module)) throw Invalid("Missing instance module.");
            Dictionary<string, string> signals = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, HwBitVectorType> types = new(StringComparer.Ordinal);
            Dictionary<string, HwPortContract> parentPorts = new Dictionary<string, HwPortContract>(StringComparer.Ordinal);
            HashSet<string> clockAndResetPorts = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> instanceOutputTargets = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> driven = new HashSet<string>(StringComparer.Ordinal);
            foreach (HwPortContract port in module.Ports)
            {
                token.ThrowIfCancellationRequested();
                if (!signals.TryAdd(port.Name, $"port:{module.Id}:{port.Name}")) throw Invalid("Duplicate port.");
                parentPorts.Add(port.Name, port);
                types.Add(port.Name, port.Type);
                if (port.Kind is HwSignalKind.Clock or HwSignalKind.Reset)
                    clockAndResetPorts.Add(port.Name);
                if (port.Direction == HwPortDirection.Output && port.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset))
                    instanceOutputTargets.Add(port.Name);
            }
            foreach (HwNode? node in module.Nodes.Where(node => node is not HwInstanceNode))
            {
                token.ThrowIfCancellationRequested();
                if (!signals.TryAdd(node.Id, $"hwir:{module.Id}:{node.Id}")) throw Invalid("Duplicate signal.");
                HwBitVectorType? type = node switch
                {
                    HwConstantNode constant => constant.Type,
                    HwOperationNode operation => operation.ResultType,
                    HwMuxNode mux => mux.ResultType,
                    HwRomReadNode rom => rom.ResultType,
                    HwWireNode wire => wire.WireType,
                    HwRegisterNode register => register.Type,
                    HwRam1R1WNode => new HwBitVectorType(8),
                    HwChannelNode channel => channel.PayloadType,
                    _ => null
                };
                if (type is not null)
                {
                    RequireType(type);
                    types.Add(node.Id, type);
                }
                if (node is HwWireNode) instanceOutputTargets.Add(node.Id);
                if (node is HwOutputDriveNode drive) driven.Add(drive.OutputPort);
            }
            string Signal(string id) => signals.TryGetValue(id, out string? signal) ? signal :
                throw Invalid("Unresolved parent signal.");

            foreach (HwChannelNode? channel in module.Nodes.OfType<HwChannelNode>().OrderBy(node => node.Id, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(channel.ClockDomain) || channel.PayloadType.Width <= 0)
                    throw Invalid("Invalid channel contract.");
                HwBitVectorType controlType = new(1);
                if (channel.Valid == channel.Ready || channel.Valid == channel.Id || channel.Ready == channel.Id ||
                    types.GetValueOrDefault(channel.Valid) != controlType || types.GetValueOrDefault(channel.Ready) != controlType ||
                    clockAndResetPorts.Contains(channel.Valid) || clockAndResetPorts.Contains(channel.Ready) ||
                    parentPorts.TryGetValue(channel.Valid, out var validPort) &&
                    parentPorts.TryGetValue(channel.Ready, out var readyPort) && validPort.Direction == readyPort.Direction)
                    throw Invalid("Invalid channel control signals.");
                channels.Add(new(path, Signal(channel.Id), Signal(channel.Valid), Signal(channel.Ready),
                    channel.ClockDomain, channel.PayloadType.Width, channel.PayloadType.Signedness.ToString(),
                    channel.PayloadType.FourState));
                CheckRows();
            }

            // HWIR may list the same instance in Nodes and Instances. The graph
            // projector has already checked that duplicate declarations agree.
            HwInstanceNode[] children = module.Instances.Concat(module.Nodes.OfType<HwInstanceNode>())
                .GroupBy(instance => instance.Id, StringComparer.Ordinal).Select(group => group.First())
                .OrderBy(instance => instance.Id, StringComparer.Ordinal).ToArray();
            foreach (HwInstanceNode? child in children)
            {
                token.ThrowIfCancellationRequested();
                if (occurrence.Segments.Length >= MaximumDepth) throw Invalid("Instance depth exceeds the limit.");
                if (instances.Count + pending.Count >= MaximumOccurrences)
                    throw Invalid("Instance count exceeds the limit.");
                string[] segments = [.. occurrence.Segments, child.Id];
                string childPath = PathId(segments);
                bool external = child.IpBindingId is not null;
                if (external == modules.ContainsKey(child.ModuleReference)) throw Invalid("Ambiguous instance target.");
                if (external)
                {
                    foreach ((string? pin, string? local) in child.PortConnections.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    {
                        token.ThrowIfCancellationRequested();
                        if (!types.ContainsKey(local))
                            throw Invalid("External instance connection requires a typed parent signal.");
                        ports.Add(new(path, childPath, pin, Signal(local), "ExternalContractUnavailable",
                            null, null, null, null, null));
                        CheckRows();
                    }
                }
                else
                {
                    HwModule target = modules[child.ModuleReference];
                    if (child.PortConnections.Count != target.Ports.Count) throw Invalid("Incomplete instance port mapping.");
                    foreach (HwPortContract? port in target.Ports.OrderBy(port => port.Name, StringComparer.Ordinal))
                    {
                        token.ThrowIfCancellationRequested();
                        if (!child.PortConnections.TryGetValue(port.Name, out string? local))
                            throw Invalid("Missing instance port connection.");
                        if (port.Direction is not (HwPortDirection.Input or HwPortDirection.Output) ||
                            !Enum.IsDefined(port.Kind))
                            throw Invalid("Unsupported instance port contract.");
                        if (types.GetValueOrDefault(local) != port.Type)
                            throw Invalid("Instance port type differs from its parent connection.");
                        if (port.Kind is HwSignalKind.Clock or HwSignalKind.Reset &&
                            (port.Direction != HwPortDirection.Input ||
                             !parentPorts.TryGetValue(local, out HwPortContract? parentPort) ||
                             parentPort.Direction != HwPortDirection.Input || parentPort.Kind != port.Kind))
                            throw Invalid("Instance clock/reset requires a matching parent clock/reset input.");
                        if (port.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset) && clockAndResetPorts.Contains(local))
                            throw Invalid("A parent clock or reset cannot bind to a non-clock/reset instance port.");
                        if (port.Direction == HwPortDirection.Output &&
                            (!instanceOutputTargets.Contains(local) || !driven.Add(local)))
                            throw Invalid("Instance output requires an undriven parent output or explicit wire.");
                        ports.Add(new(path, childPath, port.Name, Signal(local), "Bound", port.Direction.ToString(),
                            port.Type.Width, port.Type.Signedness.ToString(), port.Type.FourState, port.Kind.ToString()));
                        CheckRows();
                    }
                }
                pending.Push((segments, child.ModuleReference, path, child.Id, child.IpBindingId));
            }
        }
        StudioHierarchy hierarchy = new StudioHierarchy("StructuralOnly", top, instances.OrderBy(row => row.InstancePathId, StringComparer.Ordinal).ToArray(),
            ports.OrderBy(row => row.InstancePathId, StringComparer.Ordinal).ThenBy(row => row.PortId, StringComparer.Ordinal).ToArray(),
            channels.OrderBy(row => row.InstancePathId, StringComparer.Ordinal).ThenBy(row => row.LogicalNodeId, StringComparer.Ordinal).ToArray());
        token.ThrowIfCancellationRequested();
        return hierarchy;

        void CheckRows()
        {
            if ((long)ports.Count + channels.Count > MaximumRows) throw Invalid("Hierarchy row count exceeds the limit.");
        }
    }

    private static void RequireType(HwBitVectorType type)
    {
        if (type.Width is < 1 or > 1_000_000 || !Enum.IsDefined(type.Signedness))
            throw Invalid("Unsupported hierarchy signal type.");
    }

    private static string PathId(string[] segments)
    {
        foreach (string segment in segments)
            if (string.IsNullOrWhiteSpace(segment) || Encoding.UTF8.GetByteCount(segment) > MaximumSegmentBytes)
                throw Invalid("Invalid instance path segment.");
        return "instance-path:" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(segments)));
    }

    private static StudioVisualizationException Invalid(string message) => new(message);
}
