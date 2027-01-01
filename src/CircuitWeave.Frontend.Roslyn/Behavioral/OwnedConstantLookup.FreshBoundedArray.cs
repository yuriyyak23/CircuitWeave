using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class OwnedConstantLookup
{
    internal enum BoundedArrayQuery { Length, LongLength, Rank, LowerBound, UpperBound }

    internal static bool TryBoundedArrayQuery(IOperation operation, out IOperation receiver,
        out BoundedArrayQuery query)
    {
        receiver = null!;
        query = default;
        switch (operation)
        {
            case IPropertyReferenceOperation { Instance: { } source } property
                when source.Type is IArrayTypeSymbol { IsSZArray: true, Rank: 1 } &&
                    (IsLengthReceiver(property, source) || IsLongLengthReceiver(property, source)):
                receiver = Unwrap(source);
                query = property.Property.Name switch
                {
                    "Rank" => BoundedArrayQuery.Rank,
                    "LongLength" => BoundedArrayQuery.LongLength,
                    _ => BoundedArrayQuery.Length
                };
                return true;
            case IInvocationOperation { Instance: { } source } invocation
                when source.Type is IArrayTypeSymbol { IsSZArray: true, Rank: 1 } &&
                    (IsDimensionReceiver(invocation, source) || IsLongDimensionReceiver(invocation, source)):
                receiver = Unwrap(source);
                query = invocation.TargetMethod.Name switch
                {
                    "GetLowerBound" => BoundedArrayQuery.LowerBound,
                    "GetUpperBound" => BoundedArrayQuery.UpperBound,
                    "GetLongLength" => BoundedArrayQuery.LongLength,
                    _ => BoundedArrayQuery.Length
                };
                return true;
            default:
                return false;
        }
    }

    internal static bool IsLongLengthReceiver(IPropertyReferenceOperation property, IOperation receiver) =>
        ReferenceEquals(property.Instance, receiver) && property.Arguments.IsEmpty &&
        property.Property is { Name: "LongLength", IsStatic: false, Type.SpecialType: SpecialType.System_Int64,
            ContainingType.SpecialType: SpecialType.System_Array } &&
        receiver.Type is IArrayTypeSymbol { Rank: 1, IsSZArray: true };

    internal static bool IsLongDimensionReceiver(IInvocationOperation call, IOperation receiver) =>
        ReferenceEquals(call.Instance, receiver) && receiver.Type is IArrayTypeSymbol { Rank: 1, IsSZArray: true } &&
        call.TargetMethod is { IsStatic: false, MethodKind: MethodKind.Ordinary, Arity: 0,
            Name: "GetLongLength", ContainingType.SpecialType: SpecialType.System_Array,
            ReturnType.SpecialType: SpecialType.System_Int64,
            Parameters: [{ RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 }] } &&
        call.Arguments is [{ ArgumentKind: ArgumentKind.Explicit,
            Value.ConstantValue: { HasValue: true, Value: 0 } }];

    internal static bool TryFreshBoundedQuery(IOperation operation,
        CancellationToken token, out IOperation extent, out BoundedArrayQuery query)
    {
        extent = null!;
        return TryBoundedArrayQuery(operation, out var receiver, out query) &&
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
            !HasOnlyLocalArrayReads(variable, owner, token, jagged: false, allowLongLength: true))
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
            bounds.Min < 0 || bounds.Min > bounds.Max || bounds.Max > 256)
            return false;
        // Shape queries are valid for empty arrays; element reads separately require a positive minimum.
        extent = dimension;
        minimumLength = (int)bounds.Min;
        return true;
    }
}
