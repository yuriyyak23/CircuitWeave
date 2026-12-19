using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed partial class TransactionLocalReceivers
{
    internal sealed record SpanView(IOperation Array, int Offset, int? Length, bool ReadOnly);
    private readonly Dictionary<ILocalSymbol, SpanView> spans = new(SymbolEqualityComparer.Default);

    // Only the exact framework calls validated below are view construction.
    // Other invocations still need an admitted receiver and helper body.
    private readonly HashSet<IInvocationOperation> spanSlices = new(ReferenceEqualityComparer.Instance);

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
        static SpanView Window(SpanView parent, int start, int end)
        {
            // The common memory analysis also checks each declaration against
            // the actual backing extent, even if the new local is never indexed.
            if (start > end || end > (parent.Length ?? RamAllocationPlan.MaximumBankElements) ||
                parent.Offset + end > RamAllocationPlan.MaximumBankElements) throw Invalid();
            return new(parent.Array, parent.Offset + start, end - start, parent.ReadOnly);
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
                view = Window(prior, start, end);
            }
            else if (source is IInvocationOperation
                {
                    Instance: ILocalReferenceOperation receiver,
                    TargetMethod: { Name: "Slice", IsStatic: false, IsGenericMethod: false },
                    Arguments.Length: 1 or 2
                } call && SpanOf(receiver.Local) is { } backing &&
                SymbolEqualityComparer.Default.Equals(receiver.Type, type) &&
                SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, type) &&
                SymbolEqualityComparer.Default.Equals(call.Type, type))
            {
                // Both arguments must be constant Int32 values. Named arguments
                // are resolved by formal ordinal, never by their source position.
                int Argument(int ordinal)
                {
                    var argument = call.Arguments.SingleOrDefault(a => a.Parameter?.Ordinal == ordinal);
                    if (argument is not { ArgumentKind: ArgumentKind.Explicit,
                        Parameter: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 },
                        Value.ConstantValue: { HasValue: true, Value: int n } } ||
                        n is < 0 or > RamAllocationPlan.MaximumBankElements) throw Invalid();
                    return n;
                }
                int start = Argument(0);
                int end = call.Arguments.Length == 2 ? start + Argument(1) : backing.Length ?? throw Invalid();
                view = Window(backing, start, end);
                spanSlices.Add(call);
            }
            else throw Invalid();
            spans.Add(declaration.Symbol, view);
        }
        foreach (var local in block.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (!spans.ContainsKey(local.Local)) continue;
            if (local.Parent is IInvocationOperation sliceCall && spanSlices.Contains(sliceCall) &&
                    ReferenceEquals(sliceCall.Instance, local) ||
                local.Parent is IPropertyReferenceOperation access && IsSpanIndex(access) ||
                local.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation copy }
                    && spans.ContainsKey(copy.Symbol) ||
                local.Parent is IImplicitIndexerReferenceOperation { Parent: IVariableInitializerOperation
                    { Parent: IVariableDeclaratorOperation next } } && spans.ContainsKey(next.Symbol)) continue;
            throw Invalid();
        }
    }
}
