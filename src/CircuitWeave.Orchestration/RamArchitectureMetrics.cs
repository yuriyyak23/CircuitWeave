using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Physical counts in one pinned HWIR. They do not describe mapped area or timing.</summary>
public sealed record RamArchitectureMetrics(string BirSha256, string HwirSha256, string? SharedOpcode,
    int Operations, int SharedUnits, int OperandMuxes, int Registers)
{
    public bool MatchesDesign(HwModule module) =>
        Matches(module, SharedOpcode, out int units, out int muxes) && units == SharedUnits &&
        muxes == OperandMuxes && Operations == module.Nodes.OfType<HwOperationNode>().Count() &&
        Registers == module.Nodes.OfType<HwRegisterNode>().Count();

    internal static RamArchitectureMetrics Read(HwModule module, string bir, string hwir, string? opcode)
    {
        if (!HardwareBuildSession.IsSha256(bir) || !HardwareBuildSession.IsSha256(hwir) ||
            !Matches(module, opcode, out int units, out int muxes))
            throw new InvalidDataException("RAM physical allocation does not match its architecture.");
        return new(bir, hwir, opcode, module.Nodes.OfType<HwOperationNode>().Count(),
            units, muxes, module.Nodes.OfType<HwRegisterNode>().Count());
    }

    internal static bool Matches(HwModule module, string? opcode, out int units, out int muxes)
    {
        const string unit = "cw_ram_shared_fu", operand = "cw_ram_share_operand_";
        var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        units = nodes.Keys.Count(id => id == unit || id.StartsWith(unit + "_", StringComparison.Ordinal));
        muxes = nodes.Keys.Count(id => id.StartsWith(operand, StringComparison.Ordinal));
        if (opcode is null) return units == 0 && muxes == 0;
        if (units == 0 || opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor")) return false;
        int visited = 0;
        for (int i = 0; i < units; i++)
        {
            string id = i == 0 ? unit : $"{unit}_{i}";
            if (nodes.GetValueOrDefault(id) is not HwOperationNode op || op.Opcode != opcode ||
                op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None ||
                op.Operands is not [var left, var right]) return false;
            string prefix = units == 1 ? operand : $"{operand}{i}_";
            var phases = new HashSet<string>(StringComparer.Ordinal);
            // The two operand trees must select the same phase at each depth.
            for (int depth = 1; ; depth++)
            {
                if (left != $"{prefix}0_{depth}" || right != $"{prefix}1_{depth}" ||
                    nodes.GetValueOrDefault(left) is not HwMuxNode a ||
                    nodes.GetValueOrDefault(right) is not HwMuxNode b ||
                    a.ResultType != op.ResultType || b.ResultType != op.ResultType ||
                    a.Condition != b.Condition || !phases.Add(a.Condition) ||
                    !a.Condition.StartsWith("cw_pc_", StringComparison.Ordinal) || a.Condition == "cw_pc_0" ||
                    nodes.GetValueOrDefault(a.Condition) is not HwRegisterNode { Type.Width: 1 }) return false;
                visited += 2;
                left = a.WhenFalse;
                right = b.WhenFalse;
                if (!left.StartsWith(operand, StringComparison.Ordinal) &&
                    !right.StartsWith(operand, StringComparison.Ordinal)) break;
            }
        }
        return visited == muxes;
    }
}
