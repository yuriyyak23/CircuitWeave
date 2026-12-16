using CircuitWeave.Contracts;

namespace CircuitWeave.Frontend.Roslyn;

// Retain the public type identity while sharing the existing result with orchestration.
public sealed record BehavioralScheduleProjectionResult(
    BehavioralScheduleProjectionV1? Projection,
    string? Refusal)
{
    public CircuitWeave.HWIR.HwDesign? Candidate { get; init; }
    public bool Accepted => Projection is not null;

    public static BehavioralScheduleProjectionResult Reject(string reason) => new(null, reason);
}
