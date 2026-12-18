using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

internal static class FixedPipelineValidator
{
    internal static string? Check(HwModule module, int latency, CancellationToken token,
        out HwFixedPipelineInterface? pipeline)
    {
        pipeline = null;
        var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        if (registers.Length == 0 || latency is < 1 or > 64 ||
            registers[0].Enable is not { } enable || registers.Any(r => r.Enable != enable) ||
            enable == HwClockedProfiles.ValidInput ||
            !module.Ports.Any(p => p.Name == enable && p.Kind == HwSignalKind.Data &&
                p.Direction == HwPortDirection.Input && p.Type == new HwBitVectorType(1)))
            return "A fixed pipeline requires a single external enable shared by all stages.";
        var validInput = module.Ports.SingleOrDefault(p => p.Name == HwClockedProfiles.ValidInput);
        var validOutput = module.Ports.SingleOrDefault(p => p.Name == HwClockedProfiles.ValidOutput);
        if (validInput is not { Kind: HwSignalKind.Data, Direction: HwPortDirection.Input, Type.Width: 1 } ||
            validOutput is not { Kind: HwSignalKind.Data, Direction: HwPortDirection.Output, Type.Width: 1 })
            return "A fixed pipeline requires explicit one-bit valid ports.";

        var stages = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var port in module.Ports.Where(p => p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data))
            if (!stages.TryAdd(port.Name, 0)) return "Duplicate pipeline port.";
        var graph = new Dictionary<string, (HwNode Node, string[] Inputs)>(StringComparer.Ordinal);
        foreach (var node in module.Nodes)
        {
            string[]? operands = node switch
            {
                HwOperationNode o => o.Operands.ToArray(),
                HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
                HwRomReadNode rom => [rom.Address],
                HwRegisterNode r => [r.NextValue],
                HwConstantNode => [],
                HwOutputDriveNode => null,
                _ => null
            };
            if (node is HwOutputDriveNode) continue;
            if (operands is null || stages.ContainsKey(node.Id) || !graph.TryAdd(node.Id, (node, operands)))
                return "Invalid fixed pipeline value definition.";
        }
        var dependants = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var waiting = new Dictionary<string, int>(StringComparer.Ordinal);
        var ready = new Queue<string>();
        foreach (var (id, entry) in graph)
        {
            int count = 0;
            foreach (string input in entry.Inputs)
            {
                if (stages.ContainsKey(input)) continue;
                if (!graph.ContainsKey(input)) return "Undefined fixed pipeline operand.";
                if (!dependants.TryGetValue(input, out var users)) dependants.Add(input, users = []);
                users.Add(id);
                count++;
            }
            waiting.Add(id, count);
            if (count == 0) ready.Enqueue(id);
        }
        while (ready.TryDequeue(out var id))
        {
            token.ThrowIfCancellationRequested();
            var (node, operands) = graph[id];
            var timed = operands.Select(o => stages[o]).Where(depth => depth.HasValue).Distinct().ToArray();
            if (timed.Length > 1) return "A pipeline operation mixes values from different clock stages.";
            int? stage = timed.SingleOrDefault();
            if (node is HwRegisterNode)
            {
                stage = (stage ?? 0) + 1;
                if (stage > latency) return "A register exceeds the declared pipeline latency.";
            }
            stages.Add(id, stage);
            if (dependants.TryGetValue(id, out var users))
                foreach (string user in users)
                    if (--waiting[user] == 0) ready.Enqueue(user);
        }
        if (waiting.Values.Any(count => count != 0)) return "A fixed pipeline cannot contain feedback.";
        var outputs = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        if (outputs.Any(o => !stages.TryGetValue(o.Value, out int? stage) || stage != latency))
            return "Every pipeline output must reach the declared latency.";
        var validDrivers = outputs.Where(o => o.OutputPort == HwClockedProfiles.ValidOutput).ToArray();
        if (validDrivers is not [var driver]) return "Pipeline output-valid needs exactly one driver.";
        var validStages = new string[latency];
        string value = driver.Value;
        for (int i = 0; i < latency; i++)
        {
            if (!graph.TryGetValue(value, out var entry) ||
                entry.Node is not HwRegisterNode { Reset.Value: "0" } register ||
                register.Type != new HwBitVectorType(1))
                return "Pipeline output-valid must be a reset-to-zero register chain.";
            validStages[latency - 1 - i] = register.Id;
            value = register.NextValue;
        }
        if (value != HwClockedProfiles.ValidInput) return "Pipeline valid chain must start at input-valid.";
        pipeline = new(enable, [.. validStages]);
        return null;
    }
}
