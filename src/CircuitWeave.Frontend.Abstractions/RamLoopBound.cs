using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>Reconstructible witness for the bounded, single-backedge transaction profile.
/// The digest covers the complete ordered instructions, effects and edge arguments.</summary>
public sealed record RamLoopBound(string BirSha256, string Entry, string Header, string Latch,
    string Preheader, string InductionPhi, string InitialValue, string Increment, string Compare,
    int? BoundInput, int MaximumIterations, int MaximumEnabledEdges,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamLoopBank> Banks);

public sealed record RamControlPhase(string Block, int Phase, string? TrueTarget, string? FalseTarget);
public sealed record RamLoopBank(string Target, int HeaderVersion, int PreheaderVersion, int LatchVersion,
    int ReadCount, int WriteCount);
