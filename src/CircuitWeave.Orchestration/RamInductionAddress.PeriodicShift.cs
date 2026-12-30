using System.Numerics;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

internal sealed partial class RamInductionAddress
{
    private bool TryGetPeriodicExpression(RamBankAccess access, int depth, out byte[]? visits, out int tailPeriod)
    {
        visits = null;
        tailPeriod = 0;
        int trips = loop.MaximumIterations;
        if (!hasInductionInputs || !predecessors.ContainsKey(access.Phase) || depth is < 1 or > 64 || trips < 1)
            return false;

        int remainingNodes = 512;
        int remainingSamples = 32 * (PrefixLength + MaximumRingPeriod);
        if (!TrySample(access, uint.MaxValue, 0, out var rootValues, out tailPeriod)) return false;
        byte[] cells = new byte[rootValues.Length];
        for (int trip = 0; trip < rootValues.Length; trip++)
        {
            if (rootValues[trip] < 0 || rootValues[trip] >= depth)
            {
                tailPeriod = 0;
                return false;
            }
            cells[trip] = (byte)rootValues[trip];
        }
        visits = cells;
        return true;

        bool TrySample(RamBankAccess use, uint requiredBits, int nesting,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out int[]? values, out int period)
        {
            values = null;
            period = 0;
            if (nesting >= 4) return false;
            int phase = use.Phase, before = use.Order;
            string value = use.IndexValue;
            List<(string Op, int Literal, bool ReverseSubtract)> suffix = [];
            uint observed = requiredBits;
            RamPhaseOperation? terminal = null;
            bool logical = false, join = false;
            for (int remaining = 32; remaining > 0; remaining--)
            {
                token.ThrowIfCancellationRequested();
                if (--remainingNodes < 0) return false;
                if (!definitions.TryGetValue((phase, value), out var definition))
                {
                    if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                    continue;
                }
                if (definition.Order >= before || definition.TypeIdentity != "s32" || definition.ScalarOperands.IsDefault)
                    return false;
                if (definition.Opcode is "Copy" or "UnaryPlus" && definition.ScalarOperands is [var copied])
                {
                    value = copied;
                    before = definition.Order;
                    continue;
                }
                if (definition.Opcode is "ShiftLeft" or "ShiftRight" && definition.ScalarOperands.Length == 2)
                {
                    terminal = definition;
                    break;
                }
                if (definition.Opcode == "Select" && definition.ScalarOperands.Length == 3)
                {
                    terminal = definition;
                    break;
                }
                if (definition.Opcode == "Convert" && definition.ScalarConversion == "Reinterpret" &&
                    definition.ScalarOperands is [var unsignedResult] &&
                    definitions.TryGetValue((phase, unsignedResult), out var logicalShift) &&
                    logicalShift.Order < definition.Order && logicalShift.TypeIdentity == "u32" &&
                    logicalShift.Opcode == "ShiftRight" && !logicalShift.ScalarOperands.IsDefault)
                {
                    terminal = logicalShift;
                    logical = true;
                    break;
                }
                if (definition.Opcode is not ("BitwiseAnd" or "BitwiseOr" or "BitwiseXor" or "Add" or "Subtract" or "Multiply") ||
                    definition.ScalarOperands is not [var a, var b]) return false;
                bool aConstant = TryReadConstant(phase, a, definition.Order, out long av);
                bool bConstant = TryReadConstant(phase, b, definition.Order, out long bv);
                if (aConstant && bConstant) return false;
                // Arithmetic depends on lower bits via carries, borrows or partial products.
                if (observed != 0 && definition.Opcode is "Add" or "Subtract" or "Multiply")
                    observed = uint.MaxValue >> BitOperations.LeadingZeroCount(observed);
                if (!aConstant && !bConstant)
                {
                    terminal = definition;
                    join = true;
                    break;
                }
                int literal = unchecked((int)(aConstant ? av : bv));
                suffix.Add((definition.Opcode, literal, definition.Opcode == "Subtract" && aConstant));
                if (definition.Opcode == "BitwiseAnd") observed &= unchecked((uint)literal);
                if (definition.Opcode == "BitwiseOr") observed &= ~unchecked((uint)literal);

                value = aConstant ? b : a;
                before = definition.Order;
            }
            if (terminal is null) return false;
            Func<int, int> valueAt;
            int exactPeriod;
            if (terminal.Opcode == "Select")
            {
                if (terminal.ScalarOperands is not [var condition, var whenTrue, var whenFalse]) return false;
                var testUse = use with { Phase = phase, Order = terminal.Order, IndexValue = condition };
                var trueUse = testUse with { IndexValue = whenTrue };
                var falseUse = testUse with { IndexValue = whenFalse };
                if (!TryGetPeriodicCondition(testUse, Resolve, ref remainingNodes, out var testAt, out int testPeriod) ||
                    !Resolve(trueUse, observed, out var trueAt, out int truePeriod) ||
                    !Resolve(falseUse, observed, out var falseAt, out int falsePeriod)) return false;
                exactPeriod = Math.Max(testPeriod, Math.Max(truePeriod, falsePeriod));
                valueAt = trip => testAt(trip) ? trueAt(trip) : falseAt(trip);
            }
            else if (terminal.ScalarOperands is not [var first, var second])
                return false;
            else if (join)
            {
                var leftUse = use with { Phase = phase, Order = terminal.Order, IndexValue = first };
                var rightUse = leftUse with { IndexValue = second };
                if (!Resolve(leftUse, observed, out var leftAt, out int leftPeriod) ||
                    !Resolve(rightUse, observed, out var rightAt, out int rightPeriod)) return false;
                exactPeriod = Math.Max(leftPeriod, rightPeriod);
                valueAt = trip => ApplyAddressOperation(terminal.Opcode, leftAt(trip), rightAt(trip));
            }
            else
            {
                if (!TryResolveShift(terminal, first, second, out var shiftedAt, out exactPeriod)) return false;
                valueAt = shiftedAt;
            }
            if (exactPeriod > MaximumRingPeriod && trips > PrefixLength + MaximumRingPeriod) return false;
            period = Math.Min(exactPeriod, MaximumRingPeriod);
            int samples = Math.Min(trips, PrefixLength + period);
            remainingSamples -= samples;
            if (remainingSamples < 0) return false;
            int[] table = new int[samples];
            for (int trip = 0; trip < samples; trip++)
            {
                token.ThrowIfCancellationRequested();
                int cell = valueAt(trip);
                for (int i = suffix.Count - 1; i >= 0; i--)
                {
                    var (op, literal, reverseSubtract) = suffix[i];
                    cell = reverseSubtract ? ApplyAddressOperation(op, literal, cell) : ApplyAddressOperation(op, cell, literal);
                }
                table[trip] = trip < PrefixLength ? cell : cell & unchecked((int)requiredBits);
            }
            values = table;
            return true;

            bool TryResolveShift(RamPhaseOperation shift, string input, string count,
                [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? at, out int shiftPeriod)
            {
                at = null;
                shiftPeriod = 0;
                int inputOrder = shift.Order;
                if (logical)
                {
                    if (!definitions.TryGetValue((phase, input), out var cast) || cast.Order >= shift.Order ||
                        cast.TypeIdentity != "u32" || cast.Opcode != "Convert" || cast.ScalarConversion != "Reinterpret" ||
                        cast.ScalarOperands.IsDefault || cast.ScalarOperands is not [var signedInput]) return false;
                    input = signedInput;
                    inputOrder = cast.Order;
                }

                // Resolve operands directly. Footprint caches are keyed by the original
                // access, so synthetic accesses must never pass through that cache.
                var inputAccess = use with { Phase = phase, Order = inputOrder, IndexValue = input };
                var countAccess = use with { Phase = phase, Order = shift.Order, IndexValue = count };
                if (!Resolve(countAccess, 31, out var countAt, out int countPeriod)) return false;
                // Prefix visits are replayed individually. The tail period only has to
                // preserve operand bits selected by a reachable tail count.
                uint residues = 0;
                int countHorizon = Math.Min(trips, PrefixLength + Math.Min(countPeriod, MaximumRingPeriod));
                if (countPeriod > MaximumRingPeriod && countHorizon < trips) return false;
                remainingSamples -= Math.Max(0, countHorizon - PrefixLength);
                if (remainingSamples < 0) return false;
                for (int trip = PrefixLength; trip < countHorizon; trip++)
                {
                    token.ThrowIfCancellationRequested();
                    residues |= 1u << (countAt(trip) & 31);
                }
                bool leftShift = shift.Opcode == "ShiftLeft";
                uint demanded = 0;
                while (residues != 0)
                {
                    int amount = BitOperations.TrailingZeroCount(residues);
                    residues &= residues - 1;
                    demanded |= leftShift ? observed >> amount : observed << amount;
                    if (!leftShift && !logical && (observed & ~(uint.MaxValue >> amount)) != 0)
                        demanded |= 1u << 31;
                }
                if (!Resolve(inputAccess, demanded, out var inputAt, out int inputPeriod)) return false;
                shiftPeriod = Math.Max(inputPeriod, countPeriod);
                at = trip =>
                {
                    int operand = inputAt(trip), amount = countAt(trip) & 31;
                    return leftShift ? operand << amount : logical ? operand >>> amount : operand >> amount;
                };
                return true;
            }

            bool Resolve(RamBankAccess operandAccess, uint operandBits,
                [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? at, out int operandPeriod)
            {
                at = null;
                operandPeriod = 0;
                if (TryReadConstant(operandAccess.Phase, operandAccess.IndexValue, operandAccess.Order, out long literal))
                {
                    at = _ => unchecked((int)literal);
                    operandPeriod = 1;
                    return true;
                }
                if (TryGetRing(operandAccess, 64, out var ring) && ring.Ring.BlockBits == 0 && ring.Period > 0)
                {
                    at = ring.CellAt;
                    operandPeriod = ring.Period;
                    return true;
                }
                if (!TryResolveProgression(operandAccess.Phase, operandAccess.IndexValue, operandAccess.Order, 256,
                    out long first, out long second, out long third, out long tail, out long last))
                {
                    if (!TrySample(operandAccess, operandBits, nesting + 1, out var nested, out operandPeriod))
                        return false;
                    int tailMask = operandPeriod - 1;
                    at = trip => trip < nested.Length ? nested[trip] : nested[PrefixLength + ((trip - PrefixLength) & tailMask)];
                    return true;
                }
                long step = trips > 4 ? (last - tail) / (trips - 4L) : 0;
                at = trip => unchecked((int)(trip switch { 0 => first, 1 => second, 2 => third, _ => tail + (trip - 3L) * step }));
                // In a signed monotone tail, bits above the highest differing
                // endpoint bit stay fixed. Only varying, demanded bits set the period.
                uint differing = unchecked((uint)(tail ^ last));
                uint varying = differing == 0 ? 0 : uint.MaxValue >> BitOperations.LeadingZeroCount(differing);
                int width = 32 - BitOperations.LeadingZeroCount(operandBits & varying);
                uint delta = unchecked((uint)step);
                int exponent = Math.Max(0, width - BitOperations.TrailingZeroCount(delta));
                long exact = 1L << exponent;
                operandPeriod = (int)Math.Min(exact, MaximumRingPeriod + 1L);
                return true;
            }
        }
    }
}
