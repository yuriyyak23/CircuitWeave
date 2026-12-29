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

    internal bool TryGetOffset(RamBankAccess access, int depth, out long offset)
    {
        offset = 0;
        int phase = access.Phase;
        // The header can execute when the loop test fails, so the body trip
        // envelope cannot justify a memory access made by the header itself.
        if (!hasInductionInputs || !predecessors.ContainsKey(phase)) return false;
        string value = access.IndexValue;
        int before = access.Order;
        Span<long> offsets = stackalloc long[32];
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
                if (count == offsets.Length || definition.Opcode is not ("Add" or "Subtract") ||
                    definition.ScalarOperands.Length != 2) return false;
                string left = definition.ScalarOperands[0], right = definition.ScalarOperands[1];
                if (TryReadConstant(phase, right, before, out long constant))
                {
                    offsets[count++] = definition.Opcode == "Subtract" ? -constant : constant;
                    value = left;
                }
                else if (definition.Opcode == "Add" && TryReadConstant(phase, left, before, out constant))
                {
                    offsets[count++] = constant;
                    value = right;
                }
                else return false;
            }
            else if (incoming.TryGetValue((phase, value), out var transfer))
            {
                if (definitions.TryGetValue((transfer.ProducerPhase, transfer.IncomingValueId), out var producer)
                    ? transfer.ProducerOrder != producer.Order
                    : transfer.ProducerOrder.HasValue) return false;
                phase = transfer.ProducerPhase;
                value = transfer.IncomingValueId;
                before = int.MaxValue;
            }
            else return false;
        }

        long start = loop.Induction?.Start ?? 0;
        long stride = loop.Induction?.Stride ?? 1;
        long last = start + (loop.MaximumIterations - 1L) * stride;
        long lower = Math.Min(start, last), upper = Math.Max(start, last);
        long displacement = 0;
        while (count != 0)
        {
            displacement += offsets[--count];
            if (lower + displacement < int.MinValue || upper + displacement > int.MaxValue)
                return false;
        }
        if (lower + displacement < 0 || upper + displacement >= depth) return false;
        offset = displacement;
        return true;
    }

    private bool TryReadConstant(int phase, string value, int before, out long constant)
    {
        constant = 0;
        if (!definitions.TryGetValue((phase, value), out var definition) || definition.Order >= before ||
            definition.Opcode != "Constant" || definition.TypeIdentity != "s32" ||
            definition.ScalarConstantBits is not { } bits || bits < 0 || bits > uint.MaxValue)
            return false;
        constant = unchecked((int)(uint)bits);
        return true;
    }
}
