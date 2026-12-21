// Keep the existing SDK namespace while sharing the reservation with certificate verification.
namespace CircuitWeave.Frontend;

/// <summary>Kind of capacity represented by a calendar resource.</summary>
public enum ResourceKind { FunctionalUnit, MemoryReadPort, MemoryWritePort }

/// <summary>Timing coordinate used for resource occupancy. Enabled-cycle calendars
/// advance only along executable paths; clock-cycle calendars include stalls.</summary>
public enum ResourceTimeDomain { EnabledCycles, ClockCycles }

/// <summary>Stable identity and capacity contract for one allocatable resource pool.</summary>
public sealed record ResourceDescriptor(string ResourceId, ResourceKind Kind,
    ResourceTimeDomain TimeDomain, string BackingId, int Capacity)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(ResourceId) &&
        !string.IsNullOrWhiteSpace(BackingId) && Capacity > 0 &&
        Enum.IsDefined(Kind) && Enum.IsDefined(TimeDomain);
}

/// <summary>Reservation of one indexed instance. Gaps are measured along executable
/// paths in enabled cycles. Null means no second launch within the observed scope.</summary>
public sealed record FunctionalUnitReservation(string ResourceId, int Capacity, int Instance,
    int ResultLatency, int Occupancy, int IssueInterval, int? MinimumLaunchGap)
{
    public bool Feasible => !string.IsNullOrWhiteSpace(ResourceId) && Instance >= 0 && Instance < Capacity &&
        ResultLatency >= 0 && Occupancy >= 1 && IssueInterval >= 1 &&
        (MinimumLaunchGap is null || MinimumLaunchGap >= ReservedCycles);

    public int ReservedCycles => Math.Max(Occupancy, IssueInterval);

    /// <summary>Atomic occupancy check in one cycle domain. Use one
    /// table per mutually exclusive phase, or a periodic table for overlap.</summary>
    public sealed class Calendar
    {
        private readonly HashSet<(string Resource, int Instance, long Cycle)> occupied = [];
        private readonly int? period;
        // For a one-cycle request every lane below
        // this cursor is known occupied at the same cycle (or residue).
        private readonly Dictionary<(string Resource, long Cycle), int> firstFree = [];
        private readonly Dictionary<string, ResourceDescriptor> descriptors = new(StringComparer.Ordinal);
        private ResourceTimeDomain? timeDomain;

        public Calendar(int? initiationInterval = null)
        {
            if (initiationInterval is <= 0) throw new ArgumentOutOfRangeException(nameof(initiationInterval));
            period = initiationInterval;
        }

        /// <summary>Choose a placement under an explicit resource identity contract.
        /// Reusing an ID with different kind, domain, backing identity or capacity is rejected.</summary>
        public bool TryPlace(FunctionalUnitReservation pool, ResourceDescriptor descriptor,
            int earliest, int latest, CancellationToken token, out int launch, out int instance)
        {
            launch = instance = -1;
            token.ThrowIfCancellationRequested();
            if (!Matches(pool, descriptor) || !CanRegister(descriptor)) return false;
            latest = Math.Min(latest, LastRepresentableLaunch(pool));
            if (!TryPlace(pool, earliest, latest, token, out launch, out instance)) return false;
            Register(descriptor);
            return true;
        }

        /// <summary>Reserve an explicit resource binding after validating and registering
        /// its stable descriptor in this calendar.</summary>
        public bool TryReserve(FunctionalUnitReservation binding, ResourceDescriptor descriptor,
            int launch, out long conflict, CancellationToken token = default)
        {
            conflict = -1;
            token.ThrowIfCancellationRequested();
            if (!Matches(binding, descriptor) || !CanRegister(descriptor) ||
                launch > LastRepresentableLaunch(binding) ||
                !TryReserve(binding, launch, out conflict, token)) return false;
            Register(descriptor);
            return true;
        }

        private static bool Matches(FunctionalUnitReservation binding, ResourceDescriptor descriptor) =>
            descriptor is not null && descriptor.IsValid && binding.ResourceId == descriptor.ResourceId &&
            binding.Capacity == descriptor.Capacity && binding.Feasible;

        private static int LastRepresentableLaunch(FunctionalUnitReservation binding) =>
            int.MaxValue - Math.Max(binding.ResultLatency, binding.ReservedCycles - 1);

        private bool CanRegister(ResourceDescriptor descriptor)
        {
            if (timeDomain is { } domain && domain != descriptor.TimeDomain) return false;
            if (descriptors.TryGetValue(descriptor.ResourceId, out ResourceDescriptor? existing))
                return existing == descriptor;
            return true;
        }

        private void Register(ResourceDescriptor descriptor)
        {
            timeDomain = descriptor.TimeDomain;
            descriptors.TryAdd(descriptor.ResourceId, descriptor);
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
                (string ResourceId, long) key = (pool.ResourceId, period is int modulus ? cycle % modulus : cycle);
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
        public bool TryBranch(FunctionalUnitReservation binding, ResourceDescriptor descriptor,
            int launch, Func<bool> search, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(search);
            token.ThrowIfCancellationRequested();
            if (!Matches(binding, descriptor) || !CanRegister(descriptor) ||
                launch > LastRepresentableLaunch(binding) ||
                !TryReserve(binding, launch, out _, token)) return false;
            bool wasRegistered = descriptors.ContainsKey(descriptor.ResourceId);
            ResourceTimeDomain? previousDomain = timeDomain;
            Register(descriptor);
            bool accepted = false;
            try
            {
                accepted = search();
                return accepted;
            }
            finally
            {
                if (!accepted)
                {
                    Release(binding, launch);
                    if (!wasRegistered) descriptors.Remove(descriptor.ResourceId);
                    timeDomain = previousDomain;
                }
            }
        }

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
                if (!accepted) Release(binding, launch);
            }
        }

        private void Release(FunctionalUnitReservation binding, int launch)
        {
            for (int offset = 0; offset < binding.ReservedCycles; offset++)
            {
                long cycle = Cycle(launch, offset);
                occupied.Remove((binding.ResourceId, binding.Instance, cycle));
                firstFree.Remove((binding.ResourceId, cycle));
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
