using System.Collections.Immutable;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend;

/// <summary>Physical decisions for one cyclic RAM boundary. Each bank is a register array.
/// Unit members are in operand steering order. Member zero is the mux fallback.</summary>
public sealed record RamAllocationPlan(string BirSha256, string? Opcode,
    ImmutableArray<RamControlPhase> Phases, ImmutableArray<RamRegisterBank> Banks,
    ImmutableArray<RamSharedUnit> Units);

public sealed record RamRegisterBank(string Target, int Ordinal, int Elements);
public sealed record RamSharedUnit(string Id, int Width, bool Signed, ImmutableArray<RamUnitUse> Uses,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Opcode = null);
public sealed record RamUnitUse(string Result, string OriginalNode, int Phase, string Left, string Right,
    string? LeftMux, string? RightMux, ImmutableArray<string> Consumers);
public sealed record RamMaterialization(HwValidationResult Validation, RamAllocationPlan? Allocation);
