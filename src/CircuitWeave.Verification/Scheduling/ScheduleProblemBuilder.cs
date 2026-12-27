using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.Verification.Scheduling;


/// <summary>Explicit timing and resource facts for one exact typed operation signature.</summary>
public sealed record ScheduleOperationTimingBinding(string Signature,
    int? ResultLatencyCycles, long? CombinationalDelayPicoseconds,
    bool ResourceModelKnown, string? RequiredResourceId, int ResourceOccupancyCycles);

public sealed record ScheduleProblemBuildResult(ScheduleProblemInput? Problem, string? Refusal)
{
    public bool Accepted => Problem is not null;

    public static ScheduleProblemBuildResult Reject(string reason) => new(null, reason);
}

/// <summary>
/// Builds the bounded value-dependence graph for a straight-line pure SSA operation list.
/// It assigns no timing or resource defaults and does not schedule operations.
/// </summary>
public static class ScheduleProblemBuilder
{
    private const int MaxOperations = 128;
    private const int MaxDependences = 512;
    private const int MaxResources = 32;

    public static ScheduleProblemBuildResult BuildStraightLinePure(
        BehavioralScheduleProjectionV1? projection,
        string clockDomain,
        long clockPeriodPicoseconds,
        IReadOnlyList<ScheduleOperationTimingBinding>? timingBindings,
        IReadOnlyList<ScheduleResourceCapacity>? resources)
    {
        if (projection is null || string.IsNullOrWhiteSpace(projection.ExactSymbol) ||
            !Sha256(projection.SymbolDigest) || !Sha256(projection.TypedBodyDigest) ||
            projection.InputValueIds is null || projection.Operations is null ||
            projection.ReturnValueId is null || projection.Operations.Count is < 1 or > MaxOperations ||
            projection.InputValueIds.Count > MaxOperations * 4)
            return ScheduleProblemBuildResult.Reject("Schedule projection is absent or not bound to exact source and body identities.");

        if (!Sha256(projection.BehavioralDigest))
            return ScheduleProblemBuildResult.Reject("Missing exact BIR identity.");
        string sourcePrefix = BehavioralScheduleProjectionV1.OperationPrefix(projection.SymbolDigest,
            projection.TypedBodyDigest, projection.BehavioralDigest);
        List<BehavioralScheduleOperationV1> expectedOperations = new List<BehavioralScheduleOperationV1>(projection.Operations.Count);
        HashSet<string> knownValues = new HashSet<string>(projection.InputValueIds, StringComparer.Ordinal);
        if (knownValues.Count != projection.InputValueIds.Count)
            return ScheduleProblemBuildResult.Reject("Schedule projection input identities are duplicated.");

        for (int ordinal = 0; ordinal < projection.Operations.Count; ordinal++)
        {
            BehavioralScheduleOperationV1? operation = projection.Operations[ordinal];
            string expectedId = sourcePrefix + ordinal.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            if (operation is null || operation.OperationId != expectedId ||
                !knownValues.Add(operation.ResultValueId))
                return ScheduleProblemBuildResult.Reject("Projection operation identity is stale, out of order, or shadows an input/result value.");
            expectedOperations.Add(new(operation.OperationId, operation.Signature,
                operation.ResultValueId, operation.OperandValueIds));
        }
        if (projection.ReturnValueIds is not { Count: >= 1 and <= 16 } ||
            projection.ReturnValueIds[0] != projection.ReturnValueId ||
            projection.ReturnValueIds.Any(id => !knownValues.Contains(id)))
            return ScheduleProblemBuildResult.Reject("Projected return value is not a declared input or operation result.");

        ScheduleProblemBuildResult built = BuildStraightLinePure(clockDomain, clockPeriodPicoseconds,
            expectedOperations, projection.InputValueIds, timingBindings, resources);
        return built;
    }

    /// <summary>Builds the same bounded graph with explicit memory port and latency constraints.</summary>
    public static ScheduleProblemBuildResult BuildStraightLinePure(
        BehavioralScheduleProjectionV1? projection,
        string clockDomain,
        long clockPeriodPicoseconds,
        IReadOnlyList<ScheduleOperationTimingBinding>? timingBindings,
        IReadOnlyList<ScheduleResourceCapacity>? resources,
        IReadOnlyList<ScheduleMemoryPortConstraint>? memoryPorts)
    {
        ScheduleProblemBuildResult built = BuildStraightLinePure(projection, clockDomain,
            clockPeriodPicoseconds, timingBindings, resources);
        if (!built.Accepted)
            return built;
        if (memoryPorts is null)
            return ScheduleProblemBuildResult.Reject("Memory port constraints must be explicit when supplied.");
        ScheduleMemoryPortConstraint[] copied = memoryPorts.ToArray();
        if (copied.Any(port => port is null))
            return ScheduleProblemBuildResult.Reject("Memory port constraints cannot contain null rows.");
        return built with
        {
            Problem = built.Problem! with
            {
                BirIntent = new ScheduleBirIntent(projection!.ExactSymbol, projection.SymbolDigest,
                    projection.TypedBodyDigest, projection.BehavioralDigest),
                MemoryPorts = copied.ToImmutableArray()
            }
        };
    }

    private static ScheduleProblemBuildResult BuildStraightLinePure(
        string clockDomain,
        long clockPeriodPicoseconds,
        IReadOnlyList<BehavioralScheduleOperationV1>? operations,
        IReadOnlyList<string>? inputValueIds,
        IReadOnlyList<ScheduleOperationTimingBinding>? timingBindings,
        IReadOnlyList<ScheduleResourceCapacity>? resources)
    {
        if (!Identity(clockDomain) || clockPeriodPicoseconds <= 0 || operations is null ||
            inputValueIds is null || timingBindings is null || resources is null ||
            operations.Count is < 1 or > MaxOperations || inputValueIds.Count > MaxOperations * 4 ||
            timingBindings.Count > MaxOperations || resources.Count > MaxResources)
            return ScheduleProblemBuildResult.Reject("Clock, bounded operations, inputs, timing bindings, or resources are invalid.");

        operations = operations.Select(operation => operation is null ? null! : operation with
        {
            OperandValueIds = operation.OperandValueIds is null
                ? null!
                : Array.AsReadOnly(operation.OperandValueIds.ToArray())
        }).ToArray();
        inputValueIds = inputValueIds.ToArray();
        timingBindings = timingBindings.ToArray();
        resources = resources.ToArray();
        if (operations.Count is < 1 or > MaxOperations || inputValueIds.Count > MaxOperations * 4 ||
            timingBindings.Count > MaxOperations || resources.Count > MaxResources)
            return ScheduleProblemBuildResult.Reject("Copied scheduling inputs exceed their bounded sizes.");

        HashSet<string> knownInputs = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? input in inputValueIds)
            if (!Identity(input) || !knownInputs.Add(input!))
                return ScheduleProblemBuildResult.Reject("Input value identities must be valid and unique.");

        Dictionary<string, ScheduleOperationTimingBinding> bindingsBySignature = new Dictionary<string, ScheduleOperationTimingBinding>(StringComparer.Ordinal);
        foreach (ScheduleOperationTimingBinding? binding in timingBindings)
        {
            if (binding is null || !SignatureValid(binding.Signature) ||
                binding.ResultLatencyCycles is null or < 0 ||
                binding.CombinationalDelayPicoseconds is null or < 0 ||
                !binding.ResourceModelKnown ||
                binding.RequiredResourceId is not null &&
                    (!Identity(binding.RequiredResourceId) || binding.ResourceOccupancyCycles is < 1 or > 32) ||
                binding.RequiredResourceId is null && binding.ResourceOccupancyCycles != 0 ||
                !bindingsBySignature.TryAdd(binding.Signature, binding))
                return ScheduleProblemBuildResult.Reject("Timing/resource bindings must be known, explicit, valid, and unique per operation signature.");
        }

        Dictionary<string, ScheduleResourceCapacity> resourceRows = new Dictionary<string, ScheduleResourceCapacity>(StringComparer.Ordinal);
        foreach (ScheduleResourceCapacity? resource in resources)
            if (resource is null || !Identity(resource.Id) || resource.Capacity < 1 ||
                resource.IssueIntervalCycles is < 1 or > 32 || !resourceRows.TryAdd(resource.Id, resource))
                return ScheduleProblemBuildResult.Reject("Resources require unique identities, positive capacity, and issue interval in [1, 32].");

        HashSet<string> operationIds = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, string> resultProducers = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, int> operationOrdinals = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int ordinal = 0; ordinal < operations.Count; ordinal++)
        {
            BehavioralScheduleOperationV1? operation = operations[ordinal];
            if (operation is null || !Identity(operation.OperationId) || !SignatureValid(operation.Signature) ||
                !Identity(operation.ResultValueId) || operation.OperandValueIds is null ||
                operation.OperandValueIds.Any(operand => !Identity(operand)) ||
                !operationIds.Add(operation.OperationId) ||
                knownInputs.Contains(operation.ResultValueId) ||
                !resultProducers.TryAdd(operation.ResultValueId, operation.OperationId))
                return ScheduleProblemBuildResult.Reject("SSA operation and result identities must be valid and unique.");
            operationOrdinals.Add(operation.OperationId, ordinal);
        }

        List<ScheduleOperationProfile> profiles = new List<ScheduleOperationProfile>(operations.Count);
        Dictionary<string, ScheduleOperationProfile> profilesById = new Dictionary<string, ScheduleOperationProfile>(StringComparer.Ordinal);
        foreach (BehavioralScheduleOperationV1 operation in operations)
        {
            if (!bindingsBySignature.TryGetValue(operation.Signature, out ScheduleOperationTimingBinding? binding))
                return ScheduleProblemBuildResult.Reject($"No explicit timing/resource binding exists for '{operation.Signature}'.");
            if (binding.RequiredResourceId is { } resourceId && !resourceRows.ContainsKey(resourceId))
                return ScheduleProblemBuildResult.Reject($"Operation '{operation.Signature}' names an undeclared resource.");
            ScheduleOperationProfile profile = new(operation.OperationId,
                binding.ResultLatencyCycles, binding.CombinationalDelayPicoseconds,
                binding.ResourceModelKnown, binding.RequiredResourceId, binding.ResourceOccupancyCycles);
            profiles.Add(profile);
            profilesById.Add(profile.Id, profile);
        }

        List<ScheduleDependence> dependenceRows = new List<ScheduleDependence>();
        HashSet<(string Producer, string Consumer)> uniqueEdges = new HashSet<(string Producer, string Consumer)>();
        foreach (BehavioralScheduleOperationV1 operation in operations)
        {
            foreach (string operand in operation.OperandValueIds)
            {
                if (resultProducers.TryGetValue(operand, out string? producerId))
                {
                    if (operationOrdinals[producerId] >= operationOrdinals[operation.OperationId])
                        return ScheduleProblemBuildResult.Reject("SSA operand producer does not dominate its consumer or the graph contains a cycle.");
                    if (uniqueEdges.Add((producerId, operation.OperationId)))
                    {
                        ScheduleOperationProfile producer = profilesById[producerId];
                        dependenceRows.Add(new ScheduleDependence(producerId, operation.OperationId,
                            producer.ResultLatencyCycles!.Value, 0, ScheduleDependenceKind.Value));
                    }
                }
                else if (!knownInputs.Contains(operand))
                    return ScheduleProblemBuildResult.Reject($"Operand '{operand}' is neither a declared input nor an SSA operation result.");
            }
        }

        if (dependenceRows.Count > MaxDependences)
            return ScheduleProblemBuildResult.Reject("Value-dependence graph exceeds the bounded edge count.");

        ScheduleProblemInput immutableProblem = new ScheduleProblemInput(clockDomain, clockPeriodPicoseconds, null,
            profiles.ToImmutableArray(), dependenceRows.ToImmutableArray(), resources.ToImmutableArray());
        return new(immutableProblem, null);
    }

    private static bool Identity(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or ':' or '-');

    private static bool SignatureValid(string? value) => value is { Length: > 0 and <= 512 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) ||
            character is '_' or '.' or ':' or '-' or '(' or ')' or ',' or '<' or '>' or '[' or ']');

    private static bool Sha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
