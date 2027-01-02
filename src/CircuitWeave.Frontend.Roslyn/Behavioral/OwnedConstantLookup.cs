using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Recognizes a fresh constant array read whose index cannot fault.</summary>
internal static partial class OwnedConstantLookup
{
    internal static bool IsAllowedAllocation(IArrayCreationOperation creation)
    {
        IOperation operand = creation;
        while (operand.Parent is IParenthesizedOperation) operand = operand.Parent;
        return operand.Parent switch
        {
            IArrayElementReferenceOperation read => ReferenceEquals(read.ArrayReference, operand) &&
                (read.Type is not IArrayTypeSymbol || IsRowConsumer(read)),
            IArrayInitializerOperation { Parent: IArrayCreationOperation outer } =>
                TryReadJagged(outer, out _, out _, out _),
            IPropertyReferenceOperation property =>
                IsLengthReceiver(property, operand) || IsLongLengthReceiver(property, operand),
            IInvocationOperation invocation =>
                IsDimensionReceiver(invocation, operand) || IsLongDimensionReceiver(invocation, operand),
            ISimpleAssignmentOperation { Target: ILocalReferenceOperation { IsDeclaration: true } } assignment =>
                ReferenceEquals(assignment.Value, operand),
            _ => false
        };
    }

    internal static IOperation Unwrap(IOperation value)
    {
        while (value is IParenthesizedOperation parentheses) value = parentheses.Operand;
        return value;
    }

    internal static bool IsLengthReceiver(IPropertyReferenceOperation property, IOperation receiver) =>
        ReferenceEquals(property.Instance, receiver) && property.Arguments.IsEmpty &&
        property.Property is { Name: "Length" or "Rank", IsStatic: false, Type.SpecialType: SpecialType.System_Int32,
            ContainingType.SpecialType: SpecialType.System_Array } &&
        receiver.Type is IArrayTypeSymbol { Rank: 1, IsSZArray: true } or
            IArrayTypeSymbol { Rank: >= 2 and <= 4, IsSZArray: false };

    internal static bool TryBindLength(IPropertyReferenceOperation property,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, out int length)
    {
        length = 0;
        if (property.Instance is not { } receiver ||
            !(IsLengthReceiver(property, receiver) || IsLongLengthReceiver(property, receiver))) return false;
        IOperation source = Unwrap(receiver);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (!TryReadTable(creation, out var type, out length, out _))
        {
            if (!TryReadJagged(creation, out type, out var lengths, out _)) return false;
            length = lengths.Length;
        }
        if (property.Property.Name == "Rank") length = type.Rank;
        return true;
    }

    internal static bool IsDimensionReceiver(IInvocationOperation call, IOperation receiver) =>
        ReferenceEquals(call.Instance, receiver) && receiver.Type is IArrayTypeSymbol { Rank: >= 1 and <= 4 } array &&
        call.TargetMethod is { IsStatic: false, MethodKind: MethodKind.Ordinary, Arity: 0,
            Name: "GetLength" or "GetLowerBound" or "GetUpperBound",
            ContainingType.SpecialType: SpecialType.System_Array, ReturnType.SpecialType: SpecialType.System_Int32,
            Parameters: [{ RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 }] } &&
        call.Arguments is [{ ArgumentKind: ArgumentKind.Explicit,
            Value.Type.SpecialType: SpecialType.System_Int32,
            Value.ConstantValue: { HasValue: true, Value: int axis } }] &&
        axis >= 0 && axis < array.Rank;

    // Closure inventory has no SSA table map. Only remove an intrinsic edge
    // after proving its exact source allocation in the same semantic model.
    internal static bool IsOwnedDimensionCall(SemanticModel model, InvocationExpressionSyntax syntax,
        CancellationToken token) =>
        IsOwnedEmptyArraySyntax(model, syntax, token) ||
        (syntax.Expression is MemberAccessExpressionSyntax
            { Name.Identifier.ValueText: "GetLength" or "GetLowerBound" or "GetUpperBound" or "GetLongLength" or "Empty" } ||
         syntax.Expression is GenericNameSyntax { Identifier.ValueText: "Empty" }) &&
        model.GetOperation(syntax, token) is IInvocationOperation call && IsOwnedDimensionCall(call, token);

    internal static bool IsOwnedDimensionCall(IInvocationOperation call, CancellationToken token)
    {
        if (IsOwnedEmptyArrayCall(call) || TryEmptyArrayQuery(call, out _)) return true;
        bool longQuery = call.TargetMethod.Name == "GetLongLength";
        if (call.Instance is not { } receiver ||
            (longQuery
                ? !IsLongDimensionReceiver(call, receiver)
                : !IsDimensionReceiver(call, receiver)))
            return false;

        IOperation source = Unwrap(receiver);
        bool rowQuery = source is IArrayElementReferenceOperation;
        if (source is IArrayElementReferenceOperation row) source = Unwrap(row.ArrayReference);
        if (source is IArrayCreationOperation fresh)
            return rowQuery
                ? TryRowQuery(call, null, token, out _)
                : IsTable(fresh) || TryFreshBoundedQuery(call, token, out _, out _) ||
                    TryFreshBoundedRectangularQuery(call, token, out _, out _, out _);
        if (source is not ILocalReferenceOperation local ||
            call.SemanticModel is not { } model ||
            model.GetEnclosingSymbol(call.Syntax.SpanStart, token) is not IMethodSymbol owner ||
            local.Local.DeclaringSyntaxReferences is not [var site] || site.SyntaxTree != model.SyntaxTree ||
            model.GetOperation(site.GetSyntax(token), token) is not IVariableDeclaratorOperation variable ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol, local.Local))
            return false;
        if (!rowQuery && TryLocalBoundedRectangularArray(variable, owner, token, out _))
            return true;
        if (longQuery && !rowQuery) return TryLocalBoundedZeroArray(variable, owner, token, out _, out _) ||
            TryLocalTable(variable, owner, token, out _);
        if (!rowQuery && TryBoundedArrayQuery(call, out _, out _) &&
            TryLocalBoundedZeroArray(variable, owner, token, out _, out _))
            return true;
        return TryLocalTable(variable, owner, token, out var table) &&
            (!rowQuery || TryRowQuery(call,
                new Dictionary<ILocalSymbol, IArrayCreationOperation>(SymbolEqualityComparer.Default)
                    { [local.Local] = table }, token, out _));
    }

    internal static bool TryBindDimension(IInvocationOperation call,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, out int result)
    {
        result = 0;
        if (call.Instance is not { } receiver ||
            !(IsDimensionReceiver(call, receiver) || IsLongDimensionReceiver(call, receiver)) ||
            call.Arguments[0].Value.ConstantValue.Value is not int axis) return false;
        IOperation source = Unwrap(receiver);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (!TryReadShape(creation, out _, out var shape, out _, out _))
        {
            if (!TryReadJagged(creation, out _, out var lengths, out _)) return false;
            shape = [lengths.Length];
        }
        if (axis < 0 || axis >= shape.Length) return false;
        result = call.TargetMethod.Name switch
        {
            "GetLowerBound" => 0,
            "GetUpperBound" => shape[axis] - 1,
            _ => shape[axis]
        };
        return true;
    }

    internal static bool TryBind(IArrayElementReferenceOperation read,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables,
        out int[] dimensions, out IReadOnlyList<IOperation> elements, out int minimumIndex, out int maximumIndex,
        CancellationToken cancellationToken, SemanticModel? sourceModel = null)
    {
        dimensions = [];
        elements = [];
        minimumIndex = maximumIndex = -1;
        IOperation source = Unwrap(read.ArrayReference);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (source is IFieldReferenceOperation field)
            creation = ReadPrivateTable(field, cancellationToken);
        if (!TryReadShape(creation, out var array, out var shape, out int length, out var values) ||
            read.Indices.Length != shape.Length ||
            !SymbolEqualityComparer.Default.Equals(read.ArrayReference.Type, array) ||
            !SymbolEqualityComparer.Default.Equals(read.Type, array.ElementType))
            return false;
        // Check each coordinate before flattening. A column overflow must
        // not alias the next row even if the linear index is in range.
        var indices = IndexProofOperands(read, sourceModel, cancellationToken);
        int budget = 2048;
        if (!TryBounds(true, out int low, out int high))
        {
            if (budget >= 0) return false;
            budget = 2048;
            if (!TryBounds(false, out low, out high)) return false;
        }
        if (low < 0 || high >= length) return false;
        dimensions = shape;
        elements = values;
        minimumIndex = low;
        maximumIndex = high;
        return true;

        bool TryBounds(bool correlate, out int min, out int max)
        {
            min = max = 0;
            for (int axis = 0; axis < shape.Length; axis++)
            {
                if (!TryIndexRange(indices[axis], tables, ref budget, cancellationToken, out var range,
                        correlate: correlate) ||
                    range.Min < 0 || range.Min > range.Max || range.Max >= shape[axis]) return false;
                min = min * shape[axis] + (int)range.Min;
                max = max * shape[axis] + (int)range.Max;
            }
            return true;
        }
    }

    // Restrict the proof to one complete source type in the already owned helper tree.
    // Every reference must consume an element as a value. Even readonly arrays can escape.
    private static IArrayCreationOperation? ReadPrivateTable(IFieldReferenceOperation reference,
        CancellationToken cancellationToken)
    {
        IFieldSymbol field = reference.Field;
        INamedTypeSymbol owner = field.ContainingType;
        if (reference.SemanticModel is not { } model || !field.IsStatic || field.IsVolatile ||
            field.DeclaredAccessibility != Accessibility.Private || field.IsImplicitlyDeclared ||
            field.Type is not IArrayTypeSymbol || owner.ContainingType is not null || !owner.IsStatic ||
            owner.IsGenericType || owner.DeclaringSyntaxReferences is not [var site] ||
            site.SyntaxTree != model.SyntaxTree || site.GetSyntax(cancellationToken) is not TypeDeclarationSyntax declaration ||
            field.DeclaringSyntaxReferences is not [var storage] ||
            storage.GetSyntax(cancellationToken) is not VariableDeclaratorSyntax { Initializer: { } initializer } ||
            owner.StaticConstructors.Any(constructor => !constructor.IsImplicitlyDeclared) ||
            owner.GetMembers().OfType<IFieldSymbol>().Any(other => other.IsStatic && !other.IsConst &&
                !SymbolEqualityComparer.Default.Equals(other, field)) ||
            field.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
                "CircuitWeave.Contracts.HwIgnoreAttribute") ||
            model.GetOperation(initializer, cancellationToken) is not IFieldInitializerOperation
                { Value: IArrayCreationOperation creation } || !TryReadTable(creation, out _, out _, out _))
            return null;

        int remaining = 65536;
        foreach (SyntaxNode syntax in declaration.DescendantNodes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (--remaining < 0) return null;
            if (syntax is not IdentifierNameSyntax name || name.Identifier.ValueText != field.Name) continue;
            SymbolInfo symbol = model.GetSymbolInfo(name, cancellationToken);
            if (symbol.Symbol is null) return null;
            if (!SymbolEqualityComparer.Default.Equals(symbol.Symbol, field)) continue;
            ExpressionSyntax access = name.Parent is MemberAccessExpressionSyntax member && member.Name == name
                ? member : name;
            if (access.Parent is not ElementAccessExpressionSyntax element || element.Expression != access ||
                model.GetOperation(element, cancellationToken) is not IArrayElementReferenceOperation
                    { ArrayReference: IFieldReferenceOperation selected } read ||
                !SymbolEqualityComparer.Default.Equals(selected.Field, field))
                return null;
            // These consumers cannot expose the element's address or modify the array.
            IOperation value = read;
            while (value.Parent is IParenthesizedOperation parentheses)
                value = parentheses;
            if (value.Parent is not (IBinaryOperation { OperatorMethod: null, IsLifted: false } or
                IConversionOperation { OperatorMethod: null, Conversion: { Exists: true, IsNumeric: true, IsUserDefined: false } } or
                IUnaryOperation { OperatorMethod: null, IsLifted: false }))
                return null;
        }
        return creation;
    }

    internal static bool TryReadTable(IArrayCreationOperation? creation,
        out IArrayTypeSymbol array, out int length, out IReadOnlyList<IOperation> entries)
        => TryReadShape(creation, out array, out _, out length, out entries);

    internal static bool IntegerConstant(IOperation operation, out BigInteger value)
    {
        return TryIntegerLiteral(operation, out value) && value.Sign >= 0;
    }

    private static bool TryIntegerLiteral(IOperation operation, out BigInteger value)
    {
        value = default;
        if (!operation.ConstantValue.HasValue) return false;
        BigInteger? constant = operation.ConstantValue.Value switch
        {
            byte x => x, sbyte x => x, ushort x => x, short x => x, char x => (int)x,
            uint x => x, int x => x, ulong x => x, long x => x,
            _ => null
        };
        value = constant.GetValueOrDefault();
        return constant.HasValue;
    }

    private static bool TryLocalMaskedIndex(IInvocationOperation call, CancellationToken token,
        out IBinaryOperation expression)
    {
        expression = null!;
        if (call.SemanticModel is not { } model ||
            call.Arguments is not [{ ArgumentKind: ArgumentKind.Explicit }] ||
            !ImmediateStaticDelegate.TryResolveDirectLocal(call, out var method) ||
            method.ReturnType.SpecialType != SpecialType.System_Int32 ||
            method.Parameters is not [{ Type.SpecialType: SpecialType.System_Int32 } parameter] ||
            !SymbolEqualityComparer.Default.Equals(model.Compilation.Assembly, method.ContainingAssembly) ||
            ImmediateStaticDelegate.GetOwnedBody(model, method.DeclaringSyntaxReferences[0].GetSyntax(token), token)
                is not { } body ||
            OwnedScalarExpressions.ReturnedValue(body) is not { } result ||
            Unwrap(result) is not IBinaryOperation
                { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsLifted: false,
                  Type.SpecialType: SpecialType.System_Int32 } mask)
            return false;

        static bool Matches(IOperation value, IOperation bits, IParameterSymbol formal) =>
            Unwrap(value) is IParameterReferenceOperation reference &&
            SymbolEqualityComparer.Default.Equals(reference.Parameter, formal) &&
            bits.ConstantValue is { HasValue: true, Value: int literal } && literal >= 0;

        if (!Matches(mask.LeftOperand, mask.RightOperand, parameter) &&
            !Matches(mask.RightOperand, mask.LeftOperand, parameter)) return false;
        expression = mask;
        return true;
    }

    private static bool TryIndexRange(IOperation operation,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, ref int budget,
        CancellationToken token, out (BigInteger Min, BigInteger Max) range, int depth = 0, bool correlate = true)
    {
        token.ThrowIfCancellationRequested();
        range = default;
        if (depth >= 32 || --budget < 0 ||
            RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } type)
            return false;
        BigInteger limit = BigInteger.One << (type.Width - (type.IsSigned ? 1 : 0));
        BigInteger typeMin = type.IsSigned ? -limit : BigInteger.Zero;
        if (operation.ConstantValue.HasValue)
        {
            if (!TryIntegerLiteral(operation, out BigInteger value)) return false;
            range = (value, value);
            return true;
        }
        if (operation is IParenthesizedOperation parentheses)
            return TryIndexRange(parentheses.Operand, tables, ref budget, token, out range, depth + 1, correlate);
        if (operation is IPropertyReferenceOperation property && TryBindLength(property, tables, out int length))
        {
            range = (length, length);
            return true;
        }
        if (RowReceiver(operation) is { } receiver &&
            TryRows(receiver, tables, token, ref budget, depth, correlate, out var rows))
        {
            range = (RowValue(operation, rows.MinimumLength), RowValue(operation, rows.MaximumLength));
            return true;
        }
        if (operation is IInvocationOperation call && TryBindDimension(call, tables, out int dimension))
        {
            range = (dimension, dimension);
            return true;
        }
        if (TryEmptyArrayQuery(operation, out int emptyShapeValue))
        {
            range = (emptyShapeValue, emptyShapeValue);
            return true;
        }
        if (TryBoundedShapeRange(operation, ref budget, token, out range, depth, correlate))
            return true;
        if (operation is IInvocationOperation invocation &&
            TryLocalMaskedIndex(invocation, token, out var maskExpression))
        {
            // Prove the result for every value of the formal. The actual
            // argument and the call are still lowered at the original site.
            return TryIndexRange(maskExpression, null, ref budget, token, out range, depth + 1, correlate: false);
        }
        if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Plus,
                OperatorMethod: null, IsLifted: false, Type: { } unaryType, Operand: { } operand } &&
            SymbolEqualityComparer.Default.Equals(operand.Type, unaryType) &&
            TryIndexRange(operand, tables, ref budget, token, out var unaryRange, depth + 1, correlate) &&
            unaryRange.Min >= typeMin && unaryRange.Max < limit)
        {
            range = unaryRange;
            return true;
        }
        if (operation is IConditionalOperation { IsRef: false, Type: { } conditionalType,
                WhenTrue: { } whenTrueOperation, WhenFalse: { } whenFalseOperation } conditional &&
            SymbolEqualityComparer.Default.Equals(whenTrueOperation.Type, conditionalType) &&
            SymbolEqualityComparer.Default.Equals(whenFalseOperation.Type, conditionalType) &&
            IsPureIndexPredicate(conditional.Condition) &&
            TryIndexRange(whenTrueOperation, tables, ref budget, token, out var whenTrue, depth + 1, correlate) &&
            TryIndexRange(whenFalseOperation, tables, ref budget, token, out var whenFalse, depth + 1, correlate))
        {
            BigInteger minimum = BigInteger.Min(whenTrue.Min, whenFalse.Min);
            BigInteger maximum = BigInteger.Max(whenTrue.Max, whenFalse.Max);
            if (minimum >= typeMin && maximum < limit)
            {
                range = (minimum, maximum);
                return true;
            }
        }
        if (correlate && operation is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                    BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr or
                    BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift } correlated &&
            (correlated.OperatorKind is not (BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                BinaryOperatorKind.UnsignedRightShift) || BehavioralScalarExpressionLowerer.SupportsShiftExpression(correlated)) &&
            TryConditional(correlated.LeftOperand, out var leftChoice) &&
            TryConditional(correlated.RightOperand, out var rightChoice) &&
            TrySelector(leftChoice.Condition, out ISymbol? leftSelector, out bool invertLeft) &&
            TrySelector(rightChoice.Condition, out ISymbol? rightSelector, out bool invertRight) &&
            SymbolEqualityComparer.Default.Equals(leftSelector, rightSelector) &&
            SymbolEqualityComparer.Default.Equals(leftChoice.Type, correlated.LeftOperand.Type) &&
            SymbolEqualityComparer.Default.Equals(rightChoice.Type, correlated.RightOperand.Type) &&
            SymbolEqualityComparer.Default.Equals(correlated.LeftOperand.Type, correlated.Type) &&
            StableSelector(leftChoice.Condition, leftSelector!, ref budget, token) &&
            PureIndexValue(leftChoice.WhenTrue!, ref budget, token) && PureIndexValue(leftChoice.WhenFalse!, ref budget, token) &&
            PureIndexValue(rightChoice.WhenTrue!, ref budget, token) && PureIndexValue(rightChoice.WhenFalse!, ref budget, token) &&
            TryIndexRange(leftChoice.WhenTrue!, tables, ref budget, token, out var lt, depth + 1, correlate) &&
            TryIndexRange(leftChoice.WhenFalse!, tables, ref budget, token, out var lf, depth + 1, correlate) &&
            TryIndexRange(rightChoice.WhenTrue!, tables, ref budget, token, out var rt, depth + 1, correlate) &&
            TryIndexRange(rightChoice.WhenFalse!, tables, ref budget, token, out var rf, depth + 1, correlate))
        {
            if (invertLeft != invertRight) (rt, rf) = (rf, rt);
            (BigInteger Min, BigInteger Max) yes, no;
            bool proved;
            if (correlated.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                BinaryOperatorKind.UnsignedRightShift)
            {
                proved = TryShiftRange(correlated.OperatorKind, lt, rt, type, ref budget, token, out yes);
                proved &= TryShiftRange(correlated.OperatorKind, lf, rf, type, ref budget, token, out no);
            }
            else if (correlated.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
            {
                proved = TryBitwiseRange(correlated.OperatorKind, lt, rt, type.Width, ref budget, token, out yes);
                proved &= TryBitwiseRange(correlated.OperatorKind, lf, rf, type.Width, ref budget, token, out no);
            }
            else
            {
                yes = ArithmeticRange(correlated.OperatorKind, lt, rt);
                no = ArithmeticRange(correlated.OperatorKind, lf, rf);
                proved = true;
            }
            if (proved && yes.Min >= typeMin && yes.Max < limit && no.Min >= typeMin && no.Max < limit)
            {
                range = (BigInteger.Min(yes.Min, no.Min), BigInteger.Max(yes.Max, no.Max));
                return true;
            }
        }
        if (budget < 0) return false;
        if (operation is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                OperatorKind: BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } bitwise &&
            SymbolEqualityComparer.Default.Equals(bitwise.LeftOperand.Type, bitwise.Type) &&
            SymbolEqualityComparer.Default.Equals(bitwise.RightOperand.Type, bitwise.Type))
        {
            bool leftKnown = TryIndexRange(bitwise.LeftOperand, tables, ref budget, token, out var leftBits, depth + 1, correlate) &&
                leftBits.Min >= 0 && leftBits.Max < limit;
            bool rightKnown = TryIndexRange(bitwise.RightOperand, tables, ref budget, token, out var rightBits, depth + 1, correlate) &&
                rightBits.Min >= 0 && rightBits.Max < limit;
            if (budget < 0) return false;
            if (leftKnown && rightKnown)
            {
                return TryBitwiseRange(bitwise.OperatorKind, leftBits, rightBits, type.Width, ref budget, token, out range);
            }
            // AND with one proved nonnegative operand clears the sign bit
            // even when the other operand is opaque or signed.
            if (bitwise.OperatorKind == BinaryOperatorKind.And && (leftKnown || rightKnown))
            {
                range = (0, leftKnown ? leftBits.Max : rightBits.Max);
                return true;
            }
        }
        if (budget < 0) return false;
        if (operation is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } arithmetic &&
            TryIndexRange(arithmetic.LeftOperand, tables, ref budget, token, out var left, depth + 1, correlate) &&
            TryIndexRange(arithmetic.RightOperand, tables, ref budget, token, out var right, depth + 1, correlate))
        {
            var candidate = arithmetic.OperatorKind switch
            {
                BinaryOperatorKind.Add => (left.Min + right.Min, left.Max + right.Max),
                BinaryOperatorKind.Subtract => (left.Min - right.Max, left.Max - right.Min),
                _ => ProductRange(left, right)
            };
            if (candidate.Item1 >= typeMin && candidate.Item2 < limit)
            {
                range = candidate;
                return true;
            }
        }
        if (operation is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder } division &&
            SymbolEqualityComparer.Default.Equals(division.LeftOperand.Type, division.Type) &&
            SymbolEqualityComparer.Default.Equals(division.RightOperand.Type, division.Type) &&
            TryIndexRange(division.LeftOperand, tables, ref budget, token, out var dividend, depth + 1, correlate) &&
            TryIndexRange(division.RightOperand, tables, ref budget, token, out var divisor, depth + 1, correlate) &&
            dividend.Min >= 0 && divisor.Min > 0)
        {
            BigInteger minimum = division.OperatorKind == BinaryOperatorKind.Divide
                ? dividend.Min / divisor.Max
                : BigInteger.Zero;
            BigInteger maximum = division.OperatorKind == BinaryOperatorKind.Divide
                ? dividend.Max / divisor.Min
                : BigInteger.Min(dividend.Max, divisor.Max - 1);
            if (minimum >= typeMin && maximum < limit)
            {
                range = (minimum, maximum);
                return true;
            }
            return false;
        }
        if (operation is IConversionOperation { OperatorMethod: null } conversion &&
            (conversion.Conversion.IsIdentity ||
             BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out _, out _, out _)) &&
            TryIndexRange(conversion.Operand, tables, ref budget, token, out var inner, depth + 1, correlate) &&
            inner.Min <= inner.Max)
        {
            if (inner.Min >= typeMin && inner.Max < limit)
            {
                range = inner;
                return true;
            }
            if (!conversion.IsChecked && !conversion.Conversion.IsIdentity)
            {
                // Map the lower endpoint into the destination's signed or
                // unsigned interval. Keep the span only within one wrap window.
                BigInteger mask = (BigInteger.One << type.Width) - 1;
                BigInteger first = typeMin + ((inner.Min - typeMin) & mask);
                BigInteger last = first + (inner.Max - inner.Min);
                if (last < limit)
                {
                    range = (first, last);
                    return true;
                }
            }
        }
        if (operation is IBinaryOperation dynamicShift &&
            BehavioralScalarExpressionLowerer.SupportsShiftExpression(dynamicShift) &&
            !dynamicShift.RightOperand.ConstantValue.HasValue && type.Width is 32 or 64 &&
            TryIndexRange(dynamicShift.LeftOperand, tables, ref budget, token, out var shiftValue, depth + 1, correlate) &&
            TryIndexRange(dynamicShift.RightOperand, tables, ref budget, token, out var countRange, depth + 1, correlate))
        {
            return TryShiftRange(dynamicShift.OperatorKind, shiftValue, countRange, type,
                ref budget, token, out range);
        }
        if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift or
                BinaryOperatorKind.RightShift or
                BinaryOperatorKind.UnsignedRightShift } shift &&
            BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift) &&
            shift.RightOperand.ConstantValue is { HasValue: true, Value: int shiftCount })
        {
            int count = shiftCount & (type.Width - 1);
            if (shift.OperatorKind == BinaryOperatorKind.LeftShift)
            {
                if (!TryIndexRange(shift.LeftOperand, tables, ref budget, token, out var leftInput, depth + 1, correlate))
                    return false;
                // Preserve the original no-wrap fast path without charging
                // the additional residue proof against the shared budget.
                if (leftInput.Min >= 0 && leftInput.Max <= (limit - 1) >> count)
                {
                    range = (leftInput.Min << count, leftInput.Max << count);
                    return true;
                }
                if (leftInput.Min < typeMin || leftInput.Max >= limit) return false;
                range = LeftShiftRange(leftInput, count, type.Width, typeMin);
                return true;
            }
            if (TryIndexRange(shift.LeftOperand, tables, ref budget, token, out var rightInput, depth + 1, correlate))
            {
                range = RightShiftRange(rightInput, count, BigInteger.One << type.Width, shift.OperatorKind);
                return true;
            }
            if (shift.OperatorKind == BinaryOperatorKind.UnsignedRightShift && count != 0)
            {
                // Unknown input still has at least one zero shifted in.
                range = (BigInteger.Zero, (BigInteger.One << (type.Width - count)) - 1);
                return true;
            }
        }
        if (!type.IsSigned)
        {
            range = (0, limit - 1);
            return true;
        }
        return false;

        static bool IsPureIndexPredicate(IOperation value)
        {
            while (value is IParenthesizedOperation parentheses) value = parentheses.Operand;
            return value switch
            {
                IParameterReferenceOperation { Parameter.RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean } => true,
                ILocalReferenceOperation { Local.RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean } => true,
                ILiteralOperation { ConstantValue.HasValue: true, Type.SpecialType: SpecialType.System_Boolean } => true,
                IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                    IsLifted: false, Type.SpecialType: SpecialType.System_Boolean } => TrySelector(value, out _, out _),
                IConversionOperation { OperatorMethod: null, IsChecked: false,
                    Conversion: { Exists: true, IsIdentity: true, IsUserDefined: false }, Operand: { } operand } => IsPureIndexPredicate(operand),
                _ => false
            };
        }
    }

    internal static bool TryShiftRange(BinaryOperatorKind kind,
        (BigInteger Min, BigInteger Max) value, (BigInteger Min, BigInteger Max) countRange,
        BehavioralScalarType type, ref int budget, CancellationToken token,
        out (BigInteger Min, BigInteger Max) range)
    {
        range = default;
        if (kind is not (BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                BinaryOperatorKind.UnsignedRightShift) || type.Width is not (32 or 64) ||
            value.Min > value.Max || countRange.Min > countRange.Max) return false;
        // C# masks the count even for negative values. A contiguous count
        // interval covers at most Width distinct residues.
        int width = type.Width;
        BigInteger limit = BigInteger.One << (width - (type.IsSigned ? 1 : 0));
        BigInteger typeMin = type.IsSigned ? -limit : BigInteger.Zero;
        if (kind == BinaryOperatorKind.LeftShift && (value.Min < typeMin || value.Max >= limit))
            return false;
        int first = (int)(countRange.Min & (width - 1));
        int residues = (int)BigInteger.Min(width, countRange.Max - countRange.Min + 1);
        BigInteger modulus = BigInteger.One << width;
        BigInteger minimum = limit, maximum = typeMin;
        for (int i = 0; i < residues; i++)
        {
            token.ThrowIfCancellationRequested();
            if (--budget < 0) return false;
            int count = (first + i) & (width - 1);
            BigInteger low, high;
            if (kind == BinaryOperatorKind.LeftShift)
                (low, high) = LeftShiftRange(value, count, width, typeMin);
            else
                (low, high) = RightShiftRange(value, count, modulus, kind);
            if (low < typeMin || high >= limit) return false;
            minimum = BigInteger.Min(minimum, low);
            maximum = BigInteger.Max(maximum, high);
        }
        range = (minimum, maximum);
        return residues > 0;
    }

    private static (BigInteger Min, BigInteger Max) RightShiftRange(
        (BigInteger Min, BigInteger Max) value, int count, BigInteger wordModulus,
        BinaryOperatorKind kind)
    {
        if (kind == BinaryOperatorKind.RightShift || count == 0)
            return (value.Min >> count, value.Max >> count);
        if (value.Min < 0 && value.Max >= 0)
            return (BigInteger.Zero, (wordModulus - 1) >> count);
        BigInteger lowWord = value.Min < 0 ? value.Min + wordModulus : value.Min;
        BigInteger highWord = value.Max < 0 ? value.Max + wordModulus : value.Max;
        return (lowWord >> count, highWord >> count);
    }

    // C# left shift truncates to the result width, including in checked
    // contexts. The image of an integer interval at one masked count is a
    // step-spaced interval modulo the word width, so endpoint buckets give
    // exact extrema without enumerating the values.
    private static (BigInteger Min, BigInteger Max) LeftShiftRange(
        (BigInteger Min, BigInteger Max) value, int count, int width, BigInteger typeMin)
    {
        BigInteger low = value.Min << count, high = value.Max << count;
        BigInteger first = (low - typeMin) >> width;
        if (first == (high - typeMin) >> width)
        {
            BigInteger offset = first << width;
            return (low - offset, high - offset);
        }
        // Both the wrap boundary and typeMin are multiples of the step.
        return (typeMin, typeMin + (BigInteger.One << width) - (BigInteger.One << count));
    }

    private static bool TryConditional(IOperation operation, out IConditionalOperation choice)
    {
        while (operation is IParenthesizedOperation group) operation = group.Operand;
        choice = operation as IConditionalOperation ?? null!;
        return choice is { IsRef: false, WhenTrue: not null, WhenFalse: not null } &&
            SymbolEqualityComparer.Default.Equals(choice.WhenTrue.Type, choice.Type) &&
            SymbolEqualityComparer.Default.Equals(choice.WhenFalse.Type, choice.Type);
    }

    private static bool TrySelector(IOperation operation, out ISymbol? selector, out bool inverted)
    {
        inverted = false;
        for (int depth = 0; depth < 32; depth++)
        {
            if (operation is IParenthesizedOperation group) operation = group.Operand;
            else if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                         IsLifted: false, Type.SpecialType: SpecialType.System_Boolean } negation)
            {
                inverted = !inverted;
                operation = negation.Operand;
            }
            else break;
        }
        selector = operation switch
        {
            ILocalReferenceOperation { Local.RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean } local => local.Local,
            IParameterReferenceOperation { Parameter.RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean } parameter => parameter.Parameter,
            _ => null
        };
        return selector is not null;
    }

    private static bool StableSelector(IOperation operation, ISymbol selector, ref int budget, CancellationToken token)
    {
        // Inspect the entire containing method for captures and ref escapes.
        // A by-value, unescaped local/parameter cannot change during pure arms.
        if (operation.SemanticModel is not { } model ||
            operation.Syntax.AncestorsAndSelf().FirstOrDefault(n => n is BaseMethodDeclarationSyntax or
                LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax) is not BaseMethodDeclarationSyntax method)
            return false;
        foreach (SyntaxNode node in method.DescendantNodes())
        {
            token.ThrowIfCancellationRequested();
            if (--budget < 0) return false;
            if (node is not IdentifierNameSyntax name || name.Identifier.ValueText != selector.Name) continue;
            if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name, token).Symbol, selector)) continue;
            if (name.Ancestors().TakeWhile(n => n != method).Any(n =>
                    n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or RefExpressionSyntax ||
                    n is ArgumentSyntax argument && argument.RefKindKeyword.RawKind != 0 ||
                    n is PrefixUnaryExpressionSyntax prefix &&
                        prefix.RawKind == (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.AddressOfExpression))
                return false;
        }
        return true;
    }

    private static bool PureIndexValue(IOperation operation, ref int budget, CancellationToken token, int depth = 0)
    {
        token.ThrowIfCancellationRequested();
        if (depth >= 32 || --budget < 0) return false;
        if (operation.ConstantValue.HasValue) return true;
        return operation switch
        {
            ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
            IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
            IParenthesizedOperation group => PureIndexValue(group.Operand, ref budget, token, depth + 1),
            IConversionOperation { OperatorMethod: null, Conversion: { Exists: true, IsUserDefined: false } } conversion =>
                PureIndexValue(conversion.Operand, ref budget, token, depth + 1),
            IUnaryOperation { OperatorMethod: null, IsLifted: false } unary =>
                PureIndexValue(unary.Operand, ref budget, token, depth + 1),
            IBinaryOperation { OperatorMethod: null, IsLifted: false } binary =>
                PureIndexValue(binary.LeftOperand, ref budget, token, depth + 1) &&
                PureIndexValue(binary.RightOperand, ref budget, token, depth + 1),
            _ => false
        };
    }

    private static (BigInteger Min, BigInteger Max) ArithmeticRange(BinaryOperatorKind kind,
        (BigInteger Min, BigInteger Max) left, (BigInteger Min, BigInteger Max) right) => kind switch
    {
        BinaryOperatorKind.Add => (left.Min + right.Min, left.Max + right.Max),
        BinaryOperatorKind.Subtract => (left.Min - right.Max, left.Max - right.Min),
        _ => ProductRange(left, right)
    };

    internal static bool TryTypedBitwiseRange(BinaryOperatorKind kind,
        (BigInteger Min, BigInteger Max) left, (BigInteger Min, BigInteger Max) right,
        BehavioralScalarType type, ref int budget, CancellationToken token,
        out (BigInteger Min, BigInteger Max) range)
    {
        range = default;
        if (kind is not (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) ||
            type.IsBoolean || type.Width is < 1 or > 64) return false;
        BigInteger modulus = BigInteger.One << type.Width;
        BigInteger sign = modulus >> 1;
        BigInteger min = type.IsSigned ? -sign : BigInteger.Zero;
        BigInteger max = type.IsSigned ? sign - 1 : modulus - 1;
        if (left.Min < min || left.Max > max || left.Min > left.Max ||
            right.Min < min || right.Max > max || right.Min > right.Max) return false;

        List<(BigInteger Min, BigInteger Max)> Parts((BigInteger Min, BigInteger Max) value)
        {
            List<(BigInteger, BigInteger)> parts = [];
            if (value.Min < 0) parts.Add((value.Min + modulus, BigInteger.Min(value.Max, -1) + modulus));
            if (value.Max >= 0) parts.Add((BigInteger.Max(value.Min, 0), value.Max));
            return parts;
        }

        bool found = false;
        foreach (var a in Parts(left))
        foreach (var b in Parts(right))
        {
            if (!TryBitwiseRange(kind, a, b, type.Width, ref budget, token, out var bits)) return false;
            if (type.IsSigned && bits.Min >= sign) bits = (bits.Min - modulus, bits.Max - modulus);
            else if (type.IsSigned && bits.Max >= sign) return false;
            range = found ? (BigInteger.Min(range.Min, bits.Min), BigInteger.Max(range.Max, bits.Max)) : bits;
            found = true;
        }
        return found;
    }

    // Prefix digit DP. The four tight flags describe equality with the lower
    // and upper endpoints of each operand. Prefixes with identical flags
    // admit identical suffixes, so retaining their extrema is sufficient.
    private static bool TryBitwiseRange(BinaryOperatorKind kind,
        (BigInteger Min, BigInteger Max) left, (BigInteger Min, BigInteger Max) right,
        int width, ref int budget, CancellationToken token, out (BigInteger Min, BigInteger Max) range)
    {
        range = default;
        if (width is < 1 or > 64 || left.Min < 0 || right.Min < 0 ||
            left.Min > left.Max || right.Min > right.Max ||
            left.Max >= (BigInteger.One << width) || right.Max >= (BigInteger.One << width)) return false;
        (BigInteger Min, BigInteger Max)?[] states = new (BigInteger, BigInteger)?[16];
        states[15] = (BigInteger.Zero, BigInteger.Zero);
        for (int bit = width - 1; bit >= 0; bit--)
        {
            token.ThrowIfCancellationRequested();
            int ll = (int)((left.Min >> bit) & BigInteger.One), lh = (int)((left.Max >> bit) & BigInteger.One);
            int rl = (int)((right.Min >> bit) & BigInteger.One), rh = (int)((right.Max >> bit) & BigInteger.One);
            (BigInteger Min, BigInteger Max)?[] next = new (BigInteger, BigInteger)?[16];
            for (int flags = 0; flags < 16; flags++)
            {
                if (states[flags] is not { } prefix) continue;
                if (--budget < 0) return false;
                for (int a = 0; a <= 1; a++)
                for (int b = 0; b <= 1; b++)
                {
                    if ((flags & 1) != 0 && a < ll || (flags & 2) != 0 && a > lh ||
                        (flags & 4) != 0 && b < rl || (flags & 8) != 0 && b > rh) continue;
                    int target = ((flags & 1) != 0 && a == ll ? 1 : 0) |
                        ((flags & 2) != 0 && a == lh ? 2 : 0) |
                        ((flags & 4) != 0 && b == rl ? 4 : 0) |
                        ((flags & 8) != 0 && b == rh ? 8 : 0);
                    int output = kind switch
                    {
                        BinaryOperatorKind.And => a & b,
                        BinaryOperatorKind.Or => a | b,
                        BinaryOperatorKind.ExclusiveOr => a ^ b,
                        _ => throw new ArgumentOutOfRangeException(nameof(kind))
                    };
                    BigInteger mask = (BigInteger)output << bit;
                    BigInteger minimum = prefix.Min | mask, maximum = prefix.Max | mask;
                    if (next[target] is { } existing)
                        next[target] = (BigInteger.Min(existing.Min, minimum), BigInteger.Max(existing.Max, maximum));
                    else next[target] = (minimum, maximum);
                }
            }
            states = next;
        }
        bool found = false;
        foreach (var state in states)
        {
            if (state is not { } value) continue;
            range = found ? (BigInteger.Min(range.Min, value.Min), BigInteger.Max(range.Max, value.Max)) : value;
            found = true;
        }
        return found;
    }

    private static (BigInteger Min, BigInteger Max) ProductRange(
        (BigInteger Min, BigInteger Max) left, (BigInteger Min, BigInteger Max) right)
    {
        BigInteger a = left.Min * right.Min, b = left.Min * right.Max;
        BigInteger c = left.Max * right.Min, d = left.Max * right.Max;
        return (BigInteger.Min(BigInteger.Min(a, b), BigInteger.Min(c, d)),
            BigInteger.Max(BigInteger.Max(a, b), BigInteger.Max(c, d)));
    }
}
