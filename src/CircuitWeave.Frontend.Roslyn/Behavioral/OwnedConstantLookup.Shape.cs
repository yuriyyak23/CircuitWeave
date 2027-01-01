using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class OwnedConstantLookup
{
    internal static bool TryLocalTable(IVariableDeclaratorOperation variable, IMethodSymbol owner,
        CancellationToken token, out IArrayCreationOperation creation)
    {
        creation = null!;
        if (variable.Symbol.RefKind != RefKind.None ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol.ContainingSymbol, owner) ||
            variable.Initializer is not { Value: var initializer } ||
            Unwrap(initializer) is not IArrayCreationOperation fresh)
            return false;
        bool jagged = variable.Symbol.Type is IArrayTypeSymbol
            { Rank: 1, IsSZArray: true, ElementType: IArrayTypeSymbol { Rank: 1, IsSZArray: true } };
        IArrayTypeSymbol array;
        if (jagged)
        {
            if (!TryReadJagged(fresh, out array, out _, out _)) return false;
        }
        else if (!TryReadShape(fresh, out array, out _, out _, out _))
            return false;
        if (!SymbolEqualityComparer.Default.Equals(variable.Symbol.Type, array))
            return false;

        if (!HasOnlyLocalArrayReads(variable, owner, token, jagged))
            return false;
        creation = fresh;
        return true;
    }

    private static bool HasOnlyLocalArrayReads(IVariableDeclaratorOperation variable, IMethodSymbol owner,
        CancellationToken token, bool jagged, Func<IArrayElementReferenceOperation, bool>? validateElement = null)
    {
        int remaining = 65_536;
        return HasOnlyLocalArrayReads(variable, owner, token, jagged, ref remaining, validateElement);
    }

    private static bool HasOnlyLocalArrayReads(IVariableDeclaratorOperation variable, IMethodSymbol owner,
        CancellationToken token, bool jagged, ref int budget,
        Func<IArrayElementReferenceOperation, bool>? validateElement = null)
    {
        IBlockOperation? block = null;
        for (IOperation? current = variable; current is not null; current = current.Parent)
        {
            if (current is IBlockOperation found)
            {
                block = found;
                break;
            }
        }
        if (block is null) return false;

        int remaining = budget;
        bool accepted = Visit(block, 0);
        budget = remaining;
        return accepted;

        bool Visit(IOperation operation, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (--remaining < 0 || depth > 256) return false;
            if (operation is ILocalReferenceOperation reference &&
                SymbolEqualityComparer.Default.Equals(reference.Local, variable.Symbol))
            {
                if (!SymbolEqualityComparer.Default.Equals(reference.Type, variable.Symbol.Type) ||
                    !OwnedByMethod(reference) || !AllowedRead(reference, jagged)) return false;
            }
            foreach (IOperation child in operation.ChildOperations)
                if (!Visit(child, depth + 1)) return false;
            return true;
        }

        bool OwnedByMethod(IOperation reference)
        {
            for (IOperation? current = reference; current is not null && !ReferenceEquals(current, block);
                 current = current.Parent)
            {
                if (current is IAnonymousFunctionOperation lambda &&
                    !SymbolEqualityComparer.Default.Equals(lambda.Symbol, owner)) return false;
                if (current is ILocalFunctionOperation localFunction &&
                    !SymbolEqualityComparer.Default.Equals(localFunction.Symbol, owner)) return false;
            }
            return true;
        }

        bool AllowedRead(ILocalReferenceOperation reference, bool isJagged)
        {
            IOperation receiver = reference;
            while (receiver.Parent is IParenthesizedOperation) receiver = receiver.Parent;
            if (receiver.Parent is IPropertyReferenceOperation property)
                return IsLengthReceiver(property, receiver) || IsLongLengthReceiver(property, receiver);
            if (receiver.Parent is IInvocationOperation call)
                return IsDimensionReceiver(call, receiver) || IsLongDimensionReceiver(call, receiver);
            if (receiver.Parent is not IArrayElementReferenceOperation row ||
                !ReferenceEquals(row.ArrayReference, receiver)) return false;
            if (validateElement is not null)
                return IsReadElement(row) && validateElement(row);
            if (isJagged)
            {
                IOperation rowValue = row;
                while (rowValue.Parent is IParenthesizedOperation) rowValue = rowValue.Parent;
                if (rowValue.Parent is IArrayElementReferenceOperation element &&
                    ReferenceEquals(element.ArrayReference, rowValue)) return IsReadElement(element);
                return IsRowConsumer(row);
            }
            return IsReadElement(row);
        }

        static bool IsReadElement(IArrayElementReferenceOperation element)
        {
            if (element.Syntax.AncestorsAndSelf().Any(node => node is RefExpressionSyntax or
                ArgumentSyntax { RefKindKeyword.RawKind: not 0 })) return false;
            for (IOperation? current = element; current is not null; current = current.Parent)
            {
                if (current is IAssignmentOperation assignment && IsWithin(element, assignment.Target) ||
                    current is IIncrementOrDecrementOperation increment && IsWithin(element, increment.Target) ||
                    current is IAddressOfOperation or IDynamicInvocationOperation)
                    return false;
                if (current is IArgumentOperation argument && IsWithin(element, argument.Value) &&
                    (argument.Parameter is null || argument.Parameter.RefKind != RefKind.None)) return false;
                if (current is IVariableDeclaratorOperation { Symbol.RefKind: not RefKind.None,
                        Initializer: { Value: var value } } && IsWithin(element, value)) return false;
            }
            return true;

            static bool IsWithin(IOperation operation, IOperation parent)
            {
                for (IOperation? current = operation; current is not null; current = current.Parent)
                    if (ReferenceEquals(current, parent)) return true;
                return false;
            }
        }
    }

    internal static bool TryReadJagged(IArrayCreationOperation? creation, out IArrayTypeSymbol array,
        out int[] lengths, out IReadOnlyList<IOperation?> entries)
    {
        array = null!;
        lengths = [];
        entries = [];
        if (creation?.Type is not IArrayTypeSymbol
            { Rank: 1, IsSZArray: true, ElementType: IArrayTypeSymbol { Rank: 1, IsSZArray: true } rowType } type ||
            creation.DimensionSizes is not [var dimension] ||
            !IntegerConstant(dimension, out var outerSize) || outerSize < 1 || outerSize > 256)
            return false;

        int outerLength = (int)outerSize;
        int[] rowLengths = new int[outerLength];
        List<IOperation?> flattened = [];
        if (creation.Initializer is not { } initializer || initializer.ElementValues.Length != outerLength)
            return false;
        for (int row = 0; row < outerLength; row++)
        {
            if (Unwrap(initializer.ElementValues[row]) is not IArrayCreationOperation rowCreation ||
                !TryReadShape(rowCreation, out var rowArray, out _, out int rowLength, out var rowEntries) ||
                !SymbolEqualityComparer.Default.Equals(rowArray, rowType) ||
                flattened.Count + rowLength > 256)
                return false;
            rowLengths[row] = rowLength;
            // A null slot denotes a default scalar word, never a null row.
            for (int column = 0; column < rowLength; column++)
                flattened.Add(rowEntries.Count == 0 ? null : rowEntries[column]);
        }

        array = type;
        lengths = rowLengths;
        entries = flattened;
        return true;
    }

    internal static bool TryReadShape(IArrayCreationOperation? creation, out IArrayTypeSymbol array,
        out int[] dimensions, out int length, out IReadOnlyList<IOperation> entries)
    {
        array = null!;
        dimensions = [];
        length = 0;
        entries = [];
        if (creation?.Type is not IArrayTypeSymbol type ||
            type.Rank is < 1 or > 4 ||
            (type.Rank == 1 ? !type.IsSZArray : type.IsSZArray) ||
            creation.DimensionSizes.Length != type.Rank ||
            RoslynBehavioralScalarBuilder.ScalarType(type.ElementType) is null)
            return false;

        var shape = new int[type.Rank];
        long total = 1;
        for (int i = 0; i < shape.Length; i++)
        {
            if (!IntegerConstant(creation.DimensionSizes[i], out var size) || size <= 0 || size > 256)
                return false;
            total *= (long)size;
            if (total > 256) return false;
            shape[i] = (int)size;
        }

        List<IOperation> flattened = [];
        if (creation.Initializer is { } root && !TryFlatten(root, 0)) return false;

        array = type;
        dimensions = shape;
        length = (int)total;
        entries = flattened;
        return true;

        bool TryFlatten(IArrayInitializerOperation initializer, int depth)
        {
            if (depth >= shape.Length || initializer.ElementValues.Length != shape[depth]) return false;
            foreach (IOperation value in initializer.ElementValues)
            {
                if (depth + 1 < shape.Length)
                {
                    if (value is not IArrayInitializerOperation nested || !TryFlatten(nested, depth + 1))
                        return false;
                    continue;
                }

                if (value is IArrayInitializerOperation || !value.ConstantValue.HasValue ||
                    value.ConstantValue.Value is null ||
                    !SymbolEqualityComparer.Default.Equals(value.Type, type.ElementType) ||
                    RoslynBehavioralScalarBuilder.ScalarType(value.Type) is null)
                    return false;
                flattened.Add(value);
            }
            return true;
        }
    }
}
