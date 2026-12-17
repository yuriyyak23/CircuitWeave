using System.Collections.Immutable;

namespace CircuitWeave.Frontend;

/// <summary>One registered read per bank and cycle. Writes commit in source order
/// on parallel lanes, with the last enabled matching lane winning.</summary>
public sealed record RamMemoryPortPolicy(int WritePorts)
{
    public static RamMemoryPortPolicy? Parse(string? policy) => policy switch
    {
        "v1-r1w1" => new(1), "v1-r1w2" => new(2), "v1-r1w3" => new(3), "v1-r1w4" => new(4),
        _ => null
    };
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
    public int ReadCycles(int phase) => Accesses.Count(a => a.Phase == phase && a.OutputVersion is null);

    public static RamMemorySchedule Create(RamMemoryPortPolicy policy, ImmutableArray<RamBankLayout> banks,
        RamLoopBound loop, CancellationToken token)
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
        // Serialize reads in statement order even across banks. This also covers
        // address, data and guard dependencies through arbitrary scalar expressions.
        foreach (var group in banks.SelectMany(b => b.Accesses.Select(a => (Bank: b, Access: a)))
            .OrderBy(x => x.Access.Phase).ThenBy(x => x.Access.Order).GroupBy(x => x.Access.Phase))
        {
            var writes = new int[banks.Length];
            int reads = group.Count(x => !x.Access.IsWrite), cycle = 0;
            foreach (var (bank, a) in group)
            {
                token.ThrowIfCancellationRequested();
                int lane = a.IsWrite ? writes[bank.Ordinal]++ : 0;
                if (lane >= policy.WritePorts)
                    throw new RamCapacityUnavailableException($"Bank {bank.Ordinal}, phase {a.Phase} needs more atomic write lanes.");
                rows.Add(new(bank.Ordinal, bank.BackingRegion, a.Phase, a.Order, a.IndexValue, a.DataValue,
                    a.GuardValueId, a.InputVersion, a.OutputVersion, a.IsWrite ? reads : cycle++, lane));
                if (rows.Count > 512) throw new InvalidDataException("RAM port schedule exceeds the access limit.");
            }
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
                var hazard = x.OutputVersion is null ? RamMemoryHazard.War :
                    y.OutputVersion is null ? RamMemoryHazard.Raw : RamMemoryHazard.Waw;
                if (x.Phase == y.Phase ? x.Order < y.Order : paths.Contains((x.Phase, y.Phase, false)))
                    dependencies.Add(new(i, j, hazard, false));
                if (paths.Contains((x.Phase, y.Phase, true))) dependencies.Add(new(i, j, hazard, true));
                if (dependencies.Count > 16384) throw new InvalidDataException("RAM dependency graph exceeds the edge limit.");
            }
        }
        return new(policy, rows.ToImmutable(), dependencies.ToImmutable());
    }
}