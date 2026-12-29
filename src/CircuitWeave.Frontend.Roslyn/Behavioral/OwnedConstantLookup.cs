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

    internal static bool TryBind(IArrayElementReferenceOperation read,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables,
        out IOperation index, out IReadOnlyList<IOperation> elements, out int maximumIndex,
        CancellationToken cancellationToken)
    {
        index = null!;
        elements = [];
        maximumIndex = -1;
        IOperation source = Unwrap(read.ArrayReference);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (source is IFieldReferenceOperation field)
            creation = ReadPrivateTable(field, cancellationToken);
        if (!TryReadTable(creation, out IArrayTypeSymbol? array, out IReadOnlyList<IOperation>? values) ||
            read.Indices is not [var address] ||
            !SymbolEqualityComparer.Default.Equals(read.Type, array.ElementType) ||
            !TryUpperBound(address, out BigInteger bound) || bound >= values.Count)
            return false;
        index = address;
        elements = values;
        maximumIndex = (int)bound;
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
                { Value: IArrayCreationOperation creation } || !TryReadTable(creation, out _, out _))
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
                IConversionOperation { OperatorMethod: null, Conversion.IsLifted: false, Conversion: { Exists: true, IsNumeric: true, IsUserDefined: false } } or
                IUnaryOperation { OperatorMethod: null, IsLifted: false }))
                return null;
        }
        return creation;
    }

    internal static bool TryReadTable(IArrayCreationOperation? creation,
        out IArrayTypeSymbol array, out IReadOnlyList<IOperation> entries)
    {
        array = null!;
        entries = [];
        if (creation is not { Type: IArrayTypeSymbol { Rank: 1, IsSZArray: true } type,
                DimensionSizes: [var length], Initializer.ElementValues: { Length: >= 1 and <= 256 } values } ||
            RoslynBehavioralScalarBuilder.ScalarType(type.ElementType) is null ||
            !IntegerConstant(length, out BigInteger size) || size != values.Length ||
            values.Any(value => !value.ConstantValue.HasValue || value.ConstantValue.Value is null ||
                !SymbolEqualityComparer.Default.Equals(value.Type, type.ElementType)))
            return false;
        array = type;
        entries = values;
        return true;
    }

    internal static bool IntegerConstant(IOperation operation, out BigInteger value)
    {
        value = operation.ConstantValue.Value switch
        {
            byte x => x, sbyte x => x, ushort x => x, short x => x, char x => (int)x,
            uint x => x, int x => x, ulong x => x, long x => x,
            _ => -1
        };
        return value.Sign >= 0;
    }

    private static bool TryUpperBound(IOperation operation, out BigInteger bound, int depth = 0)
    {
        bound = 0;
        if (depth >= 32 || RoslynBehavioralScalarBuilder.ScalarType(operation.Type) is not { IsBoolean: false } type)
            return false;
        if (operation.ConstantValue.HasValue)
            return IntegerConstant(operation, out bound);
        if (operation is IParenthesizedOperation parentheses)
            return TryUpperBound(parentheses.Operand, out bound, depth + 1);
        if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.And,
                OperatorMethod: null, IsLifted: false } mask &&
            (IntegerConstant(mask.RightOperand, out bound) || IntegerConstant(mask.LeftOperand, out bound)))
            return bound < (BigInteger.One << (type.Width - (type.IsSigned ? 1 : 0)));
        if (operation is IConversionOperation { OperatorMethod: null, Conversion.IsLifted: false } conversion &&
            (conversion.Conversion.IsIdentity ||
             BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out _, out _, out _)) &&
            TryUpperBound(conversion.Operand, out BigInteger inner, depth + 1) &&
            inner < (BigInteger.One << (type.Width - (type.IsSigned ? 1 : 0))))
        {
            bound = inner;
            return true;
        }
        if (!type.IsSigned)
        {
            bound = (BigInteger.One << type.Width) - 1;
            return true;
        }
        return false;
    }
}
