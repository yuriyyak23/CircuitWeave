using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Shared FU rows for the bounded 8080 P0 profile.</summary>
internal static class Cpu8080P0SharedResourceCatalog
{
    internal static ImmutableArray<BehavioralScheduleFunctionalUnitSpec> Units { get; } =
        Cpu8080P0ResourceCatalog.Create("fu8080.shared");
}
