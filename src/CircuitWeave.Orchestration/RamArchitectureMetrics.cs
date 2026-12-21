using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Physical counts in one pinned HWIR. They do not describe mapped area or timing.</summary>
public sealed record RamArchitectureMetrics(string BirSha256, string HwirSha256, string? SharedOpcode,
    int Operations, int SharedUnits, int OperandMuxes, int Registers)
{
    /// <summary>Returns the non-dominated selections for component and declared timing costs.</summary>
    public static IReadOnlyList<string> ParetoSelections(IEnumerable<(string Selection, IReadOnlyList<int> Costs)> candidates) =>
        ParetoSelections(candidates, CancellationToken.None);

    internal static IReadOnlyList<string> ParetoSelections(IEnumerable<(string Selection, IReadOnlyList<int> Costs)> candidates,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(candidates);
        // Freeze costs before comparing: callers may supply mutable lists.
        List<(string Selection, IReadOnlyList<int> Costs)> inventory = new List<(string Selection, IReadOnlyList<int> Costs)>();
        foreach ((string Selection, IReadOnlyList<int> Costs) row in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (inventory.Count >= RamCapacitySearch.MaximumPairs + RamExplorationCapabilities.Current.BaseSelections.Length || row.Costs is null ||
                row.Costs.Count is < 1 or > 32)
                throw new ArgumentException("Pareto inventory exceeds its bounds or has no costs.", nameof(candidates));
            int[] costs = row.Costs.Take(33).ToArray();
            if (costs.Length != row.Costs.Count || costs.Length is < 1 or > 32)
                throw new ArgumentException("Inconsistent Pareto cost dimensions.", nameof(candidates));
            if (costs.Any(cost => cost < 0))
                throw new ArgumentException("Structural costs must be nonnegative.", nameof(candidates));
            inventory.Add((row.Selection, costs));
        }
        (string Selection, IReadOnlyList<int> Costs)[] rows = inventory.ToArray();
        if (rows.Any(row => string.IsNullOrWhiteSpace(row.Selection) || row.Costs is null) ||
            rows.Select(row => row.Selection).Distinct(StringComparer.Ordinal).Count() != rows.Length ||
            rows.Select(row => row.Costs.Count).Distinct().Count() > 1)
            throw new ArgumentException("Pareto candidates must have unique selections and equal cost dimensions.", nameof(candidates));

        bool Dominates(IReadOnlyList<int> candidate, IReadOnlyList<int> other)
        {
            bool strictlyBetter = false;
            for (int i = 0; i < candidate.Count; i++)
            {
                if (candidate[i] > other[i]) return false;
                strictlyBetter |= candidate[i] < other[i];
            }
            return strictlyBetter;
        }

        return Frontier(rows, (a, b) => Dominates(a.Costs, b.Costs), token)
            .Select(row => row.Selection).ToArray();
    }

    // Both cost domains use strict Pareto dominance. Keep ties in input order,
    // with no conversion between structural counts and measured quantities.
    internal static IReadOnlyList<T> Frontier<T>(IEnumerable<T> rows, Func<T, T, bool> dominates,
        CancellationToken token)
    {
        List<T> frontier = new List<T>();
        foreach (T? row in rows)
        {
            token.ThrowIfCancellationRequested();
            if (frontier.Any(other => dominates(other, row))) continue;
            frontier.RemoveAll(other => dominates(row, other));
            frontier.Add(row);
        }
        return frontier;
    }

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
        if (!plan.TryReservations(out _) || !plan.MatchesChannelPolicy() || plan.Banks.IsDefaultOrEmpty ||
            !Matches(module, plan.Opcode, out int units, out int muxes) || units != plan.Units.Length)
            return false;
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        int phases = plan.PhysicalPhaseCount() + 1;
        if (nodes.Keys.Count(id => id.StartsWith("cw_pc_", StringComparison.Ordinal)) != phases)
            return false;
        for (int phase = 0; phase < phases; phase++)
            if (nodes.GetValueOrDefault($"cw_pc_{phase}") is not HwRegisterNode pc ||
                pc.Type != new HwBitVectorType(1) || pc.Reset?.Value != (phase == 0 ? "1" : "0"))
                return false;

        if (plan.MemorySchedule is { } ports)
        {
            RamScheduledMemoryAccess[] reads = ports.Accesses.Where(a => a.OutputVersion is null).ToArray();
            if (nodes.Keys.Count(id => id.StartsWith("cw_read_", StringComparison.Ordinal)) != reads.Length) return false;
            foreach (RamScheduledMemoryAccess? read in reads)
                if (nodes.GetValueOrDefault(read.ReadRegister()) is not HwRegisterNode capture ||
                    capture.Type != new HwBitVectorType(8) || capture.Reset?.Value != "00000000" ||
                    nodes.GetValueOrDefault(capture.NextValue) is not HwMuxNode hold ||
                    hold.WhenFalse != capture.Id || hold.Condition != $"cw_pc_{plan.LaunchPhase(read.Phase) + read.Cycle}")
                    return false;
        }
        HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
        long cells = 0;
        for (int ordinal = 0; ordinal < plan.Banks.Length; ordinal++)
        {
            RamRegisterBank? bank = plan.Banks[ordinal];
            if (bank is null || bank.Ordinal != ordinal || bank.Elements <= 0 ||
                string.IsNullOrWhiteSpace(bank.Target) || !targets.Add(bank.Target))
                return false;
            cells += bank.Elements;
            if (cells > nodes.Count) return false;
            for (int i = 0; i < bank.Elements; i++)
                if (nodes.GetValueOrDefault($"cw_mem_{ordinal}_{i}") is not HwRegisterNode cell ||
                    cell.Type != new HwBitVectorType(8))
                    return false;
        }
        if (nodes.Keys.Count(id => id.StartsWith("cw_mem_", StringComparison.Ordinal)) != cells)
            return false;
        for (int lane = 0; lane < plan.Units.Length; lane++)
        {
            RamSharedUnit unit = plan.Units[lane];
            string prefix = plan.Units.Length == 1 ? "cw_ram_share_operand_" : $"cw_ram_share_operand_{lane}_";
            if (unit.Uses.IsDefaultOrEmpty ||
                unit.Id != (lane == 0 ? "cw_ram_shared_fu" : $"cw_ram_shared_fu_{lane}") ||
                unit.Uses[0].LeftMux is not null || unit.Uses[0].RightMux is not null) return false;
            for (int depth = 1; depth < unit.Uses.Length; depth++)
                if (unit.Uses[depth].LeftMux != $"{prefix}0_{depth}" ||
                    unit.Uses[depth].RightMux != $"{prefix}1_{depth}") return false;
        }
        foreach (RamSharedUnit unit in plan.Units)
        {
            if (unit.Uses.IsDefault || unit.Uses.Length < (unit.Timing is null ? 2 : 1) ||
                nodes.GetValueOrDefault(unit.Id) is not HwOperationNode op ||
                op.Opcode != (unit.Opcode ?? plan.Opcode) || op.ResultType.Width != unit.Width || unit.Timing is null && unit.Signed != (op.ResultType.Signedness == HwSignedness.Signed))
                return false;
            // Operand SSA names are resolved in TransactionFsmMaterializer before folding.
            if (unit.Uses.Any(use => string.IsNullOrWhiteSpace(use.Left) || string.IsNullOrWhiteSpace(use.Right) ||
                use.Consumers.IsDefault || use.Consumers.Any(string.IsNullOrWhiteSpace))) return false;
            // Combinational steering is emitted in Uses order, with the last
            // selector at the FU input and the first use as the implicit fallback.
            // Operand values can be aliases of other shared outputs, so validate
            // the selector topology without assuming dedicated SSA wire names.
            if (unit.Timing is null && (op.Operands is not [var leftInput, var rightInput] ||
                leftInput != unit.Uses[^1].LeftMux || rightInput != unit.Uses[^1].RightMux ||
                op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None)) return false;
            if (unit.Timing?.ResultLatency == 2)
            {
                if (nodes.GetValueOrDefault(unit.OutputWire()) is not HwRegisterNode registered ||
                    registered.Type != op.ResultType || unit.Signed != (registered.Type.Signedness == HwSignedness.Signed) ||
                    !MatchesRegisteredUnit(nodes, plan, unit, op, registered)) return false;
            }
            else if (plan.Opcode == "mul3")
            {
                string prefix = unit.Id.Replace("shared_fu", "mul_stage");
                string result = unit.Id.Replace("shared_fu", "mul_result");
                if (unit.Timing != new CircuitWeave.Frontend.RamUnitTiming(3, 3, 4) ||
                    nodes.GetValueOrDefault(result) is not HwRegisterNode output ||
                    output.Type.Width != unit.Width || unit.Signed != (output.Type.Signedness == HwSignedness.Signed) ||
                    nodes.GetValueOrDefault(prefix + "_partial") is not HwRegisterNode ||
                    !op.Operands.SequenceEqual(new[] { prefix + "_lhs", prefix + "_slice" }) ||
                    !MatchesRegisteredUnit(nodes, plan, unit, op, output))
                    return false;
            }
            else if (unit.Timing is not null) return false;
            for (int i = 1; i < unit.Uses.Length; i++)
            {
                RamUnitUse use = unit.Uses[i];
                if (use.LeftMux is null || use.RightMux is null ||
                    nodes.GetValueOrDefault(use.LeftMux) is not HwMuxNode left ||
                    nodes.GetValueOrDefault(use.RightMux) is not HwMuxNode right ||
                    left.Condition != $"cw_pc_{(unit.Timing is null ? use.Phase : plan.IssuePhase(use))}" || right.Condition != left.Condition) return false;
                if (unit.Timing is null && (left.ResultType != op.ResultType || right.ResultType != op.ResultType ||
                    i > 1 && (left.WhenFalse != unit.Uses[i - 1].LeftMux || right.WhenFalse != unit.Uses[i - 1].RightMux)))
                    return false;
                muxes -= 2;
            }
        }
        return muxes == 0;
    }

    private static bool MatchesRegisteredUnit(Dictionary<string, HwNode> nodes,
        CircuitWeave.Frontend.RamAllocationPlan plan, CircuitWeave.Frontend.RamSharedUnit unit,
        HwOperationNode multiply, HwRegisterNode result)
    {
        string prefix = unit.StagePrefix() + "_";
        HwBitVectorType bits = multiply.ResultType;

        int half = bits.Width / 2;
        bool Operation(string id, string opcode, HwBitVectorType type, params string[] inputs) =>
            nodes.GetValueOrDefault(id) is HwOperationNode op && op.Opcode == opcode &&
            op.ResultType == type && op.Operands.SequenceEqual(inputs);
        bool ClockPhase(string condition, int offset)
        {
            // Resolve the emitted OR tree to exactly the planned launch, low or high states.
            for (int i = unit.Uses.Length - 1; i > 0; i--)
            {
                string pc = $"cw_pc_{plan.IssuePhase(unit.Uses[i]) + offset}";
                if (nodes.GetValueOrDefault(condition) is not HwOperationNode
                    { Opcode: "or", ResultType.Width: 1, Operands: [var previous, var current] } || current != pc)
                    return false;
                condition = previous;
            }
            return condition == $"cw_pc_{plan.IssuePhase(unit.Uses[0]) + offset}";
        }
        bool Capture(string id, string data, HwBitVectorType type, int offset) =>
            nodes.GetValueOrDefault(id) is HwRegisterNode reg && reg.Type == type &&
            reg.Reset?.Value == new string('0', type.Width) && reg.Enable == "enable" &&
            reg.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold &&
            nodes.GetValueOrDefault("cw_pc_0") is HwRegisterNode idle && reg.Clock == idle.Clock &&
            nodes.GetValueOrDefault(reg.NextValue) is HwMuxNode mux && mux.WhenTrue == data &&
            mux.WhenFalse == id && mux.ResultType == type && ClockPhase(mux.Condition, offset);

        string? left = unit.IssueOperand(nodes, false), right = unit.IssueOperand(nodes, true);
        if (left is null || right is null) return false;
        string lhs = prefix + "lhs", rhs = prefix + "rhs", shift = prefix + "shift", mask = prefix + "mask";
        if (unit.Timing?.ResultLatency == 2)
            return multiply.Operands.SequenceEqual(new[] { lhs, rhs }) &&
                Capture(lhs, left, bits, 0) && Capture(rhs, right, bits, 0) &&
                Capture(result.Id, multiply.Id, bits, 1);
        if (bits.Width is not (32 or 64) || bits.Signedness != HwSignedness.Unsigned) return false;
        string low = prefix + "low_bits", high = prefix + "high_bits", partial = prefix + "partial";
        string shifted = prefix + "shifted", sum = prefix + "sum", converted = prefix + "result_bits";
        return Operation(prefix + "lhs_bits", "bitcast", bits, left) &&
            Operation(prefix + "rhs_bits", "bitcast", bits, right) &&
            Capture(lhs, prefix + "lhs_bits", bits, 0) && Capture(rhs, prefix + "rhs_bits", bits, 0) &&
            nodes.GetValueOrDefault(mask) is HwConstantNode m && m.Type == bits &&
            m.BitPattern == new string('0', half) + new string('1', half) &&
            nodes.GetValueOrDefault(shift) is HwConstantNode s && s.Type == new HwBitVectorType(32) &&
            s.BitPattern == Convert.ToString(half, 2).PadLeft(32, '0') &&
            Operation(low, "and", bits, rhs, mask) &&
            Operation(high, bits.Width == 32 ? "lshr32_mask5" : "lshr64_mask6", bits, rhs, shift) &&
            nodes.GetValueOrDefault(prefix + "slice") is HwMuxNode slice && slice.WhenTrue == high &&
            slice.WhenFalse == low && slice.ResultType == bits && ClockPhase(slice.Condition, 2) &&
            Capture(partial, multiply.Id, bits, 1) &&
            Operation(shifted, bits.Width == 32 ? "shl32_mask5" : "shl64_mask6", bits, multiply.Id, shift) &&
            Operation(sum, "add", bits, partial, shifted) && Operation(converted, "bitcast", result.Type, sum) &&
            Capture(result.Id, converted, result.Type, 2);
    }

    internal static bool Matches(HwModule module, string? opcode, out int units, out int muxes)
    {
        const string unit = "cw_ram_shared_fu", operand = "cw_ram_share_operand_";
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        units = nodes.Keys.Count(id => id == unit || id.StartsWith(unit + "_", StringComparison.Ordinal));
        muxes = nodes.Keys.Count(id => id.StartsWith(operand, StringComparison.Ordinal));
        bool sized = CircuitWeave.Frontend.RamAllocationPlan.TryChannelCounts(opcode, out int add, out int mul);
        if (opcode is null || !sized && CircuitWeave.Frontend.RamMemoryPortPolicy.Parse(opcode) is not null &&
            CircuitWeave.Frontend.RamAllocationPlan.RegisteredOpcode(opcode) is null) return units == 0 && muxes == 0;
        if (units == 0 || !CircuitWeave.Frontend.RamAllocationPlan.SupportsTemporalUnit(opcode)) return false;
        string? registered = CircuitWeave.Frontend.RamAllocationPlan.RegisteredOpcode(opcode);
        int visited = 0;
        for (int i = 0; i < units; i++)
        {
            string id = i == 0 ? unit : $"{unit}_{i}";
            if (nodes.GetValueOrDefault(id) is not HwOperationNode op || (sized || (registered ?? opcode) == "add,mul" ? op.Opcode is not ("add" or "mul") : op.Opcode != (opcode == "mul3" ? "mul" : registered ?? opcode)) ||
                op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None ||
                op.Operands is not [var left, var right]) return false;
            HwBitVectorType steeringType = op.ResultType;
            if (registered is not null)
            {
                string Source(string wire) => nodes.GetValueOrDefault(wire) is HwRegisterNode reg &&
                    reg.Type == op.ResultType && nodes.GetValueOrDefault(reg.NextValue) is HwMuxNode hold &&
                    hold.WhenFalse == wire && hold.ResultType == reg.Type ? hold.WhenTrue : "";
                left = Source(left);
                right = Source(right);
            }
            else if (opcode == "mul3")
            {
                string stem = id.Replace("shared_fu", "mul_stage");
                if (nodes.GetValueOrDefault(id.Replace("shared_fu", "mul_result")) is not HwRegisterNode output ||
                    output.Type.Width != op.ResultType.Width || op.ResultType.Signedness != HwSignedness.Unsigned)
                    return false;
                steeringType = output.Type;
                string OperandRoot(string side)
                {
                    return nodes.GetValueOrDefault($"{stem}_{side}") is HwRegisterNode reg &&
                        reg.Type == op.ResultType && nodes.GetValueOrDefault(reg.NextValue) is HwMuxNode hold &&
                        hold.WhenFalse == reg.Id && hold.ResultType == reg.Type &&
                        nodes.GetValueOrDefault(hold.WhenTrue) is HwOperationNode
                            { Opcode: "bitcast", Operands: [var input] } cast && cast.ResultType == op.ResultType ? input : "";
                }
                left = OperandRoot("lhs");
                right = OperandRoot("rhs");
            }
            string prefix = units == 1 ? operand : $"{operand}{i}_";
            HashSet<string> phases = new HashSet<string>(StringComparer.Ordinal);
            // Single-use registered lanes sample both operands directly. Their
            // launch guard is one PC register, never a shared-lane OR reduction.
            if ((registered is not null || opcode == "mul3") &&
                !left.StartsWith(operand, StringComparison.Ordinal) &&
                !right.StartsWith(operand, StringComparison.Ordinal))
            {
                string stage = id.Replace("shared_fu", registered is null ? "mul_stage" : "reg_stage");
                string? Launch(string side) =>
                    nodes.GetValueOrDefault(stage + side) is HwRegisterNode input &&
                    nodes.GetValueOrDefault(input.NextValue) is HwMuxNode hold && hold.WhenFalse == input.Id
                        ? hold.Condition : null;
                if (!nodes.ContainsKey(left) || !nodes.ContainsKey(right) ||
                    Launch("_lhs") is not { } pc || pc != Launch("_rhs") ||
                    !pc.StartsWith("cw_pc_", StringComparison.Ordinal) || pc == "cw_pc_0" ||
                    nodes.GetValueOrDefault(pc) is not HwRegisterNode { Type.Width: 1 }) return false;
                continue;
            }
            // The two operand trees must select the same phase at each depth.
            for (int depth = 1; ; depth++)
            {
                if (left != $"{prefix}0_{depth}" || right != $"{prefix}1_{depth}" ||
                    nodes.GetValueOrDefault(left) is not HwMuxNode a ||
                    nodes.GetValueOrDefault(right) is not HwMuxNode b ||
                    a.ResultType != steeringType || b.ResultType != steeringType ||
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
        if (sized)
            return visited == muxes && units == (long)add + mul && Enumerable.Range(0, units).All(i =>
                nodes[i == 0 ? unit : $"{unit}_{i}"] is HwOperationNode channel &&
                channel.Opcode == (i < add ? "add" : "mul"));
        return visited == muxes && ((registered ?? opcode) != "add,mul" ||
            nodes.Values.OfType<HwOperationNode>().Where(op => op.Id == unit ||
                op.Id.StartsWith(unit + "_", StringComparison.Ordinal)).Select(op => op.Opcode).Distinct().Count() == 2);
    }
}
