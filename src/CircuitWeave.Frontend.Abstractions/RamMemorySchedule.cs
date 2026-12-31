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
[method: System.Text.Json.Serialization.JsonConstructor]
public readonly record struct RamStagedPolicy(RamMemoryPortPolicy? Ports, RamRegisteredOperations Operations,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? AddChannels = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? MulChannels = null)
{
    public RamStagedPolicy(RamMemoryPortPolicy? ports, RamRegisteredOperations operations)
        : this(ports, operations, null, null) { }

    public void Deconstruct(out RamMemoryPortPolicy? ports, out RamRegisteredOperations operations) =>
        (ports, operations) = (Ports, Operations);

    public string? Opcode() => Operations switch
    {
        RamRegisteredOperations.None => null, RamRegisteredOperations.Add => "add",
        RamRegisteredOperations.Subtract => "sub", RamRegisteredOperations.Multiply => "mul",
        RamRegisteredOperations.AddAndMultiply => "add,mul",
        _ => throw new InvalidDataException("Unknown registered FU policy.")
    };

    public string Selection()
    {
        if (AddChannels.HasValue || MulChannels.HasValue)
        {
            if (Ports is not { WritePorts: >= 1 and <= 4 } || Operations != RamRegisteredOperations.None ||
                AddChannels is not > 0 || MulChannels is not > 0)
                throw new InvalidDataException("Invalid composed channel and port constraints.");
            return FormattableString.Invariant($"v2-r1w{Ports.WritePorts}+add{AddChannels},mul{MulChannels}");
        }
        string? opcode = Opcode();
        if (Ports is { WritePorts: < 1 or > 4 } || Ports is null && opcode is null)
            throw new InvalidDataException("Expected a supported port or registered FU constraint.");
        string prefix = Ports is null ? "" : FormattableString.Invariant($"r1w{Ports.WritePorts}");
        return "v1-" + prefix + (opcode is null ? "" : (Ports is null ? "reg-" : "+reg-") + opcode);
    }

    public static RamStagedPolicy? Parse(string? selection)
    {
        if (selection is not null && selection.StartsWith("v2-r1w", StringComparison.Ordinal))
        {
            if (selection.Length < 9 || !selection.AsSpan(8).StartsWith("add", StringComparison.Ordinal) || selection[6] is < '1' or > '4' || selection[7] != '+' ||
                !RamAllocationPlan.TryChannelCounts(selection[8..], out int add, out int mul)) return null;
            return new RamStagedPolicy(new(selection[6] - '0'), RamRegisteredOperations.None, add, mul);
        }
        if (selection is null || !selection.StartsWith("v1-", StringComparison.Ordinal)) return null;
        string tail = selection[3..];
        RamMemoryPortPolicy? ports = null;
        if (tail.Length >= 4 && tail.StartsWith("r1w", StringComparison.Ordinal) && tail[3] is >= '1' and <= '4')
        {
            ports = new(tail[3] - '0');
            if (tail.Length == 4) return new RamStagedPolicy(ports, RamRegisteredOperations.None);
            if (tail[4] != '+') return null;
            tail = tail[5..];
        }
        RamRegisteredOperations ops = tail switch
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
        .Select(a => FunctionalUnitReservation.ResultReadyAt(a.Cycle, 1)).DefaultIfEmpty().Max();

    public bool SameSchedule(RamMemorySchedule? other) => other is not null && Policy == other.Policy &&
        !other.Accesses.IsDefault && !other.Dependencies.IsDefault &&
        Accesses.SequenceEqual(other.Accesses) && Dependencies.SequenceEqual(other.Dependencies);

    // Check the physical reservation table before using its cycle indices in
    // readiness arithmetic. Full BIR replay additionally verifies completeness.
    internal bool MatchesReservations(Span<int> readCycles,
        FunctionalUnitReservation.Calendar?[] phaseCalendars)
    {
        if (Policy is not { WritePorts: >= 1 and <= 4 } || Accesses.IsDefault ||
            Dependencies.IsDefault || Accesses.Length > 512 || Dependencies.Length > 16384 ||
            readCycles.Length < 2 || phaseCalendars.Length != readCycles.Length) return false;
        Dictionary<int, string> regions = new Dictionary<int, string>();
        Dictionary<(int Phase, int Bank), int> nextRead = new Dictionary<(int Phase, int Bank), int>();
        Dictionary<(int Phase, int Bank), (int Lane, int Cycle, HashSet<string> Guards)> writes = new();
        int phase = 0, order = -1;
        foreach (RamScheduledMemoryAccess? access in Accesses)
        {
            if (access is null || access.Phase < 1 || access.Phase >= readCycles.Length ||
                access.Bank < 0 || access.Lane < 0 || access.Lane >= Policy.WritePorts ||
                access.Cycle is < 0 or >= RamAllocationPlan.MaximumPhysicalPhases || access.Order < 0 || access.Phase < phase ||
                access.Phase == phase && access.Order <= order || string.IsNullOrWhiteSpace(access.Region) ||
                string.IsNullOrWhiteSpace(access.Address) || string.IsNullOrWhiteSpace(access.Data)) return false;
            FunctionalUnitReservation.Calendar ports = phaseCalendars[access.Phase] ??= new FunctionalUnitReservation.Calendar();
            bool read = access.OutputVersion is null;
            string resourceId = (read ? "read/" : "write/") + access.Region;
            int capacity = read ? 1 : Policy.WritePorts;
            FunctionalUnitReservation binding = new FunctionalUnitReservation(resourceId,
                capacity, access.Lane, read ? 1 : 0, 1, 1, null);
            ResourceDescriptor descriptor = new ResourceDescriptor(resourceId,
                read ? ResourceKind.MemoryReadPort : ResourceKind.MemoryWritePort,
                ResourceTimeDomain.EnabledCycles, $"bank:{access.Bank}:{access.Region}", capacity);
            bool sharedWrite = false;
            if (!read)
            {
                var key = (access.Phase, access.Bank);
                if (writes.TryGetValue(key, out var previousWrite))
                {
                    if (access.Lane == previousWrite.Lane)
                    {
                        if (access.Cycle != previousWrite.Cycle || string.IsNullOrWhiteSpace(access.Guard) ||
                            previousWrite.Guards.Count == 0 || !previousWrite.Guards.Add(access.Guard)) return false;
                        sharedWrite = true;
                    }
                    else if (access.Lane != previousWrite.Lane + 1) return false;
                }
                else if (access.Lane != 0) return false;
                if (!sharedWrite)
                {
                    HashSet<string> guards = new(StringComparer.Ordinal);
                    if (!string.IsNullOrWhiteSpace(access.Guard)) guards.Add(access.Guard);
                    writes[key] = (access.Lane, access.Cycle, guards);
                }
            }
            // A repeated lane is a single physical reservation. Its exclusion
            // proof is recomputed from BIR during projection and cold replay.
            if (!sharedWrite && !ports.TryReserve(binding, descriptor, access.Cycle, out _)) return false;
            phase = access.Phase;
            order = access.Order;
            if (!regions.TryAdd(access.Bank, access.Region) && regions[access.Bank] != access.Region) return false;
            if (access.OutputVersion is null)
            {
                (int phase, int Bank) key = (phase, access.Bank);
                if (access.Lane != 0 || access.Cycle < nextRead.GetValueOrDefault(key)) return false;
                nextRead[key] = binding.ReadyCycle(access.Cycle);
                readCycles[phase] = Math.Max(readCycles[phase], nextRead[key]);
            }
        }
        if (regions.Values.Distinct(StringComparer.Ordinal).Count() != regions.Count) return false;
        // The planner emits (from, to, same-iteration before carried).
        // Reject duplicate or reordered edges even before the full CFG replay.
        (int From, int To, bool Carried) previous = (-1, -1, false);
        foreach (RamMemoryDependency? edge in Dependencies)
        {
            if (edge is null || (uint)edge.From >= Accesses.Length || (uint)edge.To >= Accesses.Length ||
                previous.CompareTo((edge.From, edge.To, edge.AcrossIteration)) >= 0) return false;
            previous = (edge.From, edge.To, edge.AcrossIteration);
            RamScheduledMemoryAccess from = Accesses[edge.From];
            RamScheduledMemoryAccess to = Accesses[edge.To];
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
        RamLoopBound loop, CancellationToken token, ImmutableArray<RamSharedUnit> units = default) =>
        Create(policy, banks, loop, token, units, null);

    public static RamMemorySchedule Create(RamMemoryPortPolicy policy, ImmutableArray<RamBankLayout> banks,
        RamLoopBound loop, CancellationToken token, ImmutableArray<RamSharedUnit> units,
        Func<int, int, int, bool>? writesDisjoint) =>
        new Prepared(banks, loop, writesDisjoint).Bind(policy, units, token);

    /// <summary>One immutable BIR scope. Only hazard edges survive across physical selections.
    /// The lane, read readiness, atomic write demand and commit cycles are always rebound.</summary>
    public sealed class Prepared(ImmutableArray<RamBankLayout> banks, RamLoopBound loop,
        Func<int, int, int, bool>? writesDisjoint)
    {
        private ImmutableArray<RamMemoryDependency> dependencies;

        public Prepared(ImmutableArray<RamBankLayout> banks, RamLoopBound loop) : this(banks, loop, null) { }

        public RamMemorySchedule Bind(RamMemoryPortPolicy policy, ImmutableArray<RamSharedUnit> units,
            CancellationToken token) => Bind(policy, units, token, null);

        internal RamMemorySchedule Bind(RamMemoryPortPolicy policy, ImmutableArray<RamSharedUnit> units,
            CancellationToken token, Action<int, int, FunctionalUnitReservation.Calendar>? reserveUnits)
        {
            token.ThrowIfCancellationRequested();
            ImmutableArray<RamScheduledMemoryAccess> accesses = AllocateAccesses(policy, banks, loop, token, units,
                reserveUnits, writesDisjoint);
            // DeriveDependencies depends only on stable bank, phase, source order,
            // read/write kind and CFG. AllocateAccesses preserves that order.
            ImmutableArray<RamMemoryDependency> edges = ImmutableInterlocked.InterlockedCompareExchange(ref dependencies, default, default);
            if (edges.IsDefault)
            {
                edges = DeriveDependencies(accesses, loop, token);
                token.ThrowIfCancellationRequested();
                ImmutableInterlocked.InterlockedCompareExchange(ref dependencies, edges, default);
            }
            return new(policy, accesses, edges);
        }
    }

    private static ImmutableArray<RamScheduledMemoryAccess> AllocateAccesses(RamMemoryPortPolicy policy,
        ImmutableArray<RamBankLayout> banks, RamLoopBound loop, CancellationToken token,
        ImmutableArray<RamSharedUnit> units,
        Action<int, int, FunctionalUnitReservation.Calendar>? reserveUnits,
        Func<int, int, int, bool>? writesDisjoint)
    {
        if (policy.WritePorts is < 1 or > 4 || banks.IsDefaultOrEmpty ||
            banks.Where((b, i) => b is null || b.Ordinal != i || string.IsNullOrWhiteSpace(b.BackingRegion)).Any() ||
            banks.Select(b => b.BackingRegion).Distinct(StringComparer.Ordinal).Count() != banks.Length ||
            loop.Phases.IsDefaultOrEmpty || loop.Phases.Length > 32 || loop.Banks.IsDefault || loop.Banks.Length != banks.Length)
            throw new InvalidDataException("Invalid RAM port domain.");
        // Validate the bounded source domain before LINQ materializes and sorts it.
        // This keeps malformed producer references and oversized snapshots from
        // consuming allocator work or changing the canonical emitted order.
        int accessCount = 0;
        Dictionary<(int Phase, int Bank), int> demand = new Dictionary<(int Phase, int Bank), int>();
        HashSet<(int Phase, int Order)> sourceOrders = new HashSet<(int Phase, int Order)>();
        HashSet<(int Phase, int Order)> readOrders = new HashSet<(int Phase, int Order)>();
        foreach (RamBankLayout bank in banks)
        {
            if (bank.Accesses.IsDefault) throw new InvalidDataException("RAM bank accesses are missing.");
            accessCount = checked(accessCount + bank.Accesses.Length);
            if (accessCount > 512) throw new InvalidDataException("RAM port schedule exceeds the access limit.");
            RamLoopBank? witness = loop.Banks[bank.Ordinal];
            if (witness is null || witness.Target != bank.Target ||
                bank.Accesses.Count(a => a is not null && !a.IsWrite) != witness.ReadCount ||
                bank.Accesses.Count(a => a is not null && a.IsWrite) != witness.WriteCount)
                throw new InvalidDataException("RAM bank accesses differ from the loop witness.");
            foreach (RamBankAccess? access in bank.Accesses)
            {
                token.ThrowIfCancellationRequested();
                if (access is null || access.Phase < 1 || access.Phase > loop.Phases.Length || access.Order < 0 ||
                    !sourceOrders.Add((access.Phase, access.Order)) ||
                    !access.RequiredReadOrders.IsDefault && (access.RequiredReadOrders.Length > 512 ||
                        access.RequiredReadOrders.Any(order => order < 0 || order >= access.Order)))
                    throw new InvalidDataException("Invalid RAM access order or producer reference.");
                if (!access.IsWrite) readOrders.Add((access.Phase, access.Order));
                else
                {
                    (int Phase, int Ordinal) key = (access.Phase, bank.Ordinal);
                    demand[key] = demand.GetValueOrDefault(key) + 1;
                }
            }
        }
        foreach (RamBankLayout bank in banks)
            foreach (RamBankAccess access in bank.Accesses)
            {
                token.ThrowIfCancellationRequested();
                if (!access.RequiredReadOrders.IsDefault &&
                    access.RequiredReadOrders.Any(order => !readOrders.Contains((access.Phase, order))))
                    throw new InvalidDataException("Memory dependency is not a preceding read in the same phase.");
            }
        // All writes to one bank in a phase commit together. Only an overflow
        // needs proof-based packing. Groups remain contiguous in source order
        // so physical lane priority preserves last-enabled-wins semantics.
        Dictionary<(int Phase, int Bank, int Order), int> packedLanes = new();
        foreach (((int phase, int bank), int count) in demand.OrderBy(x => x.Key.Phase).ThenBy(x => x.Key.Bank))
            if (count > policy.WritePorts)
            {
                List<RamBankAccess> group = [];
                int lane = 0;
                foreach (RamBankAccess write in banks[bank].Accesses.Where(a => a.Phase == phase && a.IsWrite).OrderBy(a => a.Order))
                {
                    token.ThrowIfCancellationRequested();
                    bool fits = group.Count == 0 || !string.IsNullOrWhiteSpace(write.GuardValueId) && group.All(prior =>
                        !string.IsNullOrWhiteSpace(prior.GuardValueId) && prior.GuardValueId != write.GuardValueId &&
                        writesDisjoint is not null && writesDisjoint(phase, prior.Order, write.Order));
                    if (!fits) { lane++; group.Clear(); }
                    packedLanes.Add((phase, bank, write.Order), lane);
                    group.Add(write);
                }
                if (lane >= policy.WritePorts) throw new RamCapacityUnavailableException($"Bank {bank}, phase {phase} needs more atomic write lanes.")
                {
                    AtomicWriteDemand = new(bank, phase, lane + 1, policy.WritePorts)
                };
            }
        ImmutableArray<RamScheduledMemoryAccess>.Builder rows = ImmutableArray.CreateBuilder<RamScheduledMemoryAccess>(accessCount);
        // One next-free cycle per independent backing region. A producer in
        // another bank delays issue only when its registered data is required.
        ILookup<int, (RamBankLayout Bank, RamBankAccess Access)> accessesByPhase = banks.SelectMany(b => b.Accesses.Select(a => (Bank: b, Access: a)))
            .OrderBy(x => x.Access.Order).ToLookup(x => x.Access.Phase);
        // A phase without memory accesses can still issue functional units.
        // Give every phase its own shared calendar, including those phases.
        for (int phase = 1; phase <= loop.Phases.Length; phase++)
        {
            token.ThrowIfCancellationRequested();
            IEnumerable<(RamBankLayout Bank, RamBankAccess Access)> group = accessesByPhase[phase];
            FunctionalUnitReservation.Calendar calendar = new FunctionalUnitReservation.Calendar();
            int[] free = new int[banks.Length];
            int allReadsReady = 0;
            Dictionary<int, int> ready = new Dictionary<int, int>();
            int first = rows.Count;
            foreach ((RamBankLayout? bank, RamBankAccess? a) in group)
            {
                token.ThrowIfCancellationRequested();
                int lane = 0;
                int issue = 0;
                if (a.RequiredReadOrders.IsDefault) issue = allReadsReady;
                else foreach (int producer in a.RequiredReadOrders)
                {
                    if (!ready.TryGetValue(producer, out int available))
                        throw new InvalidDataException("Memory dependency is not a preceding read.");
                    issue = Math.Max(issue, available);
                }
                if (!a.IsWrite)
                {
                    string resourceId = "read/" + bank.BackingRegion;
                    FunctionalUnitReservation port = new FunctionalUnitReservation(resourceId, 1, 0, 1, 1, 1, null);
                    ResourceDescriptor descriptor = new ResourceDescriptor(resourceId, ResourceKind.MemoryReadPort,
                        ResourceTimeDomain.EnabledCycles, $"bank:{bank.Ordinal}:{bank.BackingRegion}", 1);
                    // Preserve program order even if a previous read waited on another bank.
                    int earliest = Math.Max(issue, free[bank.Ordinal]);
                    // Keep the measured demand even above the physical limit. The planner
                    // classifies that outcome after accounting for every phase and FU.
                    if (!calendar.TryPlace(port, descriptor, earliest, earliest,
                        token, out issue, out lane))
                        throw new InvalidDataException("Registered read conflicts with its bank readiness.");
                    int availableAt = port.ReadyCycle(issue);
                    ready.Add(a.Order, availableAt);
                    free[bank.Ordinal] = availableAt;
                    allReadsReady = Math.Max(allReadsReady, availableAt);
                }
                rows.Add(new(bank.Ordinal, bank.BackingRegion, a.Phase, a.Order, a.IndexValue, a.DataValue,
                    a.GuardValueId, a.InputVersion, a.OutputVersion, issue, lane));
                if (rows.Count > 512) throw new InvalidDataException("RAM port schedule exceeds the access limit.");
            }
            int commit = RamAllocationPlan.CommitWhenReady(phase, allReadsReady, units);
            reserveUnits?.Invoke(phase, allReadsReady, calendar);
            Dictionary<(int Bank, int Lane), int> reservedWrites = new();
            for (int i = first; i < rows.Count; i++)
            {
                RamScheduledMemoryAccess write = rows[i];
                if (!write.OutputVersion.HasValue) continue;
                if (packedLanes.TryGetValue((phase, write.Bank, write.Order), out int packedLane) &&
                    reservedWrites.TryGetValue((write.Bank, packedLane), out int existingLane))
                {
                    rows[i] = write with { Cycle = commit, Lane = existingLane };
                    continue;
                }
                string resourceId = "write/" + write.Region;
                FunctionalUnitReservation port = new FunctionalUnitReservation(resourceId, policy.WritePorts, 0, 0, 1, 1, null);
                ResourceDescriptor descriptor = new ResourceDescriptor(resourceId, ResourceKind.MemoryWritePort,
                    ResourceTimeDomain.EnabledCycles, $"bank:{write.Bank}:{write.Region}", policy.WritePorts);
                if (!calendar.TryPlace(port, descriptor, commit, commit, token, out _, out int lane))
                    throw new InvalidDataException("Atomic write calendar differs from the admitted bank demand.");
                if (packedLanes.TryGetValue((phase, write.Bank, write.Order), out packedLane))
                {
                    if (lane != packedLane) throw new InvalidDataException("Packed RAM write lane priority differs from the calendar.");
                    reservedWrites.Add((write.Bank, packedLane), lane);
                }
                rows[i] = write with { Cycle = commit, Lane = lane };
            }
        }
        return rows.ToImmutable();
    }

    // Reconstruct the full reachable hazard relation on replay. Checking each
    // supplied edge in isolation would allow a deleted RAW or backedge to pass.
    internal bool MatchesLoop(RamLoopBound loop)
    {
        if (Accesses.IsDefault || Accesses.Length > 512 || Dependencies.IsDefault ||
            Dependencies.Length > 16384 || Accesses.Any(a => a is null ||
                (uint)a.Bank >= loop.Banks.Length || a.Phase < 1 || a.Phase > loop.Phases.Length)) return false;
        for (int bank = 0; bank < loop.Banks.Length; bank++)
            if (Accesses.Count(a => a.Bank == bank && a.OutputVersion is null) != loop.Banks[bank].ReadCount ||
                Accesses.Count(a => a.Bank == bank && a.OutputVersion.HasValue) != loop.Banks[bank].WriteCount)
                return false;
        try { return Dependencies.SequenceEqual(DeriveDependencies(Accesses, loop, default)); }
        catch (InvalidDataException) { return false; }
    }

    private static ImmutableArray<RamMemoryDependency> DeriveDependencies(
        ImmutableArray<RamScheduledMemoryAccess> rows, RamLoopBound loop, CancellationToken token)
    {
        Dictionary<string, RamControlPhase> phases = new Dictionary<string, RamControlPhase>(StringComparer.Ordinal);
        foreach (RamControlPhase? phase in loop.Phases)
            if (phase is null || phase.Phase != phases.Count + 1 || string.IsNullOrEmpty(phase.Block) ||
                !phases.TryAdd(phase.Block, phase))
                throw new InvalidDataException("Ambiguous RAM control phase.");
        if (!loop.HasCanonicalLoop()) throw new InvalidDataException("Invalid RAM loop topology.");
        HashSet<(string id, string Header)> latches = loop.AllLoops().SelectMany(h => h.Latches.Select(id => (id, h.Header))).ToHashSet();
        HashSet<(int From, int To, bool Carried)> paths = new HashSet<(int From, int To, bool Carried)>();
        foreach (RamControlPhase start in loop.Phases)
        {
            Queue<(RamControlPhase Phase, bool Carried)> queue = new Queue<(RamControlPhase Phase, bool Carried)>();
            queue.Enqueue((start, false));
            while (queue.TryDequeue(out (RamControlPhase Phase, bool Carried) item))
            {
                token.ThrowIfCancellationRequested();
                foreach (string? successor in new[] { item.Phase.TrueTarget, item.Phase.FalseTarget })
                {
                    if (successor is null) continue;
                    if (!phases.TryGetValue(successor, out RamControlPhase? target)) throw new InvalidDataException("Missing RAM successor.");
                    bool carried = item.Carried || latches.Contains((item.Phase.Block, successor));
                    if (paths.Add((start.Phase, target.Phase, carried))) queue.Enqueue((target, carried));
                }
            }
        }
        // Preserve the canonical (from, to) order. A read only conflicts with
        // writes to its own bank, including on loop-carried paths.
        ILookup<int, int> byBank = Enumerable.Range(0, rows.Length).ToLookup(i => rows[i].Bank);
        ILookup<int, int> writesByBank = Enumerable.Range(0, rows.Length).Where(i => rows[i].OutputVersion.HasValue)
            .ToLookup(i => rows[i].Bank);
        ImmutableArray<RamMemoryDependency>.Builder dependencies = ImmutableArray.CreateBuilder<RamMemoryDependency>();
        for (int i = 0; i < rows.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            RamScheduledMemoryAccess x = rows[i];
            foreach (int j in (x.OutputVersion is null ? writesByBank : byBank)[x.Bank])
            {
                RamScheduledMemoryAccess y = rows[j];
                RamMemoryHazard hazard = Hazard(x, y);
                if (x.Phase == y.Phase ? x.Order < y.Order : paths.Contains((x.Phase, y.Phase, false)))
                    dependencies.Add(new(i, j, hazard, false));
                if (paths.Contains((x.Phase, y.Phase, true))) dependencies.Add(new(i, j, hazard, true));
                if (dependencies.Count > 16384) throw new InvalidDataException("RAM dependency graph exceeds the edge limit.");
            }
        }
        return dependencies.ToImmutable();
    }
}
