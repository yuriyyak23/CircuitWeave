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

    private readonly HashSet<IObjectCreationOperation> spanCreations = new(ReferenceEqualityComparer.Instance);

    internal bool IsSpanCreation(IObjectCreationOperation creation) => spanCreations.Contains(creation);

    internal SpanView? SpanOf(ILocalSymbol local) => spans.GetValueOrDefault(local);

    internal bool IsSpanIndex(IPropertyReferenceOperation property) =>
        property is { Instance: ILocalReferenceOperation local, Property.IsIndexer: true,
            Arguments: [{ Value.Type.SpecialType: SpecialType.System_Int32 }],
            Type.SpecialType: SpecialType.System_Byte } &&
        spans.ContainsKey(local.Local) &&
        SymbolEqualityComparer.Default.Equals(property.Property.ContainingType, local.Type);

    private void CollectSpans(IBlockOperation block, Compilation compilation, CancellationToken token)
    {
        IAssemblySymbol core = compilation.GetSpecialType(SpecialType.System_Byte).ContainingAssembly;
        INamedTypeSymbol? mutable = core.GetTypeByMetadataName("System.Span`1");
        INamedTypeSymbol? immutable = core.GetTypeByMetadataName("System.ReadOnlySpan`1");
        static InvalidDataException Invalid() => new("Expected an immutable local byte span or constant bounded range.");
        // Depending on the language version Roslyn reports the framework
        // conversion as an intrinsic or as Span<T>.op_Implicit.
        static bool FrameworkView(IConversionOperation conversion) =>
            !conversion.Conversion.IsLifted && conversion.Conversion.Exists && (conversion.OperatorMethod is null ||
            conversion.OperatorMethod is { Name: "op_Implicit", IsStatic: true, Parameters.Length: 1 } method &&
            SymbolEqualityComparer.Default.Equals(method.ContainingType, conversion.Operand.Type) &&
            SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, conversion.Operand.Type) &&
            SymbolEqualityComparer.Default.Equals(method.ReturnType, conversion.Type));

        static int Endpoint(IOperation? value)
        {
            if (value is IConversionOperation { IsImplicit: true, Conversion.IsLifted: false, Operand: var operand }) value = operand;
            return value?.ConstantValue is { HasValue: true, Value: int n } && n is >= 0 and <= RamAllocationPlan.MaximumBankElements
                ? n : throw Invalid();
        }
        static int RangeEndpoint(IOperation value, int? length)
        {
            // A from-end index needs a known extent. Roslyn represents the
            // caret as a unary operation without a scalar constant value.
            if (value is IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat,
                OperatorMethod: null, IsLifted: false } unary)
            {
                int distance = Endpoint(unary.Operand);
                int extent = length ?? throw Invalid();
                return distance <= extent ? extent - distance : throw Invalid();
            }
            return Endpoint(value);
        }
        static SpanView Window(SpanView parent, int start, int end)
        {
            // The common memory analysis also checks each declaration against
            // the actual backing extent, even if the new local is never indexed.
            if (start > end || end > (parent.Length ?? RamAllocationPlan.MaximumBankElements) ||
                parent.Offset + end > RamAllocationPlan.MaximumBankElements) throw Invalid();
            return new(parent.Array, parent.Offset + start, end - start, parent.ReadOnly);
        }
        foreach (IVariableDeclaratorOperation declaration in block.DescendantsAndSelf().OfType<IVariableDeclaratorOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (declaration.Symbol.Type is not INamedTypeSymbol { IsRefLikeType: true,
                TypeArguments: [{ SpecialType: SpecialType.System_Byte }] } type) continue;
            bool readOnly = SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, immutable);
            if (!readOnly && !SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, mutable)) continue;
            if (declaration.Symbol.RefKind != RefKind.None || declaration.Initializer?.Value is not { } source)
                throw Invalid();
            SpanView view;
            if (source is IConversionOperation { Conversion.IsLifted: false, Operand: { Type: IArrayTypeSymbol
                    { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } } array } conversion &&
                (conversion.OperatorMethod is null ||
                 SymbolEqualityComparer.Default.Equals(conversion.OperatorMethod.ContainingType, type)))
                view = new(array, 0, null, readOnly);
            else if (source is IObjectCreationOperation creation &&
                SymbolEqualityComparer.Default.Equals(creation.Type, type) &&
                creation.Constructor is { IsStatic: false, IsGenericMethod: false,
                    Parameters.Length: 3 } constructor &&
                SymbolEqualityComparer.Default.Equals(constructor.ContainingType, type) &&
                constructor.Parameters[0].Type is IArrayTypeSymbol
                    { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } &&
                constructor.Parameters[1].Type.SpecialType == SpecialType.System_Int32 &&
                constructor.Parameters[2].Type.SpecialType == SpecialType.System_Int32 &&
                creation.Initializer is null)
            {
                IOperation Argument(int ordinal)
                {
                    IArgumentOperation? argument = creation.Arguments.SingleOrDefault(a => a.Parameter?.Ordinal == ordinal);
                    if (argument is not { ArgumentKind: ArgumentKind.Explicit,
                        Parameter.RefKind: RefKind.None } ||
                        !SymbolEqualityComparer.Default.Equals(argument.Parameter!.Type,
                            constructor.Parameters[ordinal].Type)) throw Invalid();
                    return argument.Value;
                }
                IOperation backingArray = Argument(0);
                if (!SymbolEqualityComparer.Default.Equals(backingArray.Type, constructor.Parameters[0].Type)) throw Invalid();
                if (Argument(1).ConstantValue is not { HasValue: true, Value: int start } ||
                    Argument(2).ConstantValue is not { HasValue: true, Value: int length } ||
                    start < 0 || length < 0) throw Invalid();
                if (start > RamAllocationPlan.MaximumBankElements - length) throw Invalid();
                view = new(backingArray, start, length, readOnly);
                spanCreations.Add(creation);
            }
            else if (source is ILocalReferenceOperation copy && SpanOf(copy.Local) is { } copied &&
                SymbolEqualityComparer.Default.Equals(copy.Type, type))
                view = copied;
            else if (readOnly && source is IConversionOperation
                { IsImplicit: true, Operand: ILocalReferenceOperation mutableSource } readOnlyConversion &&
                FrameworkView(readOnlyConversion) &&
                SpanOf(mutableSource.Local) is { ReadOnly: false } mutableView &&
                mutableSource.Type is INamedTypeSymbol mutableSourceType &&
                SymbolEqualityComparer.Default.Equals(mutableSourceType.OriginalDefinition, mutable) &&
                SymbolEqualityComparer.Default.Equals(source.Type, type))
                view = mutableView with { ReadOnly = true };
            else if (source is IImplicitIndexerReferenceOperation { Instance: ILocalReferenceOperation parent,
                Argument: IRangeOperation range, IndexerSymbol: IMethodSymbol { Name: "Slice" } slice } &&
                SymbolEqualityComparer.Default.Equals(slice.ContainingType, type) &&
                SpanOf(parent.Local) is { } prior && prior.ReadOnly == readOnly)
            {
                int start = range.LeftOperand is null ? 0 : RangeEndpoint(range.LeftOperand, prior.Length);
                // An omitted end is provable only for a view whose length was
                // already fixed by a preceding slice.
                int end = range.RightOperand is null
                    ? prior.Length ?? throw Invalid()
                    : RangeEndpoint(range.RightOperand, prior.Length);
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
                    IArgumentOperation? argument = call.Arguments.SingleOrDefault(a => a.Parameter?.Ordinal == ordinal);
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
        foreach (ILocalReferenceOperation local in block.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (!spans.ContainsKey(local.Local)) continue;
            if (local.Parent is IInvocationOperation sliceCall && spanSlices.Contains(sliceCall) &&
                    ReferenceEquals(sliceCall.Instance, local) ||
                local.Parent is IPropertyReferenceOperation access && IsSpanIndex(access) ||
                local.Parent is IConversionOperation { IsImplicit: true, Conversion.IsLifted: false,
                    Parent: IVariableInitializerOperation { Parent: IVariableDeclaratorOperation convertedCopy } } converted
                    && FrameworkView(converted) && spans.ContainsKey(convertedCopy.Symbol) ||
                local.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation copy }
                    && spans.ContainsKey(copy.Symbol) ||
                local.Parent is IImplicitIndexerReferenceOperation { Parent: IVariableInitializerOperation
                    { Parent: IVariableDeclaratorOperation next } } && spans.ContainsKey(next.Symbol)) continue;
            throw Invalid();
        }
    }
}
