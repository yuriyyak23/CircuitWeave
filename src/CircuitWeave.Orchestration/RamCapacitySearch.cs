using System.Globalization;
using System.Collections.Immutable;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

public sealed record RamExplorationCapabilities(string Schema, int MaximumPairs,
    System.Collections.Immutable.ImmutableArray<string> BaseSelections, string DefaultChannels,
    string ChannelPattern, string SearchPattern, string OperatorBudgetPattern,
    string BudgetScope, bool BudgetPublication, string Timing, string BudgetResponseSchema)
{
    public static RamExplorationCapabilities Current { get; } = new(
        "circuitweave.ram-exploration-capabilities/v1", RamCapacitySearch.MaximumPairs,
        HardwareCompiler.RamVariantSelections([], allowEmpty: true), HardwareCompiler.DefaultRamVariantCapacity,
        "addN,mulM", "auto:addMin-addMax,mulMin-mulMax", "addN,mulM",
        "allHwirAddMulOperators", false, "maximumEnabledEdges", "circuitweave.ram-budget-exploration/v1");
}

public sealed record RamCapacitySearch(int AddMin, int AddMax, int MulMin, int MulMax)
{
    public const int MaximumPairs = 256;

    public bool Valid => AddMin > 0 && AddMax >= AddMin && MulMin > 0 && MulMax >= MulMin &&
        ((long)AddMax - AddMin + 1) * ((long)MulMax - MulMin + 1) <= MaximumPairs;

    public bool Matches(IReadOnlyList<string> capacities)
    {
        if (!Valid || capacities.Count > MaximumPairs) return false;
        HashSet<string> selected = capacities.ToHashSet(StringComparer.Ordinal);
        return Policies().Where(selected.Contains).SequenceEqual(capacities);
    }

    public IEnumerable<string> Policies()
    {
        if (!Valid) throw new InvalidDataException("Invalid RAM capacity search range.");
        for (long add = AddMin; add <= AddMax; add++)
            for (long mul = MulMin; mul <= MulMax; mul++)
                yield return FormattableString.Invariant($"add{add},mul{mul}");
    }

    public static RamCapacitySearch? Parse(string? value)
    {
        if (value is null || !value.StartsWith("auto:", StringComparison.Ordinal) ||
            value[5..].Split(',') is not [var adds, var muls] ||
            !Range(adds, out int addMin, out int addMax) || !Range(muls, out int mulMin, out int mulMax))
            return null;
        RamCapacitySearch search = new RamCapacitySearch(addMin, addMax, mulMin, mulMax);
        return search.Valid ? search : null;
    }

    private static bool Range(string value, out int min, out int max)
    {
        min = max = 0;
        return value.Split('-') is [var first, var last] &&
            Number(first, out min) && Number(last, out max);
    }

    private static bool Number(string value, out int count) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out count) &&
        count.ToString(CultureInfo.InvariantCulture) == value;
}

/// <summary>All ADD/MUL operators in the validated module, including dedicated and
/// split-product support arithmetic. These counts do not predict mapped DSP usage.</summary>
public sealed record RamPhysicalBudget(int Add, int Mul)
{
    public static RamPhysicalBudget? Parse(string? text)
    {
        if (text?.Split(',') is not [var add, var mul] || !add.StartsWith("add", StringComparison.Ordinal) ||
            !mul.StartsWith("mul", StringComparison.Ordinal) ||
            !int.TryParse(add.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int a) ||
            !int.TryParse(mul.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int m) ||
            text != FormattableString.Invariant($"add{a},mul{m}")) return null;
        return new(a, m);
    }

    public bool Allows(RamPhysicalBudget usage) => Add >= usage.Add && Mul >= usage.Mul;
    public static RamPhysicalBudget Count(CircuitWeave.HWIR.HwModule module)
    {
        int add = 0, mul = 0;
        foreach (HwOperationNode op in module.Nodes.OfType<CircuitWeave.HWIR.HwOperationNode>())
            if (op.Opcode == "add") add++;
            else if (op.Opcode == "mul") mul++;
        return new(add, mul);
    }
}

public sealed record RamDeclaredTiming(int MaximumEnabledEdges, int InitiationInterval);

public sealed record RamInfeasibleSelection(string Selection, string Reason, RamPhysicalBudget? Required)
{
    public RamPhysicalBudget? Available { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public RamDeclaredTiming? Timing { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public CircuitWeave.Frontend.RamAtomicWriteDemand? AtomicWriteDemand { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string SearchReason => SearchExhausted ? "searchExhausted" : ReasonCode;

    public string ReasonCode => AtomicWriteDemand is not null ? "atomicWriteLanesExceeded" :
        Timing is not null ? "declaredTimingExceeded" : Required is null ? "channelUnavailable" :
        IsLowerBound ? "plannedMinimumExceeded" : "hwirBudgetExceeded";
    public bool IsLowerBound { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SearchExhausted { get; init; }
}

/// <summary>Aggregate interpretation of a bounded structural search. It describes the
/// observed search result and never claims proof of global infeasibility.</summary>
public enum RamSearchDisposition
{
    CandidateFound,
    ChannelUnavailable,
    LowerBoundExceeded,
    MeasuredBudgetExceeded,
    SearchExhausted,
    MixedRejections,
    DeclaredTimingExceeded,
    AtomicWriteLanesExceeded
}

/// <summary>SDK outcome. Infeasibility is scoped to the enumerated physical plans.</summary>
public enum RamSynthesisStatus { Feasible, ProvenInfeasible, SearchExhausted, Unsupported, Cancelled, BackendFailed }

/// <summary>Identity of the admitted input and semantic intent for an interrupted search.
/// This identifies the prefix only and grants no publication authority.</summary>
public sealed record RamInterruptedSearchIdentity(string RequestSha256, string SnapshotSha256,
    string BirCheckpointSha256, string BirSha256, string ParentIntentSha256);

public sealed record RamSynthesisResult(RamSynthesisStatus Status, string Reason,
    RamExplorationReport? Report = null, RamVariantBackendException? BackendFailure = null)
{
    /// <summary>Identity of the interrupted search, absent before BIR admission.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public RamInterruptedSearchIdentity? InterruptedIdentity { get; internal init; }

    /// <summary>Verified checkpoint identities delivered before interruption. The
    /// prefix has no final frontier and grants no publication authority.</summary>
    public System.Collections.Immutable.ImmutableArray<RamVariantCheckpoint> InterruptedPrefix { get; internal init; } = [];
    /// <summary>Number of completed selections before interruption, including rejected selections.</summary>
    public int? CompletedSelectionCount { get; internal init; }
}

public sealed record RamSearchOutcome(RamSearchDisposition Disposition,
    System.Collections.Immutable.ImmutableArray<string> ReasonCodes);

public sealed record RamVariantSearchResult(
    System.Collections.Immutable.ImmutableArray<RamVariantCheckpoint> Variants,
    System.Collections.Immutable.ImmutableArray<RamInfeasibleSelection> Infeasible,
    RamPhysicalBudget? RequestedBudget)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public RamSearchOutcome Outcome => RamSearchOutcomeClassifier.Classify(Variants, Infeasible);
    [System.Text.Json.Serialization.JsonIgnore]
    public RamExplorationReport? Report { get; internal init; }
    public string? BirCheckpointSha256 { get; init; }
    public string? BirSha256 { get; init; }
    public System.Collections.Immutable.ImmutableArray<RamOperatorUsage> Achieved { get; init; } = [];
}

public static class RamSearchOutcomeClassifier
{
    public static RamSearchOutcome Classify(
        System.Collections.Immutable.ImmutableArray<RamVariantCheckpoint> variants,
        System.Collections.Immutable.ImmutableArray<RamInfeasibleSelection> infeasible)
    {
        ImmutableArray<string> reasons = infeasible.Select(item => item.SearchReason)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();
        RamSearchDisposition disposition = !variants.IsEmpty ? RamSearchDisposition.CandidateFound :
            reasons.Contains("searchExhausted", StringComparer.Ordinal) ? RamSearchDisposition.SearchExhausted :
            reasons.Length > 1 ? RamSearchDisposition.MixedRejections :
            reasons.Contains("atomicWriteLanesExceeded", StringComparer.Ordinal) ? RamSearchDisposition.AtomicWriteLanesExceeded :
            reasons.Contains("declaredTimingExceeded", StringComparer.Ordinal) ? RamSearchDisposition.DeclaredTimingExceeded :
            reasons.Contains("channelUnavailable", StringComparer.Ordinal) ? RamSearchDisposition.ChannelUnavailable :
            reasons.Contains("plannedMinimumExceeded", StringComparer.Ordinal) ? RamSearchDisposition.LowerBoundExceeded :
            reasons.Contains("hwirBudgetExceeded", StringComparer.Ordinal) ? RamSearchDisposition.MeasuredBudgetExceeded :
            RamSearchDisposition.SearchExhausted;
        return new(disposition, reasons);
    }
}

public sealed record RamOperatorUsage(string Selection, RamPhysicalBudget Operators);

internal sealed class RamTimingLimitException(RamDeclaredTiming timing)
    : InvalidOperationException("Declared transaction timing exceeds the requested bound.")
{
    internal RamDeclaredTiming Timing { get; } = timing;
}

internal sealed class RamOperatorLimitException(RamPhysicalBudget minimum)
    : InvalidOperationException("Planned operators exceed physical budget.")
{
    internal RamPhysicalBudget Minimum { get; } = minimum;
}
