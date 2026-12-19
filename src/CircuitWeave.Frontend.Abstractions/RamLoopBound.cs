using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>Reconstructible witness for the bounded, single-backedge transaction profile.
/// The digest covers the complete ordered instructions, effects and edge arguments.</summary>
public sealed record RamLoopBound(string BirSha256, string Entry, string Header, string Latch,
    string Preheader, string InductionPhi, string InitialValue, string Increment, string Compare,
    int? BoundInput, int MaximumIterations, int MaximumEnabledEdges,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamLoopBank> Banks)
{
    // v1 is a zero-based ascending induction. A runtime signed bound can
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
public sealed record RamLoopBank(string Target, int HeaderVersion, int PreheaderVersion, int LatchVersion,
    int ReadCount, int WriteCount);
