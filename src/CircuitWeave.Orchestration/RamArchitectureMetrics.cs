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

    public static bool MatchesPlan(HwModule module, CircuitWeave.Frontend.RamAllocationPlan plan)
    {
        if (plan.Units.IsDefault || plan.Phases.IsDefaultOrEmpty || plan.Banks.IsDefaultOrEmpty ||
            !Matches(module, plan.Opcode, out int units, out int muxes) || units != plan.Units.Length)
            return false;
        var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        if (nodes.Keys.Count(id => id.StartsWith("cw_pc_", StringComparison.Ordinal)) != plan.PhysicalPhaseCount() + 1 ||
            nodes.Keys.Count(id => id.StartsWith("cw_mem_", StringComparison.Ordinal)) != plan.Banks.Sum(b => b.Elements))
            return false;
        foreach (var bank in plan.Banks)
            for (int i = 0; i < bank.Elements; i++)
                if (nodes.GetValueOrDefault($"cw_mem_{bank.Ordinal}_{i}") is not HwRegisterNode { Type.Width: 8 })
                    return false;
        foreach (var unit in plan.Units)
        {
            if (unit.Uses.IsDefault || unit.Uses.Length < 2 ||
                nodes.GetValueOrDefault(unit.Id) is not HwOperationNode op ||
                op.Opcode != (unit.Opcode ?? plan.Opcode) || op.ResultType.Width != unit.Width || unit.Timing is null && unit.Signed != (op.ResultType.Signedness == HwSignedness.Signed))
                return false;
            if (plan.Opcode == "mul3")
            {
                string prefix = unit.Id.Replace("shared_fu", "mul_stage");
                string result = unit.Id.Replace("shared_fu", "mul_result");
                if (unit.Timing != new CircuitWeave.Frontend.RamUnitTiming(3, 3, 4) ||
                    nodes.GetValueOrDefault(result) is not HwRegisterNode output ||
                    output.Type.Width != unit.Width || unit.Signed != (output.Type.Signedness == HwSignedness.Signed) ||
                    nodes.GetValueOrDefault(prefix + "_partial") is not HwRegisterNode ||
                    !op.Operands.SequenceEqual(new[] { prefix + "_lhs", prefix + "_slice" }))
                    return false;
            }
            else if (unit.Timing is not null) return false;
            for (int i = 1; i < unit.Uses.Length; i++)
            {
                var use = unit.Uses[i];
                if (use.LeftMux is null || use.RightMux is null ||
                    nodes.GetValueOrDefault(use.LeftMux) is not HwMuxNode left ||
                    nodes.GetValueOrDefault(use.RightMux) is not HwMuxNode right ||
                    left.Condition != $"cw_pc_{(unit.Timing is null ? use.Phase : plan.LaunchPhase(use.Phase))}" || right.Condition != left.Condition) return false;
                muxes -= 2;
            }
        }
        return muxes == 0;
    }

    internal static bool Matches(HwModule module, string? opcode, out int units, out int muxes)
    {
        const string unit = "cw_ram_shared_fu", operand = "cw_ram_share_operand_";
        var nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        units = nodes.Keys.Count(id => id == unit || id.StartsWith(unit + "_", StringComparison.Ordinal));
        muxes = nodes.Keys.Count(id => id.StartsWith(operand, StringComparison.Ordinal));
        if (opcode is null) return units == 0 && muxes == 0;
        if (units == 0 || opcode is not ("mul3" or "add,mul" or "add" or "sub" or "mul" or "and" or "or" or "xor")) return false;
        int visited = 0;
        for (int i = 0; i < units; i++)
        {
            string id = i == 0 ? unit : $"{unit}_{i}";
            if (nodes.GetValueOrDefault(id) is not HwOperationNode op || (opcode == "add,mul" ? op.Opcode is not ("add" or "mul") : op.Opcode != (opcode == "mul3" ? "mul" : opcode)) ||
                op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None ||
                op.Operands is not [var left, var right]) return false;
            if (opcode == "mul3")
            {
                string stem = id.Replace("shared_fu", "mul_stage");
                string OperandRoot(string side)
                {
                    return nodes.GetValueOrDefault($"{stem}_{side}") is HwRegisterNode reg &&
                        nodes.GetValueOrDefault(reg.NextValue) is HwMuxNode hold &&
                        nodes.GetValueOrDefault(hold.WhenTrue) is HwOperationNode
                            { Opcode: "bitcast", Operands: [var input] } ? input : "";
                }
                left = OperandRoot("lhs");
                right = OperandRoot("rhs");
            }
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
        return visited == muxes && (opcode != "add,mul" ||
            nodes.Values.OfType<HwOperationNode>().Where(op => op.Id == unit ||
                op.Id.StartsWith(unit + "_", StringComparison.Ordinal)).Select(op => op.Opcode).Distinct().Count() == 2);
    }
}
