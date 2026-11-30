namespace CircuitWeave.Contracts;

/// <summary>
/// One bounded, typed ProjectReference global-property addition captured on the
/// incoming edge to a project node.
/// </summary>
public sealed record CSharpHlsProjectGlobalPropertyV1(string Name, string Value);

public static class CSharpHlsProjectGlobalPropertyContractV1
{
    public const int MaximumCount = 8;
    public const int MaximumValueLength = 512;

    public static bool IsValid(IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? values) =>
        values is not null && values.Count <= MaximumCount &&
        values.SequenceEqual(values.OrderBy(value => value?.Name, StringComparer.Ordinal), EqualityComparer<CSharpHlsProjectGlobalPropertyV1>.Default) &&
        values.Select(value => value?.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == values.Count &&
        values.All(value => value is not null && IsSupported(value.Name, value.Value));

    public static bool IsSupported(string? name, string? value)
    {
        if (name is null || value is null || value.Length > MaximumValueLength || value.Any(char.IsControl))
            return false;
        return name switch
        {
            "LangVersion" => value is "13.0" or "15.0",
            "Nullable" or "ImplicitUsings" => value is "disable" or "enable",
            "OutputType" => value is "Library" or "Exe",
            _ => false
        };
    }
}
