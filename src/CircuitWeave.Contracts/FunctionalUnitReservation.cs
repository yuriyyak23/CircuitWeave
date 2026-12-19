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

    /// <summary>Atomic occupancy check in one enabled-cycle domain. Use one
    /// table per mutually exclusive phase, or a periodic table for overlap.</summary>
    public sealed class Calendar
    {
        private readonly HashSet<(string Resource, int Instance, long Cycle)> occupied = [];
        private readonly int? period;
        // For a one-cycle request every lane below
        // this cursor is known occupied at the same cycle (or residue).
        private readonly Dictionary<(string Resource, long Cycle), int> firstFree = [];

        public Calendar(int? initiationInterval = null)
        {
            if (initiationInterval is <= 0) throw new ArgumentOutOfRangeException(nameof(initiationInterval));
            period = initiationInterval;
        }

        /// <summary>Choose the earliest available cycle, then the lowest instance.
        /// A fixed launch (including atomic writes) has a singleton window.</summary>
        public bool TryPlace(FunctionalUnitReservation pool, int earliest, int latest,
            CancellationToken token, out int launch, out int instance)
        {
            launch = instance = -1;
            token.ThrowIfCancellationRequested();
            if (pool.Instance != 0 || !pool.Feasible || earliest < 0 || latest < earliest ||
                period is int ii && pool.ReservedCycles > ii) return false;
            long last = period is int p ? Math.Min(latest, (long)earliest + p - 1) : latest;
            for (long cycle = earliest; cycle <= last; cycle++)
            {
                token.ThrowIfCancellationRequested();
                var key = (pool.ResourceId, period is int modulus ? cycle % modulus : cycle);
                int first = pool.ReservedCycles == 1 ? firstFree.GetValueOrDefault(key) : 0;
                for (int lane = first; lane < pool.Capacity; lane++)
                {
                    token.ThrowIfCancellationRequested();
                    if (!TryReserve(pool with { Instance = lane }, (int)cycle, out _, token)) continue;
                    if (pool.ReservedCycles == 1) firstFree[key] = lane + 1;
                    launch = (int)cycle;
                    instance = lane;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Reserve one branch of a bounded search. Nested branches must
        /// backtrack their own placements. Release this lane on failure or cancellation.</summary>
        public bool TryBranch(FunctionalUnitReservation binding, int launch, Func<bool> search)
        {
            ArgumentNullException.ThrowIfNull(search);
            if (!TryReserve(binding, launch, out _)) return false;
            bool accepted = false;
            try
            {
                accepted = search();
                return accepted;
            }
            finally
            {
                if (!accepted)
                    for (int offset = 0; offset < binding.ReservedCycles; offset++)
                    {
                        long cycle = Cycle(launch, offset);
                        occupied.Remove((binding.ResourceId, binding.Instance, cycle));
                        firstFree.Remove((binding.ResourceId, cycle));
                    }
            }
        }

        private long Cycle(int launch, int offset) =>
            period is int p ? ((long)launch + offset) % p : (long)launch + offset;

        public bool TryReserve(FunctionalUnitReservation binding, int launch, out long conflict) =>
            TryReserve(binding, launch, out conflict, default);

        private bool TryReserve(FunctionalUnitReservation binding, int launch, out long conflict, CancellationToken token)
        {
            conflict = -1;
            if (!binding.Feasible || launch < 0 || period is int ii && binding.ReservedCycles > ii)
                return false;
            int length = binding.ReservedCycles;
            for (int offset = 0; offset < length; offset++)
            {
                if ((offset & 63) == 0) token.ThrowIfCancellationRequested();
                long cycle = Cycle(launch, offset);
                if (!occupied.Contains((binding.ResourceId, binding.Instance, cycle))) continue;
                conflict = cycle;
                return false;
            }
            int committed = 0;
            try
            {
                for (; committed < length; committed++)
                {
                    if ((committed & 63) == 0) token.ThrowIfCancellationRequested();
                    occupied.Add((binding.ResourceId, binding.Instance, Cycle(launch, committed)));
                }
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException)
            {
                while (committed > 0)
                    occupied.Remove((binding.ResourceId, binding.Instance, Cycle(launch, --committed)));
                throw;
            }
            return true;
        }
    }

    public int ReadyCycle(int launch)
    {
        if (!Feasible || launch < 0) throw new InvalidDataException("Invalid functional unit reservation.");
        return ResultReadyAt(launch, ResultLatency);
    }

    // Shared by fixed issue, RAM commit planning and registered memory reads.
    public static int ResultReadyAt(int launch, int latency)
    {
        if (launch < 0 || latency < 0)
            throw new InvalidDataException("Invalid launch cycle or result latency.");
        return checked(launch + latency);
    }
}
