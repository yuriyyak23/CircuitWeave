using System.Numerics;

namespace CircuitWeave.Frontend;

// One resolver per validated block. A bit represents one assignment of at
// most six opaque Boolean SSA values. Never compare guards across iterations.
internal sealed class RamGuardExclusion(Func<string, RamGuardExclusion.Node?> lookup,
    Func<string, int, BigInteger?> literal, Func<string, RamGuardExclusion.Node?> addressNode)
{
    internal readonly record struct Node(int Order, string Opcode, IReadOnlyList<string> Operands,
        BigInteger? ConstantBits)
    {
        internal static Node Word(int order, string opcode, IReadOnlyList<string> operands,
            bool signed, string? conversion) => new(order, opcode switch
            {
                "Convert" when conversion == "Reinterpret" => "Copy",
                "Convert" when conversion is "ZeroExtend" or "SignExtend" => "Widen",
                "ShiftRight" when !signed => "LogicalShiftRight",
                "Divide" => signed ? "SignedDivide" : "UnsignedDivide",
                _ => opcode
            }, operands, null);
    }

    internal bool Disjoint(string? left, int leftOrder, string? right, int rightOrder,
        string leftAddress, string rightAddress) =>
        DisjointCore(left, leftOrder, right, rightOrder, leftAddress, rightAddress, guardOnly: false);

    // Prove mutual exclusion of the predicates alone. Address separation is
    // deliberately unavailable to callers that need a single physical lane.
    internal bool GuardsDisjoint(string left, int leftOrder, string right, int rightOrder) =>
        DisjointCore(left, leftOrder, right, rightOrder, "", "", guardOnly: true);

    private bool DisjointCore(string? left, int leftOrder, string? right, int rightOrder,
        string leftAddress, string rightAddress, bool guardOnly)
    {
        if (!guardOnly && left is null && right is null && (leftAddress == rightAddress ||
            addressNode(leftAddress) is null && addressNode(rightAddress) is null)) return false;
        int remaining = 64, atoms = 0;
        ulong feasible = ulong.MaxValue;
        Dictionary<(string Value, BigInteger Limit), (ulong Less, ulong Greater)>? thresholds = null;
        Dictionary<(string, string), (ulong Less, ulong Greater)>? comparisons = null;
        Dictionary<string, (int Order, ulong Mask)> values = new(StringComparer.Ordinal);
        if (!Resolve(left, leftOrder, out ulong a) || !Resolve(right, rightOrder, out ulong b)) return false;
        if (thresholds is { Count: >= 2 } && comparisons is not null)
        {
            // The pair and either bound may have been visited first. Intersect
            // their outcomes only after resolving both guards in this block.
            foreach (var ((x, y), pair) in comparisons)
            {
                var xy = ThresholdOrder(x, y);
                var yx = ThresholdOrder(y, x);
                feasible &= ~(pair.Less & xy.AtLeast) & ~(pair.Greater & yx.AtLeast);
                feasible &= (~xy.Greater | pair.Greater) & (~yx.Greater | pair.Less);
            }
        }
        if (guardOnly) return (a & b & feasible) == 0;
        int splits = 7, bitBudget = 256;
        Dictionary<(string Id, int Bit), (int Order, ulong Value, ulong Carry)>? bitRows = null;
        return Separate(leftAddress, leftOrder, rightAddress, rightOrder, a & b);

        // An integer strictly above L is at least L+1. A value strictly
        // below H is at most H-1. Compare in BigInteger, including at the
        // endpoints of signed and unsigned 64-bit domains. No new atoms.
        (ulong AtLeast, ulong Greater) ThresholdOrder(string x, string y)
        {
            if (thresholds is not { Count: >= 2 }) return default;
            ulong atLeast = 0, greater = 0;
            foreach (var (lower, lo) in thresholds)
            {
                if (lower.Value != x) continue;
                foreach (var (upper, hi) in thresholds)
                {
                    if (upper.Value != y) continue;
                    ulong bounded = ~lo.Less & ~hi.Greater;
                    ulong oneStrict = bounded & (lo.Greater | hi.Less);
                    ulong bothStrict = lo.Greater & hi.Less;
                    BigInteger gap = upper.Limit - lower.Limit;
                    if (gap < 0) { atLeast |= bounded; greater |= bounded; }
                    else if (gap == 0) { atLeast |= bounded; greater |= oneStrict; }
                    else if (gap == 1) { atLeast |= oneStrict; greater |= bothStrict; }
                    else if (gap == 2) atLeast |= bothStrict;
                }
            }
            return (atLeast, greater);
        }

        // A strict edge anywhere in x <= mid <= y rules out x == y.
        // Use the existing relation rows without allocating extra atoms.
        ulong StrictChain(string x, string y)
        {
            if (comparisons is null || comparisons.Count < 2) return 0;
            ulong proven = 0;
            foreach (var ((first, second), edge) in comparisons)
            {
                if (first != x && second != x) continue;
                string mid = first == x ? second : first;
                if (mid == x || mid == y) continue;
                bool reverse = string.CompareOrdinal(mid, y) > 0;
                if (!comparisons.TryGetValue(reverse ? (y, mid) : (mid, y), out var next)) continue;
                ulong belowMid = first == x ? edge.Less : edge.Greater;
                ulong aboveMid = first == x ? edge.Greater : edge.Less;
                ulong belowY = reverse ? next.Greater : next.Less;
                ulong aboveY = reverse ? next.Less : next.Greater;
                proven |= (belowMid | belowY) & ~(aboveMid | aboveY);
            }
            return proven;
        }

        // A shared predicate can separate addresses even when both effects
        // are live. Every feasible leaf pair must prove distinct cells.
        bool Separate(string x, int beforeX, string y, int beforeY, ulong live)
        {
            if ((live & feasible) == 0) return true;
            if (x == y) return false;
            // A guard may itself establish x != y, even for two unknown
            // addresses. Only reuse the relation for those exact operands.
            var pair = string.CompareOrdinal(x, y) < 0 ? (x, y) : (y, x);
            if (comparisons is not null && comparisons.TryGetValue(pair, out var compared) &&
                (live & feasible & ~(compared.Less | compared.Greater)) == 0) return true;
            live &= ~(StrictChain(x, y) | StrictChain(y, x));
            live &= ~(ThresholdOrder(x, y).Greater | ThresholdOrder(y, x).Greater);
            if ((live & feasible) == 0) return true;
            if (addressNode(x) is { Opcode: "Select" } choice)
            {
                if (splits-- <= 0 || choice.Order >= beforeX ||
                    choice.Operands is not [var test, var yes, var no] ||
                    !Resolve(test, choice.Order, out ulong selected)) return false;
                return Separate(yes, choice.Order, y, beforeY, live & selected) &&
                    Separate(no, choice.Order, y, beforeY, live & ~selected);
            }
            if (addressNode(y) is { Opcode: "Select" }) return Separate(y, beforeY, x, beforeX, live);
            BigInteger? first = literal(x, beforeX), second = literal(y, beforeY);
            if (first.HasValue && second.HasValue) return first != second;
            if (thresholds is not null && (first ?? second) is { } cell)
            {
                string address = first.HasValue ? y : x;
                foreach (var (threshold, relation) in thresholds)
                {
                    if (threshold.Value != address) continue;
                    // Keep only outcomes consistent with the potential collision.
                    live &= cell < threshold.Limit ? relation.Less :
                        cell > threshold.Limit ? relation.Greater : ~(relation.Less | relation.Greater);
                }
            }

            // Equality requires every low bit to agree on the same assignment.
            // Six bits cover the admitted banks. A differing bit is sufficient
            // even when an intermediate Int32 wraps or is outside the bank.
            for (int bit = 0; bit < 6 && (live & feasible) != 0; bit++)
            {
                if (!TryBit(x, beforeX, bit, 0, out ulong xb) ||
                    !TryBit(y, beforeY, bit, 0, out ulong yb)) return false;
                live &= ~(xb ^ yb);
            }
            return (live & feasible) == 0;
        }

        bool TryBit(string id, int before, int bit, int depth, out ulong result)
        {
            result = 0;
            if (--bitBudget < 0 || depth >= 32 || string.IsNullOrWhiteSpace(id)) return false;
            bitRows ??= new();
            if (bitRows.TryGetValue((id, bit), out var prior))
            {
                result = prior.Value;
                return prior.Order < before;
            }
            Node? node = addressNode(id);
            int order = node?.Order ?? -1;
            if (order >= before) return false;
            ulong carry = 0;
            if (literal(id, before) is { } constant)
                result = ((constant >> bit) & BigInteger.One).IsZero ? 0 : ulong.MaxValue;
            // Every non-Boolean scalar extension in this profile preserves
            // the low byte. Higher bits remain opaque without a source width.
            else if (node is { Opcode: "Widen", Operands: [var narrow] } && bit < 8)
            {
                if (!TryBit(narrow, order, bit, depth + 1, out result)) return false;
            }
            else if (node is { Opcode: "Copy" or "UnaryPlus" or "OnesComplement", Operands: [var source] } unary)
            {
                if (!TryBit(source, order, bit, depth + 1, out result)) return false;
                if (unary.Opcode == "OnesComplement") result = ~result;
            }
            else if (node is { Opcode: "Select", Operands: [var test, var yes, var no] })
            {
                if (!Resolve(test, order, out ulong select) ||
                    !TryBit(yes, order, bit, depth + 1, out ulong onTrue) ||
                    !TryBit(no, order, bit, depth + 1, out ulong onFalse)) return false;
                result = (select & onTrue) | (~select & onFalse);
            }
            else if (node is { Opcode: "ShiftLeft" or "ShiftRight" or "LogicalShiftRight",
                Operands: [var input, var count] } shift)
            {
                if (literal(count, order) is { } amount)
                {
                    if (!ShiftedBit(shift.Opcode, input, order, bit, (int)(amount & 31), depth, out result))
                        return false;
                }
                else
                {
                    // Partition assignments by the five count bits. Address
                    // and count can depend on the very same SSA value.
                    Span<ulong> counts = stackalloc ulong[5];
                    for (int i = 0; i < counts.Length; i++)
                        if (!TryBit(count, order, i, depth + 1, out counts[i])) return false;
                    for (int distance = 0; distance < 32; distance++)
                    {
                        ulong enabled = ulong.MaxValue;
                        for (int i = 0; i < counts.Length; i++)
                            enabled &= (distance & (1 << i)) == 0 ? ~counts[i] : counts[i];
                        if (enabled == 0) continue;
                        if (!ShiftedBit(shift.Opcode, input, order, bit, distance, depth, out ulong shifted))
                            return false;
                        result |= shifted & enabled;
                    }
                }
            }
            else if (node is { Opcode: "SignedDivide" or "UnsignedDivide", Operands: [var dividend, var divisor] } division &&
                literal(divisor, order) is { } denominator && denominator != -1 &&
                BigInteger.Abs(denominator).IsPowerOfTwo && BigInteger.Abs(denominator) <= (BigInteger.One << 31))
            {
                bool signed = division.Opcode == "SignedDivide";
                bool negative = denominator.Sign < 0;
                if (!signed && negative) return false;
                int distance = BitOperations.TrailingZeroCount((uint)BigInteger.Abs(denominator));
                if (!ShiftedBit(signed ? "ShiftRight" : "LogicalShiftRight", dividend, order,
                        bit, distance, depth, out ulong quotient)) return false;
                if (!signed || distance == 0) result = quotient;
                else
                {
                    // Arithmetic shift rounds down. Truncation toward zero adds
                    // one exactly for a negative input with a nonzero remainder.
                    // Negating that sum gives ~quotient + (1 - correction).
                    ulong incoming;
                    if (bit == 0)
                    {
                        if (!TryBit(dividend, order, 31, depth + 1, out ulong sign)) return false;
                        ulong discarded = 0;
                        for (int i = 0; i < distance && (sign & ~discarded) != 0; i++)
                        {
                            if (!TryBit(dividend, order, i, depth + 1, out ulong digit)) return false;
                            discarded |= digit;
                        }
                        incoming = sign & discarded;
                        if (negative) incoming = ~incoming;
                    }
                    else
                    {
                        if (!TryBit(id, before, bit - 1, depth + 1, out _)) return false;
                        incoming = bitRows[(id, bit - 1)].Carry;
                    }
                    if (negative) quotient = ~quotient;
                    result = quotient ^ incoming;
                    carry = quotient & incoming;
                }
            }
            else if (node is { Opcode: "Multiply", Operands: [var factor, var multiplier] } && bit < 6)
            {
                // Add shifted rows modulo 2^(bit+1). All 64 assignments use
                // the same SSA bit cache, including repeated factors.
                Span<ulong> product = stackalloc ulong[6];
                product.Clear();
                for (int i = 0; i <= bit; i++)
                {
                    if (!TryBit(multiplier, order, i, depth + 1, out ulong enabled)) return false;
                    if (enabled == 0) continue;
                    ulong incoming = 0;
                    for (int j = i; j <= bit; j++)
                    {
                        if (!TryBit(factor, order, j - i, depth + 1, out ulong digit)) return false;
                        ulong row = digit & enabled;
                        ulong sum = product[j] ^ row;
                        ulong next = (product[j] & row) | (sum & incoming);
                        product[j] = sum ^ incoming;
                        incoming = next;
                    }
                }
                result = product[bit];
            }
            else if (node is { Opcode: "BitwiseAnd" or "BitwiseOr" or "BitwiseXor", Operands: [var x, var y] } binary)
            {
                // A fixed zero in AND or one in OR hides the other input.
                if (literal(y, order).HasValue) (x, y) = (y, x);
                if (!TryBit(x, order, bit, depth + 1, out ulong l)) return false;
                if (binary.Opcode == "BitwiseAnd" && l == 0 ||
                    binary.Opcode == "BitwiseOr" && l == ulong.MaxValue) result = l;
                else
                {
                    if (!TryBit(y, order, bit, depth + 1, out ulong r)) return false;
                    result = binary.Opcode switch
                    {
                        "BitwiseAnd" => l & r,
                        "BitwiseOr" => l | r,
                        _ => l ^ r
                    };
                }
            }
            else if (node is { Opcode: "Add" or "Subtract" or "Negate" } arithmetic)
            {
                ulong l = 0, r;
                if (arithmetic.Opcode == "Negate")
                {
                    if (arithmetic.Operands is not [var argument] ||
                        !TryBit(argument, order, bit, depth + 1, out r)) return false;
                }
                else if (arithmetic.Operands is not [var lhs, var rhs] ||
                    !TryBit(lhs, order, bit, depth + 1, out l) ||
                    !TryBit(rhs, order, bit, depth + 1, out r)) return false;
                // Two's complement subtraction adds the complemented
                // right operand and seeds the low carry with one.
                bool subtract = arithmetic.Opcode != "Add";
                if (subtract) r = ~r;
                ulong incoming = subtract ? ulong.MaxValue : 0;
                if (bit > 0)
                {
                    if (!TryBit(id, before, bit - 1, depth + 1, out _)) return false;
                    incoming = bitRows[(id, bit - 1)].Carry;
                }
                result = l ^ r ^ incoming;
                carry = (l & r) | ((l ^ r) & incoming);
            }
            else
            {
                // Unknown input bits are independent except for repeated
                // uses of the same bit of the same phase-local SSA value.
                if (atoms == 6) return false;
                result = Atom(atoms++);
            }
            bitRows.Add((id, bit), (order, result, carry));
            // Equality in a guard forces the corresponding address bits
            // to agree. Unequal high bits may still distinguish two words
            // with identical low bits, so the converse is never assumed.
            if (thresholds is not null)
                foreach (var (threshold, relation) in thresholds)
                {
                    if (threshold.Value != id) continue;
                    bool set = !((threshold.Limit >> bit) & BigInteger.One).IsZero;
                    feasible &= relation.Less | relation.Greater | (set ? result : ~result);
                }
            if (comparisons is not null)
                foreach (var ((first, second), relation) in comparisons)
                {
                    string? other = id == first ? second : id == second ? first : null;
                    if (other is not null && bitRows.TryGetValue((other, bit), out var partner))
                        feasible &= relation.Less | relation.Greater | ~(result ^ partner.Value);
                }
            return true;
        }

        bool ShiftedBit(string opcode, string input, int order, int bit, int distance, int depth, out ulong result)
        {
            result = 0;
            int from = opcode == "ShiftLeft" ? bit - distance : bit + distance;
            if (from < 0 || from > 31 && opcode == "LogicalShiftRight") return true;
            return TryBit(input, order, Math.Min(31, from), depth + 1, out result);
        }

        bool AllocateRelation(out (ulong Less, ulong Greater) relation)
        {
            relation = default;
            if (atoms > 4) return false;
            ulong lt = Atom(atoms++);
            relation = (lt, ~lt & Atom(atoms++));
            return true;
        }

        bool Resolve(string? id, int before, out ulong result)
        {
            result = ulong.MaxValue;
            if (id is null) return true;
            if (string.IsNullOrWhiteSpace(id) || --remaining < 0) return false;
            if (values.TryGetValue(id, out var cached))
            {
                result = cached.Mask;
                return cached.Order < before;
            }
            Node? definition = lookup(id);
            int order = definition?.Order ?? -1;
            if (order >= before) return false;
            if (definition is { Opcode: "Constant", Operands.Count: 0, ConstantBits: { } bits })
            {
                if (bits != 0 && bits != 1) return false;
                result = bits.IsZero ? 0 : ulong.MaxValue;
            }
            else if (definition is { Opcode: "Copy" or "LogicalNot", Operands: [var operand] } unary)
            {
                if (!Resolve(operand, order, out result)) return false;
                if (unary.Opcode == "LogicalNot") result = ~result;
            }
            else if (definition is { Opcode: "Select", Operands: [var test, var yes, var no] })
            {
                if (!Resolve(test, order, out ulong predicate) ||
                    !Resolve(yes, order, out ulong whenTrue) || !Resolve(no, order, out ulong whenFalse)) return false;
                result = (predicate & whenTrue) | (~predicate & whenFalse);
            }
            else if (definition is { Operands: [var x, var y] } binary &&
                (binary.Opcode is "BitwiseAnd" or "BitwiseOr" or "BitwiseXor" ||
                 binary.Opcode is "Equal" or "NotEqual" && lookup(x) is not null && lookup(y) is not null))
            {
                if (!Resolve(x, order, out ulong first) || !Resolve(y, order, out ulong second)) return false;
                result = binary.Opcode switch
                {
                    "BitwiseAnd" => first & second,
                    "BitwiseOr" => first | second,
                    "Equal" => ~(first ^ second),
                    _ => first ^ second
                };
            }
            else if (definition is { Opcode: "Equal" or "NotEqual" or "LessThan" or "LessThanOrEqual" or
                "GreaterThan" or "GreaterThanOrEqual", Operands: [var lhs, var rhs] } comparison)
            {
                if (string.IsNullOrWhiteSpace(lhs) || string.IsNullOrWhiteSpace(rhs)) return false;
                // The admitted scalar domain is totally ordered. Encode all
                // three outcomes for this exact SSA pair, without correlating
                // comparisons involving a different value or a later read.
                BigInteger? l = literal(lhs, order), r = literal(rhs, order);
                ulong less, greater;
                if (l is { } firstValue && r is { } secondValue)
                {
                    less = firstValue < secondValue ? ulong.MaxValue : 0;
                    greater = firstValue > secondValue ? ulong.MaxValue : 0;
                }
                else if (l.HasValue || r.HasValue)
                {
                    var key = (Value: l.HasValue ? rhs : lhs, Limit: l ?? r!.Value);
                    thresholds ??= new();
                    if (!thresholds.TryGetValue(key, out var relation))
                    {
                        if (!AllocateRelation(out relation)) return false;
                        foreach (var (prior, previous) in thresholds)
                        {
                            if (prior.Value != key.Value) continue;
                            // No integer lies strictly between adjacent thresholds.
                            var (low, high) = prior.Limit < key.Limit ? (previous, relation) : (relation, previous);
                            feasible &= low.Greater | high.Less;
                            if (BigInteger.Abs(prior.Limit - key.Limit).IsOne)
                                feasible &= ~(low.Greater & high.Less);
                        }
                        thresholds.Add(key, relation);
                    }
                    (less, greater) = relation;
                    if (l.HasValue) (less, greater) = (greater, less);
                }
                else
                {
                    bool swap = string.CompareOrdinal(lhs, rhs) > 0;
                    var key = swap ? (rhs, lhs) : (lhs, rhs);
                    comparisons ??= new();
                    if (!comparisons.TryGetValue(key, out var relation))
                    {
                        if (lhs != rhs && !AllocateRelation(out relation)) return false;
                        // If all three pair comparisons are present, this
                        // edge must agree with either strict two-edge path.
                        if (lhs != rhs)
                        {
                            feasible &= ~StrictChain(key.Item1, key.Item2) | relation.Less;
                            feasible &= ~StrictChain(key.Item2, key.Item1) | relation.Greater;
                        }
                        comparisons.Add(key, relation);
                    }
                    (less, greater) = relation;
                    if (swap) (less, greater) = (greater, less);
                }
                result = comparison.Opcode switch
                {
                    "Equal" => ~(less | greater),
                    "NotEqual" => less | greater,
                    "LessThan" => less,
                    "GreaterThan" => greater,
                    "LessThanOrEqual" => ~greater,
                    _ => ~less
                };
            }
            else
            {
                if (atoms == 6) return false;
                result = Atom(atoms++);
            }
            values.Add(id, (order, result));
            return true;
        }
    }

    internal static BigInteger? DecodeLiteral(BigInteger? bits, int width, bool signed)
    {
        if (width is not (8 or 16 or 32 or 64) || bits is not { } word ||
            word.Sign < 0 || word >= (BigInteger.One << width)) return null;
        return signed && word >= (BigInteger.One << (width - 1)) ? word - (BigInteger.One << width) : word;
    }

    private static ulong Atom(int ordinal) => ordinal switch
    {
        0 => 0xAAAAAAAAAAAAAAAAUL,
        1 => 0xCCCCCCCCCCCCCCCCUL,
        2 => 0xF0F0F0F0F0F0F0F0UL,
        3 => 0xFF00FF00FF00FF00UL,
        4 => 0xFFFF0000FFFF0000UL,
        5 => 0xFFFFFFFF00000000UL,
        _ => throw new ArgumentOutOfRangeException(nameof(ordinal))
    };
}
