using System.Collections.Immutable;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public enum ModuloScheduleOutcome { Scheduled, SearchExhausted, ResourceBound, RecurrenceBound, TimingBound, FixedPlacementConflict }

public sealed record ModuloScheduleResult(ScheduleCertificate? Certificate, int Attempts, int MaximumStartCycle)
{
    public ModuloScheduleOutcome Outcome { get; internal init; } =
        Certificate is null ? ModuloScheduleOutcome.SearchExhausted : ModuloScheduleOutcome.Scheduled;
    public int ResourceMinimumII { get; internal init; }
    /// <summary>Minimum positive integer II permitted by dependence cycles alone.
    /// Null means a positive separation cycle has zero iteration distance.</summary>
    public long? RecurrenceMinimumII { get; internal init; }
    internal string? PlacementRefusal { get; init; }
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
    private static bool Identity(string? id) => id is { Length: > 0 and <= 128 } &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-');

    /// <summary>Reserve the exact enabled-cycle placements imposed by the lowered
    /// FSM. Each operation has one legal start and lane. A failed reservation
    /// cannot be repaired by moving an operation outside that legal window.</summary>
    internal static ModuloScheduleResult ScheduleEnabledModulo(ScheduleProblemInput problem,
        IReadOnlyDictionary<string, ResourceDescriptor> descriptors,
        ImmutableArray<ScheduleAssignment> physicalConstraints, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(descriptors);
        token.ThrowIfCancellationRequested();
        if (!Identity(problem.ClockDomain) || problem.ClockPeriodPicoseconds != 0 || problem.InitiationInterval is not (>= 1 and <= 1024) ||
            problem.Operations.IsDefault || problem.Operations.Length is < 1 or > 1024 ||
            problem.Dependences.IsDefault || problem.Dependences.Length > 16384 ||
            problem.Resources.IsDefault || problem.Resources.Length > 128 || descriptors.Count != problem.Resources.Length ||
            physicalConstraints.IsDefault || physicalConstraints.Length != problem.Operations.Length)
            throw new InvalidDataException("Invalid enabled-cycle scheduling bounds.");
        int ii = problem.InitiationInterval.Value;
        Dictionary<string, ScheduleResourceCapacity> resources = new Dictionary<string, ScheduleResourceCapacity>(StringComparer.Ordinal);
        HashSet<(ResourceKind Kind, string BackingId)> backingPools = [];
        foreach (ScheduleResourceCapacity? resource in problem.Resources)
        {
            token.ThrowIfCancellationRequested();
            if (resource is null || string.IsNullOrEmpty(resource.Id) || resource.Capacity < 1 ||
                resource.IssueIntervalCycles is < 1 or > 32 || !resources.TryAdd(resource.Id, resource) ||
                !descriptors.TryGetValue(resource.Id, out ResourceDescriptor? descriptor) ||
                descriptor is not { IsValid: true, TimeDomain: ResourceTimeDomain.EnabledCycles } ||
                descriptor.ResourceId != resource.Id || descriptor.Capacity != resource.Capacity || descriptor.BackingId.Length > 4096)
                throw new InvalidDataException("Invalid enabled-cycle resource descriptor.");
            if (!backingPools.Add((descriptor.Kind, descriptor.BackingId)))
                throw new InvalidDataException("Enabled-cycle resource IDs must name distinct backing pools.");
        }
        Dictionary<string, ScheduleOperationProfile> operations = new Dictionary<string, ScheduleOperationProfile>(StringComparer.Ordinal);
        Dictionary<string, long> demand = new Dictionary<string, long>(StringComparer.Ordinal);
        int resourceMinimumII = 1;
        foreach (ScheduleOperationProfile? operation in problem.Operations)
        {
            token.ThrowIfCancellationRequested();
            if (operation is null || !Identity(operation.Id) || !operations.TryAdd(operation.Id, operation) ||
                operation.ResultLatencyCycles is null or < 0 || operation.CombinationalDelayPicoseconds is not null ||
                !operation.ResourceModelKnown || (operation.RequiredResourceId is null ? operation.ResourceOccupancyCycles != 0 :
                    !resources.ContainsKey(operation.RequiredResourceId) || operation.ResourceOccupancyCycles is < 1 or > 32))
                throw new InvalidDataException("Invalid enabled-cycle operation.");
            if (operation.RequiredResourceId is not { } id) continue;
            ScheduleResourceCapacity resource = resources[id];
            int duration = Math.Max(operation.ResourceOccupancyCycles, resource.IssueIntervalCycles);
            long total = demand[id] = demand.GetValueOrDefault(id) + duration;
            resourceMinimumII = Math.Max(resourceMinimumII, Math.Max(duration,
                checked((int)((total + resource.Capacity - 1) / resource.Capacity))));
        }
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ScheduleAssignment? assignment in physicalConstraints)
        {
            token.ThrowIfCancellationRequested();
            if (assignment is null || !Identity(assignment.OperationId) || !seen.Add(assignment.OperationId) ||
                !operations.TryGetValue(assignment.OperationId, out ScheduleOperationProfile? operation) || assignment.StartCycle is < 0 or > 1_000_000 ||
                assignment.ResourceId != operation.RequiredResourceId ||
                (assignment.ResourceId is null ? assignment.ResourceInstance is not null :
                    assignment.ResourceInstance is not { } lane || lane < 0 || lane >= resources[assignment.ResourceId].Capacity))
                throw new InvalidDataException("Invalid physical enabled-cycle constraint.");
        }
        long? recurrenceMinimumII = RecurrenceMinimumII(problem, token);
        ModuloScheduleResult Result(ScheduleCertificate? certificate, int attempts, ModuloScheduleOutcome outcome) =>
            new(certificate, attempts, 1_000_000)
            { Outcome = outcome, ResourceMinimumII = resourceMinimumII, RecurrenceMinimumII = recurrenceMinimumII };
        if (recurrenceMinimumII is null || recurrenceMinimumII > ii)
            return Result(null, 0, ModuloScheduleOutcome.RecurrenceBound);
        if (resourceMinimumII > ii) return Result(null, 0, ModuloScheduleOutcome.ResourceBound);

        // A singleton placement is still reserved in the same typed periodic
        // calendar used by the general search. Discard the whole calendar if
        // any fixed placement fails.
        FunctionalUnitReservation.Calendar calendar = new FunctionalUnitReservation.Calendar(ii);
        int attempts = 0;
        foreach (ScheduleAssignment assignment in physicalConstraints)
        {
            token.ThrowIfCancellationRequested();
            attempts++;
            if (assignment.ResourceId is not { } id) continue;
            ScheduleOperationProfile operation = operations[assignment.OperationId];
            ScheduleResourceCapacity resource = resources[id];
            FunctionalUnitReservation binding = new FunctionalUnitReservation(id, resource.Capacity, assignment.ResourceInstance!.Value,
                operation.ResultLatencyCycles!.Value, operation.ResourceOccupancyCycles, resource.IssueIntervalCycles, ii);
            if (!calendar.TryReserve(binding, descriptors[id], assignment.StartCycle, out long conflict, token))
            {
                if (conflict >= 0)
                    return Result(null, attempts, ModuloScheduleOutcome.FixedPlacementConflict) with
                    {
                        PlacementRefusal = FormattableString.Invariant(
                            $"Operation '{assignment.OperationId}' conflicts on resource '{id}', lane {binding.Instance}, at periodic slot {conflict}.")
                    };
                throw new InvalidDataException("Invalid fixed enabled-cycle reservation.");
            }
        }
        ScheduleCertificate certificate = new ScheduleCertificate(ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(problem, descriptors, token),
            physicalConstraints);
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.VerifyEnabledModuloCycles(problem, certificate, descriptors, token);
        token.ThrowIfCancellationRequested();
        if (check.DependencePlacementConflict)
            return Result(null, attempts, ModuloScheduleOutcome.FixedPlacementConflict) with
                { PlacementRefusal = check.Refusal };
        if (!check.Feasible)
            throw new InvalidDataException($"Fixed enabled-cycle placement rejected: {check.Refusal}");
        return Result(certificate, attempts, ModuloScheduleOutcome.Scheduled);
    }

    /// <summary>Dependence-cycle lower bound, independent of resource and clock limits.
    /// Null means no finite II satisfies the graph. The graph may contain up to
    /// 1024 operations and 16384 dependencies for enabled-cycle analysis.</summary>
    internal static long? RecurrenceMinimumII(ScheduleProblemInput problem, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        token.ThrowIfCancellationRequested();
        if (problem.Operations.IsDefault || problem.Operations.Length is < 1 or > 1024 ||
            problem.Dependences.IsDefault || problem.Dependences.Length > 16384)
            throw new InvalidDataException("Invalid recurrence graph size.");
        Dictionary<string, int> indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < problem.Operations.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (problem.Operations[i] is not { } op || !Identity(op.Id) || !indices.TryAdd(op.Id, i))
                throw new InvalidDataException("Invalid recurrence operation identity.");
        }
        (int From, int To, int Separation, int Distance)[] edges = new (int From, int To, int Separation, int Distance)[problem.Dependences.Length];
        List<int>[] successors = Enumerable.Range(0, indices.Count).Select(_ => new List<int>()).ToArray();
        List<int>[] predecessors = Enumerable.Range(0, indices.Count).Select(_ => new List<int>()).ToArray();
        for (int i = 0; i < edges.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ScheduleDependence? edge = problem.Dependences[i];
            // Invalid dependencies cannot justify a lower-bound refusal, even
            // when no candidate reaches certificate verification.
            if (edge is null || !Identity(edge.ProducerId) || !Identity(edge.ConsumerId) ||
                !indices.TryGetValue(edge.ProducerId, out int from) ||
                !indices.TryGetValue(edge.ConsumerId, out int to) || edge.MinimumSeparationCycles < 0 ||
                edge.IterationDistance < 0 || !Enum.IsDefined(edge.Kind) ||
                edge.Kind == ScheduleDependenceKind.EffectOrder && edge.MinimumSeparationCycles < 1 ||
                edge.Kind == ScheduleDependenceKind.Value &&
                    edge.MinimumSeparationCycles != problem.Operations[from].ResultLatencyCycles)
                throw new InvalidDataException("Invalid recurrence dependence.");
            edges[i] = (from, to, edge.MinimumSeparationCycles, edge.IterationDistance);
            successors[from].Add(to);
            predecessors[to].Add(from);
        }
        // Only strongly connected components can contain a recurrence cycle.
        // Keep Bellman-Ford work inside each component so large acyclic regions
        // do not multiply the recurrence search cost.
        bool[] visited = new bool[indices.Count];
        List<int> finish = new List<int>(indices.Count);
        Stack<(int Node, int Next)> dfs = new();
        for (int root = 0; root < indices.Count; root++)
        {
            if (visited[root]) continue;
            visited[root] = true;
            dfs.Push((root, 0));
            while (dfs.TryPop(out var frame))
            {
                token.ThrowIfCancellationRequested();
                if (frame.Next == successors[frame.Node].Count)
                {
                    finish.Add(frame.Node);
                    continue;
                }
                dfs.Push((frame.Node, frame.Next + 1));
                int child = successors[frame.Node][frame.Next];
                if (visited[child]) continue;
                visited[child] = true;
                dfs.Push((child, 0));
            }
        }
        int[] component = Enumerable.Repeat(-1, indices.Count).ToArray();
        List<int> componentSizes = new();
        Stack<int> pending = new();
        for (int i = finish.Count - 1; i >= 0; i--)
        {
            if (component[finish[i]] >= 0) continue;
            int group = componentSizes.Count, size = 0;
            pending.Push(finish[i]);
            while (pending.TryPop(out int node))
            {
                token.ThrowIfCancellationRequested();
                if (component[node] >= 0) continue;
                component[node] = group;
                size++;
                foreach (int prior in predecessors[node]) pending.Push(prior);
            }
            componentSizes.Add(size);
        }
        List<int>[] componentEdges = Enumerable.Range(0, componentSizes.Count).Select(_ => new List<int>()).ToArray();
        int[] componentMaximumSeparation = new int[componentSizes.Count];
        for (int i = 0; i < edges.Length; i++)
        {
            int group = component[edges[i].From];
            if (group != component[edges[i].To]) continue;
            componentEdges[group].Add(i);
            componentMaximumSeparation[group] = Math.Max(componentMaximumSeparation[group], edges[i].Separation);
        }
        Int128[] weights = new Int128[edges.Length];
        bool HasPositiveCycle(long candidateII)
        {
            // Components share no vertices, so a single scratch array suffices.
            Int128[] bounds = new Int128[indices.Count];
            for (int group = 0; group < componentEdges.Length; group++)
            {
                token.ThrowIfCancellationRequested();
                List<int> rows = componentEdges[group];
                if (rows.Count == 0) continue;
                foreach (int i in rows)
                    weights[i] = edges[i].Separation - (Int128)edges[i].Distance * candidateII;
                int size = componentSizes[group];
                for (int pass = 0; pass < size; pass++)
                {
                    token.ThrowIfCancellationRequested();
                    bool changed = false;
                    foreach (int i in rows)
                    {
                        if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                        (int from, int to, int _, int _) = edges[i];
                        Int128 bound = bounds[from] + weights[i];
                        if (bound <= bounds[to]) continue;
                        bounds[to] = bound;
                        changed = true;
                    }
                    if (!changed) break;
                    // A strict update on the component-size-th sweep proves
                    // a positive cycle in that component.
                    if (pass == size - 1) return true;
                }
            }
            return false;
        }
        // A simple cycle contains at most |V| edges. With nonnegative
        // distances this upper bound satisfies every positive-distance cycle.
        if (!HasPositiveCycle(1)) return 1;
        if (!HasPositiveCycle(2)) return 2;
        long low = 3, high = 1;
        for (int group = 0; group < componentEdges.Length; group++)
            high = Math.Max(high, (long)componentSizes[group] * componentMaximumSeparation[group]);
        if (high < low) return null;
        if (HasPositiveCycle(high)) return null;
        while (low < high)
        {
            token.ThrowIfCancellationRequested();
            long middle = low + (high - low) / 2;
            if (HasPositiveCycle(middle)) low = middle + 1;
            else high = middle;
        }
        return low;
    }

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
        if (maximumStartCycle is < 0 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(maximumStartCycle));
        if (searchBudget is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(searchBudget));
        int remaining = searchBudget;
        ImmutableArray<ModuloTrial>.Builder trials = ImmutableArray.CreateBuilder<ModuloTrial>();
        for (int ii = minimumII; ii <= maximumII; ii++)
        {
            token.ThrowIfCancellationRequested();
            if (remaining == 0)
            {
                // Only a placement search consumes attempts. The exhausted
                // trial already computed bounds for this unchanged graph.
                ModuloScheduleResult previous = trials[^1].Result;
                trials.Add(new(ii, previous with { Attempts = 0 }));
                continue;
            }
            int intervalBudget = Math.Max(1, remaining / (maximumII - ii + 1));
            ModuloScheduleResult result = ScheduleModulo(problem with { InitiationInterval = ii }, maximumStartCycle, intervalBudget, token);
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
        if (maximumStartCycle is < 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximumStartCycle));
        if (searchBudget is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(searchBudget));
        if (!Identity(problem.ClockDomain) || problem.ClockPeriodPicoseconds <= 0 || problem.InitiationInterval is not (>= 1 and <= 1024) ||
            problem.Operations.IsDefault || problem.Operations.Length is < 1 or > 128 ||
            problem.Dependences.IsDefault || problem.Dependences.Length > 512 ||
            problem.Resources.IsDefault || problem.Resources.Length > 32)
            throw new InvalidDataException("Modulo scheduling requires a bounded problem with an explicit II.");
        int ii = problem.InitiationInterval.Value;
        Dictionary<string, ScheduleResourceCapacity> resources = new Dictionary<string, ScheduleResourceCapacity>(StringComparer.Ordinal);
        foreach (ScheduleResourceCapacity? resource in problem.Resources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (resource is null || !Identity(resource.Id) || resource.Capacity is < 1 or > 128 ||
                resource.IssueIntervalCycles is < 1 or > 32 || !resources.TryAdd(resource.Id, resource))
                throw new InvalidDataException("Invalid modulo resource.");
        }
        Dictionary<string, int> indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < problem.Operations.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ScheduleOperationProfile? op = problem.Operations[i];
            if (op is null || !Identity(op.Id) || !indices.TryAdd(op.Id, i) ||
                op.ResultLatencyCycles is null or < 0 || op.CombinationalDelayPicoseconds is null or < 0 ||
                !op.ResourceModelKnown ||
                (op.RequiredResourceId is null ? op.ResourceOccupancyCycles != 0 :
                    !resources.ContainsKey(op.RequiredResourceId) || op.ResourceOccupancyCycles is < 1 or > 32))
                throw new InvalidDataException("Invalid modulo operation.");
        }
        List<(int From, int To, long Separation)> edges = new List<(int From, int To, long Separation)>();
        List<int>[] successors = Enumerable.Range(0, indices.Count).Select(_ => new List<int>()).ToArray();
        int[] indegree = new int[indices.Count];
        foreach (ScheduleDependence? edge in problem.Dependences)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
        // A lane must fit its own repetition. The pool must also accommodate
        // all occupied residues of one iteration, even with unlimited start times.
        int minimumII = 1;
        Dictionary<string, int> demand = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ScheduleOperationProfile op in problem.Operations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (op.RequiredResourceId is not { } pool) continue;
            ScheduleResourceCapacity resource = resources[pool];
            int duration = Math.Max(op.ResourceOccupancyCycles, resource.IssueIntervalCycles);
            int total = demand[pool] = demand.GetValueOrDefault(pool) + duration;
            minimumII = Math.Max(minimumII, Math.Max(duration, (total + resource.Capacity - 1) / resource.Capacity));
        }
        SortedSet<int> ready = new SortedSet<int>(Enumerable.Range(0, indices.Count).Where(i => indegree[i] == 0));
        List<int> order = new List<int>();
        while (ready.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int i = ready.Min;
            ready.Remove(i);
            order.Add(i);
            foreach (int next in successors[i]) if (--indegree[next] == 0) ready.Add(next);
        }
        if (order.Count != indices.Count)
        {
            // A positive separation on a zero-distance cycle contradicts the
            // start constraints for every II. A zero-sum cycle still needs a
            // separate combinational acyclicity proof, which this model lacks.
            long[] zeroBounds = new long[indices.Count];
            for (int pass = 0; pass < zeroBounds.Length; pass++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool changed = false;
                foreach (ScheduleDependence edge in problem.Dependences)
                {
                    if (edge.IterationDistance != 0) continue;
                    int from = indices[edge.ProducerId], to = indices[edge.ConsumerId];
                    long bound = zeroBounds[from] + edge.MinimumSeparationCycles;
                    if (bound <= zeroBounds[to]) continue;
                    zeroBounds[to] = bound;
                    changed = true;
                }
                if (!changed) break;
                if (pass == zeroBounds.Length - 1)
                    return new(null, 0, maximumStartCycle)
                    { Outcome = ModuloScheduleOutcome.RecurrenceBound, ResourceMinimumII = minimumII, RecurrenceMinimumII = null };
            }
            throw new InvalidDataException("Zero-distance cycles require a separate combinational acyclicity proof.");
        }

        long? recurrenceMinimumII = RecurrenceMinimumII(problem, cancellationToken);
        if (minimumII > ii)
            return new(null, 0, maximumStartCycle)
                { Outcome = ModuloScheduleOutcome.ResourceBound, ResourceMinimumII = minimumII, RecurrenceMinimumII = recurrenceMinimumII };
        // Even an isolated operation must fit the explicit clock period.
        if (problem.Operations.Any(op => op.CombinationalDelayPicoseconds > problem.ClockPeriodPicoseconds))
            return new(null, 0, maximumStartCycle)
                { Outcome = ModuloScheduleOutcome.TimingBound, ResourceMinimumII = minimumII, RecurrenceMinimumII = recurrenceMinimumII };
        if (recurrenceMinimumII is null || recurrenceMinimumII > ii)
            return new(null, 0, maximumStartCycle)
                { Outcome = ModuloScheduleOutcome.RecurrenceBound, ResourceMinimumII = minimumII, RecurrenceMinimumII = recurrenceMinimumII };

        // Difference constraints start[v] >= start[u] + latency - distance * II.
        // A strict update on pass |V| proves a positive cycle at this II only.
        long[] lower = new long[indices.Count];
        for (int pass = 0; pass < lower.Length; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool changed = false;
            foreach ((int from, int to, long separation) in edges)
            {
                long bound = lower[from] + separation;
                if (bound <= lower[to]) continue;
                lower[to] = bound;
                changed = true;
            }
            if (!changed) break;
            if (pass == lower.Length - 1)
                return new(null, 0, maximumStartCycle)
                    { Outcome = ModuloScheduleOutcome.RecurrenceBound, ResourceMinimumII = minimumII, RecurrenceMinimumII = recurrenceMinimumII };
        }

        // Close only after ruling out positive cycles. A path through an
        // unplaced operation still constrains both ends of a partial schedule.
        // At most 128 operations, with 64-bit separation for carried edges.
        int count = indices.Count;
        long[,] distance = new long[count, count];
        for (int i = 0; i < count; i++)
            for (int j = 0; j < count; j++)
                distance[i, j] = i == j ? 0 : long.MinValue;
        foreach ((int from, int to, long separation) in edges)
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
        string digest = problem.ComputeDigest(cancellationToken);
        ScheduleAssignment?[] assignments = new ScheduleAssignment?[indices.Count];
        int attempts = 0;
        ScheduleCertificate? found = null;
        FunctionalUnitReservation.Calendar calendar = new FunctionalUnitReservation.Calendar(ii);
        bool Search(int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth == order.Count)
            {
                ScheduleCertificate candidate = new ScheduleCertificate(digest,
                    assignments.Select(a => a!).ToImmutableArray());
                if (!ScheduleCertificateVerifier.Verify(problem, candidate, cancellationToken).Feasible) return false;
                found = candidate;
                return true;
            }
            int index = order[depth];
            ScheduleOperationProfile op = problem.Operations[index];
            long earliest = lower[index], latest = maximumStartCycle;
            for (int other = 0; other < count; other++)
            {
                ScheduleAssignment? placed = assignments[other];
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
                foreach (ScheduleAssignment? assigned in assignments)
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
                ScheduleResourceCapacity resource = resources[resourceId];
                FunctionalUnitReservation pool = new FunctionalUnitReservation(resourceId, resource.Capacity, 0,
                    op.ResultLatencyCycles!.Value, op.ResourceOccupancyCycles, resource.IssueIntervalCycles, ii);
                ResourceDescriptor descriptor = new ResourceDescriptor(resourceId, ResourceKind.FunctionalUnit,
                    ResourceTimeDomain.ClockCycles, resourceId, resource.Capacity);
                for (int lane = 0; lane <= nextLane && lane < resource.Capacity && attempts < searchBudget; lane++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    attempts++;
                    if (calendar.TryBranch(pool with { Instance = lane }, descriptor, (int)cycle, () =>
                    {
                        assignments[index] = new(op.Id, (int)cycle, resourceId, lane);
                        if (Search(depth + 1)) return true;
                        assignments[index] = null;
                        return false;
                    }, cancellationToken)) return true;
                }
            }
            return false;
        }
        _ = Search(0);
        cancellationToken.ThrowIfCancellationRequested();
        return new(found, attempts, maximumStartCycle) { ResourceMinimumII = minimumII, RecurrenceMinimumII = recurrenceMinimumII };
    }
}
