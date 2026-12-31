using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

[Flags]
internal enum BehavioralScalarProfile { None = 0, Combinational = 1 }
internal enum BehavioralScalarEffectKind { None, StateRead, StateWrite, MemoryRead, MemoryWrite, ControlFlow }
internal enum BehavioralScalarOverflowSemantics { NotApplicable, Wrap, Checked, Unknown }
[Flags]
internal enum BehavioralScalarFaultSemantics { None = 0, Overflow = 1, DivideByZero = 2, Bounds = 4, Unknown = 8 }

/// <summary>Semantic facts for one operation family. Presence in the catalog does not imply admission.</summary>
internal sealed record BehavioralScalarOperationProperties(
    BehavioralOpcode Opcode,
    int OperandCount,
    int ResultCount,
    BehavioralScalarEffectKind Effects,
    BehavioralScalarOverflowSemantics Overflow,
    BehavioralScalarFaultSemantics Faults,
    BehavioralScalarProfile Profiles,
    bool HasImplementedHwirMaterialization,
    bool MasksShiftCountByOperandWidth = false);

internal static class BehavioralScalarOperationRules
{
    // Both address proofs enumerate nonnegative cells. The count is masked
    // before shifting the 32-bit word. Callers must check the resulting cell.
    internal static int ShiftAddressCell(int cell, int count, bool left) =>
        left ? cell << (count & 31) : cell >> (count & 31);

    private static readonly IReadOnlyDictionary<BehavioralOpcode, BehavioralScalarOperationProperties> Properties =
        new Dictionary<BehavioralOpcode, BehavioralScalarOperationProperties>
        {
            [BehavioralOpcode.Argument] = Pure(BehavioralOpcode.Argument, 0, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Constant] = Pure(BehavioralOpcode.Constant, 0, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Copy] = Pure(BehavioralOpcode.Copy, 1, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Convert] = Pure(BehavioralOpcode.Convert, 1, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Add] = Wrapping(BehavioralOpcode.Add, 2),
            [BehavioralOpcode.Subtract] = Wrapping(BehavioralOpcode.Subtract, 2),
            [BehavioralOpcode.Multiply] = Wrapping(BehavioralOpcode.Multiply, 2),
            [BehavioralOpcode.Divide] = new(BehavioralOpcode.Divide, 2, 1,
                BehavioralScalarEffectKind.None, BehavioralScalarOverflowSemantics.NotApplicable,
                BehavioralScalarFaultSemantics.Overflow | BehavioralScalarFaultSemantics.DivideByZero,
                BehavioralScalarProfile.None, HasImplementedHwirMaterialization: false),
            [BehavioralOpcode.ShiftLeft] = Shift(BehavioralOpcode.ShiftLeft),
            [BehavioralOpcode.ShiftRight] = Shift(BehavioralOpcode.ShiftRight),
            [BehavioralOpcode.BitwiseAnd] = Pure(BehavioralOpcode.BitwiseAnd, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.BitwiseOr] = Pure(BehavioralOpcode.BitwiseOr, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.BitwiseXor] = Pure(BehavioralOpcode.BitwiseXor, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Equal] = Pure(BehavioralOpcode.Equal, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.NotEqual] = Pure(BehavioralOpcode.NotEqual, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.LessThan] = Pure(BehavioralOpcode.LessThan, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.LessThanOrEqual] = Pure(BehavioralOpcode.LessThanOrEqual, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.GreaterThan] = Pure(BehavioralOpcode.GreaterThan, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.GreaterThanOrEqual] = Pure(BehavioralOpcode.GreaterThanOrEqual, 2, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.UnaryPlus] = Pure(BehavioralOpcode.UnaryPlus, 1, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Negate] = Wrapping(BehavioralOpcode.Negate, 1),
            [BehavioralOpcode.OnesComplement] = Pure(BehavioralOpcode.OnesComplement, 1, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.LogicalNot] = Pure(BehavioralOpcode.LogicalNot, 1, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.Select] = Pure(BehavioralOpcode.Select, 3, BehavioralScalarProfile.Combinational),
            [BehavioralOpcode.RomRead] = Pure(BehavioralOpcode.RomRead, 1, BehavioralScalarProfile.Combinational)
        };

    public static bool TryGetProperties(BehavioralOpcode opcode,
        out BehavioralScalarOperationProperties? properties) => Properties.TryGetValue(opcode, out properties);

    public static bool IsExecutableInstruction(BehavioralInstruction instruction,
        IReadOnlyList<BehavioralScalarType> operands)
    {
        if (!Properties.TryGetValue(instruction.Opcode, out BehavioralScalarOperationProperties? properties) ||
            !properties.Profiles.HasFlag(BehavioralScalarProfile.Combinational) ||
            !properties.HasImplementedHwirMaterialization || properties.Effects != BehavioralScalarEffectKind.None ||
            properties.Faults != BehavioralScalarFaultSemantics.None)
            return false;

        if (!BehavioralScalarTypeRules.IsCanonical(instruction.Type) ||
            operands.Any(operand => !BehavioralScalarTypeRules.IsCanonical(operand)))
            return false;
        if (instruction.Opcode != BehavioralOpcode.RomRead && !instruction.RomWords.IsDefaultOrEmpty)
            return false;
        if (instruction.Opcode == BehavioralOpcode.Argument)
        {
            if (instruction.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                instruction.ConstantBits is not null || instruction.ConversionKind is not null)
                return false;
        }
        else if (instruction.ArgumentOrdinal is not null)
            return false;
        if (instruction.Opcode == BehavioralOpcode.Constant)
        {
            if (instruction.ConstantBits is not { } bits || bits < 0 ||
                bits >= (System.Numerics.BigInteger.One << instruction.Type.Width) ||
                instruction.ConversionKind is not null)
                return false;
        }
        else if (instruction.ConstantBits is not null)
            return false;
        if (instruction.Opcode == BehavioralOpcode.Convert)
            return operands.Count == 1 && instruction.ConversionKind is { } conversion &&
                IsConversionSignature(operands[0], instruction.Type, conversion, allowBooleanBitConversion: true);

        if (instruction.ConversionKind is not null || !HasValidSignature(instruction.Opcode, operands, instruction.Type))
            return false;

        return instruction.Opcode != BehavioralOpcode.RomRead ||
            !instruction.RomWords.IsDefaultOrEmpty && instruction.RomWords.Length <= 256 &&
            (operands[0].Width >= 8 || instruction.RomWords.Length <= 1 << operands[0].Width) &&
            instruction.RomWords.All(word => word >= 0 && word < (System.Numerics.BigInteger.One << instruction.Type.Width));
    }

    public static bool TryGetBinaryOpcode(BinaryOperatorKind kind, out BehavioralOpcode opcode)
    {
        opcode = kind switch
        {
            BinaryOperatorKind.Add => BehavioralOpcode.Add,
            BinaryOperatorKind.Subtract => BehavioralOpcode.Subtract,
            BinaryOperatorKind.Multiply => BehavioralOpcode.Multiply,
            BinaryOperatorKind.LeftShift => BehavioralOpcode.ShiftLeft,
            BinaryOperatorKind.RightShift => BehavioralOpcode.ShiftRight,
            BinaryOperatorKind.And => BehavioralOpcode.BitwiseAnd,
            BinaryOperatorKind.Or => BehavioralOpcode.BitwiseOr,
            BinaryOperatorKind.ExclusiveOr => BehavioralOpcode.BitwiseXor,
            BinaryOperatorKind.Equals => BehavioralOpcode.Equal,
            BinaryOperatorKind.NotEquals => BehavioralOpcode.NotEqual,
            BinaryOperatorKind.LessThan => BehavioralOpcode.LessThan,
            BinaryOperatorKind.LessThanOrEqual => BehavioralOpcode.LessThanOrEqual,
            BinaryOperatorKind.GreaterThan => BehavioralOpcode.GreaterThan,
            BinaryOperatorKind.GreaterThanOrEqual => BehavioralOpcode.GreaterThanOrEqual,
            _ => default
        };
        return kind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
            BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.And or
            BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr or BinaryOperatorKind.Equals or
            BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or
            BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual;
    }

    public static bool TryGetUnaryOpcode(UnaryOperatorKind kind, out BehavioralOpcode opcode)
    {
        opcode = kind switch
        {
            UnaryOperatorKind.Plus => BehavioralOpcode.UnaryPlus,
            UnaryOperatorKind.Minus => BehavioralOpcode.Negate,
            UnaryOperatorKind.BitwiseNegation => BehavioralOpcode.OnesComplement,
            UnaryOperatorKind.Not => BehavioralOpcode.LogicalNot,
            _ => default
        };
        return kind is UnaryOperatorKind.Plus or UnaryOperatorKind.Minus or
            UnaryOperatorKind.BitwiseNegation or UnaryOperatorKind.Not;
    }

    // Roslyn classifies implicit constant-expression narrowing separately from
    // numeric conversions. Admission and lowering must agree on this exact subset.
    internal static bool IsImplicitIntegerLiteral(IConversionOperation conversion) =>
        conversion is { IsImplicit: true, IsChecked: false, OperatorMethod: null,
            Conversion: { Exists: true, IsUserDefined: false, IsNumeric: false },
            ConstantValue: { HasValue: true, Value: not null },
            Operand: ILiteralOperation { Type.SpecialType: SpecialType.System_Int32 }, Type: { } type } &&
        RoslynBehavioralScalarBuilder.ScalarType(type) is { IsBoolean: false };

    public static bool TryGetBuiltInConversion(IConversionOperation conversion,
        out BehavioralScalarType source, out BehavioralScalarType destination,
        out BehavioralConversionKind kind,
        IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions = null)
    {
        source = null!;
        destination = null!;
        kind = default;
        if (!TryGetIntegralConversionShape(conversion, out BehavioralScalarType sourceType,
                out BehavioralScalarType destinationType, out BehavioralConversionKind conversionKind))
            return false;
        // Checked conversion can use the same bit transform only when the
        // source domain fits the destination or a range proof establishes safety.
        if (conversion.IsChecked && !CheckedConversionCannotOverflow(sourceType, destinationType) &&
            !RoslynScalarOperationFacts.IsCheckedConversionRangeSafe(conversion, destinationType,
                ownedExpressions))
            return false;
        source = sourceType;
        destination = destinationType;
        kind = conversionKind;
        return true;
    }

    internal static bool TryGetIntegralConversionShape(IConversionOperation conversion,
        out BehavioralScalarType source, out BehavioralScalarType destination,
        out BehavioralConversionKind kind)
    {
        source = null!;
        destination = null!;
        kind = default;
        if (conversion.OperatorMethod is not null ||
            !conversion.Conversion.Exists || !conversion.Conversion.IsNumeric ||
            conversion.Conversion.IsUserDefined ||
            conversion.Operand.Type is null || conversion.Type is null ||
            RoslynBehavioralScalarBuilder.ScalarType(conversion.Operand.Type) is not { IsBoolean: false } sourceType ||
            RoslynBehavioralScalarBuilder.ScalarType(conversion.Type) is not { IsBoolean: false } destinationType ||
            !TryGetConversionKind(sourceType, destinationType, out BehavioralConversionKind conversionKind))
            return false;
        source = sourceType;
        destination = destinationType;
        kind = conversionKind;
        return true;
    }

    private static bool CheckedConversionCannotOverflow(BehavioralScalarType source,
        BehavioralScalarType destination) =>
        source.IsSigned == destination.IsSigned && destination.Width >= source.Width ||
        !source.IsSigned && destination.IsSigned && destination.Width > source.Width;

    public static bool HasValidSignature(BehavioralOpcode opcode,
        IReadOnlyList<BehavioralScalarType> operands, BehavioralScalarType result)
    {
        if (!Properties.TryGetValue(opcode, out BehavioralScalarOperationProperties? properties) ||
            operands.Count != properties.OperandCount)
            return false;
        BehavioralScalarType a = operands.Count > 0 ? operands[0] : result;
        BehavioralScalarType b = operands.Count > 1 ? operands[1] : result;
        return opcode switch
        {
            BehavioralOpcode.Argument or BehavioralOpcode.Constant => operands.Count == 0,
            BehavioralOpcode.Copy => a == result,
            BehavioralOpcode.UnaryPlus => a == result && !result.IsBoolean,
            BehavioralOpcode.Convert => IsConversionSignature(a, result,
                result.Width > a.Width ? (a.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend) :
                result.Width < a.Width ? BehavioralConversionKind.Truncate : BehavioralConversionKind.Reinterpret),
            BehavioralOpcode.Add => IsAddSignature(operands, result),
            BehavioralOpcode.Subtract => IsSubtractSignature(operands, result),
            BehavioralOpcode.Multiply => IsMultiplySignature(operands, result),
            BehavioralOpcode.Divide => IsDivideSignature(operands, result),
            BehavioralOpcode.BitwiseAnd or
                BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor => a == b && b == result &&
                (opcode is BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor || !result.IsBoolean),
            BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight => a == result && !result.IsBoolean &&
                (result.Width is 32 or 64) && b.Width == 32 && !b.IsBoolean &&
                (b.ClrType is "int" or "global::System.Int32"),
            BehavioralOpcode.Equal or BehavioralOpcode.NotEqual => a == b && result.IsBoolean && result.Width == 1,
            BehavioralOpcode.LessThan or BehavioralOpcode.LessThanOrEqual or BehavioralOpcode.GreaterThan or
                BehavioralOpcode.GreaterThanOrEqual => a == b && !a.IsBoolean && result.IsBoolean && result.Width == 1,
            BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement => a == result && !result.IsBoolean,
            BehavioralOpcode.LogicalNot => a == result && result.IsBoolean && result.Width == 1,
            BehavioralOpcode.Select => a.IsBoolean && a.Width == 1 && b == operands[2] && b == result,
            BehavioralOpcode.RomRead => !a.IsBoolean && a.Width is >= 1 and <= 64,
            _ => false
        };
    }

    public static bool IsAddSignature(IReadOnlyList<BehavioralScalarType> operands,
        BehavioralScalarType result) => operands.Count == 2 && operands[0] == operands[1] &&
        operands[0] == result && !result.IsBoolean;

    public static bool IsSubtractSignature(IReadOnlyList<BehavioralScalarType> operands,
        BehavioralScalarType result) => operands.Count == 2 && operands[0] == operands[1] &&
        operands[0] == result && !result.IsBoolean;

    public static bool IsMultiplySignature(IReadOnlyList<BehavioralScalarType> operands,
        BehavioralScalarType result) => operands.Count == 2 && operands[0] == operands[1] &&
        operands[0] == result && !result.IsBoolean;

    public static bool IsDivideSignature(IReadOnlyList<BehavioralScalarType> operands,
        BehavioralScalarType result) => operands.Count == 2 && operands[0] == operands[1] &&
        operands[0] == result && (result.ClrType switch
        {
            "int" => result.Width == 32 && result.IsSigned && !result.IsBoolean,
            "uint" => result.Width == 32 && !result.IsSigned && !result.IsBoolean,
            "long" => result.Width == 64 && result.IsSigned && !result.IsBoolean,
            "ulong" => result.Width == 64 && !result.IsSigned && !result.IsBoolean,
            _ => false
        });

    public static bool IsSignedInt32DivideSignature(IReadOnlyList<BehavioralScalarType> operands,
        BehavioralScalarType result) => operands.Count == 2 && operands[0] == operands[1] &&
        operands[0] == result && result == new BehavioralScalarType("int", 32, true, false);

    public static bool TryGetConversionKind(BehavioralScalarType source,
        BehavioralScalarType destination, out BehavioralConversionKind kind)
    {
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

    private static BehavioralScalarOperationProperties Pure(BehavioralOpcode opcode, int arity,
        BehavioralScalarProfile profiles) => new(opcode, arity, 1, BehavioralScalarEffectKind.None,
        BehavioralScalarOverflowSemantics.NotApplicable, BehavioralScalarFaultSemantics.None, profiles,
        HasImplementedHwirMaterialization: true);

    private static BehavioralScalarOperationProperties Wrapping(BehavioralOpcode opcode, int arity) =>
        new(opcode, arity, 1, BehavioralScalarEffectKind.None, BehavioralScalarOverflowSemantics.Wrap,
            BehavioralScalarFaultSemantics.None, BehavioralScalarProfile.Combinational,
            HasImplementedHwirMaterialization: true);

    private static BehavioralScalarOperationProperties Shift(BehavioralOpcode opcode) =>
        new(opcode, 2, 1, BehavioralScalarEffectKind.None, BehavioralScalarOverflowSemantics.NotApplicable,
            BehavioralScalarFaultSemantics.None, BehavioralScalarProfile.Combinational,
            HasImplementedHwirMaterialization: true, MasksShiftCountByOperandWidth: true);
}
