using System.Collections.Immutable;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend;

/// <summary>Physical decisions for one cyclic RAM boundary. Each bank is a register array.
/// Unit members are in operand steering order. Member zero is the mux fallback.</summary>
public sealed record RamAllocationPlan(string BirSha256, string? Opcode,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamRegisterBank> Banks,
    ImmutableArray<RamSharedUnit> Units)
{
    public int LaunchPhase(int phase)
    {
        var expanded = Units.Where(unit => unit.Timing is not null).SelectMany(unit => unit.Uses)
            .Select(use => use.Phase).Distinct().Order().ToArray();
        int index = Array.IndexOf(expanded, phase);
        return index < 0 ? phase : Phases.Length + 1 + 2 * index;
    }

    public int PhysicalPhaseCount() => Phases.Length + 2 * Units.Where(unit => unit.Timing is not null)
        .SelectMany(unit => unit.Uses).Select(use => use.Phase).Distinct().Count();

    public int MaximumEnabledEdges(int logicalMaximum) =>
        checked(1 + (logicalMaximum - 1) / Phases.Length * PhysicalPhaseCount());
}

public sealed record RamUnitTiming(int ResultLatency, int Occupancy, int IssueInterval);

public sealed record RamRegisterBank(string Target, int Ordinal, int Elements);
public sealed record RamSharedUnit(string Id, int Width, bool Signed, ImmutableArray<RamUnitUse> Uses,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Opcode = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    RamUnitTiming? Timing = null);
public sealed record RamUnitUse(string Result, string OriginalNode, int Phase, string Left, string Right,
    string? LeftMux, string? RightMux, ImmutableArray<string> Consumers);
public sealed record RamMaterialization(HwValidationResult Validation, RamAllocationPlan? Allocation);
