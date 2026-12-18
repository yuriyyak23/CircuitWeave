using System.Collections.Immutable;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public enum ModuloScheduleOutcome { Scheduled, SearchExhausted, ResourceBound, RecurrenceBound }

public sealed record ModuloScheduleResult(ScheduleCertificate? Certificate, int Attempts, int MaximumStartCycle)
{
    public ModuloScheduleOutcome Outcome { get; internal init; } =
        Certificate is null ? ModuloScheduleOutcome.SearchExhausted : ModuloScheduleOutcome.Scheduled;
    public int ResourceMinimumII { get; internal init; }
}

public static class ModuloScheduling
{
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
            foreach (var (from, to, separation) in edges)
            {
                if (to == index && from == index && separation > 0) return false;
                if (to == index && assignments[from] is { } producer)
                    earliest = Math.Max(earliest, producer.StartCycle + separation);
                if (from == index && assignments[to] is { } consumer)
                    latest = Math.Min(latest, consumer.StartCycle - separation);
            }
            if (earliest > latest) return false;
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
                for (int lane = 0; lane < resource.Capacity && attempts < searchBudget; lane++)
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
