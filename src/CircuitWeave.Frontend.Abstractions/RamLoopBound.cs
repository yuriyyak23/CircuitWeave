using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>Source types before Int32 promotion, ordered by parameter ordinal.</summary>
public sealed record RamBoundInputPairTypes(
    [property: System.Text.Json.Serialization.JsonRequired] int FirstWidth,
    [property: System.Text.Json.Serialization.JsonRequired] bool FirstSigned,
    [property: System.Text.Json.Serialization.JsonRequired] int SecondWidth,
    [property: System.Text.Json.Serialization.JsonRequired] bool SecondSigned)
{
    internal bool IsCanonical() =>
        (FirstWidth is 8 or 16 || FirstWidth == 32 && FirstSigned) &&
        (SecondWidth is 8 or 16 || SecondWidth == 32 && SecondSigned) &&
        (FirstWidth != 32 || SecondWidth != 32);
}

/// <summary>Reconstructible witness for the bounded transaction profile.
/// The digest covers the complete ordered instructions, effects and edge arguments.</summary>
public sealed record RamLoopBound(string BirSha256, string Entry, string Header, string Latch,
    string Preheader, string InductionPhi, string InitialValue, string Increment, string Compare,
    int? BoundInput, int MaximumIterations, int MaximumEnabledEdges,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamLoopBank> Banks)
{
    /// <summary>Optional higher parameter ordinal for a pair of sampled inputs.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? SecondBoundInput { get; init; }

    /// <summary>Absent for one input or two signed Int32 inputs.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RamBoundInputPairTypes? InputPairTypes { get; init; }

    /// <summary>Check the sampled type before any sign or zero extension.</summary>
    public bool MatchesBoundInput(int ordinal, int width, bool signed)
    {
        if (BoundInput is not int first || first < 0) return false;
        if (SecondBoundInput is not int second) return ordinal == first && InputPairTypes is null;
        if (second <= first || ordinal != first && ordinal != second) return false;
        if (InputPairTypes is not { } pair) return width == 32 && signed;
        return pair.IsCanonical() && (ordinal == first
            ? width == pair.FirstWidth && signed == pair.FirstSigned
            : width == pair.SecondWidth && signed == pair.SecondSigned);
    }

    // Latch and Increment identify the first update for legacy consumers.
    // All incoming edges are encoded in the ordered phase graph and typed SSA.
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<string> Latches => Phases.Where(p => p.Block != Preheader &&
        (p.TrueTarget == Header || p.FalseTarget == Header)).Select(p => p.Block);

    /// <summary>For multiple latches, each update and its ordered bank exits.
    /// Bank positions follow Banks. A single latch uses the original fields.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<RamLatchBinding> LatchBindings { get; init; }

    // Flat in phase order. Each additional witness has its local ceiling;
    // the first witness carries the combined transaction ceiling.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<RamLoopBound> NestedLoops { get; init; }

    public IEnumerable<RamLoopBound> AllLoops()
    {
        yield return this;
        if (!NestedLoops.IsDefault)
            foreach (RamLoopBound nested in NestedLoops) yield return nested;
    }

    public bool HasCanonicalLoop()
    {
        if (Phases.IsDefaultOrEmpty || Phases.Length > 64 || Banks.IsDefaultOrEmpty ||
            Banks.Length > 4 || Banks.Any(b => b is null)) return false;
        Dictionary<string, int> ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (RamControlPhase? phase in Phases)
            if (phase is null || string.IsNullOrEmpty(phase.Block) || phase.Phase != ranks.Count + 1 ||
                !ranks.TryAdd(phase.Block, phase.Phase)) return false;
        if (!NestedLoops.IsDefault && (NestedLoops.IsEmpty || NestedLoops.Length >= Phases.Length)) return false;
        HashSet<string> headers = new HashSet<string>(StringComparer.Ordinal);
        long segments = 1;
        int previous = 0;
        foreach (RamLoopBound? item in AllLoops())
        {
            if (item is null || item.Header is null || !ranks.TryGetValue(item.Header, out int rank) ||
                rank <= previous || item.Entry != Entry || item.BirSha256 != BirSha256 ||
                item.Phases.IsDefault || !Phases.SequenceEqual(item.Phases) ||
                item.MaximumIterations < 1 || item.MaximumIterations > TripCapacity(Phases.Length) ||
                item.BoundInput is < 0 ||
                item.SecondBoundInput is int second && (item.BoundInput is not int first || second <= first) ||
                item.InputPairTypes is { } pairTypes && (item.SecondBoundInput is null || !pairTypes.IsCanonical()) ||
                item.Induction is { } range && range.Trips(Phases.Length) != item.MaximumIterations ||
                previous != 0 && (!item.NestedLoops.IsDefault ||
                    item.MaximumEnabledEdges != EdgeCeiling(item.MaximumIterations, Phases.Length)) ||
                item.Banks.IsDefault || item.Banks.Length != Banks.Length ||
                item.Banks.Where((b, i) => b is null || b.Target != Banks[i].Target ||
                    b.ReadCount != Banks[i].ReadCount || b.WriteCount != Banks[i].WriteCount ||
                    b.HeaderVersion < 0 || b.PreheaderVersion < 0 || b.LatchVersion < 0).Any() ||
                !item.CheckHeader(ranks)) return false;
            previous = rank;
            headers.Add(item.Header);
            segments *= item.MaximumIterations + 1L;
            if (segments > TripCapacity(Phases.Length) + 1L) return false;
        }
        return MaximumEnabledEdges == EdgeCeiling((int)segments - 1, Phases.Length) &&
            Phases.All(p => new[] { p.TrueTarget, p.FalseTarget }.All(next =>
                next is null || ranks[next] > p.Phase || headers.Contains(next)));
    }

    private bool CheckHeader(Dictionary<string, int> ranks)
    {
        if (Header is null || Preheader is null || !ranks.TryGetValue(Header, out int head) ||
            !ranks.TryGetValue(Preheader, out int pre) || pre >= head || Entry != Phases[0].Block) return false;
        bool entered = false;
        string? first = null;
        foreach (RamControlPhase phase in Phases)
        foreach (string? next in new[] { phase.TrueTarget, phase.FalseTarget })
        {
            if (next is null) continue;
            if (!ranks.TryGetValue(next, out int rank)) return false;
            if (rank <= phase.Phase)
            {
                if (rank != head) continue;
                if (rank == phase.Phase || phase.TrueTarget is null ||
                    phase.TrueTarget == phase.FalseTarget) return false;
                first ??= phase.Block;
            }
            else if (rank == head)
            {
                if (entered || phase.Block != Preheader) return false;
                entered = true;
            }
        }
        if (!entered || first is null || first != Latch) return false;
        string[] ids = Latches.ToArray();
        // Removing the continuing edge must cut every route to a latch.
        // Traverse all other headers normally, including their backedges.
        if (Phases[head - 1] is not { TrueTarget: not null, FalseTarget: not null }) return false;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        Stack<string> pending = new Stack<string>();
        pending.Push(Entry);
        while (pending.TryPop(out string? block))
        {
            if (!seen.Add(block)) continue;
            RamControlPhase phase = Phases[ranks[block] - 1];
            if (block != Header && phase.TrueTarget is { } yes) pending.Push(yes);
            if (phase.FalseTarget is { } no) pending.Push(no);
        }
        if (!seen.Contains(Header) || ids.Any(seen.Contains)) return false;
        if (ids.Length == 1) return LatchBindings.IsDefault;
        if (Banks.IsDefaultOrEmpty || LatchBindings.IsDefault || LatchBindings.Length != ids.Length) return false;
        HashSet<string> updates = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < ids.Length; i++)
        {
            if (LatchBindings[i] is not { } edge || edge.Block != ids[i] ||
                string.IsNullOrEmpty(edge.Increment) || !updates.Add(edge.Increment) ||
                edge.BankExitVersions.IsDefault || edge.BankExitVersions.Length != Banks.Length ||
                edge.BankExitVersions.Any(v => v < 0)) return false;
        }
        return LatchBindings[0].Increment == Increment &&
            Banks.All(b => b is not null) && LatchBindings[0].BankExitVersions.SequenceEqual(Banks.Select(b => b.LatchVersion));
    }

    // Omit the traditional zero-based unit induction from existing checkpoints.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RamInductionRange? Induction { get; init; }

    // A runtime signed bound can
    // produce zero trips even though the certified upper envelope is positive.
    // The logical machine reserves one acceptance edge and a final traversal
    // including the failed condition. Physical stalls are budgeted separately.
    public const int LogicalEdgeLimit = 65_536;
    public const int IterationLimit = LogicalEdgeLimit - 2;

    public static int TripCapacity(int phases) =>
        phases <= 0 ? 0 : Math.Max(0, (LogicalEdgeLimit - 1) / phases - 1);

    public static int MaximumTrips(int upper, bool inclusive, int phases)
    {
        int trips = MaximumTrips(upper, inclusive);
        return trips <= TripCapacity(phases) ? trips : 0;
    }

    public static int MaximumTrips(int upper, bool inclusive)
    {
        if (upper < 0 || upper > IterationLimit) return 0;
        int trips = upper + (inclusive ? 1 : 0);
        return trips <= IterationLimit ? trips : 0;
    }

    public static int EdgeCeiling(int trips, int phases)
    {
        if (trips < 1 || trips > TripCapacity(phases))
            throw new InvalidDataException("Invalid bounded transaction extent.");
        return checked(1 + (trips + 1) * phases);
    }
}

public sealed record RamControlPhase(string Block, int Phase, string? TrueTarget, string? FalseTarget);
public sealed record RamLatchBinding(string Block, string Increment, ImmutableArray<int> BankExitVersions);

/// <summary>Exclusive extent bounds the comparison domain. For a descending
/// loop LowerInclusive is the lowest admitted body value across all inputs.
/// A stride may skip the endpoint.</summary>
public sealed record RamInductionRange(int Start, int Stride, int ExclusiveExtent, int LowerInclusive = 0)
{
    public int Trips(int phases)
    {
        if (LowerInclusive < 0 || Start < LowerInclusive || Start >= ExclusiveExtent ||
            ExclusiveExtent > RamLoopBound.IterationLimit || Stride == 0 ||
            Math.Abs((long)Stride) > RamLoopBound.IterationLimit ||
            (Stride < 0 ? Start != ExclusiveExtent - 1 : LowerInclusive != 0)) return 0;
        // Even the last checked increment fits Int32, including overshoot.
        int count = 1 + (Stride > 0 ? (ExclusiveExtent - 1 - Start) / Stride : (Start - LowerInclusive) / -Stride);
        return count <= RamLoopBound.TripCapacity(phases) ? count : 0;
    }

    public static RamInductionRange FromComparison(int start, int stride, int limit, bool inclusive)
    {
        if (limit is < 0 or > RamLoopBound.IterationLimit || start is < 0 or > RamLoopBound.IterationLimit)
            return new(0, 0, 0);
        return stride < 0 ? new(start, stride, start + 1, limit + (inclusive ? 0 : 1))
            : new(start, stride, RamLoopBound.MaximumTrips(limit, inclusive));
    }

    public int RequiredElements(int phases)
    {
        int trips = Trips(phases);
        if (trips == 0) throw new InvalidDataException("Unproved induction address range.");
        return checked(1 + Start + (Stride > 0 ? (trips - 1) * Stride : 0));
    }
}
public sealed record RamLoopBank(string Target, int HeaderVersion, int PreheaderVersion, int LatchVersion,
    int ReadCount, int WriteCount);
