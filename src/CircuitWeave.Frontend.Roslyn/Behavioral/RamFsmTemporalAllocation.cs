using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Shares independent, mutually exclusive transaction FSM operations across physical FUs.</summary>
internal static class RamFsmTemporalAllocation
{
    private const string UnitId = "cw_ram_shared_fu";

    internal static void Apply(List<HwNode> nodes, IReadOnlyDictionary<string, int> operationPhases,
        string opcode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(operationPhases);
        ArgumentException.ThrowIfNullOrWhiteSpace(opcode);
        token.ThrowIfCancellationRequested();

        var byId = nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        if (byId.Count != nodes.Count) throw new InvalidDataException("Temporal allocation requires unique node ids.");
        var candidates = nodes.OfType<HwOperationNode>()
            .Where(op => operationPhases.ContainsKey(op.Id) && op.Opcode == opcode)
            .OrderBy(op => operationPhases[op.Id]).ThenBy(op => op.Id, StringComparer.Ordinal).ToArray();
        if (candidates.Length < 2)
            throw new InvalidDataException("RAM sharing requires two qualified operations in distinct FSM phases.");
        if (candidates.Any(op => op.Operands.Count != 2 || op.Overflow != HwOverflowMode.Wrap ||
                op.Faults != HwFaultSemantics.None))
            throw new InvalidDataException("RAM FSM sharing supports only binary, wrapping, no-fault operations.");
        var type = candidates[0].ResultType;
        if (candidates.Any(op => op.ResultType != type))
            throw new InvalidDataException("RAM FSM shared operations must have identical result types.");
        if (nodes.Any(n => n.Id == UnitId || n.Id.StartsWith("cw_ram_share_", StringComparison.Ordinal) ||
                n.Id.StartsWith("cw_ram_shared_fu_", StringComparison.Ordinal)))
            throw new InvalidDataException("RAM FSM temporal allocation node ids collide with source nodes.");

        var drivers = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            drivers[node.Id] = node switch
            {
                HwOperationNode op => op.Operands.ToArray(),
                HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
                HwRegisterNode => [], // Q is a sequential cut; NextValue is not a combinational driver.
                HwOutputDriveNode drive => [drive.Value],
                HwRomReadNode rom => [rom.Address],
                HwConstantNode => [],
                _ => throw new InvalidDataException("RAM FSM temporal allocation encountered an unsupported node.")
            };
        }

        // Match operations by deterministic ordinal within each phase. Every physical FU receives
        // at most one operation per phase, so same-phase operations remain independent resources.
        var phaseGroups = candidates.Where(op => operationPhases[op.Id] > 0 &&
                byId.GetValueOrDefault($"cw_pc_{operationPhases[op.Id]}") is HwRegisterNode)
            .GroupBy(op => operationPhases[op.Id]).OrderBy(group => group.Key)
            .Select(group => group.OrderBy(op => op.Id, StringComparer.Ordinal).ToArray()).ToArray();
        if (phaseGroups.Length < 2)
            throw new InvalidDataException("RAM sharing requires operations from at least two valid FSM phases.");
        if (phaseGroups.Sum(group => group.Length) != candidates.Length)
            throw new InvalidDataException("RAM sharing requires a registered phase for each candidate.");

        // Only merge an antichain. Combining two independent pairs can otherwise introduce
        // a cycle between the units when their operand dependencies run in opposite directions.
        var selected = new HashSet<string>(StringComparer.Ordinal);
        var dependencies = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<List<HwOperationNode>>();
        for (int ordinal = 0; ordinal < phaseGroups.Max(group => group.Length); ordinal++)
        {
            var group = new List<HwOperationNode>();
            var pending = new HashSet<string>(StringComparer.Ordinal);
            foreach (var phase in phaseGroups)
            {
                token.ThrowIfCancellationRequested();
                if (ordinal >= phase.Length) continue;
                var op = phase[ordinal];
                if (dependencies.Contains(op.Id) || pending.Contains(op.Id)) continue;
                var ancestors = AncestorOps(op);
                if (ancestors.Overlaps(selected) || group.Any(prior => ancestors.Contains(prior.Id))) continue;
                group.Add(op);
                pending.UnionWith(ancestors);
            }
            if (group.Count < 2) continue;
            selected.UnionWith(group.Select(op => op.Id));
            dependencies.UnionWith(pending);
            groups.Add(group);
        }
        if (groups.Count == 0)
            throw new InvalidDataException("No independent operations in different FSM phases can share the requested unit.");
        var chosenGroups = groups.ToArray();
        var additions = new List<HwNode>();
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        var chosenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int groupIndex = 0; groupIndex < chosenGroups.Length; groupIndex++)
        {
            var chosen = chosenGroups[groupIndex];
            string unitId = groupIndex == 0 ? UnitId : $"{UnitId}_{groupIndex}";
            foreach (var op in chosen) { replacements.Add(op.Id, unitId); chosenIds.Add(op.Id); }
            string SelectOperand(int operand)
            {
                // A deterministic fallback is unobservable outside the selected phases.
                string value = chosen[0].Operands[operand];
                for (int i = chosen.Count - 1; i >= 1; i--)
                {
                    string id = chosenGroups.Length == 1
                        ? $"cw_ram_share_operand_{operand}_{i}"
                        : $"cw_ram_share_operand_{groupIndex}_{operand}_{i}";
                    additions.Add(new HwMuxNode(id, $"cw_pc_{operationPhases[chosen[i].Id]}",
                        chosen[i].Operands[operand], value, type));
                    value = id;
                }
                return value;
            }
            additions.Add(new HwOperationNode(unitId, opcode,
                [SelectOperand(0), SelectOperand(1)], type));
        }
        string Map(string id) => replacements.GetValueOrDefault(id, id);

        var rewritten = new List<HwNode>(nodes.Count - chosenIds.Count + additions.Count);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            if (chosenIds.Contains(node.Id)) continue;
            rewritten.Add(node switch
            {
                HwOperationNode op => op with { Operands = op.Operands.Select(Map).ToArray() },
                HwMuxNode mux => mux with { Condition = Map(mux.Condition), WhenTrue = Map(mux.WhenTrue),
                    WhenFalse = Map(mux.WhenFalse) },
                HwRomReadNode rom => rom with { Address = Map(rom.Address) },
                HwRegisterNode register => register with { NextValue = Map(register.NextValue) },
                HwOutputDriveNode drive => drive with { Value = Map(drive.Value) },
                _ => node
            });
        }
        rewritten.AddRange(additions);
        nodes.Clear();
        nodes.AddRange(rewritten);

        HashSet<string> AncestorOps(HwOperationNode root)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var active = new HashSet<string>(StringComparer.Ordinal);
            void Visit(string id)
            {
                token.ThrowIfCancellationRequested();
                if (!byId.TryGetValue(id, out var node) || node is HwRegisterNode || visited.Contains(id)) return;
                if (!active.Add(id)) throw new InvalidDataException("RAM FSM allocation found a combinational cycle.");
                if (node is HwOperationNode op && op.Id != root.Id && op.Opcode == opcode &&
                    operationPhases.ContainsKey(op.Id)) result.Add(op.Id);
                if (drivers.TryGetValue(id, out var inputs)) foreach (var input in inputs) Visit(input);
                active.Remove(id);
                visited.Add(id);
            }
            foreach (var operandId in root.Operands) Visit(operandId);
            return result;
        }
    }
}
