using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

/// <summary>Exact simultaneous ADD/MUL issue lanes in the cyclic allocator.</summary>
public readonly record struct RamChannelCapacity(int Add, int Mul)
{
    public string Selection() => Add > 0 && Mul > 0 ? FormattableString.Invariant($"add{Add},mul{Mul}") :
        throw new InvalidDataException("RAM channel counts must be positive.");
}

/// <summary>Physical constraints for the single-flight transaction FSM. A null port
/// policy leaves the original register-bank access network unconstrained.</summary>
public sealed record RamArchitectureIntent(ImmutableArray<RamStagedPolicy> Policies,
    ImmutableArray<RamChannelCapacity> ChannelPairs, RamPhysicalBudget? OperatorBudget = null,
    int? MaximumEnabledEdges = null, int? MaximumInitiationInterval = null)
{
    public const int MaximumSeconds = 300;
    public const int MaximumReportBytes = 8 * 1024 * 1024;
    public string ExecutionModel => "TransactionFsm";
    public string TimingUnit => "enabledEdges";
    public ImmutableArray<RamStructuralMetric> Objectives => RamStructuralComparison.Objectives;

    public static ImmutableArray<string> SupportedPolicies { get; } =
        [.. from ports in Enumerable.Range(0, 5)
            from operations in Enum.GetValues<RamRegisteredOperations>()
            where ports != 0 || operations != RamRegisteredOperations.None
            select new RamStagedPolicy(ports == 0 ? null : new(ports), operations).Selection()];

    /// <summary>Explicit SDK-only joint search. Preserve independent channel choices and
    /// evaluate each requested register-bank policy both alone and with sized lanes.
    /// Registered FU implementations have fixed lane selection and are never silently resized.</summary>
    public static RamArchitectureIntent JointSearch(RamCapacitySearch capacities,
        ImmutableArray<RamMemoryPortPolicy> ports, ImmutableArray<RamRegisteredOperations> registered,
        RamPhysicalBudget? budget = null, int? maximumEnabledEdges = null, int? maximumInitiationInterval = null)
    {
        if (capacities is not { Valid: true } || ports.IsDefaultOrEmpty || ports.Length > 4 ||
            ports.Any(p => p is not { WritePorts: >= 1 and <= 4 }) || ports.Distinct().Count() != ports.Length ||
            registered.IsDefault || registered.Length > 4 || registered.Distinct().Count() != registered.Length ||
            registered.Any(op => !Enum.IsDefined(op) || op == RamRegisteredOperations.None) ||
            budget is { Add: < 0 } or { Mul: < 0 })
            throw new InvalidDataException("Unsupported joint memory or compute search domain.");
        long pairs = ((long)capacities.AddMax - capacities.AddMin + 1) *
            ((long)capacities.MulMax - capacities.MulMin + 1);
        if ((pairs + registered.Length) * (ports.Length + 1L) + ports.Length > RamCapacitySearch.MaximumPairs)
            throw new InvalidDataException("Joint resource search exceeds the policy budget.");
        ImmutableArray<RamChannelCapacity>.Builder channels = ImmutableArray.CreateBuilder<RamChannelCapacity>();
        for (long add = capacities.AddMin; add <= capacities.AddMax; add++)
            for (long mul = capacities.MulMin; mul <= capacities.MulMax; mul++)
                channels.Add(new((int)add, (int)mul));
        ImmutableArray<RamStagedPolicy>.Builder staged = ImmutableArray.CreateBuilder<RamStagedPolicy>();
        foreach (RamRegisteredOperations op in registered.Order()) staged.Add(new(null, op));
        foreach (RamMemoryPortPolicy? policy in ports.OrderBy(p => p.WritePorts))
        {
            staged.Add(new(policy, RamRegisteredOperations.None));
            foreach (RamRegisteredOperations op in registered.Order()) staged.Add(new(policy, op));
            foreach (RamChannelCapacity pair in channels)
                staged.Add(new(policy, RamRegisteredOperations.None, pair.Add, pair.Mul));
        }
        RamArchitectureIntent result = new RamArchitectureIntent(staged.ToImmutable(), channels.ToImmutable(), budget,
            maximumEnabledEdges, maximumInitiationInterval);
        _ = result.Selections();
        return result;
    }

    public static RamArchitectureIntent Parse(IReadOnlyList<string> selections, RamPhysicalBudget? budget = null)
    {
        if (selections.Count is < 1 or > RamCapacitySearch.MaximumPairs)
            throw new InvalidDataException("Invalid RAM selection count.");
        ImmutableArray<RamStagedPolicy>.Builder staged = ImmutableArray.CreateBuilder<RamStagedPolicy>();
        ImmutableArray<RamChannelCapacity>.Builder channels = ImmutableArray.CreateBuilder<RamChannelCapacity>();
        foreach (string? selection in selections)
        {
            if (selection is null || selection.StartsWith("v2-", StringComparison.Ordinal))
                throw new InvalidDataException("Expected a v3 channel pair or staged policy.");
            if (RamStagedPolicy.Parse(selection) is { } policy) staged.Add(policy);
            else if (RamAllocationPlan.TryChannelCounts(selection, out int add, out int mul)) channels.Add(new(add, mul));
            else throw new InvalidDataException("Unsupported RAM architecture policy.");
        }
        RamArchitectureIntent intent = new RamArchitectureIntent(staged.ToImmutable(), channels.ToImmutable(), budget);
        _ = intent.Selections();
        return intent;
    }

    /// <summary>Digest of the validated, ordered search constraints.</summary>
    public string IntentSha256()
    {
        ImmutableArray<string> selections = Selections();
        byte[] bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-parent-intent/v1",
            executionModel = ExecutionModel,
            timingUnit = TimingUnit,
            requestedSelections = selections,
            operatorBudget = OperatorBudget is { } budget ? new { add = budget.Add, mul = budget.Mul } : null,
            maximumEnabledEdges = MaximumEnabledEdges,
            maximumInitiationInterval = MaximumInitiationInterval
        });
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    }

    /// <summary>Returns the validated search order, including the base selections.</summary>
    public ImmutableArray<string> Selections()
    {
        if (Policies.IsDefault || ChannelPairs.IsDefault || Policies.Length + (long)ChannelPairs.Length
            is < 1 or > RamCapacitySearch.MaximumPairs || MaximumEnabledEdges is <= 0 ||
            MaximumInitiationInterval is <= 0 || Policies.Distinct().Count() != Policies.Length ||
            OperatorBudget is { Add: < 0 } or { Mul: < 0 })
            throw new InvalidDataException("Invalid or duplicate RAM constraints.");
        return [.. HardwareCompiler.RamVariantSelections(ChannelPairs.Select(p => p.Selection()).ToArray(), allowEmpty: true),
            .. Policies.Select(p => p.Selection())];
    }
}
