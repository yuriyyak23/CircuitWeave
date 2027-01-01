using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

/// <summary>Compares the logical memory effects of two independently replayed C618 variants.</summary>
public static class GuardedRamPairComparison
{
    /// <summary>
    /// Requires v1-r1w1 and v1-r1w2 plans from exact BIR-backed replays. The replays
    /// establish guard exclusivity and HWIR wiring. This comparison checks the
    /// logical effects and the observed physical sharing of those replayed plans.
    /// </summary>
    public static void RequireEquivalentAllocations(RamAllocationPlan shared, RamAllocationPlan separate,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(separate);
        static InvalidDataException Refuse(string reason) => new("FG11-GUARDED-PAIR: " + reason);

        if (shared.Opcode != "v1-r1w1" || separate.Opcode != "v1-r1w2" ||
            shared.BirSha256 is not { Length: 64 } bir || !bir.All(char.IsAsciiHexDigitLower) ||
            shared.BirSha256 != separate.BirSha256 ||
            shared.Phases.IsDefaultOrEmpty || shared.Phases.Length > 32 ||
            separate.Phases.IsDefault || !shared.Phases.SequenceEqual(separate.Phases) ||
            shared.Banks.IsDefaultOrEmpty || separate.Banks.IsDefault || !shared.Banks.SequenceEqual(separate.Banks) ||
            !shared.TryReservations(out _) || !separate.TryReservations(out _) ||
            shared.MemorySchedule is not { Policy.WritePorts: 1 } a ||
            separate.MemorySchedule is not { Policy.WritePorts: 2 } b)
            throw Refuse("Expected valid one- and two-write-port plans for the same BIR, phases and banks.");

        if (a.Accesses.IsDefaultOrEmpty || b.Accesses.IsDefault ||
            a.Accesses.Length != b.Accesses.Length || a.Accesses.Length > 512 ||
            a.Dependencies.IsDefault || b.Dependencies.IsDefault ||
            a.Dependencies.Length > 16384 || !a.Dependencies.SequenceEqual(b.Dependencies))
            throw Refuse("Logical access or hazard inventories differ.");

        for (int i = 0; i < a.Accesses.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var x = a.Accesses[i];
            var y = b.Accesses[i];
            if (x is null || y is null || x.Phase < 1 || x.Phase > shared.Phases.Length ||
                x.Bank < 0 || x.Bank >= shared.Banks.Length ||
                x.Cycle < 0 || x.Cycle >= RamAllocationPlan.MaximumPhysicalPhases ||
                y.Cycle < 0 || y.Cycle >= RamAllocationPlan.MaximumPhysicalPhases ||
                x.Lane != 0 ||
                y.Lane < 0 || y.Lane >= (y.OutputVersion.HasValue ? 2 : 1) ||
                string.IsNullOrWhiteSpace(x.Address) || string.IsNullOrWhiteSpace(x.Data) ||
                string.IsNullOrWhiteSpace(x.Region) || x.Order < 0 ||
                x != (y with { Cycle = x.Cycle, Lane = x.Lane }))
                throw Refuse($"Logical access {i} differs.");
        }

        foreach (var edge in a.Dependencies)
        {
            token.ThrowIfCancellationRequested();
            if (edge is null || edge.From < 0 || edge.From >= a.Accesses.Length ||
                edge.To < 0 || edge.To >= a.Accesses.Length || !Enum.IsDefined(edge.Hazard))
                throw Refuse("Hazard endpoint or kind is invalid.");
        }

        // C618 packs adjacent writes in source order only when the guards
        // are distinct and independently proved exclusive during BIR replay.
        bool actualSharing = false;
        foreach (var group in a.Accesses.Where(row => row.OutputVersion.HasValue)
                     .GroupBy(row => (row.Phase, row.Bank)))
        {
            token.ThrowIfCancellationRequested();
            var writes = group.ToArray();
            if (writes.Any(row => row.Lane != 0) || writes.Length > 2)
                throw Refuse("Shared plan exceeds its single write lane.");
            var other = b.Accesses.Where(row => row.Phase == group.Key.Phase &&
                row.Bank == group.Key.Bank && row.OutputVersion.HasValue).ToArray();
            if (other.Length != writes.Length || other.Any(row => row.Lane is < 0 or > 1) ||
                other.Select(row => row.Lane).Distinct().Count() != other.Length)
                throw Refuse("Separate plan does not reserve distinct write lanes.");

            if (writes.Length == 2)
            {
                if (writes[0].Cycle != writes[1].Cycle ||
                    string.IsNullOrWhiteSpace(writes[0].Guard) || string.IsNullOrWhiteSpace(writes[1].Guard) ||
                    writes[0].Guard == writes[1].Guard)
                    throw Refuse("Shared lane lacks distinct guarded writes in one cycle.");

                // Reads observe the active version without defining one. Each
                // write defines a fresh SSA version even when its guard is false.
                var accesses = a.Accesses.Where(row => row.Phase == group.Key.Phase &&
                    row.Bank == group.Key.Bank).ToArray();
                int version = accesses[0].InputVersion;
                if (version < 0)
                    throw Refuse("Shared lane has an invalid entry memory version.");
                var definitions = new HashSet<int> { version };
                int previousOrder = -1;
                foreach (var access in accesses)
                {
                    token.ThrowIfCancellationRequested();
                    if (access.Order <= previousOrder || access.InputVersion != version)
                        throw Refuse("Shared lane memory versions or access order are discontinuous.");
                    previousOrder = access.Order;
                    if (access.OutputVersion is int output)
                    {
                        if (output < 0 || !definitions.Add(output))
                            throw Refuse("Shared lane write does not define a fresh memory version.");
                        version = output;
                    }
                }
                actualSharing = true;
            }
        }

        if (!actualSharing)
            throw Refuse("The first plan contains no shared guarded write lane.");
    }
}
