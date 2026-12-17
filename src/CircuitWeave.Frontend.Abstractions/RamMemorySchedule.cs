using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>One registered read per bank and cycle. Writes commit in source order
/// on parallel lanes, with the last enabled matching lane winning.</summary>
public sealed record RamMemoryPortPolicy(int WritePorts)
{
    public static RamMemoryPortPolicy? Parse(string? policy) => RamStagedPolicy.Parse(policy)?.Ports;
}

public enum RamRegisteredOperations { None, Add, Subtract, Multiply, AddAndMultiply }

/// <summary>Versioned constraints for the existing cyclic allocator. The canonical
/// selection participates only in architecture and descendant checkpoint identity.</summary>
public readonly record struct RamStagedPolicy(RamMemoryPortPolicy? Ports, RamRegisteredOperations Operations)
{
    public string? Opcode() => Operations switch
    {
        RamRegisteredOperations.None => null, RamRegisteredOperations.Add => "add",
        RamRegisteredOperations.Subtract => "sub", RamRegisteredOperations.Multiply => "mul",
        RamRegisteredOperations.AddAndMultiply => "add,mul",
        _ => throw new InvalidDataException("Unknown registered FU policy.")
    };

    public string Selection()
    {
        string? opcode = Opcode();
        if (Ports is { WritePorts: < 1 or > 4 } || Ports is null && opcode is null)
            throw new InvalidDataException("Expected a supported port or registered FU constraint.");
        string prefix = Ports is null ? "" : FormattableString.Invariant($"r1w{Ports.WritePorts}");
        return "v1-" + prefix + (opcode is null ? "" : (Ports is null ? "reg-" : "+reg-") + opcode);
    }

    public static RamStagedPolicy? Parse(string? selection)
    {
        if (selection is null || !selection.StartsWith("v1-", StringComparison.Ordinal)) return null;
        var tail = selection[3..];
        RamMemoryPortPolicy? ports = null;
        if (tail.Length >= 4 && tail.StartsWith("r1w", StringComparison.Ordinal) && tail[3] is >= '1' and <= '4')
        {
            ports = new(tail[3] - '0');
            if (tail.Length == 4) return new RamStagedPolicy(ports, RamRegisteredOperations.None);
            if (tail[4] != '+') return null;
            tail = tail[5..];
        }
        var ops = tail switch
        {
            "reg-add" => RamRegisteredOperations.Add, "reg-sub" => RamRegisteredOperations.Subtract,
            "reg-mul" => RamRegisteredOperations.Multiply, "reg-add,mul" => RamRegisteredOperations.AddAndMultiply,
            _ => RamRegisteredOperations.None
        };
        return ops == RamRegisteredOperations.None ? null : new RamStagedPolicy(ports, ops);
    }
}

public enum RamMemoryHazard { Raw, War, Waw }
public sealed record RamMemoryDependency(int From, int To, RamMemoryHazard Hazard, bool AcrossIteration);
public sealed record RamScheduledMemoryAccess(int Bank, string Region, int Phase, int Order, string Address,
    string Data, string? Guard, int InputVersion, int? OutputVersion, int Cycle, int Lane)
{
    public string ReadRegister() => $"cw_read_{Phase}_{Order}";
}

/// <summary>Dependency endpoints index Accesses. Cycle zero is block launch.
/// Version numbers are opaque identities. Backedges are identified by the loop witness.</summary>
public sealed record RamMemorySchedule(RamMemoryPortPolicy Policy,
    ImmutableArray<RamScheduledMemoryAccess> Accesses, ImmutableArray<RamMemoryDependency> Dependencies)
{
    public int ReadCycles(int phase) => Accesses.Where(a => a.Phase == phase && a.OutputVersion is null)
        .Select(a => a.Cycle + 1).DefaultIfEmpty().Max();

    public bool SameSchedule(RamMemorySchedule? other) => other is not null && Policy == other.Policy &&
        !other.Accesses.IsDefault && !other.Dependencies.IsDefault &&
        Accesses.SequenceEqual(other.Accesses) && Dependencies.SequenceEqual(other.Dependencies);

    // Check the physical reservation table before using its cycle indices in
    // readiness arithmetic. Full BIR replay additionally verifies completeness.
    internal bool MatchesReservations(RamAllocationPlan plan)
    {
        var regions = new Dictionary<int, string>();
        var reads = new HashSet<(int Phase, int Bank, int Cycle)>();
        var writes = new Dictionary<(int Phase, int Bank), int>();
        int phase = 0, order = -1;
        foreach (var access in Accesses)
        {
            if (access.Cycle is < 0 or >= RamAllocationPlan.MaximumPhysicalPhases || access.Order < 0 || access.Phase < phase ||
                access.Phase == phase && access.Order <= order || string.IsNullOrWhiteSpace(access.Region) ||
                string.IsNullOrWhiteSpace(access.Address) || string.IsNullOrWhiteSpace(access.Data)) return false;
            phase = access.Phase;
            order = access.Order;
            if (!regions.TryAdd(access.Bank, access.Region) && regions[access.Bank] != access.Region) return false;
            if (access.OutputVersion is null)
            {
                if (access.Lane != 0 || !reads.Add((phase, access.Bank, access.Cycle))) return false;
            }
            else
            {
                var key = (phase, access.Bank);
                if (access.Lane != writes.GetValueOrDefault(key)) return false;
                writes[key] = access.Lane + 1;
            }
        }
        if (regions.Values.Distinct(StringComparer.Ordinal).Count() != regions.Count) return false;
        foreach (var write in Accesses)
            if (write.OutputVersion.HasValue && write.Cycle != plan.CommitOffset(write.Phase)) return false;
        foreach (var edge in Dependencies)
        {
            if (edge is null || (uint)edge.From >= Accesses.Length || (uint)edge.To >= Accesses.Length) return false;
            var from = Accesses[edge.From];
            var to = Accesses[edge.To];
            if (from.Bank != to.Bank || from.OutputVersion is null && to.OutputVersion is null ||
                !edge.AcrossIteration && from.Phase == to.Phase && from.Order >= to.Order ||
                edge.Hazard != Hazard(from, to)) return false;
        }
        return true;
    }

    private static RamMemoryHazard Hazard(RamScheduledMemoryAccess from, RamScheduledMemoryAccess to) =>
        from.OutputVersion is null ? RamMemoryHazard.War :
        to.OutputVersion is null ? RamMemoryHazard.Raw : RamMemoryHazard.Waw;

    public static RamMemorySchedule Create(RamMemoryPortPolicy policy, ImmutableArray<RamBankLayout> banks,
        RamLoopBound loop, CancellationToken token, ImmutableArray<RamSharedUnit> units = default)
    {
        if (policy.WritePorts is < 1 or > 4 || banks.IsDefaultOrEmpty ||
            banks.Select(b => b.BackingRegion).Distinct(StringComparer.Ordinal).Count() != banks.Length ||
            loop.Phases.Length is < 1 or > 32) throw new InvalidDataException("Invalid RAM port domain.");
        var rows = ImmutableArray.CreateBuilder<RamScheduledMemoryAccess>();
        var phases = loop.Phases.ToDictionary(p => p.Block);
        var paths = new HashSet<(int From, int To, bool Carried)>();
        foreach (var start in loop.Phases)
        {
            var queue = new Queue<(RamControlPhase Phase, bool Carried)>();
            queue.Enqueue((start, false));
            while (queue.TryDequeue(out var item))
            {
                token.ThrowIfCancellationRequested();
                foreach (string? successor in new[] { item.Phase.TrueTarget, item.Phase.FalseTarget })
                {
                    if (successor is null) continue;
                    var target = phases[successor];
                    bool carried = item.Carried || item.Phase.Block == loop.Latch && successor == loop.Header;
                    if (paths.Add((start.Phase, target.Phase, carried))) queue.Enqueue((target, carried));
                }
            }
        }
        // One next-free cycle per independent backing region. A producer in
        // another bank delays issue only when its registered data is required.
        foreach (var group in banks.SelectMany(b => b.Accesses.Select(a => (Bank: b, Access: a)))
            .OrderBy(x => x.Access.Phase).ThenBy(x => x.Access.Order).GroupBy(x => x.Access.Phase))
        {
            var writes = new int[banks.Length];
            var free = new int[banks.Length];
            var ready = new Dictionary<int, int>();
            int first = rows.Count;
            foreach (var (bank, a) in group)
            {
                token.ThrowIfCancellationRequested();
                int lane = a.IsWrite ? writes[bank.Ordinal]++ : 0;
                if (lane >= policy.WritePorts)
                    throw new RamCapacityUnavailableException($"Bank {bank.Ordinal}, phase {a.Phase} needs more atomic write lanes.")
                    {
                        AtomicWriteDemand = new(bank.Ordinal, a.Phase,
                            group.Count(row => row.Bank.Ordinal == bank.Ordinal && row.Access.IsWrite), policy.WritePorts)
                    };
                int issue = free[bank.Ordinal];
                if (a.RequiredReadOrders.IsDefault) issue = free.Max();
                else foreach (int producer in a.RequiredReadOrders)
                {
                    if (!ready.TryGetValue(producer, out int available))
                        throw new InvalidDataException("Memory dependency is not a preceding read.");
                    issue = Math.Max(issue, available);
                }
                if (!a.IsWrite) ready.Add(a.Order, free[bank.Ordinal] = issue + 1);
                rows.Add(new(bank.Ordinal, bank.BackingRegion, a.Phase, a.Order, a.IndexValue, a.DataValue,
                    a.GuardValueId, a.InputVersion, a.OutputVersion, issue, lane));
                if (rows.Count > 512) throw new InvalidDataException("RAM port schedule exceeds the access limit.");
            }
            int commit = free.Max() + (units.IsDefaultOrEmpty ? 0 : units.Where(u => u.Uses.Any(use => use.Phase == group.Key))
                .Select(u => u.Timing?.ResultLatency ?? 0).DefaultIfEmpty().Max());
            for (int i = first; i < rows.Count; i++)
                if (rows[i].OutputVersion.HasValue) rows[i] = rows[i] with { Cycle = commit };
        }
        var dependencies = ImmutableArray.CreateBuilder<RamMemoryDependency>();
        for (int i = 0; i < rows.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var x = rows[i];
            for (int j = 0; j < rows.Count; j++)
            {
                var y = rows[j];
                if (x.Bank != y.Bank || x.OutputVersion is null && y.OutputVersion is null) continue;
                var hazard = Hazard(x, y);
                if (x.Phase == y.Phase ? x.Order < y.Order : paths.Contains((x.Phase, y.Phase, false)))
                    dependencies.Add(new(i, j, hazard, false));
                if (paths.Contains((x.Phase, y.Phase, true))) dependencies.Add(new(i, j, hazard, true));
                if (dependencies.Count > 16384) throw new InvalidDataException("RAM dependency graph exceeds the edge limit.");
            }
        }
        return new(policy, rows.ToImmutable(), dependencies.ToImmutable());
    }
}