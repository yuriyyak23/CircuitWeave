using System.Numerics;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;

namespace CircuitWeave.Orchestration;

/// <summary>Two-state lockstep check of a pinned register-bank FSM against its BIR reference.
/// Unsupported operations fail explicitly. This is not an RTL simulator.</summary>
public sealed class RamHwirTrace
{
    private readonly Dictionary<string, HwNode> nodes;
    private readonly HwRegisterNode[] registers;
    private readonly HwPortContract[] inputs;
    private readonly RamAllocationPlan plan;
    private readonly string valid;
    private readonly string result;
    private Dictionary<string, HwScalarValue> state;
    public RamExecutionState Reference { get; private set; }

    /// <summary>Read a frozen register value at the last successfully compared edge.</summary>
    public HwScalarValue Register(string id) => state.TryGetValue(id, out HwScalarValue? value)
        ? value : throw new ArgumentException("Unknown RAM register.", nameof(id));

    public RamHwirTrace(CompilationResult<ClockedCompilationOutcome> compilation)
    {
        (ClockedCandidate? candidate, HwValidatedDesign? design) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        if (compilation.Profile is not { Allocation: { } allocation, Execution: { Phase: 0, EnabledEdges: 0 } execution } ||
            candidate.TransactionTiming is not { } timing || design.Design.Modules is not [var module])
            throw new InvalidDataException("Expected a pinned RAM transaction at reset.");
        plan = allocation;
        Reference = execution;
        nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        registers = [.. module.Nodes.OfType<HwRegisterNode>()];
        if (registers.Any(r => r.Clock != timing.ClockPort || r.Enable != timing.EnablePort ||
            r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold ||
            r.Reset is not { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh, Signal: "reset" }))
            throw new InvalidDataException("Unsupported register controls for RAM trace.");
        inputs = [.. module.Ports.Where(p => p.Direction == HwPortDirection.Input &&
            p.Name != timing.ClockPort && p.Name != timing.EnablePort && p.Name != "reset")];
        IEnumerable<HwOutputDriveNode> drives = module.Nodes.OfType<HwOutputDriveNode>();
        valid = drives.Single(d => d.OutputPort == timing.CompletionPort).Value;
        result = drives.Single(d => d.OutputPort != timing.CompletionPort).Value;
        state = Reset();
        Check(state, execution);
    }

    private Dictionary<string, HwScalarValue> Reset() => registers.ToDictionary(r => r.Id,
        r => new HwScalarValue(r.Type, Convert.ToUInt64(r.Reset!.Value, 2)), StringComparer.Ordinal);

    public void RisingEdge(bool reset, bool enable, ReadOnlySpan<ulong> arguments, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!reset && enable && arguments.Length != inputs.Length)
            throw new ArgumentException("Expected all RAM input ports.", nameof(arguments));
        for (int i = 0; !reset && enable && i < inputs.Length; i++)
            if (inputs[i].Type.Width < 64 && (arguments[i] >> inputs[i].Type.Width) != 0)
                throw new ArgumentOutOfRangeException(nameof(arguments), $"Input {inputs[i].Name} exceeds its declared width.");
        RamExecutionState reference = Reference.RisingEdge(reset, enable, arguments, token);
        Dictionary<string, HwScalarValue> next = state;
        if (reset) next = Reset();
        else if (enable)
        {
            Dictionary<string, HwScalarValue> values = new Dictionary<string, HwScalarValue>(state, StringComparer.Ordinal);
            for (int i = 0; i < inputs.Length; i++)
                values.Add(inputs[i].Name, new(inputs[i].Type, arguments[i]));

            HwScalarValue Read(string id, int depth)
            {
                if (values.TryGetValue(id, out HwScalarValue? value)) return value;
                token.ThrowIfCancellationRequested();
                if (depth > 512) throw new InvalidDataException("RAM expression depth limit exceeded.");
                value = nodes[id] switch
                {
                    HwConstantNode c => new(c.Type, Convert.ToUInt64(c.BitPattern, 2)),
                    HwMuxNode mux => Read(Read(mux.Condition, depth + 1).Bits.IsZero ?
                        mux.WhenFalse : mux.WhenTrue, depth + 1),
                    HwOperationNode op => HwScalarReferenceEvaluator.Evaluate(op,
                        op.Operands.Select(w => Read(w, depth + 1)).ToArray()),
                    _ => throw new InvalidDataException("Unsupported transaction wire " + id)
                };
                values.Add(id, value);
                return value;
            }
            // All next-state equations see the same pre-edge register file.
            next = registers.ToDictionary(r => r.Id, r => Read(r.NextValue, 0), StringComparer.Ordinal);
            if (plan.Opcode is "v1-r1w1" or "v1-r1w2" && plan.MemorySchedule is { } writeSchedule &&
                plan.Units.All(unit => unit.Timing is null))
            {
                // A matching value does not establish that the architectural
                // result was captured only at completion. Inspect the hold
                // mux even if the old and new result bits happen to match.
                if (nodes.GetValueOrDefault(result) is not HwRegisterNode resultRegister ||
                    nodes.GetValueOrDefault(resultRegister.NextValue) is not HwMuxNode resultMux ||
                    resultMux.WhenFalse != result ||
                    (!Read(resultMux.Condition, 0).Bits.IsZero) != reference.Logical.OutValid)
                    throw new InvalidDataException($"RAM result capture differs at phase {Reference.Phase}.");
                foreach (int ordinal in reference.Logical.FieldOrdinals.Values)
                {
                    string id = $"cw_state_{ordinal}";
                    if (nodes.GetValueOrDefault(id) is not HwRegisterNode field)
                        throw new InvalidDataException($"Missing RAM state register {id}.");
                    // Unchanged fields may be materialized as a direct hold.
                    if (field.NextValue == id) continue;
                    if (nodes.GetValueOrDefault(field.NextValue) is not HwMuxNode fieldMux ||
                        fieldMux.WhenFalse != id ||
                        (!Read(fieldMux.Condition, 0).Bits.IsZero) != reference.Logical.OutValid)
                        throw new InvalidDataException($"RAM state capture differs on {id} at phase {Reference.Phase}.");
                }
                // Follow the physical hold chain even when a write leaves the
                // byte unchanged. Comparing next values alone misses that case.
                foreach (RamRegisterBank bank in plan.Banks)
                {
                    var expected = new List<(int Cell, ulong Data)>();
                    if (Reference.Phase > 0 && Reference.Phase <= plan.Phases.Length)
                    {
                        string block = plan.Phases[Reference.Phase - 1].Block;
                        foreach (var lane in writeSchedule.Accesses.Where(row => row.Bank == bank.Ordinal &&
                            row.Phase == Reference.Phase && row.OutputVersion.HasValue).GroupBy(row => row.Lane).OrderBy(g => g.Key))
                        {
                            bool used = false;
                            foreach (RamScheduledMemoryAccess write in lane)
                            {
                                token.ThrowIfCancellationRequested();
                                ulong Source(string id) => reference.Logical.TryReadLastValue(block, id, out ulong bits)
                                    ? bits : throw new InvalidDataException($"Missing RAM write source {id} in {block}.");
                                if (write.Cycle != plan.CommitOffset(write.Phase))
                                    throw new InvalidDataException("RAM write is outside the block commit.");
                                if (write.Guard is { } guard && Source(guard) == 0) continue;
                                if (used) throw new InvalidDataException("Multiple active writes on one RAM lane.");
                                used = true;
                                ulong address = Source(write.Address), data = Source(write.Data);
                                if (address >= (ulong)bank.Elements || data > 255)
                                    throw new InvalidDataException("RAM write address or data exceeds its bank width.");
                                expected.Add(((int)address, data));
                            }
                        }
                    }
                    for (int cell = 0; cell < bank.Elements; cell++)
                    {
                        token.ThrowIfCancellationRequested();
                        string id = $"cw_mem_{bank.Ordinal}_{cell}";
                        if (nodes.GetValueOrDefault(id) is not HwRegisterNode reg || reg.Type != new HwBitVectorType(8))
                            throw new InvalidDataException("Invalid RAM cell register.");
                        string wire = reg.NextValue;
                        List<ulong> actual = new();
                        int depth = 0;
                        while (wire != id)
                        {
                            if (++depth > 512 || nodes.GetValueOrDefault(wire) is not HwMuxNode mux ||
                                mux.ResultType != reg.Type)
                                throw new InvalidDataException($"RAM cell {id} lacks its physical hold chain.");
                            if (!Read(mux.Condition, 0).Bits.IsZero)
                                actual.Add((ulong)Read(mux.WhenTrue, 0).Bits);
                            wire = mux.WhenFalse;
                        }
                        actual.Reverse();
                        if (!actual.SequenceEqual(expected.Where(write => write.Cell == cell).Select(write => write.Data)))
                            throw new InvalidDataException($"RAM physical write differs on {id} at phase {Reference.Phase}.");
                    }
                }
            }
            for (int i = 0; i < inputs.Length; i++)
            {
                string id = $"cw_arg_{i}";
                HwScalarValue sampled = Reference.Phase == 0 ? values[inputs[i].Name] : state[id];
                if (next[id].Type != sampled.Type || next[id].Bits != sampled.Bits)
                    throw new InvalidDataException($"Input {inputs[i].Name} sample or hold differs at phase {Reference.Phase}.");
            }
            // Observe the actual enable even when a redundant capture would
            // write the previous value. The independent BIR value is checked at commit.
            bool CaptureWasEnabled(HwRegisterNode register) =>
                nodes.GetValueOrDefault(register.NextValue) is HwMuxNode mux &&
                !Read(mux.Condition, 0).Bits.IsZero;
            if (plan.MemorySchedule is { } ports)
            {
                foreach (RamScheduledMemoryAccess load in ports.Accesses)
                {
                    if (load.OutputVersion is not null) continue;
                    token.ThrowIfCancellationRequested();
                    string id = load.ReadRegister();
                    bool capture = Reference.Phase == plan.LaunchPhase(load.Phase) + load.Cycle;
                    if (nodes.GetValueOrDefault(id) is not HwRegisterNode reg ||
                        CaptureWasEnabled(reg) != capture || !capture && next[id].Bits != state[id].Bits)
                        throw new InvalidDataException($"RAM read capture or hold differs on {id} at phase {Reference.Phase}.");
                }
            }
            // Compare every captured load and shared FU result at logical commit,
            // including dead results and writes masked out by a later store.
            if (Reference.Phase > 0 && Reference.Phase <= plan.Phases.Length)
            {
                string block = plan.Phases[Reference.Phase - 1].Block;
                void CompareValue(string name, string wire)
                {
                    if (!reference.Logical.TryReadLastValue(block, name, out ulong bits) || Read(wire, 0).Bits != bits)
                        throw new InvalidDataException($"RAM value {name} differs on {wire} at commit of {block}.");
                }
                if (plan.MemorySchedule is { } schedule)
                    foreach (RamScheduledMemoryAccess read in schedule.Accesses)
                        if (read.Phase == Reference.Phase && read.OutputVersion is null)
                            CompareValue(read.Data, read.ReadRegister());
                foreach (RamSharedUnit lane in plan.Units)
                    foreach (RamUnitUse use in lane.Uses)
                        if (use.Phase == Reference.Phase)
                        {
                            CompareValue(use.Result, lane.OutputWire());
                            if (lane.Timing is null) continue;
                            CompareValue(use.Left, lane.StagePrefix() + "_lhs");
                            CompareValue(use.Right, lane.StagePrefix() + "_rhs");
                        }
            }
            foreach (RamSharedUnit? unit in plan.Units.Where(u => u.Timing is not null))
            {
                string stem = unit.StagePrefix();
                string output = unit.OutputWire();
                BigInteger lhs = state[stem + "_lhs"].Bits;
                BigInteger rhs = state[stem + "_rhs"].Bits;
                if (nodes.GetValueOrDefault(stem + "_lhs") is not HwRegisterNode lhsRegister ||
                    nodes.GetValueOrDefault(stem + "_rhs") is not HwRegisterNode rhsRegister ||

                    nodes.GetValueOrDefault(output) is not HwRegisterNode outputRegister)
                    throw new InvalidDataException("Staged FU register binding is incomplete.");
                BigInteger mask = (System.Numerics.BigInteger.One << unit.Width) - 1;
                BigInteger low = (System.Numerics.BigInteger.One << (unit.Width / 2)) - 1;
                bool issue = false, partial = false, commit = false;
                foreach (RamUnitUse use in unit.Uses)
                {
                    int launch = plan.IssuePhase(use);
                    issue |= Reference.Phase == launch;
                    partial |= Reference.Phase == launch + 1;
                    commit |= Reference.Phase == launch + 2;
                }
                void CheckRegister(string id, System.Numerics.BigInteger bits)
                {
                    if (next[id].Bits != bits)
                        throw new InvalidDataException($"Staged FU mismatch at {id}, phase {Reference.Phase}.");
                }
                // A single-use registered unit has no phase steering tree.
                string Operand(bool right) => unit.IssueOperand(nodes, right) ??
                    throw new InvalidDataException("Missing staged operand source.");
                CheckRegister(stem + "_lhs", issue ? Read(Operand(false), 0).Bits : lhs);
                CheckRegister(stem + "_rhs", issue ? Read(Operand(true), 0).Bits : rhs);
                if (unit.Timing!.ResultLatency == 2)
                {
                    BigInteger value = unit.Opcode switch
                    {
                        "add" => lhs + rhs, "sub" => lhs - rhs, "mul" => lhs * rhs,
                        _ => throw new InvalidDataException("Unknown registered RAM operator.")
                    };
                    CheckRegister(output, partial ? value & mask : state[output].Bits);
                    if (CaptureWasEnabled(lhsRegister) != issue || CaptureWasEnabled(rhsRegister) != issue ||
                        CaptureWasEnabled(outputRegister) != partial)
                        throw new InvalidDataException("Registered FU captured outside its reservation.");
                    continue;
                }
                if (nodes.GetValueOrDefault(stem + "_partial") is not HwRegisterNode partialRegister)
                    throw new InvalidDataException("Missing partial product register.");
                CheckRegister(stem + "_partial", partial ? lhs * (rhs & low) & mask : state[stem + "_partial"].Bits);
                CheckRegister(output, commit ? lhs * rhs & mask : state[output].Bits);
                if (CaptureWasEnabled(lhsRegister) != issue || CaptureWasEnabled(rhsRegister) != issue ||
                    CaptureWasEnabled(partialRegister) != partial || CaptureWasEnabled(outputRegister) != commit)
                    throw new InvalidDataException("Split multiplier register captured outside its planned phase.");
            }
        }
        Check(next, reference);
        token.ThrowIfCancellationRequested();
        state = next;
        Reference = reference;
    }

    private void Check(Dictionary<string, HwScalarValue> values, RamExecutionState expected)
    {
        void Match(string id, ulong bits)
        {
            if (values[id].Bits != bits)
                throw new InvalidDataException($"RAM mismatch on {id} at enabled edge {expected.EnabledEdges}.");
        }
        foreach (RamExecutionPhase phase in expected.Phases) Match($"cw_pc_{phase.Phase}", expected.Phase == phase.Phase ? 1UL : 0UL);
        foreach (RamRegisterBank bank in plan.Banks)
            for (int i = 0; i < bank.Elements; i++)
                Match($"cw_mem_{bank.Ordinal}_{i}", expected.Logical.Banks[bank.Target].Elements[i]);
        Match(valid, expected.Logical.OutValid ? 1UL : 0UL);
        foreach ((string? id, ulong bits) in expected.Logical.CommittedFields)
            Match($"cw_state_{expected.Logical.FieldOrdinals[id]}", bits);
        // The registered result holds its last committed bits across stalls, relaunch and busy phases.
        Match(result, expected.Logical.ResultBits);
    }
}
