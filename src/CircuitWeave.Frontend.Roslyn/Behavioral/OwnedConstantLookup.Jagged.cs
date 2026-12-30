using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class OwnedConstantLookup
{
    internal sealed record JaggedRows(IOperation Index, int First, int Last, int[] Lengths,
        IReadOnlyList<IOperation?> Entries)
    {
        internal int MinimumLength => Lengths.AsSpan(First, Last - First + 1).ToArray().Min();
        internal int MaximumLength => Lengths.AsSpan(First, Last - First + 1).ToArray().Max();
    }

    internal static bool IsTable(IArrayCreationOperation creation) =>
        TryReadTable(creation, out _, out _, out _) || TryReadJagged(creation, out _, out _, out _);

    internal static bool IsRowConsumer(IArrayElementReferenceOperation row)
    {
        IOperation operand = row;
        while (operand.Parent is IParenthesizedOperation group) operand = group;
        return operand.Parent is IArrayElementReferenceOperation read && ReferenceEquals(read.ArrayReference, operand) ||
            operand.Parent is IPropertyReferenceOperation property && IsLengthReceiver(property, operand);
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

    internal static bool TryRowProperty(IPropertyReferenceOperation property,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, CancellationToken token,
        out JaggedRows rows)
    {
        rows = null!;
        int budget = 2048;
        return property.Instance is { } receiver && IsLengthReceiver(property, receiver) &&
            TryRows(receiver, tables, token, ref budget, 0, true, out rows);
    }

    internal static bool TryJaggedRead(IArrayElementReferenceOperation read,
        IReadOnlyDictionary<ILocalSymbol, IArrayCreationOperation>? tables, CancellationToken token,
        out JaggedRows rows, out int firstAddress, out int lastAddress)
    {
        rows = null!;
        firstAddress = lastAddress = -1;
        int budget = 2048;
        if (read.Indices is not [var column] ||
            read.ArrayReference.Type is not IArrayTypeSymbol rowType ||
            !SymbolEqualityComparer.Default.Equals(rowType.ElementType, read.Type) ||
            !TryRows(read.ArrayReference, tables, token, ref budget, 0, true, out rows) ||
            !TryIndexRange(column, tables, ref budget, token, out var range) ||
            range.Min < 0 || range.Max < range.Min || range.Max >= rows.MaximumLength)
            return false;

        // A flattened address alone cannot prove a column is in its own row.
        // For two choices on the same stable selector, check each possible pair.
        if (range.Max >= rows.MinimumLength &&
            !ProvePairs(rows, column, tables, ref budget, token)) return false;
        firstAddress = rows.Lengths.Take(rows.First).Sum() + (int)range.Min;
        lastAddress = rows.Lengths.Take(rows.Last).Sum() +
            Math.Min(rows.Lengths[rows.Last] - 1, (int)range.Max);
        return firstAddress <= lastAddress && lastAddress < rows.Entries.Count;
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
