using System.Numerics;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Shared, fail-closed predicates for scalar expression shapes admitted by the bounded frontend.</summary>
internal static class RoslynScalarOperationFacts
{
    internal sealed record TupleLocalUpdate(ILocalSymbol Target, ITupleOperation? Replacement, IOperation AssignmentValue);
    internal sealed record TupleLocalCopyShape(ILocalSymbol Original, ILocalSymbol Copy,
        ITupleOperation Initializer, ImmutableArray<TupleLocalUpdate> Updates,
        IFieldReferenceOperation ReturnedField);

    internal sealed record GuardedWordDivisionShape(
        IVariableDeclaratorOperation DividendDeclaration,
        IVariableDeclaratorOperation DivisorDeclaration,
        IConditionalOperation DivideByZeroGuard,
        IReturnOperation DivideByZeroReturn,
        IConditionalOperation OverflowGuard,
        IReturnOperation OverflowReturn,
        IVariableDeclaratorOperation QuotientDeclaration,
        IBinaryOperation Division,
        IReturnOperation FinalReturn);

    internal sealed record GuardedSignedInt32DivisionShape(
        IConditionalOperation DivideByZeroGuard, IReturnOperation DivideByZeroReturn,
        IConditionalOperation OverflowGuard, IReturnOperation OverflowReturn,
        IBinaryOperation Division, IReturnOperation FinalReturn);

    internal sealed record GuardedUnsignedWordDivisionShape(
        IVariableDeclaratorOperation DividendDeclaration,
        IVariableDeclaratorOperation DivisorDeclaration,
        IConditionalOperation DivideByZeroGuard,
        IReturnOperation DivideByZeroReturn,
        IVariableDeclaratorOperation QuotientDeclaration,
        IBinaryOperation Division,
        IReturnOperation FinalReturn);

    internal sealed record GuardedWordRemainderShape(
        IVariableDeclaratorOperation DividendDeclaration,
        IVariableDeclaratorOperation DivisorDeclaration,
        IConditionalOperation RemainderByZeroGuard,
        IReturnOperation RemainderByZeroReturn,
        IConditionalOperation OverflowGuard,
        IReturnOperation OverflowReturn,
        IVariableDeclaratorOperation RemainderDeclaration,
        IBinaryOperation Remainder,
        IReturnOperation FinalReturn);

    internal sealed record GuardedUnsignedWordRemainderShape(
        IVariableDeclaratorOperation DividendDeclaration,
        IVariableDeclaratorOperation DivisorDeclaration,
        IConditionalOperation RemainderByZeroGuard,
        IReturnOperation RemainderByZeroReturn,
        IVariableDeclaratorOperation RemainderDeclaration,
        IBinaryOperation Remainder,
        IReturnOperation FinalReturn);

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
        if (statements is not { Length: >= 4 and <= 19 } ||
            statements[0] is not IVariableDeclarationGroupOperation { Declarations.Length: 1 } d0 ||
            d0.Declarations[0].Declarators.Length != 1 || d0.Declarations[0].Declarators[0] is not { Initializer.Value: ITupleOperation init } originalDecl ||
            statements[1] is not IVariableDeclarationGroupOperation { Declarations.Length: 1 } d1 ||
            d1.Declarations[0].Declarators.Length != 1 || d1.Declarations[0].Declarators[0] is not { Initializer.Value: ILocalReferenceOperation copySource } copyDecl ||
            statements[^1] is not IReturnOperation { ReturnedValue: IFieldReferenceOperation field } ||
            init.Elements.Length != 2 ||
            init.Type is not INamedTypeSymbol tupleType || !IsValueTuple2(tupleType) ||
            !SymbolEqualityComparer.Default.Equals(tupleType.OriginalDefinition,
                method.ReturnType.ContainingAssembly?.GetTypeByMetadataName("System.ValueTuple`2")) ||
            !IsSupportedTupleType(tupleType) ||
            !SymbolEqualityComparer.Default.Equals(originalDecl.Symbol.Type, tupleType) ||
            !SymbolEqualityComparer.Default.Equals(copyDecl.Symbol.Type, tupleType) ||
            !SymbolEqualityComparer.Default.Equals(copySource.Local, originalDecl.Symbol) ||
            field.Instance is not ILocalReferenceOperation fieldLocal ||
            !(SymbolEqualityComparer.Default.Equals(fieldLocal.Local, originalDecl.Symbol) ||
              SymbolEqualityComparer.Default.Equals(fieldLocal.Local, copyDecl.Symbol)) ||
            field.Field.ContainingType is not { } fieldContainer || !IsValueTuple2(fieldContainer) ||
            field.Field.Name is not ("Item1" or "Item2") ||
            fieldLocal.Local.RefKind != RefKind.None || originalDecl.Symbol.RefKind != RefKind.None || copyDecl.Symbol.RefKind != RefKind.None)
            return false;
        int returnedIndex = field.Field.Name == "Item1" ? 0 : 1;
        ITypeSymbol firstType = tupleType.TypeArguments[0];
        ITypeSymbol secondType = tupleType.TypeArguments[1];
        if (!SymbolEqualityComparer.Default.Equals(field.Field.Type, tupleType.TypeArguments[returnedIndex]) ||
            !SymbolEqualityComparer.Default.Equals(field.Type, tupleType.TypeArguments[returnedIndex]) ||
            !SymbolEqualityComparer.Default.Equals(method.ReturnType, tupleType.TypeArguments[returnedIndex]) ||
            !ParametersMatch(method.Parameters, firstType, secondType) ||
            !TupleElementMatches(init.Elements[0], firstType) ||
            !TupleElementMatches(init.Elements[1], secondType)) return false;
        var updates = ImmutableArray.CreateBuilder<TupleLocalUpdate>(statements.Length - 3);
        for (int i = 2; i < statements.Length - 1; i++)
        {
            if (statements[i] is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assign } ||
                assign.IsRef || assign.Target is not ILocalReferenceOperation assignTarget ||
                !IsOwnedTupleLocal(assignTarget) || !SymbolEqualityComparer.Default.Equals(assign.Value.Type, tupleType))
                return false;
            if (assign.Value is ILocalReferenceOperation source && IsOwnedTupleLocal(source))
            {
                updates.Add(new(assignTarget.Local, null, source));
                continue;
            }
            if (!TryGetTupleValue(assign.Value, out var replacement) || replacement!.Elements.Length != 2 ||
                replacement.Type is not INamedTypeSymbol replacementType || !SameTupleLanes(replacementType, tupleType) ||
                !ReplacementElementMatches(replacement.Elements[0], firstType) ||
                !ReplacementElementMatches(replacement.Elements[1], secondType)) return false;
            updates.Add(new(assignTarget.Local, replacement, assign.Value));
        }
        shape = new(originalDecl.Symbol, copyDecl.Symbol, init, updates.MoveToImmutable(), field);
        return true;

        bool IsOwnedTupleLocal(ILocalReferenceOperation local) =>
            local.Local.RefKind == RefKind.None &&
            (SymbolEqualityComparer.Default.Equals(local.Local, originalDecl.Symbol) ||
             SymbolEqualityComparer.Default.Equals(local.Local, copyDecl.Symbol));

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

        bool ReplacementElementMatches(IOperation operation, ITypeSymbol expectedType)
        {
            if (TupleElementMatches(operation, expectedType)) return true;
            return operation is IFieldReferenceOperation
                { Field.IsStatic: false, Instance: ILocalReferenceOperation local } field &&
                IsOwnedTupleLocal(local) &&
                SymbolEqualityComparer.Default.Equals(field.Field.ContainingType, tupleType) &&
                field.Field.Name is "Item1" or "Item2" &&
                SymbolEqualityComparer.Default.Equals(field.Field.Type, expectedType) &&
                SymbolEqualityComparer.Default.Equals(field.Type, expectedType);
        }

        static bool TryGetTupleValue(IOperation value, out ITupleOperation? tuple)
        {
            if (value is ITupleOperation direct) { tuple = direct; return true; }
            if (value is IConversionOperation { IsImplicit: true, IsChecked: false, OperatorMethod: null,
                    Conversion: { Exists: true, IsUserDefined: false }, Operand: ITupleOperation converted } conversion &&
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
            IsSupportedTupleLane(type.TypeArguments[0]) &&
            IsSupportedTupleLane(type.TypeArguments[1]);

        static bool IsSupportedTupleLane(ITypeSymbol type) =>
            type.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte or
                SpecialType.System_UInt16 or SpecialType.System_Int16 or SpecialType.System_Char or
                SpecialType.System_UInt32 or SpecialType.System_Int32 or
                SpecialType.System_UInt64 or SpecialType.System_Int64 or SpecialType.System_Boolean;

        static bool SameTupleLanes(INamedTypeSymbol first, INamedTypeSymbol second) =>
            IsValueTuple2(first) && IsValueTuple2(second) &&
            SymbolEqualityComparer.Default.Equals(first.TypeArguments[0], second.TypeArguments[0]) &&
            SymbolEqualityComparer.Default.Equals(first.TypeArguments[1], second.TypeArguments[1]);
    }
    public const int MaxEarlyReturnGuards = 4;
    public const int MaxStaticForIterations = 16;

    /// <summary>
    /// Recognizes the complete guarded signed-word division profile. This is
    /// operation-shape based and intentionally does not bind to a method name.
    /// The only Divide operation admitted by the caller is the returned exact
    /// operation node; the guard returns remain part of the source behavior.
    /// </summary>
    public static bool TryGetGuardedWordDivision(IOperation? body, IMethodSymbol method,
        out GuardedWordDivisionShape? shape)
    {
        shape = null;
        if (method.ReturnType.SpecialType != SpecialType.System_UInt64 || method.Parameters.Length != 2 ||
            method.Parameters.Any(parameter => parameter.Type.SpecialType != SpecialType.System_UInt64))
            return false;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation block } => block.Operations.ToArray(),
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 6 } ||
            statements[0] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var dividendDeclaration] } ||
            dividendDeclaration.Declarators.Length != 1 ||
            dividendDeclaration.Declarators[0] is not
                { Initializer.Value: { } dividendInitializer } dividendVariable ||
            dividendVariable.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            !TryLowSigned32Parameter(dividendInitializer, method.Parameters[0]) ||
            statements[1] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var divisorDeclaration] } ||
            divisorDeclaration.Declarators.Length != 1 ||
            divisorDeclaration.Declarators[0] is not
                { Initializer.Value: { } divisorInitializer } divisorVariable ||
            divisorVariable.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            !TryLowSigned32Parameter(divisorInitializer, method.Parameters[1]) ||
            statements[2] is not IConditionalOperation
                { WhenFalse: null, Syntax: Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax } zeroGuard ||
            SingleIfBranchStatement(zeroGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } zeroReturn ||
            !IsLocalConstantEquality(zeroGuard.Condition, divisorVariable.Symbol, 0) ||
            !IsUnsigned64Constant(zeroReturn.ReturnedValue, ulong.MaxValue) ||
            statements[3] is not IConditionalOperation
                { WhenFalse: null, Syntax: Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax } overflowGuard ||
            SingleIfBranchStatement(overflowGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } overflowReturn ||
            !IsIntMinDivisorMinusOneCondition(overflowGuard.Condition, dividendVariable.Symbol,
                divisorVariable.Symbol) ||
            !IsSignExtendedMinimumWordReturn(overflowReturn.ReturnedValue) ||
            statements[4] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var quotientDeclaration] } ||
            quotientDeclaration.Declarators.Length != 1 ||
            quotientDeclaration.Declarators[0] is not
                { Initializer.Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32,
                    LeftOperand: ILocalReferenceOperation left,
                    RightOperand: ILocalReferenceOperation right } division } quotientVariable ||
            quotientVariable.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            !SymbolEqualityComparer.Default.Equals(left.Local, dividendVariable.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(right.Local, divisorVariable.Symbol) ||
            statements[5] is not IReturnOperation
                { ReturnedValue: { Type.SpecialType: SpecialType.System_UInt64 } finalValue } finalReturn ||
            !IsSignExtendedInt32Return(finalValue, quotientVariable.Symbol))
            return false;

        shape = new(dividendVariable, divisorVariable, zeroGuard, zeroReturn, overflowGuard,
            overflowReturn, quotientVariable, division, finalReturn);
        return true;
    }

    public static bool TryGetGuardedSignedInt32Division(IOperation? body, IMethodSymbol method,
        out GuardedSignedInt32DivisionShape? shape)
    {
        shape = null;
        if (method.ReturnType.SpecialType != SpecialType.System_Int32 || method.Parameters.Length != 2 ||
            method.Parameters.Any(parameter => parameter.Type.SpecialType != SpecialType.System_Int32)) return false;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation block } => block.Operations.ToArray(),
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 3 } ||
            statements[0] is not IConditionalOperation { WhenFalse: null, Syntax: IfStatementSyntax } zeroGuard ||
            SingleIfBranchStatement(zeroGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_Int32 } zeroReturn ||
            !IsParameterConstantEquality(zeroGuard.Condition, method.Parameters[1], 0) ||
            zeroReturn.ReturnedValue?.ConstantValue is not { HasValue: true, Value: int zeroFallback } ||
            statements[1] is not IConditionalOperation { WhenFalse: null, Syntax: IfStatementSyntax } overflowGuard ||
            SingleIfBranchStatement(overflowGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_Int32 } overflowReturn ||
            !IsParameterIntMinDivisorMinusOneCondition(overflowGuard.Condition, method.Parameters[0], method.Parameters[1]) ||
            overflowReturn.ReturnedValue?.ConstantValue is not { HasValue: true, Value: int overflowFallback } ||
            statements[2] is not IReturnOperation { ReturnedValue: IBinaryOperation
                { OperatorKind: BinaryOperatorKind.Divide, OperatorMethod: null, IsChecked: false, IsLifted: false,
                  Type.SpecialType: SpecialType.System_Int32,
                  LeftOperand: IParameterReferenceOperation left, RightOperand: IParameterReferenceOperation right } division } finalReturn ||
            !SymbolEqualityComparer.Default.Equals(left.Parameter, method.Parameters[0]) ||
            !SymbolEqualityComparer.Default.Equals(right.Parameter, method.Parameters[1])) return false;
        shape = new(zeroGuard, zeroReturn, overflowGuard, overflowReturn, division, finalReturn);
        return true;
    }

    private static bool IsParameterConstantEquality(IOperation operation, IParameterSymbol parameter, int constant) =>
        operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals, OperatorMethod: null,
            IsChecked: false, IsLifted: false, Type.SpecialType: SpecialType.System_Boolean,
            LeftOperand: IParameterReferenceOperation reference, RightOperand: { } right } &&
        SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter) &&
        right.ConstantValue is { HasValue: true, Value: int value } && value == constant;

    private static bool IsParameterIntMinDivisorMinusOneCondition(IOperation operation,
        IParameterSymbol dividend, IParameterSymbol divisor) =>
        operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd, OperatorMethod: null,
            IsChecked: false, IsLifted: false, Type.SpecialType: SpecialType.System_Boolean,
            LeftOperand: { } left, RightOperand: { } right } &&
        IsParameterConstantEquality(left, dividend, int.MinValue) &&
        IsParameterConstantEquality(right, divisor, -1);

    /// <summary>Recognizes only the complete guarded unsigned-word quotient source shape.</summary>
    public static bool TryGetGuardedUnsignedWordDivision(IOperation? body, IMethodSymbol method,
        out GuardedUnsignedWordDivisionShape? shape)
    {
        shape = null;
        if (method.ReturnType.SpecialType != SpecialType.System_UInt64 || method.Parameters.Length != 2 ||
            method.Parameters.Any(parameter => parameter.Type.SpecialType != SpecialType.System_UInt64))
            return false;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation block } => block.Operations.ToArray(),
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 5 } ||
            statements[0] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var dividendDeclaration] } ||
            dividendDeclaration.Declarators.Length != 1 ||
            dividendDeclaration.Declarators[0] is not
                { Initializer.Value: { } dividendInitializer } dividendVariable ||
            dividendVariable.Symbol.Type.SpecialType != SpecialType.System_UInt32 ||
            !TryLowUnsigned32Parameter(dividendInitializer, method.Parameters[0]) ||
            statements[1] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var divisorDeclaration] } ||
            divisorDeclaration.Declarators.Length != 1 ||
            divisorDeclaration.Declarators[0] is not
                { Initializer.Value: { } divisorInitializer } divisorVariable ||
            divisorVariable.Symbol.Type.SpecialType != SpecialType.System_UInt32 ||
            !TryLowUnsigned32Parameter(divisorInitializer, method.Parameters[1]) ||
            statements[2] is not IConditionalOperation
                { WhenFalse: null, Syntax: IfStatementSyntax } zeroGuard ||
            SingleIfBranchStatement(zeroGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } zeroReturn ||
            !IsUnsignedLocalConstantEquality(zeroGuard.Condition, divisorVariable.Symbol, 0) ||
            !IsUnsigned64Constant(zeroReturn.ReturnedValue, ulong.MaxValue) ||
            statements[3] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var quotientDeclaration] } ||
            quotientDeclaration.Declarators.Length != 1 ||
            quotientDeclaration.Declarators[0] is not
                { Initializer.Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    Type.SpecialType: SpecialType.System_UInt32,
                    LeftOperand: ILocalReferenceOperation left,
                    RightOperand: ILocalReferenceOperation right } division } quotientVariable ||
            quotientVariable.Symbol.Type.SpecialType != SpecialType.System_UInt32 ||
            !SymbolEqualityComparer.Default.Equals(left.Local, dividendVariable.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(right.Local, divisorVariable.Symbol) ||
            statements[4] is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } finalReturn ||
            !IsSignExtendedLocalWordReturn(finalReturn.ReturnedValue, quotientVariable.Symbol))
            return false;

        shape = new(dividendVariable, divisorVariable, zeroGuard, zeroReturn, quotientVariable,
            division, finalReturn);
        return true;
    }

    /// <summary>
    /// Recognizes the complete guarded signed-word remainder profile. Admission
    /// is based on the typed source body and not a method name; the remainder
    /// operator is the only one admitted by the caller.
    /// </summary>
    public static bool TryGetGuardedWordRemainder(IOperation? body, IMethodSymbol method,
        out GuardedWordRemainderShape? shape)
    {
        shape = null;
        if (method.ReturnType.SpecialType != SpecialType.System_UInt64 || method.Parameters.Length != 2 ||
            method.Parameters.Any(parameter => parameter.Type.SpecialType != SpecialType.System_UInt64))
            return false;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation block } => block.Operations.ToArray(),
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 6 } ||
            statements[0] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var dividendDeclaration] } ||
            dividendDeclaration.Declarators.Length != 1 ||
            dividendDeclaration.Declarators[0] is not
                { Initializer.Value: { } dividendInitializer } dividendVariable ||
            dividendVariable.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            !TryLowSigned32Parameter(dividendInitializer, method.Parameters[0]) ||
            statements[1] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var divisorDeclaration] } ||
            divisorDeclaration.Declarators.Length != 1 ||
            divisorDeclaration.Declarators[0] is not
                { Initializer.Value: { } divisorInitializer } divisorVariable ||
            divisorVariable.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            !TryLowSigned32Parameter(divisorInitializer, method.Parameters[1]) ||
            statements[2] is not IConditionalOperation
                { WhenFalse: null, Syntax: Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax } zeroGuard ||
            SingleIfBranchStatement(zeroGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } zeroReturn ||
            !IsLocalConstantEquality(zeroGuard.Condition, divisorVariable.Symbol, 0) ||
            !IsSignExtendedInt32LocalWordReturn(zeroReturn.ReturnedValue, dividendVariable.Symbol) ||
            statements[3] is not IConditionalOperation
                { WhenFalse: null, Syntax: Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax } overflowGuard ||
            SingleIfBranchStatement(overflowGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } overflowReturn ||
            !IsIntMinDivisorMinusOneCondition(overflowGuard.Condition, dividendVariable.Symbol,
                divisorVariable.Symbol) ||
            !IsUnsigned64Constant(overflowReturn.ReturnedValue, 0) ||
            statements[4] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var remainderDeclaration] } ||
            remainderDeclaration.Declarators.Length != 1 ||
            remainderDeclaration.Declarators[0] is not
                { Initializer.Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Remainder,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32,
                    LeftOperand: ILocalReferenceOperation left,
                    RightOperand: ILocalReferenceOperation right } remainder } remainderVariable ||
            remainderVariable.Symbol.Type.SpecialType != SpecialType.System_Int32 ||
            !SymbolEqualityComparer.Default.Equals(left.Local, dividendVariable.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(right.Local, divisorVariable.Symbol) ||
            statements[5] is not IReturnOperation
                { ReturnedValue: { Type.SpecialType: SpecialType.System_UInt64 } finalValue } finalReturn ||
            !IsSignExtendedInt32Return(finalValue, remainderVariable.Symbol))
            return false;

        shape = new(dividendVariable, divisorVariable, zeroGuard, zeroReturn, overflowGuard,
            overflowReturn, remainderVariable, remainder, finalReturn);
        return true;
    }

    /// <summary>Recognizes only the full guarded unsigned-word remainder body.</summary>
    public static bool TryGetGuardedUnsignedWordRemainder(IOperation? body, IMethodSymbol method,
        out GuardedUnsignedWordRemainderShape? shape)
    {
        shape = null;
        if (method.ReturnType.SpecialType != SpecialType.System_UInt64 || method.Parameters.Length != 2 ||
            method.Parameters.Any(parameter => parameter.Type.SpecialType != SpecialType.System_UInt64))
            return false;
        IOperation[]? statements = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation block } => block.Operations.ToArray(),
            IBlockOperation block => block.Operations.ToArray(),
            _ => null
        };
        if (statements is not { Length: 5 } ||
            statements[0] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var dividendDeclaration] } ||
            dividendDeclaration.Declarators.Length != 1 ||
            dividendDeclaration.Declarators[0] is not
                { Initializer.Value: { } dividendInitializer } dividendVariable ||
            dividendVariable.Symbol.Type.SpecialType != SpecialType.System_UInt32 ||
            !TryLowUnsigned32Parameter(dividendInitializer, method.Parameters[0]) ||
            statements[1] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var divisorDeclaration] } ||
            divisorDeclaration.Declarators.Length != 1 ||
            divisorDeclaration.Declarators[0] is not
                { Initializer.Value: { } divisorInitializer } divisorVariable ||
            divisorVariable.Symbol.Type.SpecialType != SpecialType.System_UInt32 ||
            !TryLowUnsigned32Parameter(divisorInitializer, method.Parameters[1]) ||
            statements[2] is not IConditionalOperation
                { WhenFalse: null, Syntax: Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax } zeroGuard ||
            SingleIfBranchStatement(zeroGuard.WhenTrue) is not IReturnOperation
                { ReturnedValue.Type.SpecialType: SpecialType.System_UInt64 } zeroReturn ||
            !IsUnsignedLocalConstantEquality(zeroGuard.Condition, divisorVariable.Symbol, 0) ||
            !IsSignExtendedLocalWordReturn(zeroReturn.ReturnedValue, dividendVariable.Symbol) ||
            statements[3] is not IVariableDeclarationGroupOperation
                { Declarations.Length: 1, Declarations: [var remainderDeclaration] } ||
            remainderDeclaration.Declarators.Length != 1 ||
            remainderDeclaration.Declarators[0] is not
                { Initializer.Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Remainder,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    Type.SpecialType: SpecialType.System_UInt32,
                    LeftOperand: ILocalReferenceOperation left,
                    RightOperand: ILocalReferenceOperation right } remainder } remainderVariable ||
            remainderVariable.Symbol.Type.SpecialType != SpecialType.System_UInt32 ||
            !SymbolEqualityComparer.Default.Equals(left.Local, dividendVariable.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(right.Local, divisorVariable.Symbol) ||
            statements[4] is not IReturnOperation
                { ReturnedValue: { Type.SpecialType: SpecialType.System_UInt64 } } finalReturn ||
            !IsSignExtendedLocalWordReturn(finalReturn.ReturnedValue, remainderVariable.Symbol))
            return false;

        shape = new(dividendVariable, divisorVariable, zeroGuard, zeroReturn,
            remainderVariable, remainder, finalReturn);
        return true;
    }

    private static bool TryLowUnsigned32Parameter(IOperation operation, IParameterSymbol parameter) =>
        operation is IConversionOperation
        {
            Type.SpecialType: SpecialType.System_UInt32, OperatorMethod: null, IsChecked: false,
            Operand: IParameterReferenceOperation reference
        } && SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter);

    private static bool IsUnsignedLocalConstantEquality(IOperation operation, ILocalSymbol local, uint constant) =>
        operation is IBinaryOperation
        {
            OperatorKind: BinaryOperatorKind.Equals, OperatorMethod: null, IsChecked: false,
            IsLifted: false, Type.SpecialType: SpecialType.System_Boolean,
            LeftOperand: ILocalReferenceOperation reference, RightOperand: { } right
        } && SymbolEqualityComparer.Default.Equals(reference.Local, local) &&
        right.ConstantValue is { HasValue: true, Value: uint value } && value == constant;

    private static bool IsSignExtendedLocalWordReturn(IOperation? operation, ILocalSymbol quotient) =>
        operation is IInvocationOperation
        {
            TargetMethod: { IsStatic: true, IsGenericMethod: false,
                ReturnType.SpecialType: SpecialType.System_UInt64, Parameters.Length: 1 } target,
            Arguments.Length: 1
        } invocation && target.Parameters[0].Type.SpecialType == SpecialType.System_UInt32 &&
        operation.Type?.SpecialType == SpecialType.System_UInt64 &&
        invocation.Arguments[0].Value is ILocalReferenceOperation reference &&
        SymbolEqualityComparer.Default.Equals(reference.Local, quotient) &&
        HasExactSignExtensionBody(target);

    private static bool IsSignExtendedInt32LocalWordReturn(IOperation? operation, ILocalSymbol value) =>
        operation is IInvocationOperation
        {
            TargetMethod: { IsStatic: true, IsGenericMethod: false,
                ReturnType.SpecialType: SpecialType.System_UInt64, Parameters.Length: 1 } target,
            Arguments.Length: 1
        } invocation && target.Parameters[0].Type.SpecialType == SpecialType.System_UInt32 &&
        operation.Type?.SpecialType == SpecialType.System_UInt64 &&
            invocation.Arguments[0].Value is IConversionOperation
        {
            Type.SpecialType: SpecialType.System_UInt32, OperatorMethod: null, IsChecked: false,
            Operand: ILocalReferenceOperation reference
        } && reference.Type?.SpecialType == SpecialType.System_Int32 &&
        SymbolEqualityComparer.Default.Equals(reference.Local, value) &&
        HasExactSignExtensionBody(target);

    private static bool TryLowSigned32Parameter(IOperation operation, IParameterSymbol parameter) =>
        operation is IConversionOperation
        {
            Type.SpecialType: SpecialType.System_Int32, OperatorMethod: null, IsChecked: false,
            Operand: IConversionOperation
            {
                Type.SpecialType: SpecialType.System_UInt32, OperatorMethod: null, IsChecked: false,
                Operand: IParameterReferenceOperation reference
            }
        } && SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter);

    private static bool IsLocalConstantEquality(IOperation operation, ILocalSymbol local, int constant) =>
        operation is IBinaryOperation
        {
            OperatorKind: BinaryOperatorKind.Equals, OperatorMethod: null, IsChecked: false,
            IsLifted: false, Type.SpecialType: SpecialType.System_Boolean,
            LeftOperand: ILocalReferenceOperation reference, RightOperand: { } right
        } && SymbolEqualityComparer.Default.Equals(reference.Local, local) &&
        right.ConstantValue is { HasValue: true, Value: int value } && value == constant;

    private static bool IsIntMinDivisorMinusOneCondition(IOperation operation,
        ILocalSymbol dividend, ILocalSymbol divisor) =>
        operation is IBinaryOperation
        {
            OperatorKind: BinaryOperatorKind.ConditionalAnd, OperatorMethod: null, IsChecked: false,
            IsLifted: false, Type.SpecialType: SpecialType.System_Boolean,
            LeftOperand: { } left, RightOperand: { } right
        } && IsLocalConstantEquality(left, dividend, int.MinValue) &&
        IsLocalConstantEquality(right, divisor, -1);

    private static bool IsUnsigned64Constant(IOperation? operation, ulong expected) =>
        operation?.Type?.SpecialType == SpecialType.System_UInt64 &&
        operation.ConstantValue is { HasValue: true, Value: ulong value } && value == expected;

    private static bool IsSignExtendedMinimumWordReturn(IOperation? operation) =>
        operation is IInvocationOperation
        {
            TargetMethod: { IsStatic: true, IsGenericMethod: false,
                ReturnType.SpecialType: SpecialType.System_UInt64, Parameters.Length: 1 } target,
            Arguments.Length: 1
        } invocation && target.Parameters[0].Type.SpecialType == SpecialType.System_UInt32 &&
        operation.Type?.SpecialType == SpecialType.System_UInt64 &&
        invocation.Arguments[0].Value.ConstantValue is { HasValue: true, Value: uint value } &&
        value == 0x8000_0000u && HasExactSignExtensionBody(target);

    private static bool HasExactSignExtensionBody(IMethodSymbol method)
    {
        if (method.DeclaringSyntaxReferences.Length != 1 ||
            method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax declaration ||
            declaration.ParameterList.Parameters.Count != 1 ||
            method.Parameters.Length != 1 ||
            method.Parameters[0].Type.SpecialType != SpecialType.System_UInt32 ||
            method.ReturnType.SpecialType != SpecialType.System_UInt64 ||
            method.IsGenericMethod || !method.IsStatic)
            return false;

        ExpressionSyntax? expression = declaration.ExpressionBody?.Expression ??
            (declaration.Body?.Statements is [ReturnStatementSyntax { Expression: { } returned }]
                ? returned : null);
        string parameterName = method.Parameters[0].Name;
        // The primitive signature fixes every cast as a built-in conversion;
        // this exact syntax proves unchecked u32 -> i32 -> i64 -> u64 extension.
        return expression is not null &&
            expression.WithoutTrivia().ToString() ==
            $"unchecked((ulong)(long)(int){parameterName})";
    }

    private static bool IsSignExtendedInt32Return(IOperation operation, ILocalSymbol quotient) =>
        operation is IConversionOperation
        {
            Type.SpecialType: SpecialType.System_UInt64, OperatorMethod: null, IsChecked: false,
            Operand: IConversionOperation
            {
                Type.SpecialType: SpecialType.System_Int64, OperatorMethod: null, IsChecked: false,
                Operand: ILocalReferenceOperation reference
            }
        } && SymbolEqualityComparer.Default.Equals(reference.Local, quotient);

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
        List<(IConditionalOperation Guard, IOperation ReturnValue)> result = new List<(IConditionalOperation Guard, IOperation ReturnValue)>(statements.Length - 1);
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
            condition.OperatorMethod is not null ||
            condition.LeftOperand is not ILocalReferenceOperation inductionReference ||
            !IsInt32(inductionReference.Local.Type) || !IsInt32(condition.RightOperand.Type) ||
            forLoop.ConditionLocals.Length != 0 ||
            forLoop.Locals.Length != 1 || forLoop.Before.Length != 1 ||
            forLoop.Before[0] is not IVariableDeclarationGroupOperation inductionDeclaration ||
            inductionDeclaration.Declarations.Length != 1 || inductionDeclaration.Declarations[0].Declarators.Length != 1 ||
            inductionDeclaration.Declarations[0].Declarators[0] is not { Initializer: { Value: { } inductionStart } } inductionVariable ||
            inductionStart.ConstantValue is not { HasValue: true, Value: int start } ||
            !SymbolEqualityComparer.Default.Equals(inductionVariable.Symbol, inductionReference.Local) ||
            !SymbolEqualityComparer.Default.Equals(forLoop.Locals[0], inductionVariable.Symbol) ||
            forLoop.AtLoopBottom.Length != 1 ||
            UnwrapIncrement(forLoop.AtLoopBottom[0]) is not { IsChecked: false,
                OperatorMethod: null, Target: ILocalReferenceOperation incrementTarget } incrementOperation ||
            !SymbolEqualityComparer.Default.Equals(incrementTarget.Local, inductionVariable.Symbol) ||
            UnwrapSingleLoopStatement(forLoop.Body) is not ISimpleAssignmentOperation assignment ||
            assignment.IsRef || assignment.Target is not ILocalReferenceOperation accumulatorTarget ||
            !SymbolEqualityComparer.Default.Equals(accumulatorTarget.Local, variable.Symbol) ||
            !SymbolEqualityComparer.Default.Equals(accumulatorTarget.Type, variable.Symbol.Type) ||
            !SymbolEqualityComparer.Default.Equals(assignment.Value.Type, variable.Symbol.Type) ||
            !IsScalar(variable.Symbol.Type))
            return false;

        int? constantBound = condition.RightOperand.ConstantValue is { HasValue: true, Value: int boundValue }
            ? boundValue : null;
        bool ascending = condition.OperatorKind == BinaryOperatorKind.LessThan &&
            constantBound is >= 0 and <= MaxStaticForIterations && start == 0 &&
            incrementOperation.Kind == OperationKind.Increment;
        bool descending = condition.OperatorKind == BinaryOperatorKind.GreaterThan &&
            constantBound == 0 && start is >= 0 and <= MaxStaticForIterations &&
            incrementOperation.Kind == OperationKind.Decrement && incrementOperation.IsPostfix;
        if (!ascending && !descending) return false;

        accumulator = variable.Symbol;
        accumulatorInitializer = initializer;
        loop = forLoop;
        induction = inductionVariable.Symbol;
        increment = incrementOperation;
        update = assignment;
        iterationCount = ascending ? constantBound!.Value : start;
        return true;
    }

    public static bool TryGetBoundedScalarForLoopWithTwoRecurrences(IOperation? body, ITypeSymbol returnType,
        out ILocalSymbol? firstAccumulator, out IOperation? firstInitializer,
        out ILocalSymbol? secondAccumulator, out IOperation? secondInitializer,
        out IOperation? returnedValue,
        out IForLoopOperation? loop, out ILocalSymbol? induction,
        out IIncrementOrDecrementOperation? increment,
        out ISimpleAssignmentOperation? firstUpdate, out ISimpleAssignmentOperation? secondUpdate,
        out int iterationCount)
    {
        firstAccumulator = null;
        firstInitializer = null;
        secondAccumulator = null;
        secondInitializer = null;
        returnedValue = null;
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
            block.Operations[2] is not IReturnOperation { ReturnedValue: { } result } ||
            !SymbolEqualityComparer.Default.Equals(result.Type, returnType) ||
            !UsesOnlyRecurrenceLocals(result, firstVariable.Symbol, secondVariable.Symbol) ||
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
            forLoop.Condition is not IBinaryOperation condition || condition.OperatorMethod is not null ||
            condition.LeftOperand is not ILocalReferenceOperation inductionReference ||
            !IsInt32(inductionReference.Local.Type) || !IsInt32(condition.RightOperand.Type) ||
            condition.RightOperand.ConstantValue is not { HasValue: true, Value: int bound } ||
            bound is < 0 or > MaxStaticForIterations || forLoop.ConditionLocals.Length != 0 ||
            forLoop.Locals.Length != 1 || forLoop.Before.Length != 1 ||
            forLoop.Before[0] is not IVariableDeclarationGroupOperation inductionDeclaration ||
            inductionDeclaration.Declarations.Length != 1 || inductionDeclaration.Declarations[0].Declarators.Length != 1 ||
            inductionDeclaration.Declarations[0].Declarators[0] is not
                { Initializer: { Value.ConstantValue: { HasValue: true, Value: int start } } } inductionVariable ||
            !SymbolEqualityComparer.Default.Equals(inductionVariable.Symbol, inductionReference.Local) ||
            !SymbolEqualityComparer.Default.Equals(forLoop.Locals[0], inductionVariable.Symbol) ||
            forLoop.AtLoopBottom.Length != 1 ||
            UnwrapIncrement(forLoop.AtLoopBottom[0]) is not { IsChecked: false,
                OperatorMethod: null, Target: ILocalReferenceOperation incrementTarget } incrementOperation ||
            !SymbolEqualityComparer.Default.Equals(incrementTarget.Local, inductionVariable.Symbol) ||
            !IsScalar(returnType))
            return false;

        int? constantBound = condition.RightOperand.ConstantValue is { HasValue: true, Value: int boundValue }
            ? boundValue : null;
        bool ascending = condition.OperatorKind == BinaryOperatorKind.LessThan &&
            constantBound is >= 0 and <= MaxStaticForIterations && start == 0 &&
            incrementOperation.Kind == OperationKind.Increment;
        bool descending = condition.OperatorKind == BinaryOperatorKind.GreaterThan && constantBound == 0 &&
            start is >= 0 and <= MaxStaticForIterations &&
            incrementOperation.Kind == OperationKind.Decrement && incrementOperation.IsPostfix;
        if (!ascending && !descending) return false;

        firstAccumulator = firstVariable.Symbol;
        firstInitializer = initializer0;
        secondAccumulator = secondVariable.Symbol;
        secondInitializer = initializer1;
        returnedValue = result;
        loop = forLoop;
        induction = inductionVariable.Symbol;
        increment = incrementOperation;
        firstUpdate = assignment0;
        secondUpdate = assignment1;
        iterationCount = ascending ? constantBound!.Value : start;
        return true;
    }

    private static bool UsesOnlyRecurrenceLocals(IOperation expression,
        ILocalSymbol firstAccumulator, ILocalSymbol secondAccumulator)
    {
        if (expression.Type is null || !IsScalar(expression.Type)) return false;
        bool referencesAccumulator = false;
        Stack<IOperation> pending = new();
        pending.Push(expression);
        while (pending.TryPop(out IOperation? operation))
        {
            switch (operation)
            {
                case ILocalReferenceOperation local:
                    if (!SymbolEqualityComparer.Default.Equals(local.Local, firstAccumulator) &&
                        !SymbolEqualityComparer.Default.Equals(local.Local, secondAccumulator))
                        return false;
                    referencesAccumulator = true;
                    break;
                case IParameterReferenceOperation:
                    return false;
            }
            foreach (IOperation child in operation.ChildOperations) pending.Push(child);
        }
        return referencesAccumulator;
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

    public static bool TryGetTwoLocalAssignedBranchMerges(IConditionalOperation conditional,
        out IReadOnlyList<(ILocalSymbol Target, ISimpleAssignmentOperation WhenTrue,
            ISimpleAssignmentOperation WhenFalse)>? merges)
    {
        merges = null;
        if (conditional.WhenFalse is null ||
            !TryGetBranchAssignments(conditional.WhenTrue, out ISimpleAssignmentOperation[] trueAssignments) ||
            !TryGetBranchAssignments(conditional.WhenFalse, out ISimpleAssignmentOperation[] falseAssignments) ||
            trueAssignments.Length != 2 || falseAssignments.Length != 2)
            return false;

        static bool TryTarget(ISimpleAssignmentOperation assignment, out ILocalSymbol? target) {
            target = null;
            if (assignment.IsRef || assignment.Target is not ILocalReferenceOperation local ||
                local.Local.RefKind != RefKind.None || local.Local.IsConst ||
                !IsScalar(local.Type) || !SymbolEqualityComparer.Default.Equals(local.Type, assignment.Value.Type))
                return false;
            target = local.Local;
            return true;
        }

        if (!TryTarget(trueAssignments[0], out ILocalSymbol? first) || first is null ||
            !TryTarget(trueAssignments[1], out ILocalSymbol? second) || second is null ||
            SymbolEqualityComparer.Default.Equals(first, second) ||
            !TryTarget(falseAssignments[0], out ILocalSymbol? falseFirst) || falseFirst is null ||
            !TryTarget(falseAssignments[1], out ILocalSymbol? falseSecond) || falseSecond is null ||
            SymbolEqualityComparer.Default.Equals(falseFirst, falseSecond))
            return false;

        ISimpleAssignmentOperation? firstFalseAssignment = null;
        ISimpleAssignmentOperation? secondFalseAssignment = null;
        foreach (ISimpleAssignmentOperation assignment in falseAssignments)
        {
            ILocalSymbol target = ((ILocalReferenceOperation)assignment.Target).Local;
            if (SymbolEqualityComparer.Default.Equals(target, first)) firstFalseAssignment = assignment;
            else if (SymbolEqualityComparer.Default.Equals(target, second)) secondFalseAssignment = assignment;
            else return false;
        }
        if (firstFalseAssignment is null || secondFalseAssignment is null ||
            !SymbolEqualityComparer.Default.Equals(first.Type, trueAssignments[0].Value.Type) ||
            !SymbolEqualityComparer.Default.Equals(first.Type, firstFalseAssignment.Value.Type) ||
            !SymbolEqualityComparer.Default.Equals(second.Type, trueAssignments[1].Value.Type) ||
            !SymbolEqualityComparer.Default.Equals(second.Type, secondFalseAssignment.Value.Type) ||
            ReferencesLocal(trueAssignments[0].Value, first) || ReferencesLocal(trueAssignments[0].Value, second) ||
            ReferencesLocal(trueAssignments[1].Value, first) || ReferencesLocal(trueAssignments[1].Value, second) ||
            ReferencesLocal(firstFalseAssignment.Value, first) || ReferencesLocal(firstFalseAssignment.Value, second) ||
            ReferencesLocal(secondFalseAssignment.Value, first) || ReferencesLocal(secondFalseAssignment.Value, second))
            return false;

        merges = [
            (first, trueAssignments[0], firstFalseAssignment),
            (second, trueAssignments[1], secondFalseAssignment)
        ];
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
        ISimpleAssignmentOperation[] result = new ISimpleAssignmentOperation[statements.Length];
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
                    IConstantPatternOperation previousPattern = (IConstantPatternOperation)candidate.Arms[previous].Pattern;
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

    public static bool TryGetBoundedIntegralConstantSwitchStatement(IOperation? operation,
        ITypeSymbol returnType, out ISwitchOperation switchStatement, out int constantCaseCount)
    {
        switchStatement = null!;
        constantCaseCount = 0;
        if (operation is not ISwitchOperation candidate ||
            candidate.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax ||
            !IsIntegral(candidate.Value.Type) || !IsScalarSwitchResult(returnType) ||
            candidate.Cases.Length is < 2 or > 5)
            return false;

        int labelCount = candidate.Cases.Length - 1;
        HashSet<object?> constants = [];
        for (int i = 0; i < candidate.Cases.Length; i++)
        {
            ISwitchCaseOperation @case = candidate.Cases[i];
            if (@case.Clauses.Length != 1 || @case.Body.Length != 1 ||
                @case.Body[0] is not IReturnOperation { ReturnedValue: { } returnValue } ||
                !SymbolEqualityComparer.Default.Equals(returnValue.Type, returnType))
                return false;

            if (i < labelCount)
            {
                if (@case.Clauses[0] is not ISingleValueCaseClauseOperation
                    { Value.ConstantValue.HasValue: true } clause ||
                    clause.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax ||
                    !SymbolEqualityComparer.Default.Equals(clause.Value.Type, candidate.Value.Type) ||
                    !constants.Add(clause.Value.ConstantValue.Value))
                    return false;
            }
            else if (@case.Clauses[0] is not IDefaultCaseClauseOperation ||
                     @case.Clauses[0].Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax)
                return false;
        }

        switchStatement = candidate;
        constantCaseCount = labelCount;
        return true;
    }

    public static bool TryGetAssignedLocalSwitchMerge(ISwitchOperation operation,
        ITypeSymbol resultType, out ILocalSymbol? target,
        out IReadOnlyList<ISimpleAssignmentOperation>? assignments)
    {
        target = null;
        assignments = null;
        if (operation.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax ||
            !IsIntegral(operation.Value.Type) || !IsScalarSwitchResult(resultType) ||
            operation.Cases.Length is < 2 or > 5)
            return false;

        int constantCount = operation.Cases.Length - 1;
        HashSet<object?> constants = [];
        ISimpleAssignmentOperation[] caseAssignments = new ISimpleAssignmentOperation[operation.Cases.Length];
        ILocalSymbol? commonTarget = null;
        for (int i = 0; i < operation.Cases.Length; i++)
        {
            ISwitchCaseOperation @case = operation.Cases[i];
            if (@case.Clauses.Length != 1 || @case.Body.Length != 2 ||
                @case.Body[0] is not IExpressionStatementOperation
                    { Operation: ISimpleAssignmentOperation assignment } ||
                @case.Body[1] is not IBranchOperation { BranchKind: BranchKind.Break })
                return false;

            if (i < constantCount)
            {
                if (@case.Clauses[0] is not ISingleValueCaseClauseOperation
                    { Value.ConstantValue.HasValue: true } clause ||
                    clause.Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax ||
                    !SymbolEqualityComparer.Default.Equals(clause.Value.Type, operation.Value.Type) ||
                    !constants.Add(clause.Value.ConstantValue.Value))
                    return false;
            }
            else if (@case.Clauses[0] is not IDefaultCaseClauseOperation ||
                     @case.Clauses[0].Syntax is not Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax)
                return false;

            if (assignment.IsRef || assignment.Target is not ILocalReferenceOperation localTarget ||
                localTarget.Local.RefKind != RefKind.None || localTarget.Local.IsConst ||
                !SymbolEqualityComparer.Default.Equals(localTarget.Type, resultType) ||
                !SymbolEqualityComparer.Default.Equals(assignment.Value.Type, resultType))
                return false;
            if (commonTarget is null) commonTarget = localTarget.Local;
            else if (!SymbolEqualityComparer.Default.Equals(commonTarget, localTarget.Local)) return false;
            if (ReferencesLocal(assignment.Value, localTarget.Local)) return false;
            caseAssignments[i] = assignment;
        }

        if (commonTarget is null) return false;
        target = commonTarget;
        assignments = caseAssignments;
        return true;
    }

    public static bool TryGetAssignedLocalSwitchMerge(IOperation? body, ITypeSymbol resultType,
        out IVariableDeclaratorOperation? declarator, out ISwitchOperation? switchOperation,
        out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? assignments,
        out IOperation? returned)
    {
        declarator = null;
        switchOperation = null;
        target = null;
        assignments = null;
        returned = null;
        IBlockOperation? block = body switch
        {
            IMethodBodyOperation { BlockBody: IBlockOperation blockBody } => blockBody,
            IBlockOperation directBlock => directBlock,
            _ => null
        };
        if (block is not { Operations.Length: 3 } ||
            block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
            declarations.Declarations[0].Declarators[0] is not { Initializer: null } local ||
            block.Operations[1] is not ISwitchOperation candidate ||
            block.Operations[2] is not IReturnOperation { ReturnedValue: { } returnValue } ||
            !SymbolEqualityComparer.Default.Equals(local.Symbol.Type, resultType) ||
            !SymbolEqualityComparer.Default.Equals(returnValue.Type, resultType) ||
            !ReferencesLocal(returnValue, local.Symbol) ||
            !TryGetAssignedLocalSwitchMerge(candidate, resultType, out ILocalSymbol? commonTarget,
                out IReadOnlyList<ISimpleAssignmentOperation>? caseValues) ||
            !SymbolEqualityComparer.Default.Equals(local.Symbol, commonTarget) ||
            ReferencesLocal(candidate.Value, commonTarget!))
            return false;
        declarator = local;
        switchOperation = candidate;
        target = commonTarget;
        assignments = caseValues;
        returned = returnValue;
        return true;
    }

    private static bool IsScalarSwitchResult(ITypeSymbol? type) => IsScalar(type) ||
        type?.SpecialType == SpecialType.System_Char;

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

    private static bool IsPositiveOne(object? value) => value switch
    {
        sbyte v => v == 1, byte v => v == 1, short v => v == 1, ushort v => v == 1,
        int v => v == 1, uint v => v == 1, long v => v == 1, ulong v => v == 1,
        _ => false
    };

    private static bool IsZero(object? value) => value switch
    {
        sbyte v => v == 0, byte v => v == 0, short v => v == 0, ushort v => v == 0,
        int v => v == 0, uint v => v == 0, long v => v == 0, ulong v => v == 0,
        _ => false
    };

    private static bool IsNegativeOne(object? value) => value switch
    {
        sbyte v => v == -1, short v => v == -1, int v => v == -1, long v => v == -1,
        _ => false
    };

    // Match promoted signed operands and powers of two with magnitude above one.
    // These divisors cannot cause quotient overflow, even in a checked context.
    internal static bool TrySignedPowerOfTwoDivisor(IBinaryOperation operation, out int shift) =>
        TrySignedPowerOfTwoDivisor(operation, false, out shift);

    internal static bool TrySignedPowerOfTwoOrNegativeDivisor(IBinaryOperation operation, out int shift)
    {
        if (TrySignedPowerOfTwoDivisor(operation, true, out shift)) return true;
        // A divisor of -1 uses the same shift/bias formula at exponent zero,
        // but the signed minimum must be excluded for quotient and remainder.
        return IsSignedNegativeUnitDivisionOrRemainder(operation) &&
            TryPromotedRange(operation, allowLiteral: true) is not null;
    }

    private static bool IsSignedNegativeUnitDivisionOrRemainder(IBinaryOperation operation) =>
        operation.OperatorKind is (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) &&
        operation.OperatorMethod is null && !operation.IsLifted &&
        operation.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_Int64) &&
        SymbolEqualityComparer.Default.Equals(operation.LeftOperand.Type, operation.Type) &&
        SymbolEqualityComparer.Default.Equals(operation.RightOperand.Type, operation.Type) &&
        operation.RightOperand.ConstantValue is { HasValue: true, Value: { } divisor } &&
        IsNegativeOne(divisor);

    internal static bool IsSignedNegativeUnitCompoundDivision(ICompoundAssignmentOperation update) =>
        update.OperatorKind is (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) &&
        update.OperatorMethod is null && !update.IsLifted &&
        update.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_Int64) &&
        update.Target is ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } local } &&
        SymbolEqualityComparer.Default.Equals(local.Type, update.Type) &&
        SymbolEqualityComparer.Default.Equals(update.Target.Type, update.Type) &&
        SymbolEqualityComparer.Default.Equals(update.Value.Type, update.Type) &&
        update.InConversion is { Exists: true, IsIdentity: true, IsUserDefined: false } &&
        update.OutConversion is { Exists: true, IsIdentity: true, IsUserDefined: false } &&
        update.Value.ConstantValue is { HasValue: true, Value: { } divisor } &&
        IsNegativeOne(divisor);

    private static bool IsRangeTrackedCompoundDivision(ICompoundAssignmentOperation update) =>
        IsSignedNegativeUnitCompoundDivision(update) ||
        TrySignedPowerOfTwoOrNegativeDivisor(update, out _) ||
        TryUnsignedPowerOfTwoDivisor(update, out _) ||
        IsSafeConstantCompoundDivisionOrRemainder(update) ||
        IsSafeCheckedConstantCompoundDivisionOrRemainder(update);

    private static bool TrySignedPowerOfTwoDivisor(IBinaryOperation operation, bool allowNegative, out int shift)
    {
        shift = 0;
        if (operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.OperatorMethod is not null || operation.IsLifted ||
            operation.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_Int64) ||
            !SymbolEqualityComparer.Default.Equals(operation.LeftOperand.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.RightOperand.Type, operation.Type) ||
            operation.RightOperand.ConstantValue is not { HasValue: true, Value: { } constant })
            return false;
        return TrySignedDivisorExponent(constant, allowNegative, out shift);
    }

    internal static bool TrySignedPowerOfTwoDivisor(ICompoundAssignmentOperation operation, out int shift) =>
        TrySignedPowerOfTwoDivisor(operation, false, out shift);

    internal static bool TrySignedPowerOfTwoOrNegativeDivisor(ICompoundAssignmentOperation operation, out int shift) =>
        TrySignedPowerOfTwoDivisor(operation, true, out shift);

    private static bool TrySignedPowerOfTwoDivisor(ICompoundAssignmentOperation operation, bool allowNegative, out int shift)
    {
        shift = 0;
        if (operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.OperatorMethod is not null || operation.IsLifted ||
            operation.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_Int64) ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type) ||
            operation.InConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
            operation.OutConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
            operation.Value.ConstantValue is not { HasValue: true, Value: { } constant })
            return false;
        return TrySignedDivisorExponent(constant, allowNegative, out shift);
    }

    internal static bool IsNegativeSignedDivisor(IOperation divisor) =>
        divisor.ConstantValue is { HasValue: true, Value: int i } && i < 0 ||
        divisor.ConstantValue is { HasValue: true, Value: long l } && l < 0;

    private static bool TrySignedDivisorExponent(object constant, bool allowNegative, out int shift)
    {
        shift = 0;
        ulong divisor = constant switch
        {
            int i when i > 1 => (ulong)i,
            long l when l > 1 => (ulong)l,
            int i when allowNegative && i < -1 => (ulong)(-(long)i),
            long l when allowNegative && l < -1 => unchecked(0UL - (ulong)l),
            _ => 0UL
        };
        if (divisor <= 1 || !System.Numerics.BitOperations.IsPow2(divisor)) return false;
        shift = System.Numerics.BitOperations.TrailingZeroCount(divisor);
        return true;
    }

    // Match the promoted unsigned operands.
    internal static bool TryUnsignedPowerOfTwoDivisor(IBinaryOperation operation, out int shift)
    {
        shift = 0;
        if (operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.OperatorMethod is not null || operation.IsLifted ||
            operation.Type?.SpecialType is not (SpecialType.System_UInt32 or SpecialType.System_UInt64) ||
            !SymbolEqualityComparer.Default.Equals(operation.LeftOperand.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.RightOperand.Type, operation.Type) ||
            operation.RightOperand.ConstantValue is not { HasValue: true, Value: { } constant })
            return false;

        return TryDivisorExponent(constant, out shift);
    }

    private static bool TryDivisorExponent(object constant, out int shift)
    {
        shift = 0;
        ulong divisor = constant switch { uint u => u, ulong ul => ul, _ => 0UL };
        if (divisor <= 1 || !System.Numerics.BitOperations.IsPow2(divisor)) return false;
        shift = System.Numerics.BitOperations.TrailingZeroCount(divisor);
        return true;
    }

    internal static bool IsSafeConstantDivisionOrRemainder(IBinaryOperation operation)
    {
        if (operation.OperatorMethod is not null || operation.IsChecked || operation.IsLifted ||
            operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.LeftOperand.Type is null || operation.RightOperand.Type is null ||
            !SymbolEqualityComparer.Default.Equals(operation.LeftOperand.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.RightOperand.Type, operation.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } ||
            operation.RightOperand.ConstantValue is not { HasValue: true, Value: { } divisor })
            return false;
        return IsPositiveOne(divisor);
    }

    internal static bool IsSafeCheckedConstantDivisionOrRemainder(IBinaryOperation operation)
    {
        if (!operation.IsChecked || operation.OperatorMethod is not null || operation.IsLifted ||
            operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.LeftOperand.Type is null || operation.RightOperand.Type is null || operation.Type is null ||
            !SymbolEqualityComparer.Default.Equals(operation.LeftOperand.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.RightOperand.Type, operation.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } ||
            operation.RightOperand.ConstantValue is not { HasValue: true, Value: { } divisor })
            return false;
        return IsPositiveOne(divisor);
    }

    internal static bool IsSafeConstantCompoundDivisionOrRemainder(ICompoundAssignmentOperation operation)
    {
        if (operation.OperatorMethod is not null || operation.IsChecked || operation.IsLifted ||
            operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.Target.Type is null || operation.Value.Type is null || operation.Type is null ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type) ||
            !operation.InConversion.IsIdentity || !operation.OutConversion.IsIdentity ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } ||
            operation.Value.ConstantValue is not { HasValue: true, Value: { } divisor })
            return false;
        return IsPositiveOne(divisor);
    }

    internal static bool IsSafeCheckedConstantCompoundDivisionOrRemainder(ICompoundAssignmentOperation operation)
    {
        if (!operation.IsChecked || operation.OperatorMethod is not null || operation.IsLifted ||
            operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.Target.Type is null || operation.Value.Type is null || operation.Type is null ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type) ||
            !operation.InConversion.IsIdentity || !operation.OutConversion.IsIdentity ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } ||
            operation.Value.ConstantValue is not { HasValue: true, Value: { } divisor })
            return false;
        return IsPositiveOne(divisor);
    }

    // C# promotes the divisor and target before applying a compound operation. Admit
    // only exact-width unsigned locals so a shift or mask has identical arithmetic.
    internal static bool TryUnsignedPowerOfTwoDivisor(ICompoundAssignmentOperation operation, out int shift)
    {
        shift = 0;
        if (operation.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) ||
            operation.OperatorMethod is not null || operation.IsLifted ||
            operation.Type?.SpecialType is not (SpecialType.System_UInt32 or SpecialType.System_UInt64) ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type) ||
            operation.InConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
            operation.OutConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
            operation.Value.ConstantValue is not { HasValue: true, Value: { } constant })
            return false;

        return TryDivisorExponent(constant, out shift);
    }

    // A wrapping integer FU is equivalent to checked evaluation only when every
    // intermediate fits. Leave actual operand evaluation to the normal lowerer.
    internal static bool IsSafeCheckedPromotedArithmetic(IBinaryOperation operation) =>
        operation.IsChecked &&
        operation.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply) &&
        TryPromotedRange(operation) is not null;

    internal static bool IsSafeCheckedNegation(IUnaryOperation operation) =>
        operation.IsChecked && operation.OperatorKind == UnaryOperatorKind.Minus &&
        TryPromotedRange(operation) is not null;

    private const int MaxCheckedLocalUpdates = 16;

    // Preflight sees the lexical block. The CFG builder independently checks
    // the same chain in its basic block.
    internal static bool IsSafeCheckedLocalArithmetic(IOperation update) =>
        update.Parent switch
        {
            IExpressionStatementOperation { Parent: IBlockOperation block } statement =>
                IsSafeCheckedLocalArithmetic(update, block.Operations, block.Operations.IndexOf(statement)),
            IReturnOperation { Parent: IBlockOperation block } statement when update is IIncrementOrDecrementOperation =>
                IsSafeCheckedLocalArithmetic(update, block.Operations, block.Operations.IndexOf(statement)),
            _ => false
        };

    internal static bool IsSafeCheckedLocalArithmetic(IOperation update,
        ImmutableArray<IOperation> blockOperations, int position)
    {
        if (position <= 0 || position >= blockOperations.Length ||
            !ReferenceEquals(UnwrapCheckedLocalUpdate(blockOperations[position]), update) ||
            !IsCheckedLocalArithmeticShape(update, out var local, out var target))
            return false;

        int definition = position - 1;
        while (definition >= 0 && UnwrapCheckedLocalUpdate(blockOperations[definition]) is
            (ICompoundAssignmentOperation or IIncrementOrDecrementOperation))
        {
            if (position - definition >= MaxCheckedLocalUpdates) return false;
            definition--;
        }
        if (definition < 0) return false;

        IOperation? initial = UnwrapCheckedLocalUpdate(blockOperations[definition]) switch
        {
            IVariableDeclarationGroupOperation { Declarations: [{ Declarators: [var declarator] }] }
                when SymbolEqualityComparer.Default.Equals(declarator.Symbol, local) => declarator.Initializer?.Value,
            ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation assigned } assignment
                when SymbolEqualityComparer.Default.Equals(assigned.Local, local) => assignment.Value,
            _ => null
        };
        if (initial is null || !SymbolEqualityComparer.Default.Equals(initial.Type, local.Type) ||
            TryPromotedRange(initial, allowLiteral: true) is not { } current) return false;

        return FitsCheckedLocalChain(blockOperations, definition + 1, position, local, target, current);
    }

    private static bool FitsCheckedLocalChain(ImmutableArray<IOperation> operations, int start, int end,
        ILocalSymbol local, BehavioralScalarType target, (BigInteger Min, BigInteger Max) current)
    {
        // For narrow storage this also proves the promoted Int32 operation.
        var domain = IntegralDomain(target);
        int shiftResidues = 256;
        int bitwiseBudget = 65_536;
        for (int i = start; i <= end; i++)
        {
            IOperation operation = UnwrapCheckedLocalUpdate(operations[i]);
            if (!IsCheckedLocalArithmeticShape(operation, out var stepLocal, out _) ||
                !SymbolEqualityComparer.Default.Equals(stepLocal, local))
                return false;

            if (operation is IIncrementOrDecrementOperation increment)
            {
                int delta = increment.Kind == OperationKind.Increment ? 1 : -1;
                current = (current.Min + delta, current.Max + delta);
            }
            else if (operation is ICompoundAssignmentOperation step)
            {
                if (step.OperatorKind is (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr))
                {
                    if (ReadsSameLocal(step.Value, local, target))
                    {
                        if (step.OperatorKind == BinaryOperatorKind.ExclusiveOr)
                            current = (BigInteger.Zero, BigInteger.Zero);
                    }
                    else
                    {
                        var promoted = target.Width < 32
                            ? RoslynBehavioralScalarBuilder.ScalarType(step.Value.Type)! : target;
                        var right = TryPromotedRange(step.Value, allowLiteral: true) ?? IntegralDomain(promoted);
                        if (!OwnedConstantLookup.TryTypedBitwiseRange(step.OperatorKind, current, right, promoted,
                                ref bitwiseBudget, CancellationToken.None, out current))
                            return false;
                        if (!step.IsChecked && target.Width < promoted.Width)
                            current = TruncateInterval(current, target, domain);
                    }
                }
                else if (BehavioralScalarExpressionLowerer.SupportsCompoundShift(step, hasRangeProof: true))
                {
                    var promoted = target.Width < 32
                        ? RoslynBehavioralScalarBuilder.ScalarType(step.Value.Type)! : target;
                    var count = ReadsSameLocal(step.Value, local, target)
                        ? current : TryPromotedRange(step.Value, allowLiteral: true) ?? (int.MinValue, int.MaxValue);
                    if (!OwnedConstantLookup.TryShiftRange(step.OperatorKind, current, count, promoted,
                            ref shiftResidues, CancellationToken.None, out current))
                        return false;
                    if (!step.IsChecked && target.Width < promoted.Width)
                        current = TruncateInterval(current, target, domain);
                }
                else if (IsRangeTrackedCompoundDivision(step))
                {
                    if (IntegralConstant(step.Value) is not { } divisor || divisor.IsZero ||
                        (divisor == -BigInteger.One && current.Min == domain.Min))
                        return false;
                    if (step.OperatorKind == BinaryOperatorKind.Divide)
                    {
                        BigInteger a = current.Min / divisor, b = current.Max / divisor;
                        current = (BigInteger.Min(a, b), BigInteger.Max(a, b));
                    }
                    else
                        current = ConstantRemainderBounds(current, BigInteger.Abs(divisor));
                }
                else if (ReadsSameLocal(step.Value, local, target))
                {
                    // Both operands read the same SSA value.
                    current = step.OperatorKind switch
                    {
                        BinaryOperatorKind.Subtract => (BigInteger.Zero, BigInteger.Zero),
                        BinaryOperatorKind.Multiply => SquareBounds(current),
                        _ => ArithmeticBounds(step.OperatorKind, current, current)
                    };
                }
                else
                {
                    if (TryPromotedRange(step.Value, allowLiteral: true) is not { } right) return false;
                    current = ArithmeticBounds(step.OperatorKind, current, right);
                }
            }
            else return false;
            if (current.Min < domain.Min || current.Max > domain.Max) return false;
        }
        return true;
    }

    private static (BigInteger Min, BigInteger Max) TruncateInterval(
        (BigInteger Min, BigInteger Max) interval, BehavioralScalarType target,
        (BigInteger Min, BigInteger Max) domain)
    {
        BigInteger bucket = (interval.Min - domain.Min) >> target.Width;
        if (bucket != (interval.Max - domain.Min) >> target.Width) return domain;
        BigInteger offset = bucket << target.Width;
        return (interval.Min - offset, interval.Max - offset);
    }

    internal static IOperation UnwrapCheckedLocalUpdate(IOperation operation) => operation switch
    {
        IExpressionStatementOperation statement => statement.Operation,
        IReturnOperation { ReturnedValue: IIncrementOrDecrementOperation increment } => increment,
        _ => operation
    };

    private static bool ReadsSameLocal(IOperation value, ILocalSymbol local, BehavioralScalarType storage)
    {
        while (value is IParenthesizedOperation group) value = group.Operand;
        if (storage.Width is 8 or 16)
        {
            if (value is not IConversionOperation conversion ||
                conversion.Type?.SpecialType != SpecialType.System_Int32 ||
                !BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out var source, out _, out var kind) ||
                source != storage ||
                kind != (storage.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend))
                return false;
            value = conversion.Operand;
            while (value is IParenthesizedOperation operandGroup) value = operandGroup.Operand;
        }
        return value is ILocalReferenceOperation reference &&
            SymbolEqualityComparer.Default.Equals(reference.Local, local);
    }

    private static (BigInteger Min, BigInteger Max) SquareBounds((BigInteger Min, BigInteger Max) range)
    {
        BigInteger lowSquared = range.Min * range.Min;
        BigInteger highSquared = range.Max * range.Max;
        BigInteger min = range.Min.Sign <= 0 && range.Max.Sign >= 0
            ? BigInteger.Zero : BigInteger.Min(lowSquared, highSquared);
        return (min, BigInteger.Max(lowSquared, highSquared));
    }

    internal static bool TryGetCheckedLocalArithmeticMerge(IOperation? body,
        out IConditionalOperation? conditional, out ImmutableArray<IOperation> updates)
    {
        conditional = null;
        updates = [];
        if (body is not IBlockOperation { Operations: [
                IVariableDeclarationGroupOperation { Declarations: [{ Declarators: [var local] }] },
                IConditionalOperation branch,
                ..,
                IReturnOperation { ReturnedValue: { } returned }] } block ||
            block.Operations.Length is < 3 or > MaxCheckedLocalUpdates + 3 ||
            branch.Syntax is not IfStatementSyntax ||
            !IsConditionalSelector(branch.Condition, behavioral: true) ||
            !TryGetAssignedLocalBranchMerge(branch, out var symbol, out var yes, out var no) ||
            !SymbolEqualityComparer.Default.Equals(local.Symbol, symbol) ||
            yes is not [var first] || no is not [var second])
            return false;
        int lastUpdate;
        if (returned is ILocalReferenceOperation result &&
            SymbolEqualityComparer.Default.Equals(local.Symbol, result.Local))
            lastUpdate = block.Operations.Length - 2;
        else if (returned is IIncrementOrDecrementOperation { Target: ILocalReferenceOperation destination } &&
                 SymbolEqualityComparer.Default.Equals(local.Symbol, destination.Local))
            lastUpdate = block.Operations.Length - 1;
        else
            return false;
        if (!IsSafeCheckedLocalArithmeticAtMerge(UnwrapCheckedLocalUpdate(block.Operations[lastUpdate]), first, second,
                block.Operations, lastUpdate, start: 2))
            return false;
        conditional = branch;
        updates = block.Operations.Slice(2, lastUpdate - 1);
        return true;
    }

    internal static bool IsSafeCheckedLocalArithmeticAtMerge(IOperation update,
        ISimpleAssignmentOperation first, ISimpleAssignmentOperation second,
        ImmutableArray<IOperation> blockOperations, int position) =>
        IsSafeCheckedLocalArithmeticAtMerge(update, first, second, blockOperations, position, start: 0);

    private static bool IsSafeCheckedLocalArithmeticAtMerge(IOperation update,
        ISimpleAssignmentOperation first, ISimpleAssignmentOperation second,
        ImmutableArray<IOperation> blockOperations, int position, int start)
    {
        if (position < start || position >= blockOperations.Length || position - start >= MaxCheckedLocalUpdates ||
            !ReferenceEquals(UnwrapCheckedLocalUpdate(blockOperations[position]), update) ||
            !IsCheckedLocalArithmeticShape(update, out var local, out var target))
            return false;
        return Fits(first) && Fits(second);

        bool Fits(ISimpleAssignmentOperation assignment)
        {
            if (assignment.IsRef || assignment.Target is not ILocalReferenceOperation destination ||
                !SymbolEqualityComparer.Default.Equals(destination.Local, local) ||
                !SymbolEqualityComparer.Default.Equals(assignment.Value.Type, local.Type) ||
                TryPromotedRange(assignment.Value, allowLiteral: true) is not { } incoming)
                return false;
            return FitsCheckedLocalChain(blockOperations, start, position, local, target, incoming);
        }
    }

    private static bool IsCheckedLocalArithmeticShape(IOperation operation,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ILocalSymbol? symbol,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BehavioralScalarType? storage)
    {
        symbol = null;
        storage = null;
        if (operation is IIncrementOrDecrementOperation
            {
                IsChecked: true, IsLifted: false, OperatorMethod: null,
                Kind: OperationKind.Increment or OperationKind.Decrement,
                Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } incrementLocal }
            } increment &&
            SymbolEqualityComparer.Default.Equals(increment.Type, incrementLocal.Type) &&
            SymbolEqualityComparer.Default.Equals(increment.Target.Type, incrementLocal.Type) &&
            RoslynBehavioralScalarBuilder.ScalarType(incrementLocal.Type) is { IsBoolean: false } incrementStorage)
        {
            symbol = incrementLocal;
            storage = incrementStorage;
            return true;
        }
        if (operation is not ICompoundAssignmentOperation update ||
            !(IsRangeTrackedCompoundDivision(update) ||
                BehavioralScalarExpressionLowerer.SupportsCompoundShift(update, hasRangeProof: true) ||
                update.OperatorKind is (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) ||
                update.IsChecked && update.OperatorKind is
                    (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply)) ||
            update.IsLifted || update.OperatorMethod is not null ||
            update.Target is not ILocalReferenceOperation { Local: { RefKind: RefKind.None, IsConst: false } local } ||
            !SymbolEqualityComparer.Default.Equals(update.Type, local.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { IsBoolean: false } target)
            return false;
        if (target.Width is 8 or 16)
        {
            if (update.Value.Type?.SpecialType != SpecialType.System_Int32 ||
                update.InConversion is not { Exists: true, IsNumeric: true, IsUserDefined: false } ||
                update.OutConversion is not { Exists: true, IsNumeric: true, IsUserDefined: false })
                return false;
        }
        else if (target.Width is not (32 or 64) ||
                 !(SymbolEqualityComparer.Default.Equals(update.Value.Type, local.Type) ||
                   BehavioralScalarExpressionLowerer.SupportsCompoundShift(update, hasRangeProof: true)) ||
                 update.InConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
                 update.OutConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false })
            return false;
        symbol = local;
        storage = target;
        return true;
    }

    // Called after the catalog has established a built-in integral conversion.
    // The range describes the operand's value; the lowerer still evaluates it.
    internal static bool IsCheckedConversionRangeSafe(IConversionOperation conversion, BehavioralScalarType destination,
        IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions = null)
    {
        if (!conversion.IsChecked || TryPromotedRange(conversion.Operand, allowLiteral: true,
                compilation: conversion.SemanticModel?.Compilation, ownedExpressions: ownedExpressions) is not { } range)
            return false;
        var domain = IntegralDomain(destination);
        return range.Min >= domain.Min && range.Max <= domain.Max;
    }

    private static BigInteger? IntegralConstant(IOperation operation) =>
        operation.ConstantValue is { HasValue: true, Value: var constant } ? constant switch
    {
        sbyte value => value, byte value => value, short value => value, ushort value => value,
        char value => (int)value, int value => value, uint value => value, long value => value, ulong value => value,
        _ => null
    } : null;

    private static (BigInteger Min, BigInteger Max)? TryPromotedRange(IOperation operation, bool allowLiteral = false,
        Compilation? compilation = null, IReadOnlyDictionary<IMethodSymbol, IOperation>? ownedExpressions = null)
    {
        if (RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } target ||
            target.Width is not (32 or 64) && !(allowLiteral && target.Width is 8 or 16)) return null;
        int remaining = 128;
        int shiftResidues = 256;
        int bitwiseBudget = 65_536;
        int shapeBudget = 2048;
        Dictionary<IParameterSymbol, (BigInteger Min, BigInteger Max)?>? formals = null;
        Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>? locals = null;
        var activeHelpers = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        bool helperCycle = false;
        var provenRange = Operand(operation, 0);
        return helperCycle ? null : provenRange;

        (BigInteger Min, BigInteger Max)? Operand(IOperation value, int depth)
        {
            while (value is IParenthesizedOperation group) value = group.Operand;
            if (RoslynBehavioralScalarBuilder.ScalarType(value.Type) is not { IsBoolean: false } valueType)
                return null;
            var domain = IntegralDomain(valueType);
            if ((depth != 0 || allowLiteral) && value.ConstantValue.HasValue)
            {
                return IntegralConstant(value) is { } n && n >= domain.Min && n <= domain.Max ? (n, n) : null;
            }
            if (OwnedConstantLookup.TryEmptyArrayQuery(value, out int emptyShapeValue))
                return (emptyShapeValue, emptyShapeValue);
            // This proof has no SSA table map. The binders therefore require
            // the allocation itself as receiver and validate every initializer.
            if (value is IPropertyReferenceOperation property &&
                OwnedConstantLookup.TryBindLength(property, null, out int size))
                return (size, size);
            if (value is IInvocationOperation dimension &&
                OwnedConstantLookup.TryBindDimension(dimension, null, out int extent))
                return (extent, extent);
            // Prove the interval only. Lowering still evaluates every dimension
            // in source order, including axes outside the requested one.
            if (value is IPropertyReferenceOperation or IInvocationOperation &&
                OwnedConstantLookup.TryBoundedShapeRange(value, ref shapeBudget, CancellationToken.None,
                    out var shape, depth, correlate: false, allowLocalReceiver: false))
                return shape;
            if (value is IParameterReferenceOperation { Parameter.RefKind: RefKind.None } formal)
                return formals is not null && formals.TryGetValue(formal.Parameter, out var bound) ? bound ?? domain : domain;
            if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local)
                return locals is null ? domain : locals.GetValueOrDefault(local.Local);
            if (value is IInvocationOperation invocation)
                return HelperRange(invocation, depth);
            if (value is IConditionalOperation { IsRef: false, WhenFalse: { } no } choice &&
                BehavioralScalarExpressionLowerer.ConditionalArmsMatch(choice) &&
                choice.Condition.Type?.SpecialType == SpecialType.System_Boolean)
            {
                if (depth > 8 || --remaining < 0) return null;
                var yesRange = Operand(choice.WhenTrue, depth + 1) ?? domain;
                var noRange = Operand(no, depth + 1) ?? domain;
                return (BigInteger.Min(yesRange.Min, noRange.Min), BigInteger.Max(yesRange.Max, noRange.Max));
            }
            if (value is ISwitchExpressionOperation selection &&
                selection.Arms.Length is >= 2 and <= 5 &&
                selection.Arms[^1] is { Pattern: IDiscardPatternOperation, Guard: null } &&
                selection.Arms.All(arm => arm.Locals.IsEmpty &&
                    SymbolEqualityComparer.Default.Equals(arm.Value.Type, selection.Type)))
            {
                if (depth > 8 || --remaining < 0) return null;
                // Include every arm, even if a pattern or guard is currently
                // known to be false. Admission separately validates patterns,
                // selector and guard effects, and every arm's operations.
                var result = Operand(selection.Arms[0].Value, depth + 1) ?? domain;
                foreach (var arm in selection.Arms.Skip(1))
                {
                    var range = Operand(arm.Value, depth + 1) ?? domain;
                    result = (BigInteger.Min(result.Min, range.Min), BigInteger.Max(result.Max, range.Max));
                }
                return result;
            }
            if (value is IBinaryOperation shift && BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift))
            {
                if (depth > 8 || --remaining < 0) return null;
                var input = Operand(shift.LeftOperand, depth + 1) ?? domain;
                var count = Operand(shift.RightOperand, depth + 1) ?? (int.MinValue, int.MaxValue);
                return OwnedConstantLookup.TryShiftRange(shift.OperatorKind, input, count, valueType,
                    ref shiftResidues, CancellationToken.None, out var shifted) ? shifted : null;
            }
            if (value is IBinaryOperation division &&
                (TryUnsignedPowerOfTwoDivisor(division, out _) ||
                 TrySignedPowerOfTwoDivisor(division, true, out _) ||
                 IsSafeConstantDivisionOrRemainder(division) ||
                 IsSafeCheckedConstantDivisionOrRemainder(division) ||
                 IsSignedNegativeUnitDivisionOrRemainder(division)) &&
                IntegralConstant(division.RightOperand) is { } divisor)
            {
                if (depth > 8 || --remaining < 0) return null;
                var dividend = Operand(division.LeftOperand, depth + 1) ?? domain;
                if (divisor == -BigInteger.One && dividend.Min == domain.Min)
                    return null;
                if (division.OperatorKind == BinaryOperatorKind.Divide)
                {
                    // BigInteger division truncates toward zero, as C# does.
                    BigInteger a = dividend.Min / divisor, b = dividend.Max / divisor;
                    return (BigInteger.Min(a, b), BigInteger.Max(a, b));
                }
                return ConstantRemainderBounds(dividend, BigInteger.Abs(divisor));
            }
            if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } bitwise)
            {
                if (depth > 8 || --remaining < 0 ||
                    !SymbolEqualityComparer.Default.Equals(bitwise.LeftOperand.Type, value.Type) ||
                    !SymbolEqualityComparer.Default.Equals(bitwise.RightOperand.Type, value.Type))
                    return null;
                var left = Operand(bitwise.LeftOperand, depth + 1) ?? domain;
                var right = Operand(bitwise.RightOperand, depth + 1) ?? domain;
                return OwnedConstantLookup.TryTypedBitwiseRange(bitwise.OperatorKind, left, right, valueType,
                    ref bitwiseBudget, CancellationToken.None, out var bits) ? bits : null;
            }
            if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: UnaryOperatorKind.Plus or UnaryOperatorKind.BitwiseNegation } unary)
            {
                if (depth > 8 || --remaining < 0 ||
                    !SymbolEqualityComparer.Default.Equals(unary.Operand.Type, value.Type))
                    return null;
                var range = Operand(unary.Operand, depth + 1) ?? domain;
                if (unary.OperatorKind == UnaryOperatorKind.Plus) return range;
                BigInteger complementBase = valueType.IsSigned ? -BigInteger.One : domain.Max;
                return (complementBase - range.Max, complementBase - range.Min);
            }
            if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: UnaryOperatorKind.Minus } negate)
            {
                if (depth > 8 || --remaining < 0 || !valueType.IsSigned ||
                    !SymbolEqualityComparer.Default.Equals(negate.Operand.Type, value.Type) ||
                    Operand(negate.Operand, depth + 1) is not { } range ||
                    range.Min == domain.Min) return null;
                return (-range.Max, -range.Min);
            }
            if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } binary)
            {
                if (depth > 8 || --remaining < 0 ||
                    !SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, value.Type) ||
                    !SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, value.Type) ||
                    Operand(binary.LeftOperand, depth + 1) is not { } left ||
                    Operand(binary.RightOperand, depth + 1) is not { } right) return null;
                // The proof itself must not wrap, including UInt64 products.
                var (low, high) = ArithmeticBounds(binary.OperatorKind, left, right);
                return low >= domain.Min && high <= domain.Max ? (low, high) : null;
            }
            if (value is not IConversionOperation conversion || depth > 8 || --remaining < 0 ||
                !BehavioralScalarOperationRules.TryGetIntegralConversionShape(conversion, out var source, out _, out _))
                return null;

            // Classify the Roslyn conversion without invoking admission again.
            // The same proof budget covers the inner expression and all casts.
            var sourceDomain = IntegralDomain(source);
            var operandRange = Operand(conversion.Operand, depth + 1) ?? sourceDomain;
            return operandRange.Min >= domain.Min && operandRange.Max <= domain.Max ? operandRange : null;
        }

        (BigInteger Min, BigInteger Max)? HelperRange(IInvocationOperation call, int depth)
        {
            if (depth > 8 || --remaining < 0 || !TryResolveRangeHelper(call, out var method))
                return null;
            var signature = call.TargetMethod;
            if (activeHelpers.Contains(method))
            {
                helperCycle = true;
                return null;
            }

            var declaration = method.DeclaringSyntaxReferences[0];
            IOperation? expression;
            if (ownedExpressions is not null)
            {
                if (!ownedExpressions.TryGetValue(method, out expression)) return null;
            }
            else
            {
                if (compilation is null || !compilation.ContainsSyntaxTree(declaration.SyntaxTree) ||
                    !SymbolEqualityComparer.Default.Equals(compilation.Assembly, method.ContainingAssembly))
                    return null;
                var model = compilation.GetSemanticModel(declaration.SyntaxTree);
                if (declaration.GetSyntax() is not MethodDeclarationSyntax syntax ||
                    !SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(syntax), method) ||
                    model.GetOperation(syntax) is not IMethodBodyOperation body)
                    return null;
                expression = OwnedScalarExpressions.SubstitutionBody(body.BlockBody ?? body.ExpressionBody, method);
            }
            if (expression is null) return null;

            var bindings = new Dictionary<IParameterSymbol, (BigInteger Min, BigInteger Max)?>(SymbolEqualityComparer.Default);
            foreach (var argument in call.Arguments)
            {
                if (argument.Parameter is not { RefKind: RefKind.None } parameter ||
                    (argument.ArgumentKind != ArgumentKind.Explicit &&
                     (method.MethodKind != MethodKind.LocalFunction && signature.MethodKind != MethodKind.DelegateInvoke ||
                      !ImmediateStaticDelegate.IsLiteralDefaultArgument(argument))) ||
                    (uint)parameter.Ordinal >= (uint)signature.Parameters.Length ||
                    !SymbolEqualityComparer.Default.Equals(parameter, signature.Parameters[parameter.Ordinal]) ||
                    !SymbolEqualityComparer.Default.Equals(argument.Value.Type, parameter.Type) ||
                    RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is not { } type)
                    return null;
                // Boolean formals can select a branch. Both branches are considered,
                // so no integral interval is needed for the boolean argument.
                (BigInteger Min, BigInteger Max)? range = type.IsBoolean
                    ? null : Operand(argument.Value, depth + 1) ?? IntegralDomain(type);
                if (!bindings.TryAdd(method.Parameters[parameter.Ordinal], range)) return null;
            }
            var callerFormals = formals;
            var callerLocals = locals;
            activeHelpers.Add(method);
            formals = bindings;
            locals = null;
            try
            {
                return expression is IBlockOperation block
                    ? BlockRange(block, method, depth + 1)
                    : HelperValueRange(expression, method.ReturnType, depth + 1);
            }
            finally
            {
                formals = callerFormals;
                locals = callerLocals;
                activeHelpers.Remove(method);
            }
        }

        // Some parts of an expression (such as a condition) need no interval,
        // but their reads must still be valid in the current helper frame.
        bool CanReadHelperValue(IOperation value) =>
            OwnedScalarExpressions.Total(value, call => TryResolveRangeHelper(call, out _)) &&
            !value.DescendantsAndSelf().Any(op => op is IInvalidOperation ||
                op is ILocalReferenceOperation reference && locals is not null &&
                !locals.GetValueOrDefault(reference.Local).HasValue);

        (BigInteger Min, BigInteger Max)? HelperValueRange(IOperation value, ITypeSymbol type, int depth) =>
            SymbolEqualityComparer.Default.Equals(value.Type, type) && CanReadHelperValue(value)
                ? Operand(value, depth) : null;

        (BigInteger Min, BigInteger Max)? BlockRange(IBlockOperation block, IMethodSymbol method, int depth)
        {
            if (depth > 8 || block.Operations.IsDefaultOrEmpty ||
                block.Operations.Length > OwnedScalarExpressions.MaxLocalSteps + 1)
                return null;

            var frame = new Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>(SymbolEqualityComparer.Default);
            locals = frame;
            int localSteps = OwnedScalarExpressions.MaxLocalSteps;
            for (int i = 0; i < block.Operations.Length; i++)
            {
                var statement = block.Operations[i];
                int planBudget = localSteps;
                if (i == block.Operations.Length - 1 &&
                    statement is IReturnOperation { ReturnedValue: { } result })
                    return HelperValueRange(result, method.ReturnType, depth);
                if (statement is IConditionalOperation guard && OwnedScalarExpressions.IsReturnGuard(guard) ||
                    statement is IBlockOperation lexical && OwnedScalarExpressions.IsScopedReturnGuard(lexical) ||
                    statement is ISwitchOperation dispatch && OwnedScalarExpressions.HasSwitchReturn(dispatch))
                {
                    var plan = OwnedScalarExpressions.PlanGuardSequence(block, i, method,
                        new(frame.Keys, SymbolEqualityComparer.Default), ref planBudget);
                    return plan is null ? null : ReturnRange(plan, depth);
                }
                if (i == block.Operations.Length - 1) return null;
                OwnedScalarExpressions.LocalStep? step = statement switch
                {
                    IConditionalOperation branch =>
                        OwnedScalarExpressions.PlanChoice(branch, method, ref planBudget) is { } choice
                            ? new(statement, Nested: choice) : null,
                    IBlockOperation scope =>
                        OwnedScalarExpressions.PlanLocalScope(scope, method,
                            new(frame.Keys, SymbolEqualityComparer.Default), ref planBudget) is { } steps
                            ? new(statement, Scope: steps) : null,
                    ISwitchOperation selection =>
                        OwnedScalarExpressions.PlanSwitch(selection, method,
                            new(frame.Keys, SymbolEqualityComparer.Default), ref planBudget, 1) is { } plan
                            ? new(statement, Switch: plan) : null,
                    IExpressionStatementOperation expression => new(expression.Operation),
                    _ => new(statement)
                };
                if (step is null || !ApplyStep(step, depth)) return null;
            }
            return null;

            (BigInteger Min, BigInteger Max)? ReturnRange(OwnedScalarExpressions.ReturnTree node, int stepDepth)
            {
                if (stepDepth > 8 || --remaining < 0) return null;
                var parent = locals!;
                locals = new(parent, SymbolEqualityComparer.Default);
                try
                {
                    (BigInteger Min, BigInteger Max)? exits = null;
                    if (node.ContinuingArm is { } continuing)
                    {
                        if (ForkPartial(continuing, stepDepth + 1, out exits) is not { } child) return null;
                        Project(child);
                    }
                    // Continuation statements precede entry into the suffix's own block.
                    if (!ApplySteps(node.AfterBranch, stepDepth) || !ApplySteps(node.Prefix, stepDepth)) return null;

                    (BigInteger Min, BigInteger Max)? result;
                    if (node.ScopedContinuation is { } scope)
                    {
                        if (ForkPartial(scope.Body, stepDepth + 1, out var scopedExits) is not { } child)
                            return null;
                        exits = Hull(exits, scopedExits);
                        Project(child);
                        if (!ApplySteps(scope.AfterBlock, stepDepth)) return null;
                        result = ReturnRange(scope.Suffix, stepDepth + 1);
                    }
                    else if (node.ScopedReturn is { } scopedReturn)
                    {
                        result = ReturnRange(scopedReturn, stepDepth + 1);
                    }
                    else if (node.Switch is { } dispatch)
                    {
                        if (!SwitchRange(dispatch.Plan, stepDepth, out var switchReturns, out var continuingFrame))
                            return null;
                        if (dispatch.Suffix is null)
                            return continuingFrame is null && switchReturns is not null ? Hull(exits, switchReturns) : null;
                        if (continuingFrame is null) return null;
                        exits = Hull(exits, switchReturns);
                        Project(continuingFrame);
                        result = ReturnRange(dispatch.Suffix, stepDepth + 1);
                    }
                    else if (node.Join is not null || node.Yes is not null || node.No is not null)
                    {
                        if (node.Value is not IConditionalOperation guard || !CanReadHelperValue(guard.Condition))
                            return null;
                        if (node.Join is { } join)
                        {
                            if (ForkPartial(join.Left, stepDepth + 1, out var leftExits) is not { } left ||
                                ForkPartial(join.Right, stepDepth + 1, out var rightExits) is not { } right)
                                return null;
                            exits = Hull(exits, Hull(leftExits, rightExits));
                            Merge(left, right);
                            result = ReturnRange(join.Suffix, stepDepth + 1);
                        }
                        else
                        {
                            if (node.Yes is null || node.No is null ||
                                ReturnRange(node.Yes, stepDepth + 1) is not { } yes ||
                                ReturnRange(node.No, stepDepth + 1) is not { } no)
                                return null;
                            result = Hull(yes, no);
                        }
                    }
                    else
                    {
                        result = HelperValueRange(node.Value, method.ReturnType, stepDepth);
                    }
                    // An unproved continuation must never be treated as an absent exit.
                    return result is null ? null : Hull(exits, result);
                }
                finally
                {
                    locals = parent;
                }
            }

            Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>? ForkPartial(
                OwnedScalarExpressions.PartialArm arm, int stepDepth, out (BigInteger Min, BigInteger Max)? exits)
            {
                exits = null;
                if (stepDepth > 8) return null;
                var parent = locals!;
                var child = new Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>(parent,
                    SymbolEqualityComparer.Default);
                locals = child;
                try
                {
                    foreach (var branch in arm.Exits)
                    {
                        if (--remaining < 0 || !ApplySteps(branch.Before, stepDepth)) return null;
                        switch (branch)
                        {
                            case OwnedScalarExpressions.PartialScope scope:
                                if (ForkPartial(scope.Body, stepDepth + 1, out var scopeExits) is not { } scoped)
                                    return null;
                                exits = Hull(exits, scopeExits);
                                Project(scoped);
                                break;
                            case OwnedScalarExpressions.NestedJoin join:
                                if (!CanReadHelperValue(join.Guard.Condition) ||
                                    ForkPartial(join.Left, stepDepth + 1, out var leftExits) is not { } left ||
                                    ForkPartial(join.Right, stepDepth + 1, out var rightExits) is not { } right)
                                    return null;
                                exits = Hull(exits, Hull(leftExits, rightExits));
                                Merge(left, right);
                                break;
                            case OwnedScalarExpressions.PartialExit exit:
                                if (!CanReadHelperValue(exit.Guard.Condition) ||
                                    ReturnRange(exit.Result, stepDepth + 1) is not { } returned ||
                                    ForkPartial(exit.Continuing, stepDepth + 1, out var nestedExits) is not { } continuing)
                                    return null;
                                exits = Hull(Hull(exits, returned), nestedExits);
                                Project(continuing);
                                break;
                            case OwnedScalarExpressions.PartialSwitch dispatch:
                                if (!SwitchRange(dispatch.Plan, stepDepth + 1, out var switchReturns,
                                        out var continuingFrame) || continuingFrame is null)
                                    return null;
                                exits = Hull(exits, switchReturns);
                                Project(continuingFrame);
                                break;
                            default:
                                return null;
                        }
                    }
                    return ApplySteps(arm.Tail, stepDepth) ? child : null;
                }
                finally
                {
                    locals = parent;
                }
            }

            bool SwitchRange(OwnedScalarExpressions.LocalSwitch plan, int stepDepth,
                out (BigInteger Min, BigInteger Max)? returns,
                out Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>? continuing)
            {
                returns = null;
                continuing = null;
                if (stepDepth > 8 || --remaining < 0 || !CanReadHelperValue(plan.Selection.Value))
                    return false;

                var incoming = locals!;
                var breakFrames = new List<Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>>();
                // Without a default, the selector can miss all the labels.
                if (!plan.Arms.Any(arm => arm.Section.HasDefault)) breakFrames.Add(incoming);
                foreach (var (section, body) in plan.Arms)
                {
                    if (--remaining < 0 || section.Labels.Any(label => !CanReadHelperValue(label)) ||
                        !SectionRange(body, stepDepth + 1, breakFrames, ref returns, out var sectionFrame))
                        return false;
                    switch (section.Exit)
                    {
                        case IBranchOperation { BranchKind: BranchKind.Break } branch
                            when sectionFrame is not null &&
                                SymbolEqualityComparer.Default.Equals(branch.Target, plan.Selection.ExitLabel):
                            breakFrames.Add(sectionFrame);
                            break;
                        case IReturnOperation { ReturnedValue: { } value } when sectionFrame is not null:
                            if (SectionValueRange(sectionFrame, value, stepDepth + 1) is not { } range)
                                return false;
                            returns = Hull(returns, range);
                            break;
                        case IConditionalOperation or IBlockOperation or ISwitchOperation when sectionFrame is null:
                            // The section body has already accounted for every exit of this tail.
                            break;
                        default:
                            return false;
                    }
                }
                if (breakFrames.Count == 0) return true;

                // Only outer symbols from continuing paths reach the common suffix.
                continuing = new(SymbolEqualityComparer.Default);
                foreach (var local in incoming.Keys)
                {
                    var range = breakFrames[0][local];
                    for (int i = 1; i < breakFrames.Count && range is not null; i++)
                        range = breakFrames[i][local] is { } next ? Hull(range, next) : null;
                    continuing.Add(local, range);
                }
                return true;
            }

            bool SectionRange(OwnedScalarExpressions.SectionBody body, int stepDepth,
                List<Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>> breaks,
                ref (BigInteger Min, BigInteger Max)? returns,
                out Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>? continuing)
            {
                continuing = null;
                if (stepDepth > 8) return false;
                var parent = locals!;
                locals = new(parent, SymbolEqualityComparer.Default);
                try
                {
                    foreach (var point in body.Breaks)
                    {
                        if (--remaining < 0 ||
                            ForkPartial(point.Prefix, stepDepth, out var prefixReturns) is not { } prefix)
                            return false;
                        returns = Hull(returns, prefixReturns);
                        locals = prefix;
                        switch (point)
                        {
                            case OwnedScalarExpressions.BreakPoint direct:
                                if (!CanReadHelperValue(direct.Guard.Condition) ||
                                    Fork(direct.Taken, stepDepth + 1) is not { } taken ||
                                    Fork(direct.Continuing, stepDepth + 1) is not { } next)
                                    return false;
                                breaks.Add(taken);
                                Project(next);
                                break;
                            case OwnedScalarExpressions.NestedBreakPoint nested:
                                if (!CanReadHelperValue(nested.Guard.Condition) ||
                                    !SectionRange(nested.Yes, stepDepth + 1, breaks, ref returns, out var yes) ||
                                    !SectionRange(nested.No, stepDepth + 1, breaks, ref returns, out var no))
                                    return false;
                                if (yes is not null && no is not null) Merge(yes, no);
                                else if ((yes ?? no) is { } onePath) Project(onePath);
                                else return !body.CanContinue;
                                break;
                            case OwnedScalarExpressions.ScopedSectionPoint scoped:
                                if (!SectionRange(scoped.Body, stepDepth + 1, breaks, ref returns, out var scope))
                                    return false;
                                if (scope is null) return !body.CanContinue;
                                Project(scope);
                                break;
                            case OwnedScalarExpressions.NestedSwitchPoint dispatch:
                                // Its break edges leave only the inner switch.
                                if (!SwitchRange(dispatch.Plan, stepDepth + 1, out var switchReturns,
                                        out var innerContinuation))
                                    return false;
                                returns = Hull(returns, switchReturns);
                                if (innerContinuation is null) return !body.CanContinue;
                                Project(innerContinuation);
                                break;
                            default:
                                return false;
                        }
                    }

                    if (ForkPartial(body.Tail, stepDepth, out var tailReturns) is not { } tail)
                        return false;
                    returns = Hull(returns, tailReturns);
                    if (body.EndsInBreak)
                    {
                        breaks.Add(tail);
                        return true;
                    }
                    if (body.ReturnedValue is { } value)
                    {
                        if (SectionValueRange(tail, value, stepDepth) is not { } range) return false;
                        returns = Hull(returns, range);
                        return true;
                    }
                    if (!body.CanContinue) return false;
                    continuing = tail;
                    return true;
                }
                finally
                {
                    locals = parent;
                }
            }

            (BigInteger Min, BigInteger Max)? SectionValueRange(
                Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?> frame, IOperation value, int stepDepth)
            {
                var parent = locals;
                locals = frame;
                try
                {
                    return HelperValueRange(value, method.ReturnType, stepDepth);
                }
                finally
                {
                    locals = parent;
                }
            }

            void Project(Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?> child)
            {
                var current = locals!;
                foreach (var (local, range) in child)
                    if (current.ContainsKey(local)) current[local] = range;
            }

            void Merge(Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?> left,
                Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?> right)
            {
                var current = locals!;
                foreach (var (local, onLeft) in left)
                    if (current.ContainsKey(local))
                        current[local] = onLeft is { } a && right[local] is { } b ? Hull(a, b) : null;
            }

            static (BigInteger Min, BigInteger Max)? Hull((BigInteger Min, BigInteger Max)? a,
                (BigInteger Min, BigInteger Max)? b) =>
                a is { } left && b is { } right
                    ? (BigInteger.Min(left.Min, right.Min), BigInteger.Max(left.Max, right.Max))
                    : a ?? b;

            bool ApplySteps(IReadOnlyList<OwnedScalarExpressions.LocalStep>? steps, int stepDepth)
            {
                if (steps is null) return true;
                foreach (var step in steps)
                    if (!ApplyStep(step, stepDepth)) return false;
                return true;
            }

            bool ApplyStep(OwnedScalarExpressions.LocalStep step, int stepDepth)
            {
                var current = locals!;
                if (stepDepth > 8 || --remaining < 0 || --localSteps < 0) return false;
                if (step.Nested is { } choice)
                {
                    if (choice.Targets.Any(local => !current.ContainsKey(local)) ||
                        !CanReadHelperValue(choice.Branch.Condition) ||
                        Fork(choice.Yes, stepDepth + 1) is not { } yes ||
                        Fork(choice.No, stepDepth + 1) is not { } no)
                        return false;

                    // An unchanged value comes from the incoming frame. A local
                    // without an assigned value on either path stays unreadable.
                    foreach (var target in choice.Targets)
                        current[target] = yes[target] is { } left && no[target] is { } right
                            ? (BigInteger.Min(left.Min, right.Min), BigInteger.Max(left.Max, right.Max))
                            : null;
                    return true;
                }
                if (step.Switch is { } dispatch)
                {
                    if (!SwitchRange(dispatch, stepDepth, out var switchReturns, out var continuingFrame) ||
                        switchReturns is not null || continuingFrame is null)
                        return false;
                    Project(continuingFrame);
                    return true;
                }
                if (step.Scope is { } scope)
                {
                    if (Fork(scope, stepDepth + 1) is not { } child) return false;
                    Project(child);
                    return true;
                }
                if (step.Operation is IVariableDeclarationGroupOperation
                    { Declarations: [{ Initializer: null, Declarators: var variables }] })
                {
                    if (variables.IsDefaultOrEmpty) return false;
                    // The statement debit covers the first declarator.
                    localSteps -= variables.Length - 1;
                    remaining -= variables.Length - 1;
                    if (localSteps < 0 || remaining < 0) return false;
                    foreach (var variable in variables)
                    {
                        var local = variable.Symbol;
                        if (local is not { RefKind: RefKind.None, IsConst: false } ||
                            !SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method) ||
                            RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { IsBoolean: false })
                            return false;

                        // A declaration reserves a symbol. Only a successful initializer
                        // or assignment publishes a value for subsequent reads.
                        (BigInteger Min, BigInteger Max)? range = null;
                        if (variable.Initializer is { Value: var initializer })
                        {
                            range = HelperValueRange(initializer, local.Type, stepDepth);
                            if (range is null) return false;
                        }
                        if (!current.TryAdd(local, range)) return false;
                    }
                    return true;
                }
                if (step.Operation is ICompoundAssignmentOperation update)
                    return ApplyCompound(update, stepDepth);
                if (step.Operation is IIncrementOrDecrementOperation { IsChecked: true } increment)
                {
                    if (OwnedScalarExpressions.UpdateTarget(increment, out bool checkedRangeProof) is not { } target ||
                        !checkedRangeProof || current.GetValueOrDefault(target.Local) is not { } previous ||
                        RoslynBehavioralScalarBuilder.ScalarType(target.Local.Type) is not { IsBoolean: false } storage)
                        return false;
                    int delta = increment.Kind == OperationKind.Increment ? 1 : -1;
                    var domain = IntegralDomain(storage);
                    var range = (Min: previous.Min + delta, Max: previous.Max + delta);
                    if (range.Min < domain.Min || range.Max > domain.Max) return false;
                    current[target.Local] = range;
                    return true;
                }
                if (step.Operation is not ISimpleAssignmentOperation
                    { IsRef: false, Target: ILocalReferenceOperation { Local: var targetLocal }, Value: var rhs } ||
                    !current.ContainsKey(targetLocal) ||
                    HelperValueRange(rhs, targetLocal.Type, stepDepth) is not { } assigned)
                    return false;
                current[targetLocal] = assigned;
                return true;
            }

            bool ApplyCompound(ICompoundAssignmentOperation update, int stepDepth)
            {
                var current = locals!;
                if (OwnedScalarExpressions.UpdateTarget(update, out bool checkedRangeProof) is not
                        { Local: { RefKind: RefKind.None, IsConst: false } local } target ||
                    !SymbolEqualityComparer.Default.Equals(local.Type, target.Type) ||
                    !SymbolEqualityComparer.Default.Equals(local.Type, update.Type) ||
                    current.GetValueOrDefault(local) is not { } previous ||
                    RoslynBehavioralScalarBuilder.ScalarType(local.Type) is not { IsBoolean: false } storage ||
                    RoslynBehavioralScalarBuilder.ScalarType(update.Value.Type) is not { IsBoolean: false } rightType ||
                    !CanReadHelperValue(update.Value))
                    return false;

                bool shift = BehavioralScalarExpressionLowerer.SupportsCompoundShift(update, checkedRangeProof);
                var promoted = storage;
                if (storage.Width is 8 or 16)
                {
                    if (!shift && !BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(update, checkedRangeProof))
                        return false;
                    promoted = rightType;
                }
                else if (storage.Width is not (32 or 64) ||
                         update.InConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
                         update.OutConversion is not { Exists: true, IsIdentity: true, IsUserDefined: false } ||
                         !shift && !SymbolEqualityComparer.Default.Equals(local.Type, update.Value.Type))
                    return false;

                // The old binding is still visible while evaluating the RHS.
                if (Operand(update.Value, stepDepth) is not { } right) return false;
                var domain = IntegralDomain(storage);
                var op = update.OperatorKind;
                (BigInteger Min, BigInteger Max) result;
                if (shift)
                {
                    if (!OwnedConstantLookup.TryShiftRange(op, previous, right, promoted,
                            ref shiftResidues, CancellationToken.None, out result))
                        return false;
                }
                else if (op is BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder)
                {
                    if (!IsRangeTrackedCompoundDivision(update) ||
                        IntegralConstant(update.Value) is not { } divisor || divisor.IsZero ||
                        divisor == -BigInteger.One && previous.Min == domain.Min)
                        return false;
                    if (op == BinaryOperatorKind.Divide)
                    {
                        BigInteger a = previous.Min / divisor, b = previous.Max / divisor;
                        result = (BigInteger.Min(a, b), BigInteger.Max(a, b));
                    }
                    else result = ConstantRemainderBounds(previous, BigInteger.Abs(divisor));
                }
                else if (op is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
                {
                    if (ReadsSameLocal(update.Value, local, storage))
                        result = op == BinaryOperatorKind.ExclusiveOr ? (BigInteger.Zero, BigInteger.Zero) : previous;
                    else if (!OwnedConstantLookup.TryTypedBitwiseRange(op, previous, right, promoted,
                                 ref bitwiseBudget, CancellationToken.None, out result))
                        return false;
                }
                else if (op is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply)
                {
                    result = ReadsSameLocal(update.Value, local, storage) ? op switch
                    {
                        BinaryOperatorKind.Subtract => (BigInteger.Zero, BigInteger.Zero),
                        BinaryOperatorKind.Multiply => SquareBounds(previous),
                        _ => ArithmeticBounds(op, previous, previous)
                    } : ArithmeticBounds(op, previous, right);
                }
                else return false;

                if (result.Min < domain.Min || result.Max > domain.Max)
                {
                    if (update.IsChecked) return false;
                    // Closing a narrow write after Int32 promotion keeps the same low bits,
                    // even if the intermediate unchecked Int32 operation also wraps.
                    result = TruncateInterval(result, storage, domain);
                }
                current[local] = result;
                return true;
            }

            Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>? Fork(
                IReadOnlyList<OwnedScalarExpressions.LocalStep> steps, int stepDepth)
            {
                var parent = locals!;
                var child = new Dictionary<ILocalSymbol, (BigInteger Min, BigInteger Max)?>(parent,
                    SymbolEqualityComparer.Default);
                locals = child;
                try
                {
                    return ApplySteps(steps, stepDepth) ? child : null;
                }
                finally
                {
                    locals = parent;
                }
            }
        }

        static bool TryResolveRangeHelper(IInvocationOperation call, out IMethodSymbol method)
        {
            bool immediate = ImmediateStaticDelegate.TryResolve(call, out var target);
            method = immediate ? target : call.TargetMethod;
            return (immediate || call.Instance is null) && method.IsStatic && !method.IsGenericMethod &&
                !method.IsVirtual && !method.IsAbstract && !method.IsExtern && !method.IsAsync &&
                !method.ReturnsByRef && !method.ReturnsByRefReadonly &&
                method.DeclaringSyntaxReferences.Length == 1 &&
                method.Parameters.Length == call.Arguments.Length && method.Parameters.Length <= 64 &&
                method.Parameters.All(parameter => parameter.RefKind == RefKind.None) &&
                SymbolEqualityComparer.Default.Equals(method.ReturnType, call.Type);
        }
    }

    private static (BigInteger Min, BigInteger Max) ConstantRemainderBounds(
        (BigInteger Min, BigInteger Max) dividend, BigInteger modulus)
    {
        if (dividend.Min >= 0) return Magnitude(dividend.Min, dividend.Max);
        if (dividend.Max <= 0)
        {
            var negative = Magnitude(-dividend.Max, -dividend.Min);
            return (-negative.Max, -negative.Min);
        }
        // The divisor's sign has no effect on a remainder. A crossing
        // interval includes zero and has a separate bound on each side.
        return (-BigInteger.Min(-dividend.Min, modulus - 1),
            BigInteger.Min(dividend.Max, modulus - 1));

        (BigInteger Min, BigInteger Max) Magnitude(BigInteger low, BigInteger high)
        {
            BigInteger first = BigInteger.DivRem(low, modulus, out var firstRemainder);
            BigInteger last = BigInteger.DivRem(high, modulus, out var lastRemainder);
            return first == last ? (firstRemainder, lastRemainder) : (BigInteger.Zero, modulus - 1);
        }
    }

    private static (BigInteger Min, BigInteger Max) ArithmeticBounds(BinaryOperatorKind kind,
        (BigInteger Min, BigInteger Max) a, (BigInteger Min, BigInteger Max) b)
    {
        if (kind == BinaryOperatorKind.Add) return (a.Min + b.Min, a.Max + b.Max);
        if (kind == BinaryOperatorKind.Subtract) return (a.Min - b.Max, a.Max - b.Min);
        if (kind != BinaryOperatorKind.Multiply) throw new ArgumentOutOfRangeException(nameof(kind));
        var p = a.Min * b.Min;
        var q = a.Min * b.Max;
        var r = a.Max * b.Min;
        var s = a.Max * b.Max;
        return (BigInteger.Min(BigInteger.Min(p, q), BigInteger.Min(r, s)),
            BigInteger.Max(BigInteger.Max(p, q), BigInteger.Max(r, s)));
    }

    private static (BigInteger Min, BigInteger Max) IntegralDomain(BehavioralScalarType type)
    {
        var limit = BigInteger.One << (type.Width - (type.IsSigned ? 1 : 0));
        return (type.IsSigned ? -limit : BigInteger.Zero, limit - 1);
    }

    internal static bool TryGetSafeCheckedArithmeticIdentity(IBinaryOperation operation, out bool resultIsZero)
    {
        resultIsZero = false;
        if (!operation.IsChecked || operation.OperatorMethod is not null || operation.IsLifted ||
            operation.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                BinaryOperatorKind.ExclusiveOr) || operation.LeftOperand.Type is null ||
            operation.RightOperand.Type is null || operation.Type is null ||
            !SymbolEqualityComparer.Default.Equals(operation.LeftOperand.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.RightOperand.Type, operation.Type) ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } ||
            operation.RightOperand.ConstantValue is not { HasValue: true, Value: { } constant })
            return false;
        bool zero = IsZero(constant);
        bool one = IsPositiveOne(constant);
        if (operation.OperatorKind == BinaryOperatorKind.Multiply)
        {
            if (!zero && !one) return false;
            resultIsZero = zero;
            return true;
        }
        if (!zero) return false;
        resultIsZero = operation.OperatorKind is BinaryOperatorKind.And;
        return true;
    }

    internal static bool TryGetSafeCheckedCompoundArithmeticIdentity(ICompoundAssignmentOperation operation,
        out bool resultIsZero)
    {
        resultIsZero = false;
        if (!operation.IsChecked || operation.OperatorMethod is not null || operation.IsLifted ||
            operation.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                BinaryOperatorKind.ExclusiveOr) || operation.Target.Type is null ||
            operation.Value.Type is null || operation.Type is null ||
            !SymbolEqualityComparer.Default.Equals(operation.Target.Type, operation.Type) ||
            !SymbolEqualityComparer.Default.Equals(operation.Value.Type, operation.Type) ||
            !operation.InConversion.IsIdentity || !operation.OutConversion.IsIdentity ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } ||
            operation.Value.ConstantValue is not { HasValue: true, Value: { } constant })
            return false;
        bool zero = IsZero(constant);
        bool one = IsPositiveOne(constant);
        if (operation.OperatorKind == BinaryOperatorKind.Multiply)
        {
            if (!zero && !one) return false;
            resultIsZero = zero;
            return true;
        }
        if (!zero) return false;
        resultIsZero = operation.OperatorKind is BinaryOperatorKind.And;
        return true;
    }

    internal static bool IsSafeCheckedUnaryIdentity(IUnaryOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind is (UnaryOperatorKind.Plus or UnaryOperatorKind.BitwiseNegation) &&
            operation.Operand.Type is not null && operation.Type is not null &&
            SymbolEqualityComparer.Default.Equals(operation.Operand.Type, operation.Type) &&
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is { IsBoolean: false };
    }

    internal static bool IsSafeCheckedBooleanBitwise(IBinaryOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind is (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) &&
            operation.LeftOperand.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.RightOperand.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.Type?.SpecialType == SpecialType.System_Boolean;
    }

    internal static bool IsSafeCheckedIntegralBitwise(IBinaryOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind is (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) &&
            operation.LeftOperand.Type is { } left && operation.RightOperand.Type is { } right &&
            operation.Type is { } result && SymbolEqualityComparer.Default.Equals(left, result) &&
            SymbolEqualityComparer.Default.Equals(right, result) &&
            RoslynBehavioralScalarBuilder.ScalarType(result) is { IsBoolean: false };
    }

    internal static bool IsScalarIdentityConversion(IConversionOperation operation) =>
        operation.OperatorMethod is null && operation.Conversion is { Exists: true, IsIdentity: true, IsUserDefined: false } &&
        operation.Operand.Type is { } source && operation.Type is { } destination &&
        SymbolEqualityComparer.Default.Equals(source, destination) &&
        RoslynBehavioralScalarBuilder.ScalarType(destination) is not null;

    // C# promotes the old storage value to Int32. A checked write may use
    // the ordinary truncate node only if every promoted result fits storage.
    internal static bool IsSafeCheckedNarrowUpdate(ICompoundAssignmentOperation update)
    {
        if (!update.IsChecked || update.OperatorMethod is not null || update.IsLifted ||
            update.Value.Type?.SpecialType != SpecialType.System_Int32 ||
            !SymbolEqualityComparer.Default.Equals(update.Type, update.Target.Type) ||
            update.InConversion is not { Exists: true, IsNumeric: true, IsUserDefined: false } ||
            update.OutConversion is not { Exists: true, IsNumeric: true, IsUserDefined: false } ||
            RoslynBehavioralScalarBuilder.ScalarType(update.Target.Type) is not
                { IsBoolean: false, Width: 8 or 16 } target) return false;

        // Arithmetic right shift preserves the signed range. Zero extension
        // also makes logical right shift and AND safe for any Int32 RHS.
        if (update.OperatorKind == BinaryOperatorKind.RightShift ||
            !target.IsSigned && update.OperatorKind is (BinaryOperatorKind.UnsignedRightShift or BinaryOperatorKind.And))
            return true;
        if (update.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
        {
            // Both inputs are extensions of a value representable in storage.
            // Bitwise operations preserve those repeated sign bits or zeroes.
            // This proof never evaluates the RHS or changes the target read.
            var storage = IntegralDomain(target);
            if (update.Value.ConstantValue is { HasValue: true, Value: int bits })
                return bits >= storage.Min && bits <= storage.Max;
            return TryPromotedRange(update.Value) is { } rhs &&
                rhs.Min >= storage.Min && rhs.Max <= storage.Max;
        }
        if (update.Value.ConstantValue is not { HasValue: true, Value: int value }) return false;
        return update.OperatorKind switch
        {
            BinaryOperatorKind.LeftShift => (value & 31) == 0,
            BinaryOperatorKind.UnsignedRightShift => (value & 31) == 0 || (value & 31) >= 33 - target.Width,
            BinaryOperatorKind.Add or BinaryOperatorKind.Subtract => value == 0,
            BinaryOperatorKind.Multiply => value is 0 or 1,
            _ => false
        };
    }

    internal static bool IsSafeCheckedIntegralCompoundBitwise(ICompoundAssignmentOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind is (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) &&
            operation.InConversion.IsIdentity && operation.OutConversion.IsIdentity &&
            operation.Target.Type is { } targetType && operation.Value.Type is { } valueType && operation.Type is { } resultType &&
            SymbolEqualityComparer.Default.Equals(targetType, valueType) &&
            SymbolEqualityComparer.Default.Equals(targetType, resultType) &&
            RoslynBehavioralScalarBuilder.ScalarType(targetType) is { IsBoolean: false };
    }

    internal static bool IsSafeCheckedComparison(IBinaryOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind is (BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or
                BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan or
                BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual) &&
            operation.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.LeftOperand.Type is { } leftType && operation.RightOperand.Type is { } rightType &&
            SymbolEqualityComparer.Default.Equals(leftType, rightType) &&
            (operation.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals ||
                leftType.SpecialType != SpecialType.System_Boolean) &&
            RoslynBehavioralScalarBuilder.ScalarType(leftType) is not null;
    }

    internal static bool IsSafeCheckedBooleanNot(IUnaryOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind == UnaryOperatorKind.Not &&
            operation.Operand.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.Type?.SpecialType == SpecialType.System_Boolean;
    }

    internal static bool IsSafeCheckedBooleanCompoundBitwise(ICompoundAssignmentOperation operation)
    {
        return operation.IsChecked && operation.OperatorMethod is null && !operation.IsLifted &&
            operation.OperatorKind is (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) &&
            operation.Target.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.Value.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.Type?.SpecialType == SpecialType.System_Boolean &&
            operation.InConversion is { Exists: true, IsIdentity: true, IsUserDefined: false } &&
            operation.OutConversion is { Exists: true, IsIdentity: true, IsUserDefined: false };
    }

    public static bool IsPureShortCircuitBoolean(IOperation? operation, bool behavioral = false)
    {
        const int MaxDepth = 64;
        while (operation is IParenthesizedOperation parenthesized)
            operation = parenthesized.Operand;
        return operation is IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr,
                OperatorMethod: null,
                IsChecked: false,
                Type.SpecialType: SpecialType.System_Boolean
            } root && IsPureBooleanValue(root, 0);

        bool IsPureBooleanValue(IOperation value, int depth)
        {
            if (depth > MaxDepth) return false;
            while (value is IParenthesizedOperation parenthesized)
                value = parenthesized.Operand;
            if (value.Type?.SpecialType != SpecialType.System_Boolean) return false;
            return value switch
            {
                ISwitchExpressionOperation selection when behavioral =>
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarSwitch(selection),
                IIsPatternOperation match when behavioral =>
                    IsPureScalarValue(match.Value, depth + 1) &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarPattern(match),
                IDefaultValueOperation when behavioral => true,
                IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
                ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
                ILiteralOperation { ConstantValue.HasValue: true } => true,
                IFieldReferenceOperation { Field.IsConst: true, Field.HasConstantValue: true,
                    Instance: null } => true,
                IConditionalOperation choice => IsPureConditionalValue(choice, depth),
                IConversionOperation { OperatorMethod: null, IsChecked: false, Conversion: { Exists: true, IsUserDefined: false, IsIdentity: true },
                    Operand: { } operand } => IsPureBooleanValue(operand, depth + 1),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                    IsChecked: false, IsLifted: false, Operand: { } operand } => IsPureBooleanValue(operand, depth + 1),
                IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr or
                        BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                    LeftOperand: { } left, RightOperand: { } right } =>
                    IsPureBooleanValue(left, depth + 1) && IsPureBooleanValue(right, depth + 1),
                IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or
                        BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or
                        BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual,
                    LeftOperand: { } left, RightOperand: { } right } comparison =>
                    comparison.Type?.SpecialType == SpecialType.System_Boolean &&
                    SymbolEqualityComparer.Default.Equals(left.Type, right.Type) &&
                    IsPureScalarValue(left, depth + 1) && IsPureScalarValue(right, depth + 1),
                _ => false
            };
        }

        // Select may evaluate a skipped operand. Every intermediate must be
        // effect-free and total, including the dividend and the shift count.
        bool IsPureScalarValue(IOperation value, int depth)
        {
            if (depth > MaxDepth) return false;
            while (value is IParenthesizedOperation parenthesized)
                value = parenthesized.Operand;
            if (!IsScalar(value.Type)) return false;
            if (value is IConditionalOperation choice)
                return IsPureConditionalValue(choice, depth);
            if (value is IConversionOperation conversion &&
                (IsScalarIdentityConversion(conversion) ||
                 BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out _, out _, out _)))
                return IsPureScalarValue(conversion.Operand, depth + 1);
            if (value.Type?.SpecialType == SpecialType.System_Boolean)
                return IsPureBooleanValue(value, depth);
            if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false } unary &&
                SymbolEqualityComparer.Default.Equals(unary.Operand.Type, unary.Type) &&
                RoslynBehavioralScalarBuilder.ScalarType(unary.Type) is { IsBoolean: false, Width: 32 or 64 } &&
                (IsSafeCheckedUnaryIdentity(unary) || IsSafeCheckedNegation(unary) || !unary.IsChecked &&
                    unary.OperatorKind is (UnaryOperatorKind.Plus or UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation)))
                return IsPureScalarValue(unary.Operand, depth + 1);
            if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false } binary &&
                RoslynBehavioralScalarBuilder.ScalarType(binary.Type) is { IsBoolean: false })
            {
                if (TryUnsignedPowerOfTwoDivisor(binary, out _) || TrySignedPowerOfTwoOrNegativeDivisor(binary, out _) ||
                    IsSafeConstantDivisionOrRemainder(binary) ||
                    IsSafeCheckedConstantDivisionOrRemainder(binary))
                    return IsPureScalarValue(binary.LeftOperand, depth + 1);

                bool exactArithmetic = !binary.IsChecked &&
                    binary.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                        BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                        BinaryOperatorKind.ExclusiveOr) &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) &&
                    SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type);
                if (exactArithmetic || IsSafeCheckedIntegralBitwise(binary) || IsSafeCheckedPromotedArithmetic(binary) ||
                    BehavioralScalarExpressionLowerer.SupportsShiftExpression(binary))
                    return IsPureScalarValue(binary.LeftOperand, depth + 1) &&
                        IsPureScalarValue(binary.RightOperand, depth + 1);
            }
            return value switch
            {
                ISwitchExpressionOperation selection when behavioral =>
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarSwitch(selection),
                IDefaultValueOperation when behavioral => true,
                IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
                ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
                ILiteralOperation { ConstantValue.HasValue: true } => true,
                IFieldReferenceOperation { Field.IsConst: true, Field.HasConstantValue: true,
                    Instance: null } => true,
                _ => false
            };
        }

        bool IsPureConditionalValue(IConditionalOperation choice, int depth)
        {
            if (choice.IsRef || choice.WhenFalse is not { } whenFalse ||
                !BehavioralScalarExpressionLowerer.ConditionalArmsMatch(choice) ||
                !IsPureBooleanValue(choice.Condition, depth + 1))
                return false;
            return choice.Type?.SpecialType == SpecialType.System_Boolean
                ? IsPureBooleanValue(choice.WhenTrue, depth + 1) && IsPureBooleanValue(whenFalse, depth + 1)
                : IsPureScalarValue(choice.WhenTrue, depth + 1) && IsPureScalarValue(whenFalse, depth + 1);
        }
    }

    public static bool TryGetPrunedConstantShortCircuit(IOperation? operation,
        out IBinaryOperation binary, out bool result)
    {
        while (operation is IParenthesizedOperation parenthesized)
            operation = parenthesized.Operand;
        if (operation is IBinaryOperation candidate && candidate.OperatorMethod is null &&
            !candidate.IsChecked && !candidate.IsLifted && candidate.Type?.SpecialType == SpecialType.System_Boolean &&
            candidate.LeftOperand.Type?.SpecialType == SpecialType.System_Boolean &&
            candidate.RightOperand.Type?.SpecialType == SpecialType.System_Boolean &&
            (candidate.OperatorKind == BinaryOperatorKind.ConditionalAnd &&
             candidate.LeftOperand.ConstantValue is { HasValue: true, Value: false } ||
             candidate.OperatorKind == BinaryOperatorKind.ConditionalOr &&
             candidate.LeftOperand.ConstantValue is { HasValue: true, Value: true }))
        {
            binary = candidate;
            result = candidate.OperatorKind == BinaryOperatorKind.ConditionalOr;
            return true;
        }
        binary = null!;
        result = false;
        return false;
    }

    public static bool IsConditionalSelector(IOperation? operation, bool behavioral = false)
    {
        while (operation is IParenthesizedOperation parenthesized)
            operation = parenthesized.Operand;
        if (operation?.Type?.SpecialType != SpecialType.System_Boolean)
            return false;

        if (behavioral && operation is ISwitchExpressionOperation selection)
            return Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarSwitch(selection);
        if (behavioral && operation is IIsPatternOperation match)
            return Behavioral.BehavioralScalarExpressionLowerer.SupportsScalarPattern(match);

        if (operation is IBinaryOperation binary)
        {
            if (binary.OperatorMethod is not null || binary.IsChecked || binary.IsLifted)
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
                    IsConditionalSelector(binary.LeftOperand, behavioral) && IsConditionalSelector(binary.RightOperand, behavioral);
            return false;
        }

        if (operation is IUnaryOperation unary)
            return unary.OperatorKind == UnaryOperatorKind.Not && unary.OperatorMethod is null && !unary.IsChecked && !unary.IsLifted &&
                unary.Operand.Type?.SpecialType == SpecialType.System_Boolean &&
                IsConditionalSelector(unary.Operand, behavioral);

        if (operation is IConditionalOperation conditional)
            return conditional.WhenFalse is not null && IsConditionalSelector(conditional.Condition, behavioral) &&
                conditional.WhenTrue.Type?.SpecialType == SpecialType.System_Boolean &&
                conditional.WhenFalse.Type?.SpecialType == SpecialType.System_Boolean &&
                IsConditionalSelector(conditional.WhenTrue, behavioral) && IsConditionalSelector(conditional.WhenFalse, behavioral);

        return operation is IParameterReferenceOperation or ILocalReferenceOperation or ILiteralOperation or
            IFieldReferenceOperation or IInvocationOperation;
    }

    // A built-in AND with either sign-clearing operand proves that arithmetic
    // right shift rounds toward zero and that a low-bit remainder is nonnegative.
    internal static bool HasNonnegativeInt32Mask(IOperation value)
    {
        while (value is IParenthesizedOperation group) value = group.Operand;
        return value is IBinaryOperation { OperatorKind: BinaryOperatorKind.And,
            Type.SpecialType: SpecialType.System_Int32, OperatorMethod: null, IsLifted: false } mask &&
            (mask.LeftOperand.ConstantValue is { HasValue: true, Value: int left } && left >= 0 ||
             mask.RightOperand.ConstantValue is { HasValue: true, Value: int right } && right >= 0);
    }

    internal static bool TryNonnegativePowerOfTwoDivisor(IBinaryOperation operation, out int shift) =>
        TryUnsignedPowerOfTwoDivisor(operation, out shift) ||
        // The divisor sign does not change a remainder. A negative quotient
        // must never use the nonnegative index transfer.
        ((operation.OperatorKind == BinaryOperatorKind.Remainder
            ? TrySignedPowerOfTwoOrNegativeDivisor(operation, out shift)
            : TrySignedPowerOfTwoDivisor(operation, out shift)) && HasNonnegativeInt32Mask(operation.LeftOperand));

    private static bool IsScalar(ITypeSymbol? type) =>
        BehavioralScalarTypeRules.IsSupportedArithmeticSourceType(type);

}
