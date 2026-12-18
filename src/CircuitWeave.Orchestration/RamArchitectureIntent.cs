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

    public static RamArchitectureIntent Parse(IReadOnlyList<string> selections, RamPhysicalBudget? budget = null)
    {
        if (selections.Count is < 1 or > RamCapacitySearch.MaximumPairs)
            throw new InvalidDataException("Invalid RAM selection count.");
        var staged = ImmutableArray.CreateBuilder<RamStagedPolicy>();
        var channels = ImmutableArray.CreateBuilder<RamChannelCapacity>();
        foreach (var selection in selections)
        {
            if (selection is null || selection.StartsWith("v2-", StringComparison.Ordinal))
                throw new InvalidDataException("Expected a v3 channel pair or staged policy.");
            if (RamStagedPolicy.Parse(selection) is { } policy) staged.Add(policy);
            else if (RamAllocationPlan.TryChannelCounts(selection, out int add, out int mul)) channels.Add(new(add, mul));
            else throw new InvalidDataException("Unsupported RAM architecture policy.");
        }
        var intent = new RamArchitectureIntent(staged.ToImmutable(), channels.ToImmutable(), budget);
        _ = intent.Selections();
        return intent;
    }

    internal ImmutableArray<string> Selections()
    {
        if (Policies.IsDefault || ChannelPairs.IsDefault || Policies.Length + (long)ChannelPairs.Length
            is < 1 or > RamCapacitySearch.MaximumPairs || MaximumEnabledEdges is <= 0 ||
            MaximumInitiationInterval is <= 0 || Policies.Distinct().Count() != Policies.Length)
            throw new InvalidDataException("Invalid or duplicate RAM constraints.");
        return [.. HardwareCompiler.RamVariantSelections(ChannelPairs.Select(p => p.Selection()).ToArray(), allowEmpty: true),
            .. Policies.Select(p => p.Selection())];
    }
}
