using System.Collections.Immutable;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

public sealed class ModuloSearchExhaustedException(int attempts, int maximumStartCycle)
    : InvalidOperationException("Bounded modulo search exhausted without a certificate.")
{
    public int Attempts { get; } = attempts;
    public int MaximumStartCycle { get; } = maximumStartCycle;
}

public static partial class CSharpHlsScheduling
{
    /// <summary>Attempts a bounded periodic schedule for an explicitly supplied SDK problem.
    /// Failure to find a certificate within the search bounds does not establish infeasibility.</summary>
    public static CSharpHlsScheduleV1 ScheduleModulo(ScheduleProblemInput problem, int maximumStartCycle = 256,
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

        string digest = problem.ComputeDigest();
        var assignments = new ScheduleAssignment?[indices.Count];
        int attempts = 0;
        ScheduleCertificate? found = null;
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
            long earliest = 0, latest = maximumStartCycle;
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
                attempts++;
                int? lane = null;
                if (op.RequiredResourceId is { } resourceId)
                {
                    var resource = resources[resourceId];
                    var calendar = new FunctionalUnitReservation.Calendar(ii);
                    foreach (var existing in assignments)
                    {
                        if (existing?.ResourceId != resourceId) continue;
                        var prior = problem.Operations[indices[existing.OperationId]];
                        var reservation = new FunctionalUnitReservation(resourceId, resource.Capacity,
                            existing.ResourceInstance!.Value, prior.ResultLatencyCycles!.Value,
                            prior.ResourceOccupancyCycles, resource.IssueIntervalCycles, ii);
                        if (!calendar.TryReserve(reservation, existing.StartCycle, out _))
                            throw new InvalidOperationException("Inconsistent modulo calendar.");
                    }
                    var pool = new FunctionalUnitReservation(resourceId, resource.Capacity, 0,
                        op.ResultLatencyCycles!.Value, op.ResourceOccupancyCycles, resource.IssueIntervalCycles, ii);
                    if (!calendar.TryPlace(pool, (int)cycle, (int)cycle, cancellationToken, out _, out int instance))
                        continue;
                    lane = instance;
                }
                assignments[index] = new(op.Id, (int)cycle, op.RequiredResourceId, lane);
                if (Search(depth + 1)) return true;
                assignments[index] = null;
            }
            return false;
        }
        if (!Search(0) || found is null)
            throw new ModuloSearchExhaustedException(attempts, maximumStartCycle);
        return CheckedSchedule(problem, found, cancellationToken);
    }
}
