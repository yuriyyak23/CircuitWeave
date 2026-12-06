using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Shared, fail-closed predicates for scalar expression shapes admitted by the bounded frontend.</summary>
internal static class RoslynScalarOperationFacts
{
    internal sealed record TupleLocalCopyShape(ILocalSymbol Original, ILocalSymbol Copy,
        ITupleOperation Initializer, ITupleOperation Reassignment, IOperation ReassignmentValue,
        IFieldReferenceOperation ReturnedField);

    public static bool TryGetScalarTupleLocalCopy(IOperation? body, IMethodSymbol method,
        out TupleLocalCopyShape? shape)
    {
        shape = null;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation b } => b.Operations.ToArray(),
            IBlockOperation b => b.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 4 } ||
            statements[0] is not IVariableDeclarationGroupOperation { Declarations.Length: 1 } d0 ||
            d0.Declarations[0].Declarators.Length != 1 || d0.Declarations[0].Declarators[0] is not { Initializer.Value: ITupleOperation init } originalDecl ||
            statements[1] is not IVariableDeclarationGroupOperation { Declarations.Length: 1 } d1 ||
            d1.Declarations[0].Declarators.Length != 1 || d1.Declarations[0].Declarators[0] is not { Initializer.Value: ILocalReferenceOperation copySource } copyDecl ||
            statements[2] is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assign } || assign.IsRef ||
            assign.Target is not ILocalReferenceOperation assignTarget ||
            statements[3] is not IReturnOperation { ReturnedValue: IFieldReferenceOperation field } ||
            init.Elements.Length != 2 ||
            init.Type is not INamedTypeSymbol tupleType || !IsValueTuple2(tupleType) ||
            !IsSupportedTupleType(tupleType) ||
            !SymbolEqualityComparer.Default.Equals(originalDecl.Symbol.Type, tupleType) ||
            !SymbolEqualityComparer.Default.Equals(copyDecl.Symbol.Type, tupleType) ||
            !SymbolEqualityComparer.Default.Equals(copySource.Local, originalDecl.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(assignTarget.Local, originalDecl.Symbol) ||
            !TryGetTupleValue(assign.Value, out ITupleOperation? replacement) || replacement!.Elements.Length != 2 ||
            replacement.Type is not INamedTypeSymbol replacementType ||
            !IsValueTuple2(replacementType) ||
            field.Instance is not ILocalReferenceOperation fieldLocal ||
            !SymbolEqualityComparer.Default.Equals(fieldLocal.Local, copyDecl.Symbol) ||
            field.Field.ContainingType is not { } fieldContainer || !IsValueTuple2(fieldContainer) ||
            field.Field.Name is not ("Item1" or "Item2") ||
            fieldLocal.Local.RefKind != RefKind.None || originalDecl.Symbol.RefKind != RefKind.None || copyDecl.Symbol.RefKind != RefKind.None)
            return false;
        int returnedIndex = field.Field.Name == "Item1" ? 0 : 1;
        ITypeSymbol firstType = tupleType.TypeArguments[0];
        ITypeSymbol secondType = tupleType.TypeArguments[1];
        if (!SymbolEqualityComparer.Default.Equals(field.Field.Type, tupleType.TypeArguments[returnedIndex]) ||
            !SameTupleLanes(replacementType, tupleType) ||
            !SymbolEqualityComparer.Default.Equals(field.Type, tupleType.TypeArguments[returnedIndex]) ||
            !SymbolEqualityComparer.Default.Equals(method.ReturnType, tupleType.TypeArguments[returnedIndex]) ||
            !ParametersMatch(method.Parameters, firstType, secondType) ||
            !TupleElementMatches(init.Elements[0], firstType) ||
            !TupleElementMatches(init.Elements[1], secondType) ||
            !TupleElementMatches(replacement.Elements[0], firstType) ||
            !TupleElementMatches(replacement.Elements[1], secondType) ||
            !SymbolEqualityComparer.Default.Equals(assign.Value.Type, tupleType)) return false;
        shape = new(originalDecl.Symbol, copyDecl.Symbol, init, replacement, assign.Value, field);
        return true;

        static bool ParametersMatch(IReadOnlyList<IParameterSymbol> parameters, ITypeSymbol firstType,
            ITypeSymbol secondType)
        {
            if (parameters.Any(p => p.RefKind != RefKind.None)) return false;
            if (SymbolEqualityComparer.Default.Equals(firstType, secondType))
                return parameters.Count == 3 && parameters.All(p =>
                    SymbolEqualityComparer.Default.Equals(p.Type, firstType));
            return parameters.Count == 4 &&
                SymbolEqualityComparer.Default.Equals(parameters[0].Type, firstType) &&
                SymbolEqualityComparer.Default.Equals(parameters[1].Type, secondType) &&
                SymbolEqualityComparer.Default.Equals(parameters[2].Type, firstType) &&
                SymbolEqualityComparer.Default.Equals(parameters[3].Type, secondType);
        }

        static bool TupleElementMatches(IOperation operation, ITypeSymbol expectedType) =>
            operation is IParameterReferenceOperation parameter &&
            parameter.Parameter.RefKind == RefKind.None &&
            SymbolEqualityComparer.Default.Equals(parameter.Type, expectedType);

        static bool TryGetTupleValue(IOperation value, out ITupleOperation? tuple)
        {
            if (value is ITupleOperation direct) { tuple = direct; return true; }
            if (value is IConversionOperation { IsImplicit: true, IsChecked: false,
                    Conversion.IsUserDefined: false, Operand: ITupleOperation converted } conversion &&
                conversion.Type is INamedTypeSymbol target && IsValueTuple2(target) &&
                IsSupportedTupleType(target))
            { tuple = converted; return true; }
            tuple = null;
            return false;
        }

        static bool IsValueTuple2(INamedTypeSymbol type) =>
            type.OriginalDefinition.MetadataName == "ValueTuple`2" &&
            type.OriginalDefinition.ContainingNamespace.ToDisplayString() == "System";

        static bool IsSupportedTupleType(INamedTypeSymbol type) =>
            type.TypeArguments.Length == 2 &&
            type.TypeArguments[0].SpecialType == SpecialType.System_Byte &&
            type.TypeArguments[1].SpecialType is SpecialType.System_Byte or SpecialType.System_SByte;

        static bool SameTupleLanes(INamedTypeSymbol first, INamedTypeSymbol second) =>
            IsValueTuple2(first) && IsValueTuple2(second) &&
            SymbolEqualityComparer.Default.Equals(first.TypeArguments[0], second.TypeArguments[0]) &&
            SymbolEqualityComparer.Default.Equals(first.TypeArguments[1], second.TypeArguments[1]);
    }
    public const int MaxEarlyReturnGuards = 4;
    public const int MaxStaticForIterations = 16;

    public static bool TryGetEarlyReturnGuardSequence(IOperation? body, ITypeSymbol returnType,
        out IReadOnlyList<(IConditionalOperation Guard, IOperation ReturnValue)>? guards,
        out IOperation? fallthroughValue)
    {
        guards = null;
        fallthroughValue = null;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation block } => block.Operations.ToArray(),
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is null || statements.Length is < 2 or > MaxEarlyReturnGuards + 1 ||
            statements[^1] is not IReturnOperation { ReturnedValue: { } fallback } || !IsScalar(returnType))
            return false;
        var result = new List<(IConditionalOperation Guard, IOperation ReturnValue)>(statements.Length - 1);
        for (int i = 0; i < statements.Length - 1; i++)
        {
            if (statements[i] is not IConditionalOperation { WhenFalse: null } conditional ||
                conditional.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax ||
                !IsConditionalSelector(conditional.Condition) ||
                SingleIfBranchStatement(conditional.WhenTrue) is not
                    IReturnOperation { ReturnedValue: { } guarded } ||
                !SymbolEqualityComparer.Default.Equals(guarded.Type, returnType))
                return false;
            result.Add((conditional, guarded));
        }
        if (!SymbolEqualityComparer.Default.Equals(fallback.Type, returnType)) return false;
        guards = result;
        fallthroughValue = fallback;
        return true;
    }

    public static bool TryGetBoundedScalarForLoop(IOperation? body, ITypeSymbol returnType,
        out ILocalSymbol? accumulator, out IOperation? accumulatorInitializer,
        out IForLoopOperation? loop, out ILocalSymbol? induction,
        out IIncrementOrDecrementOperation? increment, out ISimpleAssignmentOperation? update,
        out int iterationCount)
    {
        accumulator = null;
        accumulatorInitializer = null;
        loop = null;
        induction = null;
        increment = null;
        update = null;
        iterationCount = 0;
        if (body is not IBlockOperation { Operations.Length: 3 } block ||
            block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
            declarations.Declarations[0].Declarators[0] is not { Initializer: { Value: { } initializer } } variable ||
            block.Operations[1] is not IForLoopOperation forLoop ||
            block.Operations[2] is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol, returned.Local) ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol.Type, returnType) ||
            !SymbolEqualityComparer.Default.Equals(initializer.Type, returnType) ||
            variable.Symbol.RefKind != RefKind.None || variable.Symbol.IsConst ||
            forLoop.LoopKind != LoopKind.For ||
            forLoop.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax
                { Condition: not null, Initializers.Count: 0, Incrementors.Count: 1 } ||
            forLoop.Condition is not IBinaryOperation condition ||
            condition.OperatorKind != BinaryOperatorKind.LessThan || condition.OperatorMethod is not null ||
            condition.LeftOperand is not ILocalReferenceOperation inductionReference ||
            !IsInt32(inductionReference.Local.Type) || !IsInt32(condition.RightOperand.Type) ||
            condition.RightOperand.ConstantValue is not { HasValue: true, Value: int bound } ||
            bound is < 0 or > MaxStaticForIterations || forLoop.ConditionLocals.Length != 0 ||
            forLoop.Locals.Length != 1 || forLoop.Before.Length != 1 ||
            forLoop.Before[0] is not IVariableDeclarationGroupOperation inductionDeclaration ||
            inductionDeclaration.Declarations.Length != 1 || inductionDeclaration.Declarations[0].Declarators.Length != 1 ||
            inductionDeclaration.Declarations[0].Declarators[0] is not
                { Initializer: { Value.ConstantValue: { HasValue: true, Value: int start } } } inductionVariable ||
            start != 0 || !SymbolEqualityComparer.Default.Equals(inductionVariable.Symbol, inductionReference.Local) ||
            !SymbolEqualityComparer.Default.Equals(forLoop.Locals[0], inductionVariable.Symbol) ||
            forLoop.AtLoopBottom.Length != 1 ||
            UnwrapIncrement(forLoop.AtLoopBottom[0]) is not { Kind: OperationKind.Increment, IsChecked: false,
                OperatorMethod: null, Target: ILocalReferenceOperation incrementTarget } incrementOperation ||
            !SymbolEqualityComparer.Default.Equals(incrementTarget.Local, inductionVariable.Symbol) ||
            UnwrapSingleLoopStatement(forLoop.Body) is not ISimpleAssignmentOperation assignment ||
            assignment.IsRef || assignment.Target is not ILocalReferenceOperation accumulatorTarget ||
            !SymbolEqualityComparer.Default.Equals(accumulatorTarget.Local, variable.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(accumulatorTarget.Type, variable.Symbol.Type) ||
            !SymbolEqualityComparer.Default.Equals(assignment.Value.Type, variable.Symbol.Type) ||
            !IsScalar(variable.Symbol.Type))
            return false;

        accumulator = variable.Symbol;
        accumulatorInitializer = initializer;
        loop = forLoop;
        induction = inductionVariable.Symbol;
        increment = incrementOperation;
        update = assignment;
        iterationCount = bound;
        return true;
    }

    public static bool TryGetBoundedScalarForLoopWithTwoRecurrences(IOperation? body, ITypeSymbol returnType,
        out ILocalSymbol? firstAccumulator, out IOperation? firstInitializer,
        out ILocalSymbol? secondAccumulator, out IOperation? secondInitializer,
        out IForLoopOperation? loop, out ILocalSymbol? induction,
        out IIncrementOrDecrementOperation? increment,
        out ISimpleAssignmentOperation? firstUpdate, out ISimpleAssignmentOperation? secondUpdate,
        out int iterationCount)
    {
        firstAccumulator = null;
        firstInitializer = null;
        secondAccumulator = null;
        secondInitializer = null;
        loop = null;
        induction = null;
        increment = null;
        firstUpdate = null;
        secondUpdate = null;
        iterationCount = 0;
        if (body is not IBlockOperation { Operations.Length: 3 } block ||
            block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 2 ||
            declarations.Declarations[0].Declarators[0] is not
                { Initializer: { Value: { } initializer0 } } firstVariable ||
            declarations.Declarations[0].Declarators[1] is not
                { Initializer: { Value: { } initializer1 } } secondVariable ||
            block.Operations[1] is not IForLoopOperation forLoop ||
            block.Operations[2] is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(firstVariable.Symbol, returned.Local) ||
            !SymbolEqualityComparer.Default.Equals(firstVariable.Symbol.Type, returnType) ||
            !SymbolEqualityComparer.Default.Equals(secondVariable.Symbol.Type, returnType) ||
            !SymbolEqualityComparer.Default.Equals(initializer0.Type, returnType) ||
            !SymbolEqualityComparer.Default.Equals(initializer1.Type, returnType) ||
            SymbolEqualityComparer.Default.Equals(firstVariable.Symbol, secondVariable.Symbol) ||
            firstVariable.Symbol.RefKind != RefKind.None || secondVariable.Symbol.RefKind != RefKind.None ||
            firstVariable.Symbol.IsConst || secondVariable.Symbol.IsConst ||
            !TryGetTwoLoopAssignments(forLoop.Body, firstVariable.Symbol, secondVariable.Symbol,
                out ISimpleAssignmentOperation? assignment0, out ISimpleAssignmentOperation? assignment1) ||
            forLoop.LoopKind != LoopKind.For ||
            forLoop.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax
                { Condition: not null, Initializers.Count: 0, Incrementors.Count: 1 } ||
            forLoop.Condition is not IBinaryOperation condition ||
            condition.OperatorKind != BinaryOperatorKind.LessThan || condition.OperatorMethod is not null ||
            condition.LeftOperand is not ILocalReferenceOperation inductionReference ||
            !IsInt32(inductionReference.Local.Type) || !IsInt32(condition.RightOperand.Type) ||
            condition.RightOperand.ConstantValue is not { HasValue: true, Value: int bound } ||
            bound is < 0 or > MaxStaticForIterations || forLoop.ConditionLocals.Length != 0 ||
            forLoop.Locals.Length != 1 || forLoop.Before.Length != 1 ||
            forLoop.Before[0] is not IVariableDeclarationGroupOperation inductionDeclaration ||
            inductionDeclaration.Declarations.Length != 1 || inductionDeclaration.Declarations[0].Declarators.Length != 1 ||
            inductionDeclaration.Declarations[0].Declarators[0] is not
                { Initializer: { Value.ConstantValue: { HasValue: true, Value: int start } } } inductionVariable ||
            start != 0 || !SymbolEqualityComparer.Default.Equals(inductionVariable.Symbol, inductionReference.Local) ||
            !SymbolEqualityComparer.Default.Equals(forLoop.Locals[0], inductionVariable.Symbol) ||
            forLoop.AtLoopBottom.Length != 1 ||
            UnwrapIncrement(forLoop.AtLoopBottom[0]) is not { Kind: OperationKind.Increment, IsChecked: false,
                OperatorMethod: null, Target: ILocalReferenceOperation incrementTarget } incrementOperation ||
            !SymbolEqualityComparer.Default.Equals(incrementTarget.Local, inductionVariable.Symbol) ||
            !IsScalar(returnType))
            return false;

        firstAccumulator = firstVariable.Symbol;
        firstInitializer = initializer0;
        secondAccumulator = secondVariable.Symbol;
        secondInitializer = initializer1;
        loop = forLoop;
        induction = inductionVariable.Symbol;
        increment = incrementOperation;
        firstUpdate = assignment0;
        secondUpdate = assignment1;
        iterationCount = bound;
        return true;
    }

    private static bool TryGetTwoLoopAssignments(IOperation body, ILocalSymbol first, ILocalSymbol second,
        out ISimpleAssignmentOperation? firstUpdate, out ISimpleAssignmentOperation? secondUpdate)
    {
        firstUpdate = null;
        secondUpdate = null;
        IOperation[]? statements = body switch
        {
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 2 } ||
            statements[0] is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation firstAssignment } ||
            statements[1] is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation secondAssignment } ||
            firstAssignment.IsRef || secondAssignment.IsRef ||
            firstAssignment.Target is not ILocalReferenceOperation firstTarget ||
            secondAssignment.Target is not ILocalReferenceOperation secondTarget ||
            !SymbolEqualityComparer.Default.Equals(firstTarget.Local, first) ||
            !SymbolEqualityComparer.Default.Equals(secondTarget.Local, second) ||
            !SymbolEqualityComparer.Default.Equals(firstTarget.Type, first.Type) ||
            !SymbolEqualityComparer.Default.Equals(secondTarget.Type, second.Type) ||
            !SymbolEqualityComparer.Default.Equals(firstAssignment.Value.Type, first.Type) ||
            !SymbolEqualityComparer.Default.Equals(secondAssignment.Value.Type, second.Type))
            return false;
        firstUpdate = firstAssignment;
        secondUpdate = secondAssignment;
        return true;
    }

    private static bool IsInt32(ITypeSymbol? type) => type?.SpecialType == SpecialType.System_Int32;

    private static IIncrementOrDecrementOperation? UnwrapIncrement(IOperation operation) => operation switch
    {
        IExpressionStatementOperation { Operation: IIncrementOrDecrementOperation increment } => increment,
        IIncrementOrDecrementOperation increment => increment,
        _ => null
    };

    private static IOperation? UnwrapSingleLoopStatement(IOperation operation) => operation switch
    {
        IBlockOperation { Operations.Length: 1 } block => block.Operations[0] switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        },
        IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
        ISimpleAssignmentOperation assignment => assignment,
        _ => null
    };

    public static bool TryGetAssignedLocalBranchMerge(IConditionalOperation conditional,
        out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? whenTrue,
        out IReadOnlyList<ISimpleAssignmentOperation>? whenFalse)
    {
        target = null;
        whenTrue = null;
        whenFalse = null;
        if (conditional.WhenFalse is null ||
            !TryGetBranchAssignments(conditional.WhenTrue, out ISimpleAssignmentOperation[] trueAssignments) ||
            !TryGetBranchAssignments(conditional.WhenFalse, out ISimpleAssignmentOperation[] falseAssignments))
            return false;

        ILocalSymbol? commonTarget = null;
        if (!ValidateBranch(trueAssignments, ref commonTarget) ||
            !ValidateBranch(falseAssignments, ref commonTarget) || commonTarget is null)
            return false;
        target = commonTarget;
        whenTrue = trueAssignments;
        whenFalse = falseAssignments;
        return true;
    }

    public static bool TryGetAssignedLocalConditionalUpdate(IConditionalOperation conditional,
        out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? assignments)
    {
        target = null;
        assignments = null;
        if (conditional.WhenFalse is not null ||
            !TryGetBranchAssignments(conditional.WhenTrue,
                out ISimpleAssignmentOperation[] candidates))
            return false;

        ILocalSymbol? commonTarget = null;
        if (!ValidateBranch(candidates, ref commonTarget) || commonTarget is null)
            return false;
        target = commonTarget;
        assignments = candidates;
        return true;
    }

    public static bool ReferencesLocal(IOperation operation, ILocalSymbol local)
    {
        if (operation is ILocalReferenceOperation reference &&
            SymbolEqualityComparer.Default.Equals(reference.Local, local))
            return true;
        foreach (IOperation child in operation.ChildOperations)
            if (ReferencesLocal(child, local)) return true;
        return false;
    }

    public const int MaxAssignedLocalBranchStatements = 4;

    private static bool TryGetBranchAssignments(IOperation branch,
        out ISimpleAssignmentOperation[] assignments)
    {
        assignments = [];
        IOperation[] statements = branch is IBlockOperation block
            ? block.Operations.ToArray()
            : [branch];
        if (statements.Length is < 1 or > MaxAssignedLocalBranchStatements) return false;
        var result = new ISimpleAssignmentOperation[statements.Length];
        for (int i = 0; i < statements.Length; i++)
        {
            if (UnwrapAssignmentStatement(statements[i]) is not ISimpleAssignmentOperation assignment)
                return false;
            result[i] = assignment;
        }
        assignments = result;
        return true;
    }

    private static bool ValidateBranch(IReadOnlyList<ISimpleAssignmentOperation> assignments,
        ref ILocalSymbol? commonTarget)
    {
        foreach (ISimpleAssignmentOperation assignment in assignments)
        {
            if (assignment.Target is not ILocalReferenceOperation localTarget || assignment.IsRef ||
                localTarget.Local.RefKind != RefKind.None || localTarget.Local.IsConst ||
                !IsScalar(localTarget.Type) || !IsScalar(assignment.Value.Type) ||
                !SymbolEqualityComparer.Default.Equals(localTarget.Type, assignment.Value.Type))
                return false;
            if (commonTarget is null) commonTarget = localTarget.Local;
            else if (!SymbolEqualityComparer.Default.Equals(commonTarget, localTarget.Local)) return false;
        }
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
                Type.SpecialType: SpecialType.System_Boolean
            } root && IsPureBooleanValue(root, 0);

        static bool IsPureBooleanValue(IOperation value, int depth)
        {
            const int MaxDepth = 64;
            if (depth > MaxDepth) return false;
            while (value is IParenthesizedOperation parenthesized)
                value = parenthesized.Operand;
            if (value.Type?.SpecialType != SpecialType.System_Boolean) return false;
            return value switch
            {
                IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
                ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
                ILiteralOperation { ConstantValue.HasValue: true } => true,
                IFieldReferenceOperation { Field.IsConst: true, Field.HasConstantValue: true,
                    Instance: null } => true,
                IConversionOperation { OperatorMethod: null, IsChecked: false,
                    Conversion.IsUserDefined: false, Conversion.IsIdentity: true,
                    Operand: { } operand } => IsPureBooleanValue(operand, depth + 1),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                    IsChecked: false, Operand: { } operand } => IsPureBooleanValue(operand, depth + 1),
                IBinaryOperation { OperatorMethod: null, IsChecked: false,
                    OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr or
                        BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                    LeftOperand: { } left, RightOperand: { } right } =>
                    IsPureBooleanValue(left, depth + 1) && IsPureBooleanValue(right, depth + 1),
                IBinaryOperation { OperatorMethod: null, IsChecked: false,
                    OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or
                        BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or
                        BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual,
                    LeftOperand: { } left, RightOperand: { } right } comparison =>
                    comparison.Type?.SpecialType == SpecialType.System_Boolean &&
                    SymbolEqualityComparer.Default.Equals(left.Type, right.Type) &&
                    IsPureScalarLeaf(left) && IsPureScalarLeaf(right),
                _ => false
            };
        }

        static bool IsPureScalarLeaf(IOperation value)
        {
            while (value is IParenthesizedOperation parenthesized)
                value = parenthesized.Operand;
            if (!IsScalar(value.Type)) return false;
            return value switch
            {
                IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
                ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
                ILiteralOperation { ConstantValue.HasValue: true } => true,
                IFieldReferenceOperation { Field.IsConst: true, Field.HasConstantValue: true,
                    Instance: null } => true,
                _ => false
            };
        }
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
