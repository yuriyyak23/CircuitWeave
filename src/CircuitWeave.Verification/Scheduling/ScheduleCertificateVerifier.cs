using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend;

namespace CircuitWeave.Verification.Scheduling;

/// <summary>One target-independent operation profile for feasibility checking only.</summary>
public sealed record ScheduleOperationProfile(string Id, int? ResultLatencyCycles,
    long? CombinationalDelayPicoseconds, bool ResourceModelKnown,
    string? RequiredResourceId, int ResourceOccupancyCycles);

/// <summary>Explicit minimum separation; positive distance denotes a loop-carried edge.</summary>
public sealed record ScheduleDependence(string ProducerId, string ConsumerId,
    int MinimumSeparationCycles, int IterationDistance, ScheduleDependenceKind Kind);

public enum ScheduleDependenceKind
{
    Value,
    EffectOrder,
    Control
}

/// <summary>Capacity counts interchangeable, explicitly indexed instances.</summary>
public sealed record ScheduleResourceCapacity(string Id, int Capacity, int IssueIntervalCycles);

/// <summary>Exact BIR identity carried into scheduling and certificate verification.</summary>
public sealed record ScheduleBirIntent(string ExactSymbol, string SymbolDigest,
    string TypedBodyDigest, string BehavioralDigest)
{
    public string ComputeDigest()
    {
        StringBuilder text = new();
        Field(text, "symbol", ExactSymbol);
        Field(text, "symbol-sha256", SymbolDigest);
        Field(text, "body-sha256", TypedBodyDigest);
        Field(text, "behavior-sha256", BehavioralDigest);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static void Field(StringBuilder target, string name, string value) =>
        target.Append(name.Length).Append(':').Append(name)
            .Append(value.Length).Append(':').Append(value).Append(';');
}

/// <summary>Explicit read/write port and response-latency contract for one memory resource.</summary>
public sealed record ScheduleMemoryPortConstraint(string ResourceId, int ReadPorts,
    int WritePorts, int ReadLatencyCycles, int WriteLatencyCycles, bool RequiresHandshake);

/// <summary>One occupied interval in the verified resource calendar.</summary>
public sealed record ScheduleResourceCalendarEntry(string OperationId, string ResourceId,
    int ResourceInstance, int IssueCycle, int CompletionCycle, int OccupancyCycles);

/// <summary>
/// Immutable scheduling input. This model does not assert source semantics, memory legality,
/// clock closure, or production admission.
/// </summary>
public sealed record ScheduleProblemInput(string ClockDomain, long ClockPeriodPicoseconds,
    int? InitiationInterval, ImmutableArray<ScheduleOperationProfile> Operations,
    ImmutableArray<ScheduleDependence> Dependences,
    ImmutableArray<ScheduleResourceCapacity> Resources)
{
    /// <summary>Exact semantic producer identity. Null is retained for legacy structural callers.</summary>
    public ScheduleBirIntent? BirIntent { get; init; }
    /// <summary>Explicit memory port and latency limits. Empty is retained for non-memory callers.</summary>
    public ImmutableArray<ScheduleMemoryPortConstraint> MemoryPorts { get; init; }

    /// <summary>Computes the canonical problem digest.</summary>
    public string ComputeDigest() => ComputeDigest(default);

    /// <summary>Computes the canonical problem digest with cancellation.</summary>
    public string ComputeDigest(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        StringBuilder text = new();
        Field(text, "clock", ClockDomain);
        Field(text, "period-ps", ClockPeriodPicoseconds.ToString(CultureInfo.InvariantCulture));
        Field(text, "ii", InitiationInterval?.ToString(CultureInfo.InvariantCulture) ?? "none");
        if (BirIntent is not null)
        {
            Field(text, "bir-intent", BirIntent.ComputeDigest());
        }
        foreach (ScheduleMemoryPortConstraint port in MemoryPorts.IsDefault ? [] : MemoryPorts)
        {
            Field(text, "memory-resource", port.ResourceId);
            Field(text, "memory-read-ports", port.ReadPorts.ToString(CultureInfo.InvariantCulture));
            Field(text, "memory-write-ports", port.WritePorts.ToString(CultureInfo.InvariantCulture));
            Field(text, "memory-read-latency", port.ReadLatencyCycles.ToString(CultureInfo.InvariantCulture));
            Field(text, "memory-write-latency", port.WriteLatencyCycles.ToString(CultureInfo.InvariantCulture));
            Field(text, "memory-handshake", port.RequiresHandshake ? "1" : "0");
        }
        foreach (ScheduleOperationProfile operation in Operations)
        {
            token.ThrowIfCancellationRequested();
            Field(text, "operation", operation.Id);
            Field(text, "latency", operation.ResultLatencyCycles?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
            Field(text, "delay-ps", operation.CombinationalDelayPicoseconds?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
            Field(text, "resource-model-known", operation.ResourceModelKnown ? "1" : "0");
            Field(text, "resource", operation.RequiredResourceId ?? "none");
            Field(text, "occupancy", operation.ResourceOccupancyCycles.ToString(CultureInfo.InvariantCulture));
        }
        foreach (ScheduleDependence dependence in Dependences)
        {
            token.ThrowIfCancellationRequested();
            Field(text, "edge-from", dependence.ProducerId);
            Field(text, "edge-to", dependence.ConsumerId);
            Field(text, "separation", dependence.MinimumSeparationCycles.ToString(CultureInfo.InvariantCulture));
            Field(text, "distance", dependence.IterationDistance.ToString(CultureInfo.InvariantCulture));
            Field(text, "kind", ((int)dependence.Kind).ToString(CultureInfo.InvariantCulture));
        }
        foreach (ScheduleResourceCapacity resource in Resources)
        {
            token.ThrowIfCancellationRequested();
            Field(text, "capacity-id", resource.Id);
            Field(text, "capacity", resource.Capacity.ToString(CultureInfo.InvariantCulture));
            Field(text, "issue-interval", resource.IssueIntervalCycles.ToString(CultureInfo.InvariantCulture));
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))
            .ToLowerInvariant();
    }

    private static void Field(StringBuilder target, string name, string value) =>
        target.Append(name.Length).Append(':').Append(name)
            .Append(value.Length).Append(':').Append(value).Append(';');
}

public sealed record ScheduleAssignment(string OperationId, int StartCycle, string? ResourceId,
    int? ResourceInstance);

/// <summary>Solver-independent proposed assignment bound to the exact problem digest.</summary>
public sealed record ScheduleCertificate(string ProblemDigest,
    ImmutableArray<ScheduleAssignment> Assignments)
{
    /// <summary>Digest of the exact BIR intent used to create the certificate.</summary>
    public string? BirIntentDigest { get; init; }
}

public sealed record ScheduleCertificateCheck(bool Feasible, string? Refusal)
{
    public const string EvidenceDisposition = "FeasibilityOnly/DiagnosticOnly";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool DependencePlacementConflict { get; internal init; }
}

/// <summary>
/// Independent bounded checker for explicit single-clock schedule certificates.
/// It validates only listed dependencies, aggregate resource occupancy and combinational
/// delay estimates; it does not select or run a scheduler.
/// </summary>
public static class ScheduleCertificateVerifier
{
    private const int MaxOperations = 128;
    private const int MaxDependences = 512;
    private const int MaxResources = 32;
    private const int MaxInitiationInterval = 1024;
    private const int MaxStartCycle = 1_000_000;
    private const int MaxResourceOccupancy = 32;

    public static ScheduleCertificateCheck Verify(ScheduleProblemInput? problem,
        ScheduleCertificate? certificate) => Verify(problem, certificate, default);

    public static ScheduleCertificateCheck Verify(ScheduleProblemInput? problem,
        ScheduleCertificate? certificate, CancellationToken token) => VerifyCore(problem, certificate, null, token);

    /// <summary>Checks an exact single-token phase assignment in enabled cycles.
    /// The caller supplies the resource descriptors and proves CFG/SSA coverage.
    /// Clock period zero and absent combinational delay mean no physical timing model.</summary>
    public static ScheduleCertificateCheck VerifyEnabledCycles(ScheduleProblemInput? problem,
        ScheduleCertificate? certificate, IReadOnlyDictionary<string, ResourceDescriptor> descriptors,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        return VerifyCore(problem, certificate, descriptors, token);
    }

    /// <summary>Checks an explicit periodic assignment in enabled cycles, including
    /// carried dependence constraints and residue occupancy.</summary>
    public static ScheduleCertificateCheck VerifyEnabledModuloCycles(ScheduleProblemInput? problem,
        ScheduleCertificate? certificate, IReadOnlyDictionary<string, ResourceDescriptor> descriptors,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        return VerifyCore(problem, certificate, descriptors, token, periodicEnabled: true);
    }

    /// <summary>Binds a phase certificate to the problem and its typed resource identities.</summary>
    public static string ComputeEnabledCyclesDigest(ScheduleProblemInput problem,
        IReadOnlyDictionary<string, ResourceDescriptor> descriptors) =>
        ComputeEnabledCyclesDigest(problem, descriptors, default);

    /// <summary>Computes the canonical enabled-cycle digest with cancellation.</summary>
    public static string ComputeEnabledCyclesDigest(ScheduleProblemInput problem,
        IReadOnlyDictionary<string, ResourceDescriptor> descriptors, CancellationToken token)
    {
        StringBuilder digestInput = new StringBuilder("circuitweave.enabled-cycle-schedule/v1\n");
        digestInput.Append(problem.ComputeDigest(token));
        foreach (ScheduleResourceCapacity resource in problem.Resources)
        {
            token.ThrowIfCancellationRequested();
            ResourceDescriptor descriptor = descriptors[resource.Id];
            digestInput.Append('\n').Append((int)descriptor.Kind).Append(':')
                .Append((int)descriptor.TimeDomain).Append(':')
                .Append(descriptor.BackingId.Length.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(descriptor.BackingId);
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(digestInput.ToString())));
    }

    // The serial CPU composer has at most 64 blocks of nine operations each.
    // Keep the general-purpose certificate and enabled-cycle limits unchanged.
    internal static ScheduleCertificateCheck VerifyCpuWindow(ScheduleProblemInput problem,
        ScheduleCertificate certificate, CancellationToken token) =>
        VerifyCore(problem, certificate, null, token, cpuWindow: true);

    private static ScheduleCertificateCheck VerifyCore(ScheduleProblemInput? problem,
        ScheduleCertificate? certificate, IReadOnlyDictionary<string, ResourceDescriptor>? descriptors,
        CancellationToken token, bool periodicEnabled = false, bool cpuWindow = false)
    {
        token.ThrowIfCancellationRequested();
        bool enabled = descriptors is not null;
        int maxOperations = enabled ? 1024 : cpuWindow ? 64 * 9 : MaxOperations;
        int maxDependences = enabled ? 16384 : cpuWindow ? 64 * 20 : MaxDependences;
        int maxResources = enabled ? 128 : MaxResources;
        if (problem is null || certificate is null)
            return Refuse("Problem or schedule certificate is null.");
        if (!Identity(problem.ClockDomain) ||
            (enabled ? problem.ClockPeriodPicoseconds != 0 ||
                periodicEnabled != problem.InitiationInterval.HasValue :
                problem.ClockPeriodPicoseconds <= 0) ||
            problem.InitiationInterval is <= 0 or > MaxInitiationInterval ||
            problem.Operations.IsDefault || problem.Dependences.IsDefault || problem.Resources.IsDefault ||
            problem.Operations.Length < 1 || problem.Operations.Length > maxOperations ||
            problem.Dependences.Length > maxDependences || problem.Resources.Length > maxResources ||
            enabled && descriptors!.Count != problem.Resources.Length)
            return Refuse("Clock profile, II, or bounded immutable input collections are invalid.");
        if (certificate.Assignments.IsDefault || certificate.Assignments.Length > maxOperations)
            return Refuse("Certificate assignments are absent or exceed the bounded operation count.");
        if (problem.BirIntent is not null)
        {
            if (!IntentValid(problem.BirIntent) ||
                !DigestEquals(certificate.BirIntentDigest, problem.BirIntent.ComputeDigest()))
                return Refuse("Certificate is not bound to the exact BIR intent.");
        }
        else if (certificate.BirIntentDigest is not null)
            return Refuse("Certificate carries a BIR intent digest for a problem without BIR intent.");

        Dictionary<string, ScheduleOperationProfile> operations = new(StringComparer.Ordinal);
        foreach (ScheduleOperationProfile? operation in problem.Operations)
        {
            token.ThrowIfCancellationRequested();
            if (operation is null || !Identity(operation.Id) ||
                operation.ResultLatencyCycles is null or < 0 ||
                (enabled ? operation.CombinationalDelayPicoseconds is not null :
                    operation.CombinationalDelayPicoseconds is null or < 0) ||
                !operation.ResourceModelKnown ||
                operation.RequiredResourceId is not null &&
                    operation.ResourceOccupancyCycles is < 1 or > MaxResourceOccupancy ||
                operation.RequiredResourceId is null && operation.ResourceOccupancyCycles != 0 ||
                !operations.TryAdd(operation.Id, operation))
                return Refuse("Operation identity, known latency/delay, resource occupancy, or uniqueness is invalid.");
        }

        Dictionary<string, int> capacities = new(StringComparer.Ordinal);
        HashSet<(ResourceKind Kind, string BackingId)>? backingPools = periodicEnabled ? [] : null;
        foreach (ScheduleResourceCapacity? resource in problem.Resources)
        {
            token.ThrowIfCancellationRequested();
            if (resource is null || string.IsNullOrEmpty(resource.Id) || resource.Capacity < 1 ||
                resource.IssueIntervalCycles is < 1 or > MaxResourceOccupancy ||
                (!enabled && !Identity(resource.Id)) ||
                enabled && (!descriptors!.TryGetValue(resource.Id, out ResourceDescriptor? descriptor) ||
                    descriptor is not { IsValid: true, TimeDomain: ResourceTimeDomain.EnabledCycles } ||
                    !Identity(resource.Id) && !(descriptor.Kind == ResourceKind.FunctionalUnit && RamPoolIdentity(resource.Id)) ||
                    descriptor.ResourceId != resource.Id || descriptor.Capacity != resource.Capacity ||
                    descriptor.BackingId.Length > 4096 ||
                    backingPools is not null && !backingPools.Add((descriptor.Kind, descriptor.BackingId))) ||
                !capacities.TryAdd(resource.Id, resource.Capacity))
                return Refuse("Resource capacity/issue-interval model is invalid or unsupported.");
        }
        if (!MemoryPortsValid(problem, capacities, out string? memoryFailure))
            return Refuse(memoryFailure!);
        foreach (ScheduleOperationProfile operation in operations.Values)
            if (operation.RequiredResourceId is { } resourceId && !capacities.ContainsKey(resourceId))
                return Refuse($"Operation '{operation.Id}' names an unknown resource.");

        Dictionary<string, ScheduleAssignment> assignments = new(StringComparer.Ordinal);
        foreach (ScheduleAssignment? assignment in certificate.Assignments)
        {
            token.ThrowIfCancellationRequested();
            if (assignment is null || !Identity(assignment.OperationId) ||
                !operations.TryGetValue(assignment.OperationId, out ScheduleOperationProfile? operation))
                return Refuse("Assignment identity, start cycle, resource binding, or uniqueness is invalid.");
            if (assignment.StartCycle is < 0 or > MaxStartCycle ||
                assignment.ResourceId != operation.RequiredResourceId ||
                operation.RequiredResourceId is null && assignment.ResourceInstance is not null ||
                operation.RequiredResourceId is { } resourceId &&
                    (assignment.ResourceInstance is not { } instance || instance < 0 || instance >= capacities[resourceId]) ||
                !assignments.TryAdd(assignment.OperationId, assignment))
                return Refuse("Assignment identity, start cycle, resource instance, or uniqueness is invalid.");
        }
        if (assignments.Count != operations.Count)
            return Refuse("Certificate must assign every operation exactly once.");

        foreach (ScheduleDependence? dependence in problem.Dependences)
        {
            token.ThrowIfCancellationRequested();
            if (dependence is null || !Identity(dependence.ProducerId) || !Identity(dependence.ConsumerId) ||
                !operations.TryGetValue(dependence.ProducerId, out ScheduleOperationProfile? producer) ||
                !operations.ContainsKey(dependence.ConsumerId) || dependence.MinimumSeparationCycles < 0 ||
                dependence.IterationDistance < 0 || !Enum.IsDefined(dependence.Kind) ||
                dependence.Kind == ScheduleDependenceKind.EffectOrder && dependence.MinimumSeparationCycles < 1 ||
                dependence.IterationDistance > 0 && problem.InitiationInterval is null)
                return Refuse("Dependence endpoint, separation, effect order, or loop II is invalid.");
            if (dependence.Kind == ScheduleDependenceKind.Value &&
                dependence.MinimumSeparationCycles != producer.ResultLatencyCycles)
                return Refuse("Value dependence separation must equal its producer's explicit result latency.");
        }
        if (!DigestEquals(certificate.ProblemDigest, enabled
            ? ComputeEnabledCyclesDigest(problem, descriptors!, token) : problem.ComputeDigest(token)))
            return Refuse("Certificate is unbound or stale for the exact schedule problem bytes.");
        if (!ZeroDistanceGraphAcyclic(problem, operations.Keys, token, out string? cycleFailure))
            return Refuse(cycleFailure!);

        foreach (ScheduleDependence dependence in problem.Dependences)
        {
            token.ThrowIfCancellationRequested();
            long required = dependence.MinimumSeparationCycles -
                (long)dependence.IterationDistance * (problem.InitiationInterval ?? 0);
            long actual = (long)assignments[dependence.ConsumerId].StartCycle -
                assignments[dependence.ProducerId].StartCycle;
            if (actual < required)
                return Refuse($"Dependence '{dependence.ProducerId}->{dependence.ConsumerId}' violates separation-distance-II.")
                    with { DependencePlacementConflict = true };
        }

        if (!ResourceOccupancyFits(problem, operations, assignments, capacities, descriptors, token, out string? resourceFailure))
            return Refuse(resourceFailure!);
        if ((!enabled || periodicEnabled) &&
            !SameCycleDelayFits(problem, operations, assignments, token, out string? delayFailure, checkDelay: !enabled))
            return Refuse(delayFailure!);
        token.ThrowIfCancellationRequested();
        return new(true, null);
    }

    private static bool ResourceOccupancyFits(ScheduleProblemInput problem,
        IReadOnlyDictionary<string, ScheduleOperationProfile> operations,
        IReadOnlyDictionary<string, ScheduleAssignment> assignments,
        IReadOnlyDictionary<string, int> capacities, IReadOnlyDictionary<string, ResourceDescriptor>? descriptors,
        CancellationToken token, out string? refusal)
    {
        refusal = null;
        FunctionalUnitReservation.Calendar occupied = new FunctionalUnitReservation.Calendar(problem.InitiationInterval);
        Dictionary<string, int> intervals = problem.Resources.ToDictionary(r => r.Id, r => r.IssueIntervalCycles, StringComparer.Ordinal);
        foreach ((string operationId, ScheduleOperationProfile operation) in operations)
        {
            token.ThrowIfCancellationRequested();
            if (operation.RequiredResourceId is not { } resourceId) continue;
            int start = assignments[operationId].StartCycle;
            int lane = assignments[operationId].ResourceInstance!.Value;
            FunctionalUnitReservation binding = new FunctionalUnitReservation(resourceId, capacities[resourceId],
                lane, operation.ResultLatencyCycles!.Value, operation.ResourceOccupancyCycles,
                intervals[resourceId], problem.InitiationInterval);
            if (!binding.Feasible)
            {
                refusal = $"Resource '{resourceId}' instance {lane} cannot relaunch at the requested II.";
                return false;
            }
            ResourceDescriptor resource = descriptors is null ? new ResourceDescriptor(resourceId, ResourceKind.FunctionalUnit,
                ResourceTimeDomain.ClockCycles, resourceId, binding.Capacity) : descriptors[resourceId];
            if (!occupied.TryReserve(binding, resource, start, out long cycle, token))
            {
                refusal = $"Resource '{resourceId}' instance {lane} overlaps at cycle/residue {cycle}.";
                return false;
            }
        }
        return true;
    }

    /// <summary>Returns the verified issue-to-completion calendar for every resource-bound operation.</summary>
    public static IReadOnlyList<ScheduleResourceCalendarEntry> CreateResourceCalendar(
        ScheduleProblemInput problem, ScheduleCertificate certificate, CancellationToken token = default)
    {
        ScheduleCertificateCheck check = Verify(problem, certificate, token);
        if (!check.Feasible)
            throw new InvalidDataException(check.Refusal ?? "Schedule certificate is infeasible.");

        return BuildCalendar(problem, certificate);
    }

    internal static IReadOnlyList<ScheduleResourceCalendarEntry> MakeCpuWindowCalendar(
        ScheduleProblemInput problem, ScheduleCertificate certificate, CancellationToken token)
    {
        var check = VerifyCpuWindow(problem, certificate, token);
        if (!check.Feasible)
            throw new InvalidDataException(check.Refusal ?? "Invalid dispatcher resource overlap.");
        return BuildCalendar(problem, certificate);
    }

    private static IReadOnlyList<ScheduleResourceCalendarEntry> BuildCalendar(
        ScheduleProblemInput problem, ScheduleCertificate certificate)
    {
        Dictionary<string, ScheduleOperationProfile> operations = problem.Operations
            .ToDictionary(operation => operation.Id, StringComparer.Ordinal);
        return certificate.Assignments
            .Where(assignment => assignment.ResourceId is not null)
            .OrderBy(assignment => assignment.StartCycle)
            .ThenBy(assignment => assignment.ResourceId, StringComparer.Ordinal)
            .ThenBy(assignment => assignment.ResourceInstance)
            .Select(assignment =>
            {
                ScheduleOperationProfile operation = operations[assignment.OperationId];
                return new ScheduleResourceCalendarEntry(assignment.OperationId, assignment.ResourceId!,
                    assignment.ResourceInstance!.Value, assignment.StartCycle,
                    checked(assignment.StartCycle + operation.ResultLatencyCycles!.Value),
                    operation.ResourceOccupancyCycles);
            })
            .ToArray();
    }

    private static bool SameCycleDelayFits(ScheduleProblemInput problem,
        IReadOnlyDictionary<string, ScheduleOperationProfile> operations,
        IReadOnlyDictionary<string, ScheduleAssignment> assignments, CancellationToken token,
        out string? refusal, bool checkDelay)
    {
        refusal = null;
        string[] ids = operations.Keys.ToArray();
        Dictionary<string, List<string>> successors = ids.ToDictionary(id => id,
            _ => new List<string>(), StringComparer.Ordinal);
        Dictionary<string, int> indegree = ids.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        foreach (ScheduleDependence edge in problem.Dependences)
        {
            token.ThrowIfCancellationRequested();
            long delta = (long)assignments[edge.ConsumerId].StartCycle -
                assignments[edge.ProducerId].StartCycle +
                (long)edge.IterationDistance * (problem.InitiationInterval ?? 0);
            if (delta == 0)
            {
                successors[edge.ProducerId].Add(edge.ConsumerId);
                indegree[edge.ConsumerId]++;
            }
        }

        Dictionary<string, long>? pathDelay = checkDelay ? ids.ToDictionary(id => id,
            id => operations[id].CombinationalDelayPicoseconds!.Value, StringComparer.Ordinal) : null;
        Queue<string> ready = new(indegree.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        int visited = 0;
        while (ready.TryDequeue(out string? current))
        {
            token.ThrowIfCancellationRequested();
            visited++;
            foreach (string next in successors[current])
            {
                token.ThrowIfCancellationRequested();
                if (pathDelay is not null)
                {
                    long candidate;
                    try
                    {
                        candidate = checked(pathDelay[current] + operations[next].CombinationalDelayPicoseconds!.Value);
                    }
                    catch (OverflowException)
                    {
                        refusal = "Same-cycle delay accumulation overflowed its explicit integer model.";
                        return false;
                    }
                    pathDelay[next] = Math.Max(pathDelay[next], candidate);
                }
                if (--indegree[next] == 0) ready.Enqueue(next);
            }
        }
        if (visited != ids.Length)
        {
            refusal = "Same-cycle dependence graph contains a cycle across modulo residues.";
            return false;
        }
        if (pathDelay is null) return true;
        long worst = pathDelay.Values.DefaultIfEmpty(0).Max();
        if (worst > problem.ClockPeriodPicoseconds)
        {
            refusal = $"Same-cycle combinational path delay {worst} ps exceeds clock period {problem.ClockPeriodPicoseconds} ps.";
            return false;
        }
        return true;
    }

    private static bool ZeroDistanceGraphAcyclic(ScheduleProblemInput problem,
        IEnumerable<string> operationIds, CancellationToken token, out string? refusal)
    {
        refusal = null;
        string[] ids = operationIds.ToArray();
        Dictionary<string, int> indegree = ids.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        Dictionary<string, List<string>> successors = ids.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (ScheduleDependence edge in problem.Dependences)
        {
            token.ThrowIfCancellationRequested();
            if (edge.IterationDistance != 0) continue;
            successors[edge.ProducerId].Add(edge.ConsumerId);
            indegree[edge.ConsumerId]++;
        }
        Queue<string> ready = new(indegree.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        int visited = 0;
        while (ready.TryDequeue(out string? current))
        {
            token.ThrowIfCancellationRequested();
            visited++;
            foreach (string next in successors[current])
            {
                token.ThrowIfCancellationRequested();
                if (--indegree[next] == 0) ready.Enqueue(next);
            }
        }
        if (visited == ids.Length) return true;
        refusal = "Zero-distance dependence graph contains an unsupported cycle.";
        return false;
    }

    private static bool MemoryPortsValid(ScheduleProblemInput problem,
        IReadOnlyDictionary<string, int> capacities, out string? refusal)
    {
        refusal = null;
        if (problem.MemoryPorts.IsDefaultOrEmpty) return true;
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (ScheduleMemoryPortConstraint? port in problem.MemoryPorts)
        {
            if (port is null || !Identity(port.ResourceId) || !ids.Add(port.ResourceId) ||
                !capacities.ContainsKey(port.ResourceId) || port.ReadPorts < 1 || port.WritePorts < 1 ||
                port.ReadLatencyCycles < 0 || port.WriteLatencyCycles < 0)
            {
                refusal = "Memory port constraints require unique resources, positive port counts, and known non-negative latency.";
                return false;
            }
            if (capacities[port.ResourceId] < Math.Max(port.ReadPorts, port.WritePorts))
            {
                refusal = $"Memory resource '{port.ResourceId}' capacity is below its declared port count.";
                return false;
            }
        }
        return true;
    }

    private static bool IntentValid(ScheduleBirIntent intent) =>
        !string.IsNullOrWhiteSpace(intent.ExactSymbol) && Sha256(intent.SymbolDigest) &&
        Sha256(intent.TypedBodyDigest) && Sha256(intent.BehavioralDigest);

    private static bool Sha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool Identity(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or ':' or '-');

    // RamChannelPool.ResourceId uses opcode/width/signedness. This spelling is
    // reserved for typed enabled-cycle functional units, not general identities.
    private static bool RamPoolIdentity(string? value)
    {
        if (value is not { Length: >= 6 and <= 8 } || value.Split('/') is not [var opcode, var width, "s" or "u"] ||
            opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor") ||
            width.Length is < 1 or > 2 || width[0] == '0') return false;
        return int.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture, out int bits) && bits is >= 1 and <= 64;
    }

    private static bool DigestEquals(string? actual, string expected)
    {
        if (actual is not { Length: 64 } || !actual.All(Uri.IsHexDigit)) return false;
        return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expected));
    }

    private static ScheduleCertificateCheck Refuse(string reason) => new(false, reason);
}
