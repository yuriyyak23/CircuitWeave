using System.Collections.Immutable;
using System.Numerics;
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
                when IsSupportedBoundedArrayType(source.Type) &&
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
                when IsSupportedBoundedArrayType(source.Type) &&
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

    private static bool IsSupportedBoundedArrayType(ITypeSymbol? type) => type is IArrayTypeSymbol array &&
        (array.Rank == 1 && array.IsSZArray || array.Rank is >= 2 and <= 4 && !array.IsSZArray);

    internal static bool IsLongLengthReceiver(IPropertyReferenceOperation property, IOperation receiver) =>
        ReferenceEquals(property.Instance, receiver) && property.Arguments.IsEmpty &&
        property.Property is { Name: "LongLength", IsStatic: false, Type.SpecialType: SpecialType.System_Int64,
            ContainingType.SpecialType: SpecialType.System_Array } &&
        receiver.Type is IArrayTypeSymbol { Rank: 1, IsSZArray: true } or
            IArrayTypeSymbol { Rank: >= 2 and <= 4, IsSZArray: false };

    internal static bool IsLongDimensionReceiver(IInvocationOperation call, IOperation receiver) =>
        ReferenceEquals(call.Instance, receiver) &&
        receiver.Type is IArrayTypeSymbol { Rank: >= 1 and <= 4 } array &&
        (array.Rank == 1 ? array.IsSZArray : !array.IsSZArray) &&
        call.TargetMethod is { IsStatic: false, MethodKind: MethodKind.Ordinary, Arity: 0,
            Name: "GetLongLength", ContainingType.SpecialType: SpecialType.System_Array,
            ReturnType.SpecialType: SpecialType.System_Int64,
            Parameters: [{ RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 }] } &&
        call.Arguments is [{ ArgumentKind: ArgumentKind.Explicit,
            Value.Type.SpecialType: SpecialType.System_Int32, Value.ConstantValue: { HasValue: true, Value: int axis } }] &&
        axis >= 0 && axis < array.Rank;

    internal static bool TryFreshBoundedQuery(IOperation operation,
        CancellationToken token, out IOperation extent, out BoundedArrayQuery query)
    {
        extent = null!;
        return TryBoundedArrayQuery(operation, out var receiver, out query) &&
            TryFreshBoundedExtent(receiver, token, out extent, out _);
    }

    internal static bool TryFreshBoundedRectangularQuery(IOperation operation, CancellationToken token,
        out ImmutableArray<IOperation> extents, out BoundedArrayQuery query, out int axis)
    {
        extents = [];
        axis = -1;
        if (!TryBoundedArrayQuery(operation, out var receiver, out query) ||
            Unwrap(receiver) is not IArrayCreationOperation creation ||
            !TryBoundedRectangularCreation(creation, token, out _))
            return false;
        axis = BoundedArrayAxis(operation);
        extents = creation.DimensionSizes;
        return true;
    }

    internal static int BoundedArrayAxis(IOperation operation) =>
        operation is IInvocationOperation
            { Arguments: [{ Value.ConstantValue: { HasValue: true, Value: int axis } }] } ? axis : -1;

    // The local's dimensions are evaluated only at its declaration. Recover
    // their intervals here, never substitute the initializer into the use.
    private static bool TryShapeAllocation(IOperation receiver, ref int budget, CancellationToken token,
        out IArrayCreationOperation creation)
    {
        if (receiver is IArrayCreationOperation fresh)
        {
            creation = fresh;
            return true;
        }
        creation = null!;
        if (receiver is not ILocalReferenceOperation { SemanticModel: { } model } local ||
            local.Local.RefKind != RefKind.None ||
            local.Local.DeclaringSyntaxReferences is not [var site] || site.SyntaxTree != model.SyntaxTree ||
            model.GetEnclosingSymbol(local.Syntax.SpanStart, token) is not IMethodSymbol owner ||
            !SymbolEqualityComparer.Default.Equals(local.Local.ContainingSymbol, owner) ||
            model.GetOperation(site.GetSyntax(token), token) is not IVariableDeclaratorOperation
                { Initializer.Value: var initializer } variable ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol, local.Local) ||
            Unwrap(initializer) is not IArrayCreationOperation allocation ||
            !SymbolEqualityComparer.Default.Equals(allocation.Type, local.Local.Type) ||
            allocation.Syntax.Span.End > local.Syntax.SpanStart ||
            !HasOnlyLocalArrayReads(variable, owner, token, jagged: false, ref budget))
            return false;
        creation = allocation;
        return true;
    }

    // Even single-axis queries require a proof for every dimension. Keep
    // nested declarations under the original range proof's work/depth limits.
    private static bool TryBoundedShapeRange(IOperation operation, ref int budget, CancellationToken token,
        out (BigInteger Min, BigInteger Max) range, int depth, bool correlate)
    {
        range = default;
        if (operation is not (IPropertyReferenceOperation or IInvocationOperation) ||
            !TryBoundedArrayQuery(operation, out var receiver, out var query) ||
            !TryShapeAllocation(receiver, ref budget, token, out var creation) ||
            creation is not { Type: IArrayTypeSymbol array, DimensionSizes: var dimensions } ||
            RoslynBehavioralScalarBuilder.ScalarType(array.ElementType) is null ||
            dimensions.Length != array.Rank ||
            (creation.Initializer is not null &&
                (!array.IsSZArray || dimensions.Length != 1 ||
                 creation.Initializer.ElementValues.Length != 0 ||
                 dimensions[0].ConstantValue is not { HasValue: true, Value: 0 })))
            return false;

        BigInteger minProduct = BigInteger.One, maxProduct = BigInteger.One;
        (BigInteger Min, BigInteger Max) selected = default;
        int axis = BoundedArrayAxis(operation);
        for (int i = 0; i < dimensions.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var dimension = dimensions[i];
            if (dimension.Type?.SpecialType != SpecialType.System_Int32 ||
                !TryIndexRange(dimension, null, ref budget, token, out var bounds, depth + 1, correlate) ||
                bounds.Min < 0 || bounds.Min > bounds.Max || bounds.Max > 256)
                return false;
            minProduct *= bounds.Min;
            maxProduct *= bounds.Max;
            if (i == axis) selected = bounds;
        }
        if (maxProduct > 256 || axis >= dimensions.Length) return false;
        range = query switch
        {
            BoundedArrayQuery.Rank => (array.Rank, array.Rank),
            BoundedArrayQuery.LowerBound => (BigInteger.Zero, BigInteger.Zero),
            BoundedArrayQuery.UpperBound when axis >= 0 => (selected.Min - 1, selected.Max - 1),
            BoundedArrayQuery.Length or BoundedArrayQuery.LongLength when axis >= 0 => selected,
            BoundedArrayQuery.Length or BoundedArrayQuery.LongLength => (minProduct, maxProduct),
            _ => (BigInteger.MinusOne, BigInteger.MinusOne)
        };
        return query != BoundedArrayQuery.UpperBound || axis >= 0;
    }

    internal static bool TryLocalBoundedRectangularArray(IVariableDeclaratorOperation variable, IMethodSymbol owner,
        CancellationToken token, out IArrayCreationOperation creation)
    {
        creation = null!;
        if (variable.Symbol.RefKind != RefKind.None ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol.ContainingSymbol, owner) ||
            variable.Initializer is not { Value: var initializer } ||
            Unwrap(initializer) is not IArrayCreationOperation fresh ||
            !SymbolEqualityComparer.Default.Equals(variable.Symbol.Type, fresh.Type) ||
            !TryBoundedRectangularCreation(fresh, token, out var minimumExtents))
            return false;
        int indexBudget = 2048;
        if (!HasOnlyLocalArrayReads(variable, owner, token, jagged: false, validateElement: read =>
                TryProveRectangularIndices(read.Indices, minimumExtents, ref indexBudget, token)))
            return false;
        creation = fresh;
        return true;
    }

    private static bool TryBoundedRectangularCreation(IArrayCreationOperation creation, CancellationToken token,
        out ImmutableArray<int> minimumExtents)
    {
        int budget = 2048;
        return TryBoundedRectangularCreation(creation, token, ref budget, out minimumExtents);
    }

    private static bool TryBoundedRectangularCreation(IArrayCreationOperation creation, CancellationToken token,
        ref int budget, out ImmutableArray<int> minimumExtents)
    {
        minimumExtents = [];
        if (creation is not
            {
                Type: IArrayTypeSymbol { Rank: >= 2 and <= 4, IsSZArray: false } array,
                DimensionSizes: var dimensions,
                Initializer: null
            } || dimensions.Length != array.Rank ||
            RoslynBehavioralScalarBuilder.ScalarType(array.ElementType) is null ||
            TryReadShape(creation, out _, out _, out _, out _))
            return false;

        long maximumElements = 1;
        var minimums = ImmutableArray.CreateBuilder<int>(dimensions.Length);
        for (int axis = 0; axis < dimensions.Length; axis++)
        {
            token.ThrowIfCancellationRequested();
            IOperation dimension = dimensions[axis];
            if (dimension.Type?.SpecialType != SpecialType.System_Int32 ||
                !TryIndexRange(dimension, null, ref budget, token, out var bounds) ||
                bounds.Min < 0 || bounds.Min > bounds.Max || bounds.Max > 256)
                return false;
            maximumElements *= (long)bounds.Max;
            minimums.Add((int)bounds.Min);
        }
        if (maximumElements > 256) return false;
        minimumExtents = minimums.MoveToImmutable();
        return true;
    }

    private static bool TryProveRectangularIndices(ImmutableArray<IOperation> indices,
        ImmutableArray<int> minimumExtents, ref int budget, CancellationToken token)
    {
        if (indices.IsDefault || indices.Length != minimumExtents.Length) return false;
        for (int axis = 0; axis < indices.Length; axis++)
            if (indices[axis].Type?.SpecialType != SpecialType.System_Int32 ||
                !TryProveZeroArrayIndex(indices[axis], minimumExtents[axis], ref budget, token))
                return false;
        return true;
    }

    // Only the immediate shape of the framework empty array is observable here.
    // A stored or escaping array is outside this scalar projection.
    internal static bool TryEmptyArrayQuery(IOperation operation, out BoundedArrayQuery query)
    {
        query = default;
        return TryBoundedArrayQuery(operation, out var receiver, out query) &&
            receiver is IInvocationOperation invocation && IsFrameworkEmptyArray(invocation);
    }

    internal static bool IsOwnedEmptyArrayCall(IInvocationOperation invocation)
    {
        if (!IsFrameworkEmptyArray(invocation)) return false;
        IOperation receiver = invocation;
        while (receiver.Parent is IParenthesizedOperation parentheses) receiver = parentheses;
        return receiver.Parent is { } query && TryEmptyArrayQuery(query, out _) &&
            TryBoundedArrayQuery(query, out var exactReceiver, out _) && ReferenceEquals(exactReceiver, invocation);
    }

    // A semantic-model query for a syntax node need not return the same operation
    // tree as a query for its parent. Match the exact source receiver across trees.
    internal static bool IsOwnedEmptyArraySyntax(SemanticModel model, InvocationExpressionSyntax syntax,
        CancellationToken token)
    {
        if (!(syntax.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Empty" } or
                GenericNameSyntax { Identifier.ValueText: "Empty" }) ||
            model.GetOperation(syntax, token) is not IInvocationOperation invocation ||
            !IsFrameworkEmptyArray(invocation)) return false;
        ExpressionSyntax receiver = syntax;
        while (receiver.Parent is ParenthesizedExpressionSyntax parentheses) receiver = parentheses;
        if (receiver.Parent is not MemberAccessExpressionSyntax member || member.Expression != receiver)
            return false;
        SyntaxNode querySyntax = member.Parent is InvocationExpressionSyntax call && call.Expression == member
            ? call : member;
        return model.GetOperation(querySyntax, token) is { } query && TryEmptyArrayQuery(query, out _) &&
            TryBoundedArrayQuery(query, out var exactReceiver, out _) &&
            exactReceiver.Syntax.SyntaxTree == syntax.SyntaxTree && exactReceiver.Syntax.Span == syntax.Span;
    }

    private static bool IsFrameworkEmptyArray(IInvocationOperation invocation)
    {
        if (invocation.Instance is not null || !invocation.Arguments.IsEmpty ||
            invocation.TargetMethod is not { IsStatic: true, MethodKind: MethodKind.Ordinary, Name: "Empty",
                Arity: 1, ContainingType.SpecialType: SpecialType.System_Array,
                TypeArguments: [var element], ReturnType: IArrayTypeSymbol { IsSZArray: true, Rank: 1 } array } method ||
            RoslynBehavioralScalarBuilder.ScalarType(element) is null ||
            !SymbolEqualityComparer.Default.Equals(array.ElementType, element))
            return false;
        return method.ContainingType.GetMembers("Empty").OfType<IMethodSymbol>().Any(candidate =>
            SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, method.OriginalDefinition));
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

    internal static bool TryFreshBoundedRectangularRead(IArrayElementReferenceOperation read,
        CancellationToken token, out ImmutableArray<IOperation> extents)
    {
        extents = [];
        int indexBudget = 2048;
        if (Unwrap(read.ArrayReference) is not IArrayCreationOperation
                { Type: IArrayTypeSymbol array } creation ||
            !SymbolEqualityComparer.Default.Equals(read.Type, array.ElementType) ||
            read.Indices.IsDefaultOrEmpty || !IsZeroArrayValueRead(read) ||
            !TryBoundedRectangularCreation(creation, token, ref indexBudget, out var minimumExtents) ||
            !TryProveRectangularIndices(read.Indices, minimumExtents, ref indexBudget, token))
            return false;
        extents = creation.DimensionSizes;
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
            !HasOnlyLocalArrayReads(variable, owner, token, jagged: false))
            return false;
        creation = fresh;
        minimumLength = minimum;
        return true;
    }

    internal static bool TryBoundedZeroIndex(IArrayElementReferenceOperation read, int minimumLength,
        CancellationToken token, SemanticModel? sourceModel = null)
    {
        if (read.Indices is not [var index] || !IsZeroArrayValueRead(read)) return false;
        // CFG operations have no SemanticModel. Use the original expression
        // for the proof only. Lowering still evaluates the current CFG index.
        if (read.SemanticModel is null && sourceModel is not null &&
            sourceModel.SyntaxTree == read.Syntax.SyntaxTree &&
            Unwrap(read.ArrayReference) is ILocalReferenceOperation target &&
            sourceModel.GetOperation(read.Syntax, token) is IArrayElementReferenceOperation
                { Indices: [var sourceIndex] } original &&
            Unwrap(original.ArrayReference) is ILocalReferenceOperation source &&
            SymbolEqualityComparer.Default.Equals(target.Local, source.Local) &&
            sourceIndex.Syntax.Span == index.Syntax.Span &&
            SymbolEqualityComparer.Default.Equals(sourceIndex.Type, index.Type))
            index = sourceIndex;
        int budget = 2048;
        return TryProveZeroArrayIndex(index, minimumLength, ref budget, token);
    }

    private static bool IsZeroArrayValueRead(IArrayElementReferenceOperation read)
    {
        if (read.Syntax.AncestorsAndSelf().Any(node => node is RefExpressionSyntax or
                ArgumentSyntax { RefKindKeyword.RawKind: not 0 }))
            return false;
        for (IOperation current = read; current.Parent is { } parent; current = parent)
        {
            if (parent is IAssignmentOperation assignment && ReferenceEquals(assignment.Target, current) ||
                parent is IIncrementOrDecrementOperation increment && ReferenceEquals(increment.Target, current) ||
                parent is IArgumentOperation { Parameter.RefKind: not RefKind.None } or IAddressOfOperation)
                return false;
        }

        return true;
    }

    private static bool TryProveZeroArrayIndex(IOperation index, int minimumLength, ref int budget,
        CancellationToken token) =>
        minimumLength is >= 1 and <= 256 &&
        TryIndexRange(index, null, ref budget, token, out var bounds) &&
            bounds.Min >= 0 && bounds.Min <= bounds.Max && bounds.Max < minimumLength;

    private static bool TryFreshBoundedExtent(IOperation receiver, CancellationToken token,
        out IOperation extent, out int minimumLength)
    {
        extent = null!;
        minimumLength = 0;
        if (Unwrap(receiver) is not IArrayCreationOperation
            {
                Type: IArrayTypeSymbol { IsSZArray: true, Rank: 1 } array,
                DimensionSizes: [var dimension]
            } creation ||
            RoslynBehavioralScalarBuilder.ScalarType(array.ElementType) is null ||
            dimension.Type?.SpecialType != SpecialType.System_Int32 ||
            creation.Initializer is not null &&
                (creation.Initializer.ElementValues.Length != 0 ||
                 dimension.ConstantValue is not { HasValue: true, Value: 0 }))
            return false;

        // An array without an initializer contains only typed default values.
        // An explicit initializer is allowed only when it is empty and its extent
        // is exactly zero, so nonempty tables retain their own path.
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
