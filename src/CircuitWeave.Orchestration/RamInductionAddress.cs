using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

/// <summary>Reconstructs a bounded signed offset from checked phase-local SSA.</summary>
internal sealed class RamInductionAddress
{
    private readonly RamLoopBound loop;
    private readonly int header;
    private readonly bool hasInductionInputs;
    private readonly int preheader;
    private readonly int latch;
    private readonly ImmutableArray<RamPhaseTransfer> headerInputs;
    private readonly Dictionary<int, int> predecessors = new();
    private readonly Dictionary<(int Phase, string Value), RamPhaseOperation> definitions = new();
    private readonly Dictionary<(int Phase, string Value), RamPhaseTransfer> incoming = new();
    private readonly record struct AddressFootprint(ulong Cells, ulong TailCells, int First, int Second, int Tail, int Step, bool Known,
        int RingMask = -1, int RingStart = 0, int RingStep = 0, int RingPeriod = 0)
    {
        // The caller has checked membership in TailCells and a nonzero step.
        internal int TailTrip(int cell) => 2 + (cell - Tail) / Step;
    }
    private readonly Dictionary<(int Phase, int Order, int Depth), AddressFootprint> footprints = new();
    private readonly CancellationToken token;

    internal RamInductionAddress(RamLoopBound loop, ImmutableArray<RamPhaseOperation> operations,
        ImmutableArray<RamPhaseTransfer> transfers, CancellationToken token)
    {
        this.loop = loop;
        this.token = token;
        var phases = loop.Phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
        header = phases[loop.Header].Phase;
        preheader = phases[loop.Preheader].Phase;
        latch = phases[loop.Latch].Phase;
        var controlInputs = loop.Phases.SelectMany(phase => new[] { phase.TrueTarget, phase.FalseTarget }
            .OfType<string>().Distinct().Select(target => (Target: target, phase.Phase))).ToLookup(edge => edge.Target);
        var current = phases[loop.Header];
        while (current.Block != loop.Latch && current.TrueTarget is { } next)
        {
            token.ThrowIfCancellationRequested();
            var targets = controlInputs[next];
            if (targets.Count() != 1 || targets.Single().Phase != current.Phase) break;
            var successor = phases[next];
            if (!predecessors.TryAdd(successor.Phase, current.Phase)) break;
            current = successor;
        }
        foreach (RamPhaseOperation operation in operations)
        {
            token.ThrowIfCancellationRequested();
            if ((operation.Phase == header || operation.Phase == preheader || predecessors.ContainsKey(operation.Phase)) &&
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
        headerInputs = transfers.Where(transfer => transfer.ConsumerPhase == header).ToImmutableArray();
        bool HasInductionInput(int producer, string value) =>
            definitions.TryGetValue((producer, value), out var definition) && definition.TypeIdentity == "s32" &&
            transfers.Any(transfer => transfer.ProducerPhase == producer && transfer.ConsumerPhase == header &&
                transfer.ArgumentId == loop.InductionPhi && transfer.IncomingValueId == value &&
                transfer.ProducerOrder == definition.Order);
        hasInductionInputs = HasInductionInput(preheader, loop.InitialValue) &&
            HasInductionInput(latch, loop.Increment);
    }

    private bool TryGetProgression(RamBankAccess access, int depth, out int firstCell, out int secondCell, out int tailCell, out int cellStep)
    {
        firstCell = secondCell = tailCell = cellStep = 0;
        int phase = access.Phase;
        // The header can execute when the loop test fails, so the body trip
        // envelope cannot justify a memory access made by the header itself.
        if (!hasInductionInputs || !predecessors.ContainsKey(phase)) return false;
        int trips = loop.MaximumIterations;
        if (trips < 1) return false;
        var memo = new Dictionary<(int Phase, string Value, int Before), (long First, long Second, long Tail, long Last)>();
        int remaining = 256;
        if (!TryResolve(phase, access.IndexValue, access.Order, 0, out long first, out long second, out long tail, out long last)) return false;
        if (first < 0 || first >= depth || second < 0 || second >= depth || tail < 0 || tail >= depth || last < 0 || last >= depth) return false;
        firstCell = (int)first;
        secondCell = (int)second;
        tailCell = (int)tail;
        cellStep = trips <= 3 ? 0 : (int)((last - tail) / (trips - 3));
        return true;

        bool TryResolve(int at, string value, int before, int depthLevel, out long start, out long second, out long third, out long end)
        {
            token.ThrowIfCancellationRequested();
            start = second = third = end = 0;
            var key = (at, value, before);
            if (memo.TryGetValue(key, out var cached))
            {
                (start, second, third, end) = cached;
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
                }
                else if (!TryGetPhiProgression(value, new(StringComparer.Ordinal), out start, out second, out third, out step)) return false;
                end = trips > 2 ? third + (trips - 3L) * step : trips == 2 ? second : start;
            }
            else if (TryReadConstant(at, value, before, out long constant)) start = second = third = end = constant;
            else if (definitions.TryGetValue((at, value), out var definition))
            {
                if (definition.Order >= before || definition.TypeIdentity != "s32" ||
                    definition.ScalarOperands.IsDefault) return false;
                var operands = definition.ScalarOperands;
                if (definition.Opcode is "Copy" or "UnaryPlus" && operands.Length == 1)
                {
                    if (!TryResolve(at, operands[0], definition.Order, depthLevel + 1, out start, out second, out third, out end)) return false;
                }
                else
                {
                    if (operands.Length != 2 || definition.Opcode is not ("Add" or "Subtract" or "Multiply")) return false;
                    if (definition.Opcode == "Multiply" &&
                        !TryReadConstant(at, operands[0], definition.Order, out _) &&
                        !TryReadConstant(at, operands[1], definition.Order, out _)) return false;
                    if (!TryResolve(at, operands[0], definition.Order, depthLevel + 1, out long a, out long a2, out long a3, out long b) ||
                        !TryResolve(at, operands[1], definition.Order, depthLevel + 1, out long c, out long c2, out long c3, out long d)) return false;
                    (start, second, third, end) = definition.Opcode switch
                    {
                        "Add" => (a + c, a2 + c2, a3 + c3, b + d),
                        "Subtract" => (a - c, a2 - c2, a3 - c3, b - d),
                        _ => (a * c, a2 * c2, a3 * c3, b * d)
                    };
                }
            }
            else
            {
                if (!TryFollowTransfer(ref at, ref value, ref before) ||
                    !TryResolve(at, value, before, depthLevel + 1, out start, out second, out third, out end)) return false;
            }
            // Every intermediate must remain signed Int32 over the full affine envelope.
            if (start < int.MinValue || start > int.MaxValue || second < int.MinValue || second > int.MaxValue || third < int.MinValue || third > int.MaxValue || end < int.MinValue || end > int.MaxValue) return false;
            memo[key] = (start, second, third, end);
            return true;
        }
    }

    private bool TryGetPhiProgression(string phi, HashSet<string> chain,
        out long first, out long second, out long tail, out long step)
    {
        first = second = tail = step = 0;
        // Each branch carries its own active path for cycle and depth checks.
        if (phi == loop.InductionPhi || chain.Count >= 8 || !chain.Add(phi)) return false;
        RamPhaseTransfer[] inputs = headerInputs.Where(transfer => transfer.ArgumentId == phi).ToArray();
        if (inputs.Length != 2 || inputs[0].ArgumentOrdinal is not >= 0 ||
            inputs[0].ArgumentOrdinal != inputs[1].ArgumentOrdinal ||
            headerInputs.Any(transfer => transfer.ArgumentOrdinal == inputs[0].ArgumentOrdinal &&
                transfer.ArgumentId != phi))
            return false;
        bool initialFirst = inputs[0].ProducerPhase == preheader;
        RamPhaseTransfer initial = initialFirst ? inputs[0] : inputs[1];
        RamPhaseTransfer update = initialFirst ? inputs[1] : inputs[0];
        if (initial.ProducerPhase != preheader || update.ProducerPhase != latch ||
            !definitions.TryGetValue((preheader, initial.IncomingValueId), out var initialDefinition) ||
            initial.ProducerOrder != initialDefinition.Order || initialDefinition.TypeIdentity != "s32" ||
            !TryReadConstant(preheader, initial.IncomingValueId, int.MaxValue, out long start)) return false;

        int trips = loop.MaximumIterations;
        bool hasRecurrence = definitions.TryGetValue((latch, update.IncomingValueId), out var recurrence);
        if (hasRecurrence ? update.ProducerOrder != recurrence!.Order : update.ProducerOrder.HasValue) return false;
        if (TryResolveHeaderPhi(update.IncomingValueId, int.MaxValue, out string? copiedPhi))
            return copiedPhi != phi && TryDependent([copiedPhi!], [new(Dependency: 0)], out first, out second, out tail, out step);
        if (!hasRecurrence || recurrence!.TypeIdentity != "s32" || recurrence.ScalarOperands.IsDefault ||
            recurrence.ScalarOperands.Length != 2 || recurrence.Opcode is not ("Add" or "Subtract" or "Multiply")) return false;

        string left = recurrence.ScalarOperands[0];
        string right = recurrence.ScalarOperands[1];
        long stride;
        if ((recurrence.Opcode is "Add" or "Subtract") && ResolvesToHeaderPhi(left, recurrence.Order) &&
            TryReadConstant(latch, right, recurrence.Order, out long rightConstant))
            stride = recurrence.Opcode == "Add" ? rightConstant : -rightConstant;
        else if (recurrence.Opcode == "Add" && ResolvesToHeaderPhi(right, recurrence.Order) &&
                 TryReadConstant(latch, left, recurrence.Order, out long leftConstant))
            stride = leftConstant;
        else if (TryResolveDependentTransform(update.IncomingValueId, out var sources, out var stages))
            return TryDependent(sources, stages, out first, out second, out tail, out step);
        else return false;

        long last = start + (trips - 1L) * stride;
        // The last executed latch still computes the value for the next header.
        long next = start + (long)trips * stride;
        if (start < int.MinValue || start > int.MaxValue || last < int.MinValue ||
            last > int.MaxValue || next < int.MinValue || next > int.MaxValue) return false;
        first = start;
        second = trips > 1 ? start + stride : start;
        tail = trips > 2 ? start + 2 * stride : second;
        step = stride;
        return true;

        bool TryDependent(IReadOnlyList<string> sources, IReadOnlyList<TransformStep> stages,
            out long resultFirst, out long resultSecond, out long resultTail, out long resultStep)
        {
            resultFirst = resultSecond = resultTail = resultStep = 0;
            Span<long> firstInputs = stackalloc long[2];
            Span<long> secondInputs = stackalloc long[2];
            Span<long> penultimateInputs = stackalloc long[2];
            Span<long> lastInputs = stackalloc long[2];
            Span<long> slopes = stackalloc long[2];
            for (int slot = 0; slot < sources.Count; slot++)
            {
                string sourcePhi = sources[slot];
                long sourceFirst, sourceSecond, sourceTail, sourceStep;
                if (sourcePhi == loop.InductionPhi)
                {
                    if (!hasInductionInputs) return false;
                    sourceFirst = loop.Induction?.Start ?? 0;
                    sourceStep = loop.Induction?.Stride ?? 1;
                    sourceSecond = trips > 1 ? sourceFirst + sourceStep : sourceFirst;
                    sourceTail = trips > 2 ? sourceSecond + sourceStep : sourceSecond;
                }
                else if (!TryGetPhiProgression(sourcePhi, new HashSet<string>(chain, StringComparer.Ordinal),
                             out sourceFirst, out sourceSecond, out sourceTail, out sourceStep) ||
                         (trips > 2 && sourceTail != sourceSecond + sourceStep)) return false;
                // This equality extends the proved affine tail back to trip 1.
                // Trip 0 is checked separately, since it can be exceptional.
                long sourceLast = trips > 2 ? sourceTail + (trips - 3L) * sourceStep :
                    trips == 2 ? sourceSecond : sourceFirst;
                firstInputs[slot] = sourceFirst;
                secondInputs[slot] = sourceSecond;
                penultimateInputs[slot] = trips > 2 ? sourceLast - sourceStep : sourceFirst;
                lastInputs[slot] = sourceLast;
                slopes[slot] = sourceStep;
            }
            if (!TryEvaluateTransform(stages, firstInputs, false, out long firstUpdate) ||
                !TryEvaluateTransform(stages, secondInputs, false, out long secondUpdate) ||
                !TryEvaluateTransform(stages, penultimateInputs, false, out _) ||
                !TryEvaluateTransform(stages, lastInputs, false, out _) ||
                !TryEvaluateTransform(stages, slopes, true, out resultStep)) return false;
            resultFirst = start;
            resultSecond = trips > 1 ? firstUpdate : start;
            resultTail = trips > 2 ? secondUpdate : resultSecond;
            return true;
        }

        bool TryResolveDependentTransform(string resultValue, out List<string> sources, out List<TransformStep> stages)
        {
            List<string> dependencies = [];
            List<TransformStep> ordered = [];
            int remainingStages = 8, remainingDefinitions = 32;
            bool valid = Read(resultValue, int.MaxValue) && dependencies.Count > 0;
            sources = dependencies;
            stages = ordered;
            return valid;

            bool Read(string value, int before)
            {
                token.ThrowIfCancellationRequested();
                if (TryReadConstant(latch, value, before, out long literal))
                {
                    ordered.Add(new(Constant: (int)literal));
                    return true;
                }
                if (TryResolveHeaderPhi(value, before, out string? resolved))
                {
                    if (resolved is null || resolved == phi) return false;
                    int slot = dependencies.IndexOf(resolved);
                    if (slot < 0)
                    {
                        if (dependencies.Count == 2) return false;
                        slot = dependencies.Count;
                        dependencies.Add(resolved);
                    }
                    ordered.Add(new(Dependency: slot));
                    return true;
                }
                if (--remainingDefinitions < 0 || !definitions.TryGetValue((latch, value), out var node) ||
                    node.Order >= before || node.TypeIdentity != "s32" || node.ScalarOperands.IsDefault) return false;
                if (node.Opcode is "Copy" or "UnaryPlus" && node.ScalarOperands is [var copied])
                    return Read(copied, node.Order);
                if (--remainingStages < 0 || node.Opcode is not ("Add" or "Subtract" or "Multiply") ||
                    node.ScalarOperands is not [var a, var b]) return false;
                bool aConstant = TryReadConstant(latch, a, node.Order, out long aValue);
                bool bConstant = TryReadConstant(latch, b, node.Order, out long bValue);
                if (node.Opcode == "Multiply" && (aConstant == bConstant || (aConstant ? aValue : bValue) == 0))
                    return false;
                if (aConstant && node.Opcode is ("Add" or "Multiply")) (a, b) = (b, a);
                if (!Read(a, node.Order) || !Read(b, node.Order)) return false;
                ordered.Add(new(node.Opcode));
                return true;
            }
        }

        bool TryResolveHeaderPhi(string operand, int producerOrder, out string? target)
        {
            target = null;
            int phase = latch;
            string value = operand;
            int before = producerOrder;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (phase == header && !definitions.ContainsKey((header, value)))
                {
                    if (!headerInputs.Any(transfer => transfer.ArgumentId == value)) return false;
                    target = value;
                    return true;
                }
                if (definitions.TryGetValue((phase, value), out var definition))
                {
                    if (definition.Order >= before || definition.TypeIdentity != "s32" ||
                        definition.ScalarOperands.IsDefault || definition.ScalarOperands.Length != 1 ||
                        definition.Opcode is not ("Copy" or "UnaryPlus")) return false;
                    before = definition.Order;
                    value = definition.ScalarOperands[0];
                    continue;
                }
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
            }
        }

        bool ResolvesToHeaderPhi(string operand, int producerOrder, string? target = null)
        {
            target ??= phi;
            return TryResolveHeaderPhi(operand, producerOrder, out string? resolved) && resolved == target;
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

    internal bool MayOverlapInPhase(RamBankAccess left, RamBankAccess right, int depth)
    {
        token.ThrowIfCancellationRequested();
        if (left.Phase != right.Phase || depth is < 1 or > 64) return true;
        var a = Footprint(left, depth);
        var b = Footprint(right, depth);
        if ((a.Cells & b.Cells) == 0) return false;
        if (!a.Known || !b.Known) return true;
        int trips = loop.MaximumIterations;
        if (a.RingPeriod > 0 || b.RingPeriod > 0)
            return RingDistance(a, b, trips, sameIteration: true).HasValue;
        if (a.First == b.First || (trips > 1 && a.Second == b.Second)) return true;
        if (trips <= 2) return false;
        int delta = a.Step - b.Step, difference = b.Tail - a.Tail;
        if (delta == 0) return difference == 0;
        int trip = difference / delta;
        return difference % delta == 0 && trip >= 0 && trip < loop.MaximumIterations - 2;
    }

    // At fixed positive II, the smallest feasible distance supplies the
    // strongest separation constraint for this pair of operations.
    internal int? MinimumPositiveDistance(RamBankAccess producer, RamBankAccess consumer, int depth)
    {
        int trips = loop.MaximumIterations;
        if (trips <= 1 || depth is < 1 or > 64 ||
            !predecessors.ContainsKey(producer.Phase) || !predecessors.ContainsKey(consumer.Phase))
            return null;

        var from = Footprint(producer, depth);
        var to = Footprint(consumer, depth);
        ulong common = from.Cells & to.Cells;
        if (!from.Known || !to.Known || common == 0) return null;
        if (from.RingPeriod > 0 || to.RingPeriod > 0)
            return RingDistance(from, to, trips, sameIteration: false);
        int nearest = trips;
        // The only prefix-to-prefix dependence is from trip 0 to trip 1.
        // Every tail trip follows both prefix trips.
        while (common != 0)
        {
            int cell = System.Numerics.BitOperations.TrailingZeroCount(common);
            common &= common - 1;
            ulong bit = 1UL << cell;
            if (from.First == cell && to.Second == cell) return 1;
            if ((to.TailCells & bit) == 0) continue;
            int destinationTail = to.Step == 0 ? 2 : to.TailTrip(cell);
            if (from.First == cell) nearest = Math.Min(nearest, destinationTail);
            if (from.Second == cell) nearest = Math.Min(nearest, destinationTail - 1);
            if ((from.TailCells & bit) != 0)
            {
                int tailOrigin = from.Step == 0 ? 2 : from.TailTrip(cell);
                if (to.Step == 0 && tailOrigin < trips - 1 || from.Step == 0 && destinationTail > 2)
                    return 1;
                if (destinationTail > tailOrigin) nearest = Math.Min(nearest, destinationTail - tailOrigin);
            }
            if (nearest == 1) return 1;
        }
        return nearest < trips ? nearest : null;
    }

    private AddressFootprint Footprint(RamBankAccess access, int depth)
    {
        var key = (access.Phase, access.Order, depth);
        if (footprints.TryGetValue(key, out var proof)) return proof;
        if (TryReadConstant(access.Phase, access.IndexValue, access.Order, out long constant) &&
            constant >= 0 && constant < depth)
        {
            ulong cell = 1UL << (int)constant;
            proof = new(cell, loop.MaximumIterations > 2 ? cell : 0, (int)constant, (int)constant, (int)constant, 0, true);
        }
        else if (TryGetRing(access, depth, out int ringMask, out int ringStart, out int ringStep, out int ringPeriod, out ulong ringCells))
        {
            int ringFirst = RingCell(ringMask, ringStart, ringStep, 0);
            int ringSecond = loop.MaximumIterations > 1 ? RingCell(ringMask, ringStart, ringStep, 1) : ringFirst;
            int ringTail = loop.MaximumIterations > 2 ? RingCell(ringMask, ringStart, ringStep, 2) : ringSecond;
            proof = new(ringCells, ringCells, ringFirst, ringSecond, ringTail, 0, true, ringMask, ringStart, ringStep, ringPeriod);
        }
        else if (TryGetProgression(access, depth, out int first, out int second, out int tail, out int step))
        {
            ulong tailCells = 0;
            if (loop.MaximumIterations > 2)
            {
                if (step == 0) tailCells = 1UL << tail;
                else for (int cell = 0; cell < depth; cell++)
                {
                    int delta = cell - tail;
                    if (delta % step == 0 && delta / step >= 0 && delta / step < loop.MaximumIterations - 2)
                        tailCells |= 1UL << cell;
                }
            }
            proof = new(tailCells | (1UL << first) | (loop.MaximumIterations > 1 ? 1UL << second : 0), tailCells, first, second, tail, step, true);
        }
        else proof = new(ulong.MaxValue, 0, 0, 0, 0, 0, false);
        footprints.Add(key, proof);
        return proof;
    }

    private static int? RingDistance(AddressFootprint from, AddressFootprint to, int trips, bool sameIteration)
    {
        int minimumDistance = sameIteration ? 0 : 1;
        if (from.RingPeriod > 0 && to.RingPeriod > 0)
        {
            // Both periods are powers of two, so the larger is their joint period.
            int period = Math.Max(from.RingPeriod, to.RingPeriod);
            int maximumDistance = sameIteration ? 0 : Math.Min(period, trips - 1);
            for (int distance = minimumDistance; distance <= maximumDistance; distance++)
            for (int trip = 0; trip < Math.Min(trips - distance, period); trip++)
                if (RingCell(from, trip) == RingCell(to, trip + distance)) return distance;
            return null;
        }

        bool ringFirst = from.RingPeriod > 0;
        var ring = ringFirst ? from : to;
        var affine = ringFirst ? to : from;
        int nearest = trips;
        for (int residue = 0; residue < Math.Min(trips, ring.RingPeriod); residue++)
        {
            int cell = RingCell(ring, residue);
            if (affine.First == cell) ConsiderSingleVisit(0);
            if (trips > 1 && affine.Second == cell) ConsiderSingleVisit(1);
            if ((affine.TailCells & (1UL << cell)) != 0)
            {
                if (affine.Step != 0) ConsiderSingleVisit(affine.TailTrip(cell));
                else if (ringFirst && residue < trips - minimumDistance)
                {
                    if (NextRingVisit(2 - minimumDistance) < trips - minimumDistance)
                        nearest = minimumDistance;
                    else
                        nearest = Math.Min(nearest, 2 - residue);
                }
                else if (!ringFirst && NextRingVisit(2 + minimumDistance) < trips)
                    nearest = minimumDistance;
            }
            if (nearest == minimumDistance) return nearest;

            void ConsiderSingleVisit(int trip)
            {
                if (ringFirst)
                {
                    int last = trip - minimumDistance;
                    if (last >= residue)
                    {
                        int distance = minimumDistance + ((last - residue) & (ring.RingPeriod - 1));
                        nearest = Math.Min(nearest, distance);
                    }
                }
                else
                {
                    long next = NextRingVisit((long)trip + minimumDistance);
                    if (next < trips) nearest = Math.Min(nearest, (int)next - trip);
                }
            }

            long NextRingVisit(long earliest) => earliest <= residue
                ? residue : earliest + ((residue - earliest) & (ring.RingPeriod - 1));
        }
        return !sameIteration && nearest < trips ? nearest : null;
    }

    private static int RingCell(AddressFootprint value, int trip) => RingCell(value.RingMask, value.RingStart, value.RingStep, trip);
    private static int RingCell(int mask, int start, int step, int trip) => unchecked(start + step * trip) & mask;

    private bool TryGetRing(RamBankAccess access, int depth, out int mask, out int start, out int step,
        out int period, out ulong cells)
    {
        mask = start = step = period = 0; cells = 0;
        if (!hasInductionInputs || !predecessors.ContainsKey(access.Phase) || depth is < 1 or > 64 || loop.MaximumIterations < 1) return false;
        int phase = access.Phase;
        int beforeAddress = access.Order;
        string addressValue = access.IndexValue;
        RamPhaseOperation operation;
        int remaining = 32;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (--remaining < 0) return false;
            if (!definitions.TryGetValue((phase, addressValue), out var definition))
            {
                if (!TryFollowTransfer(ref phase, ref addressValue, ref beforeAddress)) return false;
                continue;
            }
            if (definition.Order >= beforeAddress || definition.TypeIdentity != "s32") return false;
            if (definition.Opcode == "BitwiseAnd")
            {
                operation = definition;
                break;
            }
            if (definition.Opcode is not ("Copy" or "UnaryPlus") ||
                definition.ScalarOperands is not [var copied]) return false;
            beforeAddress = definition.Order;
            addressValue = copied;
        }
        if (operation.ScalarOperands is not [var a, var b]) return false;
        bool aConstant = TryReadConstant(phase, a, operation.Order, out long av);
        bool bConstant = TryReadConstant(phase, b, operation.Order, out long bv);
        if (aConstant == bConstant) return false;
        long rawMask = aConstant ? av : bv;
        string source = aConstant ? b : a;
        if (rawMask < 0 || rawMask > 63 || ((rawMask + 1) & rawMask) != 0 || rawMask + 1 > depth) return false;
        if (!IsPrimaryInduction(phase, source, operation.Order)) return false;
        long initial = loop.Induction?.Start ?? 0, stride = loop.Induction?.Stride ?? 1;
        Int128 last = (Int128)initial + (Int128)Math.Max(0, loop.MaximumIterations - 1) * stride;
        Int128 next = (Int128)initial + (Int128)loop.MaximumIterations * stride;
        if (initial < int.MinValue || initial > int.MaxValue || last < int.MinValue || last > int.MaxValue ||
            next < int.MinValue || next > int.MaxValue || stride < int.MinValue || stride > int.MaxValue) return false;
        mask = (int)rawMask; start = (int)initial; step = (int)stride;
        int stepMod = step & mask;
        period = stepMod == 0 ? 1 : (mask + 1) / (stepMod & -stepMod);
        for (int trip = 0; trip < Math.Min(loop.MaximumIterations, period); trip++) cells |= 1UL << RingCell(mask, start, step, trip);
        return true;
    }

    private bool IsPrimaryInduction(int phase, string value, int before)
    {
        int remaining = 32;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (phase == header && value == loop.InductionPhi && !definitions.ContainsKey((header, value))) return true;
            if (--remaining < 0) return false;
            if (definitions.TryGetValue((phase, value), out var definition))
            {
                if (definition.Order >= before || definition.TypeIdentity != "s32" ||
                    definition.ScalarOperands is not [var operand] || definition.Opcode is not ("Copy" or "UnaryPlus")) return false;
                before = definition.Order;
                value = operand;
                continue;
            }
            if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
        }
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
