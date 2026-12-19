using System.Collections.Immutable;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public enum ModuloScheduleOutcome { Scheduled, SearchExhausted, ResourceBound, RecurrenceBound, TimingBound }

public sealed record ModuloScheduleResult(ScheduleCertificate? Certificate, int Attempts, int MaximumStartCycle)
{
    public ModuloScheduleOutcome Outcome { get; internal init; } =
        Certificate is null ? ModuloScheduleOutcome.SearchExhausted : ModuloScheduleOutcome.Scheduled;
    public int ResourceMinimumII { get; internal init; }
}

public sealed record ModuloTrial(int InitiationInterval, ModuloScheduleResult Result);

/// <summary>Analytical certificates only. No overlapped datapath or target timing is implied.</summary>
public sealed record ModuloExploration(ImmutableArray<ModuloTrial> Trials, int MinimumII, int MaximumII,
    int SearchBudget)
{
    public ModuloTrial? Selected => Trials.FirstOrDefault(t => t.Result.Certificate is not null);
    public int Attempts => Trials.Sum(t => t.Result.Attempts);
    public bool RangeCovered => Trials.Length == MaximumII - MinimumII + 1;
    public bool HasUnresolvedIntervals => Trials.Any(t => t.Result.Outcome == ModuloScheduleOutcome.SearchExhausted);
    public string PhysicalRealization => "NotRun";
}

public static class ModuloScheduling
{
    /// <summary>Search increasing II until the first verified schedule certificate.
    /// Reserve a share of the total placement budget for later intervals, carrying
    /// unused attempts forward. A bounded miss never rules out a smaller II.</summary>
    public static ModuloExploration ExploreIntervals(ScheduleProblemInput problem, int minimumII, int maximumII,
        int maximumStartCycle = 256, int searchBudget = 20_000, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        token.ThrowIfCancellationRequested();
        if (problem.InitiationInterval is not null)
            throw new InvalidDataException("A pinned II requires ScheduleModulo. Supply an unpinned problem for exploration.");
        if (minimumII < 1 || maximumII > 1024 || maximumII < minimumII || maximumII - minimumII >= 64)
            throw new InvalidDataException("Expected 1 to 64 consecutive initiation intervals within 1..1024.");
        if (searchBudget < maximumII - minimumII + 1 || searchBudget > 100_000)
            throw new ArgumentOutOfRangeException(nameof(searchBudget));
        int remaining = searchBudget;
        var trials = ImmutableArray.CreateBuilder<ModuloTrial>();
        for (int ii = minimumII; ii <= maximumII; ii++)
        {
            token.ThrowIfCancellationRequested();
            var result = ScheduleModulo(problem with { InitiationInterval = ii }, maximumStartCycle,
                remaining / (maximumII - ii + 1), token);
            remaining -= result.Attempts;
            trials.Add(new(ii, result));
            if (result.Certificate is not null) break;
        }
        token.ThrowIfCancellationRequested();
        return new(trials.ToImmutable(), minimumII, maximumII, searchBudget);
    }

    /// <summary>Attempts a bounded periodic schedule for an explicitly supplied SDK problem.
    /// Failure to find a certificate within the search bounds does not establish infeasibility.</summary>
    public static ModuloScheduleResult ScheduleModulo(ScheduleProblemInput problem, int maximumStartCycle = 256,
        int searchBudget = 20_000, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        cancellationToken.ThrowIfCancellationRequested();
        static bool Identity(string? id) => id is { Length: > 0 and <= 128 } &&
            id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-');
        if (maximumStartCycle is < 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximumStartCycle));
        if (searchBudget is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(searchBudget));
        if (!Identity(problem.ClockDomain) || problem.ClockPeriodPicoseconds <= 0 || problem.InitiationInterval is not (>= 1 and <= 1024) ||
            problem.Operations.IsDefault || problem.Operations.Length is < 1 or > 128 ||
            problem.Dependences.IsDefault || problem.Dependences.Length > 512 ||
            problem.Resources.IsDefault || problem.Resources.Length > 32)
            throw new InvalidDataException("Modulo scheduling requires a bounded problem with an explicit II.");
        int ii = problem.InitiationInterval.Value;
        var resources = new Dictionary<string, ScheduleResourceCapacity>(StringComparer.Ordinal);
        foreach (var resource in problem.Resources)
            if (resource is null || !Identity(resource.Id) || resource.Capacity is < 1 or > 128 ||
                resource.IssueIntervalCycles is < 1 or > 32 || !resources.TryAdd(resource.Id, resource))
                throw new InvalidDataException("Invalid modulo resource.");
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < problem.Operations.Length; i++)
        {
            var op = problem.Operations[i];
            if (op is null || !Identity(op.Id) || !indices.TryAdd(op.Id, i) ||
                op.ResultLatencyCycles is null or < 0 || op.CombinationalDelayPicoseconds is null or < 0 ||
                !op.ResourceModelKnown ||
                (op.RequiredResourceId is null ? op.ResourceOccupancyCycles != 0 :
                    !resources.ContainsKey(op.RequiredResourceId) || op.ResourceOccupancyCycles is < 1 or > 32))
                throw new InvalidDataException("Invalid modulo operation.");
        }
        var edges = new List<(int From, int To, long Separation)>();
        var successors = Enumerable.Range(0, indices.Count).Select(_ => new List<int>()).ToArray();
        var indegree = new int[indices.Count];
        foreach (var edge in problem.Dependences)
        {
            if (edge is null || !Identity(edge.ProducerId) || !Identity(edge.ConsumerId) || !indices.TryGetValue(edge.ProducerId, out int from) ||
                !indices.TryGetValue(edge.ConsumerId, out int to) || edge.MinimumSeparationCycles < 0 ||
                edge.IterationDistance < 0 || !Enum.IsDefined(edge.Kind) ||
                edge.Kind == ScheduleDependenceKind.EffectOrder && edge.MinimumSeparationCycles < 1 ||
                edge.Kind == ScheduleDependenceKind.Value &&
                    edge.MinimumSeparationCycles != problem.Operations[from].ResultLatencyCycles)
                throw new InvalidDataException("Invalid modulo dependence.");
            edges.Add((from, to, edge.MinimumSeparationCycles - (long)edge.IterationDistance * ii));
            if (edge.IterationDistance == 0) { successors[from].Add(to); indegree[to]++; }
        }
        var ready = new SortedSet<int>(Enumerable.Range(0, indices.Count).Where(i => indegree[i] == 0));
        var order = new List<int>();
        while (ready.Count > 0)
        {
            int i = ready.Min;
            ready.Remove(i);
            order.Add(i);
            foreach (int next in successors[i]) if (--indegree[next] == 0) ready.Add(next);
        }
        if (order.Count != indices.Count)
            throw new InvalidDataException("Zero distance cycles are unsupported.");

        // A lane must fit its own repetition. The pool must also accommodate
        // all occupied residues of one iteration, even with unlimited start times.
        int minimumII = 1;
        var demand = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var op in problem.Operations)
        {
            if (op.RequiredResourceId is not { } pool) continue;
            var resource = resources[pool];
            int duration = Math.Max(op.ResourceOccupancyCycles, resource.IssueIntervalCycles);
            int total = demand[pool] = demand.GetValueOrDefault(pool) + duration;
            minimumII = Math.Max(minimumII, Math.Max(duration, (total + resource.Capacity - 1) / resource.Capacity));
        }
        if (minimumII > ii)
            return new(null, 0, maximumStartCycle)
                { Outcome = ModuloScheduleOutcome.ResourceBound, ResourceMinimumII = minimumII };
        // Even an isolated operation must fit the explicit clock period.
        if (problem.Operations.Any(op => op.CombinationalDelayPicoseconds > problem.ClockPeriodPicoseconds))
            return new(null, 0, maximumStartCycle)
                { Outcome = ModuloScheduleOutcome.TimingBound, ResourceMinimumII = minimumII };

        // Difference constraints start[v] >= start[u] + latency - distance * II.
        // A strict update on pass |V| proves a positive cycle at this II only.
        var lower = new long[indices.Count];
        for (int pass = 0; pass < lower.Length; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool changed = false;
            foreach (var (from, to, separation) in edges)
            {
                long bound = lower[from] + separation;
                if (bound <= lower[to]) continue;
                lower[to] = bound;
                changed = true;
            }
            if (!changed) break;
            if (pass == lower.Length - 1)
                return new(null, 0, maximumStartCycle)
                    { Outcome = ModuloScheduleOutcome.RecurrenceBound, ResourceMinimumII = minimumII };
        }

        // Close only after ruling out positive cycles. A path through an
        // unplaced operation still constrains both ends of a partial schedule.
        // At most 128 operations, with 64-bit separation for carried edges.
        int count = indices.Count;
        var distance = new long[count, count];
        for (int i = 0; i < count; i++)
            for (int j = 0; j < count; j++)
                distance[i, j] = i == j ? 0 : long.MinValue;
        foreach (var (from, to, separation) in edges)
            distance[from, to] = Math.Max(distance[from, to], separation);
        for (int via = 0; via < count; via++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int from = 0; from < count; from++)
            {
                if (distance[from, via] == long.MinValue) continue;
                for (int to = 0; to < count; to++)
                    if (distance[via, to] != long.MinValue)
                        distance[from, to] = Math.Max(distance[from, to],
                            distance[from, via] + distance[via, to]);
            }
        }
        string digest = problem.ComputeDigest();
        var assignments = new ScheduleAssignment?[indices.Count];
        int attempts = 0;
        ScheduleCertificate? found = null;
        var calendar = new FunctionalUnitReservation.Calendar(ii);
        bool Search(int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth == order.Count)
            {
                var candidate = new ScheduleCertificate(digest,
                    assignments.Select(a => a!).ToImmutableArray());
                if (!ScheduleCertificateVerifier.Verify(problem, candidate).Feasible) return false;
                found = candidate;
                return true;
            }
            int index = order[depth];
            var op = problem.Operations[index];
            long earliest = lower[index], latest = maximumStartCycle;
            for (int other = 0; other < count; other++)
            {
                var placed = assignments[other];
                if (placed is not null && distance[other, index] != long.MinValue)
                    earliest = Math.Max(earliest, placed.StartCycle + distance[other, index]);
                if (distance[index, other] != long.MinValue)
                    latest = Math.Min(latest, (placed?.StartCycle ?? maximumStartCycle) - distance[index, other]);
            }
            if (earliest > latest) return false;
            // Unused instances of a homogeneous pool are interchangeable.
            // Try all used lanes and exactly the first new one at this depth.
            int nextLane = 0;
            if (op.RequiredResourceId is { } poolId)
                foreach (var assigned in assignments)
                    if (assigned is { ResourceInstance: int lane } && assigned.ResourceId == poolId)
                        nextLane = Math.Max(nextLane, lane + 1);
            for (long cycle = earliest; cycle <= latest && attempts < searchBudget; cycle++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (op.RequiredResourceId is not { } resourceId)
                {
                    attempts++;
                    assignments[index] = new(op.Id, (int)cycle, null, null);
                    if (Search(depth + 1)) return true;
                    assignments[index] = null;
                    continue;
                }
                var resource = resources[resourceId];
                var pool = new FunctionalUnitReservation(resourceId, resource.Capacity, 0,
                    op.ResultLatencyCycles!.Value, op.ResourceOccupancyCycles, resource.IssueIntervalCycles, ii);
                for (int lane = 0; lane <= nextLane && lane < resource.Capacity && attempts < searchBudget; lane++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    attempts++;
                    if (calendar.TryBranch(pool with { Instance = lane }, (int)cycle, () =>
                    {
                        assignments[index] = new(op.Id, (int)cycle, resourceId, lane);
                        if (Search(depth + 1)) return true;
                        assignments[index] = null;
                        return false;
                    })) return true;
                }
            }
            return false;
        }
        _ = Search(0);
        return new(found, attempts, maximumStartCycle) { ResourceMinimumII = minimumII };
    }
}
