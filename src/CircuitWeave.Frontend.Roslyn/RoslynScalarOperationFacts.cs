using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Shared, fail-closed predicates for scalar expression shapes admitted by the bounded frontend.</summary>
internal static class RoslynScalarOperationFacts
{
    public static bool TryGetAssignedLocalBranchMerge(IConditionalOperation conditional,
        out ILocalSymbol? target, out IOperation? whenTrue, out IOperation? whenFalse)
    {
        target = null;
        whenTrue = null;
        whenFalse = null;
        IOperation? trueStatement = UnwrapAssignmentStatement(SingleIfBranchStatement(conditional.WhenTrue));
        IOperation? falseStatement = conditional.WhenFalse is null ? null :
            UnwrapAssignmentStatement(SingleIfBranchStatement(conditional.WhenFalse));
        if (trueStatement is not ISimpleAssignmentOperation trueAssignment ||
            falseStatement is not ISimpleAssignmentOperation falseAssignment ||
            trueAssignment.Target is not ILocalReferenceOperation trueTarget ||
            falseAssignment.Target is not ILocalReferenceOperation falseTarget ||
            !SymbolEqualityComparer.Default.Equals(trueTarget.Local, falseTarget.Local) ||
            trueAssignment.IsRef || falseAssignment.IsRef || trueTarget.Local.RefKind != RefKind.None ||
            !IsScalar(trueAssignment.Value.Type) || !IsScalar(falseAssignment.Value.Type) ||
            !SymbolEqualityComparer.Default.Equals(trueAssignment.Value.Type, trueTarget.Type) ||
            !SymbolEqualityComparer.Default.Equals(falseAssignment.Value.Type, trueTarget.Type))
            return false;
        target = trueTarget.Local;
        whenTrue = trueAssignment.Value;
        whenFalse = falseAssignment.Value;
        return true;
    }

    public const int MaxDirectIfReturnDepth = 5;
    public const int MaxDirectIfReturnConditionals = (1 << MaxDirectIfReturnDepth) - 1;

    public static bool TryGetDirectIfReturnTree(IOperation? operation, ITypeSymbol returnType,
        out int conditionalCount, out int returnCount)
    {
        conditionalCount = 0;
        returnCount = 0;
        return operation is IConditionalOperation root &&
            TryVisitDirectIfReturnTree(root, returnType, 1, ref conditionalCount, ref returnCount);
    }

    public static IOperation? SingleIfBranchStatement(IOperation operation) => operation switch
    {
        IBlockOperation { Operations.Length: 1 } block => block.Operations[0],
        IBlockOperation => null,
        _ => operation
    };

    private static IOperation? UnwrapAssignmentStatement(IOperation? operation) => operation switch
    {
        IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
        ISimpleAssignmentOperation assignment => assignment,
        _ => null
    };

    public static bool TryGetBoundedIntegralConstantSwitch(IOperation? operation, ITypeSymbol returnType,
        out ISwitchExpressionOperation switchExpression)
    {
        switchExpression = null!;
        if (operation is not ISwitchExpressionOperation candidate ||
            candidate.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.SwitchExpressionSyntax ||
            !IsIntegral(candidate.Value.Type) ||
            !SymbolEqualityComparer.Default.Equals(candidate.Type, returnType) ||
            candidate.Arms.Length is < 2 or > 5)
            return false;

        int constantCount = candidate.Arms.Length - 1;
        for (int i = 0; i < candidate.Arms.Length; i++)
        {
            ISwitchExpressionArmOperation arm = candidate.Arms[i];
            if (arm.Guard is not null || arm.Locals.Length != 0 ||
                !SymbolEqualityComparer.Default.Equals(arm.Value.Type, returnType))
                return false;
            if (i < constantCount)
            {
                if (arm.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } pattern ||
                    !SymbolEqualityComparer.Default.Equals(pattern.Value.Type, candidate.Value.Type))
                    return false;
                object? constant = pattern.Value.ConstantValue.Value;
                for (int previous = 0; previous < i; previous++)
                {
                    var previousPattern = (IConstantPatternOperation)candidate.Arms[previous].Pattern;
                    if (Equals(previousPattern.Value.ConstantValue.Value, constant)) return false;
                }
            }
            else if (arm.Pattern is not IDiscardPatternOperation)
                return false;
        }

        switchExpression = candidate;
        return true;
    }

    public static int IntegralConstantArmCount(ISwitchExpressionOperation operation) =>
        operation.Arms.Length - 1;

    public static bool IsIntegral(ITypeSymbol? type) => type?.SpecialType is
        SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or
        SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or
        SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Char;

    private static bool TryVisitDirectIfReturnTree(IConditionalOperation conditional,
        ITypeSymbol returnType, int depth, ref int conditionalCount, ref int returnCount)
    {
        if (depth > MaxDirectIfReturnDepth || conditional.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax ||
            conditional.WhenFalse is null || !IsConditionalSelector(conditional.Condition))
            return false;

        conditionalCount++;
        return TryVisitDirectIfReturnBranch(conditional.WhenTrue, returnType, depth,
                   ref conditionalCount, ref returnCount) &&
               TryVisitDirectIfReturnBranch(conditional.WhenFalse, returnType, depth,
                   ref conditionalCount, ref returnCount);
    }

    private static bool TryVisitDirectIfReturnBranch(IOperation branch, ITypeSymbol returnType,
        int depth, ref int conditionalCount, ref int returnCount)
    {
        IOperation? statement = SingleIfBranchStatement(branch);
        if (statement is IReturnOperation { ReturnedValue: { } value })
        {
            if (!SymbolEqualityComparer.Default.Equals(value.Type, returnType)) return false;
            returnCount++;
            return true;
        }
        return statement is IConditionalOperation nested &&
            TryVisitDirectIfReturnTree(nested, returnType, depth + 1,
                ref conditionalCount, ref returnCount);
    }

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
