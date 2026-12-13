using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Shared typed lowering for pure built-in scalar Roslyn operations in diagnostic BIR paths.</summary>
internal sealed class BehavioralScalarExpressionLowerer(
    Func<BehavioralOpcode, IReadOnlyList<string>, BehavioralScalarType, IOperation,
        BigInteger?, int?, BehavioralConversionKind?, string> emit,
    Dictionary<ILocalSymbol, string> locals,
    Dictionary<IParameterSymbol, string> arguments,
    CancellationToken cancellationToken,
    Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>? captures = null)
{
    public string Lower(IOperation operation)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (operation.Type is null || RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { } type)
            throw new BehavioralExpressionRefusalException("Only built-in scalar typed expressions are supported.");
        switch (operation)
        {
            case IParenthesizedOperation parenthesized:
                return Lower(parenthesized.Operand);
            case IParameterReferenceOperation parameter:
                if (!arguments.TryGetValue(parameter.Parameter, out string? argument))
                {
                    argument = emit(BehavioralOpcode.Argument, [], type, parameter, null,
                        parameter.Parameter.Ordinal, null);
                    arguments.Add(parameter.Parameter, argument);
                }
                return argument;
            case ILocalReferenceOperation local when locals.TryGetValue(local.Local, out string? current):
                return current;
            case IFlowCaptureReferenceOperation captureReference:
                if (captures is null)
                    throw new BehavioralExpressionRefusalException(
                        $"Unsupported operation kind {operation.Kind}.");
                if (captureReference.IsInitialization)
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture initialization through an out argument is unsupported.");
                if (!captures.TryGetValue(captureReference.Id, out var captured))
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture reference is unavailable in the current CFG block state.");
                if (RoslynBehavioralScalarBuilder.ScalarType(captureReference.Type) != captured.Type)
                    throw new BehavioralExpressionRefusalException(
                        "Flow-capture reference type does not match its exact capture definition.");
                return captured.Value;
            case ILiteralOperation literal when literal.ConstantValue.HasValue:
                return emit(BehavioralOpcode.Constant, [], type, literal, ConstantBits(literal.ConstantValue.Value!, type), null, null);
            case IConversionOperation conversion when conversion.Conversion.IsIdentity &&
                SymbolEqualityComparer.Default.Equals(conversion.Operand.Type, conversion.Type):
                return emit(BehavioralOpcode.Copy, [Lower(conversion.Operand)], type, conversion, null, null, null);
            case IConversionOperation conversion when conversion.Conversion.IsNumeric && conversion.OperatorMethod is null &&
                !conversion.IsChecked && conversion.Operand.Type is not null &&
                RoslynBehavioralScalarBuilder.ScalarType(conversion.Operand.Type) is { IsBoolean: false } sourceType && !type.IsBoolean:
            {
                BehavioralConversionKind kind = type.Width > sourceType.Width
                    ? sourceType.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend
                    : type.Width < sourceType.Width
                        ? BehavioralConversionKind.Truncate
                        : BehavioralConversionKind.Reinterpret;
                return emit(BehavioralOpcode.Convert, [Lower(conversion.Operand)], type, conversion, null, null, kind);
            }
            case IConditionalOperation conditional when conditional.IsRef is false && ConditionalArmsMatch(conditional):
                return emit(BehavioralOpcode.Select,
                    [Lower(conditional.Condition), Lower(conditional.WhenTrue!), Lower(conditional.WhenFalse!)],
                    type, conditional, null, null, null);
            case IBinaryOperation binary when binary.OperatorMethod is null && !binary.IsChecked:
            {
                BehavioralOpcode? opcode = binary.OperatorKind switch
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
                    _ => null
                };
                if (opcode is null || binary.LeftOperand.Type is null || binary.RightOperand.Type is null)
                    throw new BehavioralExpressionRefusalException("Unsupported binary operation, overload, or mixed-width operands.");
                if (opcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight)
                {
                    if (!SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) ||
                        binary.RightOperand.Type.SpecialType != SpecialType.System_Int32 || type.Width is not (32 or 64))
                        throw new BehavioralExpressionRefusalException("Only built-in int32-count shifts over int32/int64 values are supported.");
                    return emit(opcode.Value, [Lower(binary.LeftOperand), Lower(binary.RightOperand)], type, binary, null, null, null);
                }
                if (!SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.RightOperand.Type))
                    throw new BehavioralExpressionRefusalException("Unsupported binary operation, overload, or mixed-width operands.");
                return emit(opcode.Value, [Lower(binary.LeftOperand), Lower(binary.RightOperand)], type, binary, null, null, null);
            }
            case IUnaryOperation unary when unary.OperatorMethod is null && !unary.IsChecked:
            {
                BehavioralOpcode? opcode = unary.OperatorKind switch
                {
                    UnaryOperatorKind.Plus => BehavioralOpcode.UnaryPlus,
                    UnaryOperatorKind.Minus => BehavioralOpcode.Negate,
                    UnaryOperatorKind.BitwiseNegation => BehavioralOpcode.OnesComplement,
                    UnaryOperatorKind.Not => BehavioralOpcode.LogicalNot,
                    _ => null
                };
                if (opcode is null) throw new BehavioralExpressionRefusalException("Unsupported unary operation or overload.");
                return emit(opcode.Value, [Lower(unary.Operand)], type, unary, null, null, null);
            }
            default:
                throw new BehavioralExpressionRefusalException($"Unsupported operation kind {operation.Kind}.");
        }
    }

    internal static bool ConditionalArmsMatch(IConditionalOperation conditional)
    {
        ITypeSymbol? trueType = conditional.WhenTrue?.Type;
        ITypeSymbol? falseType = conditional.WhenFalse?.Type;
        ITypeSymbol? resultType = conditional.Type;
        return trueType is not null && falseType is not null && resultType is not null &&
            SymbolEqualityComparer.Default.Equals(trueType, falseType) &&
            SymbolEqualityComparer.Default.Equals(trueType, resultType);
    }

    private static BigInteger ConstantBits(object value, BehavioralScalarType type)
    {
        BigInteger number = value switch
        {
            bool boolean => boolean ? BigInteger.One : BigInteger.Zero,
            char character => character,
            sbyte n => n, byte n => n, short n => n, ushort n => n,
            int n => n, uint n => n, long n => n, ulong n => n,
            _ => throw new BehavioralExpressionRefusalException("Unsupported constant representation.")
        };
        return number & ((BigInteger.One << type.Width) - BigInteger.One);
    }
}

internal sealed class BehavioralExpressionRefusalException(string message) : Exception(message);
