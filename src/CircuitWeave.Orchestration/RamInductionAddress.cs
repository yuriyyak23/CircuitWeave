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
    private readonly record struct AddressFootprint(ulong Cells, ulong TailCells, int First, int Second, int Tail, int Step, bool Known)
    {
        // The caller has already checked membership in Cells.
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
        // Each update has at most one source phi. The chain is never backtracked.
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

        bool hasRecurrence = definitions.TryGetValue((latch, update.IncomingValueId), out var recurrence);
        if (hasRecurrence ? update.ProducerOrder != recurrence!.Order : update.ProducerOrder.HasValue) return false;
        if (TryResolveHeaderPhi(update.IncomingValueId, int.MaxValue, out string? copiedPhi))
            return copiedPhi != phi && TryDependent(copiedPhi!, 1, 0, out first, out second, out tail, out step);
        if (!hasRecurrence || recurrence!.TypeIdentity != "s32" || recurrence.ScalarOperands.IsDefault ||
            recurrence.ScalarOperands.Length != 2 || recurrence.Opcode is not ("Add" or "Subtract")) return false;

        string left = recurrence.ScalarOperands[0];
        string right = recurrence.ScalarOperands[1];
        long stride;
        if (ResolvesToHeaderPhi(left, recurrence.Order) &&
            TryReadConstant(latch, right, recurrence.Order, out long rightConstant))
            stride = recurrence.Opcode == "Add" ? rightConstant : -rightConstant;
        else if (recurrence.Opcode == "Add" && ResolvesToHeaderPhi(right, recurrence.Order) &&
                 TryReadConstant(latch, left, recurrence.Order, out long leftConstant))
            stride = leftConstant;
        else if (TryResolveDependentTransform(left, right, recurrence, out string? source, out long scale, out long offset))
            return TryDependent(source!, scale, offset, out first, out second, out tail, out step);
        else return false;

        int trips = loop.MaximumIterations;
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

        bool TryDependent(string sourcePhi, long scale, long offset, out long resultFirst, out long resultSecond, out long resultTail, out long resultStep)
        {
            resultFirst = resultSecond = resultTail = resultStep = 0;
            long sourceFirst, sourceSecond, sourceTail, sourceStep;
            if (sourcePhi == loop.InductionPhi)
            {
                if (!hasInductionInputs) return false;
                sourceFirst = loop.Induction?.Start ?? 0;
                sourceStep = loop.Induction?.Stride ?? 1;
                sourceSecond = loop.MaximumIterations > 1 ? sourceFirst + sourceStep : sourceFirst;
                sourceTail = loop.MaximumIterations > 2 ? sourceFirst + 2 * sourceStep : sourceSecond;
            }
            else if (!TryGetPhiProgression(sourcePhi, chain, out sourceFirst, out sourceSecond, out sourceTail, out sourceStep) ||
                     (loop.MaximumIterations > 2 && sourceTail != sourceSecond + sourceStep)) return false;
            // A transfer computes this phi's next value from the source phi's current value.
            long firstUpdate = scale * sourceFirst + offset;
            long secondUpdate = scale * sourceSecond + offset;
            long tailUpdate = scale * sourceTail + offset;
            int trips = loop.MaximumIterations;
            long sourceLast = trips > 2 ? sourceTail + (trips - 3L) * sourceStep : trips == 2 ? sourceSecond : sourceFirst;
            long finalUpdate = scale * sourceLast + offset;
            if (firstUpdate < int.MinValue || firstUpdate > int.MaxValue || secondUpdate < int.MinValue || secondUpdate > int.MaxValue || tailUpdate < int.MinValue || tailUpdate > int.MaxValue ||
                finalUpdate < int.MinValue || finalUpdate > int.MaxValue) return false;
            resultFirst = start;
            resultSecond = loop.MaximumIterations > 1 ? firstUpdate : start;
            resultTail = loop.MaximumIterations > 2 ? secondUpdate : resultSecond;
            resultStep = scale * sourceStep;
            return true;
        }

        bool TryResolveDependentTransform(string leftOperand, string rightOperand, RamPhaseOperation definition,
            out string? sourcePhi, out long scale, out long offset)
        {
            sourcePhi = null; scale = offset = 0;
            // Preserve source order and require exactly one phi source and one constant.
            if (TryResolveHeaderPhi(leftOperand, definition.Order, out string? leftPhi) && leftPhi != phi &&
                TryReadConstant(latch, rightOperand, definition.Order, out long rightConstant))
            {
                sourcePhi = leftPhi;
                scale = 1;
                offset = definition.Opcode == "Subtract" ? -rightConstant : rightConstant;
                return true;
            }
            if (definition.Opcode == "Add" && TryResolveHeaderPhi(rightOperand, definition.Order, out string? rightPhi) && rightPhi != phi &&
                TryReadConstant(latch, leftOperand, definition.Order, out long leftConstant))
            {
                sourcePhi = rightPhi; scale = 1; offset = leftConstant;
                return true;
            }
            if (definition.Opcode == "Subtract" && TryReadConstant(latch, leftOperand, definition.Order, out long leadingConstant) &&
                TryResolveHeaderPhi(rightOperand, definition.Order, out string? reversedPhi) && reversedPhi != phi)
            {
                sourcePhi = reversedPhi; scale = -1; offset = leadingConstant;
                return true;
            }
            return false;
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

    internal bool MayOverlapInPhase(RamBankAccess left, RamBankAccess right, int depth)
    {
        token.ThrowIfCancellationRequested();
        if (left.Phase != right.Phase || depth is < 1 or > 64) return true;
        var a = Footprint(left, depth);
        var b = Footprint(right, depth);
        if ((a.Cells & b.Cells) == 0) return false;
        if (!a.Known || !b.Known) return true;
        int trips = loop.MaximumIterations;
        if (a.First == b.First || (trips > 1 && a.Second == b.Second)) return true;
        if (trips <= 2) return false;
        for (int cell = 0; cell < depth; cell++)
        {
            ulong bit = 1UL << cell;
            if ((a.TailCells & bit) != 0)
            {
                int tailTrip = a.Step == 0 ? 2 : a.TailTrip(cell);
                if ((b.First == cell && tailTrip == 0) || (trips > 1 && b.Second == cell && tailTrip == 1)) return true;
            }
            if ((b.TailCells & bit) != 0)
            {
                int tailTrip = b.Step == 0 ? 2 : b.TailTrip(cell);
                if ((a.First == cell && tailTrip == 0) || (trips > 1 && a.Second == cell && tailTrip == 1)) return true;
            }
        }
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
        int nearest = trips;
        // A consumer seed cannot follow a producer. A producer seed can
        // precede a repeated visit to the same cell in the consumer tail.
        while (common != 0)
        {
            int cell = System.Numerics.BitOperations.TrailingZeroCount(common);
            common &= common - 1;
            ulong bit = 1UL << cell;
            int[] fromSeeds = trips > 1 ? new[] { from.First, from.Second } : new[] { from.First };
            int[] toSeeds = trips > 1 ? new[] { to.First, to.Second } : new[] { to.First };
            for (int origin = 0; origin < fromSeeds.Length; origin++)
            {
                if (fromSeeds[origin] != cell) continue;
                for (int destinationSeed = origin + 1; destinationSeed < toSeeds.Length; destinationSeed++)
                    if (toSeeds[destinationSeed] == cell) nearest = Math.Min(nearest, destinationSeed - origin);
                if ((to.TailCells & bit) != 0)
                {
                    int destination = to.Step == 0 ? 2 : to.TailTrip(cell);
                    if (destination > origin) nearest = Math.Min(nearest, destination - origin);
                }
            }
            if ((from.TailCells & bit) == 0) continue;
            int tailOrigin = from.Step == 0 ? 2 : from.TailTrip(cell);
            for (int destinationSeed = 0; destinationSeed < toSeeds.Length; destinationSeed++)
                if (toSeeds[destinationSeed] == cell && destinationSeed > tailOrigin)
                    nearest = Math.Min(nearest, destinationSeed - tailOrigin);
            if ((to.TailCells & bit) == 0) continue;
            int destinationTail = to.Step == 0 ? 2 : to.TailTrip(cell);
            if ((from.TailCells & bit) != 0)
            {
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
            proof = new(cell, cell, (int)constant, (int)constant, (int)constant, 0, true);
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
