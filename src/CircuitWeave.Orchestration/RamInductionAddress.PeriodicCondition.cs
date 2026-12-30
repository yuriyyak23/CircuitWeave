using System.Diagnostics.CodeAnalysis;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

internal sealed partial class RamInductionAddress
{
    private readonly record struct AffineLeaf(bool First, bool Second, bool Third, bool Outside,
        int Start, int End = int.MaxValue)
    {
        internal bool At(int trip) => trip switch
        {
            0 => First,
            1 => Second,
            2 => Third,
            _ => Outside ^ (trip >= Start && trip < End)
        };

        internal int WindowEnd(int trip, int horizon) =>
            Math.Min(horizon, trip < Start ? Start : trip < End ? End : horizon);
    }

    // Predicates repeat within the intersection of their input windows.
    // This also covers the Boolean Select emitted for pure && and ||.
    private readonly record struct AffineCondition(Func<int, bool> At, Func<int, int, int> WindowEnd, int Period = 1)
    {
        public static implicit operator AffineCondition(AffineLeaf leaf) => new(leaf.At, leaf.WindowEnd);
    }

    private bool TryGetAffineCondition(RamBankAccess use, out AffineCondition condition)
    {
        int budget = 32;
        return TryGetAffineCondition(use, ref budget, out condition);
    }

    private bool TryGetAffineCondition(RamBankAccess use, ref int budget, out AffineCondition condition)
    {
        condition = default;
        int trips = loop.MaximumIterations;
        if (!hasInductionInputs || trips < 1) return false;
        int phase = use.Phase, before = use.Order;
        string value = use.IndexValue;
        bool negate = false;
        while (budget-- > 0)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, value), out var definition))
            {
                if (joins.TryGetValue((phase, value), out var join))
                    return TryPhiCondition(join, use, negate, ref budget, out condition);
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                continue;
            }
            if (definition.Order >= before || definition.TypeIdentity != "bool" || definition.ScalarOperands.IsDefault)
                return false;
            if (definition.Opcode is "Copy" or "LogicalNot" && definition.ScalarOperands is [var copied])
            {
                if (definition.Opcode == "LogicalNot") negate = !negate;
                value = copied;
                before = definition.Order;
                continue;
            }
            if (definition.Opcode == "Constant" && definition.ScalarOperands.Length == 0 &&
                definition.ScalarConstantBits is { } bits && (bits == 0 || bits == 1))
            {
                bool result = (bits == 1) ^ negate;
                condition = new AffineLeaf(result, result, result, result, trips);
                return true;
            }
            if (definition.Opcode == "Select" && definition.ScalarOperands is [var test, var yes, var no])
            {
                var input = use with { Phase = phase, Order = definition.Order, IndexValue = test };
                return TrySelectCondition(input, input with { IndexValue = yes }, input with { IndexValue = no },
                    negate, ref budget, out condition);
            }
            if (definition.Opcode is "BitwiseAnd" or "BitwiseOr" or "BitwiseXor" &&
                definition.ScalarOperands is [var lhs, var rhs])
            {
                var input = use with { Phase = phase, Order = definition.Order, IndexValue = lhs };
                if (!TryGetAffineCondition(input, ref budget, out var a) ||
                    !TryGetAffineCondition(input with { IndexValue = rhs }, ref budget, out var b)) return false;
                condition = new(
                    t => negate ^ (definition.Opcode switch
                    {
                        "BitwiseAnd" => a.At(t) & b.At(t),
                        "BitwiseOr" => a.At(t) | b.At(t),
                        _ => a.At(t) ^ b.At(t)
                    }),
                    (t, end) => a.WindowEnd(t, b.WindowEnd(t, end)), Math.Max(a.Period, b.Period));
                return true;
            }
            if (definition.Opcode is not ("Equal" or "NotEqual" or "LessThan" or "LessThanOrEqual" or "GreaterThan" or "GreaterThanOrEqual") ||
                definition.ScalarOperands is not [var left, var right]) return false;
            if (!TryResolveProgression(phase, left, definition.Order, 256,
                    out long leftFirst, out long leftSecond, out long leftThird, out long leftTail, out long leftLast) ||
                !TryResolveProgression(phase, right, definition.Order, 256,
                    out long rightFirst, out long rightSecond, out long rightThird, out long rightTail, out long rightLast))
            {
                // A masked comparison can alternate inside an affine branch.
                // Keep both operands in absolute trip coordinates across switches.
                var input = use with { Phase = phase, Order = definition.Order, IndexValue = left };
                var other = input with { IndexValue = right };
                bool boundedLeft = TryGetUnsegmentedFootprint(input, 64, out var x);
                bool boundedRight = TryGetUnsegmentedFootprint(other, 64, out var y);
                if (boundedLeft && boundedRight)
                {
                    condition = new(t => Compare(x.CellAt(t), y.CellAt(t)),
                        (t, end) => x.BlockEnd(t, y.BlockEnd(t, end)),
                        Math.Max(1, Math.Max(x.Period, y.Period)));
                    return true;
                }
                if (!boundedLeft && !boundedRight)
                {
                    // Equality also accepts Boolean operands. Both sides must
                    // independently resolve as bool in this same SSA budget.
                    if (definition.Opcode is not ("Equal" or "NotEqual") ||
                        !TryGetAffineCondition(input, ref budget, out var firstPredicate) ||
                        !TryGetAffineCondition(other, ref budget, out var secondPredicate)) return false;
                    bool invertEquality = negate ^ (definition.Opcode == "NotEqual");
                    condition = new(t => invertEquality ^ (firstPredicate.At(t) == secondPredicate.At(t)),
                        (t, end) => firstPredicate.WindowEnd(t, secondPredicate.WindowEnd(t, end)),
                        Math.Max(firstPredicate.Period, secondPredicate.Period));
                    return true;
                }
                var narrow = boundedLeft ? x : y;
                var wide = boundedLeft ? other : input;
                var bounded = boundedLeft ? input : other;
                // Unsegmented nonliteral leaves are certified in [0,63].
                // Literal leaves are allowed to exceed that range in arithmetic.
                if (TryReadConstant(bounded.Phase, bounded.IndexValue, bounded.Order, out long literal) &&
                    (literal < 0 || literal >= 64)) return false;
                if (!TryResolveProgression(wide.Phase, wide.IndexValue, wide.Order, 256,
                    out long f, out long s, out long thirdValue, out long tail, out long last)) return false;
                long span = trips - (long)PrefixLength - 1;
                if (span > 0 && (last - tail) % span != 0) return false;
                long step = span > 0 ? (last - tail) / span : 0;
                long At(int t) => t switch
                {
                    0 => f, 1 => s, 2 => thirdValue, _ => tail + (t - (long)PrefixLength) * step
                };
                int WindowEnd(int t, int end)
                {
                    // Outside the narrow envelope the comparison is constant
                    // until the first possible crossing. Inside, replay at most
                    // 64 visits of the nonstationary signed progression.
                    if (step == 0) return narrow.BlockEnd(t, end);
                    long position = At(t);
                    if (position is >= 0 and < 64) return Math.Min(t + 1, end);
                    if (position < 0 && step < 0 || position >= 64 && step > 0) return end;
                    long gap = position < 0 ? -position : position - 63;
                    return (int)Math.Min(end, t + 1L + (gap - 1) / Math.Abs(step));
                }
                condition = new(t => boundedLeft ? Compare(narrow.CellAt(t), At(t)) : Compare(At(t), narrow.CellAt(t)),
                    WindowEnd, Math.Max(1, narrow.Period));
                return true;
            }

            bool Compare(long a, long b) => (definition.Opcode switch
            {
                "Equal" => a == b,
                "NotEqual" => a != b,
                "LessThan" => a < b,
                "LessThanOrEqual" => a <= b,
                "GreaterThan" => a > b,
                _ => a >= b
            }) ^ negate;

            bool first = Compare(leftFirst, rightFirst), second = Compare(leftSecond, rightSecond),
                third = Compare(leftThird, rightThird);
            if (trips <= PrefixLength)
            {
                condition = new AffineLeaf(first, second, third, third, trips);
                return true;
            }
            bool tailStart = Compare(leftTail, rightTail);
            if (trips == PrefixLength + 1)
            {
                condition = new AffineLeaf(first, second, third, tailStart, trips);
                return true;
            }

            // Signed Int32 endpoints and steps can differ by more than Int32.
            long intervals = trips - (long)PrefixLength - 1;
            long leftDifference = leftLast - leftTail, rightDifference = rightLast - rightTail;
            if (leftDifference % intervals != 0 || rightDifference % intervals != 0) return false;
            long leftStep = leftDifference / intervals, rightStep = rightDifference / intervals;
            if (definition.Opcode is "Equal" or "NotEqual")
            {
                // Equality can be true for exactly one visit even when both
                // endpoints are false. A crossing between visits is no hit.
                long gap = rightTail - leftTail, relativeStep = leftStep - rightStep;
                condition = new AffineLeaf(first, second, third, tailStart, trips);
                if (relativeStep != 0 && gap % relativeStep == 0)
                {
                    long offset = gap / relativeStep;
                    if (offset >= 0 && offset <= intervals)
                    {
                        int hit = PrefixLength + (int)offset;
                        condition = new AffineLeaf(first, second, third, (definition.Opcode == "NotEqual") ^ negate, hit, hit + 1);
                    }
                }
                return true;
            }

            // A relational comparison changes at most once on the tail.
            if (tailStart == Compare(leftLast, rightLast))
            {
                condition = new AffineLeaf(first, second, third, tailStart, trips);
                return true;
            }
            int low = PrefixLength + 1, high = trips - 1;
            while (low < high)
            {
                token.ThrowIfCancellationRequested();
                int middle = low + (high - low) / 2;
                long distance = middle - (long)PrefixLength;
                if (Compare(leftTail + distance * leftStep, rightTail + distance * rightStep) == tailStart)
                    low = middle + 1;
                else high = middle;
            }
            condition = new AffineLeaf(first, second, third, tailStart, low);
            return true;
        }
        return false;
    }

    private bool TryPhiCondition(PhiSource source, RamBankAccess use, bool negate,
        ref int budget, out AffineCondition condition)
    {
        var input = source.Input(use);
        if (source is not PhiSplit split)
            return TryGetAffineCondition(input, ref budget, out condition);
        condition = default;
        if (!TryGetAffineCondition(input, ref budget, out var predicate) ||
            !TryPhiCondition(split.Yes, use, false, ref budget, out var yes) ||
            !TryPhiCondition(split.No, use, false, ref budget, out var no)) return false;
        condition = SelectCondition(predicate, yes, no, negate);
        return true;
    }

    private bool TrySelectCondition(RamBankAccess test, RamBankAccess whenTrue, RamBankAccess whenFalse,
        bool negate, ref int budget, out AffineCondition condition)
    {
        condition = default;
        if (!TryGetAffineCondition(test, ref budget, out var predicate) ||
            !TryGetAffineCondition(whenTrue, ref budget, out var onTrue) ||
            !TryGetAffineCondition(whenFalse, ref budget, out var onFalse)) return false;
        condition = SelectCondition(predicate, onTrue, onFalse, negate);
        return true;
    }

    private static AffineCondition SelectCondition(AffineCondition predicate, AffineCondition onTrue,
        AffineCondition onFalse, bool negate) => new(
            t => negate ^ (predicate.At(t) ? onTrue.At(t) : onFalse.At(t)),
            (t, end) => predicate.WindowEnd(t, onTrue.WindowEnd(t, onFalse.WindowEnd(t, end))),
            Math.Max(predicate.Period, Math.Max(onTrue.Period, onFalse.Period)));

    private delegate bool ResolvePeriodicOperand(RamBankAccess use, uint bits,
        [NotNullWhen(true)] out Func<int, int>? valueAt, out int period);

    private bool TryGetPeriodicCondition(RamBankAccess use, ResolvePeriodicOperand resolve, ref int remainingNodes,
        [NotNullWhen(true)] out Func<int, bool>? conditionAt, out int period)
    {
        conditionAt = null;
        period = 0;
        int phase = use.Phase, before = use.Order;
        string value = use.IndexValue;
        bool negate = false;
        for (int remaining = 32; remaining > 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (--remainingNodes < 0) return false;
            if (!definitions.TryGetValue((phase, value), out var definition))
            {
                if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
                continue;
            }
            if (definition.Order >= before || definition.TypeIdentity != "bool" || definition.ScalarOperands.IsDefault)
                return false;
            if (definition.Opcode is "Copy" or "LogicalNot" && definition.ScalarOperands is [var copied])
            {
                if (definition.Opcode == "LogicalNot") negate = !negate;
                value = copied;
                before = definition.Order;
                continue;
            }
            if (definition.Opcode == "Constant" && definition.ScalarOperands.Length == 0 &&
                definition.ScalarConstantBits is { } bits && (bits == 0 || bits == 1))
            {
                bool result = (bits == 1) ^ negate;
                conditionAt = _ => result;
                period = 1;
                return true;
            }
            if (definition.Opcode is not ("Equal" or "NotEqual" or "LessThan" or "LessThanOrEqual" or
                "GreaterThan" or "GreaterThanOrEqual") || definition.ScalarOperands is not [var left, var right])
                return false;
            var leftUse = use with { Phase = phase, Order = definition.Order, IndexValue = left };
            var rightUse = leftUse with { IndexValue = right };
            if (!resolve(leftUse, uint.MaxValue, out var leftAt, out int leftPeriod) ||
                !resolve(rightUse, uint.MaxValue, out var rightAt, out int rightPeriod)) return false;
            string opcode = definition.Opcode;
            bool invert = negate;
            conditionAt = trip =>
            {
                int a = leftAt(trip), b = rightAt(trip);
                bool comparison = opcode switch
                {
                    "Equal" => a == b,
                    "NotEqual" => a != b,
                    "LessThan" => a < b,
                    "LessThanOrEqual" => a <= b,
                    "GreaterThan" => a > b,
                    _ => a >= b
                };
                return comparison ^ invert;
            };
            period = Math.Max(leftPeriod, rightPeriod);
            return true;
        }
        return false;
    }
}
