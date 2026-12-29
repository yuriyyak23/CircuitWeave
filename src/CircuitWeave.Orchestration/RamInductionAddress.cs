using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

/// <summary>Reconstructs a bounded signed offset from checked phase-local SSA.</summary>
internal sealed class RamInductionAddress
{
    private readonly RamLoopBound loop;
    private readonly int header;
    private readonly bool hasInductionInputs;
    private readonly Dictionary<int, int> predecessors = new();
    private readonly Dictionary<(int Phase, string Value), RamPhaseOperation> definitions = new();
    private readonly Dictionary<(int Phase, string Value), RamPhaseTransfer> incoming = new();
    private readonly record struct AddressFootprint(ulong Cells, int First, int Step, bool Known)
    {
        // The caller has already checked membership in Cells.
        internal int TripAt(int cell) => (cell - First) / Step;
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
        int preheader = phases[loop.Preheader].Phase;
        int latch = phases[loop.Latch].Phase;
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
        bool HasInductionInput(int producer, string value) =>
            definitions.TryGetValue((producer, value), out var definition) && definition.TypeIdentity == "s32" &&
            transfers.Any(transfer => transfer.ProducerPhase == producer && transfer.ConsumerPhase == header &&
                transfer.ArgumentId == loop.InductionPhi && transfer.IncomingValueId == value &&
                transfer.ProducerOrder == definition.Order);
        hasInductionInputs = HasInductionInput(preheader, loop.InitialValue) &&
            HasInductionInput(latch, loop.Increment);
    }

    private bool TryGetProgression(RamBankAccess access, int depth, out int firstCell, out int cellStep)
    {
        firstCell = cellStep = 0;
        int phase = access.Phase;
        // The header can execute when the loop test fails, so the body trip
        // envelope cannot justify a memory access made by the header itself.
        if (!hasInductionInputs || !predecessors.ContainsKey(phase)) return false;
        string value = access.IndexValue;
        int before = access.Order;
        Span<(long Scale, long Offset)> transforms = stackalloc (long, long)[32];
        int count = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (phase == header && value == loop.InductionPhi &&
                !definitions.ContainsKey((phase, value))) break;
            if (definitions.TryGetValue((phase, value), out var definition))
            {
                if (definition.Order >= before || definition.TypeIdentity != "s32" ||
                    definition.ScalarOperands.IsDefault) return false;
                before = definition.Order;
                if (definition.Opcode is "Copy" or "UnaryPlus" && definition.ScalarOperands.Length == 1)
                {
                    value = definition.ScalarOperands[0];
                    continue;
                }
                if (count == transforms.Length || definition.ScalarOperands.Length != 2) return false;
                string left = definition.ScalarOperands[0], right = definition.ScalarOperands[1];
                if (definition.Opcode is not ("Add" or "Subtract" or "Multiply")) return false;
                bool constantOnRight = TryReadConstant(phase, right, before, out long constant);
                if (constantOnRight)
                {
                    value = left;
                }
                else if (TryReadConstant(phase, left, before, out constant))
                {
                    value = right;
                }
                else return false;
                if (definition.Opcode == "Multiply" && constant == 0) return false;
                transforms[count++] = definition.Opcode switch
                {
                    "Multiply" => (constant, 0),
                    "Subtract" => constantOnRight ? (1, -constant) : (-1, constant),
                    _ => (1, constant)
                };
            }
            else if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
        }

        int trips = loop.MaximumIterations;
        long first = loop.Induction?.Start ?? 0;
        long last = first + (trips - 1L) * (loop.Induction?.Stride ?? 1);
        while (count != 0)
        {
            var transform = transforms[--count];
            first = first * transform.Scale + transform.Offset;
            last = last * transform.Scale + transform.Offset;
            if (first < int.MinValue || first > int.MaxValue || last < int.MinValue || last > int.MaxValue)
                return false;
        }
        if (first < 0 || first >= depth || last < 0 || last >= depth) return false;
        firstCell = (int)first;
        cellStep = trips == 1 ? 0 : (int)((last - first) / (trips - 1));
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
        int delta = a.Step - b.Step, difference = b.First - a.First;
        if (delta == 0) return difference == 0;
        int trip = difference / delta;
        return difference % delta == 0 && trip >= 0 && trip < loop.MaximumIterations;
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
        if (from.Step == 0 && to.Step == 0) return 1;

        int nearest = trips;
        // A nonconstant progression visits each cell at most once. The
        // intersection bounds this search by the bank depth, not the loop limit.
        while (common != 0)
        {
            int cell = System.Numerics.BitOperations.TrailingZeroCount(common);
            common &= common - 1;
            if (from.Step == 0) return to.TripAt(cell) > 0 ? 1 : null;
            if (to.Step == 0) return from.TripAt(cell) < trips - 1 ? 1 : null;
            int distance = to.TripAt(cell) - from.TripAt(cell);
            if (distance == 1) return 1;
            if (distance > 0 && distance < nearest) nearest = distance;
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
            proof = new(1UL << (int)constant, (int)constant, 0, true);
        }
        else if (TryGetProgression(access, depth, out int first, out int step))
        {
            ulong cells = 0;
            for (int i = 0; i < loop.MaximumIterations; i++)
                cells |= 1UL << (first + i * step);
            proof = new(cells, first, step, true);
        }
        else proof = new(ulong.MaxValue, 0, 0, false);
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
