using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Recognizes a fresh constant array read whose index cannot fault.</summary>
internal static class OwnedConstantLookup
{
    internal static bool IsAllowedAllocation(IArrayCreationOperation creation)
    {
        IOperation operand = creation;
        while (operand.Parent is IParenthesizedOperation) operand = operand.Parent;
        return operand.Parent switch
        {
            IArrayElementReferenceOperation read => ReferenceEquals(read.ArrayReference, operand),
            IPropertyReferenceOperation property => IsLengthReceiver(property, operand),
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
        property.Property is { Name: "Length", IsStatic: false, Type.SpecialType: SpecialType.System_Int32,
            ContainingType.SpecialType: SpecialType.System_Array } &&
        receiver.Type is IArrayTypeSymbol { Rank: 1, IsSZArray: true };

    internal static bool TryBindLength(IPropertyReferenceOperation property,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, out int length)
    {
        length = 0;
        if (property.Instance is not { } receiver || !IsLengthReceiver(property, receiver)) return false;
        IOperation source = Unwrap(receiver);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        return TryReadTable(creation, out _, out length, out _);
    }

    internal static bool TryBind(IArrayElementReferenceOperation read,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables,
        out IOperation index, out IReadOnlyList<IOperation> elements, out int minimumIndex, out int maximumIndex,
        CancellationToken cancellationToken)
    {
        index = null!;
        elements = [];
        minimumIndex = maximumIndex = -1;
        IOperation source = Unwrap(read.ArrayReference);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (source is IFieldReferenceOperation field)
            creation = ReadPrivateTable(field, cancellationToken);
        int budget = 2048;
        if (!TryReadTable(creation, out IArrayTypeSymbol? array, out int length, out IReadOnlyList<IOperation>? values) ||
            read.Indices is not [var address] ||
            !SymbolEqualityComparer.Default.Equals(read.Type, array.ElementType) ||
            !TryIndexRange(address, tables, ref budget, cancellationToken, out var range) ||
            range.Min < 0 || range.Max >= length)
            return false;
        index = address;
        elements = values;
        minimumIndex = (int)range.Min;
        maximumIndex = (int)range.Max;
        return true;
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
    {
        array = null!;
        length = 0;
        entries = [];
        if (creation is not { Type: IArrayTypeSymbol { Rank: 1, IsSZArray: true } type,
                DimensionSizes: [var dimension] } ||
            RoslynBehavioralScalarBuilder.ScalarType(type.ElementType) is null ||
            !IntegerConstant(dimension, out BigInteger size) || size < 1 || size > 256)
            return false;
        if (creation.Initializer is { ElementValues: var values })
        {
            if (size != values.Length ||
                values.Any(value => !value.ConstantValue.HasValue || value.ConstantValue.Value is null ||
                    !SymbolEqualityComparer.Default.Equals(value.Type, type.ElementType)))
                return false;
            entries = values;
        }
        array = type;
        length = (int)size;
        return true;
    }

    internal static bool IntegerConstant(IOperation operation, out BigInteger value)
    {
        return TryIntegerLiteral(operation, out value) && value.Sign >= 0;
    }

    private static bool TryIntegerLiteral(IOperation operation, out BigInteger value)
    {
        BigInteger? constant = operation.ConstantValue.Value switch
        {
            byte x => x, sbyte x => x, ushort x => x, short x => x, char x => (int)x,
            uint x => x, int x => x, ulong x => x, long x => x,
            _ => null
        };
        value = constant.GetValueOrDefault();
        return constant.HasValue;
    }

    private static bool TryIndexRange(IOperation operation,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, ref int budget,
        CancellationToken token, out (BigInteger Min, BigInteger Max) range, int depth = 0)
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
            return TryIndexRange(parentheses.Operand, tables, ref budget, token, out range, depth + 1);
        if (operation is IPropertyReferenceOperation property && TryBindLength(property, tables, out int length))
        {
            range = (length, length);
            return true;
        }
        if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Plus,
                OperatorMethod: null, IsLifted: false, Type: { } unaryType, Operand: { } operand } &&
            SymbolEqualityComparer.Default.Equals(operand.Type, unaryType) &&
            TryIndexRange(operand, tables, ref budget, token, out var unaryRange, depth + 1) &&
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
            TryIndexRange(whenTrueOperation, tables, ref budget, token, out var whenTrue, depth + 1) &&
            TryIndexRange(whenFalseOperation, tables, ref budget, token, out var whenFalse, depth + 1))
        {
            BigInteger minimum = BigInteger.Min(whenTrue.Min, whenFalse.Min);
            BigInteger maximum = BigInteger.Max(whenTrue.Max, whenFalse.Max);
            if (minimum >= typeMin && maximum < limit)
            {
                range = (minimum, maximum);
                return true;
            }
        }
        if (operation is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                OperatorKind: BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } bitwise &&
            SymbolEqualityComparer.Default.Equals(bitwise.LeftOperand.Type, bitwise.Type) &&
            SymbolEqualityComparer.Default.Equals(bitwise.RightOperand.Type, bitwise.Type))
        {
            IOperation? variable = null;
            BigInteger constant = default;
            if (TryIntegerLiteral(bitwise.LeftOperand, out BigInteger leftConstant))
            {
                variable = bitwise.RightOperand;
                constant = leftConstant;
            }
            else if (TryIntegerLiteral(bitwise.RightOperand, out BigInteger rightConstant))
            {
                variable = bitwise.LeftOperand;
                constant = rightConstant;
            }
            if (variable is not null &&
                TryIndexRange(variable, tables, ref budget, token, out var input, depth + 1) &&
                input.Min >= 0 && input.Max < limit && input.Max - input.Min <= 4096 &&
                input.Max - input.Min < budget)
            {
                BigInteger minimum = BigInteger.Zero, maximum = BigInteger.Zero;
                bool first = true;
                for (BigInteger value = input.Min; value <= input.Max; value++)
                {
                    if (--budget < 0) return false;
                    BigInteger candidate = bitwise.OperatorKind switch
                    {
                        BinaryOperatorKind.And => value & constant,
                        BinaryOperatorKind.Or => value | constant,
                        _ => value ^ constant
                    };
                    if (candidate < typeMin || candidate >= limit) return false;
                    if (first)
                    {
                        minimum = maximum = candidate;
                        first = false;
                    }
                    else
                    {
                        minimum = BigInteger.Min(minimum, candidate);
                        maximum = BigInteger.Max(maximum, candidate);
                    }
                }
                if (!first)
                {
                    range = (minimum, maximum);
                    return true;
                }
            }
        }
        if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.And,
                OperatorMethod: null, IsLifted: false } mask)
        {
            bool rightFits = TryIndexRange(mask.RightOperand, tables, ref budget, token, out var rightMask, depth + 1) &&
                rightMask.Min >= 0 && rightMask.Max < limit;
            bool leftFits = TryIndexRange(mask.LeftOperand, tables, ref budget, token, out var leftMask, depth + 1) &&
                leftMask.Min >= 0 && leftMask.Max < limit;
            if (rightFits || leftFits)
            {
                BigInteger maximum = rightFits && leftFits ? BigInteger.Min(rightMask.Max, leftMask.Max) :
                    rightFits ? rightMask.Max : leftMask.Max;
                range = (0, maximum);
                return true;
            }
        }
        if (operation is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } arithmetic &&
            TryIndexRange(arithmetic.LeftOperand, tables, ref budget, token, out var left, depth + 1) &&
            TryIndexRange(arithmetic.RightOperand, tables, ref budget, token, out var right, depth + 1))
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
            TryIndexRange(division.LeftOperand, tables, ref budget, token, out var dividend, depth + 1) &&
            TryIndexRange(division.RightOperand, tables, ref budget, token, out var divisor, depth + 1) &&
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
            TryIndexRange(conversion.Operand, tables, ref budget, token, out var inner, depth + 1) &&
            inner.Min >= typeMin && inner.Max < limit)
        {
            range = inner;
            return true;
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
                if (TryIndexRange(shift.LeftOperand, tables, ref budget, token, out var input, depth + 1) &&
                    input.Min >= 0 && input.Max <= (limit - 1) >> count)
                {
                    range = (input.Min << count, input.Max << count);
                    return true;
                }
                return false;
            }
            if (TryIndexRange(shift.LeftOperand, tables, ref budget, token, out var input, depth + 1) &&
                (input.Min >= 0 || shift.OperatorKind == BinaryOperatorKind.RightShift || count == 0))
            {
                range = (input.Min >> count, input.Max >> count);
                return true;
            }
            if (shift.OperatorKind == BinaryOperatorKind.UnsignedRightShift && count != 0)
            {
                // At least one zero enters at the sign bit, so even a signed
                // result is nonnegative after the bit reinterpretation.
                range = (0, (BigInteger.One << (type.Width - count)) - 1);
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
                IConversionOperation { OperatorMethod: null, IsChecked: false,
                    Conversion: { Exists: true, IsIdentity: true, IsUserDefined: false }, Operand: { } operand } => IsPureIndexPredicate(operand),
                _ => false
            };
        }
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
