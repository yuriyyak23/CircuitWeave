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
    public HwScalarValue Register(string id) => state.TryGetValue(id, out var value)
        ? value : throw new ArgumentException("Unknown RAM register.", nameof(id));

    public RamHwirTrace(CompilationResult<ClockedCompilationOutcome> compilation)
    {
        var (candidate, design) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        if (compilation.Profile is not { Allocation: { } allocation, Execution: { Phase: 0, EnabledEdges: 0 } execution } ||
            candidate.TransactionTiming is not { } timing || design.Design.Modules is not [var module] ||
            !RamArchitectureMetrics.MatchesPlan(module, allocation) || execution.Logical.BirSha256 != allocation.BirSha256)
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
        var drives = module.Nodes.OfType<HwOutputDriveNode>();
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
        if (arguments.Length != inputs.Length)
            throw new ArgumentException("Expected all RAM input ports.", nameof(arguments));
        for (int i = 0; i < inputs.Length; i++)
            if (inputs[i].Type.Width < 64 && (arguments[i] >> inputs[i].Type.Width) != 0)
                throw new ArgumentOutOfRangeException(nameof(arguments), $"Input {inputs[i].Name} exceeds its declared width.");
        var reference = Reference.RisingEdge(reset, enable, arguments, token);
        var next = state;
        if (reset) next = Reset();
        else if (enable)
        {
            var values = new Dictionary<string, HwScalarValue>(state, StringComparer.Ordinal);
            for (int i = 0; i < inputs.Length; i++)
                values.Add(inputs[i].Name, new(inputs[i].Type, arguments[i]));

            HwScalarValue Read(string id, int depth)
            {
                if (values.TryGetValue(id, out var value)) return value;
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
            foreach (var unit in plan.Units.Where(u => u.Timing is not null))
            {
                string stem = unit.Id.Replace("shared_fu", "mul_stage", StringComparison.Ordinal);
                string output = unit.Id.Replace("shared_fu", "mul_result", StringComparison.Ordinal);
                var lhs = state[stem + "_lhs"].Bits;
                var rhs = state[stem + "_rhs"].Bits;
                if (nodes.GetValueOrDefault(stem + "_lhs") is not HwRegisterNode lhsRegister ||
                    nodes.GetValueOrDefault(stem + "_rhs") is not HwRegisterNode rhsRegister ||
                    nodes.GetValueOrDefault(stem + "_partial") is not HwRegisterNode partialRegister ||
                    nodes.GetValueOrDefault(output) is not HwRegisterNode outputRegister)
                    throw new InvalidDataException("Split multiplier register binding is incomplete.");
                var mask = (System.Numerics.BigInteger.One << unit.Width) - 1;
                var low = (System.Numerics.BigInteger.One << (unit.Width / 2)) - 1;
                RamUnitUse? activeUse = null;
                bool issue = false, partial = false, commit = false;
                foreach (var use in unit.Uses)
                {
                    int launch = plan.LaunchPhase(use.Phase);
                    if (Reference.Phase == launch) { issue = true; activeUse = use; }
                    partial |= Reference.Phase == launch + 1;
                    commit |= Reference.Phase == launch + 2;
                }
                void CheckRegister(string id, System.Numerics.BigInteger bits)
                {
                    if (next[id].Bits != bits)
                        throw new InvalidDataException($"Split multiplier mismatch at {id}, phase {Reference.Phase}.");
                }
                if (issue && activeUse is null) throw new InvalidDataException("Split multiplier launch has no planned SSA use.");
                CheckRegister(stem + "_lhs", issue
                    ? Read(activeUse!.LeftMux ?? activeUse.Left, 0).Bits : lhs);
                CheckRegister(stem + "_rhs", issue
                    ? Read(activeUse!.RightMux ?? activeUse.Right, 0).Bits : rhs);
                CheckRegister(stem + "_partial", partial ? lhs * (rhs & low) & mask : state[stem + "_partial"].Bits);
                CheckRegister(output, commit ? lhs * rhs & mask : state[output].Bits);
                bool CaptureWasEnabled(HwRegisterNode register) =>
                    nodes.GetValueOrDefault(register.NextValue) is HwMuxNode mux &&
                    !Read(mux.Condition, 0).Bits.IsZero;
                if (reset || !enable)
                {
                    foreach (var register in new[] { lhsRegister, rhsRegister, partialRegister, outputRegister })
                        if (next[register.Id].Bits != (reset ? Convert.ToUInt64(register.Reset!.Value, 2) : state[register.Id].Bits))
                            throw new InvalidDataException($"Split multiplier register {register.Id} violated reset or hold.");
                }
                else if ((!issue && (CaptureWasEnabled(lhsRegister) || CaptureWasEnabled(rhsRegister))) ||
                         (!partial && CaptureWasEnabled(partialRegister)) || (!commit && CaptureWasEnabled(outputRegister)))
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
        foreach (var phase in expected.Phases) Match($"cw_pc_{phase.Phase}", expected.Phase == phase.Phase ? 1UL : 0UL);
        foreach (var bank in plan.Banks)
            for (int i = 0; i < bank.Elements; i++)
                Match($"cw_mem_{bank.Ordinal}_{i}", expected.Logical.Banks[bank.Target].Elements[i]);
        Match(valid, expected.Logical.OutValid ? 1UL : 0UL);
        foreach (var (id, bits) in expected.Logical.CommittedFields)
            Match($"cw_state_{expected.Logical.FieldOrdinals[id]}", bits);
        if (expected.Logical.OutValid) Match(result, expected.Logical.ResultBits);
    }
}
