using System.Collections.Immutable;
using CircuitWeave.HWIR;

[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(CircuitWeave.Frontend.FunctionalUnitReservation))]

namespace CircuitWeave.Frontend;

/// <summary>Physical decisions for one cyclic RAM boundary. Each bank is a register array.
/// Unit members are in operand steering order. Member zero is the mux fallback.</summary>
public sealed record RamAllocationPlan(string BirSha256, string? Opcode,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamRegisterBank> Banks,
    ImmutableArray<RamSharedUnit> Units)
{
    /// <summary>SDK register banks. The Studio v3/v2 interchange profile is narrower.</summary>
    public const int MaximumBankElements = 64;
    public const int MaximumPublishedBankElements = 16;

    public static bool SupportsBankDepth(int elements) =>
        elements is >= 2 and <= MaximumBankElements && System.Numerics.BitOperations.IsPow2(elements);

    // Derived from the admitted body on both fresh and retained paths. Never trust
    // a serialized estimate in place of counting the actual lowered operators.
    [System.Text.Json.Serialization.JsonIgnore]
    public RamOperatorDemand? MinimumOperators { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RamMemorySchedule? MemorySchedule { get; init; }

    // Positive canonical decimal counts give every physical policy one stage key.
    public static bool TryChannelCounts(string? policy, out int add, out int mul)
    {
        add = mul = 0;
        if (policy is not null && policy.StartsWith("v2-r1w", StringComparison.Ordinal))
        {
            if (policy.Length < 9 || policy[6] is < '1' or > '4' || policy[7] != '+') return false;
            policy = policy[8..];
        }
        if (policy is null || !policy.StartsWith("add", StringComparison.Ordinal)) return false;
        int split = policy.IndexOf(",mul", StringComparison.Ordinal);
        return split > 3 && Count(policy.AsSpan(3, split - 3), out add) &&
            Count(policy.AsSpan(split + 4), out mul);

        static bool Count(ReadOnlySpan<char> digits, out int value)
        {
            value = 0;
            if (digits.IsEmpty || digits[0] == '0') return false;
            foreach (char digit in digits)
            {
                if (!char.IsAsciiDigit(digit) || value > (int.MaxValue - (digit - '0')) / 10) return false;
                value = value * 10 + (digit - '0');
            }
            return true;
        }
    }

    public const int MaximumPhysicalPhases = 128;

    public static string? RegisteredOpcode(string? policy) => RamStagedPolicy.Parse(policy)?.Opcode();

    // The same physical implementation drives allocation and replay validation.
    public static RamUnitTiming? UnitTiming(string? policy) =>
        RegisteredOpcode(policy) is not null ? new(2, 2, 3) :
        policy == "mul3" ? new(3, 3, 4) : null;

    public static bool SupportsTemporalUnit(string? policy) =>
        policy is "add,mul" or "mul3" or "add" or "sub" or "mul" or "and" or "or" or "xor" ||
        RamStagedPolicy.Parse(policy) is not null || TryChannelCounts(policy, out _, out _);

    /// <summary>Bind bank accesses and issue slots in the same enabled-cycle calendar.</summary>
    public RamMemorySchedule BindMemoryPorts(RamMemorySchedule.Prepared schedule, RamMemoryPortPolicy policy,
        CancellationToken token, bool exploring = false)
    {
        Dictionary<string, (RamChannelPool Pool, int Instance)> lanes = ResourceLanes(ChannelPools());
        ILookup<int, (RamSharedUnit Unit, RamUnitUse Use)> issues = Units.SelectMany(unit => unit.Uses.Select(use => (Unit: unit, Use: use)))
            .ToLookup(issue => issue.Use.Phase);
        return schedule.Bind(policy, Units, token, (phase, reads, calendar) =>
        {
            foreach ((RamSharedUnit? unit, RamUnitUse? use) in issues[phase])
            {
                token.ThrowIfCancellationRequested();
                (RamChannelPool? pool, int instance) = lanes[unit.Id];
                RamUnitTiming timing = unit.Timing ?? new RamUnitTiming(0, 1, 1);
                FunctionalUnitReservation binding = new FunctionalUnitReservation(pool.ResourceId(), pool.Capacity, instance,
                    timing.ResultLatency, timing.Occupancy, timing.IssueInterval, null);
                if (!ReserveIssue(calendar, binding, reads, use, token))
                {
                    const string message = "Selected functional-unit lanes conflict in the RAM phase calendar.";
                    if (exploring) throw new RamCapacityUnavailableException(message, searchExhausted: true);
                    throw new InvalidDataException(message);
                }
            }
        });
    }

    // Shortest nonempty CFG walk between launches. A diagonal entry must
    // traverse a real backedge, so never seed it with zero.
    public bool TryReservations(out ImmutableArray<RamUnitReservation> reservations) =>
        TryReservations(out reservations, out _);

    // The legacy rows describe one physical lane each. This second projection
    // uses the same capacity/instance semantics as the fixed schedule.
    public bool TryReservations(out ImmutableArray<RamUnitReservation> reservations,
        out ImmutableDictionary<string, FunctionalUnitReservation> bindings)
    {
        reservations = [];
        bindings = ImmutableDictionary<string, FunctionalUnitReservation>.Empty;
        string? registered = RegisteredOpcode(Opcode);
        if (Phases.IsDefaultOrEmpty || Phases.Length > 32 || Units.IsDefault || Banks.IsDefaultOrEmpty ||
            (Opcode is null || MemorySchedule is not null && registered is null && !TryChannelCounts(Opcode, out _, out _)) != Units.IsEmpty ||
            RamMemoryPortPolicy.Parse(Opcode) != MemorySchedule?.Policy || Opcode is not null && !SupportsTemporalUnit(Opcode))
            return false;
        bool combined = (registered ?? Opcode) == "add,mul" || TryChannelCounts(Opcode, out _, out _);
        int n = Phases.Length;
        Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < n; i++)
            if (Phases[i] is not { } p || p.Phase != i + 1 || string.IsNullOrEmpty(p.Block) ||
                !index.TryAdd(p.Block, i)) return false;

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> results = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> originals = new HashSet<string>(StringComparer.Ordinal);
        if (MemorySchedule is { } schedule && (schedule.Policy is null || schedule.Accesses.IsDefault ||
            schedule.Dependencies.IsDefault || schedule.Accesses.Length > 512 || schedule.Dependencies.Length > 16384 ||
            schedule.Accesses.Any(a => a is null || a.Phase < 1 || a.Phase > n ||
                a.Bank < 0 || a.Bank >= Banks.Length || a.Lane < 0 || a.Lane >= schedule.Policy.WritePorts))) return false;
        RamUnitTiming? expectedTiming = UnitTiming(Opcode);
        foreach (RamSharedUnit? unit in Units)
        {
            if (unit is null || string.IsNullOrEmpty(unit.Id) || !ids.Add(unit.Id) ||
                unit.Uses.IsDefault || unit.Uses.Length < (expectedTiming is null ? 2 : 1) || unit.Uses.Length > n ||
                unit.Width is < 1 or > 64 ||
                unit.Timing != expectedTiming || registered is not null && !combined && unit.Opcode != registered ||
                (combined ? unit.Opcode is not ("add" or "mul") :
                    Opcode == "mul3" ? unit.Opcode != "mul" || unit.Width is not (32 or 64) :
                    unit.Opcode is not null && unit.Opcode != (registered ?? Opcode))) return false;
            int previous = 0;
            foreach (RamUnitUse? use in unit.Uses)
            {
                if (use is null || use.IssueOffset is < 0 or >= MaximumPhysicalPhases ||
                    use.IssueOffset != 0 && expectedTiming is null || use.Phase <= previous || use.Phase > n ||
                    string.IsNullOrEmpty(use.Result) || !results.Add(use.Result) ||
                    string.IsNullOrEmpty(use.Left) || string.IsNullOrEmpty(use.Right) ||
                    use.Consumers.IsDefault || use.Consumers.Any(string.IsNullOrEmpty) ||
                    use.Consumers.Distinct(StringComparer.Ordinal).Count() != use.Consumers.Length ||
                    string.IsNullOrEmpty(use.OriginalNode) || !originals.Add(use.OriginalNode)) return false;
                previous = use.Phase;
            }
        }

        // Validate the critical predecessor and all direct scheduled operands.
        // The planner additionally reconstructs transitive dependencies from BIR on replay.
        if (expectedTiming is { } registeredTiming)
        {
            Dictionary<string, RamUnitUse> scheduled = Units.SelectMany(u => u.Uses).ToDictionary(u => u.Result, StringComparer.Ordinal);
            int Ready(RamUnitUse producer) =>
                FunctionalUnitReservation.ResultReadyAt(producer.IssueOffset, registeredTiming.ResultLatency);
            foreach (RamUnitUse use in scheduled.Values)
            {
                if (use.ReadyAfter is { } predecessor)
                {
                    if (!scheduled.TryGetValue(predecessor, out RamUnitUse? producer) ||
                        producer.Phase != use.Phase || Ready(producer) != use.IssueOffset) return false;
                }
                else if (use.IssueOffset != 0) return false;
                if (scheduled.TryGetValue(use.Left, out RamUnitUse? lhs) && lhs.Phase == use.Phase && Ready(lhs) > use.IssueOffset ||
                    scheduled.TryGetValue(use.Right, out RamUnitUse? rhs) && rhs.Phase == use.Phase && Ready(rhs) > use.IssueOffset)
                    return false;
            }
        }
        else if (Units.Any(unit => unit.Uses.Any(use => use.ReadyAfter is not null))) return false;

        // The reservation check already visits every read. Use the same
        // readiness table for commit, CFG distances and all pairwise FU gaps.
        Span<int> reads = stackalloc int[n + 1];
        reads.Clear();
        FunctionalUnitReservation.Calendar?[] calendars = new FunctionalUnitReservation.Calendar?[n + 1];
        if (MemorySchedule is { } memory && !memory.MatchesReservations(reads, calendars)) return false;
        Span<int> commits = stackalloc int[n + 1];
        int physical = n;
        for (int phase = 1; phase <= n; phase++)
        {
            commits[phase] = CommitWhenReady(phase, reads[phase], Units);
            physical += commits[phase];
            if (physical > MaximumPhysicalPhases) return false;
        }
        if (MemorySchedule is { } timed)
            foreach (RamScheduledMemoryAccess access in timed.Accesses)
                if (access.OutputVersion.HasValue && access.Cycle != commits[access.Phase]) return false;
        const int unreachable = int.MaxValue / 2;
        int[,] distance = new int[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++) distance[i, j] = unreachable;
            foreach (string? target in new[] { Phases[i].TrueTarget, Phases[i].FalseTarget })
            {
                if (target is null) continue;
                if (!index.TryGetValue(target, out int next)) return false;
                // Split product traverses launch, partial and result before commit.
                distance[i, next] = commits[i + 1] + 1;
            }
        }
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    distance[i, j] = Math.Min(distance[i, j], distance[i, k] + distance[k, j]);

        ImmutableArray<RamChannelPool> pools = ChannelPools();
        if (combined && (!pools.Any(p => p.Opcode == "add") || !pools.Any(p => p.Opcode == "mul"))) return false;
        if (pools.Any(pool => pool.PeakConcurrentIssues > pool.Capacity)) return false;
        Dictionary<string, (RamChannelPool Pool, int Instance)> lanes = ResourceLanes(pools);
        ImmutableDictionary<string, FunctionalUnitReservation>.Builder assigned = ImmutableDictionary.CreateBuilder<string, FunctionalUnitReservation>(StringComparer.Ordinal);
        ImmutableArray<RamUnitReservation>.Builder rows = ImmutableArray.CreateBuilder<RamUnitReservation>(Units.Length);
        foreach (RamSharedUnit unit in Units)
        {
            RamUnitTiming timing = unit.Timing ?? new RamUnitTiming(0, 1, 1);

            int gap = unreachable;
            foreach (RamUnitUse from in unit.Uses)
                foreach (RamUnitUse to in unit.Uses)
                {
                    int path = distance[from.Phase - 1, to.Phase - 1];
                    if (path != unreachable)
                        gap = Math.Min(gap, path - reads[from.Phase] - from.IssueOffset + reads[to.Phase] + to.IssueOffset);
                }
            RamUnitReservation reservation = new RamUnitReservation(unit.Id, 1, timing, gap == unreachable ? null : gap);
            (RamChannelPool? pool, int instance) = lanes[unit.Id];
            FunctionalUnitReservation binding = reservation.AsFunctionalUnit() with
            {
                ResourceId = pool.ResourceId(),
                Capacity = pool.Capacity,
                Instance = instance
            };
            if (!binding.Feasible) return false;
            foreach (RamUnitUse use in unit.Uses)
            {
                // Registered operands sample after the final scheduled load.
                int commit = commits[use.Phase];
                FunctionalUnitReservation.Calendar calendar = calendars[use.Phase] ??= new FunctionalUnitReservation.Calendar();
                if (binding.ReadyCycle(reads[use.Phase] + use.IssueOffset) > commit ||
                    !ReserveIssue(calendar, binding, reads[use.Phase], use)) return false;
                assigned.Add(use.Result, binding);
            }
            rows.Add(reservation);
        }
        if (TryChannelCounts(Opcode, out int add, out int mul))
        {
            if (pools.Length != 2 || pools[0].Opcode != "add" || pools[1].Opcode != "mul" ||
                pools[0].Capacity != add || pools[1].Capacity != mul ||
                pools.Any(pool => pool.PeakConcurrentIssues != pool.Capacity)) return false;
        }
        bindings = assigned.ToImmutable();
        reservations = rows.MoveToImmutable();
        return true;
    }

    private static Dictionary<string, (RamChannelPool Pool, int Instance)> ResourceLanes(ImmutableArray<RamChannelPool> pools)
    {
        Dictionary<string, (RamChannelPool, int)> lanes = new Dictionary<string, (RamChannelPool, int)>(StringComparer.Ordinal);
        foreach (RamChannelPool pool in pools)
            for (int lane = 0; lane < pool.ChannelIds.Length; lane++)
                lanes.Add(pool.ChannelIds[lane], (pool, lane));
        return lanes;
    }

    private static bool ReserveIssue(FunctionalUnitReservation.Calendar calendar, FunctionalUnitReservation binding,
        int reads, RamUnitUse use, CancellationToken token = default) =>
        calendar.TryReserve(binding, new ResourceDescriptor(binding.ResourceId, ResourceKind.FunctionalUnit,
            ResourceTimeDomain.EnabledCycles, binding.ResourceId, binding.Capacity),
            checked(reads + use.IssueOffset), out _, token);

    // Persisted unit order defines the lane index. Simultaneous issues are
    // counted per one-hot phase, separately for each compatible datapath.
    public ImmutableArray<RamChannelPool> ChannelPools() =>
        [.. Units.GroupBy(u => (Opcode: u.Opcode ?? Opcode, u.Width, u.Signed))
            .Select(group => new RamChannelPool(group.Key.Opcode, group.Key.Width, group.Key.Signed,
                group.Count(), group.SelectMany(u => u.Uses).GroupBy(use => use.Phase).Max(g => g.Count()),
                [.. group.Select(u => u.Id)]))];

    // TransactionLoopBound and the allocator both enumerate the admitted boundary in target order.
    public bool MatchesLoop(RamLoopBound loop)
    {
        if (loop is null || BirSha256 != loop.BirSha256 || Phases.IsDefaultOrEmpty || Phases.Length > 32 ||
            loop.Phases.IsDefault || !Phases.SequenceEqual(loop.Phases) || !loop.HasCanonicalLoop() ||
            Banks.IsDefaultOrEmpty || loop.Banks.IsDefault || Banks.Length != loop.Banks.Length)
            return false;
        HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Banks.Length; i++)
        {
            if (Banks[i] is not { } bank || bank.Ordinal != i || !SupportsBankDepth(bank.Elements) || string.IsNullOrWhiteSpace(bank.Target) || !targets.Add(bank.Target) ||
                loop.Banks[i] is not { } witness || witness.Target != bank.Target ||
                witness.ReadCount < 0 || witness.WriteCount < 0 || witness.HeaderVersion < 0 ||
                witness.PreheaderVersion < 0 || witness.LatchVersion < 0)
                return false;
        }
        return MemorySchedule?.MatchesLoop(loop) ?? true;
    }

    public bool MatchesChannelPolicy()
    {
        if (!TryChannelCounts(Opcode, out int add, out int mul)) return true;
        if (Units.IsDefault || Units.Length != (long)add + mul ||
            Units.Where((u, i) => u is null || u.Opcode != (i < add ? "add" : "mul") ||
                u.Uses.IsDefaultOrEmpty || u.Uses.Any(use => use is null)).Any()) return false;
        ImmutableArray<RamChannelPool> pools = ChannelPools();
        return pools.Length == 2 && pools[0].Capacity == add && pools[1].Capacity == mul &&
            pools.All(pool => pool.PeakConcurrentIssues <= pool.Capacity);
    }

    public int ReadCycles(int phase) => MemorySchedule?.ReadCycles(phase) ?? 0;

    public int IssueCycle(RamUnitUse use) => checked(ReadCycles(use.Phase) + use.IssueOffset);
    public int IssuePhase(RamUnitUse use) => checked(LaunchPhase(use.Phase) + IssueCycle(use));

    public int IssuePhase(int phase) => LaunchPhase(phase) + ReadCycles(phase);

    public int CommitOffset(int phase) => CommitWhenReady(phase, ReadCycles(phase), Units);

    // All lanes issue after the last registered read. The atomic commit waits
    // for every result, including results used only by a guard or successor.
    internal static int CommitWhenReady(int phase, int reads, ImmutableArray<RamSharedUnit> units)
    {
        int commit = reads;
        if (!units.IsDefaultOrEmpty)
            foreach (RamSharedUnit unit in units)
                if (unit.Timing is { } timing)
                    foreach (RamUnitUse use in unit.Uses)
                        if (use.Phase == phase)
                            commit = Math.Max(commit, FunctionalUnitReservation.ResultReadyAt(
                                checked(reads + use.IssueOffset), timing.ResultLatency));
        return commit;
    }

    public int LaunchPhase(int phase) => CommitOffset(phase) == 0 ? phase :
        Phases.Length + 1 + Enumerable.Range(1, phase - 1).Sum(CommitOffset);

    public int PhysicalPhaseCount() => Phases.Length + Enumerable.Range(1, Phases.Length).Sum(CommitOffset);

    public int MaximumEnabledEdges(int logicalMaximum) =>
        TryMaximumEnabledEdges(logicalMaximum, out int edges) ? edges :
            throw new InvalidDataException($"RAM schedule requires {edges} enabled edges, outside the transaction timing contract.");

    public bool TryMaximumEnabledEdges(int logicalMaximum, out int edges)
    {
        if (Phases.IsDefaultOrEmpty || logicalMaximum is < 2 or > RamLoopBound.LogicalEdgeLimit ||
            (logicalMaximum - 1) % Phases.Length != 0)
            throw new InvalidDataException("Logical edge ceiling does not cover whole CFG traversals.");
        int traversals = (logicalMaximum - 1) / Phases.Length;
        int physical = PhysicalPhaseCount();
        if (traversals < 2 || physical < Phases.Length || physical > MaximumPhysicalPhases)
            throw new InvalidDataException("Invalid transaction phase count.");
        edges = checked(1 + traversals * physical);
        return traversals - 1 <= RamLoopBound.TripCapacity(physical);
    }
}

public sealed record RamOperatorDemand(int Add, int Mul);
public sealed record RamUnitTiming(int ResultLatency, int Occupancy, int IssueInterval);

public sealed record RamRegisterBank(string Target, int Ordinal, int Elements);
public sealed record RamSharedUnit(string Id, int Width, bool Signed, ImmutableArray<RamUnitUse> Uses,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Opcode = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    RamUnitTiming? Timing = null)
{
    /// <summary>A registered lane with one static use takes direct operands.
    /// The materializer verifies their exact BIR origins before issuing HWIR.</summary>
    public string? IssueOperand(IReadOnlyDictionary<string, HwNode> nodes, bool right)
    {
        if (Uses.IsDefaultOrEmpty || Timing is null) return null;
        if (Uses.Length > 1) return right ? Uses[1].RightMux : Uses[1].LeftMux;
        string id = StagePrefix() + (right ? "_rhs" : "_lhs");
        if (nodes.GetValueOrDefault(id) is not HwRegisterNode reg ||
            nodes.GetValueOrDefault(reg.NextValue) is not HwMuxNode hold || hold.WhenFalse != id)
            return null;
        string wire = hold.WhenTrue;
        if (Timing.ResultLatency == 3)
        {
            if (wire != id + "_bits" || nodes.GetValueOrDefault(wire) is not
                HwOperationNode { Opcode: "bitcast", Operands: [var input] }) return null;
            wire = input;
        }
        return wire != id && wire != OutputWire() && nodes.ContainsKey(wire) ? wire : null;
    }

    public string StagePrefix() => Id.Replace("shared_fu", Timing?.ResultLatency == 2 ? "reg_stage" : "mul_stage");
    public string OutputWire() => Timing is null ? Id :
        Id.Replace("shared_fu", Timing.ResultLatency == 2 ? "reg_result" : "mul_result");
}
public sealed record RamUnitUse(string Result, string OriginalNode, int Phase, string Left, string Right,
    string? LeftMux, string? RightMux, ImmutableArray<string> Consumers)
{
    // Relative to the last registered load. Omit zero for legacy canonical plans.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int IssueOffset { get; init; }
    /// <summary>SSA result setting the earliest issue, including transitive memory paths.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ReadyAfter { get; init; }
}
public sealed record RamMaterialization(HwValidationResult Validation, RamAllocationPlan? Allocation);

public sealed record RamUnitReservation(string UnitId, int Capacity, RamUnitTiming Timing,
    int? StructuralMinimumIntraTransactionIssueGapEnabledEdges)
{
    // UnitId names a single physical lane. Pool capacity is tracked separately.
    public FunctionalUnitReservation AsFunctionalUnit() => new(UnitId, Capacity, 0, Timing.ResultLatency,
        Timing.Occupancy, Timing.IssueInterval, StructuralMinimumIntraTransactionIssueGapEnabledEdges);
}

public sealed record RamChannelPool(string? Opcode, int Width, bool Signed, int Capacity,
    int PeakConcurrentIssues, ImmutableArray<string> ChannelIds)
{
    /// <summary>Returns the canonical resource ID of this channel pool.</summary>
    public string ResourceId() => FormatResourceId(Opcode, Width, Signed);

    /// <summary>Canonical pool key shared by initial lane placement and retained plan replay.</summary>
    public static string FormatResourceId(string? opcode, int width, bool signed) =>
        FormattableString.Invariant($"{opcode}/{width}/{(signed ? "s" : "u")}");
}

/// <summary>Parallel lanes required by the existing ordered atomic commit contract.</summary>
public sealed record RamAtomicWriteDemand(int Bank, int Phase, int Required, int Available);

public sealed class RamCapacityUnavailableException : InvalidOperationException
{
    public RamCapacityUnavailableException(string message) : this(message, false) { }
    public RamCapacityUnavailableException(string message, bool searchExhausted) : base(message) =>
        SearchExhausted = searchExhausted;

    public bool SearchExhausted { get; }
    public RamAtomicWriteDemand? AtomicWriteDemand { get; init; }
}
