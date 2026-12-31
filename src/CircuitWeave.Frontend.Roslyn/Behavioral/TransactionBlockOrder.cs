using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// Evaluate a checked address tree on a joint assignment, so repeated
// occurrences of an input cannot silently choose different values.
internal sealed class TransactionCellExpression(
    TransactionCellExpression.Evaluator evaluate, IReadOnlyList<(int Id, int Width, bool Signed)> sources,
    int budget, int prefixBudget, CancellationToken token)
{
    internal const int MaxSources = 6;
    internal delegate Int128? Evaluator(ReadOnlySpan<Int128> ranks);
    internal IReadOnlyList<(int Id, int Width, bool Signed)> Sources { get; } = sources;
    internal int Remaining { get; private set; } = budget;
    internal int RemainingPrefixes { get; private set; } = prefixBudget;

    internal bool Include(ReadOnlySpan<Int128> ranks, int depth, ref ulong cells)
    {
        if (Remaining <= 0) return false;
        if ((Remaining-- & 63) == 0) token.ThrowIfCancellationRequested();
        if (evaluate(ranks) is not Int128 cell || cell < 0 || cell >= depth) return false;
        cells |= 1UL << (int)cell;
        return true;
    }

    internal bool Project(ReadOnlySpan<int> slots, int constrainedSlots,
        ReadOnlySpan<(int From, int To, Int128 Weight)> edges,
        ReadOnlySpan<Int128> lower, ReadOnlySpan<Int128> ceiling, int depth, ref ulong cells)
    {
        // Independent inputs multiply the minimum required work. Divide the
        // budget instead of multiplying domains that may each span 64 bits.
        Int128 capacity = Remaining, widest = 1;
        foreach (int slot in slots)
        {
            Int128 size = ceiling[slot] - lower[slot] + 1;
            if (size <= 0) return false;
            if (slot >= constrainedSlots) capacity /= size;
            else widest = Int128.Max(widest, size);
            if (widest > capacity) return false;
        }

        // Bound j - i for all pairs, including paths through guard-only slots.
        int n = lower.Length;
        Span<Int128> bounds = stackalloc Int128[(MaxSources + 1) * (MaxSources + 1)];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                bounds[i * n + j] = i == j ? 0 : lower[j] - ceiling[i];
        foreach (var (from, to, weight) in edges)
            bounds[from * n + to] = Int128.Max(bounds[from * n + to], weight);
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    bounds[i * n + j] = Int128.Max(bounds[i * n + j], bounds[i * n + k] + bounds[k * n + j]);

        Span<Int128> ranks = stackalloc Int128[MaxSources];
        return Visit(slots, bounds, n, ranks[..slots.Length], 0, depth, ref cells);
    }

    private bool Visit(ReadOnlySpan<int> slots, ReadOnlySpan<Int128> bounds, int n,
        Span<Int128> ranks, int level, int depth, ref ulong cells)
    {
        if (level == slots.Length) return Include(ranks, depth, ref cells);
        int slot = slots[level];
        Int128 start = bounds[slot], end = -bounds[slot * n];
        for (int i = 0; i < level; i++)
        {
            start = Int128.Max(start, ranks[i] + bounds[slots[i] * n + slot]);
            end = Int128.Min(end, ranks[i] - bounds[slot * n + slots[i]]);
        }
        for (Int128 rank = start; rank <= end; rank++)
        {
            if (RemainingPrefixes <= 0) return false;
            if ((--RemainingPrefixes & 255) == 0) token.ThrowIfCancellationRequested();
            ranks[level] = rank;
            if (!Visit(slots, bounds, n, ranks, level + 1, depth, ref cells)) return false;
        }
        return true;
    }
}

// Width zero denotes a Boolean input. Numeric atoms compare x - y to
// a constant in rank space. A missing right operand denotes zero.
internal readonly record struct TransactionAtom(int Ordinal, int Width = 0, bool Signed = false,
    bool Equal = false, ulong Rank = 0, int Right = -1, int RightWidth = 0,
    bool RightSigned = false, Int128 Difference = default) : IComparable<TransactionAtom>
{
    public int CompareTo(TransactionAtom other) =>
        (Ordinal, Width, Signed, Equal, Rank, Right, RightWidth, RightSigned, Difference).CompareTo(
            (other.Ordinal, other.Width, other.Signed, other.Equal, other.Rank,
                other.Right, other.RightWidth, other.RightSigned, other.Difference));

    internal static int Feasible(List<TransactionAtom> inputs)
    {
        if (inputs.Count > 3) return 255;
        if (inputs.Exists(static test => test.Right >= 0))
            return FeasibleRelations(inputs, 255, null, out _);
        int allowed = 255;
        for (int i = 0; i < inputs.Count; i++)
        {
            var input = inputs[i];
            if (input.Width == 0) continue;
            bool Same(TransactionAtom test) => test.Ordinal == input.Ordinal &&
                test.Width == input.Width && test.Signed == input.Signed;
            // At most three columns. Each parameter domain is projected
            // once, even if all predicates compare the same parameter.
            if ((i > 0 && Same(inputs[0])) || (i > 1 && Same(inputs[1]))) continue;
            int At(ulong value)
            {
                int rows = 255;
                for (int j = 0; j < inputs.Count; j++)
                {
                    var test = inputs[j];
                    if (!Same(test)) continue;
                    int column = Column(j);
                    bool match = test.Equal ? value == test.Rank : value < test.Rank;
                    rows &= match ? column : column ^ 255;
                }
                return rows;
            }
            // Truth values are constant between cuts. Equality adds a
            // second cut at the successor, unless k is the maximum.
            int possible = At(0);
            ulong max = ulong.MaxValue >> (64 - input.Width);
            for (int j = 0; j < inputs.Count; j++)
            {
                var test = inputs[j];
                if (!Same(test)) continue;
                possible |= At(test.Rank);
                if (test.Equal && test.Rank < max) possible |= At(test.Rank + 1);
            }
            allowed &= possible;
        }
        return allowed;
    }

    // Zero denotes an unavailable proof, never a proven empty bank.
    internal static ulong ProjectCells(List<TransactionAtom> inputs, int rows, int ordinal, int width,
        bool signed, Int128 displacement, bool reverse, int depth,
        (int Id, int Width, bool Signed)? second = null, TransactionCellExpression? expression = null)
    {
        if (inputs.Count > 3 || (inputs.Count == 0 && expression is null) || rows == 0 || depth is < 1 or > 64) return 0;
        FeasibleRelations(inputs, rows, (ordinal, width, signed, displacement, reverse, depth, second, expression), out ulong cells);
        return cells;
    }

    // At most six parameters and the fixed origin. A lower-bound edge
    // u -> v with weight k requires v >= u + k. Starting at the minimum
    // rank gives the least solution unless a bound or positive cycle fails.
    private static int FeasibleRelations(List<TransactionAtom> inputs, int rows,
        (int Id, int Width, bool Signed, Int128 Displacement, bool Reverse, int Depth,
            (int Id, int Width, bool Signed)? Second, TransactionCellExpression? Expression)? projection, out ulong cells)
    {
        cells = 0;
        Span<(int Id, int Width, bool Signed)> keys = stackalloc (int, int, bool)[TransactionCellExpression.MaxSources + 1];
        Span<Int128> upper = stackalloc Int128[TransactionCellExpression.MaxSources + 1];
        upper[0] = 0;
        int count = 1;
        Span<int> left = stackalloc int[3], right = stackalloc int[3];
        static int Slot(Span<(int Id, int Width, bool Signed)> keys, Span<Int128> upper,
            ref int count, int id, int width, bool signed)
        {
            if (id < 0) return 0;
            for (int i = 1; i < count; i++)
                if (keys[i] == (id, width, signed)) return i;
            keys[count] = (id, width, signed);
            upper[count] = ((Int128)1 << width) - 1;
            return count++;
        }
        int equalities = 0;
        for (int i = 0; i < inputs.Count; i++)
        {
            var test = inputs[i];
            if (test.Width == 0) continue;
            left[i] = Slot(keys, upper, ref count, test.Ordinal, test.Width, test.Signed);
            right[i] = Slot(keys, upper, ref count, test.Right, test.RightWidth, test.RightSigned);
            if (test.Equal) equalities |= 1 << i;
        }
        int target = 0, subtract = 0;
        int constrainedSlots = count;
        Span<int> slots = stackalloc int[TransactionCellExpression.MaxSources];
        if (projection is { Expression: { } tree })
        {
            if (tree.Sources.Count < 1 || tree.Sources.Count > slots.Length) return 0;
            slots = slots[..tree.Sources.Count];
            for (int i = 0; i < slots.Length; i++)
            {
                var source = tree.Sources[i];
                if (source.Id < 0 || source.Width is < 1 or > 64) return 0;
                int index = keys[1..count].IndexOf(source);
                if (index >= 0) slots[i] = index + 1;
                else
                {
                    if (count == keys.Length) return 0;
                    slots[i] = Slot(keys, upper, ref count, source.Id, source.Width, source.Signed);
                }
            }
        }
        else if (projection is { } query)
        {
            for (int i = 1; i < count; i++)
                if (keys[i] == (query.Id, query.Width, query.Signed)) target = i;
            if (target == 0) return 0;
            if (query.Second is { } other)
            {
                for (int i = 1; i < count; i++)
                    if (keys[i] == other) subtract = i;
                if (subtract == 0) return 0;
            }
        }
        Span<(int From, int To, Int128 Weight)> edges = stackalloc (int, int, Int128)[6];
        Span<Int128> lower = stackalloc Int128[TransactionCellExpression.MaxSources + 1];
        Span<Int128> ceiling = stackalloc Int128[TransactionCellExpression.MaxSources + 1];
        int allowed = 0;
        int combinations = 1 << inputs.Count;
        for (int row = 0; row < combinations; row++)
        {
            if ((rows & (1 << row)) == 0) continue;
            // Each disequality admits either strict ordering.
            int split = equalities & ~row;
            for (int choice = split; ; choice = (choice - 1) & split)
            {
                int n = 0;
                for (int i = 0; i < inputs.Count; i++)
                {
                    var test = inputs[i];
                    if (test.Width == 0) continue;
                    Int128 k = test.Right < 0 ? (Int128)test.Rank : test.Difference;
                    bool positive = (row & (1 << i)) != 0;
                    if (test.Equal && positive)
                    {
                        edges[n++] = (right[i], left[i], k);
                        edges[n++] = (left[i], right[i], -k);
                    }
                    else
                    {
                        // x - y < k implies y >= x + 1 - k. The opposite
                        // bound is inclusive except for the x != y + k split.
                        bool less = test.Equal ? (choice & (1 << i)) != 0 : positive;
                        if (less) edges[n++] = (left[i], right[i], 1 - k);
                        else edges[n++] = (right[i], left[i], test.Equal ? k + 1 : k);
                    }
                }
                lower.Clear();
                if (Consistent(edges[..n], upper[..count], lower))
                {
                    for (int r = row; r < 8; r += combinations) allowed |= 1 << r;
                    if (projection is not { } address) break;
                    // Propagate upper bounds backwards. Every feasible
                    // orientation of a disequality must fit the bank.
                    upper[..count].CopyTo(ceiling);
                    for (int pass = 1; pass < count; pass++)
                    {
                        bool changed = false;
                        foreach (var (from, to, weight) in edges[..n])
                        {
                            Int128 limit = ceiling[to] - weight;
                            if (limit >= ceiling[from]) continue;
                            ceiling[from] = limit;
                            changed = true;
                        }
                        if (!changed) break;
                    }
                    if (address.Expression is { } expression)
                    {
                        if (!expression.Project(slots, constrainedSlots, edges[..n], lower[..count],
                                ceiling[..count], address.Depth, ref cells))
                        {
                            cells = 0;
                            return 0;
                        }
                        if (choice == 0) break;
                        continue;
                    }
                    Int128 first = address.Displacement + (address.Reverse ? -ceiling[target] : lower[target]);
                    Int128 last = address.Displacement + (address.Reverse ? -lower[target] : ceiling[target]);
                    if (subtract != 0)
                    {
                        // The operands need not fit the bank individually.
                        // A path y -> x bounds x-y directly, even when both
                        // absolute intervals span the entire input domain.
                        first = address.Displacement + DifferenceLower(edges[..n], lower[..count], ceiling, subtract, target);
                        last = address.Displacement - DifferenceLower(edges[..n], lower[..count], ceiling, target, subtract);
                    }
                    if (first < 0 || last < first || last >= address.Depth)
                    {
                        cells = 0;
                        return 0;
                    }
                    cells |= (ulong.MaxValue << (int)first) & (ulong.MaxValue >> (63 - (int)last));
                }
                if (choice == 0) break;
            }
        }
        return allowed;

        static Int128 DifferenceLower(ReadOnlySpan<(int From, int To, Int128 Weight)> edges,
            ReadOnlySpan<Int128> lower, ReadOnlySpan<Int128> ceiling, int origin, int target)
        {
            Span<Int128> distance = stackalloc Int128[TransactionCellExpression.MaxSources + 1];
            for (int i = 0; i < lower.Length; i++) distance[i] = lower[i] - ceiling[origin];
            distance[origin] = 0;
            for (int pass = 1; pass < lower.Length; pass++)
            {
                bool changed = false;
                foreach (var (from, to, weight) in edges)
                {
                    Int128 next = distance[from] + weight;
                    if (next <= distance[to]) continue;
                    distance[to] = next;
                    changed = true;
                }
                if (!changed) break;
            }
            return distance[target];
        }

        static bool Consistent(ReadOnlySpan<(int From, int To, Int128 Weight)> edges,
            ReadOnlySpan<Int128> upper, Span<Int128> lower)
        {
            for (int pass = 0; pass < upper.Length; pass++)
            {
                bool changed = false;
                foreach (var (from, to, weight) in edges)
                {
                    Int128 next = lower[from] + weight;
                    if (next <= lower[to]) continue;
                    if (next > upper[to]) return false;
                    lower[to] = next;
                    changed = true;
                }
                if (!changed) return true;
            }
            return false;
        }
    }

    internal static int Column(int index) => index switch { 0 => 0xAA, 1 => 0xCC, _ => 0xF0 };
}

// Only latched inputs and proven functions of them can cross blocks.
// Other predicates retain the identity of their exact SSA definition.
internal readonly record struct TransactionSelector(string? Value, int? Parameter)
{
    internal TransactionTruth? Formula { get; init; }
    internal bool Stable => Parameter.HasValue || Formula.HasValue;

    // Allocate input positions monotonically. Earlier masks repeat over
    // unused positions, so they remain valid as more inputs are bound.
    internal int? Models(List<TransactionAtom> inputs)
    {
        bool Bind(TransactionAtom id)
        {
            if (id.Ordinal < 0 || inputs.Contains(id)) return true;
            if (inputs.Count == 3) return false;
            inputs.Add(id);
            return true;
        }
        if (Parameter is int ordinal && ordinal >= 0 && Bind(new(ordinal)))
            return TransactionAtom.Column(inputs.IndexOf(new(ordinal)));
        if (Formula is not { } formula || !Bind(formula.A) || !Bind(formula.B) || !Bind(formula.C))
            return null;
        return formula.Expand(inputs);
    }
}

// Each bit is the result for one assignment to sorted typed predicates.
// The all-false assignment is normalized to zero; guards carry inversion.
internal readonly record struct TransactionTruth(TransactionAtom A, TransactionAtom B, TransactionAtom C, int Bits)
{
    internal static (TransactionSelector Test, bool Inverted) Normalize(List<TransactionAtom> inputs, int bits)
    {
        int feasible = TransactionAtom.Feasible(inputs);
        if (feasible != 255)
        {
            // Correlated comparisons can force a constant or reduce a
            // compound condition to a single existing comparison.
            if ((bits & feasible) == 0) bits = 0;
            else if ((bits & feasible) == feasible) bits = 255;
            else
            {
                foreach (var atom in inputs.Order())
                {
                    int column = TransactionAtom.Column(inputs.IndexOf(atom));
                    int difference = (bits ^ column) & feasible;
                    if (difference != 0 && difference != feasible) continue;
                    bits = difference == 0 ? column : column ^ 255;
                    break;
                }
            }
        }
        TransactionAtom[] support = inputs.Where((_, i) =>
        {
            for (int row = 0; row < 8; row++)
                if (((bits >> row) & 1) != ((bits >> (row ^ (1 << i))) & 1)) return true;
            return false;
        }).Order().ToArray();
        bool inverted = (bits & 1) != 0;
        if (support.Length == 1 && support[0].Width == 0) return (new(null, support[0].Ordinal), inverted);
        int normalized = 0;
        for (int row = 0; row < 8; row++)
        {
            int original = 0;
            for (int i = 0; i < support.Length; i++)
                original |= ((row >> i) & 1) << inputs.IndexOf(support[i]);
            normalized |= (((bits >> original) ^ bits) & 1) << row;
        }
        TransactionAtom Slot(int i) => i < support.Length ? support[i] : new(-1);
        return (new TransactionSelector(null, null)
            { Formula = new TransactionTruth(Slot(0), Slot(1), Slot(2), normalized) }, inverted);
    }

    internal int Expand(List<TransactionAtom> inputs)
    {
        int values = 0;
        for (int row = 0; row < 8; row++)
        {
            int Bit(TransactionAtom atom) => atom.Ordinal < 0 ? 0 : (row >> inputs.IndexOf(atom)) & 1;
            int index = Bit(A) | (Bit(B) << 1) | (Bit(C) << 2);
            values |= ((Bits >> index) & 1) << row;
        }
        return values;
    }
}
internal readonly record struct TransactionGuard(TransactionSelector Test, bool Required)
{
    internal static int Active(TransactionGuard? guard, List<TransactionAtom> inputs)
    {
        if (guard is not { } g || g.Test.Models(inputs) is not int models) return 255;
        return g.Required ? models : models ^ 255;
    }

    internal static bool Exclusive(TransactionGuard? write, TransactionGuard? read)
    {
        if (write is { } w && read is { } r && w.Test == r.Test && w.Required != r.Required) return true;
        if (write?.Test.Formula == null && read?.Test.Formula == null) return false;
        List<TransactionAtom> inputs = new(3);
        return (Active(write, inputs) & Active(read, inputs) & TransactionAtom.Feasible(inputs)) == 0;
    }
}

// Each bit of an assignment indexes a selector. Shared selectors must
// agree, and distinct tests on one parameter must be jointly feasible.
internal sealed record TransactionAddressPartition(string Block, ImmutableArray<TransactionSelector> Tests, ImmutableArray<ulong> Rows)
{
    private bool Valid => !Tests.IsDefaultOrEmpty && Tests.Length <= 3 &&
        !Rows.IsDefault && Rows.Length == 1 << Tests.Length;

    // Restrict only a pair of simultaneously enabled effects. The full
    // table is retained for bank bounds, read steering and final writeback.
    private int EnabledRows(TransactionGuard? write, TransactionGuard? read)
    {
        int writeBit = write.HasValue ? Tests.IndexOf(write.Value.Test) : -1;
        int readBit = read.HasValue ? Tests.IndexOf(read.Value.Test) : -1;
        if (writeBit < 0 && readBit < 0) return -1;
        int enabled = 0;
        for (int i = 0; i < Rows.Length; i++)
        {
            if (writeBit >= 0 && ((i & (1 << writeBit)) != 0) != write.GetValueOrDefault().Required) continue;
            if (readBit >= 0 && ((i & (1 << readBit)) != 0) != read.GetValueOrDefault().Required) continue;
            enabled |= 1 << i;
        }
        return enabled;
    }

    internal ulong EnabledCells(TransactionGuard? write, TransactionGuard? read)
    {
        if (!Valid) return ulong.MaxValue;
        int enabled = EnabledRows(write, read);
        // The opposite address can be a literal with no partition at all.
        // Restrict this table independently using the two effect guards.
        if (write?.Test.Formula != null || read?.Test.Formula != null ||
            Tests.Any(test => test.Formula.HasValue))
        {
            Span<int> models = stackalloc int[8];
            List<TransactionAtom> inputs = new(3);
            FillModels(inputs, write, read, models);
            int feasible = TransactionAtom.Feasible(inputs);
            for (int i = 0; i < Rows.Length; i++)
                if ((models[i] & feasible) == 0) enabled &= ~(1 << i);
        }
        if (enabled == -1) return ulong.MaxValue;
        ulong cells = 0;
        for (int i = 0; i < Rows.Length; i++)
            if ((enabled & (1 << i)) != 0) cells |= Rows[i];
        return cells;
    }

    private void FillModels(List<TransactionAtom> inputs, TransactionGuard? write, TransactionGuard? read, Span<int> rows)
    {
        rows.Fill(TransactionGuard.Active(write, inputs) & TransactionGuard.Active(read, inputs));
        for (int bit = 0; bit < Tests.Length; bit++)
        {
            if (Tests[bit].Models(inputs) is not int models) continue;
            for (int row = 0; row < rows.Length; row++)
                rows[row] &= (row & (1 << bit)) != 0 ? models : models ^ 255;
        }
    }

    internal bool Disjoint(TransactionAddressPartition other, TransactionGuard? write = null, TransactionGuard? read = null)
    {
        if (Block != other.Block || !Valid || !other.Valid) return false;
        int left = EnabledRows(write, read), right = other.EnabledRows(write, read);
        int common = 0;
        Span<int> positions = stackalloc int[3];
        for (int bit = 0; bit < Tests.Length; bit++)
        {
            positions[bit] = other.Tests.IndexOf(Tests[bit]);
            if (positions[bit] >= 0) common |= 1 << bit;
        }
        // Distinct formulas can share inputs without being equal. Compare
        // both rows under the same assignment of the latched parameters.
        // An unrepresented input leaves that constraint unconstrained.
        bool correlated = write?.Test.Formula != null || read?.Test.Formula != null ||
            Tests.Any(test => test.Formula.HasValue) || other.Tests.Any(test => test.Formula.HasValue);
        if (common == 0 && !correlated) return false;
        Span<int> leftModels = stackalloc int[8];
        Span<int> rightModels = stackalloc int[8];
        int feasible = 255;
        if (correlated)
        {
            List<TransactionAtom> inputs = new(3);
            FillModels(inputs, write, read, leftModels);
            other.FillModels(inputs, write, read, rightModels);
            feasible = TransactionAtom.Feasible(inputs);
        }
        for (int j = 0; j < other.Rows.Length; j++)
        {
            if ((right & (1 << j)) == 0) continue;
            int aligned = 0;
            for (int bit = 0; bit < Tests.Length; bit++)
                if (positions[bit] >= 0 && (j & (1 << positions[bit])) != 0) aligned |= 1 << bit;
            for (int i = 0; i < Rows.Length; i++)
                if ((left & (1 << i)) != 0 && (i & common) == aligned &&
                    (!correlated || (leftModels[i] & rightModels[j] & feasible) != 0) &&
                    (Rows[i] & other.Rows[j]) != 0) return false;
        }
        return true;
    }
}

// At most 64 byte cells per transaction bank. Cells covers all iterations;
// progressions tied to the same loop's induction identity can also be compared
// within one iteration, even if they combine different scalar header phis.
internal readonly record struct TransactionAddressRange(ulong Cells, string? InductionPhi, long First, long Step, int Trips)
{
    // The affine part starts after zero to three exceptional values.
    internal long? SecondSeed { get; init; }
    internal long? ThirdSeed { get; init; }
    internal long? TailFirst { get; init; }

    internal string? JoinBlock { get; init; }
    internal IReadOnlyDictionary<string, ulong>? CellsByParent { get; init; }

    internal TransactionAddressPartition? CellsByCondition { get; init; }

    internal bool IntersectsInPhase(TransactionAddressRange other)
    {
        if ((Cells & other.Cells) == 0) return false;
        // The two accesses are in the same execution of this block. Only
        // compare corresponding edges of two complete incoming partitions.
        if (JoinBlock is not null && JoinBlock == other.JoinBlock &&
            CellsByParent is { Count: > 0 } left && other.CellsByParent is { } right &&
            left.Count == right.Count &&
            left.All(edge => right.TryGetValue(edge.Key, out ulong cells) && (edge.Value & cells) == 0))
            return false;
        if (CellsByCondition is { } a && other.CellsByCondition is { } b && a.Disjoint(b))
            return false;
        if (InductionPhi is null || InductionPhi != other.InductionPhi || Trips != other.Trips) return true;
        if (First == other.First) return true;
        if (Trips <= 1) return false;
        long second = SecondSeed ?? TailFirst ?? First + Step;
        long otherSecond = other.SecondSeed ?? other.TailFirst ?? other.First + other.Step;
        if (second == otherSecond) return true;
        if (Trips <= 2) return false;
        long third = ThirdSeed ?? (SecondSeed.HasValue ? TailFirst!.Value : second + Step);
        long otherThird = other.ThirdSeed ?? (other.SecondSeed.HasValue ? other.TailFirst!.Value : otherSecond + other.Step);
        if (third == otherThird) return true;
        if (Trips <= 3) return false;
        long fourth = ThirdSeed.HasValue ? TailFirst!.Value : third + Step;
        long otherFourth = other.ThirdSeed.HasValue ? other.TailFirst!.Value : otherThird + other.Step;
        long delta = Step - other.Step;
        long difference = otherFourth - fourth;
        if (delta == 0) return difference == 0;
        long trip = difference / delta;
        return difference % delta == 0 && trip >= 0 && trip < Trips - 3;
    }
}

/// <summary>One ordering of scalar instructions and memory effects for both lowering and execution.</summary>
internal sealed record TransactionBlockOrder(
    Dictionary<int, BehavioralInstruction> Instructions,
    Dictionary<int, BehavioralMemoryOperation> Effects, int[] Positions)
{
    // Derived only from the validated executable SSA. Never trust a saved range
    // or a source-level hint when deciding whether a write can be bypassed.
    internal IReadOnlyDictionary<string, TransactionAddressRange>? AddressRanges { get; init; }
    internal IReadOnlyDictionary<string, TransactionGuard>? GuardSelectors { get; init; }
    private RamGuardExclusion? Guards { get; init; }

    internal ulong PossibleCells(string address) =>
        AddressRanges is { } ranges && ranges.TryGetValue(address, out var range) ? range.Cells : ulong.MaxValue;

    internal bool MayOverlap(string left, string right)
    {
        if (AddressRanges is not { } ranges || !ranges.TryGetValue(left, out var a) ||
            !ranges.TryGetValue(right, out var b)) return true;
        return a.IntersectsInPhase(b);
    }

    // Consult the admitted BIR, never a schedule-supplied predicate. A
    // disabled read still needs its hold value but cannot observe this write.
    internal bool NeedsForwarding(int writeOrder, int readOrder)
    {
        if (writeOrder >= readOrder ||
            Effects.GetValueOrDefault(writeOrder) is not BehavioralMemoryWriteOperation write ||
            Effects.GetValueOrDefault(readOrder) is not BehavioralMemoryReadOperation read ||
            write.TargetId != read.TargetId)
            throw new InvalidDataException("RAM forwarding requires an ordered write/read pair in one bank.");
        return MayConflict(write, write.GuardValueId, read, read.GuardValueId);
    }

    // Sharing a single write lane requires mutually exclusive enables, even
    // when the addresses are provably different. Only inspect the guards.
    internal bool WritesDisjoint(int earlier, int later) =>
        earlier < later && Effects.GetValueOrDefault(earlier) is BehavioralMemoryWriteOperation first &&
        Effects.GetValueOrDefault(later) is BehavioralMemoryWriteOperation second &&
        first.BlockId == second.BlockId && first.TargetId == second.TargetId &&
        first.GuardValueId is { } a && second.GuardValueId is { } b && a != b &&
        Guards?.GuardsDisjoint(a, first.Order, b, second.Order) == true;

    internal static bool AreWriteGuardsDisjoint(ImmutableArray<RamControlPhase> phases,
        IReadOnlyDictionary<string, TransactionBlockOrder> orders, int phase, int earlier, int later) =>
        phase > 0 && phase <= phases.Length && phases[phase - 1].Phase == phase &&
        orders.TryGetValue(phases[phase - 1].Block, out TransactionBlockOrder? order) &&
        order.WritesDisjoint(earlier, later);

    // Only the local scheduling edge is optional. The physical commit,
    // lane reservations and serialized memory-version graph remain intact.
    internal bool NeedsCommitOrder(int from, int to, RamMemoryHazard hazard)
    {
        if (from >= to || !Effects.TryGetValue(from, out var prior) ||
            Effects.GetValueOrDefault(to) is not BehavioralMemoryWriteOperation write ||
            prior.BlockId != write.BlockId || prior.TargetId != write.TargetId) return true;
        return (prior, hazard) switch
        {
            (BehavioralMemoryReadOperation read, RamMemoryHazard.War) =>
                MayConflict(read, read.GuardValueId, write, write.GuardValueId),
            (BehavioralMemoryWriteOperation earlier, RamMemoryHazard.Waw) =>
                MayConflict(earlier, earlier.GuardValueId, write, write.GuardValueId),
            _ => true
        };
    }

    private bool MayConflict(BehavioralMemoryOperation left, string? leftGuard,
        BehavioralMemoryOperation right, string? rightGuard)
    {
        if (!MayOverlap(left.IndexValueId, right.IndexValueId)) return false;
        if (GuardSelectors is { } selectors && (leftGuard is not null || rightGuard is not null))
        {
            TransactionGuard? Guard(string? id) =>
                id is not null && selectors.TryGetValue(id, out var guard) ? guard : null;
            var w = Guard(leftGuard);
            var r = Guard(rightGuard);
            if (TransactionGuard.Exclusive(w, r)) return false;
            ulong ActiveCells(string address)
            {
                if (AddressRanges is not { } ranges || !ranges.TryGetValue(address, out var range)) return ulong.MaxValue;
                return range.Cells & (range.CellsByCondition?.EnabledCells(w, r) ?? ulong.MaxValue);
            }
            if ((ActiveCells(left.IndexValueId) & ActiveCells(right.IndexValueId)) == 0) return false;
            // Separate unions lose correlations. A shared selector can swap
            // the two active addresses even when both unions cover both cells.
            if ((w.HasValue || r.HasValue) && AddressRanges is { } known &&
                known.TryGetValue(left.IndexValueId, out var from) && from.CellsByCondition is { } a &&
                known.TryGetValue(right.IndexValueId, out var to) && to.CellsByCondition is { } b &&
                a.Block == left.BlockId && b.Block == right.BlockId && a.Disjoint(b, w, r)) return false;
        }
        return Guards?.Disjoint(leftGuard, left.Order, rightGuard, right.Order,
                left.IndexValueId, right.IndexValueId) != true;
    }

    internal static TransactionBlockOrder Create(BehavioralFunctionBodyBlock block,
        IEnumerable<BehavioralMemoryOperation> memory)
    {
        Dictionary<int, BehavioralInstruction> instructions = block.Instructions.ToDictionary(
            i => i.EffectOrder ?? throw new InvalidDataException("Cyclic BIR requires exact instruction order."));
        Dictionary<int, BehavioralMemoryOperation> effects = memory.ToDictionary(effect => effect.Order);
        int[] order = instructions.Keys.Concat(effects.Keys).Order().ToArray();
        if (order.Distinct().Count() != order.Length || order.Any(i => i < 0))
            throw new InvalidDataException("Cyclic BIR instruction/effect order overlaps.");
        var byResult = new Lazy<Dictionary<string, BehavioralInstruction>>(
            () => instructions.Values.ToDictionary(i => i.Result, StringComparer.Ordinal));
        RamGuardExclusion.Node? Lookup(string id)
        {
            if (!byResult.Value.TryGetValue(id, out BehavioralInstruction? instruction) ||
                !instruction.Type.IsBoolean || instruction.EffectOrder is not int position) return null;
            return new(position, instruction.Opcode.ToString(), instruction.Operands, instruction.ConstantBits);
        }
        System.Numerics.BigInteger? Literal(string id, int before) =>
            byResult.Value.TryGetValue(id, out var op) && op.Opcode == BehavioralOpcode.Constant &&
            !op.Type.IsBoolean && op.EffectOrder < before && op.Operands.Count == 0
                ? RamGuardExclusion.DecodeLiteral(op.ConstantBits, op.Type.Width, op.Type.IsSigned) : null;
        RamGuardExclusion.Node? AddressNode(string id) =>
            byResult.Value.TryGetValue(id, out var op) &&
            op.Type is { Width: 32, IsBoolean: false } && op.EffectOrder is int position
                ? RamGuardExclusion.Node.Word(position, op.Opcode.ToString(), op.Operands,
                    op.Type.IsSigned, op.ConversionKind?.ToString()) : null;
        return new(instructions, effects, order) { Guards = new RamGuardExclusion(Lookup, Literal, AddressNode) };
    }
}
