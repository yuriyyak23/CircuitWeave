using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed partial class TransactionLocalReceivers
{
    internal sealed record SpanView(IOperation Array, int Offset, int? Length, bool ReadOnly);
    private readonly Dictionary<ILocalSymbol, SpanView> spans = new(SymbolEqualityComparer.Default);

    internal SpanView? SpanOf(ILocalSymbol local) => spans.GetValueOrDefault(local);

    internal bool IsSpanIndex(IPropertyReferenceOperation property) =>
        property is { Instance: ILocalReferenceOperation local, Property.IsIndexer: true,
            Arguments: [{ Value.Type.SpecialType: SpecialType.System_Int32 }],
            Type.SpecialType: SpecialType.System_Byte } &&
        spans.ContainsKey(local.Local) &&
        SymbolEqualityComparer.Default.Equals(property.Property.ContainingType, local.Type);

    private void CollectSpans(IBlockOperation block, Compilation compilation, CancellationToken token)
    {
        var core = compilation.GetSpecialType(SpecialType.System_Byte).ContainingAssembly;
        var mutable = core.GetTypeByMetadataName("System.Span`1");
        var immutable = core.GetTypeByMetadataName("System.ReadOnlySpan`1");
        static InvalidDataException Invalid() => new("Expected an immutable local byte span or constant forward range.");
        static int Endpoint(IOperation? value)
        {
            if (value is IConversionOperation { IsImplicit: true, Operand: var operand }) value = operand;
            return value?.ConstantValue is { HasValue: true, Value: int n } && n is >= 0 and <= RamAllocationPlan.MaximumBankElements
                ? n : throw Invalid();
        }
        foreach (var declaration in block.DescendantsAndSelf().OfType<IVariableDeclaratorOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (declaration.Symbol.Type is not INamedTypeSymbol { IsRefLikeType: true,
                TypeArguments: [{ SpecialType: SpecialType.System_Byte }] } type) continue;
            bool readOnly = SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, immutable);
            if (!readOnly && !SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, mutable)) continue;
            if (declaration.Symbol.RefKind != RefKind.None || declaration.Initializer?.Value is not { } source)
                throw Invalid();
            SpanView view;
            if (source is IConversionOperation { Operand: { Type: IArrayTypeSymbol
                    { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } } array } conversion &&
                (conversion.OperatorMethod is null ||
                 SymbolEqualityComparer.Default.Equals(conversion.OperatorMethod.ContainingType, type)))
                view = new(array, 0, null, readOnly);
            else if (source is ILocalReferenceOperation copy && SpanOf(copy.Local) is { } copied &&
                SymbolEqualityComparer.Default.Equals(copy.Type, type))
                view = copied;
            else if (source is IImplicitIndexerReferenceOperation { Instance: ILocalReferenceOperation parent,
                Argument: IRangeOperation range, IndexerSymbol: IMethodSymbol { Name: "Slice" } slice } &&
                SymbolEqualityComparer.Default.Equals(slice.ContainingType, type) &&
                SpanOf(parent.Local) is { } prior && prior.ReadOnly == readOnly)
            {
                int start = range.LeftOperand is null ? 0 : Endpoint(range.LeftOperand);
                // An omitted end is provable only for a view whose length was
                // already fixed by a preceding slice.
                int end = range.RightOperand is null
                    ? prior.Length ?? throw Invalid()
                    : Endpoint(range.RightOperand);
                // The exact backing extent and each indexed access are checked by RoslynMemoryAccessAnalysis.
                if (start > end || end > (prior.Length ?? RamAllocationPlan.MaximumBankElements) ||
                    prior.Offset + end > RamAllocationPlan.MaximumBankElements) throw Invalid();
                view = new(prior.Array, prior.Offset + start, end - start, readOnly);
            }
            else throw Invalid();
            spans.Add(declaration.Symbol, view);
        }
        foreach (var local in block.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (!spans.ContainsKey(local.Local)) continue;
            if (local.Parent is IPropertyReferenceOperation access && IsSpanIndex(access) ||
                local.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation copy }
                    && spans.ContainsKey(copy.Symbol) ||
                local.Parent is IImplicitIndexerReferenceOperation { Parent: IVariableInitializerOperation
                    { Parent: IVariableDeclaratorOperation next } } && spans.ContainsKey(next.Symbol)) continue;
            throw Invalid();
        }
    }
}
