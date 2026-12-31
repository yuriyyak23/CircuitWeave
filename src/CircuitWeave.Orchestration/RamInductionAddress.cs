using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

/// <summary>Reconstructs a bounded signed offset from checked phase-local SSA.</summary>
internal sealed partial class RamInductionAddress
{
    private readonly RamLoopBound loop;
    private readonly int header;
    private readonly bool hasInductionInputs;
    private readonly int preheader;
    private readonly int latch;
    private readonly ImmutableArray<RamPhaseTransfer> headerInputs;
    private readonly HashSet<int> bodyPhases = new();
    private readonly Dictionary<(int Phase, string Value), RamPhaseOperation> definitions = new();
    private readonly Dictionary<(int Phase, string Value), RamPhaseTransfer> incoming = new();
    private abstract record PhiSource(int Phase, string Value)
    {
        internal RamBankAccess Input(RamBankAccess use) =>
            use with { Phase = Phase, Order = int.MaxValue, IndexValue = Value };
    }

    private sealed record PhiLeaf(RamPhaseTransfer Edge) : PhiSource(Edge.ProducerPhase, Edge.IncomingValueId);
    private sealed record PhiSplit(RamPhaseBranch Branch, PhiSource Yes, PhiSource No)
        : PhiSource(Branch.Phase, Branch.ConditionValueId);

    private readonly Dictionary<(int Phase, string Value), PhiSource> joins = new();
    private readonly Dictionary<int, (RamPhaseBranch Branch, bool Taken)[]> armGuards = new();
    private const int PrefixLength = 3;
    private const int MaximumRingPeriod = 1024;
    // Larger expressions are replayed from their operands, never expanded
    // into a table of their common period.
    private const int MaximumReplayPeriod = 65536;

    private static int SampleIndex(int trip, int period) =>
        trip < PrefixLength ? trip : PrefixLength + (trip - PrefixLength) % period;

    private static int CommonDivisor(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    private static int CombinePeriods(int left, int right)
    {
        // A zero period belongs to a moving operand. Its window already
        // ends at the next change, so it is stationary inside that window.
        // Never reinterpret an over-budget marker as a real cycle.
        if (left > MaximumReplayPeriod || right > MaximumReplayPeriod) return MaximumReplayPeriod + 1;
        left = Math.Max(1, left);
        right = Math.Max(1, right);
        return (int)Math.Min(MaximumReplayPeriod + 1L, (long)left / CommonDivisor(left, right) * right);
    }

    private readonly record struct RingLayout(int Mask, int Shift, int Flip, int Offset, int Period,
        int BlockBits = 0, int SignBits = 0)
    {
        internal int Map(int input) => (Move(input & Mask, Shift) ^ Flip ^ (input < 0 ? SignBits : 0)) + Offset;

        internal static int Move(int bits, int shift) => shift switch
        {
            >= 32 => 0,
            < 0 => bits >>> -shift,
            _ => bits << shift
        };
    }

    private readonly record struct AddressFootprint(ulong Cells, int First, int Second, int Third,
        int Tail, int Step, bool Known, RingLayout Ring = default,
        Func<int, int>? ReadCell = null, int SamplePeriod = 0, SegmentedSelect? Select = null,
        AddressOperation? Operation = null, AffineCondition? Activity = null,
        Func<int, int, int>? QuotientEnd = null)
    {
        internal bool ActiveAt(int trip) => Activity is not { } guard || guard.At(trip);

        internal int CellAt(int trip)
        {
            if (Select is { } choice)
                return choice.ArmAt(trip).CellAt(trip);
            if (Operation is { } op)
                return ApplyAddressOperation(op.Opcode, op.Left.CellAt(trip), op.Right.CellAt(trip));
            if (ReadCell is { } read) return read(trip);
            if (trip == 0) return First;
            if (trip == 1) return Second;
            if (trip == 2) return Third;
            // The SSA proof checks the full signed samples. The difference
            // of adjacent samples may require 33 bits, so replay its low word.
            int raw = RawAt(trip);
            return Ring.Period > 0 || Ring.BlockBits != 0 ? Ring.Map(raw) : raw;
        }

        private int RawAt(int trip) => unchecked(Tail + Step * (trip - PrefixLength));

        // Until the first selected input bit changes, every mapped cell
        // stays fixed. Use floor division also for negative values and strides.
        internal int BlockEnd(int trip, int horizon)
        {
            if (Activity is { } guard) horizon = guard.WindowEnd(trip, horizon);
            if (QuotientEnd is { } end) return end(trip, horizon);
            if (Select is { } choice)
            {
                int limit = choice.Condition.WindowEnd(trip, horizon);
                // A periodic guard may select either arm before its next boundary.
                return choice.Condition.Period == 1 ? choice.ArmAt(trip).BlockEnd(trip, limit) :
                    choice.WhenTrue.BlockEnd(trip, choice.WhenFalse.BlockEnd(trip, limit));
            }
            if (Operation is { } op)
                return op.Left.BlockEnd(trip, op.Right.BlockEnd(trip, horizon));
            if (Ring.BlockBits == 0) return AddressPeriod == 0 ? trip + 1 : horizon;
            long width = 1L << Ring.BlockBits;
            long position = RawAt(trip) & (width - 1);
            long remaining = Step > 0 ? width - 1 - position : position;
            return (int)Math.Min(horizon, trip + 1L + remaining / Math.Abs((long)Step));
        }

        // A nonstationary unmasked progression inside the bank can visit
        // at most 64 distinct cells. A constant tail repeats in one trip.
        internal int Period => Activity.HasValue || QuotientEnd is not null ? 0 : AddressPeriod;
        private int AddressPeriod => Select is not null || Operation is not null ? 0 :
            SamplePeriod != 0 ? SamplePeriod : Ring.Period > 0 ? Ring.Period : Step == 0 ? 1 : 0;
        // A comparison can span multiple selected arms. Its fixed period
        // must cover all arms, even ones inactive at the first visit.
        internal int MaximumWindowPeriod => Select is { } choice
            ? CombinePeriods(choice.Condition.Period, CombinePeriods(choice.WhenTrue.MaximumWindowPeriod, choice.WhenFalse.MaximumWindowPeriod))
            : Operation is { } op ? CombinePeriods(op.Left.MaximumWindowPeriod, op.Right.MaximumWindowPeriod)
            : Math.Max(1, AddressPeriod);
        internal int PeriodAt(int trip) => CombinePeriods(Activity?.Period ?? 1, AddressPeriodAt(trip));
        internal int AddressPeriodAt(int trip) => Select is { } choice ? choice.PeriodAt(trip) :
            Operation is { } op ? CombinePeriods(op.Left.PeriodAt(trip), op.Right.PeriodAt(trip)) : AddressPeriod;
    }

    private static int ApplyAddressOperation(string op, int left, int right) => op switch
    {
        "BitwiseAnd" => left & right,
        "BitwiseOr" => left | right,
        "BitwiseXor" => left ^ right,
        "Add" => unchecked(left + right),
        "Subtract" => unchecked(left - right),
        "Multiply" => unchecked(left * right),
        "SignedDivide" => left / right,
        "UnsignedDivide" => unchecked((int)((uint)left / (uint)right)),
        "ShiftLeft" => left << (right & 31),
        "ShiftRight" => left >> (right & 31),
        "LogicalShiftRight" => left >>> (right & 31),
        "ExtendSignedLow" => (left << (32 - right)) >> (32 - right),
        "ExtendUnsignedLow" => left & ((1 << right) - 1),
        _ => throw new InvalidDataException("Unsupported composed address operation.")
    };

    private sealed record AddressOperation(string Opcode, AddressFootprint Left, AddressFootprint Right);

    private sealed record SegmentedSelect(AffineCondition Condition, AddressFootprint WhenTrue, AddressFootprint WhenFalse)
    {
        internal AddressFootprint ArmAt(int trip) => Condition.At(trip) ? WhenTrue : WhenFalse;
        internal int PeriodAt(int trip) => Condition.Period == 1 ? ArmAt(trip).PeriodAt(trip) :
            CombinePeriods(Condition.Period, CombinePeriods(WhenTrue.PeriodAt(trip), WhenFalse.PeriodAt(trip)));
    }
    private readonly Dictionary<(int Phase, int Order, int Depth), AddressFootprint> footprints = new();
    private readonly CancellationToken token;

    internal RamInductionAddress(RamLoopBound loop, ImmutableArray<RamPhaseOperation> operations,
        ImmutableArray<RamPhaseTransfer> transfers, CancellationToken token,
        IReadOnlyDictionary<string, int>? balancedOffsets = null, ImmutableArray<RamPhaseBranch> branches = default)
    {
        this.loop = loop;
        this.token = token;
        var phases = loop.Phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
        header = phases[loop.Header].Phase;
        preheader = phases[loop.Preheader].Phase;
        latch = phases[loop.Latch].Phase;
        var controlInputs = loop.Phases.SelectMany(phase => new[] { phase.TrueTarget, phase.FalseTarget }
            .OfType<string>().Distinct().Select(target => (Target: target, phase.Phase))).ToLookup(edge => edge.Target);
        Dictionary<int, int> predecessors = new();
        if (balancedOffsets is null)
        {
            var current = phases[loop.Header];
            while (current.Block != loop.Latch && current.TrueTarget is { } next)
            {
                token.ThrowIfCancellationRequested();
                var targets = controlInputs[next];
                if (targets.Count() != 1 || targets.Single().Phase != current.Phase) break;
                var successor = phases[next];
                if (!predecessors.TryAdd(successor.Phase, current.Phase)) break;
                bodyPhases.Add(successor.Phase);
                current = successor;
            }
        }
        else
        {
            // PeriodicOffsets has established equal path lengths and no side
            // entries. Treat each arm as potentially active on every trip.
            foreach (string block in balancedOffsets.Keys)
            {
                if (block == loop.Header) continue;
                int phase = phases[block].Phase;
                bodyPhases.Add(phase);
                var inputs = controlInputs[block];
                if (inputs.Count() == 1) predecessors.Add(phase, inputs.Single().Phase);
            }
        }
        foreach (RamPhaseOperation operation in operations)
        {
            token.ThrowIfCancellationRequested();
            if ((operation.Phase == header || operation.Phase == preheader || bodyPhases.Contains(operation.Phase)) &&
                operation.ResultId is { } value && !definitions.TryAdd((operation.Phase, value), operation))
                throw new InvalidDataException("Ambiguous RAM address definition.");
        }
        foreach (RamPhaseTransfer transfer in transfers)
        {
            token.ThrowIfCancellationRequested();
            if (predecessors.TryGetValue(transfer.ConsumerPhase, out int predecessor) &&
                transfer.ProducerPhase == predecessor &&
                !incoming.TryAdd((transfer.ConsumerPhase, transfer.ArgumentId), transfer))
                throw new InvalidDataException("Ambiguous RAM address transfer.");
        }
        if (balancedOffsets is not null)
        {
            var byConsumer = transfers.ToLookup(t => t.ConsumerPhase);
            var choices = branches.ToDictionary(b => b.Phase);
            armGuards[header] = [];
            foreach (string block in balancedOffsets.OrderBy(pair => pair.Value).Select(pair => pair.Key))
            {
                token.ThrowIfCancellationRequested();
                int phase = phases[block].Phase;
                if (phase == header) continue;
                // Every predecessor is one enabled edge earlier. Keep only
                // decisions necessary on every path reaching this phase.
                var required = controlInputs[block].Select(edge => edge.Phase).ToHashSet();
                var paths = required.ToDictionary(parent => parent, parent =>
                {
                    var path = armGuards[parent];
                    if (parent == header || !choices.TryGetValue(parent, out var branch)) return path;
                    return path.Append((branch, branch.TruePhase == phase)).ToArray();
                });
                armGuards[phase] = paths.Values.Aggregate((a, b) => a.Intersect(b).ToArray());
                if (required.Count == 1) continue;
                // Partition only on a decision proved on every incoming edge
                // of this subset. Inner decisions need not dominate the whole join.
                PhiSource? ResolveJoin(RamPhaseTransfer[] edges)
                {
                    token.ThrowIfCancellationRequested();
                    if (edges.Length == 1) return new PhiLeaf(edges[0]);
                    if (edges.Length > 8) return null;
                    foreach (var (branch, _) in paths[edges[0].ProducerPhase])
                    {
                        var yes = edges.Where(e => paths[e.ProducerPhase].Contains((branch, true))).ToArray();
                        if (yes.Length == 0 || yes.Length == edges.Length) continue;
                        var no = edges.Where(e => paths[e.ProducerPhase].Contains((branch, false))).ToArray();
                        if (yes.Length + no.Length != edges.Length) continue;
                        return ResolveJoin(yes) is { } left && ResolveJoin(no) is { } right
                            ? new PhiSplit(branch, left, right) : null;
                    }
                    return null;
                }
                foreach (var group in byConsumer[phase].GroupBy(t => t.ArgumentId, StringComparer.Ordinal))
                {
                    token.ThrowIfCancellationRequested();
                    var representative = group.First();
                    if (representative.ArgumentOrdinal is not >= 0 ||
                        group.Any(t => t.ArgumentOrdinal != representative.ArgumentOrdinal) ||
                        group.Count() != required.Count || !required.SetEquals(group.Select(t => t.ProducerPhase)))
                        continue;
                    // Preserve simultaneous phi bindings even when the
                    // branch itself has no induction-based trip predicate.
                    if (required.Count <= 8)
                    {
                        if (!joinParents.ContainsKey(phase))
                            joinParents.Add(phase, required.Order().ToArray());
                        foreach (var edge in group)
                            joinInputs.Add((phase, edge.ProducerPhase, group.Key), edge);
                    }
                    // Reuse a real edge only when every path proves the same
                    // defining SSA value or the same signed Int32 literal.
                    var origin = Origin(representative);
                    if (origin.HasValue && group.Skip(1).All(t => Origin(t) == origin))
                        incoming.Add((phase, group.Key), representative);
                    else if (ResolveJoin(group.ToArray()) is { } join)
                        joins.Add((phase, group.Key), join);
                }
            }
        }
        headerInputs = transfers.Where(transfer => transfer.ConsumerPhase == header).ToImmutableArray();
        bool HasInductionInput(int producer, string value) =>
            definitions.TryGetValue((producer, value), out var definition) && definition.TypeIdentity == "s32" &&
            transfers.Any(transfer => transfer.ProducerPhase == producer && transfer.ConsumerPhase == header &&
                transfer.ArgumentId == loop.InductionPhi && transfer.IncomingValueId == value &&
                transfer.ProducerOrder == definition.Order);
        hasInductionInputs = HasInductionInput(preheader, loop.InitialValue) &&
            HasInductionInput(latch, loop.Increment);
    }

    private (int Phase, string Value, long? Literal)? Origin(RamPhaseTransfer transfer)
    {
        int phase = transfer.ProducerPhase, before = int.MaxValue;
        string value = transfer.IncomingValueId;
        if (definitions.TryGetValue((phase, value), out var producer)
            ? transfer.ProducerOrder != producer.Order : transfer.ProducerOrder.HasValue) return null;
        for (int remaining = 32; remaining > 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (definitions.TryGetValue((phase, value), out var node))
            {
                if (node.Order >= before || node.ScalarOperands.IsDefault) return null;
                if (node.Opcode == "Constant" && node.TypeIdentity == "s32" &&
                    TryReadConstant(phase, value, before, out long literal)) return (-1, "", literal);
                if (node.Opcode is not ("Copy" or "UnaryPlus") || node.ScalarOperands is not [var source])
                    return (phase, value, null);
                value = source;
                before = node.Order;
            }
            else if (!TryFollowTransfer(ref phase, ref value, ref before))
                return (phase, value, null);
        }
        return null;
    }

    private bool TryGetProgression(RamBankAccess access, int depth, out AddressFootprint proof)
    {
        proof = default;
        // The header can execute when the loop test fails, so the body trip
        // envelope cannot justify a memory access made by the header itself.
        if (!hasInductionInputs || !bodyPhases.Contains(access.Phase)) return false;
        int trips = loop.MaximumIterations;
        if (trips < 1 || !TryResolveProgression(access.Phase, access.IndexValue, access.Order, 256,
                out long first, out long second, out long third, out long tail, out long last)) return false;
        if (first < 0 || first >= depth || second < 0 || second >= depth || third < 0 || third >= depth ||
            tail < 0 || tail >= depth || last < 0 || last >= depth) return false;
        int step = trips <= 4 ? 0 : (int)((last - tail) / (trips - 4L));
        proof = new(0, (int)first, (int)second, (int)third, (int)tail, step, true);
        return true;
    }

    private bool TryResolveProgression(int phase, string index, int order, int remaining,
        out long firstValue, out long secondValue, out long thirdValue, out long tailValue, out long lastValue)
    {
        int trips = loop.MaximumIterations;
        var memo = new Dictionary<(int Phase, string Value, int Before), (long First, long Second, long Third, long Tail, long Last)>();
        return TryResolve(phase, index, order, 0, out firstValue, out secondValue, out thirdValue, out tailValue, out lastValue);

        bool TryResolve(int at, string value, int before, int depthLevel,
            out long start, out long second, out long third, out long tail, out long end)
        {
            token.ThrowIfCancellationRequested();
            start = second = third = tail = end = 0;
            var key = (at, value, before);
            if (memo.TryGetValue(key, out var cached))
            {
                (start, second, third, tail, end) = cached;
                return true;
            }
            // Bound stack depth and total work for malformed or very large SSA graphs.
            if (depthLevel >= 64 || --remaining < 0) return false;
            if (at == header && !definitions.ContainsKey((at, value)))
            {
                long step;
                if (value == loop.InductionPhi)
                {
                    start = loop.Induction?.Start ?? 0;
                    step = loop.Induction?.Stride ?? 1;
                    second = trips > 1 ? start + step : start;
                    third = trips > 2 ? start + 2 * step : second;
                    tail = trips > 3 ? start + 3 * step : third;
                }
                else if (!TryGetPhiProgression(value, new(StringComparer.Ordinal), new PhiBudget(), out start, out second, out third, out tail, out step)) return false;
                end = trips > 3 ? tail + (trips - 4L) * step : third;
            }
            else if (TryReadConstant(at, value, before, out long constant)) start = second = third = tail = end = constant;
            else if (definitions.TryGetValue((at, value), out var definition))
            {
                if (definition.Order >= before || definition.TypeIdentity != "s32" ||
                    definition.ScalarOperands.IsDefault) return false;
                var operands = definition.ScalarOperands;
                if (definition.Opcode is "Copy" or "UnaryPlus" or "Negate" or "OnesComplement" && operands.Length == 1)
                {
                    if (!TryResolve(at, operands[0], definition.Order, depthLevel + 1, out start, out second, out third, out tail, out end)) return false;
                    if (definition.Opcode is "Negate" or "OnesComplement")
                    {
                        // Keep Int64 until the shared nonwrapping envelope check.
                        long offset = definition.Opcode == "Negate" ? 0 : -1;
                        (start, second, third, tail, end) =
                            (offset - start, offset - second, offset - third, offset - tail, offset - end);
                    }
                }
                else
                {
                    if (operands.Length != 2 || definition.Opcode is not ("Add" or "Subtract" or "Multiply")) return false;
                    if (definition.Opcode == "Multiply" &&
                        !TryReadConstant(at, operands[0], definition.Order, out _) &&
                        !TryReadConstant(at, operands[1], definition.Order, out _)) return false;
                    if (!TryResolve(at, operands[0], definition.Order, depthLevel + 1, out long a, out long a2, out long a3, out long a4, out long b) ||
                        !TryResolve(at, operands[1], definition.Order, depthLevel + 1, out long c, out long c2, out long c3, out long c4, out long d)) return false;
                    (start, second, third, tail, end) = definition.Opcode switch
                    {
                        "Add" => (a + c, a2 + c2, a3 + c3, a4 + c4, b + d),
                        "Subtract" => (a - c, a2 - c2, a3 - c3, a4 - c4, b - d),
                        _ => (a * c, a2 * c2, a3 * c3, a4 * c4, b * d)
                    };
                }
            }
            else
            {
                if (!TryFollowTransfer(ref at, ref value, ref before) ||
                    !TryResolve(at, value, before, depthLevel + 1, out start, out second, out third, out tail, out end)) return false;
            }
            // Every intermediate must remain signed Int32 over the full affine envelope.
            if (start < int.MinValue || start > int.MaxValue || second < int.MinValue || second > int.MaxValue ||
                third < int.MinValue || third > int.MaxValue || tail < int.MinValue || tail > int.MaxValue ||
                end < int.MinValue || end > int.MaxValue) return false;
            memo[key] = (start, second, third, tail, end);
            return true;
        }
    }

    // Bound the expanded dependency tree, including repeated sibling uses.
    private sealed class PhiBudget { internal int Remaining = 256; }

    private bool TryGetPhiProgression(string phi, HashSet<string> chain, PhiBudget budget,
        out long first, out long second, out long third, out long tail, out long step)
    {
        first = second = third = tail = step = 0;
        // Each branch carries its own active path for cycle and depth checks.
        if (--budget.Remaining < 0 || phi == loop.InductionPhi || chain.Count >= 8 || !chain.Add(phi)) return false;
        if (!TryGetLoopBinding(phi, out var initial, out var update) ||
            WordType(header, phi, int.MaxValue) != "s32" ||
            !TryReadConstant(preheader, initial, int.MaxValue, out long start)) return false;

        int trips = loop.MaximumIterations;
        int origin = latch, limit = int.MaxValue;
        string root = update;
        if (!Peel(ref origin, ref root, ref limit)) return false;
        if (!definitions.TryGetValue((origin, root), out var operation))
        {
            if (origin != header) return false;
            if (root != phi)
                return TryDependent([root], [new(Dependency: 0)], out first, out second, out third, out tail, out step);
            first = second = third = tail = start;
            return true;
        }
        if (TryReadConstant(origin, root, limit, out long reset))
        {
            // The first body access precedes the first latch assignment.
            first = start;
            second = third = tail = trips > 1 ? reset : start;
            return true;
        }
        long stride;
        if ((operation.Opcode is "Add" or "Subtract") && operation.ScalarOperands is [var left, var amount] &&
            IsSelf(left) && TryReadConstant(origin, amount, operation.Order, out long rightConstant))
            stride = operation.Opcode == "Add" ? rightConstant : -rightConstant;
        else if (operation.Opcode == "Add" && operation.ScalarOperands is [var offset, var right] &&
                 IsSelf(right) && TryReadConstant(origin, offset, operation.Order, out long leftConstant))
            stride = leftConstant;
        else if (TryResolveDependentTransform(root, out var sources, out var stages))
            return TryDependent(sources, stages, out first, out second, out third, out tail, out step);
        else return false;

        long last = start + (trips - 1L) * stride;
        // The last executed latch still computes the value for the next header.
        long next = start + (long)trips * stride;
        if (start < int.MinValue || start > int.MaxValue || last < int.MinValue ||
            last > int.MaxValue || next < int.MinValue || next > int.MaxValue) return false;
        first = start;
        second = trips > 1 ? start + stride : start;
        third = trips > 2 ? start + 2 * stride : second;
        tail = trips > 3 ? start + 3 * stride : third;
        step = stride;
        return true;

        bool TryDependent(IReadOnlyList<string> sources, IReadOnlyList<TransformStep> stages,
            out long resultFirst, out long resultSecond, out long resultThird, out long resultTail, out long resultStep)
        {
            resultFirst = resultSecond = resultThird = resultTail = resultStep = 0;
            Span<long> firstInputs = stackalloc long[4];
            Span<long> secondInputs = stackalloc long[4];
            Span<long> thirdInputs = stackalloc long[4];
            Span<long> penultimateInputs = stackalloc long[4];
            Span<long> lastInputs = stackalloc long[4];
            Span<long> slopes = stackalloc long[4];
            for (int slot = 0; slot < sources.Count; slot++)
            {
                string sourcePhi = sources[slot];
                long sourceFirst, sourceSecond, sourceThird, sourceTail, sourceStep;
                if (sourcePhi == loop.InductionPhi)
                {
                    if (!hasInductionInputs) return false;
                    sourceFirst = loop.Induction?.Start ?? 0;
                    sourceStep = loop.Induction?.Stride ?? 1;
                    sourceSecond = trips > 1 ? sourceFirst + sourceStep : sourceFirst;
                    sourceThird = trips > 2 ? sourceSecond + sourceStep : sourceSecond;
                    sourceTail = trips > 3 ? sourceThird + sourceStep : sourceThird;
                }
                else if (!TryGetPhiProgression(sourcePhi, new HashSet<string>(chain, StringComparer.Ordinal), budget,
                             out sourceFirst, out sourceSecond, out sourceThird, out sourceTail, out sourceStep) ||
                         (trips > 3 && sourceTail != sourceThird + sourceStep)) return false;
                // The input must be affine from trip 2: the latch shifts its
                // two exceptional samples into visits 1 and 2 of this phi.
                long sourceLast = trips > 3 ? sourceTail + (trips - 4L) * sourceStep : sourceThird;
                firstInputs[slot] = sourceFirst;
                secondInputs[slot] = sourceSecond;
                thirdInputs[slot] = sourceThird;
                penultimateInputs[slot] = trips > 3 ? sourceLast - sourceStep : sourceSecond;
                lastInputs[slot] = sourceLast;
                slopes[slot] = sourceStep;
            }
            if (!TryEvaluateTransform(stages, firstInputs, false, out long firstUpdate) ||
                !TryEvaluateTransform(stages, secondInputs, false, out long secondUpdate) ||
                !TryEvaluateTransform(stages, thirdInputs, false, out long thirdUpdate) ||
                !TryEvaluateTransform(stages, penultimateInputs, false, out _) ||
                !TryEvaluateTransform(stages, lastInputs, false, out _) ||
                !TryEvaluateTransform(stages, slopes, true, out resultStep)) return false;
            resultFirst = start;
            resultSecond = trips > 1 ? firstUpdate : start;
            resultThird = trips > 2 ? secondUpdate : resultSecond;
            resultTail = trips > 3 ? thirdUpdate : resultThird;
            return true;
        }

        bool TryResolveDependentTransform(string resultValue, out List<string> sources, out List<TransformStep> stages)
        {
            List<string> dependencies = [];
            List<TransformStep> ordered = [];
            int remainingStages = 8;
            bool valid = Read(origin, resultValue, limit) && dependencies.Count > 0;
            sources = dependencies;
            stages = ordered;
            return valid;

            bool Read(int at, string value, int before)
            {
                token.ThrowIfCancellationRequested();
                if (!Peel(ref at, ref value, ref before)) return false;
                if (TryReadConstant(at, value, before, out long literal))
                {
                    ordered.Add(new(Constant: (int)literal));
                    return true;
                }
                if (!definitions.TryGetValue((at, value), out var node))
                {
                    string resolved = value;
                    if (resolved == phi) return false;
                    int slot = dependencies.IndexOf(resolved);
                    if (slot < 0)
                    {
                        if (dependencies.Count == 4) return false;
                        slot = dependencies.Count;
                        dependencies.Add(resolved);
                    }
                    ordered.Add(new(Dependency: slot));
                    return true;
                }
                if (node.Opcode is "Negate" or "OnesComplement" && node.ScalarOperands is [var operand])
                {
                    if (--remainingStages < 0) return false;
                    ordered.Add(new(Constant: node.Opcode == "Negate" ? 0 : -1));
                    if (!Read(at, operand, node.Order)) return false;
                    ordered.Add(new("Subtract"));
                    return true;
                }
                if (--remainingStages < 0 || node.Opcode is not ("Add" or "Subtract" or "Multiply") ||
                    node.ScalarOperands is not [var a, var b]) return false;
                bool aConstant = TryReadConstant(at, a, node.Order, out long aValue);
                bool bConstant = TryReadConstant(at, b, node.Order, out long bValue);
                if (node.Opcode == "Multiply" && (aConstant == bConstant || (aConstant ? aValue : bValue) == 0))
                    return false;
                if (aConstant && node.Opcode is ("Add" or "Multiply")) (a, b) = (b, a);
                if (!Read(at, a, node.Order) || !Read(at, b, node.Order)) return false;
                ordered.Add(new(node.Opcode));
                return true;
            }
        }

        bool IsSelf(string value)
        {
            int at = origin, before = operation.Order;
            return Peel(ref at, ref value, ref before) && at == header && value == phi &&
                !definitions.ContainsKey((at, value));
        }

        // Follow only the recorded unique-predecessor transfers. Each operand
        // restarts at its own definition site, never at the consuming latch.
        bool Peel(ref int at, ref string value, ref int before)
        {
            for (int remaining = 32; remaining > 0; remaining--)
            {
                token.ThrowIfCancellationRequested();
                if (definitions.TryGetValue((at, value), out var node))
                {
                    if (node.Order >= before || node.TypeIdentity != "s32" || node.ScalarOperands.IsDefault)
                        return false;
                    if (node.Opcode is not ("Copy" or "UnaryPlus")) return true;
                    if (node.ScalarOperands is not [var copied]) return false;
                    before = node.Order;
                    value = copied;
                    continue;
                }
                if (at == header)
                {
                    string argument = value;
                    return headerInputs.Any(transfer => transfer.ArgumentId == argument);
                }
                if (!TryFollowTransfer(ref at, ref value, ref before)) return false;
            }
            return false;
        }
    }

    private readonly record struct TransformStep(string? Opcode = null, int? Constant = null, int? Dependency = null);

    private static bool TryEvaluateTransform(IReadOnlyList<TransformStep> stages, ReadOnlySpan<long> inputs,
        bool slope, out long result)
    {
        result = 0;
        Span<(Int128 Value, int Literal)> stack = stackalloc (Int128, int)[9];
        int count = 0;
        foreach (var stage in stages)
        {
            if (stage.Dependency is int slot)
            {
                stack[count++] = (inputs[slot], 0);
                continue;
            }
            if (stage.Constant is int literal)
            {
                stack[count++] = (slope ? 0 : literal, literal);
                continue;
            }
            var right = stack[--count];
            var left = stack[--count];
            Int128 value = stage.Opcode switch
            {
                "Add" => left.Value + right.Value,
                "Subtract" => left.Value - right.Value,
                _ when !slope => left.Value * right.Value,
                _ => left.Value * right.Literal
            };
            long minimum = slope ? -(long)uint.MaxValue : int.MinValue;
            long maximum = slope ? uint.MaxValue : int.MaxValue;
            if (value < minimum || value > maximum) return false;
            stack[count++] = (value, 0);
        }
        result = (long)stack[0].Value;
        return true;
    }

    private readonly Dictionary<int, int[]> joinParents = new();
    private readonly Dictionary<(int Phase, int Parent, string Id), RamPhaseTransfer> joinInputs = new();
    private readonly Dictionary<(int Phase, int? Parent), RamGuardExclusion> guardsByPhase = new();

    private bool GuardsDisjoint(RamBankAccess left, RamBankAccess right)
    {
        int phase = left.Phase;
        if (Disjoint(null)) return true;
        if (!joinParents.TryGetValue(phase, out var parents)) return false;
        foreach (int parent in parents)
        {
            token.ThrowIfCancellationRequested();
            if (!Disjoint(parent)) return false;
        }
        return true;

        bool Disjoint(int? parent)
        {
            var key = (phase, parent);
            if (!guardsByPhase.TryGetValue(key, out var resolver))
            {
                resolver = CreateResolver(parent);
                guardsByPhase.Add(key, resolver);
            }
            return resolver.Disjoint(left.GuardValueId, left.Order, right.GuardValueId, right.Order,
                left.IndexValue, right.IndexValue);
        }

        RamGuardExclusion CreateResolver(int? parent)
        {
            // Only project exact constants at entry. All other incoming
            // values stay opaque, with their original phase-local identity.
            RamPhaseOperation? IncomingConstant(string id)
            {
                if (parent is not int from || definitions.ContainsKey((phase, id)) ||
                    !joinInputs.TryGetValue((phase, from, id), out var edge) ||
                    edge.ProducerOrder is not int producerOrder ||
                    !definitions.TryGetValue((from, edge.IncomingValueId), out var source) ||
                    source.Order != producerOrder) return null;
                string value = edge.IncomingValueId;
                int before = producerOrder;
                for (int remaining = 16; remaining-- > 0;)
                {
                    if (source.ScalarOperands.IsDefault) return null;
                    if (source.Opcode == "Constant" && source.ScalarOperands.Length == 0) return source;
                    if (source.Opcode is not ("Copy" or "UnaryPlus") ||
                        source.ScalarOperands is not [var operand]) return null;
                    value = operand;
                    before = source.Order;
                    if (!definitions.TryGetValue((from, value), out source) || source.Order >= before)
                        return null;
                }
                return null;
            }
            System.Numerics.BigInteger? Literal(string id, int before)
            {
                if (definitions.TryGetValue((phase, id), out var op))
                {
                    if (op.Order >= before) return null;
                }
                else op = IncomingConstant(id);
                if (op is null || op.Opcode != "Constant" || op.ScalarOperands.IsDefault ||
                    op.ScalarOperands.Length != 0 ||
                    op.TypeIdentity is not ("s8" or "u8" or "s16" or "u16" or "s32" or "u32" or "s64" or "u64"))
                    return null;
                int width = int.Parse(op.TypeIdentity.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture);
                return RamGuardExclusion.DecodeLiteral(op.ScalarConstantBits, width, op.TypeIdentity[0] == 's');
            }
            RamGuardExclusion.Node? Lookup(string id)
            {
                if (definitions.TryGetValue((phase, id), out var node))
                    return node.TypeIdentity == "bool" && !node.ScalarOperands.IsDefault
                        ? new(node.Order, node.Opcode, node.ScalarOperands, node.ScalarConstantBits) : null;
                return IncomingConstant(id) is { TypeIdentity: "bool" } bit
                    ? new(-1, bit.Opcode, bit.ScalarOperands, bit.ScalarConstantBits) : null;
            }
            RamGuardExclusion.Node? Word(string id)
            {
                if (definitions.TryGetValue((phase, id), out var word))
                    return word.TypeIdentity is "s32" or "u32" && !word.ScalarOperands.IsDefault
                        ? RamGuardExclusion.Node.Word(word.Order, word.Opcode, word.ScalarOperands,
                            word.TypeIdentity == "s32", word.ScalarConversion) : null;
                return IncomingConstant(id) is { TypeIdentity: "s32" or "u32" } value
                    ? new(-1, value.Opcode, value.ScalarOperands, value.ScalarConstantBits) : null;
            }
            return new RamGuardExclusion(Lookup, Literal, Word);
        }
    }

    internal bool MayOverlapInPhase(RamBankAccess left, RamBankAccess right, int depth)
    {
        token.ThrowIfCancellationRequested();
        if (left.Phase != right.Phase || depth is < 1 or > 64) return true;
        // An opaque predicate may change on the next visit. This proof
        // applies only within this phase, never to carried RAW/WAR/WAW.
        if (GuardsDisjoint(left, right)) return false;
        var a = Footprint(left, depth);
        var b = Footprint(right, depth);
        if ((a.Cells & b.Cells) == 0) return false;
        if (!a.Known || !b.Known) return !OppositeAddressBits(left, right, depth);
        return !TryVisitDistance(a, b, loop.MaximumIterations, sameIteration: true, out var distance) ||
            distance.HasValue;
    }

    // At fixed positive II, the smallest feasible distance supplies the
    // strongest separation constraint for this pair of operations.
    internal int? MinimumPositiveDistance(RamBankAccess producer, RamBankAccess consumer, int depth)
        => TryMinimumPositiveDistance(producer, consumer, depth, out var distance) ? distance : null;

    // Success with no distance proves that no ordered pair intersects.
    // Failure requires the physical bank's conservative ordering.
    internal bool TryMinimumPositiveDistance(RamBankAccess producer, RamBankAccess consumer, int depth,
        out int? distance)
    {
        token.ThrowIfCancellationRequested();
        distance = null;
        int trips = loop.MaximumIterations;
        if (trips <= 1) return true;
        if (depth is < 1 or > 64 ||
            !bodyPhases.Contains(producer.Phase) || !bodyPhases.Contains(consumer.Phase))
            return false;

        var from = Footprint(producer, depth);
        var to = Footprint(consumer, depth);
        ulong common = from.Cells & to.Cells;
        if (common == 0) return true;
        return from.Known && to.Known &&
            TryVisitDistance(from, to, trips, sameIteration: false, out distance);
    }

    private AddressFootprint Footprint(RamBankAccess access, int depth)
    {
        var key = (access.Phase, access.Order, depth);
        if (footprints.TryGetValue(key, out var proof)) return proof;
        // Bound total work even when a shared SSA subtree occurs in both arms.
        var budget = (Selects: 7, Operations: 12, AllowComparison: true);
        if (!TryGetFootprintTree(access, depth, ref budget, out proof))
            proof = new(PossibleCells(access, depth), 0, 0, 0, 0, 0, false);

        if (proof.Known)
        {
            // The address and the access predicate are independent proofs.
            // Unknown predicates leave their accesses live on every visit.
            AffineCondition? active = null;
            if (bodyPhases.Contains(access.Phase) && access.GuardValueId is { } guardId &&
                TryGetAffineCondition(access with { IndexValue = guardId }, out var local))
                active = local;
            if (armGuards.TryGetValue(access.Phase, out var arms))
            {
                foreach (var arm in arms)
                {
                    if (!TryGetAffineCondition(access with { Phase = arm.Branch.Phase, Order = int.MaxValue,
                        IndexValue = arm.Branch.ConditionValueId }, out var split)) continue;
                    var prior = active;
                    active = new AffineCondition(t => split.At(t) == arm.Taken && (prior?.At(t) ?? true),
                        (t, end) => split.WindowEnd(t, prior?.WindowEnd(t, end) ?? end),
                        CombinePeriods(split.Period, prior?.Period ?? 1));
                }
            }
            proof = proof with { Activity = active };
            ulong cells = 0;
            int replayBudget = 4 * MaximumReplayPeriod;
            int samples = proof.Period == 0 ? loop.MaximumIterations :
                Math.Min(loop.MaximumIterations, PrefixLength + proof.Period);
            for (int visit = 0; visit < samples;)
            {
                token.ThrowIfCancellationRequested();
                int boundary = visit < PrefixLength ? visit + 1 : proof.BlockEnd(visit, samples);
                int windowPeriod = proof.PeriodAt(visit);
                int count = Math.Min(boundary - visit, windowPeriod);
                if (visit >= PrefixLength && count > MaximumRingPeriod &&
                    (count > MaximumReplayPeriod ||
                     proof.Activity.HasValue && GuardedCost(proof, null, visit, 0) < count) &&
                    TryGuardedCells(proof, null, depth, visit, 0, boundary - visit, ref replayBudget, out ulong enabled))
                {
                    cells |= enabled;
                    visit = boundary;
                    continue;
                }
                if (windowPeriod > MaximumRingPeriod) replayBudget -= count;
                if (replayBudget < 0 || count > MaximumReplayPeriod)
                {
                    proof = new(PossibleCells(access, depth), 0, 0, 0, 0, 0, false);
                    footprints.Add(key, proof);
                    return proof;
                }
                int end = visit + count;
                for (int sample = visit; sample < end; sample++)
                {
                    if ((sample & 255) == 0) token.ThrowIfCancellationRequested();
                    int cell = proof.CellAt(sample);
                    // Operands may be wider than the bank. Validate the final
                    // address before any mask shift or latest[] lookup.
                    if (cell < 0 || cell >= depth)
                    {
                        proof = new(ulong.MaxValue, 0, 0, 0, 0, 0, false);
                        footprints.Add(key, proof);
                        return proof;
                    }
                    if (proof.ActiveAt(sample)) cells |= 1UL << cell;
                }
                visit = boundary;
            }
            proof = proof with { Cells = cells };
        }
        footprints.Add(key, proof);
        return proof;
    }

    private static int GuardedCost(AddressFootprint proof, AddressFootprint? partner, int start, int offset)
    {
        int p = CombinePeriods(proof.AddressPeriodAt(start), partner?.AddressPeriodAt(start + offset) ?? 1);
        int q = CombinePeriods(proof.Activity?.Period ?? 1, partner?.Activity?.Period ?? 1);
        return p > MaximumReplayPeriod || q > MaximumReplayPeriod ? int.MaxValue : p + 2 * q;
    }

    // An address phase i recurs at i + k*p. A guard of period q sees
    // exactly the orbit reached by advancing p modulo q. Walking backwards
    // finds the first enabled occurrence without expanding the joint period.
    // At a fixed distance, compose the two address periods separately from
    // the two guard periods. Each pair can fit even when their LCM does not.
    private bool TryGuardedCells(AddressFootprint proof, AddressFootprint? partner,
        int depth, int start, int offset, int length,
        ref int budget, out ulong cells)
    {
        cells = 0;
        int other = start + offset;
        int p = CombinePeriods(proof.AddressPeriodAt(start), partner?.AddressPeriodAt(other) ?? 1);
        int q = CombinePeriods(proof.Activity?.Period ?? 1, partner?.Activity?.Period ?? 1);
        if (p > MaximumReplayPeriod || q > MaximumReplayPeriod)
            return TryComposedCells(proof, partner, depth, start, offset, length, ref budget, out cells);
        if (p < 1 || q < 1 ||
            length < Math.Max(p, q) || (budget -= p + 2 * q) < 0) return false;
        int divisor = CommonDivisor(p, q);
        int orbit = q / divisor;
        int step = p % q;
        int work = 0;
        for (int origin = 0; origin < divisor; origin++)
        {
            int j = origin;
            int wait = orbit;
            // The first pass supplies wraparound lookahead. On the second
            // pass visit each address phase once, including inactive cells
            // for the unconditional bank-depth check.
            for (int k = 0; k < 2 * orbit; k++)
            {
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                bool active = proof.ActiveAt(start + j) && (partner?.ActiveAt(other + j) ?? true);
                wait = active ? 0 : Math.Min(orbit, wait + 1);
                if (k >= orbit)
                {
                    for (int i = j; i < p; i += q)
                    {
                        if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                        int cell = proof.CellAt(start + i);
                        if (cell < 0 || cell >= depth) return false;
                        if (wait < orbit && i + (long)wait * p < length &&
                            (partner is null || partner.Value.CellAt(other + i) == cell))
                            cells |= 1UL << cell;
                    }
                }
                j -= step;
                if (j < 0) j += q;
            }
        }
        return true;
    }

    private readonly record struct OperandSample(int A, int B, int C, int D, int E, int F, int G, int H)
    {
        internal int this[int index] => index switch
        {
            0 => A, 1 => B, 2 => C, 3 => D, 4 => E, 5 => F, 6 => G, 7 => H,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        // Each slot belongs to exactly one group. The other group stores zero.
        internal OperandSample Merge(OperandSample other) =>
            new(A | other.A, B | other.B, C | other.C, D | other.D,
                E | other.E, F | other.F, G | other.G, H | other.H);
    }

    // Inside this window each operand and guard has its own fixed period.
    // Keep two synchronized groups instead of replaying their full LCM.
    private bool TryComposedCells(AddressFootprint proof, AddressFootprint? partner,
        int depth, int start, int offset, int length, ref int budget, out ulong cells)
    {
        cells = 0;
        if (start < PrefixLength || length <= MaximumReplayPeriod) return false;
        int other = start + offset;
        List<(int Period, Func<int, int> Read)> terms = new(8);
        Func<OperandSample, int>? Bind(int period, Func<int, int> read)
        {
            if (period == 1)
            {
                int fixedValue = read(0);
                return _ => fixedValue;
            }
            if (period is < 1 or > MaximumReplayPeriod || terms.Count == 8) return null;
            int slot = terms.Count;
            terms.Add((period, read));
            return sample => sample[slot];
        }

        Func<OperandSample, int>? Predicate(AffineCondition? guard, int origin) =>
            guard is { } test ? Bind(test.Period, i => test.At(origin + i) ? 1 : 0) : _ => 1;

        // Keep representable subtrees intact. Split a longer period at the
        // operation that combines its inputs, retaining exact operand order.
        Func<OperandSample, int>? Compile(AddressFootprint word, int origin, bool root = false)
        {
            int period = word.AddressPeriodAt(origin);
            if (period == 0)
            {
                if (word.BlockEnd(origin, origin + length) != origin + length) return null;
                period = 1;
            }
            if (period <= MaximumReplayPeriod && (!root || word.Operation is null))
                return Bind(period, i => word.CellAt(origin + i));
            if (word.Operation is { } op)
            {
                if (Compile(op.Left, origin) is not { } lhs || Compile(op.Right, origin) is not { } rhs)
                    return null;
                return sample => ApplyAddressOperation(op.Opcode, lhs(sample), rhs(sample));
            }
            if (word.Select is not { } choice) return null;
            // BlockEnd covers only the taken arm for a stationary predicate.
            if (choice.Condition.Period == 1) return Compile(choice.ArmAt(origin), origin);
            if (Predicate(choice.Condition, origin) is not { } select ||
                Compile(choice.WhenTrue, origin) is not { } yes ||
                Compile(choice.WhenFalse, origin) is not { } no) return null;
            return sample => select(sample) != 0 ? yes(sample) : no(sample);
        }

        if (Compile(proof, start, true) is not { } first ||
            Predicate(proof.Activity, start) is not { } enabled) return false;
        Func<OperandSample, int>? second = null;
        Func<OperandSample, int> partnerEnabled = _ => 1;
        if (partner is { } targetProof)
        {
            second = Compile(targetProof, other, true);
            if (second is null || Predicate(targetProof.Activity, other) is not { } active) return false;
            partnerEnabled = active;
        }
        if (terms.Count == 1)
        {
            int period = terms[0].Period;
            if (period <= 0 || period > MaximumReplayPeriod) return false;
            if (budget < period) return false;
            budget -= period;
            ulong single = 0;
            for (int i = 0; i < Math.Min(length, period); i++)
            {
                OperandSample sample = new(i < period ? terms[0].Read(i) : 0, 0, 0, 0, 0, 0, 0, 0);
                int cell = first(sample);
                if (cell < 0 || cell >= depth || enabled(sample) == 0) return false;
                if (second is not null && (partnerEnabled(sample) == 0 || second(sample) != cell)) continue;
                single |= 1UL << cell;
            }
            cells = single;
            return single != 0;
        }
        int mask = 0, p = 0, q = 0, cost = int.MaxValue;
        // Check both orientations: only the second group needs a table.
        // The two predicates can belong to different groups.
        for (int candidate = 1; candidate < (1 << terms.Count) - 1; candidate++)
        {
            int x = 1, y = 1;
            for (int k = 0; k < terms.Count; k++)
                if ((candidate & (1 << k)) != 0) x = CombinePeriods(x, terms[k].Period);
                else y = CombinePeriods(y, terms[k].Period);
            if (x > MaximumReplayPeriod || y > MaximumReplayPeriod || 2 * x + 3 * y >= cost) continue;
            (mask, p, q, cost) = (candidate, x, y, 2 * x + 3 * y);
        }
        if (mask == 0 || budget < cost) return false;
        budget -= p + 3 * q;
        int Read(int bits, int i, int slot) =>
            slot < terms.Count && (bits & (1 << slot)) != 0 ? terms[slot].Read(i) : 0;
        OperandSample Sample(int bits, int i) => new(
            Read(bits, i, 0), Read(bits, i, 1), Read(bits, i, 2), Read(bits, i, 3),
            Read(bits, i, 4), Read(bits, i, 5), Read(bits, i, 6), Read(bits, i, 7));

        var samples = new OperandSample[q];
        for (int j = 0; j < q; j++)
        {
            if ((j & 255) == 0) token.ThrowIfCancellationRequested();
            samples[j] = Sample(~mask, j);
        }
        Dictionary<OperandSample, int> counts = new();
        void Change(int index, int delta)
        {
            var key = samples[index];
            int count = counts.GetValueOrDefault(key) + delta;
            if (count == 0) counts.Remove(key);
            else counts[key] = count;
        }

        ulong union = 0;
        int gcd = CommonDivisor(p, q), orbit = q / gcd;
        int width = Math.Min(orbit, length / p), extra = width == orbit ? 0 : length % p;
        for (int origin = 0; origin < gcd; origin++)
        {
            token.ThrowIfCancellationRequested();
            counts.Clear();
            int head = origin, tail = origin;
            for (int k = 0; k < width; k++)
            {
                if ((k & 255) == 0) token.ThrowIfCancellationRequested();
                Change(tail, 1);
                tail = (tail + p) % q;
            }
            for (int k = 0; k < orbit; k++)
            {
                if ((k & 255) == 0) token.ThrowIfCancellationRequested();
                // i, i+p, ... must stay inside the finite window. Only
                // the first length%p residues get one additional visit.
                for (int i = head; i < p; i += q)
                {
                    if (i < extra) Change(tail, 1);
                    var left = Sample(mask, i);
                    foreach (var right in counts.Keys)
                    {
                        if (--budget < 0) return false;
                        if ((budget & 255) == 0) token.ThrowIfCancellationRequested();
                        var sample = left.Merge(right);
                        int cell = first(sample);
                        if (cell < 0 || cell >= depth) return false;
                        if (enabled(sample) == 0) continue;
                        if (second is not null)
                        {
                            if (partnerEnabled(sample) == 0 || second(sample) != cell) continue;
                            // Pair queries only need a witness. Both individual
                            // bank ranges were validated before distance analysis.
                            cells = 1UL << cell;
                            return true;
                        }
                        union |= 1UL << cell;
                    }
                    if (i < extra) Change(tail, -1);
                }
                if (width < orbit)
                {
                    Change(head, -1);
                    Change(tail, 1);
                    tail = (tail + p) % q;
                }
                head = (head + p) % q;
            }
        }
        cells = union;
        return true;
    }

    private bool TryGetUnsegmentedFootprint(RamBankAccess access, int depth, out AddressFootprint proof)
    {
        // Preserve the full word, including negative offsets and high-bit masks.
        // Footprint validates all reachable final addresses at the actual depth.
        if (TryReadWordConstant(access.Phase, access.IndexValue, access.Order, out int constant))
        {
            int cell = constant;
            proof = new(0, cell, cell, cell, cell, 0, true);
            return true;
        }
        if (TryGetRing(access, depth, out proof) || TryGetProgression(access, depth, out proof))
            return true;
        if (!TryGetPeriodicExpression(access, depth, out var visits, out int period)) return false;
        proof = new(0, 0, 0, 0, 0, 0, true, ReadCell: visits, SamplePeriod: period);
        return true;
    }

    private bool TryPhiAddress(PhiSource source, RamBankAccess use, int depth,
        ref (int Selects, int Operations, bool AllowComparison) budget, out AddressFootprint proof, uint observed)
    {
        var input = source.Input(use);
        if (source is not PhiSplit split)
            return TryGetFootprintTree(input, depth, ref budget, out proof, observed);
        proof = default;
        if (budget.Selects-- <= 0 || !TryGetAffineCondition(input, out var predicate, budget.AllowComparison) ||
            !TryPhiAddress(split.Yes, use, depth, ref budget, out var yes, observed) ||
            !TryPhiAddress(split.No, use, depth, ref budget, out var no, observed)) return false;
        proof = new(0, 0, 0, 0, 0, 0, true, Select: new(predicate, yes, no));
        return true;
    }

    // Validate the divisor before creating any replay delegate. Even an
    // inactive arm can be sampled while constructing the address proof.
    private bool TryDivision(int phase, int before, string type, string dividend, string divisor,
        out string opcode, out int denominator)
    {
        opcode = type == "s32" ? "SignedDivide" : "UnsignedDivide";
        denominator = 0;
        return type is "s32" or "u32" && WordType(phase, dividend, before) == type &&
            WordType(phase, divisor, before) == type &&
            TryReadWordConstant(phase, divisor, before, out denominator) &&
            denominator != 0 && (type != "s32" || denominator != -1);
    }

    private bool TryWordProgression(RamBankAccess use, out WordProgression input)
    {
        input = default;
        string? type = WordType(use.Phase, use.IndexValue, use.Order);
        if (type == "u32") return TryUnsignedOperand(use, out input);
        if (type != "s32" || !TryResolveProgression(use.Phase, use.IndexValue, use.Order, 256,
                out long first, out long second, out long third, out long tail, out long last)) return false;
        long span = loop.MaximumIterations - (long)PrefixLength - 1;
        if (span > 0 && (last - tail) % span != 0) return false;
        input = new((int)first, (int)second, (int)third, tail, span <= 0 ? 0 : (last - tail) / span);
        return true;
    }

    private bool TryQuotientWindows(RamBankAccess dividend, string division, int denominator, out AddressFootprint proof)
    {
        proof = default;
        int trips = loop.MaximumIterations;
        bool unsigned = division == "UnsignedDivide";
        if (!TryWordProgression(dividend, out var input)) return false;

        int At(int trip) => ApplyAddressOperation(division, (int)input.At(trip), denominator);
        long Numeric(int trip) => unsigned ? (long)unchecked((uint)At(trip)) : At(trip);
        // A large stride may skip many quotient values in one visit.
        long Windows(int start, int end) => start >= end ? 0 :
            Math.Min(end - start, 1 + Math.Abs(Numeric(end - 1) - Numeric(start)));

        // A signed progression crosses zero at most once. The corresponding
        // unsigned word jumps there, so search the two monotone runs separately.
        int cut = trips;
        if (unsigned && trips > PrefixLength && (input.Tail < 0) != (input.At(trips - 1) < 0))
        {
            int lo = PrefixLength + 1, hi = trips - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if ((input.At(mid) < 0) == (input.Tail < 0)) lo = mid + 1;
                else hi = mid;
            }
            cut = lo;
        }
        if (Windows(PrefixLength, cut) + Windows(cut, trips) > MaximumRingPeriod) return false;
        int End(int trip, int horizon)
        {
            if (trip < PrefixLength) return Math.Min(trip + 1, horizon);
            if (trip < cut) horizon = Math.Min(horizon, cut);
            int current = At(trip), lo = trip + 1, hi = horizon;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (At(mid) == current) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }
        proof = new(0, 0, 0, 0, 0, 0, true, ReadCell: At, SamplePeriod: 1, QuotientEnd: End);
        return true;
    }

    private bool TryGetFootprintTree(RamBankAccess access, int depth, ref (int Selects, int Operations, bool AllowComparison) budget,
        out AddressFootprint proof, uint observed = uint.MaxValue)
    {
        if (TryGetUnsegmentedFootprint(access, depth, out proof)) return true;
        if (!hasInductionInputs || !bodyPhases.Contains(access.Phase) || loop.MaximumIterations < 1)
            return false;
        // A parent may discard every varying bit of a nonperiodic word.
        // Use a representative only inside that expression. The final bank
        // index still requires all 32 bits and the usual range check.
        if (observed != uint.MaxValue && WordType(access.Phase, access.IndexValue, access.Order) is not null)
        {
            var bits = KnownBits(access.Phase, access.IndexValue, access.Order);
            if ((observed & ~(bits.Zero | bits.One)) == 0)
            {
                int sample = unchecked((int)bits.One);
                proof = new(0, sample, sample, sample, sample, 0, true);
                return true;
            }
        }
        // An intermediate induction value need not fit the bank. Only its
        // demanded low bits must repeat. Keep raw values for exact prefix replay.
        if (observed != uint.MaxValue && TryWordProgression(access, out var progression))
        {
            int trips = loop.MaximumIterations;
            int step = unchecked((int)progression.Step);
            int width = 32 - System.Numerics.BitOperations.LeadingZeroCount(observed);
            int zeros = System.Numerics.BitOperations.TrailingZeroCount(unchecked((uint)step));
            long period = 1L << Math.Max(0, width - zeros);
            if (period <= MaximumReplayPeriod || trips <= PrefixLength + MaximumReplayPeriod)
            {
                proof = new(0, progression.First, progression.Second, progression.Third, (int)progression.Tail, step, true,
                    SamplePeriod: (int)Math.Min(period, MaximumReplayPeriod));
                return true;
            }
        }
        int phase = access.Phase, before = access.Order;
        string value = access.IndexValue;
        for (int remaining = 32; remaining > 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, value), out var definition))
            {
                if (joins.TryGetValue((phase, value), out var join))
                    return TryPhiAddress(join, access, depth, ref budget, out proof, observed);
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                continue;
            }
            if (definition.Order >= before || definition.TypeIdentity is not ("s32" or "u32") || definition.ScalarOperands.IsDefault)
                return false;
            if (TryNarrowWord(phase, definition, observed, out var low))
            {
                if (budget.Operations-- <= 0 ||
                    !TryGetFootprintTree(access with { Phase = low.Phase, Order = low.Order, IndexValue = low.Input },
                        64, ref budget, out var sourceWord, low.Demand)) return false;
                int narrowWidth = low.Width;
                AddressFootprint size = new(0, narrowWidth, narrowWidth, narrowWidth, narrowWidth, 0, true);
                proof = new(0, 0, 0, 0, 0, 0, true, Operation: new(low.Operation, sourceWord, size));
                return true;
            }
            if (definition is { Opcode: "Convert", ScalarConversion: "Reinterpret", ScalarOperands: [var original] })
            {
                if (WordType(phase, original, definition.Order) != (definition.TypeIdentity == "s32" ? "u32" : "s32"))
                    return false;
                // Restart the leaf proof at the input, including a signed
                // induction variable immediately beneath the conversion.
                if (budget.Operations-- <= 0) return false;
                return TryGetFootprintTree(access with { Phase = phase, Order = definition.Order, IndexValue = original },
                    depth, ref budget, out proof, observed);
            }
            if (definition.Opcode is "Copy" or "UnaryPlus" && definition.ScalarOperands is [var copied])
            {
                if (WordType(phase, copied, definition.Order) != definition.TypeIdentity) return false;
                value = copied;
                before = definition.Order;
                continue;
            }
            if (definition.Opcode is "Negate" or "OnesComplement" &&
                definition.ScalarOperands is [var operand])
            {
                if (budget.Operations-- <= 0) return false;
                if (WordType(phase, operand, definition.Order) != definition.TypeIdentity) return false;
                var source = access with { Phase = phase, Order = definition.Order, IndexValue = operand };
                // Modular negation is 0-x, complement is -1 XOR x. The low
                // bits through the highest requested bit cover every borrow.
                bool negate = definition.Opcode == "Negate";
                uint argumentBits = negate && observed != 0
                    ? uint.MaxValue >> System.Numerics.BitOperations.LeadingZeroCount(observed) : observed;
                if (!TryGetFootprintTree(source, 64, ref budget, out var argument, argumentBits)) return false;
                int literal = negate ? 0 : -1;
                AddressFootprint constant = new(0, literal, literal, literal, literal, 0, true);
                proof = new(0, 0, 0, 0, 0, 0, true,
                    Operation: new(negate ? "Subtract" : "BitwiseXor", constant, argument));
                return true;
            }
            string opcode = definition.Opcode;
            RamBankAccess left, right;
            if (opcode == "Divide" && definition.ScalarOperands is [var dividend, var divisor])
            {
                if (budget.Operations-- <= 0 ||
                    !TryDivision(phase, definition.Order, definition.TypeIdentity, dividend, divisor,
                        out string division, out int denominator)) return false;
                var numerator = access with { Phase = phase, Order = definition.Order, IndexValue = dividend };
                if (TryQuotientWindows(numerator, division, denominator, out proof)) return true;
                uint required = uint.MaxValue;
                if (division == "UnsignedDivide" && System.Numerics.BitOperations.IsPow2(unchecked((uint)denominator)))
                    required = observed << System.Numerics.BitOperations.TrailingZeroCount(unchecked((uint)denominator));
                if (!TryGetFootprintTree(numerator, 64, ref budget, out var operandProof, required)) return false;
                AddressFootprint divisorProof = new(0, denominator, denominator, denominator, denominator, 0, true);
                proof = new(0, 0, 0, 0, 0, 0, true, Operation: new(division, operandProof, divisorProof));
                return true;
            }
            if (opcode is "Add" or "Subtract" or "Multiply" or "BitwiseAnd" or "BitwiseOr" or "BitwiseXor" or
                "ShiftLeft" or "ShiftRight" && definition.ScalarOperands is [var lhs, var rhs])
            {
                bool shift = opcode is "ShiftLeft" or "ShiftRight";
                if (WordType(phase, lhs, definition.Order) != definition.TypeIdentity ||
                    WordType(phase, rhs, definition.Order) != (shift ? "s32" : definition.TypeIdentity)) return false;
                if (opcode == "ShiftRight" && definition.TypeIdentity == "u32") opcode = "LogicalShiftRight";
                left = access with { Phase = phase, Order = definition.Order, IndexValue = lhs };
                right = access with { Phase = phase, Order = definition.Order, IndexValue = rhs };
            }
            else if (opcode == "Select" && budget.Selects-- > 0 &&
                definition.ScalarOperands is [var test, var whenTrue, var whenFalse])
            {
                var input = access with { Phase = phase, Order = definition.Order, IndexValue = test };
                if (WordType(phase, whenTrue, definition.Order) != definition.TypeIdentity ||
                    WordType(phase, whenFalse, definition.Order) != definition.TypeIdentity ||
                    !TryGetAffineCondition(input, out var condition, budget.AllowComparison) ||
                    !TryGetFootprintTree(input with { IndexValue = whenTrue }, depth, ref budget, out var trueArm, observed) ||
                    !TryGetFootprintTree(input with { IndexValue = whenFalse }, depth, ref budget, out var falseArm, observed))
                    return false;
                proof = new(0, 0, 0, 0, 0, 0, true, Select: new(condition, trueArm, falseArm));
                return true;
            }
            else return false;

            if (budget.Operations-- <= 0) return false;
            // Carry, borrow and multiplication can depend on all lower
            // bits. Bitwise operations preserve sparse demands.
            uint demand = observed == 0 ? 0 : uint.MaxValue >> System.Numerics.BitOperations.LeadingZeroCount(observed);
            uint leftBits = observed, rightBits = observed;
            if (opcode is "Add" or "Subtract")
                leftBits = rightBits = demand;
            if (opcode is "Multiply" or "BitwiseAnd" or "BitwiseOr")
                (leftBits, rightBits) = OperandDemands(opcode, left, right, observed);
            if (opcode is "ShiftLeft" or "ShiftRight" or "LogicalShiftRight")
            {
                rightBits = 31;
                if (TryReadConstant(phase, right.IndexValue, right.Order, out long count))
                {
                    int amount = (int)count & 31;
                    leftBits = opcode == "ShiftLeft" ? observed >> amount : observed << amount;
                    // Arithmetic right shift replicates the sign bit.
                    if (opcode == "ShiftRight" &&
                        (observed & ~(uint.MaxValue >> amount)) != 0) leftBits |= 1u << 31;
                }
                else leftBits = ShiftDemand(opcode, right, observed);
            }
            if (!TryGetFootprintTree(left, 64, ref budget, out var a, leftBits) ||
                !TryGetFootprintTree(right, 64, ref budget, out var b, rightBits)) return false;
            proof = new(0, 0, 0, 0, 0, 0, true, Operation: new(opcode, a, b));
            return true;
        }
        return false;
    }

    private bool TryVisitDistance(AddressFootprint from, AddressFootprint to, int trips, bool sameIteration,
        out int? distance)
    {
        distance = null;
        Span<int> latest = stackalloc int[64];
        latest.Fill(-1);
        int nearest = trips;
        int boundary = PrefixLength, skipAt = -1, resumeAt = -1;
        int replayBudget = 8 * MaximumReplayPeriod;
        // A failed sparse proof must leave the existing offset search intact.
        int eventBudget = 4 * MaximumReplayPeriod;
        bool triedOffsets = false;
        for (int trip = 0; trip < trips; trip++)
        {
            if ((trip & 255) == 0 || trip == boundary) token.ThrowIfCancellationRequested();
            if (trip == boundary)
            {
                boundary = Math.Min(from.BlockEnd(trip, trips), to.BlockEnd(trip, trips));
                skipAt = -1;
                int length = boundary - trip;
                int p = from.PeriodAt(trip), q = to.PeriodAt(trip);
                if (length > MaximumRingPeriod && Math.Max(p, q) > MaximumRingPeriod &&
                    (from.Activity.HasValue || to.Activity.HasValue) &&
                    GuardedCost(from, to, trip, 0) < Math.Min(length, Math.Max(p, q)))
                {
                    if (sameIteration)
                    {
                        if (!TryGuardedCells(from, to, 64, trip, 0, length, ref replayBudget, out ulong common))
                            return false;
                        if (common != 0)
                        {
                            distance = 0;
                            return true;
                        }
                        trip = boundary - 1;
                        continue;
                    }
                    if (!triedOffsets)
                    {
                        // Spend at most one direct pass on speculative short
                        // distances. Failure must not discard the general proof.
                        triedOffsets = true;
                        int allowance = Math.Min(trips, replayBudget / 2);
                        if (TryShortGuardedDistance(from, to, trips, nearest, ref allowance, out distance))
                            return true;
                    }
                }
                if (p <= MaximumReplayPeriod && q <= MaximumReplayPeriod)
                {
                    int divisor = CommonDivisor(p, q);
                    long cycle = (long)p / divisor * q;
                    if (p != q && cycle <= MaximumReplayPeriod && length >= cycle)
                    {
                        int exact = ExactWindowDistance(from, to, trip, length, (int)cycle,
                            sameIteration, latest);
                        if (exact == (sameIteration ? 0 : 1))
                        {
                            distance = exact;
                            return true;
                        }
                        nearest = Math.Min(nearest, exact);
                    }
                    bool complete = length >= cycle + (sameIteration ? 0 : divisor);
                    bool reverse = !complete && q > p;
                    int edges = p + q + (complete ? 0 : reverse ? p : q);
                    // WindowDistance stores residue positions directly. For
                    // unequal periods those positions do not equal iteration
                    // distances, so retain the conservative replay path.
                    if (p == q && cycle > MaximumRingPeriod && length > edges)
                    {
                        if (Math.Max(p, q) > MaximumRingPeriod && (replayBudget -= p + q) < 0)
                            return false;
                        // Reversing time and exchanging the two accesses
                        // preserves positive distances. It keeps the rotation
                        // table on the shorter side of an asymmetric pair.
                        int local = complete
                            ? WindowDistance(from, to, trip, p, q, divisor, sameIteration)
                            : reverse
                                ? PartialWindowDistance(to, from, boundary - 1, length, q, p, sameIteration, -1)
                                : PartialWindowDistance(from, to, trip, length, p, q, sameIteration, 1);
                        if (local == (sameIteration ? 0 : 1))
                        {
                            distance = local;
                            return true;
                        }
                        nearest = Math.Min(nearest, local);
                        // The first consumer cycle preserves incoming distances.
                        // The final producer cycle restores every outgoing cell.
                        // Partial windows also need the ungrouped suffix.
                        skipAt = trip + q + (reverse ? p : 0);
                        resumeAt = boundary - p - (complete || reverse ? 0 : q);
                    }
                    else if (cycle <= MaximumRingPeriod && length > 3 * cycle)
                    {
                        skipAt = trip + 2 * (int)cycle;
                        resumeAt = boundary - (int)cycle;
                    }
                }
                else if (length > MaximumReplayPeriod)
                {
                    // Both operands were already checked against the actual
                    // bank depth in Footprint. This pass only compares them.
                    if (TryEventWindow(from, to, trip, length, p, q, sameIteration,
                            latest, ref nearest, ref eventBudget))
                    {
                        if (nearest == (sameIteration ? 0 : 1))
                        {
                            distance = nearest;
                            return true;
                        }
                        trip = boundary - 1;
                        continue;
                    }
                    if (!sameIteration)
                        return TryShortGuardedDistance(from, to, trips, nearest, ref replayBudget, out distance);
                    if (!TryGuardedCells(from, to, 64, trip, 0, length, ref replayBudget, out ulong common))
                        return false;
                    if (common != 0)
                    {
                        distance = 0;
                        return true;
                    }
                    trip = boundary - 1;
                    continue;
                }
                if (Math.Max(p, q) > MaximumRingPeriod)
                {
                    int scan = length - (skipAt < 0 ? 0 : resumeAt - skipAt);
                    if ((replayBudget -= scan) < 0) return false;
                }
            }
            // A carried proof can skip only after the complete event table
            // has transferred latest and nearest across the skipped window.
            if (trip == skipAt)
            {
                if (sameIteration) trip = resumeAt;
                else if (TryReplaySkippedEvents(from, to, trip, resumeAt - trip,
                    latest, ref nearest, ref eventBudget)) trip = resumeAt;
            }
            int producerCell = from.CellAt(trip);
            int consumerCell = to.CellAt(trip);
            if (sameIteration)
            {
                if (producerCell == consumerCell && from.ActiveAt(trip) && to.ActiveAt(trip))
                {
                    distance = 0;
                    return true;
                }
                continue;
            }
            // Read before recording this trip to enforce strictly positive distance.
            int previous = to.ActiveAt(trip) ? latest[consumerCell] : -1;
            if (previous >= 0)
            {
                nearest = Math.Min(nearest, trip - previous);
                if (nearest == 1)
                {
                    distance = nearest;
                    return true;
                }
            }
            if (from.ActiveAt(trip)) latest[producerCell] = trip;
        }
        if (nearest < trips) distance = nearest;
        return true;
    }

    private bool TryReplaySkippedEvents(AddressFootprint from, AddressFootprint to,
        int start, int length, Span<int> carried, ref int nearest, ref int budget)
    {
        if (length <= 0) return true;
        if (WindowEvents(from, start, length, ref budget) is not { } producers ||
            WindowEvents(to, start, length, ref budget) is not { } consumers) return false;
        Span<int> next = stackalloc int[64];
        carried.CopyTo(next);
        int candidate = nearest;
        for (int cell = 0; cell < 64; cell++)
        {
            List<int>? writes = producers[cell], reads = consumers[cell];
            int wi = 0, ri = 0;
            while ((writes is not null && wi < writes.Count) ||
                (reads is not null && ri < reads.Count))
            {
                bool consume = reads is not null && ri < reads.Count &&
                    (writes is null || wi >= writes.Count || reads[ri] <= writes[wi]);
                int offset = consume ? reads![ri++] : writes[wi++];
                if (consume)
                {
                    if (next[cell] >= 0)
                        candidate = Math.Min(candidate, start + offset - next[cell]);
                }
                else next[cell] = start + offset;
            }
        }
        next.CopyTo(carried);
        nearest = candidate;
        return true;
    }

    // A short joint period needs only one cycle. Otherwise enumerate actual
    // active visits, never extrapolating address bits from the guard period.
    private List<int>?[]? WindowEvents(AddressFootprint word, int start, int span, ref int budget)
    {
        int addressPeriod = word.AddressPeriodAt(start);
        int guardPeriod = word.Activity?.Period ?? 1;
        int period = addressPeriod == 0 ? span : CombinePeriods(addressPeriod, guardPeriod);
        if (span <= 0 || budget <= 0) return null;
        if (period is < 1 or > MaximumReplayPeriod || period >= span) period = span;
        if (period > budget) return null;
        budget -= period;
        List<int> phases = new();
        for (int i = 0; i < period; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            if (!word.ActiveAt(start + i)) continue;
            // Charge both the address lookup and the subsequent pair search
            // before allocating any per-cell list for a long window.
            long visits = 1L + (span - 1L - i) / period;
            if (visits > budget / 2) return null;
            budget -= (int)(2 * visits);
            phases.Add(i);
        }
        List<int>?[] events = new List<int>?[64];
        if (phases.Count == 0) return events;
        int work = 0;
        for (long cycle = 0; cycle < span; cycle += period)
            foreach (int phase in phases)
            {
                if (cycle + phase >= span) break;
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                int offset = (int)(cycle + phase);
                int cell = word.CellAt(start + offset);
                if (cell is < 0 or >= 64) return null;
                (events[cell] ??= new()).Add(offset);
            }
        return events;
    }

    private bool TryEventWindow(AddressFootprint from, AddressFootprint to, int start, int length,
        int p, int q, bool sameIteration, Span<int> latest, ref int nearest, ref int budget)
    {
        // At least one period exceeds the replay limit. Its marker is not a
        // real period: store that side over the full finite window.
        int producerSpan = p > MaximumReplayPeriod ? length : p;
        int consumerSpan = q > MaximumReplayPeriod ? length : q;
        if (producerSpan != length && consumerSpan != length) return false;
        if (WindowEvents(from, start, producerSpan, ref budget) is not { } producers ||
            WindowEvents(to, start, consumerSpan, ref budget) is not { } consumers) return false;

        static int Before(List<int> visits, int period, int limit)
        {
            int phase = limit % period;
            int index = visits.BinarySearch(phase);
            if (index < 0) index = ~index;
            int cycle = limit - phase;
            return index > 0 ? cycle + visits[index - 1] : cycle - period + visits[^1];
        }

        // Both event sets are complete. Only now update cross-window state.
        int work = 0;
        for (int cell = 0; cell < 64; cell++)
        {
            var produced = producers[cell];
            var consumed = consumers[cell];
            if (!sameIteration && consumed is not null && latest[cell] >= 0)
                nearest = Math.Min(nearest, start + consumed[0] - latest[cell]);
            if (produced is null) continue;
            if (!sameIteration) latest[cell] = start + Before(produced, producerSpan, length);
            if (consumed is null) continue;

            bool forward = producerSpan == length;
            var full = forward ? produced : consumed;
            var repeated = forward ? consumed : produced;
            int period = forward ? consumerSpan : producerSpan;
            foreach (int at in full)
            {
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                if (sameIteration)
                {
                    if (repeated.BinarySearch(at % period) >= 0) nearest = 0;
                }
                else if (forward)
                {
                    // Strict successor, including the next cycle only if it
                    // still lies in this window. Equal trips are not carried.
                    int phase = at % period;
                    int index = repeated.BinarySearch(phase);
                    index = index < 0 ? ~index : index + 1;
                    long next = at - phase + (index < repeated.Count ? (long)repeated[index] : (long)period + repeated[0]);
                    if (next < length) nearest = Math.Min(nearest, (int)next - at);
                }
                else
                {
                    int previous = Before(repeated, period, at);
                    if (previous >= 0) nearest = Math.Min(nearest, at - previous);
                }
                if (nearest == (sameIteration ? 0 : 1)) return true;
            }
        }
        return true;
    }

    // Revisit the whole horizon at increasing positive offsets. A local
    // witness is sufficient only after every smaller distance has been
    // ruled out, including pairs that cross a guard or prefix boundary.
    private bool TryShortGuardedDistance(AddressFootprint from, AddressFootprint to, int trips,
        int priorWitness, ref int budget, out int? distance)
    {
        distance = null;
        const int searchLimit = 64;
        for (int d = 1; d <= searchLimit && d < priorWitness; d++)
        {
            int horizon = trips - d;
            for (int start = 0; start < horizon;)
            {
                token.ThrowIfCancellationRequested();
                int end = start < PrefixLength ? start + 1 :
                    Math.Min(from.BlockEnd(start, horizon), to.BlockEnd(start + d, trips) - d);
                if (end <= start) return false;
                int length = end - start;
                if (length > MaximumReplayPeriod || start >= PrefixLength &&
                    GuardedCost(from, to, start, d) < length)
                {
                    if (!TryGuardedCells(from, to, 64, start, d, length, ref budget, out ulong common))
                        return false;
                    if (common != 0)
                    {
                        distance = d;
                        return true;
                    }
                }
                else
                {
                    if ((budget -= length) < 0) return false;
                    for (int i = start; i < end; i++)
                    {
                        if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                        if (!from.ActiveAt(i) || !to.ActiveAt(i + d) ||
                            from.CellAt(i) != to.CellAt(i + d)) continue;
                        distance = d;
                        return true;
                    }
                }
                start = end;
            }
        }
        if (priorWitness > searchLimit + 1) return false;
        if (priorWitness < trips) distance = priorWitness;
        return true;
    }

    // Scratch belongs to this synchronous schedule analysis. No cached
    // footprint or predicate captures it. Only the smaller period is stored.
    private ulong[] rotationMasks = [];
    private byte[] rotationCells = [];

    // Group whole producer cycles with room for a full consumer cycle
    // after their last producer. The caller scans the remaining < p+q
    // visits directly. Only the finite set of reachable rotations counts.
    private int PartialWindowDistance(AddressFootprint from, AddressFootprint to, int start,
        int length, int p, int q, bool sameIteration, int direction)
    {
        int blocks = (length - q) / p;
        if (rotationMasks.Length < q)
        {
            int capacity = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)q);
            rotationMasks = new ulong[capacity];
            rotationCells = new byte[capacity];
        }
        Span<ulong> masks = rotationMasks.AsSpan(0, q);
        Span<byte> cellsAt = rotationCells.AsSpan(0, q);
        for (int i = 0; i < q; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            int trip = start + direction * i;
            cellsAt[i] = to.ActiveAt(trip) ? (byte)to.CellAt(trip) : byte.MaxValue;
        }

        // Adding p modulo q partitions consumer phases into gcd(p,q)
        // orbits. At j the active multiset covers j + k*p, 0 <= k < blocks.
        // Slide by one producer period, retaining repeated cells until
        // their last occurrence leaves. In a partial window blocks <= q/gcd.
        int divisor = CommonDivisor(p, q);
        int orbit = q / divisor;
        Span<int> counts = stackalloc int[64];
        int work = 0;
        for (int origin = 0; origin < divisor; origin++)
        {
            counts.Clear();
            ulong active = 0;
            int head = origin, tail = origin;
            for (int k = 0; k < blocks - 1; k++)
            {
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                int cell = cellsAt[tail];
                if (cell != byte.MaxValue && ++counts[cell] == 1) active |= 1UL << cell;
                tail = (tail + p) % q;
            }
            for (int k = 0; k < orbit; k++)
            {
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                int incomingCell = cellsAt[tail];
                if (incomingCell != byte.MaxValue && ++counts[incomingCell] == 1)
                    active |= 1UL << incomingCell;
                masks[head] = active;
                int outgoingCell = cellsAt[head];
                if (outgoingCell != byte.MaxValue && --counts[outgoingCell] == 0)
                    active &= ~(1UL << outgoingCell);
                head = (head + p) % q;
                tail = (tail + p) % q;
            }
        }

        // Every grouped producer has the same cell at phase i. Search
        // the union for its first matching consumer, strictly after i for
        // a carried dependence. A missing match within q cannot recur.
        Span<int> following = stackalloc int[64];
        following.Fill(-1);
        int nearest = int.MaxValue;
        for (int i = p + q - 1; i >= 0; i--)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            ulong cells = masks[i % q];
            if (i < p && from.ActiveAt(start + direction * i))
            {
                int cell = from.CellAt(start + direction * i);
                if (sameIteration)
                {
                    if ((cells & (1UL << cell)) != 0) return 0;
                }
                else if (following[cell] >= 0)
                {
                    nearest = Math.Min(nearest, following[cell] - i);
                    if (nearest == 1) return nearest;
                }
            }
            if (sameIteration) continue;
            while (cells != 0)
            {
                following[System.Numerics.BitOperations.TrailingZeroCount(cells)] = i;
                cells &= cells - 1;
            }
        }
        return nearest;
    }

    private int ExactWindowDistance(AddressFootprint from, AddressFootprint to, int start,
        int length, int cycle, bool sameIteration, Span<int> carried)
    {
        int horizon = Math.Min(length, cycle + Math.Max(from.PeriodAt(start), to.PeriodAt(start)));
        Span<int> latest = stackalloc int[64];
        for (int cell = 0; cell < latest.Length; cell++)
            latest[cell] = carried[cell] >= 0 ? carried[cell] - start : -1;
        int nearest = int.MaxValue;
        for (int i = 0; i < horizon; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            int producer = from.CellAt(start + i);
            int consumer = to.CellAt(start + i);
            if ((uint)producer >= 64 || (uint)consumer >= 64) return int.MaxValue;
            if (sameIteration)
            {
                if (producer == consumer && from.ActiveAt(start + i) && to.ActiveAt(start + i)) return 0;
                continue;
            }
            if (to.ActiveAt(start + i) && latest[consumer] >= 0)
                nearest = Math.Min(nearest, i - latest[consumer]);
            if (from.ActiveAt(start + i)) latest[producer] = i;
        }
        if (!sameIteration)
            for (int cell = 0; cell < latest.Length; cell++)
                carried[cell] = latest[cell] >= 0 ? start + latest[cell] : carried[cell];
        return nearest;
    }

    // Inside a complete common cycle, phases i and j of two active accesses
    // meet at distance d exactly when j - i == d modulo gcd(p, q). For a
    // strictly positive distance the caller supplies one extra gcd of visits
    // so even a producer at the last phase has room for its nearest consumer.
    private int WindowDistance(AddressFootprint from, AddressFootprint to, int start,
        int p, int q, int divisor, bool sameIteration)
    {
        // Visit residue classes in order instead of allocating two masks
        // per residue. Each operand is evaluated for exactly one period.
        Span<int> lastProducer = stackalloc int[64];
        Span<int> firstConsumer = stackalloc int[64];
        lastProducer.Fill(-1);
        firstConsumer.Fill(-1);
        int nearest = int.MaxValue;
        int work = 0;
        for (int residue = 0; residue < divisor; residue++)
        {
            ulong consumers = 0;
            // Read first so a producer in the same class cannot supply
            // a zero distance for a carried dependence.
            for (int i = residue; i < q; i += divisor)
            {
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                if (!to.ActiveAt(start + i)) continue;
                int cell = to.CellAt(start + i);
                if (sameIteration) consumers |= 1UL << cell;
                else
                {
                    if (firstConsumer[cell] < 0) firstConsumer[cell] = residue;
                    if (lastProducer[cell] >= 0)
                        nearest = Math.Min(nearest, residue - lastProducer[cell]);
                    if (nearest == 1) return nearest;
                }
            }
            for (int i = residue; i < p; i += divisor)
            {
                if ((work++ & 255) == 0) token.ThrowIfCancellationRequested();
                if (!from.ActiveAt(start + i)) continue;
                int cell = from.CellAt(start + i);
                if (!sameIteration) lastProducer[cell] = residue;
                else if ((consumers & (1UL << cell)) != 0) return 0;
            }
        }
        // Across the residue boundary the last producer and first consumer
        // give the strongest distance, including one full turn for equality.
        if (!sameIteration)
            for (int cell = 0; cell < lastProducer.Length; cell++)
                if (lastProducer[cell] >= 0 && firstConsumer[cell] >= 0)
                    nearest = Math.Min(nearest, divisor - lastProducer[cell] + firstConsumer[cell]);
        return nearest;
    }

    private bool TryGetRing(RamBankAccess access, int depth, out AddressFootprint ring)
    {
        ring = default;
        if (!hasInductionInputs || !bodyPhases.Contains(access.Phase) || depth is < 1 or > 64 || loop.MaximumIterations < 1) return false;
        int phase = access.Phase;
        int beforeAddress = access.Order;
        string addressValue = access.IndexValue;
        // Walk from the consumer backwards. The already resolved suffix is
        // (Move(value & mask, shift) ^ flip) + offset. OR fixes selected input bits,
        // while XOR toggles only the bits still visible through that suffix.
        int mask = -1, shift = 0, flip = 0, offset = 0, signBits = 0;
        bool hasMask = false;
        int remaining = 32;
        while (remaining-- > 0)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, addressValue), out var definition))
            {
                if (phase == header) break;
                if (!TryFollowTransfer(ref phase, ref addressValue, ref beforeAddress)) return false;
                continue;
            }
            if (definition.Order >= beforeAddress || definition.TypeIdentity != "s32" || definition.ScalarOperands.IsDefault)
                return false;
            if (definition.Opcode is "Copy" or "UnaryPlus" && definition.ScalarOperands is [var copied])
            {
                beforeAddress = definition.Order;
                addressValue = copied;
                continue;
            }
            if (definition.Opcode is "ShiftLeft" or "ShiftRight" && definition.ScalarOperands is [var input, var count])
            {
                if (!TryReadConstant(phase, count, definition.Order, out long countBits)) return false;
                int amount = (int)countBits & 31;
                if (definition.Opcode == "ShiftLeft")
                {
                    // Count masking applies to each operation separately.
                    mask >>>= amount;
                    shift = Math.Min(32, shift + amount);
                }
                else if (amount != 0 && mask != 0)
                {
                    int directBits = (int)(uint.MaxValue >> amount);
                    signBits = RingLayout.Move(mask & ~directBits, shift);
                    mask <<= amount;
                    shift -= amount;
                }
                beforeAddress = definition.Order;
                addressValue = input;
                // Replicated sign bits refer to the sign of this operand.
                // Resolve it directly as affine SSA, without walking through
                // more bitwise operations that could change that sign.
                if (signBits != 0) break;
                continue;
            }
            bool lane = definition.Opcode == "Add" && mask == -1 && flip == 0 && !hasMask;
            if (!lane && definition.Opcode is not ("BitwiseAnd" or "BitwiseOr" or "BitwiseXor")) break;
            if (definition.ScalarOperands is not [var a, var b]) return false;
            bool aConstant = TryReadConstant(phase, a, definition.Order, out long av);
            bool bConstant = TryReadConstant(phase, b, definition.Order, out long bv);
            if (aConstant == bConstant) return false;
            int bits = (int)(aConstant ? av : bv);
            if (lane)
            {
                if (bits < 0 || bits >= depth - offset) return false;
                offset += bits;
            }
            else if (definition.Opcode == "BitwiseAnd")
            {
                mask &= bits;
                hasMask = true;
            }
            else
            {
                flip ^= RingLayout.Move(bits & mask, shift);
                if (definition.Opcode == "BitwiseOr") mask &= ~bits;
            }
            addressValue = aConstant ? b : a;
            beforeAddress = definition.Order;
        }
        int possibleBits = RingLayout.Move(mask, shift) | flip | signBits;
        if (!hasMask || possibleBits < 0 || possibleBits >= depth - offset) return false;
        long initial = loop.Induction?.Start ?? 0, stride = loop.Induction?.Stride ?? 1;
        Int128 last = (Int128)initial + (Int128)Math.Max(0, loop.MaximumIterations - 1) * stride;
        Int128 next = (Int128)initial + (Int128)loop.MaximumIterations * stride;
        if (initial < int.MinValue || initial > int.MaxValue || last < int.MinValue || last > int.MaxValue ||
            next < int.MinValue || next > int.MaxValue || stride < int.MinValue || stride > int.MaxValue) return false;
        if (!TryResolveProgression(phase, addressValue, beforeAddress, 32,
                out long first, out long second, out long third, out long tail, out long end)) return false;
        int trips = loop.MaximumIterations;

        // Apply the original mapping to the exceptional visits before
        // using the affine endpoints to fold bits that are fixed only in the tail.
        var prefix = new RingLayout(mask, shift, flip, offset, 1, SignBits: signBits);
        uint differing = unchecked((uint)(tail ^ end));
        uint varyingBits = differing == 0 ? 0u :
            uint.MaxValue >> System.Numerics.BitOperations.LeadingZeroCount(differing);
        int tailMask = mask & unchecked((int)varyingBits);
        int tailFlip = flip ^ RingLayout.Move((int)tail & mask & ~tailMask, shift);
        if ((tail < 0) == (end < 0))
        {
            if (tail < 0) tailFlip ^= signBits;
            signBits = 0;
        }

        // A masked affine sequence repeats when step * period is zero
        // modulo the power of two covering the highest varying source bit.
        // Keep every lower bit for carries into sparse projections.
        int step = trips > 4 ? unchecked((int)((end - tail) / (trips - 4L))) : 0;
        uint inputBits = unchecked((uint)tailMask);
        if (signBits != 0) inputBits |= 1u << 31;
        int width = 32 - System.Numerics.BitOperations.LeadingZeroCount(inputBits);
        int zeroBits = System.Numerics.BitOperations.TrailingZeroCount(unchecked((uint)step));
        long exactPeriod = 1L << Math.Max(0, width - zeroBits);
        int blockBits = 0;
        int period = (int)Math.Min(exactPeriod, MaximumRingPeriod);
        if (exactPeriod > MaximumRingPeriod && trips > PrefixLength + MaximumRingPeriod)
        {
            // A high-bit projection may have an enormous theoretical period
            // but cross only a few aligned blocks before the loop exits.
            int alignment = System.Numerics.BitOperations.TrailingZeroCount(inputBits);
            long blocks = 1 + Math.Abs((end >> alignment) - (tail >> alignment));
            if (alignment > 0 && blocks <= 64)
            {
                blockBits = alignment;
                period = 0;
            }
            else if (exactPeriod <= MaximumReplayPeriod || trips <= PrefixLength + MaximumReplayPeriod)
                period = (int)Math.Min(exactPeriod, trips - PrefixLength);
            else return false;
        }
        var layout = new RingLayout(tailMask, shift, tailFlip, offset, period, blockBits, signBits);
        ring = new(0, prefix.Map((int)first), prefix.Map((int)second), prefix.Map((int)third),
            (int)tail, step, true, layout);
        return true;
    }

    // A promoted byte/short depends on its original low bits and, for
    // sign extension, on the narrow sign bit whenever high bits are observed.
    private bool TryNarrowWord(int phase, RamPhaseOperation extension, uint observed,
        out (int Phase, int Order, string Input, int Width, uint Demand, string Operation) result)
    {
        result = default;
        if (extension.Opcode != "Convert" || extension.TypeIdentity is not ("s32" or "u32") ||
            extension.ScalarConversion is not ("ZeroExtend" or "SignExtend") ||
            extension.ScalarOperands.IsDefault || extension.ScalarOperands is not [var value]) return false;
        int before = extension.Order;
        // The last narrow type determines the extension. Reinterpretation
        // changes the signedness of the preceding value, keeping all bits.
        string? stored = null;
        string? expected = null;
        for (int remaining = 16; remaining > 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, value), out var node))
            {
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                continue;
            }
            if (node.Order >= before || node.TypeIdentity is not ("s8" or "u8" or "s16" or "u16") ||
                node.ScalarOperands.IsDefault || node.ScalarOperands is not [var input]) return false;
            stored ??= node.TypeIdentity;
            if (expected is not null && node.TypeIdentity != expected) return false;
            expected = node.TypeIdentity;
            if (node.Opcode == "Convert" && node.ScalarConversion == "Reinterpret")
            {
                expected = node.TypeIdentity switch
                {
                    "s8" => "u8", "u8" => "s8",
                    "s16" => "u16", "u16" => "s16",
                    _ => null
                };
                if (expected is null) return false;
                before = node.Order;
                value = input;
                continue;
            }
            if (node.Opcode == "Copy")
            {
                before = node.Order;
                value = input;
                continue;
            }
            bool signed = stored is "s8" or "s16";
            if (node.Opcode != "Convert" || node.ScalarConversion != "Truncate" ||
                signed != (extension.ScalarConversion == "SignExtend") ||
                WordType(phase, input, node.Order) is null) return false;
            int width = stored is "s8" or "u8" ? 8 : 16;
            uint mask = (1u << width) - 1;
            uint demand = observed & mask;
            if (signed && (observed & ~mask) != 0) demand |= 1u << (width - 1);
            result = (phase, node.Order, input, width, demand, signed ? "ExtendSignedLow" : "ExtendUnsignedLow");
            return true;
        }
        return false;
    }

    // Phase transfers have no type field. Follow the actual ordered
    // producer, requiring agreement of every arm at balanced joins.
    private string? WordType(int phase, string value, int before)
    {
        int remaining = 64;
        return Resolve(phase, value, before);

        string? FromEdge(RamPhaseTransfer edge)
        {
            if (definitions.TryGetValue((edge.ProducerPhase, edge.IncomingValueId), out var node)
                ? edge.ProducerOrder != node.Order : edge.ProducerOrder.HasValue) return null;
            return Resolve(edge.ProducerPhase, edge.IncomingValueId, int.MaxValue);
        }

        string? FromJoin(PhiSource source)
        {
            if (--remaining < 0) return null;
            if (source is PhiLeaf leaf) return FromEdge(leaf.Edge);
            if (source is not PhiSplit split) return null;
            string? yes = FromJoin(split.Yes);
            return yes is not null && FromJoin(split.No) == yes ? yes : null;
        }

        string? Resolve(int at, string id, int limit)
        {
            token.ThrowIfCancellationRequested();
            if (--remaining < 0) return null;
            if (definitions.TryGetValue((at, id), out var node))
                return node.Order < limit && node.TypeIdentity is ("s32" or "u32") ? node.TypeIdentity : null;
            if (at == header)
            {
                // The admitted BIR already checks the phi signature. Use its
                // unique initial edge rather than chasing the latch recursively.
                RamPhaseTransfer? initial = null;
                foreach (var edge in headerInputs)
                    if (edge.ArgumentId == id && edge.ProducerPhase == preheader)
                    {
                        if (initial is not null) return null;
                        initial = edge;
                    }
                return initial is null ? null : FromEdge(initial);
            }
            if (incoming.TryGetValue((at, id), out var transfer)) return FromEdge(transfer);
            return joins.TryGetValue((at, id), out var join) ? FromJoin(join) : null;
        }
    }

    // Interpret the raw word only. Signed affine proofs retain their own
    // literal reader and must not infer a signed bound from a UInt32 mask.
    private bool TryReadWordConstant(int phase, string value, int before, out int bits)
    {
        bits = 0;
        int scale = 1, offset = 0;
        for (int remaining = 32; remaining > 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, value), out var node))
            {
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                continue;
            }
            if (node.Order >= before || node.TypeIdentity is not ("s32" or "u32") ||
                node.ScalarOperands.IsDefault) return false;
            if (node.Opcode == "Constant" && node.ScalarOperands.IsEmpty &&
                node.ScalarConstantBits is { } literal && literal >= 0 && literal <= uint.MaxValue)
            {
                bits = unchecked(scale * (int)(uint)literal + offset);
                return true;
            }
            if (node.ScalarOperands is not [var input]) return false;
            if (node.Opcode == "Convert" && node.ScalarConversion == "Reinterpret")
            {
                if (WordType(phase, input, node.Order) != (node.TypeIdentity == "s32" ? "u32" : "s32")) return false;
            }
            else
            {
                if (node.Opcode is not ("Copy" or "UnaryPlus" or "Negate" or "OnesComplement") ||
                    WordType(phase, input, node.Order) != node.TypeIdentity) return false;
                if (node.Opcode == "OnesComplement") offset = unchecked(offset - scale);
                if (node.Opcode is "Negate" or "OnesComplement") scale = -scale;
            }
            before = node.Order;
            value = input;
        }
        return false;
    }

    private bool TryReadConstant(int phase, string value, int before, out long constant)
    {
        constant = 0;
        bool negate = false;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, value), out var definition))
            {
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                continue;
            }
            if (definition.Order >= before || definition.TypeIdentity != "s32") return false;
            if (definition.Opcode is "Copy" or "UnaryPlus" or "Negate" && !definition.ScalarOperands.IsDefault &&
                definition.ScalarOperands is [var operand])
            {
                if (definition.Opcode == "Negate") negate = !negate;
                value = operand;
                before = definition.Order;
                continue;
            }
            if (definition.Opcode != "Constant" || definition.ScalarConstantBits is not { } bits ||
                bits < 0 || bits > uint.MaxValue) return false;
            int signed = unchecked((int)(uint)bits);
            // Negate is a wrapping scalar opcode. Fold literal chains exactly;
            // dynamic affine operations are separately checked for nonwrapping.
            constant = negate ? unchecked(-signed) : signed;
            return true;
        }
    }

    private bool TryFollowTransfer(ref int phase, ref string value, ref int before)
    {
        if (!incoming.TryGetValue((phase, value), out var transfer)) return false;
        if (definitions.TryGetValue((transfer.ProducerPhase, transfer.IncomingValueId), out var producer)
            ? transfer.ProducerOrder != producer.Order
            : transfer.ProducerOrder.HasValue) return false;
        phase = transfer.ProducerPhase;
        value = transfer.IncomingValueId;
        before = int.MaxValue;
        return true;
    }
}
