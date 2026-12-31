using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Control witness for one validated candidate. Does not attest RTL or data equivalence.</summary>
public sealed record RamControlBinding(string Schema, RamLoopBound Loop, string RequestSha256,
    string SnapshotSha256, RamArchitectureMetrics Architecture, string HwirSha256, string? RtlSha256,
    string CompareNode, string InductionRegister, string IncrementNode, string CompletionEdge,
    string Clock, string Enable, ImmutableArray<string> SharedUnits)
{
    internal static RamControlBinding RequireExact(CompilationResult<ClockedCompilationOutcome> compilation,
        HwValidatedDesign design, ClockedCandidate candidate, RamAllocationPlan allocation)
    {
        if (compilation.Profile.LoopBound is not { } witness || witness.SharedUnits.IsDefault ||
            compilation.Profile.RamArchitecture != witness.Architecture ||
            compilation.Profile.Execution is not { Phase: 0, EnabledEdges: 0 } execution ||
            execution.Logical.BirSha256 != allocation.BirSha256 ||
            execution.MaximumEnabledEdges != candidate.TransactionTiming?.MaximumEnabledEdges ||
            !execution.Phases.SequenceEqual(RamExecutionState.Describe(allocation)) ||
            design.Design.Modules is not [var module] || !RamArchitectureMetrics.MatchesPlan(module, allocation))
            throw new InvalidDataException("RAM execution, reservations or control witness differ from the candidate.");
        RamExecutionState.RequireResetImage(allocation, execution.Logical, module);
        RamControlBinding derived = Bind(execution.Logical.LoopBound, design, candidate, compilation.RequestSha256,
            compilation.SnapshotSha256, witness.Architecture, allocation);
        if (!derived.SharedUnits.SequenceEqual(witness.SharedUnits) ||
            derived != (witness with { SharedUnits = derived.SharedUnits }))
            throw new InvalidDataException("RAM control witness differs from the admitted loop or physical implementation.");
        return derived;
    }

    internal static RamControlBinding Bind(RamLoopBound loop, HwValidatedDesign design, ClockedCandidate candidate,
        string request, string snapshot, RamArchitectureMetrics architecture, RamAllocationPlan? allocation)
    {
        if (candidate.TransactionTiming is not { } timing)
            throw new InvalidDataException("Missing RAM transaction timing.");
        return Derive(loop, design, timing, request, snapshot, candidate.HwirSha256,
            candidate.RtlSha256, architecture, allocation);
    }

    internal static RamControlBinding Derive(RamLoopBound loop, HwValidatedDesign design, TransactionFsmTiming timing,
        string request, string snapshot, string hwir, string? rtl, RamArchitectureMetrics architecture, RamAllocationPlan? allocation,
        bool canonicalOnly = false)
    {
        if (design.Design.Modules is not [var module] || architecture.BirSha256 != loop.BirSha256 ||
            architecture.HwirSha256 != hwir || !architecture.MatchesDesign(module) ||
            allocation is not null && allocation.Opcode != architecture.SharedOpcode ||
            !HardwareBuildSession.IsSha256(request) || !HardwareBuildSession.IsSha256(snapshot))
            throw new InvalidDataException("Transaction certificate differs from the candidate.");
        (string Compare, string Induction, string Increment, string Completion, ImmutableArray<string> Units) binding = ValidatePhysical(loop, design, timing, allocation, canonicalOnly);
        return new("circuitweave.ram-loop-bound/v1", loop, request, snapshot, architecture,
            hwir, rtl, binding.Compare, binding.Induction, binding.Increment, binding.Completion,
            timing.ClockPort, timing.EnablePort, binding.Units);
    }

    internal static (string Compare, string Induction, string Increment, string Completion, ImmutableArray<string> Units)
        ValidatePhysical(RamLoopBound loop, HwValidatedDesign design, TransactionFsmTiming timing, RamAllocationPlan? allocation,
            bool canonicalOnly = false)
    {
        static InvalidDataException Invalid() => new("Transaction control differs from the BIR loop witness.");
        if (design.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.TransactionFsm ||
            design.Design.Modules is not [var module] || allocation is not null && !allocation.MatchesLoop(loop) ||
            timing.MaximumEnabledEdges != (allocation?.MaximumEnabledEdges(loop.MaximumEnabledEdges) ?? loop.MaximumEnabledEdges))
            throw Invalid();

        // TransactionFsmValidator already established reset/enable, one-hot edge reductions,
        // complementary guards and registered completion. Match that topology to BIR blocks.
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        // Canonical artifact bytes sort declarations by name. Only the structural
        // reader lacks the original order. Fresh and replayed plans must match it.
        Dictionary<string, HwPortContract> ports = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        if (nodes.GetValueOrDefault("cw_return_drive") is not HwOutputDriveNode { Value: "cw_result" } output ||
            nodes.GetValueOrDefault("cw_valid_drive") is not HwOutputDriveNode { Value: "cw_done" } valid ||
            valid.OutputPort != timing.CompletionPort ||
            !ports.Remove(timing.ClockPort) || !ports.Remove("reset") || !ports.Remove(timing.EnablePort) ||
            !ports.Remove(output.OutputPort, out HwPortContract? resultPort) || resultPort.Direction != HwPortDirection.Output ||
            !ports.Remove(valid.OutputPort) ||
            nodes.Keys.Count(id => id.StartsWith("cw_arg_", StringComparison.Ordinal)) != ports.Count)
            throw Invalid();
        if (!canonicalOnly && (module.Ports[0].Name != timing.ClockPort || module.Ports[1].Name != "reset" ||
            module.Ports[2].Name != timing.EnablePort || module.Ports[3] != resultPort ||
            module.Ports[4].Name != timing.CompletionPort)) throw Invalid();
        for (int i = 5; i < module.Ports.Count; i++)
        {
            if (nodes.GetValueOrDefault($"cw_arg_{i - 5}") is not HwRegisterNode reg ||
                reg.Reset?.Value != new string('0', reg.Type.Width) ||
                nodes.GetValueOrDefault(reg.NextValue) is not HwMuxNode { Condition: "cw_pc_0" } sample ||
                !ports.Remove(sample.WhenTrue, out HwPortContract? port) || port.Direction != HwPortDirection.Input ||
                !canonicalOnly && port != module.Ports[i] || reg.Type != port.Type ||
                sample.ResultType != reg.Type || sample.WhenFalse != reg.Id)
                throw Invalid();
        }
        if (loop.Phases.IsDefaultOrEmpty || loop.Phases.Where((p, i) => p is null || p.Phase != i + 1).Any())
            throw Invalid();
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        int Phase(string block) => phases[block].Phase;
        // The edge name alone does not prove which phase drives it. This also
        // applies to imported canonical modules that have no declaration order.
        string Edge(int from, int to)
        {
            if (from < 0 || to < 0) throw Invalid();
            string id = $"cw_edge_{from}_{to}";
            if (nodes.GetValueOrDefault(id) is not HwMuxNode mux ||
                mux.Condition != $"cw_pc_{from}" ||
                nodes.GetValueOrDefault(mux.WhenFalse) is not HwConstantNode { BitPattern: "0" })
                throw Invalid();
            bool unconditional = from == 0 || from > loop.Phases.Length ||
                loop.Phases[from - 1].FalseTarget is null;
            if (unconditional && nodes.GetValueOrDefault(mux.WhenTrue) is not HwConstantNode { BitPattern: "1" })
                throw Invalid();
            return id;
        }
        int Launch(int phase) => allocation?.LaunchPhase(phase) ?? phase;
        HashSet<string> expected = new HashSet<string>(StringComparer.Ordinal) { Edge(0, Launch(Phase(loop.Entry))) };
        foreach (RamControlPhase p in loop.Phases)
        {
            int launch = Launch(p.Phase);
            if (launch == p.Phase) continue;
            int count = allocation!.CommitOffset(p.Phase);
            for (int i = 0; i < count; i++)
            {
                string edge = Edge(launch + i, i + 1 == count ? p.Phase : launch + i + 1);
                expected.Add(edge);
            }
        }
        Dictionary<int, List<int>> incoming = loop.Phases.ToDictionary(p => p.Phase, _ => new List<int>());
        string? completion = null;
        foreach (RamControlPhase p in loop.Phases)
        {
            if (p.TrueTarget is null)
            {
                if (completion is not null || p.FalseTarget is not null) throw Invalid();
                completion = Edge(p.Phase, 0);
                expected.Add(completion);
            }
            if (p.TrueTarget is { } yes && p.FalseTarget is { } no)
            {
                HwMuxNode positive = (HwMuxNode)nodes[Edge(p.Phase, Launch(Phase(yes)))];
                HwMuxNode negative = (HwMuxNode)nodes[Edge(p.Phase, Launch(Phase(no)))];
                if (yes == no || nodes.GetValueOrDefault(negative.WhenTrue) is not
                    HwOperationNode { Opcode: "not", Operands: [var predicate] } ||
                    predicate != positive.WhenTrue) throw Invalid();
            }
            foreach (string next in new[] { p.TrueTarget, p.FalseTarget }.OfType<string>())
            {
                expected.Add(Edge(p.Phase, Launch(Phase(next))));
                incoming[Phase(next)].Add(p.Phase);
            }
        }
        if (completion is null || !expected.SetEquals(nodes.Keys.Where(id => id.StartsWith("cw_edge_", StringComparison.Ordinal))) ||
            nodes["cw_done"] is not HwRegisterNode done || done.NextValue != completion ||
            nodes.GetValueOrDefault("cw_result") is not HwRegisterNode result ||
            result.Type != resultPort.Type || result.Reset?.Value != new string('0', result.Type.Width) ||
            nodes.GetValueOrDefault(result.NextValue) is not HwMuxNode { WhenFalse: "cw_result" } commit ||
            commit.Condition != completion || commit.ResultType != result.Type)
            throw Invalid();
        if (allocation is not null)
        {
            // Revalidate the cyclic issue/occupancy and atomic commit schedule even
            // when the design came from a checkpoint rather than fresh lowering.
            if (!allocation.TryReservations(out _, out ImmutableDictionary<string, FunctionalUnitReservation>? bindings) ||
                allocation.Units.SelectMany(unit => unit.Uses).Any(use =>
                    !bindings.TryGetValue(use.Result, out FunctionalUnitReservation? binding) || !binding.Feasible ||
                    binding.ReadyCycle(allocation.IssueCycle(use)) > allocation.CommitOffset(use.Phase)))
                throw Invalid();
            IOrderedEnumerable<string> plannedUnits = allocation.Units.Select(unit => unit.Id).Order(StringComparer.Ordinal);
            IOrderedEnumerable<string> actualUnits = nodes.Keys.Where(id => id.StartsWith("cw_ram_shared_fu", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
            if (!plannedUnits.SequenceEqual(actualUnits)) throw Invalid();
            if (!RamArchitectureMetrics.MatchesPlan(module, allocation)) throw Invalid();
        }

        (string, string, string) ValidateLoop(RamLoopBound witness)
        {
            int header = Phase(witness.Header), latch = Phase(witness.Latch);
            int[] latchPhases = witness.Latches.Select(Phase).ToArray();
            if (latchPhases.Length == 0 || latchPhases[0] != latch ||
                latchPhases.Distinct().Count() != latchPhases.Length ||
                latchPhases.Any(p => p < 1 || p > witness.Phases.Length ||
                    (witness.Phases[p - 1].TrueTarget != witness.Header && witness.Phases[p - 1].FalseTarget != witness.Header)) ||
                !incoming[header].Order().SequenceEqual(latchPhases.Append(Phase(witness.Preheader)).Order()))
                throw Invalid();
            string trueEdge = Edge(header, Launch(Phase(phases[witness.Header].TrueTarget!)));
            if (nodes[trueEdge] is not HwMuxNode guard) throw Invalid();
            // EmitInstruction lowers i <= limit as !(limit < i). Keep the
            // actual guard as the witness and validate both operand positions.
            string comparison = guard.WhenTrue;
            bool inclusive = false;
            if (nodes[comparison] is HwOperationNode { Opcode: "not", Operands: [var reversed] })
            {
                inclusive = true;
                comparison = reversed;
            }
            if (nodes[comparison] is not HwOperationNode { Opcode: "lt_signed", Operands: [var induction, var bound] })
                throw Invalid();
            if (inclusive) (induction, bound) = (bound, induction);
            RamInductionRange range = witness.Induction ?? new RamInductionRange(0, 1, witness.MaximumIterations);
            bool descending = range.Stride < 0;
            if (descending) (induction, bound) = (bound, induction);
            int extremum = descending ? range.LowerInclusive - (inclusive ? 0 : 1)
                : range.ExclusiveExtent - (inclusive ? 1 : 0);
            if (extremum < 0) throw Invalid();
            if (witness.MaximumIterations <= 0 || range.Trips(witness.Phases.Length) != witness.MaximumIterations ||
                witness.MaximumEnabledEdges < RamLoopBound.EdgeCeiling(witness.MaximumIterations, witness.Phases.Length) ||
                nodes[induction] is not HwRegisterNode { Type.Width: 32, Type.Signedness: HwSignedness.Signed })
                throw Invalid();
            bool Constant(string id, int n) => nodes[id] is HwConstantNode { Type.Width: 32 } c &&
                c.BitPattern == Convert.ToString(n, 2).PadLeft(32, '0');
            HashSet<(int, string)> visited = new HashSet<(int, string)>();
            int boundPhase = header;
            if (nodes[bound] is HwRegisterNode)
            {
                foreach (int from in latchPhases)
                {
                    visited.Clear();
                    CheckCarry(from, PhiInput(bound, from, header), bound);
                }
                Stack<(int Phase, string Wire)> pending = new Stack<(int Phase, string Wire)>();
                int start = Phase(witness.Preheader);
                pending.Push((start, PhiInput(bound, start, header)));
                visited.Clear();
                (int Phase, string Wire)? origin = null;
                while (pending.TryPop(out (int Phase, string Wire) item))
                {
                    if (!visited.Add(item)) continue;
                    if (nodes[item.Wire] is not HwRegisterNode)
                    {
                        if (origin is { } priorOrigin && priorOrigin != item) throw Invalid();
                        origin = item;
                        continue;
                    }
                    if (incoming[item.Phase].Count == 0) throw Invalid();
                    foreach (int from in incoming[item.Phase])
                    {
                        // An enclosing loop can carry the same invariant through a phi.
                        pending.Push((from, PhiInput(item.Wire, from, item.Phase)));
                    }
                }
                (boundPhase, bound) = origin ?? throw Invalid();
            }
            if (witness.BoundInput is int ordinal)
            {
                string argument = $"cw_arg_{ordinal}";
                string? secondArgument = witness.SecondBoundInput is int secondOrdinal &&
                    secondOrdinal > ordinal ? $"cw_arg_{secondOrdinal}" : null;
                HashSet<string> usedArguments = new(StringComparer.Ordinal);
                bool MatchesSampledInput(string id, int inputOrdinal) =>
                    nodes.GetValueOrDefault(id) is HwRegisterNode input &&
                    input.Type.Signedness is (HwSignedness.Signed or HwSignedness.Unsigned) &&
                    witness.MatchesBoundInput(inputOrdinal, input.Type.Width,
                        input.Type.Signedness == HwSignedness.Signed);
                if (!MatchesSampledInput(argument, ordinal) || secondArgument is not null &&
                    !MatchesSampledInput(secondArgument, witness.SecondBoundInput!.Value)) throw Invalid();
                bool SignedInput(string id) => nodes.GetValueOrDefault(id) is HwRegisterNode
                    { Type: { Width: 32, Signedness: HwSignedness.Signed } };
                string[] candidates = secondArgument is null ? [argument] : [argument, secondArgument];
                bool Literal(string id, out int value)
                {
                    value = 0;
                    if (nodes.GetValueOrDefault(id) is not HwConstantNode
                        { Type: { Width: 32, Signedness: HwSignedness.Signed } } literal ||
                        literal.BitPattern.Length != 32 || literal.BitPattern.Any(c => c is not ('0' or '1')))
                        return false;
                    value = unchecked((int)Convert.ToUInt32(literal.BitPattern, 2));
                    return true;
                }
                bool AffineBound()
                {
                    int remaining = 256;
                    var affineRange = Range(bound, 0);
                    // A descending counter executes longest at the smallest
                    // possible floor. The hardware comparison still uses its
                    // actual sampled input, including zero-trip executions.
                    return affineRange is { } provenRange &&
                        (secondArgument is null || usedArguments.Contains(argument) &&
                            usedArguments.Contains(secondArgument)) &&
                        (descending ? provenRange.Minimum : provenRange.Maximum) == extremum;

                    static uint PossibleBits(uint? mask, int maximum) => mask ?? (maximum == 0 ? 0u :
                        uint.MaxValue >> System.Numerics.BitOperations.LeadingZeroCount((uint)maximum));

                    (int Minimum, int Maximum, uint? MayBits)? Range(string id, int depth)
                    {
                        if (depth > 8 || --remaining < 0) return null;
                        id = Select(id, $"cw_pc_{boundPhase}");
                        if ((id == argument || id == secondArgument) && SignedInput(id))
                        {
                            usedArguments.Add(id);
                            return (int.MinValue, int.MaxValue, null);
                        }
                        if (nodes.GetValueOrDefault(id) is not HwOperationNode operation) return null;
                        if (operation.ResultType is not { Width: 32, Signedness: HwSignedness.Signed } ||
                            operation.Overflow != HwOverflowMode.Wrap || operation.Faults != HwFaultSemantics.None)
                            return null;
                        if (operation.Opcode == "bitcast" && operation.Operands is [var shiftedId] &&
                            nodes.GetValueOrDefault(shiftedId) is HwOperationNode
                            {
                                Opcode: "ashr32_mask5" or "lshr32_mask5" or "shl32_mask5", ResultType: { Width: 32, Signedness: HwSignedness.Unsigned },
                                Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None,
                                Operands: [var lhsBitsId, var rhsBitsId]
                            } shifted)
                        {
                            if (nodes.GetValueOrDefault(lhsBitsId) is not HwOperationNode
                                {
                                    Opcode: "bitcast", ResultType: { Width: 32, Signedness: HwSignedness.Unsigned },
                                    Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None,
                                    Operands: [var signedValueId]
                                } ||
                                nodes.GetValueOrDefault(rhsBitsId) is not HwOperationNode
                                {
                                    Opcode: "bitcast", ResultType: { Width: 32, Signedness: HwSignedness.Unsigned },
                                    Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None,
                                    Operands: [var signedCountId]
                                }) return null;
                            if (!Literal(signedCountId, out int shiftCount))
                            {
                                if (Range(signedValueId, depth + 1) is not { } shiftValueRange ||
                                    Range(signedCountId, depth + 1) is not { } shiftCountRange) return null;
                                long lastCount = Math.Min((long)shiftCountRange.Maximum, (long)shiftCountRange.Minimum + 31);
                                long shiftLow = long.MaxValue, shiftHigh = long.MinValue;
                                for (long count = shiftCountRange.Minimum; count <= lastCount; count++)
                                {
                                    int residue = (int)(count & 31);
                                    long valueLow, valueHigh;
                                    if (shifted.Opcode == "lshr32_mask5")
                                    {
                                        if (residue == 0)
                                        {
                                            valueLow = shiftValueRange.Minimum;
                                            valueHigh = shiftValueRange.Maximum;
                                        }
                                        else if (shiftValueRange.Minimum < 0 && shiftValueRange.Maximum >= 0)
                                        {
                                            valueLow = 0;
                                            valueHigh = uint.MaxValue >> residue;
                                        }
                                        else
                                        {
                                            valueLow = unchecked((uint)shiftValueRange.Minimum) >> residue;
                                            valueHigh = unchecked((uint)shiftValueRange.Maximum) >> residue;
                                        }
                                    }
                                    else
                                    {
                                        valueLow = shifted.Opcode == "ashr32_mask5"
                                            ? shiftValueRange.Minimum >> residue : (long)shiftValueRange.Minimum << residue;
                                        valueHigh = shifted.Opcode == "ashr32_mask5"
                                            ? shiftValueRange.Maximum >> residue : (long)shiftValueRange.Maximum << residue;
                                    }
                                    if (valueLow < int.MinValue || valueHigh > int.MaxValue) return null;
                                    shiftLow = Math.Min(shiftLow, valueLow);
                                    shiftHigh = Math.Max(shiftHigh, valueHigh);
                                }
                                return ((int)shiftLow, (int)shiftHigh, null);
                            }
                            int shiftAmount = shiftCount & 31;
                            if (Range(signedValueId, depth + 1) is not { } signedRange) return null;
                            if (shiftAmount == 0) return signedRange;
                            uint? nonnegativeBits = signedRange.MayBits is <= int.MaxValue ? signedRange.MayBits : null;
                            if (shifted.Opcode == "ashr32_mask5")
                                return (signedRange.Minimum >> shiftAmount, signedRange.Maximum >> shiftAmount, nonnegativeBits >> shiftAmount);
                            if (shifted.Opcode == "lshr32_mask5")
                            {
                                uint? shiftedBits = signedRange.MayBits >> shiftAmount;
                                uint minimum = unchecked((uint)signedRange.Minimum), maximumBits = unchecked((uint)signedRange.Maximum);
                                return signedRange.Minimum < 0 && signedRange.Maximum >= 0
                                    ? (0, (int)(uint.MaxValue >> shiftAmount), shiftedBits)
                                    : ((int)(minimum >> shiftAmount), (int)(maximumBits >> shiftAmount), shiftedBits);
                            }
                            long shiftedMinimum = (long)signedRange.Minimum << shiftAmount;
                            long shiftedMaximum = (long)signedRange.Maximum << shiftAmount;
                            return shiftedMinimum >= int.MinValue && shiftedMaximum <= int.MaxValue
                                ? ((int)shiftedMinimum, (int)shiftedMaximum, nonnegativeBits << shiftAmount) : null;
                        }
                        if (operation.Opcode == "not" && operation.Operands is [var unaryOperand])
                        {
                            unaryOperand = Select(unaryOperand, $"cw_pc_{boundPhase}");
                            bool direct = (unaryOperand == argument || unaryOperand == secondArgument) &&
                                SignedInput(unaryOperand);
                            if (direct) usedArguments.Add(unaryOperand);
                            (int Minimum, int Maximum, uint? MayBits)? unaryRange = direct
                                ? (int.MinValue, int.MaxValue, null) : Range(unaryOperand, depth + 1);
                            if (unaryRange is not { } complementRange) return null;
                            return (~complementRange.Maximum, ~complementRange.Minimum, null);
                        }
                        if (operation.Opcode == "and" && operation.Operands is [var firstMask, var secondMask])
                        {
                            string a = Select(firstMask, $"cw_pc_{boundPhase}"), b = Select(secondMask, $"cw_pc_{boundPhase}");
                            bool constantA = Literal(a, out int maskA);
                            bool constantB = Literal(b, out int maskB);
                            if (!constantA && !constantB)
                            {
                                if (Range(a, depth + 1) is not { } leftRange ||
                                    Range(b, depth + 1) is not { } rightRange ||
                                    leftRange.Minimum < 0 && rightRange.Minimum < 0) return null;
                                uint leftMask = leftRange.MayBits ?? (leftRange.Minimum < 0 ? uint.MaxValue :
                                    PossibleBits(null, leftRange.Maximum));
                                uint rightMask = rightRange.MayBits ?? (rightRange.Minimum < 0 ? uint.MaxValue :
                                    PossibleBits(null, rightRange.Maximum));
                                uint combinedMask = leftMask & rightMask;
                                if (combinedMask > int.MaxValue) return null;
                                int upperBound = (int)combinedMask;
                                if (leftRange.Minimum >= 0) upperBound = Math.Min(upperBound, leftRange.Maximum);
                                if (rightRange.Minimum >= 0) upperBound = Math.Min(upperBound, rightRange.Maximum);
                                return (0, upperBound, combinedMask);
                            }
                            int mask = constantB ? maskB : maskA;
                            string maskedValue = constantB ? a : b;
                            if (mask < 0)
                            {
                                if (Range(maskedValue, depth + 1) is not { Minimum: >= 0 } sourceRange) return null;
                                uint mayBits = PossibleBits(sourceRange.MayBits, sourceRange.Maximum) & unchecked((uint)mask);
                                return (0, Math.Min(sourceRange.Maximum, (int)mayBits), mayBits);
                            }
                            if (!AffineFormal(maskedValue, true, out HwRegisterNode? formalInput))
                            {
                                if (Range(maskedValue, depth + 1) is not { } sourceRange) return null;
                                if (sourceRange.Minimum < 0) return (0, mask, (uint)mask);
                                uint mayBits = PossibleBits(sourceRange.MayBits, sourceRange.Maximum) & (uint)mask;
                                return (0, Math.Min(sourceRange.Maximum, (int)mayBits), mayBits);
                            }
                            if (formalInput is { Type.Signedness: HwSignedness.Unsigned, Type.Width: 8 or 16 } narrow)
                            {
                                uint mayBits = ((1u << narrow.Type.Width) - 1) & (uint)mask;
                                return (0, (int)mayBits, mayBits);
                            }
                            return (0, mask, (uint)mask);
                        }
                        if ((operation.Opcode is "or" or "xor") &&
                            operation.Operands is [var firstBitwise, var secondBitwise])
                        {
                            string bitwiseLeft = Select(firstBitwise, $"cw_pc_{boundPhase}");
                            string bitwiseRight = Select(secondBitwise, $"cw_pc_{boundPhase}");
                            bool bitwiseConstantLeft = Literal(bitwiseLeft, out int bits);
                            bool bitwiseConstantRight = Literal(bitwiseRight, out _);
                            if (!bitwiseConstantLeft && !bitwiseConstantRight)
                            {
                                if (Range(bitwiseLeft, depth + 1) is not { } leftRange ||
                                    Range(bitwiseRight, depth + 1) is not { } rightRange) return null;
                                if (operation.Opcode == "xor" && leftRange.Maximum < 0 && rightRange.Maximum < 0)
                                {
                                    uint complementedMask = PossibleBits(null, ~leftRange.Minimum) |
                                        PossibleBits(null, ~rightRange.Minimum);
                                    return (0, (int)complementedMask, complementedMask);
                                }
                                if (leftRange.Minimum < 0 || rightRange.Minimum < 0) return null;
                                uint upperBound = PossibleBits(leftRange.MayBits, leftRange.Maximum) |
                                    PossibleBits(rightRange.MayBits, rightRange.Maximum);
                                if (upperBound > int.MaxValue) return null;
                                int lowerBound = operation.Opcode == "or"
                                    ? Math.Max(leftRange.Minimum, rightRange.Minimum) : 0;
                                return (lowerBound, (int)upperBound, upperBound);
                            }
                            if (!bitwiseConstantLeft && !Literal(bitwiseRight, out bits)) return null;
                            string bitwiseSource = bitwiseConstantLeft ? bitwiseRight : bitwiseLeft;
                            if (Range(bitwiseSource, depth + 1) is not { } sourceRange) return null;
                            if (operation.Opcode == "xor" && bits < 0 && sourceRange.Maximum < 0)
                            {
                                uint upper = PossibleBits(null, ~sourceRange.Minimum) | (uint)~bits;
                                return (0, (int)upper, upper);
                            }
                            if (operation.Opcode == "or" && bits < 0 && sourceRange.Minimum >= 0)
                            {
                                uint upperBits = PossibleBits(sourceRange.MayBits, sourceRange.Maximum);
                                int upper = bits | (int)upperBits;
                                return (bits, upper, null);
                            }
                            if (bits < 0 || sourceRange.Minimum < 0) return null;
                            uint combinedBits = PossibleBits(sourceRange.MayBits, sourceRange.Maximum) | (uint)bits;
                            if (combinedBits > int.MaxValue) return null;
                            return (operation.Opcode == "or" ? bits : 0, (int)combinedBits, combinedBits);
                        }
                        if (operation.Opcode is "sext" or "bitcast")
                        {
                            if (!AffineFormal(id, false, out HwRegisterNode? formalInput)) return null;
                            int width = formalInput!.Type.Width;
                            int sign = operation.Opcode == "sext" ? 1 << (width - 1) : 0;
                            return (-sign, (1 << width) - 1 - sign, null);
                        }
                        if (operation.Opcode is not ("add" or "sub" or "mul") ||
                            operation.Operands is not [var first, var second]) return null;
                        string left = Select(first, $"cw_pc_{boundPhase}"), right = Select(second, $"cw_pc_{boundPhase}");
                        bool constantLeft = Literal(left, out int amount);
                        if (!constantLeft && !Literal(right, out amount))
                        {
                            // Both subtrees must resolve to sampled inputs named by this witness.
                            if (Range(left, depth + 1) is not { } a ||
                                Range(right, depth + 1) is not { } b) return null;
                            long low, high;
                            if (operation.Opcode == "mul")
                            {
                                long ll = (long)a.Minimum * b.Minimum, lh = (long)a.Minimum * b.Maximum;
                                long hl = (long)a.Maximum * b.Minimum, hh = (long)a.Maximum * b.Maximum;
                                low = Math.Min(Math.Min(ll, lh), Math.Min(hl, hh));
                                high = Math.Max(Math.Max(ll, lh), Math.Max(hl, hh));
                            }
                            else
                            {
                                low = operation.Opcode == "add"
                                    ? (long)a.Minimum + b.Minimum : (long)a.Minimum - b.Maximum;
                                high = operation.Opcode == "add"
                                    ? (long)a.Maximum + b.Maximum : (long)a.Maximum - b.Minimum;
                            }
                            return low >= int.MinValue && high <= int.MaxValue ? ((int)low, (int)high, null) : null;
                        }
                        var source = Range(constantLeft ? right : left, depth + 1);
                        if (source is not { } operand) return null;
                        long min = operand.Minimum, max = operand.Maximum;
                        (long lower, long maximum) = operation.Opcode switch
                        {
                            "add" => (min + amount, max + amount),
                            "sub" when constantLeft => (amount - max, amount - min),
                            "sub" => (min - amount, max - amount),
                            "mul" => (Math.Min(min * amount, max * amount), Math.Max(min * amount, max * amount)),
                            _ => throw Invalid()
                        };
                        return lower >= int.MinValue && maximum <= int.MaxValue ? ((int)lower, (int)maximum, null) : null;
                    }

                    bool AffineFormal(string id, bool masked, out HwRegisterNode? matchedInput)
                    {
                        matchedInput = null;
                        foreach (string candidate in candidates)
                        {
                            if (nodes.GetValueOrDefault(candidate) is not HwRegisterNode input) continue;
                            if (id == candidate && masked && SignedInput(id))
                            {
                                matchedInput = input;
                                usedArguments.Add(candidate);
                                return true;
                            }
                            if (id == candidate || input.Type.Width is not (8 or 16) ||
                                nodes.GetValueOrDefault(id) is not HwOperationNode conversion ||
                                conversion.ResultType is not { Width: 32, Signedness: HwSignedness.Signed } ||
                                conversion.Overflow != HwOverflowMode.Wrap || conversion.Faults != HwFaultSemantics.None)
                                continue;
                            bool signedWiden = input.Type.Signedness == HwSignedness.Signed &&
                                conversion.Opcode == "sext" && conversion.Operands is [var source] && source == candidate;
                            bool unsignedWiden = input.Type.Signedness == HwSignedness.Unsigned &&
                                conversion.Opcode == "bitcast" && conversion.Operands is [var extended] &&
                                nodes.GetValueOrDefault(extended) is HwOperationNode
                                {
                                    Opcode: "zext", ResultType: { Width: 32, Signedness: HwSignedness.Unsigned },
                                    Operands: [var wire], Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None
                                } && wire == candidate;
                            if (!signedWiden && !unsignedWiden) continue;
                            matchedInput = input;
                            usedArguments.Add(candidate);
                            return true;
                        }
                        return false;
                    }
                }
                // A raw Int32 input has no useful upper bound. Only a
                // checked expression or an exact widening conversion may bind.
                if (nodes[bound] is not HwOperationNode || !AffineBound()) throw Invalid();
            }
            else if (!Constant(bound, extremum)) throw Invalid();

            // Resolve mux chains only for one known active edge or phase. An unknown
            // predicate must never be treated as false when establishing the bound.
            string Select(string id, string active)
            {
                int remaining = nodes.Count;
                while (nodes[id] is HwMuxNode mux)
                {
                    if (--remaining < 0 || !mux.Condition.StartsWith("cw_pc_", StringComparison.Ordinal) ||
                        nodes[mux.Condition] is not HwRegisterNode) throw Invalid();
                    id = mux.Condition == active ? mux.WhenTrue : mux.WhenFalse;
                }
                return id;
            }
            string PhiInput(string id, int from, int to)
            {
                if (nodes[id] is not HwRegisterNode register || !id.StartsWith("cw_phi_", StringComparison.Ordinal))
                    throw Invalid();
                HashSet<string> required = incoming[to].Select(p => Edge(p, Launch(to))).ToHashSet(StringComparer.Ordinal);
                string cursor = register.NextValue;
                string? selected = null;
                while (nodes.GetValueOrDefault(cursor) is HwMuxNode mux)
                {
                    if (!required.Remove(mux.Condition) || mux.ResultType != register.Type) throw Invalid();
                    if (mux.Condition == Edge(from, Launch(to))) selected = mux.WhenTrue;
                    cursor = mux.WhenFalse;
                }
                if (required.Count != 0 || cursor != id || selected is null) throw Invalid();
                return selected;
            }
            if (!Constant(PhiInput(induction, Phase(witness.Preheader), header), range.Start)) throw Invalid();
            string increment = PhiInput(induction, latch, header);
            void CheckCarry(int phase, string id, string expectedValue)
            {
                if (phase == header)
                {
                    if (id != expectedValue) throw Invalid();
                    return;
                }
                if (!visited.Add((phase, id))) return;
                if (incoming[phase].Count == 0) throw Invalid();
                foreach (int from in incoming[phase]) CheckCarry(from, PhiInput(id, from, phase), expectedValue);
            }
            foreach (int from in latchPhases)
            {
                string value = PhiInput(induction, from, header);
                if (nodes[value] is not HwOperationNode { Opcode: var opcode, Operands: [var prior, var stride] } ||
                    opcode != (descending ? "sub" : "add") ||
                    !Constant(Select(stride, $"cw_pc_{from}"), Math.Abs(range.Stride))) throw Invalid();
                visited.Clear();
                CheckCarry(from, Select(prior, $"cw_pc_{from}"), induction);
            }
            return (guard.WhenTrue, induction, increment);
        }
        if (!loop.HasCanonicalLoop()) throw Invalid();
        (string, string, string) outer = ValidateLoop(loop);
        if (!loop.NestedLoops.IsDefaultOrEmpty)
            foreach (RamLoopBound nested in loop.NestedLoops)
            {
                if (!nested.NestedLoops.IsDefaultOrEmpty || !nested.Phases.SequenceEqual(loop.Phases)) throw Invalid();
                ValidateLoop(nested);
            }
        return (outer.Item1, outer.Item2, outer.Item3, completion,
            [.. nodes.Keys.Where(id => id.StartsWith("cw_ram_shared_fu", StringComparison.Ordinal)).Order(StringComparer.Ordinal)]);
    }
}
