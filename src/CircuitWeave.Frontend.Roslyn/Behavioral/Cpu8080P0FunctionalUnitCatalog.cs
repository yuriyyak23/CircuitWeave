using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Target-pinned functional units for the bounded 8080 CPU slice.</summary>
public static class Cpu8080P0FunctionalUnitCatalog
{
    public static BehavioralScheduleFunctionalUnitCatalog Dedicated { get; } =
        Create("dedicated");

    public static BehavioralScheduleFunctionalUnitCatalog Shared { get; } =
        Create("shared");

    private static BehavioralScheduleFunctionalUnitCatalog Create(string variant)
    {
        ImmutableArray<BehavioralScheduleFunctionalUnitSpec> units = variant == "shared"
            ? Cpu8080P0SharedResourceCatalog.Units
            : Cpu8080P0DedicatedResourceCatalog.Units;
        return new("cw.cpu8080.p0.fu/v1", variant, units);
    }
}
