using System.Collections.Immutable;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Caller-owned evidence tying the packed candidate and the normal STA snapshot to one attempt.</summary>
public sealed record ClockedStaReplayInputs(Guid AttemptId, string HwirSha256,
    string TickSourceSha256, ulong Registers, ushort StackPointer,
    ImmutableArray<bool> FetchReady, ImmutableArray<bool> MemoryReady);

/// <summary>Pre-edge signals on the shared fetch/data bus, including unaccepted requests.</summary>
public sealed record ClockedStaBusSample(int Edge, bool Fetch, bool Request, bool Write,
    ushort Address, byte Data, bool Accepted);

/// <summary>Observed step on the hardware graph. Edge count includes waits and excludes the initial snapshot.</summary>
public sealed record ClockedStaReplayResult(PinnedStaObservation Observation, string HwirSha256,
    int EnabledEdges, ImmutableDictionary<string, ulong> FinalState, ImmutableArray<ClockedStaBusSample> Bus);
