using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

internal sealed partial class RamInductionAddress
{
    private bool TryGetLoopBinding(string phi, out string seed, out string update)
    {
        seed = update = string.Empty;
        var inputs = headerInputs.Where(edge => edge.ArgumentId == phi).Take(3).ToArray();
        if (inputs.Length != 2 || inputs[0].ArgumentOrdinal is not >= 0 ||
            inputs[0].ArgumentOrdinal != inputs[1].ArgumentOrdinal ||
            headerInputs.Any(edge => edge.ArgumentOrdinal == inputs[0].ArgumentOrdinal && edge.ArgumentId != phi))
            return false;
        int first = inputs[0].ProducerPhase == preheader ? 0 : 1;
        var initial = inputs[first];
        var next = inputs[1 - first];
        if (initial.ProducerPhase != preheader || next.ProducerPhase != latch ||
            !definitions.TryGetValue((preheader, initial.IncomingValueId), out var origin) ||
            initial.ProducerOrder != origin.Order ||
            (definitions.TryGetValue((latch, next.IncomingValueId), out var producer)
                ? next.ProducerOrder != producer.Order : next.ProducerOrder.HasValue)) return false;
        seed = initial.IncomingValueId;
        update = next.IncomingValueId;
        return true;
    }

    private bool TryBooleanSeed(string phi, out int seed)
    {
        seed = 0;
        if (!TryGetLoopBinding(phi, out var initial, out _) ||
            !definitions.TryGetValue((preheader, initial), out var node) ||
            node.TypeIdentity != "bool" || node.Opcode != "Constant" ||
            node.ScalarOperands.IsDefault || !node.ScalarOperands.IsEmpty ||
            node.ScalarConstantBits is not { } bits || (bits != 0 && bits != 1)) return false;
        seed = (int)bits;
        return true;
    }

    // Only shrink the observable sequence after a complete cycle has been
    // established. A short matching prefix is not a recurrence proof.
    private int ObservablePeriod(int[] samples, int length, uint bits)
    {
        for (int divisor = 1; divisor <= length / 2; divisor++)
        {
            if (length % divisor != 0) continue;
            token.ThrowIfCancellationRequested();
            int i = PrefixLength + divisor;
            for (; i < PrefixLength + length; i++)
                if ((unchecked((uint)(samples[i] ^ samples[i - divisor])) & bits) != 0) break;
            if (i == PrefixLength + length) return divisor;
        }
        return length;
    }

    // Close over all header arguments read by the latch. A matching address
    // alone does not establish a cycle in a coupled recurrence.
    private bool TryPeriodicRecurrence(RamBankAccess root, uint observed, ref int remainingNodes, ref int remainingSamples,
        ref int remainingTransitions,
        [NotNullWhen(true)] out Func<int, int>? at, out int period)
    {
        at = null;
        period = 0;
        const int capacity = 8;
        List<string> arguments = [root.IndexValue];
        int[] state = new int[capacity], next = new int[capacity];
        var updates = new Func<int>[capacity];
        int nodes = Math.Min(remainingNodes, 128);
        int allowance = nodes;
        int width = 32 - BitOperations.LeadingZeroCount(observed);
        for (int slot = 0; slot < arguments.Count; slot++)
        {
            string phi = arguments[slot];
            if (!TryGetLoopBinding(phi, out string seed, out string update)) return false;
            if (TryBooleanSeed(phi, out state[slot]))
            {
                var input = root with { Phase = latch, IndexValue = update, Order = int.MaxValue };
                if (Predicate(input, 0) is not { } flag) return false;
                updates[slot] = () => flag(0) ? 1 : 0;
                continue;
            }
            // Preheader expressions must close locally before any latch
            // function runs. Never substitute a zero for a missing input.
            if (!TryReadWordConstant(preheader, seed, int.MaxValue, out state[slot]))
            {
                int transitionWidth = width;
                if (Compile(preheader, seed, int.MaxValue, 0) is not { } initialize) return false;
                state[slot] = initialize();
                width = transitionWidth;
            }
            if (WordType(header, phi, int.MaxValue) is not ("s32" or "u32") ||
                WordType(latch, update, int.MaxValue) != WordType(header, phi, int.MaxValue) ||
                Compile(latch, update, int.MaxValue, 0) is not { } transform) return false;
            updates[slot] = transform;
        }
        remainingNodes -= allowance - nodes;

        int trips = loop.MaximumIterations;
        int limit = Math.Min(trips, PrefixLength + MaximumRingPeriod);
        int[] samples = new int[limit];
        int[] anchor = new int[arguments.Count];
        uint mask = width == 0 ? 0 : uint.MaxValue >> (32 - width);
        void Advance()
        {
            // All assignments read the same old state, even in a swap.
            for (int slot = 0; slot < arguments.Count; slot++)
                next[slot] = updates[slot]();
            (state, next) = (next, state);
        }

        bool AtAnchor()
        {
            for (int i = 0; i < anchor.Length; i++)
                if ((unchecked((uint)(state[i] ^ anchor[i])) & mask) != 0) return false;
            return true;
        }

        for (int trip = 0; trip < limit; trip++)
        {
            token.ThrowIfCancellationRequested();
            remainingSamples -= arguments.Count;
            if (remainingSamples < 0) return false;
            if (trip == PrefixLength) Array.Copy(state, anchor, anchor.Length);
            samples[trip] = state[0];
            Advance();
            int length = trip + 1 - PrefixLength;
            if (length <= 0 || !AtAnchor()) continue;
            period = ObservablePeriod(samples, length, observed);
            // Keep the full replay for callers that inspect the original
            // word. Only the demanded bits have the shorter period.
            at = TableReader(samples, length);
            return true;
        }
        if (limit == trips)
        {
            // Cover the complete finite tail without extrapolating any value.
            period = Math.Max(1, trips - PrefixLength);
            at = TableReader(samples, period);
            return true;
        }

        // Continue from the already evaluated state. Save the complete
        // snapshot before each block, never just the observed address.
        const int blockSize = 64;
        List<int[]> checkpoints = [];
        int visited = limit;
        bool repeated = false;
        while (visited < trips && visited < PrefixLength + MaximumReplayPeriod)
        {
            token.ThrowIfCancellationRequested();
            remainingTransitions -= arguments.Count;
            if (remainingTransitions < 0) return false;
            if ((visited - limit) % blockSize == 0) checkpoints.Add(state[..arguments.Count]);
            Advance();
            visited++;
            if (AtAnchor())
            {
                repeated = true;
                break;
            }
        }
        if (!repeated && visited != trips) return false;
        int tailLength = visited - PrefixLength;
        int[] cache = new int[blockSize];
        int cachedBlock = -1;
        int Replay(int trip)
        {
            int index = repeated ? SampleIndex(trip, tailLength) : trip;
            if (index < limit) return samples[index];
            int block = (index - limit) / blockSize;
            if (block != cachedBlock)
            {
                token.ThrowIfCancellationRequested();
                checkpoints[block].CopyTo(state, 0);
                int count = Math.Min(blockSize, visited - limit - block * blockSize);
                for (int i = 0; i < count; i++)
                {
                    cache[i] = state[0];
                    if (i + 1 < count) Advance();
                }
                cachedBlock = block;
            }
            return cache[(index - limit) % blockSize];
        }
        period = tailLength;
        at = Replay;
        return true;

        // The predicate is evaluated once per snapshot. Its word operands
        // read that same snapshot, so no independent trip period is assumed.
        Func<int, bool>? Predicate(RamBankAccess condition, int depth)
        {
            width = 32;
            return TryGetPeriodicCondition(condition, Read, ref nodes, out var predicate, out _, depth)
                ? predicate : null;

            bool Read(RamBankAccess operand, uint bits, [NotNullWhen(true)] out Func<int, int>? valueAt,
                out int operandPeriod)
            {
                operandPeriod = 1;
                valueAt = null;
                if (Compile(operand.Phase, operand.IndexValue, operand.Order, depth + 1) is not { } read)
                    return false;
                valueAt = _ => read();
                return true;
            }
        }

        Func<int>? Branch(PhiSource source, string type, int depth)
        {
            if (--nodes < 0 || depth >= 32) return null;
            if (source is PhiLeaf leaf)
                return WordType(leaf.Phase, leaf.Value, int.MaxValue) == type
                    ? Compile(leaf.Phase, leaf.Value, int.MaxValue, depth + 1) : null;
            if (source is not PhiSplit split || Predicate(source.Input(root), depth + 1) is not { } test ||
                Branch(split.Yes, type, depth + 1) is not { } yes ||
                Branch(split.No, type, depth + 1) is not { } no) return null;
            return () => test(0) ? yes() : no();
        }

        Func<int>? Compile(int phase, string value, int before, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (--nodes < 0 || depth >= 32) return null;
            if (!definitions.TryGetValue((phase, value), out var node))
            {
                if (phase == preheader) return null;
                if (phase != header && joins.TryGetValue((phase, value), out var source))
                    return WordType(phase, value, before) is { } type ? Branch(source, type, depth + 1) : null;
                if (phase != header)
                    return TryFollowTransfer(ref phase, ref value, ref before)
                        ? Compile(phase, value, before, depth + 1) : null;
                int slot = arguments.IndexOf(value);
                if (slot < 0)
                {
                    if (arguments.Count == capacity) return null;
                    slot = arguments.Count;
                    arguments.Add(value);
                }
                return () => state[slot];
            }
            if (node.Order >= before || node.TypeIdentity is not ("s32" or "u32") ||
                node.ScalarOperands.IsDefault || node.Bank.HasValue || node.IsWrite) return null;
            if (node.Opcode == "Constant" && TryReadWordConstant(phase, value, before, out int literal))
                return () => literal;
            if (TryNarrowWord(phase, node, uint.MaxValue, out var low))
                return Compile(low.Phase, low.Input, low.Order, depth + 1) is { } raw
                    ? () => ApplyAddressOperation(low.Operation, raw(), low.Width) : null;
            if (node.Opcode == "Select" && node.ScalarOperands is [var condition, var whenTrue, var whenFalse])
            {
                var testUse = root with { Phase = phase, Order = node.Order, IndexValue = condition };
                if (WordType(phase, whenTrue, node.Order) != node.TypeIdentity ||
                    WordType(phase, whenFalse, node.Order) != node.TypeIdentity ||
                    Predicate(testUse, depth + 1) is not { } test ||
                    Compile(phase, whenTrue, node.Order, depth + 1) is not { } yes ||
                    Compile(phase, whenFalse, node.Order, depth + 1) is not { } no) return null;
                return () => test(0) ? yes() : no();
            }
            if (node.ScalarOperands is [var input])
            {
                bool cast = node.Opcode == "Convert" && node.ScalarConversion == "Reinterpret";
                string expected = cast ? (node.TypeIdentity == "s32" ? "u32" : "s32") : node.TypeIdentity;
                if (WordType(phase, input, node.Order) != expected ||
                    Compile(phase, input, node.Order, depth + 1) is not { } unary) return null;
                return node.Opcode switch
                {
                    "Copy" or "UnaryPlus" => unary,
                    "Convert" when cast => unary,
                    "Negate" => () => unchecked(-unary()),
                    "OnesComplement" => () => ~unary(),
                    _ => null
                };
            }
            if (node.Opcode == "Divide" && node.ScalarOperands is [var dividend, var divisor])
            {
                if (!TryDivision(phase, node.Order, node.TypeIdentity, dividend, divisor,
                        out string division, out int denominator) ||
                    Compile(phase, dividend, node.Order, depth + 1) is not { } numerator) return null;
                // Equal low bits alone do not imply equal future quotients.
                width = 32;
                return () => ApplyAddressOperation(division, numerator(), denominator);
            }
            if (node.Opcode is not ("Add" or "Subtract" or "Multiply" or "BitwiseAnd" or "BitwiseOr" or
                "BitwiseXor" or "ShiftLeft" or "ShiftRight") || node.ScalarOperands is not [var a, var b])
                return null;
            bool shift = node.Opcode is "ShiftLeft" or "ShiftRight";
            if (WordType(phase, a, node.Order) != node.TypeIdentity ||
                WordType(phase, b, node.Order) != (shift ? "s32" : node.TypeIdentity) ||
                Compile(phase, a, node.Order, depth + 1) is not { } left ||
                Compile(phase, b, node.Order, depth + 1) is not { } right) return null;
            // Other operations preserve congruence modulo 2^width. Counts
            // read five bits and right shifts may import any higher bit.
            if (shift) width = node.Opcode == "ShiftRight" ? 32 : Math.Max(width, 5);
            string op = node.Opcode == "ShiftRight" && node.TypeIdentity == "u32" ? "LogicalShiftRight" : node.Opcode;
            return () => ApplyAddressOperation(op, left(), right());
        }
    }
}
