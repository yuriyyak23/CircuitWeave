using System.Numerics;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

internal sealed partial class RamInductionAddress
{
    // Keep only the finished table alive when the expression can be folded.
    private static Func<int, int> TableReader(int[] table, int period) =>
        trip => table[SampleIndex(trip, period)];

    private bool TryGetPeriodicExpression(RamBankAccess access, int depth, out Func<int, int>? visits, out int tailPeriod)
    {
        visits = null;
        tailPeriod = 0;
        if (depth is < 1 or > 64 ||
            !TryGetPeriodicSamples(access, false, out var rootValues, out tailPeriod)) return false;
        // The narrow-comparison path relies on this bound even before a
        // final bank footprint is assembled. Check every reachable residue.
        int horizon = Math.Min(loop.MaximumIterations, PrefixLength + tailPeriod);
        for (int trip = 0; trip < horizon; trip++)
        {
            if ((trip & 255) == 0) token.ThrowIfCancellationRequested();
            int cell = rootValues(trip);
            if (cell < 0 || cell >= depth)
            {
                tailPeriod = 0;
                return false;
            }
        }
        visits = rootValues;
        return true;
    }

    // Signed comparison operands need not fit a RAM cell. Keep their full
    // values until the comparison is evaluated, including the exact prefix.
    private bool TryGetPeriodicSamples(RamBankAccess access, bool predicate,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? samplesAtRoot, out int tailPeriod)
    {
        samplesAtRoot = null;
        tailPeriod = 0;
        int trips = loop.MaximumIterations;
        if (!hasInductionInputs || !bodyPhases.Contains(access.Phase) || trips < 1) return false;
        int remainingNodes = 512;
        int remainingSamples = 32 * (PrefixLength + MaximumRingPeriod);
        int remainingTransitions = MaximumReplayPeriod;
        int remainingCounts = 2 * MaximumReplayPeriod;
        return TrySample(access, uint.MaxValue, 0, out samplesAtRoot, out tailPeriod);

        bool TrySample(RamBankAccess use, uint requiredBits, int nesting,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? values, out int period)
        {
            values = null;
            period = 0;
            if (nesting >= 4) return false;
            int phase = use.Phase, before = use.Order;
            string value = use.IndexValue;
            List<(string Op, int Literal, bool ReverseSubtract)> suffix = [];
            uint observed = requiredBits;
            RamPhaseOperation? terminal = null;
            PhiSource? phi = null;
            bool logical = false, join = false;
            bool sampleGuard = predicate && nesting == 0;
            for (int remaining = 32; !sampleGuard && remaining > 0; remaining--)
            {
                token.ThrowIfCancellationRequested();
                if (--remainingNodes < 0) return false;
                if (!definitions.TryGetValue((phase, value), out var definition))
                {
                    if (phase == header) break;
                    if (joins.TryGetValue((phase, value), out phi)) break;
                    if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                    continue;
                }
                if (definition.Order >= before || definition.TypeIdentity is not ("s32" or "u32") || definition.ScalarOperands.IsDefault)
                    return false;
                if (TryNarrowWord(phase, definition, observed, out var low))
                {
                    suffix.Add((low.Operation, low.Width, false));
                    observed = low.Demand;
                    phase = low.Phase;
                    before = low.Order;
                    value = low.Input;
                    continue;
                }
                if (definition.Opcode is "Copy" or "UnaryPlus" && definition.ScalarOperands is [var copied])
                {
                    if (WordType(phase, copied, definition.Order) != definition.TypeIdentity) return false;
                    value = copied;
                    before = definition.Order;
                    continue;
                }
                if (definition.Opcode is "Negate" or "OnesComplement" && definition.ScalarOperands is [var unary])
                {
                    if (WordType(phase, unary, definition.Order) != definition.TypeIdentity) return false;
                    bool negate = definition.Opcode == "Negate";
                    if (negate && observed != 0) observed = uint.MaxValue >> BitOperations.LeadingZeroCount(observed);
                    suffix.Add(negate ? ("Subtract", 0, true) : ("BitwiseXor", -1, false));
                    value = unary;
                    before = definition.Order;
                    continue;
                }
                if (definition.Opcode is "ShiftLeft" or "ShiftRight" && definition.ScalarOperands.Length == 2)
                {
                    terminal = definition;
                    logical = definition.Opcode == "ShiftRight" && definition.TypeIdentity == "u32";
                    break;
                }
                if (definition.Opcode == "Select" && definition.ScalarOperands.Length == 3)
                {
                    if (WordType(phase, definition.ScalarOperands[1], definition.Order) != definition.TypeIdentity ||
                        WordType(phase, definition.ScalarOperands[2], definition.Order) != definition.TypeIdentity) return false;
                    terminal = definition;
                    break;
                }
                if (definition.Opcode == "Convert" && definition.ScalarConversion == "Reinterpret" &&
                    definition.ScalarOperands is [var original])
                {
                    string? originalType = WordType(phase, original, definition.Order);
                    if (originalType is not ("s32" or "u32") || originalType == definition.TypeIdentity) return false;
                    value = original;
                    before = definition.Order;
                    continue;
                }
                if (definition.Opcode == "Divide" && definition.ScalarOperands is [var dividend, var divisor])
                {
                    if (!TryDivision(phase, definition.Order, definition.TypeIdentity, dividend, divisor,
                            out string division, out int denominator))
                        return false;
                    suffix.Add((division, denominator, false));
                    // A power-of-two unsigned quotient observes only the input
                    // bits moved into the requested output positions. Signed
                    // division truncates toward zero and needs the full word.
                    uint bits = unchecked((uint)denominator);
                    observed = division == "UnsignedDivide" && BitOperations.IsPow2(bits)
                        ? observed << BitOperations.TrailingZeroCount(bits) : uint.MaxValue;
                    value = dividend;
                    before = definition.Order;
                    continue;
                }
                if (definition.Opcode is not ("BitwiseAnd" or "BitwiseOr" or "BitwiseXor" or "Add" or "Subtract" or "Multiply") ||
                    definition.ScalarOperands is not [var a, var b]) return false;
                if (WordType(phase, a, definition.Order) != definition.TypeIdentity ||
                    WordType(phase, b, definition.Order) != definition.TypeIdentity) return false;
                bool aConstant = TryReadWordConstant(phase, a, definition.Order, out int av);
                bool bConstant = TryReadWordConstant(phase, b, definition.Order, out int bv);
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
                int literal = aConstant ? av : bv;
                suffix.Add((definition.Opcode, literal, definition.Opcode == "Subtract" && aConstant));
                if (definition.Opcode == "BitwiseAnd") observed &= unchecked((uint)literal);
                if (definition.Opcode == "BitwiseOr") observed &= ~unchecked((uint)literal);
                if (definition.Opcode == "Multiply")
                    observed = literal == 0 ? 0 : observed >> BitOperations.TrailingZeroCount(unchecked((uint)literal));

                value = aConstant ? b : a;
                before = definition.Order;
            }
            Func<int, int> valueAt;
            int exactPeriod;
            if (sampleGuard)
            {
                if (!TryGetPeriodicCondition(use, ResolvePredicateInput, ref remainingNodes, out var guardAt, out exactPeriod))
                    return false;
                valueAt = trip => guardAt(trip) ? 1 : 0;
            }
            else if (phi is not null)
            {
                if (!ResolvePhi(phi, out var phiAt, out exactPeriod)) return false;
                valueAt = phiAt;
            }
            else if (terminal is null)
            {
                // A masked suffix can end directly at the induction argument.
                var induction = use with { Phase = phase, Order = before, IndexValue = value };
                if (phase != header ||
                    !Resolve(induction, observed, out var inductionAt, out exactPeriod)) return false;
                valueAt = inductionAt;
            }
            else if (terminal.Opcode == "Select")
            {
                if (terminal.ScalarOperands is not [var condition, var whenTrue, var whenFalse]) return false;
                var testUse = use with { Phase = phase, Order = terminal.Order, IndexValue = condition };
                var trueUse = testUse with { IndexValue = whenTrue };
                var falseUse = testUse with { IndexValue = whenFalse };
                if (!TryGetPeriodicCondition(testUse, ResolvePredicateInput, ref remainingNodes, out var testAt, out int testPeriod) ||
                    !Resolve(trueUse, observed, out var trueAt, out int truePeriod) ||
                    !Resolve(falseUse, observed, out var falseAt, out int falsePeriod)) return false;
                exactPeriod = CombinePeriods(testPeriod, CombinePeriods(truePeriod, falsePeriod));
                valueAt = trip => testAt(trip) ? trueAt(trip) : falseAt(trip);
            }
            else if (terminal.ScalarOperands is not [var first, var second])
                return false;
            else if (join)
            {
                var leftUse = use with { Phase = phase, Order = terminal.Order, IndexValue = first };
                var rightUse = leftUse with { IndexValue = second };
                var demands = OperandDemands(terminal.Opcode, leftUse, rightUse, observed);
                if (!Resolve(leftUse, demands.Left, out var leftAt, out int leftPeriod) ||
                    !Resolve(rightUse, demands.Right, out var rightAt, out int rightPeriod)) return false;
                exactPeriod = CombinePeriods(leftPeriod, rightPeriod);
                valueAt = trip => ApplyAddressOperation(terminal.Opcode, leftAt(trip), rightAt(trip));
            }
            else
            {
                if (!TryResolveShift(terminal, first, second, out var shiftedAt, out exactPeriod)) return false;
                valueAt = shiftedAt;
            }
            if (exactPeriod <= 0 || exactPeriod > MaximumReplayPeriod && trips > PrefixLength + MaximumReplayPeriod)
                return false;
            // A finite trace shorter than the common cycle is never wrapped
            // within its horizon. Do not treat the overflow marker as a cycle.
            period = Math.Min(exactPeriod, Math.Max(1, trips - PrefixLength));
            int Read(int trip)
            {
                int cell = valueAt(trip);
                for (int i = suffix.Count - 1; i >= 0; i--)
                {
                    var (op, literal, reverseSubtract) = suffix[i];
                    cell = reverseSubtract ? ApplyAddressOperation(op, literal, cell) : ApplyAddressOperation(op, cell, literal);
                }
                return trip < PrefixLength ? cell : cell & unchecked((int)requiredBits);
            }
            if (period > MaximumRingPeriod)
            {
                values = Read;
                return true;
            }
            int samples = Math.Min(trips, PrefixLength + period);
            remainingSamples -= samples;
            if (remainingSamples < 0) return false;
            int[] table = new int[samples];
            for (int trip = 0; trip < samples; trip++)
            {
                token.ThrowIfCancellationRequested();
                table[trip] = Read(trip);
            }
            if (samples == PrefixLength + period)
                period = ObservablePeriod(table, period, uint.MaxValue);
            values = TableReader(table, period);
            return true;

            bool ResolvePhi(PhiSource source,
                [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? at, out int phiPeriod)
            {
                var input = source.Input(use);
                if (source is not PhiSplit split)
                    return Resolve(input, observed, out at, out phiPeriod);
                at = null;
                phiPeriod = 0;
                if (!TryGetPeriodicCondition(input, ResolvePredicateInput, ref remainingNodes, out var testAt, out int testPeriod) ||
                    !ResolvePhi(split.Yes, out var yes, out int yesPeriod) ||
                    !ResolvePhi(split.No, out var no, out int noPeriod)) return false;
                at = trip => testAt(trip) ? yes(trip) : no(trip);
                phiPeriod = CombinePeriods(testPeriod, CombinePeriods(yesPeriod, noPeriod));
                return true;
            }

            bool TryResolveShift(RamPhaseOperation shift, string input, string count,
                [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? at, out int shiftPeriod)
            {
                at = null;
                shiftPeriod = 0;
                if (WordType(phase, input, shift.Order) != shift.TypeIdentity || WordType(phase, count, shift.Order) != "s32")
                    return false;
                int inputOrder = shift.Order;

                // Resolve operands directly. Footprint caches are keyed by the original
                // access, so synthetic accesses must never pass through that cache.
                var inputAccess = use with { Phase = phase, Order = inputOrder, IndexValue = input };
                var countAccess = use with { Phase = phase, Order = shift.Order, IndexValue = count };
                if (!Resolve(countAccess, 31, out var countAt, out int countPeriod)) return false;
                // Prefix visits are replayed individually. The tail period only has to
                // preserve operand bits selected by a reachable tail count.
                uint residues = 0;
                int countHorizon = Math.Min(trips, PrefixLength + Math.Min(countPeriod, MaximumReplayPeriod));
                if (countPeriod > MaximumReplayPeriod && countHorizon < trips) return false;
                remainingCounts -= Math.Max(0, countHorizon - PrefixLength);
                if (remainingCounts < 0) return false;
                for (int trip = PrefixLength; trip < countHorizon; trip++)
                {
                    token.ThrowIfCancellationRequested();
                    residues |= 1u << (countAt(trip) & 31);
                    if (residues == uint.MaxValue) break;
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
                shiftPeriod = CombinePeriods(inputPeriod, countPeriod);
                at = trip =>
                {
                    int operand = inputAt(trip), amount = countAt(trip) & 31;
                    return leftShift ? operand << amount : logical ? operand >>> amount : operand >> amount;
                };
                return true;
            }

            bool ResolvePredicateInput(RamBankAccess operandAccess, uint operandBits,
                [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? at, out int operandPeriod)
            {
                if (operandAccess.Phase == header && operandBits == 1 &&
                    TryBooleanSeed(operandAccess.IndexValue, out _))
                    return TryPeriodicRecurrence(operandAccess, operandBits,
                        ref remainingNodes, ref remainingSamples, ref remainingTransitions, out at, out operandPeriod);
                return Resolve(operandAccess, operandBits, out at, out operandPeriod);
            }

            bool Resolve(RamBankAccess operandAccess, uint operandBits,
                [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Func<int, int>? at, out int operandPeriod)
            {
                at = null;
                operandPeriod = 0;
                string? wordType = WordType(operandAccess.Phase, operandAccess.IndexValue, operandAccess.Order);
                if (wordType is not ("s32" or "u32")) return false;
                if (TryReadWordConstant(operandAccess.Phase, operandAccess.IndexValue, operandAccess.Order, out int literal))
                {
                    at = _ => literal;
                    operandPeriod = 1;
                    return true;
                }
                if (wordType == "s32" && TryGetRing(operandAccess, 64, out var ring) && ring.Ring.BlockBits == 0 && ring.Period > 0)
                {
                    at = ring.CellAt;
                    operandPeriod = ring.Period;
                    return true;
                }
                if (wordType != "s32" || !TryResolveProgression(operandAccess.Phase, operandAccess.IndexValue, operandAccess.Order, 256,
                    out long first, out long second, out long third, out long tail, out long last))
                {
                    if (operandAccess.Phase == header &&
                        !definitions.ContainsKey((header, operandAccess.IndexValue)))
                        return TryPeriodicRecurrence(operandAccess, operandBits,
                            ref remainingNodes, ref remainingSamples, ref remainingTransitions, out at, out operandPeriod);
                    return TrySample(operandAccess, operandBits, nesting + 1, out at, out operandPeriod);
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
                operandPeriod = (int)Math.Min(exact, MaximumReplayPeriod + 1L);
                return true;
            }
        }
    }
}
