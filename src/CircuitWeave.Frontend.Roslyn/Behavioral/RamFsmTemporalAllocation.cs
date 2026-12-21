using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Lower a checked BIR allocation. No resource selection happens here.</summary>
internal static class RamFsmTemporalAllocation
{
    // Compare the lowered graph to the dedicated edges while SSA wire identities still exist.
    // Include both sides of each mux, including the implicit fallback and all consumer slots.
    internal static void VerifyBindings(IReadOnlyDictionary<string, HwNode> dedicated,
        IEnumerable<HwNode> lowered, RamAllocationPlan plan, CancellationToken token)
    {
        Dictionary<string, HwNode> physical = lowered.ToDictionary(node => node.Id, StringComparer.Ordinal);
        Dictionary<string, string> outputs = plan.Units.SelectMany(unit => unit.Uses.Select(use => (use.OriginalNode,
            Wire: unit.OutputWire())))
            .ToDictionary(pair => pair.OriginalNode, pair => pair.Wire, StringComparer.Ordinal);
        static InvalidDataException Invalid() => new("Shared RAM wiring differs from the scheduled operation.");
        foreach (RamSharedUnit unit in plan.Units)
        {
            token.ThrowIfCancellationRequested();

            if (physical.GetValueOrDefault(unit.Id) is not HwOperationNode { Operands: [var left, var right] })
                throw Invalid();
            if (unit.Timing?.ResultLatency == 2)
            {
                string Source(string register) =>
                    physical.GetValueOrDefault(register) is HwRegisterNode reg &&
                    physical.GetValueOrDefault(reg.NextValue) is HwMuxNode hold && hold.WhenFalse == register
                        ? hold.WhenTrue : throw Invalid();
                left = Source(left);
                right = Source(right);
            }
            else if (unit.Timing is not null)
            {
                string prefix = unit.StagePrefix();
                string Source(string side) =>
                    physical.GetValueOrDefault(prefix + side) is HwOperationNode { Opcode: "bitcast", Operands: [var source] }
                        ? source : throw Invalid();
                left = Source("_lhs_bits");
                right = Source("_rhs_bits");
            }
            for (int i = 1; i <= unit.Uses.Length; i++)
            {
                RamUnitUse use = unit.Uses[i % unit.Uses.Length];
                if (physical.ContainsKey(use.OriginalNode) ||
                    dedicated.GetValueOrDefault(use.OriginalNode) is not HwOperationNode { Operands: [var a, var b] })
                    throw Invalid();
                a = outputs.GetValueOrDefault(a, a);
                b = outputs.GetValueOrDefault(b, b);
                if (i == unit.Uses.Length)
                {
                    if (left != a || right != b) throw Invalid();
                    break;
                }
                if (left != use.LeftMux || right != use.RightMux ||
                    physical.GetValueOrDefault(left) is not HwMuxNode l ||
                    physical.GetValueOrDefault(right) is not HwMuxNode r ||
                    l.Condition != $"cw_pc_{plan.IssuePhase(use)}" || r.Condition != l.Condition ||
                    l.WhenTrue != a || r.WhenTrue != b) throw Invalid();
                left = l.WhenFalse;
                right = r.WhenFalse;
            }
        }

        static IEnumerable<string> Inputs(HwNode node) => node switch
        {
            HwOperationNode op => op.Operands,
            HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
            HwRegisterNode register => [register.NextValue],
            HwRomReadNode rom => [rom.Address],
            HwOutputDriveNode drive => [drive.Value],
            _ => []
        };
        foreach ((string? id, HwNode? prior) in dedicated)
        {
            token.ThrowIfCancellationRequested();
            if (outputs.ContainsKey(id)) continue;
            if (!physical.TryGetValue(id, out HwNode? current) ||
                !Inputs(prior).Select(wire => outputs.GetValueOrDefault(wire, wire)).SequenceEqual(Inputs(current)))
                throw Invalid();

            // Only these input edges can change. Check the rest of each surviving
            // node, including opcode, overflow, fault semantics and constant bits.
            HwNode expected = (prior, current) switch
            {
                (HwOperationNode p, HwOperationNode n) => p with { Operands = n.Operands },
                (HwMuxNode p, HwMuxNode n) => p with { Condition = n.Condition, WhenTrue = n.WhenTrue, WhenFalse = n.WhenFalse },
                (HwRegisterNode p, HwRegisterNode n) => p with { NextValue = n.NextValue },
                (HwRomReadNode p, HwRomReadNode n) => p with { Address = n.Address },
                (HwOutputDriveNode p, HwOutputDriveNode n) => p with { Value = n.Value },
                _ => prior
            };
            if (expected != current) throw Invalid();
        }
    }

    internal static void Apply(List<HwNode> nodes, RamAllocationPlan plan, string clock, string enable, HwResetContract reset, CancellationToken token)
    {
        Dictionary<string, HwNode> byId = nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        List<HwNode> additions = new List<HwNode>();
        Dictionary<string, string> replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (RamSharedUnit unit in plan.Units)
        {
            token.ThrowIfCancellationRequested();
            HwBitVectorType type = new HwBitVectorType(unit.Width, unit.Signed ? HwSignedness.Signed : HwSignedness.Unsigned);
            string opcode = unit.Opcode ?? plan.Opcode ?? throw new InvalidDataException("Missing FU opcode.");
            List<HwOperationNode> operations = new List<HwOperationNode>();
            foreach (RamUnitUse use in unit.Uses)
            {
                if (byId.GetValueOrDefault(use.OriginalNode) is not HwOperationNode op ||
                    op.Opcode != opcode || op.ResultType != type || op.Operands.Count != 2 ||
                    op.Overflow != HwOverflowMode.Wrap || op.Faults != HwFaultSemantics.None ||
                    byId.GetValueOrDefault($"cw_pc_{use.Phase}") is not HwRegisterNode ||
                    !replacements.TryAdd(op.Id, unit.OutputWire()))
                    throw new InvalidDataException("RAM allocation refers to an incompatible operation or phase.");
                operations.Add(op);
            }
            string Operand(int index)
            {
                string value = operations[0].Operands[index];
                for (int i = operations.Count - 1; i >= 1; i--)
                {
                    RamUnitUse use = unit.Uses[i];
                    string id = (index == 0 ? use.LeftMux : use.RightMux)
                        ?? throw new InvalidDataException("Missing phase operand selector.");
                    additions.Add(new HwMuxNode(id, $"cw_pc_{(unit.Timing is null ? use.Phase : plan.IssuePhase(use))}", operations[i].Operands[index], value, type));
                    value = id;
                }
                return value;
            }
            string left = Operand(0), right = Operand(1);
            if (unit.Timing is null)
                additions.Add(new HwOperationNode(unit.Id, opcode, [left, right], type));
            else
                RegisteredUnit(unit, left, right, type);
        }
        void RegisteredUnit(RamSharedUnit unit, string left, string right, HwBitVectorType type)
        {
            string prefix = unit.StagePrefix();
            HwBitVectorType bits = type with { Signedness = HwSignedness.Unsigned };
            HwBitVectorType bit = new HwBitVectorType(1);
            string Name(string suffix) => $"{prefix}_{suffix}";
            string Op(string suffix, string opcode, HwBitVectorType output, params string[] args)
            {
                string id = Name(suffix);
                additions.Add(new HwOperationNode(id, opcode, args, output));
                return id;
            }
            string Active(int offset) => unit.Uses.Select(u => $"cw_pc_{plan.IssuePhase(u) + offset}")
                .Aggregate((a, b) => Op($"active_{offset}_{b}", "or", bit, a, b));
            string Register(string id, string data, string phase, HwBitVectorType output)
            {
                string hold = id + "_hold";
                additions.Add(new HwMuxNode(hold, phase, data, id, output));
                additions.Add(new HwRegisterNode(id, output, clock, hold, enable,
                    reset with { Value = new string('0', output.Width) },
                    EnablePolicy: HwRegisterEnablePolicy.ResetDominatesHold));
                return id;
            }

            if (unit.Timing?.ResultLatency == 2)
            {
                string capture = Active(0);
                string lhs = Register(Name("lhs"), left, capture, type);
                string rhs = Register(Name("rhs"), right, capture, type);
                additions.Add(new HwOperationNode(unit.Id, unit.Opcode!, [lhs, rhs], type));
                Register(unit.OutputWire(), unit.Id, Active(1), type);
                return;
            }
            int half = type.Width / 2;
            string shift = Name("shift"), mask = Name("mask");
            additions.Add(new HwConstantNode(shift, new HwBitVectorType(32),
                Convert.ToString(half, 2).PadLeft(32, '0')));
            additions.Add(new HwConstantNode(mask, bits, new string('0', half) + new string('1', half)));
            string launch = Active(0), low = Active(1), high = Active(2);
            string a = Register(Name("lhs"), Op("lhs_bits", "bitcast", bits, left), launch, bits);
            string b = Register(Name("rhs"), Op("rhs_bits", "bitcast", bits, right), launch, bits);
            string lowBits = Op("low_bits", "and", bits, b, mask);
            string highBits = Op("high_bits", type.Width == 32 ? "lshr32_mask5" : "lshr64_mask6", bits, b, shift);
            string slice = Name("slice");
            additions.Add(new HwMuxNode(slice, high, highBits, lowBits, bits));
            additions.Add(new HwOperationNode(unit.Id, "mul", [a, slice], bits));
            string partial = Register(Name("partial"), unit.Id, low, bits);
            string shifted = Op("shifted", type.Width == 32 ? "shl32_mask5" : "shl64_mask6", bits, unit.Id, shift);
            string sum = Op("sum", "add", bits, partial, shifted);
            Register(unit.OutputWire(), Op("result_bits", "bitcast", type, sum), high, type);
        }

        if (additions.Any(node => byId.ContainsKey(node.Id)))
            throw new InvalidDataException("RAM allocation collides with an existing node.");
        string Map(string id) => replacements.GetValueOrDefault(id, id);

        List<HwNode> rewritten = new List<HwNode>(nodes.Count - replacements.Count + additions.Count);
        foreach (HwNode node in nodes)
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
        // Steering can consume a shared multiplier through a direct data edge.
        foreach (HwNode node in additions)
            rewritten.Add(node is HwMuxNode mux
                ? mux with { WhenTrue = Map(mux.WhenTrue), WhenFalse = Map(mux.WhenFalse) }
                : node is HwOperationNode op ? op with { Operands = op.Operands.Select(Map).ToArray() } : node);
        nodes.Clear();
        nodes.AddRange(rewritten);
    }
}
