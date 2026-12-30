using System.Numerics;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

internal sealed partial class RamInductionAddress
{
    private readonly record struct AddressView(string Root, uint Copied, uint Flipped);
    private readonly Dictionary<(int Phase, int Order, int Depth), AddressView?> phaseViews = [];
    private readonly Dictionary<(int Phase, string Value, int Before), WordBits> knownWords = [];

    // Two addresses can visit exactly the same set of cells and still
    // disagree on every simultaneous use of a shared SSA word.
    private bool OppositeAddressBits(RamBankAccess left, RamBankAccess right, int depth)
    {
        if (View(left) is not { } a || View(right) is not { } b || a.Root != b.Root) return false;
        return ((a.Flipped ^ b.Flipped) & a.Copied & b.Copied) != 0;

        AddressView? View(RamBankAccess use)
        {
            var key = (use.Phase, use.Order, depth);
            if (!phaseViews.TryGetValue(key, out var view))
            {
                var bits = KnownBits(use.Phase, use.IndexValue, use.Order);
                view = ~bits.Zero < (uint)depth ? TraceAddressView(use) : null;
                phaseViews.Add(key, view);
            }
            return view;
        }
    }

    private AddressView? TraceAddressView(RamBankAccess use)
    {
        string value = use.IndexValue;
        int before = use.Order;
        uint copied = 63, flipped = 0;
        for (int i = 0; i < 32 && copied != 0; i++)
        {
            token.ThrowIfCancellationRequested();
            if (WordType(use.Phase, value, before) is not ("s32" or "u32")) return null;
            AddressView current = new(value, copied, flipped);
            if (!definitions.TryGetValue((use.Phase, value), out var node) || node.ScalarOperands.IsDefault)
                return current;
            before = node.Order;
            if (node.ScalarOperands is [var unary])
            {
                if (node.Opcode == "Convert" && node.ScalarConversion == "Reinterpret" &&
                    WordType(use.Phase, unary, before) == (node.TypeIdentity == "s32" ? "u32" : "s32"))
                {
                    value = unary;
                    continue;
                }
                if (WordType(use.Phase, unary, before) != node.TypeIdentity) return current;
                if (node.Opcode == "OnesComplement") flipped ^= copied;
                else if (node.Opcode is not ("Copy" or "UnaryPlus")) return current;
                value = unary;
                continue;
            }
            if (node.ScalarOperands is not [var lhs, var rhs] ||
                WordType(use.Phase, lhs, before) != node.TypeIdentity ||
                WordType(use.Phase, rhs, before) != node.TypeIdentity) return current;
            if (TryReadWordConstant(use.Phase, rhs, before, out int literal)) value = lhs;
            else if (node.Opcode != "Subtract" && TryReadWordConstant(use.Phase, lhs, before, out literal))
                value = rhs;
            else return current;
            uint mask = unchecked((uint)literal);
            switch (node.Opcode)
            {
                case "BitwiseAnd": copied &= mask; break;
                case "BitwiseOr": copied &= ~mask; break;
                case "BitwiseXor": flipped ^= mask; break;
                case "Add" or "Subtract":
                    // No carry or borrow reaches the lowest set bit of the
                    // literal. That bit toggles and all lower bits pass through.
                    uint toggle = mask & unchecked(0u - mask);
                    copied &= toggle | unchecked(toggle - 1u);
                    flipped ^= toggle;
                    break;
                default: return current;
            }
        }
        return null;
    }

    // Unknown data may change on every visit. These bits constrain possible
    // cells, never the order or the frequency in which those cells are used.
    private readonly record struct WordBits(uint Zero, uint One, ulong Alternatives = 0)
    {
        internal static WordBits Literal(uint value) => new(~value, value);
        // A union of two bit patterns can lose correlations between low bits.
        // Track residues modulo 64 separately from the high-bit range proof.
        internal ulong Residues
        {
            get
            {
                if (Alternatives != 0) return Alternatives;
                uint free = ~(Zero | One) & 63;
                ulong cells = 1UL << (int)(One & 63);
                while (free != 0)
                {
                    int delta = 1 << BitOperations.TrailingZeroCount(free);
                    cells |= cells << delta;
                    free &= free - 1;
                }
                return cells;
            }
        }

        internal WordBits Common(WordBits other) =>
            new(Zero & other.Zero, One & other.One, Residues | other.Residues);
        internal uint ShiftCounts
        {
            get
            {
                ulong residues = Residues;
                return unchecked((uint)(residues | (residues >> 32)));
            }
        }
        internal WordBits Invert() => Combine("BitwiseXor", Literal(uint.MaxValue), new(One, Zero));
        internal WordBits Negate() => Literal(0).Combine("Subtract", this, Literal(0).Sum(Invert(), true));

        internal WordBits Combine(string op, WordBits other, WordBits result)
        {
            if (Alternatives == 0 && other.Alternatives == 0) return result;
            ulong xs = Residues, ys = other.Residues;
            if (BitOperations.PopCount(xs) * BitOperations.PopCount(ys) > 64) return result;
            ulong union = 0;
            uint zeros = 63, ones = 63;
            for (; xs != 0; xs &= xs - 1)
                for (ulong rest = ys; rest != 0; rest &= rest - 1)
                {
                    int low = ApplyAddressOperation(op, BitOperations.TrailingZeroCount(xs),
                        BitOperations.TrailingZeroCount(rest)) & 63;
                    union |= 1UL << low;
                    zeros &= ~(uint)low;
                    ones &= (uint)low;
                }
            return new(result.Zero | zeros, result.One | ones, union);
        }
        internal int TrailingZeros => BitOperations.TrailingZeroCount(~Zero);

        internal WordBits Sum(WordBits other, bool carryIn)
        {
            uint zeros = 0, ones = 0;
            int minCarry = carryIn ? 1 : 0, maxCarry = minCarry;
            for (uint bit = 1; bit != 0; bit <<= 1)
            {
                int min = minCarry + ((One & bit) == 0 ? 0 : 1) + ((other.One & bit) == 0 ? 0 : 1);
                int max = maxCarry + ((Zero & bit) == 0 ? 1 : 0) + ((other.Zero & bit) == 0 ? 1 : 0);
                if (min == max)
                {
                    if ((min & 1) == 0) zeros |= bit;
                    else ones |= bit;
                }
                minCarry = min >> 1;
                maxCarry = max >> 1;
            }
            return new(zeros, ones);
        }

        internal WordBits Product(WordBits other)
        {
            // The first unknown partial product cannot affect lower bits.
            int width = Math.Min(32, Math.Min(
                BitOperations.TrailingZeroCount(~(Zero | One)) + other.TrailingZeros,
                BitOperations.TrailingZeroCount(~(other.Zero | other.One)) + TrailingZeros));
            uint low = width == 32 ? uint.MaxValue : (1u << width) - 1;
            uint value = unchecked(One * other.One);
            return new(~value & low, value & low);
        }

        internal WordBits Shift(string op, WordBits counts)
        {
            WordBits? result = null;
            uint allowed = counts.ShiftCounts;
            for (int n = 0; n < 32; n++)
            {
                if ((allowed & (1u << n)) == 0) continue;
                // Shift the smallest and largest bit patterns, including the
                // replicated sign bit for an arithmetic right shift.
                uint min = unchecked((uint)ApplyAddressOperation(op, (int)One, n));
                uint max = unchecked((uint)ApplyAddressOperation(op, (int)~Zero, n));
                WordBits sample = new(~max, min);
                result = result?.Common(sample) ?? sample;
            }
            WordBits bits = result ?? default;
            return op == "ShiftLeft" ? Combine(op, counts, bits) : bits;
        }
    }

    private (uint Left, uint Right) OperandDemands(string opcode, RamBankAccess left, RamBankAccess right, uint observed)
    {
        if (opcode is not ("Multiply" or "BitwiseAnd" or "BitwiseOr") || observed == 0)
            return (observed, observed);
        WordBits a = KnownBits(left.Phase, left.IndexValue, left.Order);
        WordBits b = KnownBits(right.Phase, right.IndexValue, right.Order);
        if (opcode == "Multiply")
        {
            int width = 32 - BitOperations.LeadingZeroCount(observed);
            int leftWidth = Math.Max(0, width - b.TrailingZeros);
            // If both factors have many low zeros, keep enough on at least
            // one side to make the product of the discarded parts vanish.
            int rightWidth = Math.Max(width - leftWidth, width - a.TrailingZeros);
            static uint Mask(int n) => n == 32 ? uint.MaxValue : (1u << n) - 1;
            return (Mask(leftWidth), Mask(rightWidth));
        }
        // A forcing bit (zero for AND, one for OR) must survive on one
        // operand even if both operands prove it independently.
        uint forceA = opcode == "BitwiseAnd" ? a.Zero : a.One;
        uint forceB = opcode == "BitwiseAnd" ? b.Zero : b.One;
        return (observed & ~forceB, observed & (~forceA | forceB));
    }

    private uint ShiftDemand(string opcode, RamBankAccess count, uint observed)
    {
        uint allowed = KnownBits(count.Phase, count.IndexValue, count.Order).ShiftCounts;
        uint demand = 0;
        for (int n = 0; n < 32; n++)
        {
            if ((allowed & (1u << n)) == 0) continue;
            demand |= opcode == "ShiftLeft" ? observed >> n : observed << n;
            if (opcode == "ShiftRight" && (observed & ~(uint.MaxValue >> n)) != 0)
                demand |= 1u << 31;
        }
        return demand;
    }

    private ulong PossibleCells(RamBankAccess access, int depth)
    {
        WordBits bits = KnownBits(access.Phase, access.IndexValue, access.Order);
        if (~bits.Zero >= 64 || (bits.One & bits.Zero) != 0) return ulong.MaxValue;
        ulong cells = bits.Residues;
        return depth < 64 && (cells >> depth) != 0 ? ulong.MaxValue : cells;
    }

    private WordBits KnownBits(int phase, string value, int before)
    {
        token.ThrowIfCancellationRequested();
        var key = (phase, value, before);
        if (knownWords.TryGetValue(key, out var cached)) return cached;
        int remaining = 128;
        WordBits result = Visit(phase, value, before, 0);
        // Cache complete queries only. A subtree may have run out of visits
        // because of the order in which its siblings were inspected.
        if (knownWords.Count < 4096) knownWords.Add(key, result);
        return result;

        WordBits Join(PhiSource source, int depth)
        {
            if (--remaining < 0 || depth >= 32) return default;
            if (source is PhiSplit split)
                return Join(split.Yes, depth + 1).Common(Join(split.No, depth + 1));
            if (source is not PhiLeaf leaf) return default;
            var edge = leaf.Edge;
            if (definitions.TryGetValue((edge.ProducerPhase, edge.IncomingValueId), out var node)
                ? edge.ProducerOrder != node.Order : edge.ProducerOrder.HasValue) return default;
            return Visit(edge.ProducerPhase, edge.IncomingValueId, int.MaxValue, depth + 1);
        }

        WordBits Visit(int at, string id, int limit, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (--remaining < 0 || depth >= 32) return default;
            if (!definitions.TryGetValue((at, id), out var node))
            {
                // A header seed is not an invariant of the recurrence.
                if (at == header) return default;
                if (joins.TryGetValue((at, id), out var join)) return Join(join, depth + 1);
                return TryFollowTransfer(ref at, ref id, ref limit) ? Visit(at, id, limit, depth + 1) : default;
            }
            if (node.Order >= limit || node.TypeIdentity is not ("s32" or "u32") ||
                node.ScalarOperands.IsDefault) return default;
            if (node.Opcode == "Constant" && node.ScalarOperands.IsEmpty &&
                node.ScalarConstantBits is { } bits && bits >= 0 && bits <= uint.MaxValue)
                return WordBits.Literal((uint)bits);
            if (TryNarrowWord(at, node, uint.MaxValue, out var low))
            {
                WordBits input = Visit(low.Phase, low.Input, low.Order, depth + 1);
                uint min = unchecked((uint)ApplyAddressOperation(low.Operation, (int)input.One, low.Width));
                uint max = unchecked((uint)ApplyAddressOperation(low.Operation, (int)~input.Zero, low.Width));
                return new(~max, min, input.Alternatives);
            }
            WordBits Read(string operand) => Visit(at, operand, node.Order, depth + 1);
            bool Matches(string operand) => WordType(at, operand, node.Order) == node.TypeIdentity;
            if (node.ScalarOperands is [var unary])
            {
                if (node.Opcode == "Convert" && node.ScalarConversion == "Reinterpret" &&
                    WordType(at, unary, node.Order) == (node.TypeIdentity == "s32" ? "u32" : "s32"))
                    return Read(unary);
                if (!Matches(unary)) return default;
                return node.Opcode switch
                {
                    "Copy" or "UnaryPlus" => Read(unary),
                    "OnesComplement" => Read(unary).Invert(),
                    "Negate" => Read(unary).Negate(),
                    _ => default
                };
            }
            if (node.Opcode == "Select" && node.ScalarOperands is [_, var yes, var no] &&
                Matches(yes) && Matches(no)) return Read(yes).Common(Read(no));
            if (node.ScalarOperands is not [var lhs, var rhs] || !Matches(lhs)) return default;
            bool shift = node.Opcode is "ShiftLeft" or "ShiftRight";
            if (shift ? WordType(at, rhs, node.Order) != "s32" : !Matches(rhs)) return default;
            WordBits a = Read(lhs), b = Read(rhs);
            WordBits computed = node.Opcode switch
            {
                "BitwiseAnd" => new(a.Zero | b.Zero, a.One & b.One),
                "BitwiseOr" => new(a.Zero & b.Zero, a.One | b.One),
                "BitwiseXor" => new((a.Zero & b.Zero) | (a.One & b.One), (a.One & b.Zero) | (a.Zero & b.One)),
                "Add" => a.Sum(b, false),
                "Subtract" => a.Sum(b.Invert(), true),
                "Multiply" => a.Product(b),
                "ShiftLeft" => a.Shift("ShiftLeft", b),
                "ShiftRight" => a.Shift(node.TypeIdentity == "u32" ? "LogicalShiftRight" : "ShiftRight", b),
                _ => default
            };
            return node.Opcode is "Add" or "Subtract" or "Multiply" or "BitwiseAnd" or "BitwiseOr" or "BitwiseXor"
                ? a.Combine(node.Opcode, b, computed) : computed;
        }
    }
}
