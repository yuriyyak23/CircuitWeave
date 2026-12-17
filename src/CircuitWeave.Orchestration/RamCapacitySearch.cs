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

    internal IEnumerable<string> Policies()
    {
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
