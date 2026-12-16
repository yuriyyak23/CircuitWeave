using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Lower a checked BIR allocation. No resource selection happens here.</summary>
internal static class RamFsmTemporalAllocation
{
    internal static void Apply(List<HwNode> nodes, RamAllocationPlan plan, CancellationToken token)
    {
        var byId = nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var additions = new List<HwNode>();
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var unit in plan.Units)
        {
            token.ThrowIfCancellationRequested();
            var type = new HwBitVectorType(unit.Width, unit.Signed ? HwSignedness.Signed : HwSignedness.Unsigned);
            string opcode = unit.Opcode ?? plan.Opcode ?? throw new InvalidDataException("Missing FU opcode.");
            var operations = new List<HwOperationNode>();
            foreach (var use in unit.Uses)
            {
                if (byId.GetValueOrDefault(use.OriginalNode) is not HwOperationNode op ||
                    op.Opcode != opcode || op.ResultType != type || op.Operands.Count != 2 ||
                    op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None ||
                    byId.GetValueOrDefault($"cw_pc_{use.Phase}") is not HwRegisterNode ||
                    !replacements.TryAdd(op.Id, unit.Id))
                    throw new InvalidDataException("RAM allocation refers to an incompatible operation or phase.");
                operations.Add(op);
            }
            string Operand(int index)
            {
                string value = operations[0].Operands[index];
                for (int i = operations.Count - 1; i >= 1; i--)
                {
                    var use = unit.Uses[i];
                    string id = (index == 0 ? use.LeftMux : use.RightMux)
                        ?? throw new InvalidDataException("Missing phase operand selector.");
                    additions.Add(new HwMuxNode(id, $"cw_pc_{use.Phase}", operations[i].Operands[index], value, type));
                    value = id;
                }
                return value;
            }
            additions.Add(new HwOperationNode(unit.Id, opcode, [Operand(0), Operand(1)], type));
        }
        if (additions.Any(node => byId.ContainsKey(node.Id)))
            throw new InvalidDataException("RAM allocation collides with an existing node.");
        string Map(string id) => replacements.GetValueOrDefault(id, id);

        var rewritten = new List<HwNode>(nodes.Count - replacements.Count + additions.Count);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            if (replacements.ContainsKey(node.Id)) continue;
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
    }
}
