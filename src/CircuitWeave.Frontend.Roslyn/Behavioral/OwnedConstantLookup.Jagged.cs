using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class OwnedConstantLookup
{
    internal sealed record JaggedRows(IOperation Index, int First, int Last, int[] Lengths,
        IReadOnlyList<IOperation?> Entries)
    {
        internal int MinimumLength { get; } = Lengths.Skip(First).Take(Last - First + 1).Min();
        internal int MaximumLength { get; } = Lengths.Skip(First).Take(Last - First + 1).Max();
    }

    internal static bool IsTable(IArrayCreationOperation creation) =>
        TryReadTable(creation, out _, out _, out _) || TryReadJagged(creation, out _, out _, out _);

    internal static bool IsRowConsumer(IArrayElementReferenceOperation row)
    {
        IOperation operand = row;
        while (operand.Parent is IParenthesizedOperation group) operand = group;
        return operand.Parent is IArrayElementReferenceOperation read && ReferenceEquals(read.ArrayReference, operand) ||
            operand.Parent is IPropertyReferenceOperation property &&
                (IsLengthReceiver(property, operand) || IsLongLengthReceiver(property, operand)) ||
            operand.Parent is IInvocationOperation call &&
                (IsDimensionReceiver(call, operand) || IsLongDimensionReceiver(call, operand));
    }

    private static bool TryRows(IOperation receiver,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, CancellationToken token,
        ref int budget, int depth, bool correlate, out JaggedRows rows)
    {
        rows = null!;
        if (depth >= 32 || Unwrap(receiver) is not IArrayElementReferenceOperation
                { Indices: [var index], Type: IArrayTypeSymbol } row) return false;
        IOperation source = Unwrap(row.ArrayReference);
        IArrayCreationOperation? creation = source as IArrayCreationOperation;
        if (source is ILocalReferenceOperation local && tables is not null)
            tables.TryGetValue(local.Local, out creation);
        if (!TryReadJagged(creation, out var array, out var lengths, out var entries) ||
            !SymbolEqualityComparer.Default.Equals(row.ArrayReference.Type, array) ||
            !SymbolEqualityComparer.Default.Equals(row.Type, array.ElementType) ||
            !TryIndexRange(index, tables, ref budget, token, out var range, depth + 1, correlate) ||
            range.Min < 0 || range.Max < range.Min || range.Max >= lengths.Length) return false;
        rows = new(index, (int)range.Min, (int)range.Max, lengths, entries);
        return true;
    }

    internal static bool TryRowQuery(IOperation query,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, CancellationToken token,
        out JaggedRows rows, SemanticModel? sourceModel = null)
    {
        rows = null!;
        int budget = 2048;
        if (RowReceiver(query) is not { } receiver ||
            Unwrap(receiver) is not IArrayElementReferenceOperation { Indices: [var index] } row ||
            !TryRows(IndexProofRead(row, sourceModel, token), tables, token, ref budget, 0, true, out rows))
            return false;
        rows = rows with { Index = index };
        return true;
    }

    private static IOperation? RowReceiver(IOperation query) => query switch
    {
        IPropertyReferenceOperation { Instance: { } source } property
            when IsLengthReceiver(property, source) || IsLongLengthReceiver(property, source) => source,
        IInvocationOperation { Instance: { } source } call
            when IsDimensionReceiver(call, source) || IsLongDimensionReceiver(call, source) => source,
        _ => null
    };

    internal static int RowValue(IOperation query, int length) => query switch
    {
        IPropertyReferenceOperation { Property.Name: "Rank" } => 1,
        IInvocationOperation { TargetMethod.Name: "GetLowerBound" } => 0,
        IInvocationOperation { TargetMethod.Name: "GetUpperBound" } => length - 1,
        _ => length
    };

    internal static bool TryJaggedRead(IArrayElementReferenceOperation read,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, CancellationToken token,
        out JaggedRows rows, out int firstAddress, out int lastAddress, SemanticModel? sourceModel = null)
    {
        rows = null!;
        firstAddress = lastAddress = -1;
        int budget = 2048;
        if (read.Indices is not [_] ||
            read.ArrayReference.Type is not IArrayTypeSymbol rowType ||
            !SymbolEqualityComparer.Default.Equals(rowType.ElementType, read.Type) ||
            Unwrap(read.ArrayReference) is not IArrayElementReferenceOperation { Indices: [var index] })
            return false;
        var proof = IndexProofRead(read, sourceModel, token);
        var column = proof.Indices[0];
        if (!TryRows(proof.ArrayReference, tables, token, ref budget, 0, true, out rows) ||
            !TryIndexRange(column, tables, ref budget, token, out var range) ||
            range.Min < 0 || range.Max < range.Min || range.Max >= rows.MaximumLength)
            return false;

        // A flattened address alone cannot prove a column is in its own row.
        // For two choices on the same stable selector, check each possible pair.
        if (range.Max >= rows.MinimumLength &&
            !ProvePairs(rows, column, tables, ref budget, token) &&
            !ProveFromEnd(rows, column, tables, ref budget, token)) return false;
        firstAddress = rows.Lengths.Take(rows.First).Sum() + (int)range.Min;
        lastAddress = rows.Lengths.Take(rows.Last).Sum() +
            Math.Min(rows.Lengths[rows.Last] - 1, (int)range.Max);
        rows = rows with { Index = index };
        return firstAddress <= lastAddress && lastAddress < rows.Entries.Count;
    }

    // Both row expressions still execute at their original sites. Only their
    // values are equated, and only for the same stable built-in expression.
    private static bool ProveFromEnd(JaggedRows rows, IOperation column,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, ref int budget, CancellationToken token)
    {
        IOperation query = Unwrap(column);
        int minimum = 0, maximum = 0;
        if (query is IBinaryOperation { OperatorKind: BinaryOperatorKind.Subtract,
                IsLifted: false, OperatorMethod: null, Type.SpecialType: SpecialType.System_Int32 } subtract)
        {
            if (!TryIndexRange(subtract.RightOperand, tables, ref budget, token, out var distance) ||
                distance.Min < 0 || distance.Max < distance.Min || distance.Max > rows.MinimumLength) return false;
            minimum = (int)distance.Min;
            maximum = (int)distance.Max;
            query = Unwrap(subtract.LeftOperand);
        }
        if (RowReceiver(query) is not { } receiver ||
            query is IPropertyReferenceOperation { Property.Name: "Rank" } or
                IInvocationOperation { TargetMethod.Name: "GetLowerBound" } ||
            !TryRows(receiver, tables, token, ref budget, 0, true, out var selected) ||
            !rows.Lengths.AsSpan().SequenceEqual(selected.Lengths) ||
            !SameIndex(rows.Index, selected.Index, ref budget, token))
            return false;
        int adjustment = query is IInvocationOperation { TargetMethod.Name: "GetUpperBound" } ? 1 : 0;
        return minimum + adjustment >= 1 && maximum + adjustment <= rows.MinimumLength;
    }

    private static bool SameIndex(IOperation left, IOperation right, ref int budget, CancellationToken token, int depth = 0)
    {
        token.ThrowIfCancellationRequested();
        if (depth >= 32 || --budget < 0) return false;
        left = Unwrap(left);
        right = Unwrap(right);
        if (!SymbolEqualityComparer.Default.Equals(left.Type, right.Type)) return false;
        if (left.ConstantValue.HasValue && right.ConstantValue.HasValue)
            return Equals(left.ConstantValue.Value, right.ConstantValue.Value);
        switch (left, right)
        {
            case (IParameterReferenceOperation { Parameter.RefKind: RefKind.None } a,
                  IParameterReferenceOperation b):
                return SymbolEqualityComparer.Default.Equals(a.Parameter, b.Parameter) &&
                    StableSelector(a, a.Parameter, ref budget, token);
            case (ILocalReferenceOperation { Local.RefKind: RefKind.None } a, ILocalReferenceOperation b):
                return SymbolEqualityComparer.Default.Equals(a.Local, b.Local) &&
                    StableSelector(a, a.Local, ref budget, token);
            case (IConditionalOperation { IsRef: false, WhenFalse: { } af } a,
                  IConditionalOperation { IsRef: false, WhenFalse: { } bf } b):
                if (!TrySelector(a.Condition, out var selector, out bool reverseA) ||
                    !TrySelector(b.Condition, out var other, out bool reverseB) ||
                    !SymbolEqualityComparer.Default.Equals(selector, other) ||
                    !StableSelector(a.Condition, selector!, ref budget, token)) return false;
                return SameIndex(a.WhenTrue, reverseA == reverseB ? b.WhenTrue : bf, ref budget, token, depth + 1) &&
                    SameIndex(af, reverseA == reverseB ? bf : b.WhenTrue, ref budget, token, depth + 1);
            case (IBinaryOperation a, IBinaryOperation b):
                return a.OperatorMethod is null && b.OperatorMethod is null && !a.IsLifted && !b.IsLifted &&
                    a.OperatorKind == b.OperatorKind && a.IsChecked == b.IsChecked &&
                    SameIndex(a.LeftOperand, b.LeftOperand, ref budget, token, depth + 1) &&
                    SameIndex(a.RightOperand, b.RightOperand, ref budget, token, depth + 1);
            case (IConversionOperation a, IConversionOperation b):
                return a.OperatorMethod is null && b.OperatorMethod is null &&
                    a.Conversion.IsNumeric && b.Conversion.IsNumeric && a.IsChecked == b.IsChecked &&
                    SameIndex(a.Operand, b.Operand, ref budget, token, depth + 1);
            default:
                return false;
        }
    }

    private static bool ProvePairs(JaggedRows rows, IOperation column,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, ref int budget, CancellationToken token)
    {
        if (!TryConditional(rows.Index, out var r) || !TryConditional(column, out var c) ||
            !TrySelector(r.Condition, out var selector, out bool reverseRow) ||
            !TrySelector(c.Condition, out var other, out bool reverseColumn) ||
            !SymbolEqualityComparer.Default.Equals(selector, other) ||
            !StableSelector(r.Condition, selector!, ref budget, token)) return false;
        foreach (bool value in new[] { true, false })
        {
            var x = value != reverseRow ? r.WhenTrue : r.WhenFalse!;
            var y = value != reverseColumn ? c.WhenTrue : c.WhenFalse!;
            if (!PureIndexValue(x, ref budget, token) || !PureIndexValue(y, ref budget, token) ||
                !TryIndexRange(x, tables, ref budget, token, out var rx) ||
                !TryIndexRange(y, tables, ref budget, token, out var cy) ||
                rx.Min < rows.First || rx.Max > rows.Last || rx.Min > rx.Max ||
                cy.Min < 0 || cy.Max < cy.Min) return false;
            for (int i = (int)rx.Min; i <= (int)rx.Max; i++)
                if (cy.Max >= rows.Lengths[i]) return false;
        }
        return true;
    }
}
