using System.Numerics;
using Microsoft.CodeAnalysis;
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
        out IOperation index, out IReadOnlyList<IOperation> elements, out int maximumIndex)
    {
        index = null!;
        elements = [];
        maximumIndex = -1;
        var source = Unwrap(read.ArrayReference);
        var creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (!TryReadTable(creation, out var array, out var values) ||
            read.Indices is not [var address] ||
            !SymbolEqualityComparer.Default.Equals(read.Type, array.ElementType) ||
            !TryUpperBound(address, out BigInteger bound) || bound >= values.Count)
            return false;
        index = address;
        elements = values;
        maximumIndex = (int)bound;
        return true;
    }

    internal static bool TryReadTable(IArrayCreationOperation? creation,
        out IArrayTypeSymbol array, out IReadOnlyList<IOperation> entries)
    {
        array = null!;
        entries = [];
        if (creation is not { Type: IArrayTypeSymbol { Rank: 1, IsSZArray: true } type,
                DimensionSizes: [var length], Initializer.ElementValues: { Length: >= 1 and <= 256 } values } ||
            RoslynBehavioralScalarBuilder.ScalarType(type.ElementType) is null ||
            !IntegerConstant(length, out var size) || size != values.Length ||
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
        if (operation is IConversionOperation { OperatorMethod: null } conversion &&
            (conversion.Conversion.IsIdentity ||
             BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out _, out _, out _)) &&
            TryUpperBound(conversion.Operand, out var inner, depth + 1) &&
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
