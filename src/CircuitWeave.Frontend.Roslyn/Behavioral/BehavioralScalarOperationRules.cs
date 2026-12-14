namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Known scalar operation properties; this is not an admission or scheduling catalog.</summary>
internal sealed record BehavioralScalarOperationProperties(
    BehavioralOpcode Opcode,
    int OperandCount,
    int ResultCount,
    bool HasExplicitStateOrMemoryEffects,
    bool OverflowSemanticsEncoded,
    bool FaultSemanticsEncoded,
    bool ProductionProfileAdmission);

/// <summary>
/// Shared, deliberately partial typed rules for the initial Add/Convert compatibility rows.
/// Source overflow/fault context and production profile admission remain outside this table.
/// </summary>
internal static class BehavioralScalarOperationRules
{
    private static readonly IReadOnlyDictionary<BehavioralOpcode, BehavioralScalarOperationProperties> Properties =
        new Dictionary<BehavioralOpcode, BehavioralScalarOperationProperties>
        {
            [BehavioralOpcode.Add] = new(BehavioralOpcode.Add, 2, 1,
                HasExplicitStateOrMemoryEffects: false,
                OverflowSemanticsEncoded: false,
                FaultSemanticsEncoded: false,
                ProductionProfileAdmission: false),
            [BehavioralOpcode.Convert] = new(BehavioralOpcode.Convert, 1, 1,
                HasExplicitStateOrMemoryEffects: false,
                OverflowSemanticsEncoded: false,
                FaultSemanticsEncoded: false,
                ProductionProfileAdmission: false)
        };

    public static bool TryGetProperties(BehavioralOpcode opcode,
        out BehavioralScalarOperationProperties? properties) => Properties.TryGetValue(opcode, out properties);

    public static bool IsAddSignature(IReadOnlyList<BehavioralScalarType> operands,
        BehavioralScalarType result) =>
        operands.Count == Properties[BehavioralOpcode.Add].OperandCount &&
        operands[0] == operands[1] && operands[0] == result && !result.IsBoolean;

    public static bool TryGetConversionKind(BehavioralScalarType source,
        BehavioralScalarType destination, out BehavioralConversionKind kind)
    {
        kind = default;
        kind = destination.Width > source.Width
            ? source.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend
            : destination.Width < source.Width
                ? BehavioralConversionKind.Truncate
                : BehavioralConversionKind.Reinterpret;
        return true;
    }

    public static bool IsConversionSignature(BehavioralScalarType source,
        BehavioralScalarType destination, BehavioralConversionKind kind,
        bool allowBooleanBitConversion = false) =>
        (allowBooleanBitConversion || !source.IsBoolean && !destination.IsBoolean) &&
        TryGetConversionKind(source, destination, out BehavioralConversionKind expected) && kind == expected;
}
