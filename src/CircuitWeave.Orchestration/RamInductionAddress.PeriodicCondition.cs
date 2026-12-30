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

    private sealed class PredicateBudget(bool allowComparison)
    {
        internal int Remaining = 32;
        internal readonly bool AllowComparison = allowComparison;
        internal (int Selects, int Operations, bool AllowComparison) Operands = (7, 12, false);
    }

    private bool TryGetAffineCondition(RamBankAccess use, out AffineCondition condition, bool allowComparison = true) =>
        TryGetAffineCondition(use, new PredicateBudget(allowComparison), out condition) ||
        TrySampledCondition(use, out condition);

    private bool TryCompositeComparison(RamBankAccess use, RamBankAccess left, RamBankAccess right,
        Func<long, long, bool> compare, PredicateBudget budget, out AffineCondition condition)
    {
        if (TrySampledCondition(use, out condition)) return true;
        // All numeric comparisons inside this Boolean tree share a budget.
        // Predicates of their arms cannot reopen segmented comparison proofs.
        if (!budget.AllowComparison ||
            !TryGetFootprintTree(left, 64, ref budget.Operands, out var x) ||
            !TryGetFootprintTree(right, 64, ref budget.Operands, out var y)) return false;
        condition = new(t => compare(x.CellAt(t), y.CellAt(t)),
            (t, end) => x.BlockEnd(t, y.BlockEnd(t, end)),
            CombinePeriods(x.MaximumWindowPeriod, y.MaximumWindowPeriod));
        return true;
    }

    private bool TrySampledCondition(RamBankAccess use, out AffineCondition condition)
    {
        condition = default;
        // A periodic comparison can have signed operands outside the RAM
        // depth. Only its Boolean result has to fit in the two-entry domain.
        if (!TryGetPeriodicSamples(use, true, out var visits, out int period) || period < 1) return false;
        condition = new(trip => visits(trip) != 0, static (_, end) => end, period);
        return true;
    }

    private bool TryGetAffineCondition(RamBankAccess use, PredicateBudget budget, out AffineCondition condition)
    {
        condition = default;
        int trips = loop.MaximumIterations;
        if (!hasInductionInputs || trips < 1) return false;
        int phase = use.Phase, before = use.Order;
        string value = use.IndexValue;
        bool negate = false;
        while (budget.Remaining-- > 0)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue((phase, value), out var definition))
            {
                if (joins.TryGetValue((phase, value), out var join))
                    return TryPhiCondition(join, use, negate, budget, out condition);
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
                    negate, budget, out condition);
            }
            if (definition.Opcode is "BitwiseAnd" or "BitwiseOr" or "BitwiseXor" &&
                definition.ScalarOperands is [var lhs, var rhs])
            {
                var input = use with { Phase = phase, Order = definition.Order, IndexValue = lhs };
                if (!TryGetAffineCondition(input, budget, out var a) ||
                    !TryGetAffineCondition(input with { IndexValue = rhs }, budget, out var b)) return false;
                condition = new(
                    t => negate ^ (definition.Opcode switch
                    {
                        "BitwiseAnd" => a.At(t) & b.At(t),
                        "BitwiseOr" => a.At(t) | b.At(t),
                        _ => a.At(t) ^ b.At(t)
                    }),
                    (t, end) => a.WindowEnd(t, b.WindowEnd(t, end)), CombinePeriods(a.Period, b.Period));
                return true;
            }
            if (definition.Opcode is not ("Equal" or "NotEqual" or "LessThan" or "LessThanOrEqual" or "GreaterThan" or "GreaterThanOrEqual") ||
                definition.ScalarOperands is not [var left, var right]) return false;
            var leftInput = use with { Phase = phase, Order = definition.Order, IndexValue = left };
            var rightInput = leftInput with { IndexValue = right };
            string? leftType = WordType(phase, left, definition.Order), rightType = WordType(phase, right, definition.Order);
            // Unsigned words cannot use the signed progression and window
            // shortcuts below. Resolve their periodic values as word bits.
            if (leftType == "u32" || rightType == "u32")
                return leftType == "u32" && rightType == "u32" &&
                    (TryUnsignedWindows(leftInput, rightInput, definition.Opcode, negate, out condition) ||
                     TryCompositeComparison(use, leftInput, rightInput,
                         (x, y) => CompareUnsigned(definition.Opcode, x, y) ^ negate, budget, out condition));
            if (leftType != "s32" || rightType != "s32")
            {
                int probe = 32;
                if (definition.Opcode is not ("Equal" or "NotEqual") ||
                    !IsPeriodicBoolean(leftInput, ref probe) ||
                    !TryGetAffineCondition(leftInput, budget, out var firstPredicate) ||
                    !TryGetAffineCondition(rightInput, budget, out var secondPredicate)) return false;
                bool invertEquality = negate ^ (definition.Opcode == "NotEqual");
                condition = new(t => invertEquality ^ (firstPredicate.At(t) == secondPredicate.At(t)),
                    (t, end) => firstPredicate.WindowEnd(t, secondPredicate.WindowEnd(t, end)),
                    CombinePeriods(firstPredicate.Period, secondPredicate.Period));
                return true;
            }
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
                        CombinePeriods(x.Period, y.Period));
                    return true;
                }
                // A signed periodic operand may exceed the bank depth, and
                // its affine partner need not repeat within the period cap.
                if (!boundedLeft && TryMixedComparison(input, other, true, Compare, out condition) ||
                    !boundedRight && TryMixedComparison(other, input, false, Compare, out condition))
                    return true;
                if (!boundedLeft && !boundedRight)
                    return TryCompositeComparison(use, input, other, Compare, budget, out condition);
                var narrow = boundedLeft ? x : y;
                var wide = boundedLeft ? other : input;
                var bounded = boundedLeft ? input : other;
                // Unsegmented nonliteral leaves are certified in [0,63].
                // Literal leaves are allowed to exceed that range in arithmetic.
                if (TryReadWordConstant(bounded.Phase, bounded.IndexValue, bounded.Order, out int literal) &&
                    (literal < 0 || literal >= 64)) return TryCompositeComparison(use, input, other, Compare, budget, out condition);
                if (!TryResolveProgression(wide.Phase, wide.IndexValue, wide.Order, 256,
                    out long f, out long s, out long thirdValue, out long tail, out long last))
                    return TryCompositeComparison(use, input, other, Compare, budget, out condition);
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
                    WindowEnd, CombinePeriods(1, narrow.Period));
                return true;
            }

            bool Compare(long a, long b) => CompareSigned(definition.Opcode, a, b) ^ negate;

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

    // Reinterpreting a signed progression as UInt32 introduces a jump at
    // zero. Within each sign window its order is affine again. The two
    // signs and the sign of their signed difference determine all six
    // comparisons, including an isolated equality at an integer crossing.
    private bool TryUnsignedWindows(RamBankAccess left, RamBankAccess right, string opcode, bool invert,
        out AffineCondition condition)
    {
        condition = default;
        int trips = loop.MaximumIterations;
        bool leftAffine = TryUnsignedOperand(left, out var a);
        bool rightAffine = TryUnsignedOperand(right, out var b);
        if (!leftAffine && !rightAffine) return false;
        if (leftAffine && rightAffine)
        {
            var windows = new ComparisonWindows(trips);
            windows.Cut(a.Tail, a.Step);
            windows.Cut(b.Tail, b.Step);
            windows.Cut(a.Tail - b.Tail, a.Step - b.Step);
            condition = windows.Bind(t => CompareUnsigned(opcode, a.At(t), b.At(t)) ^ invert, 1);
            return true;
        }
        var moving = leftAffine ? a : b;
        if (!TryGetPeriodicSamples(leftAffine ? right : left, false, out var samples, out int period)) return false;
        return TryMixedWindows(samples, period, moving.At, moving.Tail, moving.Step, !leftAffine,
            (x, y) => CompareUnsigned(opcode, x, y) ^ invert, out condition);
    }

    // Store word bits as signed representatives. A continuous signed tail
    // needs at most one sign cut when interpreted as unsigned by the caller.
    private readonly record struct WordProgression(int First, int Second, int Third, long Tail, long Step)
    {
        internal long At(int t) => t switch
        {
            0 => First, 1 => Second, 2 => Third,
            _ => Tail + (t - (long)PrefixLength) * Step
        };
    }

    private bool TryUnsignedOperand(RamBankAccess use, out WordProgression result)
    {
        int remaining = 32;
        long span = Math.Max(0L, loop.MaximumIterations - PrefixLength - 1L);
        return Resolve(use.Phase, use.IndexValue, use.Order, out result);

        bool Resolve(int phase, string value, int limit, out WordProgression word)
        {
            word = default;
            if (--remaining < 0) return false;
            token.ThrowIfCancellationRequested();
            if (TryReadWordConstant(phase, value, limit, out int literal))
            {
                word = new(literal, literal, literal, literal, 0);
                return true;
            }
            if (!definitions.TryGetValue((phase, value), out var node))
                return TryFollowTransfer(ref phase, ref value, ref limit) && Resolve(phase, value, limit, out word);
            if (node.Order >= limit || node.TypeIdentity != "u32" || node.ScalarOperands.IsDefault ||
                node.Bank.HasValue || node.IsWrite) return false;
            if (node.ScalarOperands is [var input])
            {
                if (node.Opcode is "Copy" or "UnaryPlus")
                    return WordType(phase, input, node.Order) == "u32" && Resolve(phase, input, node.Order, out word);
                if (node.Opcode != "Convert" || node.ScalarConversion != "Reinterpret" ||
                    WordType(phase, input, node.Order) != "s32" ||
                    !TryResolveProgression(phase, input, node.Order, 256, out long first, out long second,
                        out long third, out long tail, out long last) ||
                    span > 0 && (last - tail) % span != 0) return false;
                word = new((int)first, (int)second, (int)third, tail, span > 0 ? (last - tail) / span : 0);
                return true;
            }
            if (node.Opcode is not ("Add" or "Subtract" or "Multiply") ||
                node.ScalarOperands is not [var lhs, var rhs] ||
                WordType(phase, lhs, node.Order) != "u32" || WordType(phase, rhs, node.Order) != "u32" ||
                !Resolve(phase, lhs, node.Order, out var a) || !Resolve(phase, rhs, node.Order, out var b) ||
                node.Opcode == "Multiply" && a.Step != 0 && b.Step != 0) return false;

            // These operations are affine modulo 2^32 on the entire tail.
            // Recover a signed lift and reject any later signed wrap.
            int Sample(int t) => ApplyAddressOperation(node.Opcode, (int)a.At(t), (int)b.At(t));
            long start = Sample(PrefixLength);
            long stride = span == 0 ? 0 : Sample(PrefixLength + 1) - start;
            if (start + stride * span is < int.MinValue or > int.MaxValue) return false;
            word = new(Sample(0), Sample(1), Sample(2), start, stride);
            return true;
        }
    }

    private bool TryMixedComparison(RamBankAccess periodic, RamBankAccess affine, bool periodicLeft,
        Func<long, long, bool> compare, out AffineCondition condition)
    {
        condition = default;
        if (!TryResolveProgression(affine.Phase, affine.IndexValue, affine.Order, 256,
                out long first, out long second, out long third, out long tail, out long last) ||
            !TryGetPeriodicSamples(periodic, false, out var cells, out int period) || period < 1)
            return false;
        long intervals = loop.MaximumIterations - (long)PrefixLength - 1;
        if (intervals > 0 && (last - tail) % intervals != 0) return false;
        long step = intervals > 0 ? (last - tail) / intervals : 0;
        long Value(int t) => t switch
        {
            0 => first, 1 => second, 2 => third, _ => tail + (t - (long)PrefixLength) * step
        };
        return TryMixedWindows(cells, period, Value, tail, step, periodicLeft, compare, out condition);
    }

    private bool TryMixedWindows(Func<int, int> samples, int period, Func<int, long> moving,
        long tail, long step, bool periodicLeft, Func<long, long, bool> compare, out AffineCondition condition)
    {
        condition = default;
        // Within each window every residue compares identically on each
        // repetition. The sign cut also covers reinterpretation as UInt32.
        var windows = new ComparisonWindows(loop.MaximumIterations);
        windows.Cut(tail, step);
        int horizon = Math.Min(loop.MaximumIterations, PrefixLength + period);
        for (int i = PrefixLength; step != 0 && i < horizon; i++)
        {
            token.ThrowIfCancellationRequested();
            windows.Cut(tail - samples(i), step);
            // Preserve the original storage bound of two neighbours per
            // table entry plus the sign crossing, even for streamed inputs.
            if (windows.Count > 2 * (MaximumRingPeriod + 1)) return false;
        }
        condition = windows.Bind(t =>
        {
            int sample = samples(t);
            long value = moving(t);
            return periodicLeft ? compare(sample, value) : compare(value, sample);
        }, period);
        return true;
    }

    private sealed class ComparisonWindows(int trips)
    {
        private readonly HashSet<int> boundaries = [];
        internal int Count => boundaries.Count;

        internal void Cut(long initial, long step)
        {
            if (step == 0) return;
            // Keep both neighbours of the real root. Truncation toward
            // zero may add an extra split before a negative crossing.
            long crossing = PrefixLength + (-initial / step);
            if (crossing > PrefixLength && crossing < trips) boundaries.Add((int)crossing);
            if (crossing >= PrefixLength && crossing + 1 < trips) boundaries.Add((int)(crossing + 1));
        }

        internal AffineCondition Bind(Func<int, bool> evaluate, int period)
        {
            int[] stops = boundaries.Append(trips).Order().ToArray();
            return new(evaluate, End, period);

            int End(int t, int horizon)
            {
                if (t < PrefixLength) return Math.Min(t + 1, horizon);
                int next = Array.BinarySearch(stops, t);
                next = next < 0 ? ~next : next + 1;
                return next < stops.Length ? Math.Min(stops[next], horizon) : horizon;
            }
        }
    }

    private bool TryPhiCondition(PhiSource source, RamBankAccess use, bool negate,
        PredicateBudget budget, out AffineCondition condition)
    {
        var input = source.Input(use);
        if (source is not PhiSplit split)
            return TryGetAffineCondition(input, budget, out condition);
        condition = default;
        if (!TryGetAffineCondition(input, budget, out var predicate) ||
            !TryPhiCondition(split.Yes, use, false, budget, out var yes) ||
            !TryPhiCondition(split.No, use, false, budget, out var no)) return false;
        condition = SelectCondition(predicate, yes, no, negate);
        return true;
    }

    private bool TrySelectCondition(RamBankAccess test, RamBankAccess whenTrue, RamBankAccess whenFalse,
        bool negate, PredicateBudget budget, out AffineCondition condition)
    {
        condition = default;
        if (!TryGetAffineCondition(test, budget, out var predicate) ||
            !TryGetAffineCondition(whenTrue, budget, out var onTrue) ||
            !TryGetAffineCondition(whenFalse, budget, out var onFalse)) return false;
        condition = SelectCondition(predicate, onTrue, onFalse, negate);
        return true;
    }

    private static AffineCondition SelectCondition(AffineCondition predicate, AffineCondition onTrue,
        AffineCondition onFalse, bool negate) => new(
            t => negate ^ (predicate.At(t) ? onTrue.At(t) : onFalse.At(t)),
            (t, end) => predicate.WindowEnd(t, onTrue.WindowEnd(t, onFalse.WindowEnd(t, end))),
            CombinePeriods(predicate.Period, CombinePeriods(onTrue.Period, onFalse.Period)));

    private bool IsPeriodicBoolean(RamBankAccess use, ref int remainingNodes)
    {
        int phase = use.Phase, before = use.Order;
        string value = use.IndexValue;
        for (int remaining = 32; remaining > 0 && --remainingNodes >= 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (definitions.TryGetValue((phase, value), out var definition))
                return definition.Order < before && definition.TypeIdentity == "bool";
            if (phase == header) return TryBooleanSeed(value, out _);
            // This only selects the equality resolver. It validates both arms below.
            if (joins.TryGetValue((phase, value), out var source))
            {
                while (source is PhiSplit split) source = split.Yes;
                phase = source.Phase;
                value = source.Value;
                before = int.MaxValue;
                continue;
            }
            if (!TryFollowTransfer(ref phase, ref value, ref before)) return false;
        }
        return false;
    }

    private delegate bool ResolvePeriodicOperand(RamBankAccess use, uint bits,
        [NotNullWhen(true)] out Func<int, int>? valueAt, out int period);

    private bool TryPeriodicPhiCondition(PhiSource source, RamBankAccess use, bool negate,
        ResolvePeriodicOperand resolve, ref int remainingNodes,
        [NotNullWhen(true)] out Func<int, bool>? conditionAt, out int period, int depth = 0)
    {
        conditionAt = null;
        period = 0;
        if (depth >= 32) return false;
        var input = source.Input(use);
        if (source is not PhiSplit split)
            return TryGetPeriodicCondition(input, resolve, ref remainingNodes, out conditionAt, out period, depth + 1);
        if (!TryGetPeriodicCondition(input, resolve, ref remainingNodes, out var test, out int testPeriod, depth + 1) ||
            !TryPeriodicPhiCondition(split.Yes, use, false, resolve, ref remainingNodes, out var yes, out int yesPeriod, depth + 1) ||
            !TryPeriodicPhiCondition(split.No, use, false, resolve, ref remainingNodes, out var no, out int noPeriod, depth + 1)) return false;
        conditionAt = trip => negate ^ (test(trip) ? yes(trip) : no(trip));
        period = CombinePeriods(testPeriod, CombinePeriods(yesPeriod, noPeriod));
        return true;
    }

    private bool TryGetPeriodicCondition(RamBankAccess use, ResolvePeriodicOperand resolve, ref int remainingNodes,
        [NotNullWhen(true)] out Func<int, bool>? conditionAt, out int period, int depth = 0)
    {
        conditionAt = null;
        period = 0;
        if (depth >= 32) return false;
        int phase = use.Phase, before = use.Order;
        string value = use.IndexValue;
        bool negate = false;
        for (int remaining = 32; remaining > 0; remaining--)
        {
            token.ThrowIfCancellationRequested();
            if (--remainingNodes < 0) return false;
            if (!definitions.TryGetValue((phase, value), out var definition))
            {
                if (phase == header && TryBooleanSeed(value, out _))
                {
                    var argument = use with { Phase = phase, Order = before, IndexValue = value };
                    if (!resolve(argument, 1, out var flag, out period)) return false;
                    bool inverted = negate;
                    conditionAt = trip => inverted ^ (flag(trip) != 0);
                    return true;
                }
                if (joins.TryGetValue((phase, value), out var source))
                    return TryPeriodicPhiCondition(source, use, negate, resolve, ref remainingNodes, out conditionAt, out period, depth + 1);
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
            if (definition.Opcode == "Select" && definition.ScalarOperands is [var test, var yes, var no])
            {
                var input = use with { Phase = phase, Order = definition.Order, IndexValue = test };
                if (!TryGetPeriodicCondition(input, resolve, ref remainingNodes, out var testAt, out int testPeriod, depth + 1) ||
                    !TryGetPeriodicCondition(input with { IndexValue = yes }, resolve, ref remainingNodes, out var yesAt, out int yesPeriod, depth + 1) ||
                    !TryGetPeriodicCondition(input with { IndexValue = no }, resolve, ref remainingNodes, out var noAt, out int noPeriod, depth + 1))
                    return false;
                bool selectInvert = negate;
                conditionAt = trip => selectInvert ^ (testAt(trip) ? yesAt(trip) : noAt(trip));
                period = CombinePeriods(testPeriod, CombinePeriods(yesPeriod, noPeriod));
                return true;
            }
            if (definition.Opcode is "BitwiseAnd" or "BitwiseOr" or "BitwiseXor" &&
                definition.ScalarOperands is [var first, var second])
            {
                var input = use with { Phase = phase, Order = definition.Order, IndexValue = first };
                if (!TryGetPeriodicCondition(input, resolve, ref remainingNodes, out var firstAt, out int firstPeriod, depth + 1) ||
                    !TryGetPeriodicCondition(input with { IndexValue = second }, resolve, ref remainingNodes, out var secondAt, out int secondPeriod, depth + 1))
                    return false;
                string op = definition.Opcode;
                bool bitwiseInvert = negate;
                conditionAt = trip => bitwiseInvert ^ (op switch
                {
                    "BitwiseAnd" => firstAt(trip) & secondAt(trip),
                    "BitwiseOr" => firstAt(trip) | secondAt(trip),
                    _ => firstAt(trip) ^ secondAt(trip)
                });
                period = CombinePeriods(firstPeriod, secondPeriod);
                return true;
            }
            if (definition.Opcode is not ("Equal" or "NotEqual" or "LessThan" or "LessThanOrEqual" or
                "GreaterThan" or "GreaterThanOrEqual") || definition.ScalarOperands is not [var left, var right])
                return false;
            var leftUse = use with { Phase = phase, Order = definition.Order, IndexValue = left };
            var rightUse = leftUse with { IndexValue = right };
            if (definition.Opcode is "Equal" or "NotEqual" && IsPeriodicBoolean(leftUse, ref remainingNodes))
            {
                if (!TryGetPeriodicCondition(leftUse, resolve, ref remainingNodes, out var boolLeft, out int boolLeftPeriod, depth + 1) ||
                    !TryGetPeriodicCondition(rightUse, resolve, ref remainingNodes, out var boolRight, out int boolRightPeriod, depth + 1)) return false;
                bool invertEquality = negate ^ (definition.Opcode == "NotEqual");
                conditionAt = trip => invertEquality ^ (boolLeft(trip) == boolRight(trip));
                period = CombinePeriods(boolLeftPeriod, boolRightPeriod);
                return true;
            }
            string? leftType = WordType(phase, left, definition.Order), rightType = WordType(phase, right, definition.Order);
            if (leftType is not ("s32" or "u32") || leftType != rightType) return false;
            if (!resolve(leftUse, uint.MaxValue, out var leftAt, out int leftPeriod) ||
                !resolve(rightUse, uint.MaxValue, out var rightAt, out int rightPeriod)) return false;
            string opcode = definition.Opcode;
            bool invert = negate;
            conditionAt = trip => (leftType == "u32"
                ? CompareUnsigned(opcode, leftAt(trip), rightAt(trip))
                : CompareSigned(opcode, leftAt(trip), rightAt(trip))) ^ invert;
            period = CombinePeriods(leftPeriod, rightPeriod);
            return true;
        }
        return false;
    }

    private static bool CompareSigned(string opcode, long a, long b) => opcode switch
    {
        "Equal" => a == b,
        "NotEqual" => a != b,
        "LessThan" => a < b,
        "LessThanOrEqual" => a <= b,
        "GreaterThan" => a > b,
        "GreaterThanOrEqual" => a >= b,
        _ => throw new InvalidDataException("Unsupported signed comparison.")
    };

    private static bool CompareUnsigned(string opcode, long a, long b) =>
        CompareSigned(opcode, unchecked((uint)a), unchecked((uint)b));
}
