using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Shared, fail-closed predicates for scalar expression shapes admitted by the bounded frontend.</summary>
internal static class RoslynScalarOperationFacts
{
    public static bool IsPureShortCircuitBoolean(IOperation? operation)
    {
        while (operation is IParenthesizedOperation parenthesized)
            operation = parenthesized.Operand;
        return operation is IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr,
                OperatorMethod: null,
                IsChecked: false,
                Type.SpecialType: SpecialType.System_Boolean,
                LeftOperand.Type.SpecialType: SpecialType.System_Boolean,
                RightOperand.Type.SpecialType: SpecialType.System_Boolean
            };
    }

    public static bool IsConditionalSelector(IOperation? operation)
    {
        while (operation is IParenthesizedOperation parenthesized)
            operation = parenthesized.Operand;
        if (operation?.Type?.SpecialType != SpecialType.System_Boolean)
            return false;

        if (operation is IBinaryOperation binary)
        {
            if (binary.OperatorMethod is not null || binary.IsChecked)
                return false;
            if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or
                BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or
                BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual)
                return IsScalar(binary.LeftOperand.Type) &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.RightOperand.Type);
            if (binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or
                BinaryOperatorKind.ExclusiveOr or BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
                return binary.LeftOperand.Type?.SpecialType == SpecialType.System_Boolean &&
                    binary.RightOperand.Type?.SpecialType == SpecialType.System_Boolean &&
                    IsConditionalSelector(binary.LeftOperand) && IsConditionalSelector(binary.RightOperand);
            return false;
        }

        if (operation is IUnaryOperation unary)
            return unary.OperatorKind == UnaryOperatorKind.Not && unary.OperatorMethod is null && !unary.IsChecked &&
                unary.Operand.Type?.SpecialType == SpecialType.System_Boolean &&
                IsConditionalSelector(unary.Operand);

        if (operation is IConditionalOperation conditional)
            return conditional.WhenFalse is not null && IsConditionalSelector(conditional.Condition) &&
                conditional.WhenTrue.Type?.SpecialType == SpecialType.System_Boolean &&
                conditional.WhenFalse.Type?.SpecialType == SpecialType.System_Boolean &&
                IsConditionalSelector(conditional.WhenTrue) && IsConditionalSelector(conditional.WhenFalse);

        return operation is IParameterReferenceOperation or ILocalReferenceOperation or ILiteralOperation or
            IFieldReferenceOperation or IInvocationOperation;
    }

    private static bool IsScalar(ITypeSymbol? type) => type?.SpecialType is
        SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_SByte or
        SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or
        SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64;

}
