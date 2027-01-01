using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class OwnedConstantLookup
{
    internal static bool TryFreshBoundedLength(IPropertyReferenceOperation property,
        CancellationToken token, out IOperation extent)
    {
        extent = null!;
        return property.Property.Name == "Length" &&
            property.Instance is { } receiver && IsLengthReceiver(property, receiver) &&
            TryFreshBoundedExtent(receiver, token, out extent, out _);
    }

    internal static bool TryFreshBoundedRead(IArrayElementReferenceOperation read,
        CancellationToken token, out IOperation extent)
    {
        extent = null!;
        if (!TryFreshBoundedExtent(read.ArrayReference, token, out var candidate, out int minimumLength) ||
            !TryBoundedZeroIndex(read, minimumLength, token))
            return false;
        extent = candidate;
        return true;
    }

    internal static bool TryLocalBoundedZeroArray(IVariableDeclaratorOperation variable, IMethodSymbol owner,
        CancellationToken token, out IArrayCreationOperation creation, out int minimumLength)
    {
        creation = null!;
        minimumLength = 0;
        if (variable.Symbol.RefKind != RefKind.None ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol.ContainingSymbol, owner) ||
            variable.Initializer is not { Value: var initializer } ||
            Unwrap(initializer) is not IArrayCreationOperation fresh ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol.Type, fresh.Type) ||
            !TryFreshBoundedExtent(fresh, token, out _, out int minimum) ||
            !HasOnlyLocalArrayReads(variable, owner, token, jagged: false, allowDimensionQueries: false))
            return false;
        creation = fresh;
        minimumLength = minimum;
        return true;
    }

    internal static bool TryBoundedZeroIndex(IArrayElementReferenceOperation read, int minimumLength,
        CancellationToken token)
    {
        if (read.Indices is not [var index] || minimumLength is < 1 or > 256 ||
            read.Syntax.AncestorsAndSelf().Any(node => node is RefExpressionSyntax or
                ArgumentSyntax { RefKindKeyword.RawKind: not 0 }))
            return false;

        for (IOperation current = read; current.Parent is { } parent; current = parent)
        {
            if (parent is IAssignmentOperation assignment && ReferenceEquals(assignment.Target, current) ||
                parent is IIncrementOrDecrementOperation increment && ReferenceEquals(increment.Target, current) ||
                parent is IArgumentOperation { Parameter.RefKind: not RefKind.None } or IAddressOfOperation)
                return false;
        }

        int budget = 2048;
        return TryIndexRange(index, null, ref budget, token, out var bounds) &&
            bounds.Min >= 0 && bounds.Min <= bounds.Max && bounds.Max < minimumLength;
    }

    private static bool TryFreshBoundedExtent(IOperation receiver, CancellationToken token,
        out IOperation extent, out int minimumLength)
    {
        extent = null!;
        minimumLength = 0;
        if (Unwrap(receiver) is not IArrayCreationOperation
            {
                Type: IArrayTypeSymbol { IsSZArray: true, Rank: 1 } array,
                Initializer: null, DimensionSizes: [var dimension]
            } ||
            RoslynBehavioralScalarBuilder.ScalarType(array.ElementType) is null ||
            dimension.Type?.SpecialType != SpecialType.System_Int32 || dimension.ConstantValue.HasValue)
            return false;

        int budget = 2048;
        if (!TryIndexRange(dimension, null, ref budget, token, out var bounds) ||
            bounds.Min < 1 || bounds.Min > bounds.Max || bounds.Max > 256)
            return false;
        extent = dimension;
        minimumLength = (int)bounds.Min;
        return true;
    }
}
