using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.FlowAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Scalar replacement for exact nonescaping receivers. Formal images explicitly
/// attest non-null storage identity. Local allocations always have distinct identities.</summary>
internal sealed partial class TransactionLocalReceivers
{
    internal sealed record Slot(string StorageId, IFieldSymbol Field, ulong? Initial)
    {
        internal string Id => StorageId + "." + Field.Name;
    }
    internal List<Slot> Slots { get; } = [];
    internal Dictionary<ISymbol, Dictionary<string, int>> Locations { get; } = new(SymbolEqualityComparer.Default);
    internal Dictionary<IMethodSymbol, TransactionHelperFlow> Updates { get; } = new(SymbolEqualityComparer.Default);

    private readonly Dictionary<ILocalSymbol, (int First, int End)> inductionRanges =
        new(SymbolEqualityComparer.Default);

    internal bool TryInductionRange(ILocalSymbol local, out (int First, int End) range) =>
        inductionRanges.TryGetValue(local, out range);

    // The CFG operation is the call site, not its span. Bind once per admitted
    // receiver graph. Argument evaluation still runs in the caller on every use.
    private readonly Dictionary<IInvocationOperation, TransactionHelperFlow.CallEdge> calls =
        new(ReferenceEqualityComparer.Instance);

    internal TransactionHelperFlow.CallEdge BindCall(IInvocationOperation call)
    {
        if (calls.TryGetValue(call, out TransactionHelperFlow.CallEdge? edge)) return edge;
        if (!Updates.TryGetValue(call.TargetMethod, out TransactionHelperFlow? body) ||
            call.Arguments.Length != call.TargetMethod.Parameters.Length)
            throw new InvalidDataException("Unbound receiver helper call.");
        ImmutableArray<IArgumentOperation> arguments = TransactionHelperFlow.Actuals(call).ToImmutableArray();
        HashSet<IParameterSymbol> seen = new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
        foreach (IArgumentOperation a in arguments)
            if (a.ArgumentKind != ArgumentKind.Explicit || a.Parameter is not { RefKind: RefKind.None } formal ||
                !SymbolEqualityComparer.Default.Equals(formal.ContainingSymbol, call.TargetMethod) || !seen.Add(formal))
                throw new InvalidDataException("Ambiguous receiver helper parameter binding.");
        calls.Add(call, edge = new(body, arguments));
        return edge;
    }

    // A local view is an immutable name for one admitted backing formal. It
    // creates neither a new logical bank nor an independent SSA version chain.
    private readonly Dictionary<ILocalSymbol, IParameterSymbol> views = new(SymbolEqualityComparer.Default);
    internal bool IsView(ILocalSymbol local) => views.ContainsKey(local);
    private IMethodSymbol? owner;
    private readonly Dictionary<IParameterSymbol, IParameterSymbol> backings = new(SymbolEqualityComparer.Default);
    internal IParameterSymbol Canonical(IParameterSymbol root) => backings.GetValueOrDefault(root, root);
    // Roslyn saves the array receiver before evaluating a conditional index.
    // Bind that exact CFG object, never a capture ordinal from another graph.
    private readonly Dictionary<IOperation, IParameterSymbol> arrayCaptures = new(ReferenceEqualityComparer.Instance);
    internal bool IsArrayCapture(IOperation operation) => arrayCaptures.ContainsKey(operation);

    internal void BindArrayCaptures(BasicBlock[] blocks, Compilation compilation, CancellationToken token)
    {
        if (arrayCaptures.Count != 0) return;
        List<(BasicBlock Block, IOperation Op)> operations = [];
        int remaining = 8192;
        foreach (var block in blocks)
        foreach (var root in block.Operations.Cast<IOperation?>().Append(block.BranchValue).OfType<IOperation>())
        foreach (var op in root.DescendantsAndSelf())
        {
            token.ThrowIfCancellationRequested();
            if (--remaining < 0) return; // No binding has been published yet.
            if (op is IFlowCaptureOperation or IFlowCaptureReferenceOperation) operations.Add((block, op));
        }
        var references = operations.Where(item => item.Op is IFlowCaptureReferenceOperation)
            .ToLookup(item => ((IFlowCaptureReferenceOperation)item.Op).Id);
        foreach (var group in operations.Where(item => item.Op is IFlowCaptureOperation)
                     .GroupBy(item => ((IFlowCaptureOperation)item.Op).Id))
        {
            token.ThrowIfCancellationRequested();
            // A conditional receiver may have several definitions, but it
            // can be erased only if every arm names the same canonical bank.
            var uses = references[group.Key];
            if (!uses.Any()) continue;
            Dictionary<BasicBlock, int> definitions = new();
            IParameterSymbol? backing = null;
            ITypeSymbol? capturedType = null;
            ControlFlowRegion? region = null;
            foreach (var (definition, op) in group)
            {
                token.ThrowIfCancellationRequested();
                int position = definition.Operations.IndexOf(op);
                if (position < 0 || op is not IFlowCaptureOperation capture ||
                    definitions.ContainsKey(definition)) break;
                ControlFlowRegion? scope = definition.EnclosingRegion;
                while (scope is not null && !scope.CaptureIds.Contains(group.Key)) scope = scope.EnclosingRegion;
                if (scope is null || region is not null && !ReferenceEquals(scope, region)) break;
                region = scope;
                IOperation value = OwnedConstantLookup.Unwrap(capture.Value);
                if (value is IConversionOperation { IsImplicit: true, IsTryCast: false, OperatorMethod: null,
                        Conversion: { Exists: true, IsReference: true, IsUserDefined: false } } conversion &&
                    SymbolEqualityComparer.Default.Equals(conversion.Type, compilation.GetSpecialType(SpecialType.System_Array)))
                    value = OwnedConstantLookup.Unwrap(conversion.Operand);
                // The source pass already rejects reassignment and escape of
                // local views. Capturing a view retains its original storage.
                if (TransactionStorageIdentity.ResolveByteArray(value, views, null, owner) is not { } root ||
                    root.RefKind != RefKind.None || !SymbolEqualityComparer.Default.Equals(root.ContainingSymbol, owner) ||
                    capture.Value.Type is null ||
                    capturedType is not null && !SymbolEqualityComparer.Default.Equals(capturedType, capture.Value.Type) ||
                    backing is not null && !SymbolEqualityComparer.Default.Equals(Canonical(backing), Canonical(root)))
                    break;
                definitions.Add(definition, position);
                capturedType = capture.Value.Type;
                backing = root;
            }
            if (backing is null || region is null || definitions.Count != group.Count()) continue;
            bool ValidUse((BasicBlock Block, IOperation Op) use)
            {
                if (!SymbolEqualityComparer.Default.Equals(use.Op.Type, capturedType)) return false;
                if (definitions.TryGetValue(use.Block, out int position))
                {
                    var definition = use.Block;
                    IOperation root = use.Op;
                    while (root.Parent is { } parent) root = parent;
                    if (!ReferenceEquals(root, definition.BranchValue) && definition.Operations.IndexOf(root) <= position)
                        return false;
                }
                if (use.Op.Parent is IArrayElementReferenceOperation element &&
                    ReferenceEquals(element.ArrayReference, use.Op))
                    return use.Op.Type is IArrayTypeSymbol;
                IOperation operand = use.Op;
                while (operand.Parent is IConversionOperation or IParenthesizedOperation) operand = operand.Parent;
                return operand.Parent is IArgumentOperation { Parent: IInvocationOperation call } &&
                    TransactionArrayCopy.TryBind(call, compilation, out var copy) &&
                    (ReferenceEquals(copy.Source, use.Op) || ReferenceEquals(copy.Destination, use.Op));
            }
            if (!uses.All(ValidUse)) continue;

            // Same-block uses follow the definition. Every other backward
            // path must reach a definition before leaving the capture region.
            Stack<BasicBlock> pending = new(uses.Select(use => use.Block));
            HashSet<BasicBlock> seen = [];
            bool dominated = true;
            while (pending.TryPop(out var block))
            {
                token.ThrowIfCancellationRequested();
                if (definitions.ContainsKey(block) || !seen.Add(block)) continue;
                ControlFlowRegion? scope = block.EnclosingRegion;
                while (scope is not null && !ReferenceEquals(scope, region)) scope = scope.EnclosingRegion;
                if (scope is null) { dominated = false; break; }
                if (block.Predecessors.Length == 0) { dominated = false; break; }
                foreach (var edge in block.Predecessors) pending.Push(edge.Source);
            }
            if (!dominated) continue;
            foreach (var item in group) arrayCaptures.Add(item.Op, backing);
            foreach (var use in uses) arrayCaptures.Add(use.Op, backing);
        }
    }

    internal IParameterSymbol Backing(IOperation? operation) =>
        operation is not null && arrayCaptures.TryGetValue(operation, out var saved) ? Canonical(saved) :
        Canonical(TransactionStorageIdentity.ResolveByteArray(operation, views, null, owner)
        ?? throw new InvalidDataException("Memory view requires an exact byte-array backing formal."));

    internal bool IsViewBinding(ISimpleAssignmentOperation assignment) =>
        assignment is { IsImplicit: true, IsRef: false, Target: ILocalReferenceOperation target } &&
        views.TryGetValue(target.Local, out IParameterSymbol? root) &&
        SymbolEqualityComparer.Default.Equals(root, Backing(assignment.Value));

    internal static ISymbol? Symbol(IOperation? op) => op switch
    {
        ILocalReferenceOperation local => local.Local,
        IParameterReferenceOperation formal => formal.Parameter,
        _ => null
    };
    internal int ResolveField(Dictionary<string, int> locations, IFieldSymbol field) =>
        locations.TryGetValue(field.Name, out int index) &&
        SymbolEqualityComparer.Default.Equals(Slots[index].Field, field) ? index :
            throw new InvalidDataException("Field is outside the bound receiver storage.");

    internal int FieldIndex(IFieldReferenceOperation field) =>
        Symbol(field.Instance) is { } receiver && Locations.TryGetValue(receiver, out Dictionary<string, int>? fields) &&
        fields.TryGetValue(field.Field.Name, out int index) &&
        SymbolEqualityComparer.Default.Equals(Slots[index].Field, field.Field) ? index : -1;
    internal bool IsField(IFieldReferenceOperation field) => FieldIndex(field) >= 0;
    internal bool IsUpdate(IInvocationOperation call) => Symbol(call.Instance) is { } receiver &&
        Locations.ContainsKey(receiver) && Updates.ContainsKey(call.TargetMethod) &&
        call.Arguments.Length == call.TargetMethod.Parameters.Length &&
        call.Arguments.All(a => a.ArgumentKind == ArgumentKind.Explicit && a.Parameter?.RefKind == RefKind.None);

    internal static TransactionLocalReceivers Collect(Compilation compilation, IMethodSymbol root, IOperation body,
        ImmutableArray<RamReceiverImage> images, Func<SyntaxTree, bool> isPinned, CancellationToken token, IReadOnlyDictionary<int, int>? memoryBackings = null)
    {
        TransactionLocalReceivers result = new TransactionLocalReceivers { owner = root };
        if (memoryBackings is not null)
            foreach ((int ordinal, int backing) in memoryBackings)
                result.backings.Add(root.Parameters[ordinal], root.Parameters[backing]);
        static InvalidDataException Invalid() => new("RAM receivers require pinned, non-null, nonescaping objects with exact storage identities and bounded field updates.");
        Dictionary<string, (ITypeSymbol Type, Dictionary<string, int> Fields)> storage = new Dictionary<string, (ITypeSymbol Type, Dictionary<string, int> Fields)>(StringComparer.Ordinal);
        void Bind(ISymbol symbol, ITypeSymbol type, string id, RamReceiverImage? image)
        {
            if (type is not INamedTypeSymbol { IsSealed: true, IsRecord: false, IsGenericType: false,
                    BaseType.SpecialType: SpecialType.System_Object } owner ||
                owner.DeclaringSyntaxReferences is not [var site] || !isPinned(site.SyntaxTree) ||
                owner.GetAttributes().Length != 0 || owner.StaticConstructors.Length != 0 ||
                owner.GetMembers().Any(m => m is not (IFieldSymbol or IMethodSymbol
                    { MethodKind: MethodKind.Ordinary or MethodKind.Constructor }))) throw Invalid();
            IFieldSymbol[] fields = owner.GetMembers().OfType<IFieldSymbol>().OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
            if (fields.Length is < 1 or > 16 || image is not null && image.Fields.Count != fields.Length) throw Invalid();
            bool alias = storage.TryGetValue(id, out (ITypeSymbol Type, Dictionary<string, int> Fields) prior);
            if (alias && !SymbolEqualityComparer.Default.Equals(type, prior.Type)) throw Invalid();
            Dictionary<string, int> indices = alias ? prior.Fields : new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (IFieldSymbol? field in fields)
            {
                if (field is not { IsStatic: false, IsReadOnly: false, IsVolatile: false } ||
                    field.Type.SpecialType is not (SpecialType.System_Byte or SpecialType.System_Int32) ||
                    field.GetAttributes().Length != 0 || field.DeclaringSyntaxReferences is not [var fieldSite] ||
                    fieldSite.GetSyntax(token) is not VariableDeclaratorSyntax { Initializer: null }) throw Invalid();
                ulong? initial = null;
                if (image is not null)
                {
                    if (!image.Fields.TryGetValue(field.Name, out int value) ||
                        field.Type.SpecialType == SpecialType.System_Byte && (uint)value > 255) throw Invalid();
                    initial = unchecked((uint)value);
                }
                if (alias)
                {
                    if (result.Slots[indices[field.Name]].Initial != initial) throw Invalid();
                    continue;
                }
                if (result.Slots.Count >= 32) throw Invalid();
                indices.Add(field.Name, result.Slots.Count);
                result.Slots.Add(new(id, field, initial));
            }
            if (!alias) storage.Add(id, (type, indices));
            result.Locations.Add(symbol, indices);
        }
        if (!images.IsDefault)
        foreach (RamReceiverImage? image in images)
        {
            if (image is null || (uint)image.ParameterOrdinal >= root.Parameters.Length ||
                image.StorageId is not { Length: > 0 and <= 64 } || image.Fields is null ||
                image.StorageId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) throw Invalid();
                IParameterSymbol p = root.Parameters[image.ParameterOrdinal];
            Bind(p, p.Type, "object:" + image.StorageId, image);
        }
        foreach (IVariableDeclaratorOperation declaration in body.DescendantsAndSelf().OfType<IVariableDeclaratorOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (MemoryType(declaration.Symbol.Type))
            {
                IParameterSymbol backing = result.Backing(declaration.Initializer?.Value);
                if (declaration.Symbol.RefKind != RefKind.None ||
                    !SymbolEqualityComparer.Default.Equals(backing.ContainingSymbol, root)) throw Invalid();
                result.views.Add(declaration.Symbol, backing);
                continue;
            }
            if (declaration.Symbol.Type.TypeKind != TypeKind.Class) continue;
            if (declaration.Symbol.RefKind != RefKind.None) throw Invalid();
            if (Symbol(declaration.Initializer?.Value) is { } source && result.Locations.TryGetValue(source, out Dictionary<string, int>? existing))
                result.Locations.Add(declaration.Symbol, existing);
            else if (declaration.Initializer?.Value is IObjectCreationOperation
                { Constructor.IsImplicitlyDeclared: true, Arguments.Length: 0, Initializer: null } creation &&
                SymbolEqualityComparer.Default.Equals(declaration.Symbol.Type, creation.Type))
                Bind(declaration.Symbol, declaration.Symbol.Type, $"local:{declaration.Syntax.SpanStart}", null);
            else throw Invalid();
        }
        if (result.views.Count != 0)
        foreach (ILocalReferenceOperation use in body.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (!result.IsView(use.Local)) continue;
            IOperation view = use;
            while (view.Parent is IConversionOperation wrapper &&
                TransactionStorageIdentity.StripIdentity(wrapper) == use)
                view = wrapper;
            IOperation copyOperand = view;
            while (copyOperand.Parent is IParenthesizedOperation or IConversionOperation)
                copyOperand = copyOperand.Parent;
            if (copyOperand.Parent is IArgumentOperation { Parent: IInvocationOperation copyCall } &&
                TransactionArrayCopy.TryBind(copyCall, compilation, out var copy) &&
                (ReferenceEquals(copy.Source, use) || ReferenceEquals(copy.Destination, use)))
                continue;
            if (view.Parent is IArrayElementReferenceOperation element && element.ArrayReference == view ||
                view.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation next } &&
                    result.IsView(next.Symbol) ||
                view.Parent is IArgumentOperation { ArgumentKind: ArgumentKind.Explicit, Parameter: { RefKind: RefKind.None } formal,
                    Parent: IInvocationOperation invocation } && Symbol(invocation.Instance) is { } receiver &&
                    result.Locations.ContainsKey(receiver) && SymbolEqualityComparer.Default.Equals(use.Type, formal.Type))
                continue;
            throw new InvalidDataException("A transaction memory view cannot be reassigned or escape its backing bank.");
        }
        if (result.Locations.Count == 0) return result;
        // A receiver may be hidden below conversions, conditionals, or argument wrappers.
        // Inspect every reference to a bound identity and admit only the uses modeled below.
        HashSet<IMethodSymbol> active = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        bool BoundType(ITypeSymbol? type) => type?.TypeKind == TypeKind.Class &&
            result.Slots.Any(slot => SymbolEqualityComparer.Default.Equals(slot.Field.ContainingType, type));

        bool MemoryType(ITypeSymbol? type) => type is IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte };
        foreach (IOperation op in body.DescendantsAndSelf())
        {
            token.ThrowIfCancellationRequested();
            if (Symbol(op) is not { } symbol || !result.Locations.ContainsKey(symbol)) continue;
            if (op.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation alias } &&
                result.Locations.ContainsKey(alias.Symbol)) continue;
            if (op.Parent is IFieldReferenceOperation read && result.IsField(read)) continue;

            if (op.Parent is IArgumentOperation { ArgumentKind: ArgumentKind.Explicit, Parameter: { RefKind: RefKind.None } formal,
                    Parent: IInvocationOperation outer } argument &&
                argument.Value == op && SymbolEqualityComparer.Default.Equals(formal.Type, op.Type) &&
                Symbol(outer.Instance) is { } instance && result.Locations.ContainsKey(instance))
            {
                CollectMethod(outer.TargetMethod, outer.Instance!.Type, 0);
                continue;
            }
            if (op.Parent is not IInvocationOperation call || call.Instance != op ||
                call.TargetMethod.ReturnsVoid && call.Parent is not IExpressionStatementOperation) throw Invalid();
            CollectMethod(call.TargetMethod, op.Type, 0);
        }
        return result;

        void CollectMethod(IMethodSymbol method, ITypeSymbol? owner, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (active.Contains(method)) throw new InvalidDataException("Recursive RAM receiver helper call.");
            if (depth >= 8) throw new InvalidDataException("RAM receiver helper call depth exceeds eight methods.");
            if (method.IsVirtual || method.IsOverride || method.IsAbstract)
                throw new InvalidDataException("Dynamic dispatch is unsupported for RAM receiver helpers.");
            if (!BoundType(owner) ||
                !SymbolEqualityComparer.Default.Equals(method.ContainingType, owner)) throw Invalid();
            if (result.Updates.ContainsKey(method)) return;
            if (result.Updates.Count >= 64) throw Invalid();
            active.Add(method);
            if (method is not { MethodKind: MethodKind.Ordinary, IsVirtual: false, IsStatic: false,
                    IsOverride: false, IsGenericMethod: false, IsAsync: false, ReturnsByRef: false, ReturnsByRefReadonly: false } ||
                (!method.ReturnsVoid && RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null) ||
                method.GetAttributes().Length != 0 || method.Parameters.Any(p => p.RefKind != RefKind.None ||
                    p.IsOptional || p.IsParams || !BoundType(p.Type) && !MemoryType(p.Type) && RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                method.DeclaringSyntaxReferences is not [var site] || !isPinned(site.SyntaxTree) ||
                site.GetSyntax(token) is not MethodDeclarationSyntax syntax) throw Invalid();
            SemanticModel model = compilation.GetSemanticModel(site.SyntaxTree);
            if (!SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(syntax, token), method) ||
                model.GetOperation(syntax, token) is not IMethodBodyOperation { BlockBody: { } block }) throw Invalid();
            HashSet<ILocalSymbol> aliases = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            bool ObjectReference(IOperation? value) => value switch
            {
                IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } =>
                    SymbolEqualityComparer.Default.Equals(value.Type, owner),
                ILocalReferenceOperation l => aliases.Contains(l.Local),
                IParameterReferenceOperation p => BoundType(p.Type) &&
                    SymbolEqualityComparer.Default.Equals(p.Parameter.ContainingSymbol, method),
                _ => false
            };
            if (block.DescendantsAndSelf().Count() > 512) throw Invalid();
            result.CollectSpans(block, compilation, token);
            foreach (IOperation operation in block.DescendantsAndSelf())
            {
                token.ThrowIfCancellationRequested();
                if (operation is IVariableDeclaratorOperation alias && BoundType(alias.Symbol.Type))
                {
                    if (alias.Symbol.RefKind != RefKind.None || !ObjectReference(alias.Initializer?.Value) ||
                        !SymbolEqualityComparer.Default.Equals(alias.Symbol.Type, alias.Initializer!.Value.Type))
                        throw Invalid();
                    aliases.Add(alias.Symbol);
                }
                // Branch-local scalar graphs are speculated before Select. Faulting operations require
                // explicit guarded control lowering and remain outside this bounded profile.
                if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder } division &&
                    !RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out _) &&
                    !RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(division, out _) ||
                    operation is ILoopOperation and not (IForLoopOperation or IWhileLoopOperation) or ITryOperation or IThrowOperation or IAwaitOperation ||
                    operation is IObjectCreationOperation creation && !result.IsSpanCreation(creation) ||
                    operation is IPropertyReferenceOperation property && !result.IsSpanIndex(property))
                    throw Invalid();
                if (operation is IFieldReferenceOperation field && (!ObjectReference(field.Instance) ||
                    !SymbolEqualityComparer.Default.Equals(field.Field.ContainingType, field.Instance!.Type))) throw Invalid();
                if (operation is IInvocationOperation nested && !result.spanSlices.Contains(nested) && (!ObjectReference(nested.Instance) ||
                    nested.Arguments.Length != nested.TargetMethod.Parameters.Length ||
                    nested.Arguments.Any(a => a.ArgumentKind != ArgumentKind.Explicit || a.Parameter?.RefKind != RefKind.None ||
                        BoundType(a.Parameter.Type) && (!ObjectReference(a.Value) ||
                            !SymbolEqualityComparer.Default.Equals(a.Parameter.Type, a.Value.Type))))) throw Invalid();
            }
            TransactionHelperFlow flow = TransactionHelperFlow.Build(block, token,
                (local, first, end) => result.inductionRanges.Add(local, (first, end)));
            if (flow.HasInvalidFallthrough(method.ReturnsVoid)) throw Invalid();
            result.Updates.Add(method, flow);
            foreach (IInvocationOperation nested in block.DescendantsAndSelf().OfType<IInvocationOperation>())
            {
                if (result.spanSlices.Contains(nested)) continue;
                CollectMethod(nested.TargetMethod, nested.Instance!.Type, depth + 1);
                result.BindCall(nested);
            }
            active.Remove(method);
        }
    }
}
