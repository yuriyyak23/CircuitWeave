using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>Reconstructible witness for the bounded, single-backedge transaction profile.
/// The digest covers the complete ordered instructions, effects and edge arguments.</summary>
public sealed record RamLoopBound(string BirSha256, string Entry, string Header, string Latch,
    string Preheader, string InductionPhi, string InitialValue, string Increment, string Compare,
    int? BoundInput, int MaximumIterations, int MaximumEnabledEdges,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamLoopBank> Banks)
{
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

/// <summary>Exclusive extent bounds the comparison domain. A stride may skip its final addresses.</summary>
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
