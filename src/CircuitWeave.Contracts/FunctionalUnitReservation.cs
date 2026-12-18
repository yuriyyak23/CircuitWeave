// Keep the existing SDK namespace while sharing the reservation with certificate verification.
namespace CircuitWeave.Frontend;

/// <summary>Reservation of one indexed instance. Gaps are measured along executable
/// paths in enabled cycles. Null means no second launch within the observed scope.</summary>
public sealed record FunctionalUnitReservation(string ResourceId, int Capacity, int Instance,
    int ResultLatency, int Occupancy, int IssueInterval, int? MinimumLaunchGap)
{
    public bool Feasible => !string.IsNullOrWhiteSpace(ResourceId) && Instance >= 0 && Instance < Capacity &&
        ResultLatency >= 0 && Occupancy >= 1 && IssueInterval >= 1 &&
        (MinimumLaunchGap is null || MinimumLaunchGap >= ReservedCycles);

    public int ReservedCycles => Math.Max(Occupancy, IssueInterval);

    public int ReadyCycle(int launch)
    {
        if (!Feasible || launch < 0) throw new InvalidDataException("Invalid functional unit reservation.");
        return checked(launch + ResultLatency);
    }
}
