using System.Collections.Immutable;
using System.Numerics;

namespace CircuitWeave.Backend.Circt;

/// <summary>Per-read combinational alternatives measured in actual expanded HWIR nodes.</summary>
internal sealed class RomDecisionPlan
{
    // Positive tests are unsigned upper bounds. A negative test encodes
    // the complement of a bit index and selects Low when that bit is zero.
    internal readonly record struct Step(string? Word, int Test, int Low, int High);
    private readonly Dictionary<Step, int> unique = [];
    private readonly List<Step> steps = [];
    private readonly HashSet<int> tests = [];
    internal IReadOnlyList<Step> Steps => steps;
    internal int Root { get; private set; }
    internal string? AddressOpcode { get; private set; }
    internal string? AddressMaskBits { get; private set; }
    internal string? AddressSelectorBits { get; private set; }
    internal int AddressCost { get; private set; }
    internal ulong? AddressMultiplier { get; private set; }
    internal int NodeCount => steps.Count + tests.Sum(test => test > 0 ? 2 : 3)
        + (tests.Any(test => test < 0) ? 1 : 0);

    private int Intern(Step step)
    {
        if (unique.TryGetValue(step, out int index)) return index;
        unique.Add(step, steps.Count);
        steps.Add(step);
        return steps.Count - 1;
    }

    private int Leaf(string bits) => Intern(new(bits, 0, 0, 0));

    private int Branch(int test, int low, int high)
    {
        if (low == high) return low;
        tests.Add(test);
        return Intern(new(null, test, low, high));
    }

    internal static RomDecisionPlan Choose(ImmutableArray<string> words, int addressWidth, int resultWidth,
        bool signedResult)
    {
        if (words.IsDefaultOrEmpty || words.Length > 256 || addressWidth is < 1 or > 64 ||
            resultWidth is < 1 or > 64 || addressWidth < 8 && words.Length > 1 << addressWidth ||
            words.Any(word => word is null || word.Length != resultWidth || word.Any(c => c is not ('0' or '1'))))
            throw new InvalidDataException("Invalid bounded ROM shape or word.");

        string zero = new('0', resultWidth);
        bool full = addressWidth <= 8 && words.Length == 1 << addressWidth;
        List<int> starts = [0];
        for (int i = 1; i < words.Length; i++)
            if (words[i] != words[i - 1]) starts.Add(i);
        if (!full && words[^1] != zero) starts.Add(words.Length);
        var ranges = new RomDecisionPlan();
        int Split(int begin, int end)
        {
            if (begin + 1 == end)
                return ranges.Leaf(starts[begin] == words.Length ? zero : words[starts[begin]]);
            int mid = (begin + end) / 2;
            return ranges.Branch(starts[mid], Split(begin, mid), Split(mid, end));
        }
        ranges.Root = Split(0, starts.Count);
        if (starts.Count == 1) return ranges;

        // Zero-pad only the low-bit domain (at most 256 entries). A separate
        // guard rejects all nonzero high bits, including signed negatives.
        int bits = BitOperations.Log2(BitOperations.RoundUpToPowerOf2((uint)words.Length));
        RomDecisionPlan Bits(bool lowFirst)
        {
            var plan = new RomDecisionPlan();
            int Build(int depth, int address)
            {
                if (depth == bits) return plan.Leaf(address < words.Length ? words[address] : zero);
                int bit = lowFirst ? depth : bits - depth - 1;
                return plan.Branch(~bit, Build(depth + 1, address), Build(depth + 1, address | (1 << bit)));
            }
            int data = Build(0, 0);
            plan.Root = addressWidth == bits ? data : plan.Branch(1 << bits, data, plan.Leaf(zero));
            return plan;
        }

        var best = ranges;
        foreach (bool lowFirst in new[] { false, true })
        {
            var candidate = Bits(lowFirst);
            if (candidate.NodeCount < best.NodeCount) best = candidate;
        }

        // A single width-preserving operation may encode the entire image.
        // Prove the relation for every entry, never by sampling a prefix.
        // Count the literal, operation, conversions, and optional zero guard.
        int cost = 2 + (addressWidth == resultWidth ? 0 : 1) + (signedResult ? 1 : 0) + (full ? 0 : 4);
        if (cost < best.NodeCount)
        {
            ulong mask = ulong.MaxValue >> (64 - resultWidth);
            ulong basis = Convert.ToUInt64(words[0], 2);
            bool add = true, subtract = true, xor = true, orMatches = true;
            ulong retainedBits = basis;
            for (int i = 1; i < words.Length; i++)
            {
                ulong expected = Convert.ToUInt64(words[i], 2);
                add &= (unchecked(basis + (ulong)i) & mask) == expected;
                subtract &= (unchecked(basis - (ulong)i) & mask) == expected;
                xor &= ((basis ^ (ulong)i) & mask) == expected;
                orMatches &= ((basis | (ulong)i) & mask) == expected;
                retainedBits |= expected;
            }
            if (add || subtract || xor || orMatches)
            {
                best.AddressOpcode = add ? "add" : subtract ? "sub" : xor ? "xor" : "or";
                best.AddressCost = cost;
            }
            else if (basis == 0)
            {
                // Every retained bit appears in at least one word. Unobserved bits
                // can be zero because the original unsigned address guards OOB.
                bool matches = true;
                for (int i = 1; i < words.Length && matches; i++)
                    matches = (retainedBits & (ulong)i) == Convert.ToUInt64(words[i], 2);
                if (matches)
                {
                    best.AddressOpcode = "and";
                    best.AddressMaskBits = Convert.ToString(checked((long)retainedBits), 2).PadLeft(resultWidth, '0');
                    best.AddressCost = cost;
                }
            }
        }

        // A non-unit power-of-two stride is equivalent to a shift. Count
        // both its literal and the scaled-index operation before proving it.
        int scaledCost = cost + 2;
        int selectedCost = best.AddressOpcode is null ? best.NodeCount : best.AddressCost;
        if (words.Length > 1 && scaledCost < selectedCost)
        {
            ulong mask = ulong.MaxValue >> (64 - resultWidth);
            ulong basis = Convert.ToUInt64(words[0], 2);
            ulong second = Convert.ToUInt64(words[1], 2);
            // Keep the first proven encoding on a tie, in add/sub/xor order.
            void Consider(string opcode, ulong stride)
            {
                if (best.AddressCost == scaledCost || stride <= 1 || !BitOperations.IsPow2(stride)) return;
                for (int i = 1; i < words.Length; i++)
                {
                    ulong index = unchecked(stride * (ulong)i);
                    ulong value = opcode switch
                    {
                        "add" => unchecked(basis + index),
                        "sub" => unchecked(basis - index),
                        "xor" => basis ^ index,
                        _ => throw new InvalidOperationException("Unsupported ROM address operation.")
                    };
                    if ((value & mask) != Convert.ToUInt64(words[i], 2)) return;
                }
                best.AddressOpcode = opcode;
                best.AddressMultiplier = stride;
                best.AddressCost = scaledCost;
            }
            Consider("add", unchecked(second - basis) & mask);
            Consider("sub", unchecked(basis - second) & mask);
            Consider("xor", basis ^ second);
        }

        // A fixed basis with selected address bits XORed in can encode a
        // periodic image with a nonzero phase. It costs two constants and two
        // operations, so admit it only when strictly cheaper than the winner.
        int maskedCost = cost + 2;
        selectedCost = best.AddressOpcode is null ? best.NodeCount : best.AddressCost;
        if (words.Length > 1 && maskedCost < selectedCost)
        {
            ulong mask = ulong.MaxValue >> (64 - resultWidth);
            ulong basis = Convert.ToUInt64(words[0], 2);
            ulong selector = 0;
            for (int i = 1; i < words.Length; i++)
                selector |= basis ^ Convert.ToUInt64(words[i], 2);
            bool matches = true;
            for (int i = 1; i < words.Length && matches; i++)
            {
                ulong expected = Convert.ToUInt64(words[i], 2);
                matches = ((basis ^ ((ulong)i & selector)) & mask) == expected;
            }
            if (matches)
            {
                best.AddressOpcode = "xor";
                best.AddressSelectorBits = Convert.ToString(unchecked((long)selector), 2)
                    .PadLeft(resultWidth, '0');
                best.AddressCost = maskedCost;
            }
        }

        // A selected address field may occupy different bit positions in the
        // result. Preserve the width of the XOR and prove every table entry.
        int shiftedMaskCost = maskedCost + 2;
        selectedCost = best.AddressOpcode is null ? best.NodeCount : best.AddressCost;
        if (words.Length > 1 && shiftedMaskCost < selectedCost)
        {
            ulong basis = Convert.ToUInt64(words[0], 2);
            var differences = new ulong[words.Length];
            ulong observedBits = 0;
            for (int i = 1; i < words.Length; i++)
            {
                differences[i] = basis ^ Convert.ToUInt64(words[i], 2);
                observedBits |= differences[i];
            }
            int maxShift = Math.Min(resultWidth - 1, BitOperations.TrailingZeroCount(observedBits));
            for (int shift = 1; observedBits != 0 && shift <= maxShift; shift++)
            {
                ulong selector = observedBits >> shift;
                bool matches = true;
                for (int i = 1; i < words.Length && matches; i++)
                    matches = (((ulong)i & selector) << shift) == differences[i];
                if (!matches) continue;

                best.AddressOpcode = "xor";
                best.AddressSelectorBits = Convert.ToString(unchecked((long)selector), 2)
                    .PadLeft(resultWidth, '0');
                best.AddressMultiplier = 1UL << shift;
                best.AddressCost = shiftedMaskCost;
                break;
            }
        }
        return best;
    }
}
