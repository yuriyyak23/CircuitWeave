using System.Globalization;

namespace CircuitWeave.Orchestration;

public sealed record RamCapacitySearch(int AddMin, int AddMax, int MulMin, int MulMax)
{
    public const int MaximumPairs = 256;

    public bool Valid => AddMin > 0 && AddMax >= AddMin && MulMin > 0 && MulMax >= MulMin &&
        ((long)AddMax - AddMin + 1) * ((long)MulMax - MulMin + 1) <= MaximumPairs;

    public bool Matches(IReadOnlyList<string> capacities)
    {
        if (!Valid) return false;
        var selected = capacities.ToHashSet(StringComparer.Ordinal);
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
        var search = new RamCapacitySearch(addMin, addMax, mulMin, mulMax);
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
        foreach (var op in module.Nodes.OfType<CircuitWeave.HWIR.HwOperationNode>())
            if (op.Opcode == "add") add++;
            else if (op.Opcode == "mul") mul++;
        return new(add, mul);
    }
}

public sealed record RamInfeasibleSelection(string Selection, string Reason, RamPhysicalBudget? Required);
public sealed record RamVariantSearchResult(
    System.Collections.Immutable.ImmutableArray<RamVariantCheckpoint> Variants,
    System.Collections.Immutable.ImmutableArray<RamInfeasibleSelection> Infeasible,
    RamPhysicalBudget? RequestedBudget);
