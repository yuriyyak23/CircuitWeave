using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One explicitly placed instance field in a caller-declared packed state layout.</summary>
public sealed record PackedStateFieldBindingV1(IFieldSymbol Field, int LeastSignificantBit,
    int Width)
{
    /// <summary>Exact instance fields from the state root through the scalar leaf.</summary>
    public IReadOnlyList<IFieldSymbol>? Path { get; init; }
    // Helper layouts shorten Path to resolve "this", but retain the caller's full location.
    internal PackedStateFieldBindingV1? CallerLocation { get; init; }
    internal PackedStateFieldBindingV1 Location => CallerLocation ?? this;
    public string StorageName => string.Join(".", (Path ?? [Field]).Select(
        member => member.AssociatedSymbol?.Name ?? member.Name));
}

/// <summary>Explicit packed-state contract. Constructed from Roslyn symbols, not source names.</summary>
public sealed record PackedStateLayoutV1(INamedTypeSymbol StateType, IParameterSymbol StateParameter,
    int PackedWidth, IReadOnlyList<PackedStateFieldBindingV1> Fields)
{
    public bool NonNullSelectedPaths { get; init; }
    internal PackedReceiverAliases? Aliases { get; init; }
    internal IReadOnlyList<IParameterSymbol> ReceiverFormals { get; init; } = [];
}

public enum PackedStateAccessKindV1 { Read, Write, ReadWrite }

/// <summary>A source operation mapped to one exact field range in the declared packed layout.</summary>
public sealed record PackedStateAccessV1(IFieldSymbol Field, int LeastSignificantBit, int Width,
    PackedStateAccessKindV1 Kind, string SyntaxTreePath, int SpanStart, int SpanLength)
{
    public required PackedStateFieldBindingV1 Location { get; init; }
}

public sealed record PackedStateProjectionResultV1(bool Accepted, string? Refusal,
    string? MethodIdentity, IReadOnlyList<PackedStateAccessV1> Accesses)
{
    public PackedStateSsaV1? StateSsa { get; init; }
    public PackedStateSelectionV1? Selection { get; init; }
    internal IMethodSymbol? Method { get; init; }
    internal IReadOnlyList<PackedStateFieldBindingV1> FieldBindings { get; init; } = [];
    internal IReadOnlyList<IMethodSymbol> OwnedHelpers { get; init; } = [];
    public static PackedStateProjectionResultV1 Reject(string reason) => new(false, reason, null, []);
}

/// <summary>
/// Projects accesses to explicitly placed fields into packed bit ranges. This reports source
/// effects only. It grants no state inference, register admission, or hardware authority.
/// </summary>
public static class RoslynPackedStateProjection
{
    private const int MaximumPackedWidth = 4096;
    private const int MaximumFields = 256;
    private const int MaximumOperations = 16_384;

    public static PackedStateProjectionResultV1 Analyze(Compilation compilation,
        IMethodSymbol method, IOperation body, PackedStateLayoutV1 layout,
        CancellationToken cancellationToken = default) =>
        Analyze(compilation, method, body, layout, tree => tree == body.Syntax.SyntaxTree, cancellationToken);

    internal static PackedStateProjectionResultV1 Analyze(Compilation compilation,
        IMethodSymbol method, IOperation body, PackedStateLayoutV1 layout, Func<SyntaxTree, bool> isPinned,
        CancellationToken cancellationToken) => AnalyzeCore(compilation, method, body, layout, isPinned,
            cancellationToken, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default), 0, new int[1], false);

    private static PackedStateProjectionResultV1 AnalyzeCore(Compilation compilation,
        IMethodSymbol method, IOperation body, PackedStateLayoutV1 layout, Func<SyntaxTree, bool> isPinned,
        CancellationToken cancellationToken, HashSet<IMethodSymbol> helperStack, int helperDepth, int[] helperBudget,
        bool instanceRoot)
    {
        static PackedStateProjectionResultV1 Refuse(string reason) =>
            PackedStateProjectionResultV1.Reject(reason);

        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(layout);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (layout.StateType is null || layout.StateParameter is null || layout.Fields is null ||
                layout.PackedWidth is < 1 or > MaximumPackedWidth || layout.Fields.Count is < 1 or > MaximumFields ||
                (layout.StateType.TypeKind != TypeKind.Struct &&
                 !(layout.NonNullSelectedPaths && layout.StateType.TypeKind == TypeKind.Class)) ||
                method.IsAbstract || method.IsGenericMethod || method.IsAsync ||
                method.DeclaringSyntaxReferences.Length != 1)
                return Refuse("Packed state requires a bounded explicit layout and one concrete non-generic method body.");

            if (!instanceRoot && (!SymbolEqualityComparer.Default.Equals(layout.StateType, layout.StateParameter.Type) ||
                layout.StateParameter.ContainingSymbol is not IMethodSymbol parameterOwner ||
                !SymbolEqualityComparer.Default.Equals(parameterOwner, method) ||
                (layout.StateParameter.RefKind == RefKind.None
                    ? !layout.NonNullSelectedPaths || layout.StateType.TypeKind != TypeKind.Class
                    : layout.StateParameter.RefKind is not (RefKind.Ref or RefKind.In or RefKind.RefReadOnlyParameter))))
                return Refuse("State must be the exact ref/in parameter of the selected method and exact declared struct type.");
            if (instanceRoot && (method.IsStatic || !SymbolEqualityComparer.Default.Equals(method.ContainingType, layout.StateType)))
                return Refuse("Instance state must match the exact receiver type.");

            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not (MethodDeclarationSyntax or AccessorDeclarationSyntax))
                return Refuse("Packed state projection requires one method or accessor declaration.");
            SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
            if (!SymbolEqualityComparer.Default.Equals(semanticModel.GetDeclaredSymbol(declaration, cancellationToken), method) ||
                semanticModel.GetOperation(declaration, cancellationToken) is not IMethodBodyOperation exactBody ||
                body is not IMethodBodyOperation suppliedBody || suppliedBody.Syntax.Span != exactBody.Syntax.Span ||
                !ReferenceEquals(body.Syntax.SyntaxTree, declaration.SyntaxTree) ||
                !body.Syntax.Span.Equals(declaration.Span))
                return Refuse("IOperation body does not belong to the exact pinned method symbol.");
            if (helperDepth > 12 || !helperStack.Add(method))
                return Refuse("Packed state helper recursion or depth budget exceeded.");

            List<PackedStateFieldBindingV1> bindings = new List<PackedStateFieldBindingV1>();
            List<(int Start, int End)> ranges = new List<(int Start, int End)>();
            foreach (PackedStateFieldBindingV1? binding in layout.Fields)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (binding?.Field is not { IsStatic: false, IsConst: false } field ||
                    !IsValidPath(binding, layout.StateType, layout.NonNullSelectedPaths, isPinned) ||
                    binding.Width is < 1 or > 64 || binding.LeastSignificantBit < 0 ||
                    (long)binding.LeastSignificantBit + binding.Width > layout.PackedWidth ||
                    field.Type is null ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } scalar ||
                    scalar.Width != binding.Width || bindings.Any(previous => MayOverlap(previous, binding)))
                    return Refuse("Every packed field must be an exact, unique scalar field with an explicit in-range width and offset.");
                bindings.Add(binding);
                int end = checked(binding.LeastSignificantBit + binding.Width);
                if (ranges.Any(range => binding.LeastSignificantBit < range.End && range.Start < end))
                    return Refuse("Packed field bit ranges overlap.");
                ranges.Add((binding.LeastSignificantBit, end));
            }

            List<IOperation> operations = new List<IOperation>();
            Stack<IOperation> pending = new Stack<IOperation>();
            pending.Push(exactBody);
            while (pending.TryPop(out IOperation? operation))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (operations.Count >= MaximumOperations)
                    return Refuse("Operation count exceeds the packed-state analysis bound.");
                operations.Add(operation);
                foreach (IOperation child in operation.ChildOperations.Reverse()) pending.Push(child);
            }

            PackedReceiverAliases aliases = PackedReceiverAliases.Analyze(operations, layout, instanceRoot, cancellationToken);
            layout = layout with { Aliases = aliases };
            Dictionary<(SyntaxTree Tree, int Start, int Length), (PackedStateFieldBindingV1 Binding, bool Read, bool Write)> accessBySyntax = new Dictionary<(SyntaxTree Tree, int Start, int Length),
                (PackedStateFieldBindingV1 Binding, bool Read, bool Write)>();
            Dictionary<(int Start, int Length), PackedStateCall> stateCalls = new Dictionary<(int Start, int Length), Behavioral.PackedStateCall>();
            HashSet<IOperation> stateActuals = new HashSet<IOperation>(ReferenceEqualityComparer.Instance);
            List<IMethodSymbol> ownedStateHelpers = new List<IMethodSymbol>();
            Dictionary<IMethodSymbol, IOperation> getterExpressions = new Dictionary<IMethodSymbol, IOperation>(SymbolEqualityComparer.Default);
            foreach (IOperation operation in operations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (operation is ISimpleAssignmentOperation { Target: IPropertyReferenceOperation property } assignment &&
                    PackedStateLocation.Storage(property) is null &&
                    Behavioral.PackedInstanceHelperBinder.IsExactOwnedSetter(property, compilation, isPinned, cancellationToken) &&
                    Behavioral.PackedInstanceHelperBinder.TryRebaseReceiver(property.Instance, layout, instanceRoot, out IReadOnlyList<PackedStateFieldBindingV1>? setterFields))
                {
                    if (++helperBudget[0] > 256)
                        return Refuse("Packed state helper call budget exceeded.");
                    IMethodSymbol setter = property.Property.SetMethod!;
                    SyntaxReference setterSite = setter.DeclaringSyntaxReferences[0];
                    SemanticModel setterModel = compilation.GetSemanticModel(setterSite.SyntaxTree);
                    SyntaxNode setterSyntax = setterSite.GetSyntax(cancellationToken);
                    if (setterModel.GetOperation(setterSyntax, cancellationToken) is not IMethodBodyOperation setterBody)
                        return Refuse("Owned setter requires an executable source body.");
                    PackedStateLayoutV1 setterLayout = new PackedStateLayoutV1(setter.ContainingType, layout.StateParameter,
                        layout.PackedWidth, setterFields) { NonNullSelectedPaths = layout.NonNullSelectedPaths };
                    PackedStateProjectionResultV1 nested = AnalyzeCore(compilation, setter, setterBody, setterLayout, isPinned,
                        cancellationToken, helperStack, helperDepth + 1, helperBudget, true);
                    helperStack.Remove(setter);
                    if (!nested.Accepted || nested.StateSsa is null)
                        return Refuse("Owned setter refused: " + nested.Refusal);
                    ownedStateHelpers.Add(setter);
                    ownedStateHelpers.AddRange(nested.OwnedHelpers);
                    stateCalls[(assignment.Syntax.SpanStart, assignment.Syntax.Span.Length)] =
                        new(setter, -1, nested.StateSsa);
                    continue;
                }
                if (operation is IInvocationOperation instanceCall &&
                    Behavioral.PackedInstanceHelperBinder.IsExactOwnedTarget(instanceCall, compilation, isPinned, cancellationToken) &&
                    Behavioral.PackedInstanceHelperBinder.TryRebase(instanceCall, layout, instanceRoot, out IReadOnlyList<PackedStateFieldBindingV1>? rebased))
                {
                    if (++helperBudget[0] > 256)
                        return Refuse("Packed state helper call budget exceeded.");
                    IMethodSymbol helper = instanceCall.TargetMethod;
                    // A non-readonly struct call on a readonly root mutates a defensive
                    // copy. Never publish those writes as versions of the caller's fields.
                    if (layout.StateType.IsValueType && helper.ContainingType.IsValueType && !helper.IsReadOnly &&
                        (instanceRoot ? method.IsReadOnly : layout.StateParameter.RefKind is RefKind.In or RefKind.RefReadOnlyParameter))
                        return Refuse($"Packed helper requires a writable receiver at {instanceCall.Syntax.GetLocation().GetLineSpan()}.");
                    if (!helper.ReturnsVoid && !HasScalarDestination(instanceCall))
                        return Refuse(UnsupportedResult(instanceCall));
                    SyntaxReference helperSite = helper.DeclaringSyntaxReferences[0];
                    SemanticModel helperModel = compilation.GetSemanticModel(helperSite.SyntaxTree);
                    if (helperSite.GetSyntax(cancellationToken) is not MethodDeclarationSyntax helperDeclaration ||
                        helperModel.GetOperation(helperDeclaration, cancellationToken) is not IMethodBodyOperation helperBody)
                        return Refuse("Instance helper requires an exact executable source body.");
                    PackedStateLayoutV1 helperLayout = new PackedStateLayoutV1(helper.ContainingType, layout.StateParameter,
                        layout.PackedWidth, rebased) { NonNullSelectedPaths = layout.NonNullSelectedPaths };
                    PackedStateProjectionResultV1 nested = AnalyzeCore(compilation, helper, helperBody, helperLayout, isPinned,
                        cancellationToken, helperStack, helperDepth + 1, helperBudget, true);
                    helperStack.Remove(helper);
                    if (!nested.Accepted || nested.StateSsa is null)
                        return Refuse("Owned instance helper refused: " + nested.Refusal);
                    ownedStateHelpers.Add(helper);
                    ownedStateHelpers.AddRange(nested.OwnedHelpers);
                    stateCalls[(instanceCall.Syntax.SpanStart, instanceCall.Syntax.Span.Length)] =
                        new(helper, -1, nested.StateSsa);
                    continue;
                }
                if (operation is IInvalidOperation or IAnonymousFunctionOperation or ILocalFunctionOperation or
                    IDeconstructionAssignmentOperation or ISimpleAssignmentOperation { IsRef: true } or
                    IVariableDeclaratorOperation { Symbol.RefKind: not RefKind.None } ||
                    method.ReturnsByRef || method.ReturnsByRefReadonly)
                    return Refuse("Indirect assignments, references and nested executable bodies are unsupported.");
                if (operation is ILocalReferenceOperation alias && aliases.Contains(alias.Local) &&
                    alias.Parent is IArgumentOperation && !stateActuals.Contains(alias))
                    return Refuse("An object alias may only bind to an admitted state formal.");
                if (operation is IParameterReferenceOperation reference &&
                    (SymbolEqualityComparer.Default.Equals(reference.Parameter, layout.StateParameter) ||
                        aliases.Contains(reference.Parameter)) &&
                    !aliases.IsInitializer(reference) &&
                    !stateActuals.Contains(reference) &&
                    reference.Parent is not (IFieldReferenceOperation or IPropertyReferenceOperation) &&
                    !(reference.Parent is IInvocationOperation receiverCall && ReferenceEquals(receiverCall.Instance, reference)) &&
                    !IsRefHelperActual(reference, layout.StateParameter))
                    return Refuse("Whole-state reads, writes and escapes require an explicit projection.");
                if (operation is IInvocationOperation invocation &&
                    (layout.NonNullSelectedPaths && invocation.TargetMethod.IsStatic &&
                         invocation.Arguments.Any(a => a.Parameter?.Type.TypeKind == TypeKind.Class) ||
                     ReferencesParameter(invocation.Instance, layout.StateParameter) ||
                     invocation.Arguments.Any(argument => argument.Parameter?.RefKind != RefKind.None &&
                         ReferencesParameter(argument.Value, layout.StateParameter))))
                {
                    if (++helperBudget[0] > 256)
                        return Refuse("Packed state helper call budget exceeded.");
                    IMethodSymbol helper = invocation.TargetMethod;
                    int stateOrdinal;
                    INamedTypeSymbol receiverType = layout.StateType;
                    IReadOnlyList<PackedStateFieldBindingV1> helperFields = layout.Fields;
                    IArgumentOperation[] objects = invocation.Arguments.Where(a => a.Parameter?.Type.TypeKind == TypeKind.Class).ToArray();
                    List<IParameterSymbol> receivers = new List<IParameterSymbol>();
                    if (objects.Length != 0)
                    {
                        if (!layout.NonNullSelectedPaths || invocation.Instance is not null ||
                            invocation.Arguments.Length != helper.Parameters.Length)
                            return Refuse("The helper requires exact, non-escaping selected object arguments.");
                        foreach (IArgumentOperation? actual in objects)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (actual is not { ArgumentKind: ArgumentKind.Explicit,
                                    Parameter: { RefKind: RefKind.None, Type: INamedTypeSymbol formalType } formal } ||
                                !actual.InConversion.IsIdentity ||
                                !SymbolEqualityComparer.Default.Equals(actual.Value.Type, formalType) ||
                                !Behavioral.PackedInstanceHelperBinder.TryRebaseReceiver(actual.Value,
                                    layout, instanceRoot, out IReadOnlyList<PackedStateFieldBindingV1>? fields))
                                return Refuse("Object argument does not resolve to an exact selected receiver.");
                            // A shared leaf type alone cannot prove aliasing. Require the exact same
                            // caller bindings and the same remaining path under each receiver.
                            if (receivers.Count == 0)
                            {
                                receiverType = formalType;
                                helperFields = fields;
                            }
                            else if (!SymbolEqualityComparer.Default.Equals(receiverType, formalType) ||
                                fields.Count != helperFields.Count || fields.Where((field, i) =>
                                    !ReferenceEquals(field.Location, helperFields[i].Location) ||
                                    !field.Path!.SequenceEqual(helperFields[i].Path!, SymbolEqualityComparer.Default)).Any())
                                return Refuse("Object arguments require one proven shared storage path.");
                            receivers.Add(formal);
                            stateActuals.Add(actual.Value);
                        }
                        stateOrdinal = receivers[0].Ordinal;
                    }
                    else if (!TryStateArgument(invocation, layout.StateParameter, out stateOrdinal))
                        return Refuse("The state helper requires one exact ref parameter.");
                    if (!IsSupportedStateHelper(helper, receiverType, compilation, isPinned, cancellationToken))
                        return Refuse("State calls require an owned static helper with scalar value arguments.");
                    if (!helper.ReturnsVoid && !HasScalarDestination(invocation))
                        return Refuse(UnsupportedResult(invocation));
                    SyntaxReference helperSite = helper.DeclaringSyntaxReferences[0];
                    SyntaxNode helperSyntax = helperSite.GetSyntax(cancellationToken);
                    SemanticModel helperModel = compilation.GetSemanticModel(helperSite.SyntaxTree);
                    if (helperSyntax is not MethodDeclarationSyntax helperDeclaration ||
                        helperModel.GetOperation(helperDeclaration, cancellationToken) is not IMethodBodyOperation helperBody)
                        return Refuse("Owned state helper requires one exact executable method body.");
                    PackedStateLayoutV1 helperLayout = new PackedStateLayoutV1(receiverType, helper.Parameters[stateOrdinal],
                        layout.PackedWidth, helperFields)
                    {
                        NonNullSelectedPaths = layout.NonNullSelectedPaths,
                        ReceiverFormals = receivers
                    };
                    PackedStateProjectionResultV1 nested = AnalyzeCore(compilation, helper, helperBody, helperLayout,
                        isPinned, cancellationToken, helperStack, helperDepth + 1, helperBudget, false);
                    helperStack.Remove(helper);
                    if (!nested.Accepted || nested.StateSsa is null)
                        return Refuse("Owned state helper refused: " + nested.Refusal);
                    ownedStateHelpers.Add(helper);
                    ownedStateHelpers.AddRange(nested.OwnedHelpers);
                    stateCalls[(invocation.Syntax.SpanStart, invocation.Syntax.Span.Length)] =
                        new(helper, stateOrdinal, nested.StateSsa)
                        {
                            ReceiverOrdinals = receivers.Count > 1 ? receivers.Select(p => p.Ordinal).ToHashSet() : null
                        };
                    continue;
                }
                if (operation is not (IFieldReferenceOperation or IPropertyReferenceOperation)) continue;
                if (operation is IFieldReferenceOperation { Field.IsConst: true, ConstantValue.HasValue: true })
                    continue;
                if (operation is IPropertyReferenceOperation &&
                    operation.Parent is ISimpleAssignmentOperation parentAssignment &&
                    ReferenceEquals(parentAssignment.Target, operation) &&
                    stateCalls.ContainsKey((parentAssignment.Syntax.SpanStart, parentAssignment.Syntax.Span.Length)))
                    continue;
                if (operation is IPropertyReferenceOperation assignedProperty &&
                    assignedProperty.Property.SetMethod is { } assignedSetter &&
                    assignedProperty.Parent is ISimpleAssignmentOperation setterAssignment &&
                    ReferenceEquals(setterAssignment.Target, assignedProperty) &&
                    stateCalls.ContainsKey((setterAssignment.Syntax.SpanStart, setterAssignment.Syntax.Span.Length)))
                {
                    if (assignedSetter.Parameters.Length != 1 ||
                        assignedSetter.Parameters[0].RefKind != RefKind.None ||
                        Behavioral.RoslynBehavioralScalarBuilder.ScalarType(assignedSetter.Parameters[0].Type) is not { } setterType ||
                        Behavioral.RoslynBehavioralScalarBuilder.ScalarType(setterAssignment.Value.Type) != setterType)
                        return Refuse("Owned setter value must bind to its one exact scalar formal.");
                    continue;
                }
                IFieldSymbol? storage = PackedStateLocation.Storage(operation);
                bool mapsField = PackedStateLocation.TryResolve(operation, layout.StateParameter, layout.Fields,
                    out PackedStateFieldBindingV1? binding, instanceRoot, aliases);
                IOperation fieldReference = operation;
                bool rootedAtState = IsRootedAtStateParameter(fieldReference, layout.StateParameter, instanceRoot, aliases);
                if (!mapsField && rootedAtState && operation is IPropertyReferenceOperation getterRead &&
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(getterRead.Type) is not null &&
                    !IsAssignmentTarget(operation))
                {
                    if (HasUnsupportedEscapeOrCallEffect(operation) ||
                        Behavioral.PackedStateGetter.Bind(getterRead, layout, instanceRoot, compilation, isPinned,
                            getterExpressions, cancellationToken) is not { } backing)
                        return Refuse("The getter does not read one exact selected state location.");
                    accessBySyntax[(operation.Syntax.SyntaxTree, operation.Syntax.SpanStart, operation.Syntax.Span.Length)] =
                        (backing, true, false);
                    continue;
                }
                if (!mapsField)
                {
                    if (rootedAtState && IsDeclaredPathPrefix(fieldReference, layout.Fields, layout.StateParameter, instanceRoot, aliases))
                    {
                        if (!IsReceiverOnly(fieldReference) && !aliases.IsInitializer(fieldReference) &&
                            !stateActuals.Contains(fieldReference))
                            return Refuse("Selected receiver paths cannot escape or be reassigned.");
                        continue;
                    }
                    if (rootedAtState || SymbolEqualityComparer.Default.Equals(
                        storage?.ContainingType, layout.StateType) || storage is not null &&
                        layout.Fields.Any(field => SymbolEqualityComparer.Default.Equals(field.Field, storage)))
                        return Refuse("Every accessed state field requires an explicit packed bit range.");
                    continue;
                }
                if (!rootedAtState || binding is null || storage is null)
                    return Refuse("A mapped state field is accessed through an alias or a different receiver.");
                if (HasUnsupportedEscapeOrCallEffect(fieldReference))
                    return Refuse("Packed state fields cannot escape by ref or be mutated through an unmodeled call.");
                if (IsNestedAssignmentTarget(fieldReference))
                    return Refuse("Nested field writes require a separately declared nested packed layout.");

                bool write = IsAssignmentTarget(fieldReference);
                if (write && !instanceRoot && layout.StateParameter.RefKind is RefKind.In or RefKind.RefReadOnlyParameter)
                    return Refuse("A read-only state parameter cannot contain packed-field writes.");
                if (write && storage.IsReadOnly)
                    return Refuse("A readonly field cannot be written by the selected method.");
                if (write && binding.Path is { } path && path.Take(path.Count - 1).Any(field => field.IsReadOnly && field.Type.IsValueType))
                    return Refuse("A nested write cannot mutate a readonly state field.");
                bool read = !write || IsReadModifyWrite(fieldReference);
                (SyntaxTree SyntaxTree, int SpanStart, int Length) key = (fieldReference.Syntax.SyntaxTree, fieldReference.Syntax.SpanStart,
                    fieldReference.Syntax.Span.Length);
                if (accessBySyntax.TryGetValue(key, out (PackedStateFieldBindingV1 Binding, bool Read, bool Write) previous))
                    accessBySyntax[key] = (binding, previous.Read || read, previous.Write || write);
                else accessBySyntax.Add(key, (binding, read, write));
            }

            PackedStateAccessV1[] accesses = accessBySyntax
                .OrderBy(item => item.Key.Start)
                .Select(item => new PackedStateAccessV1(item.Value.Binding.Field,
                    item.Value.Binding.LeastSignificantBit, item.Value.Binding.Width,
                    item.Value.Read && item.Value.Write ? PackedStateAccessKindV1.ReadWrite :
                    item.Value.Write ? PackedStateAccessKindV1.Write : PackedStateAccessKindV1.Read,
                    item.Key.Tree.FilePath, item.Key.Start, item.Key.Length) { Location = item.Value.Binding.Location }).ToArray();
            IReadOnlyDictionary<IMethodSymbol, IOperation> scalarHelpers = Behavioral.OwnedScalarExpressions.Collect(compilation, exactBody, isPinned,
                cancellationToken, stateCalls.Values.Select(c => c.Method)
                    .ToHashSet<IMethodSymbol>(SymbolEqualityComparer.Default));
            Dictionary<IMethodSymbol, IOperation> helpers = new Dictionary<IMethodSymbol, IOperation>(scalarHelpers, SymbolEqualityComparer.Default);
            foreach ((IMethodSymbol? symbol, IOperation? expression) in getterExpressions) helpers.Add(symbol, expression);
            return new(true, null,
                method.GetDocumentationCommentId() ?? method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                Array.AsReadOnly(accesses))
            {
                StateSsa = PackedStateSsaBuilder.Build(exactBody, accesses, method, layout.Fields,
                    helpers, stateCalls, cancellationToken, aliases, layout.StateParameter, instanceRoot),
                Method = method,
                FieldBindings = layout.Fields,
                OwnedHelpers = helpers.Keys.Concat(stateCalls.Values.Select(c => c.Method))
                    .Concat(ownedStateHelpers).Distinct<IMethodSymbol>(SymbolEqualityComparer.Default).ToArray()
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            OverflowException or Behavioral.BehavioralExpressionRefusalException)
        {
            return Refuse("Packed state projection refused malformed Roslyn input: " + error.Message);
        }
    }

    // Two value-type subobjects have independent storage. Non-null class references
    // alone do not prove disjointness after two paths diverge.
    private static bool MayOverlap(PackedStateFieldBindingV1 left, PackedStateFieldBindingV1 right)
    {
        if (!SymbolEqualityComparer.Default.Equals(left.Field, right.Field)) return false;
        IReadOnlyList<IFieldSymbol> a = left.Path ?? [left.Field];
        IReadOnlyList<IFieldSymbol> b = right.Path ?? [right.Field];
        // Even if two references denote the same object, distinct inline struct
        // slots below that object cannot overlap. Stop at the last dereference
        // on either side: different reference fields can hold the same object.
        int i = a.Count - 1, j = b.Count - 1;
        while (i >= 0 && j >= 0)
        {
            if (a[i].Type.IsReferenceType || b[j].Type.IsReferenceType) return true;
            if (!SymbolEqualityComparer.Default.Equals(a[i], b[j])) return false;
            i--;
            j--;
        }
        return true;
    }

    private static bool IsValidPath(PackedStateFieldBindingV1 binding, INamedTypeSymbol root,
        bool nonNullSelectedPaths, Func<SyntaxTree, bool> isPinned)
    {
        IReadOnlyList<IFieldSymbol> path = binding.Path ?? [binding.Field];
        if (path.Count == 0 || !SymbolEqualityComparer.Default.Equals(path[^1], binding.Field)) return false;
        ITypeSymbol receiver = root;
        for (int index = 0; index < path.Count; index++)
        {
            IFieldSymbol field = path[index];
            if (field.IsStatic || field.IsConst || field.IsVolatile || field.RefKind != RefKind.None ||
                !SymbolEqualityComparer.Default.Equals(field.ContainingType, receiver) ||
                !IsOwnedStorage(field, isPinned))
                return false;
            if (index < path.Count - 1 && field.Type.TypeKind != TypeKind.Struct &&
                !(nonNullSelectedPaths && field.Type.TypeKind == TypeKind.Class))
                return false;
            receiver = field.Type;
        }
        return true;
    }

    private static bool IsOwnedStorage(IFieldSymbol field, Func<SyntaxTree, bool> isPinned)
    {
        static bool Ignored(ISymbol symbol) => symbol.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute");
        ISymbol storage = field.AssociatedSymbol ?? field;
        if (field.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
                "System.Runtime.InteropServices.FieldOffsetAttribute") ||
            Ignored(field) || Ignored(storage) || Ignored(field.ContainingType) ||
            field.ContainingType.DeclaringSyntaxReferences.Length == 0 ||
            !field.ContainingType.DeclaringSyntaxReferences.All(site => isPinned(site.SyntaxTree)))
            return false;
        if (storage is IPropertySymbol property)
        {
            if (property.IsVirtual || property.IsOverride || property.IsAbstract ||
                property.GetMethod is null || Ignored(property.GetMethod) ||
                property.SetMethod is { } setter && Ignored(setter))
                return false;
        }
        return storage.DeclaringSyntaxReferences.Length != 0 &&
            storage.DeclaringSyntaxReferences.All(site => isPinned(site.SyntaxTree));
    }

    private static bool IsReceiverOnly(IOperation operation)
    {
        IOperation current = operation;
        while (current.Parent is IParenthesizedOperation parenthesized)
            current = parenthesized;
        return current.Parent is { } parent &&
            (ReferenceEquals(PackedStateLocation.Receiver(parent), current) ||
             parent is IInvocationOperation invocation && ReferenceEquals(invocation.Instance, current));
    }

    private static bool MatchesPath(IFieldReferenceOperation operation, PackedStateFieldBindingV1 binding,
        IParameterSymbol root)
    {
        IReadOnlyList<IFieldSymbol> path = binding.Path ?? [binding.Field];
        IOperation? current = operation;
        for (int index = path.Count - 1; index >= 0; index--)
        {
            if (current is null || Unwrap(current) is not IFieldReferenceOperation field ||
                !SymbolEqualityComparer.Default.Equals(field.Field, path[index])) return false;
            current = field.Instance;
        }
        return current is not null && Unwrap(current) is IParameterReferenceOperation parameter &&
            SymbolEqualityComparer.Default.Equals(parameter.Parameter, root);
    }

    internal static bool IsDeclaredPathPrefix(IFieldReferenceOperation operation,
        IReadOnlyList<PackedStateFieldBindingV1> bindings, IParameterSymbol root)
        => IsDeclaredPathPrefix((IOperation)operation, bindings, root);

    internal static bool IsDeclaredPathPrefix(IOperation operation,
        IReadOnlyList<PackedStateFieldBindingV1> bindings, IParameterSymbol root, bool instanceRoot = false,
        PackedReceiverAliases? aliases = null)
    {
        foreach (PackedStateFieldBindingV1 binding in bindings)
            if (PackedStateLocation.TryResolvePrefix(operation, root, binding, out int length, instanceRoot, aliases) &&
                length > 0 && length < (binding.Path?.Count ?? 1))
                return true;
        IOperation current = operation;
        while (current.Parent is { } parent && ReferenceEquals(PackedStateLocation.Receiver(parent), current))
            current = parent;
        return !ReferenceEquals(current, operation) &&
            PackedStateLocation.TryResolve(current, root, bindings, out _, instanceRoot, aliases);
    }

    private static bool IsRootedAtStateParameter(IOperation field,
        IParameterSymbol stateParameter, bool instanceRoot, PackedReceiverAliases aliases)
    {
        IOperation? current = PackedStateLocation.Receiver(field);
        while (current is not null)
        {
            current = aliases.Resolve(Unwrap(current))!;
            if (PackedStateLocation.IsRoot(current, stateParameter, instanceRoot, aliases)) return true;
            if (current is IParameterReferenceOperation parameter)
                return SymbolEqualityComparer.Default.Equals(parameter.Parameter, stateParameter);
            current = PackedStateLocation.Receiver(current);
        }
        return false;
    }

    private static bool ReferencesParameter(IOperation? operation, IParameterSymbol parameter) =>
        operation is not null && operation.DescendantsAndSelf().OfType<IParameterReferenceOperation>()
            .Any(reference => SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter));

    private static bool IsRefHelperActual(IParameterReferenceOperation reference, IParameterSymbol parameter) =>
        reference.Parent is IArgumentOperation { Parameter.RefKind: RefKind.Ref, Parent: IInvocationOperation } argument &&
        SymbolEqualityComparer.Default.Equals(argument.Parameter?.Type, parameter.Type) &&
        ReferenceEquals(Unwrap(argument.Value), reference);

    private static bool TryStateArgument(IInvocationOperation invocation, IParameterSymbol stateParameter,
        out int stateOrdinal)
    {
        stateOrdinal = -1;
        if (invocation.Instance is not null || invocation.Arguments.Length != invocation.TargetMethod.Parameters.Length)
            return false;
        int matches = 0;
        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            if (argument.Parameter is not { } formal || argument.ArgumentKind != ArgumentKind.Explicit)
                return false;
            if (formal.RefKind == RefKind.Ref)
            {
                IOperation value = Unwrap(argument.Value);
                if (value is not IParameterReferenceOperation actual ||
                    !SymbolEqualityComparer.Default.Equals(actual.Parameter, stateParameter)) return false;
                stateOrdinal = formal.Ordinal;
                matches++;
            }
            else if (formal.RefKind != RefKind.None ||
                     Behavioral.RoslynBehavioralScalarBuilder.ScalarType(formal.Type) is null) return false;
        }
        return matches == 1;
    }

    // FG-01/02: one complete call per local definition. Embedded expressions
    // would require sequencing their other operands around the callee's writes.
    private static bool HasScalarDestination(IInvocationOperation call)
    {
        ILocalSymbol? destination = call.Parent switch
        {
            IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declaration } => declaration.Symbol,
            ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation local,
                Parent: IExpressionStatementOperation } => local.Local,
            _ => null
        };
        return destination is { RefKind: RefKind.None } &&
            SymbolEqualityComparer.Default.Equals(destination.Type, call.TargetMethod.ReturnType);
    }

    private static string UnsupportedResult(IInvocationOperation call) =>
        $"Packed helper result requires a direct exact-type scalar local for {call.TargetMethod.ToDisplayString()} " +
        $"at {call.Syntax.GetLocation().GetLineSpan()} (span {call.Syntax.Span}).";

    private static bool IsSupportedStateHelper(IMethodSymbol method, INamedTypeSymbol stateType,
        Compilation compilation, Func<SyntaxTree, bool> isPinned, CancellationToken token)
    {
        if (!method.IsStatic || method.IsGenericMethod || method.MethodKind != MethodKind.Ordinary ||
            method.IsExtern || method.IsAsync || method.ReturnsByRef ||
            (!method.ReturnsVoid && Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null) ||
            method.ReturnsByRefReadonly || !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly,
                compilation.Assembly) || method.DeclaringSyntaxReferences is not [var site] ||
            !isPinned(site.SyntaxTree) || site.GetSyntax(token) is not MethodDeclarationSyntax ||
            method.GetAttributes().Concat(method.ContainingType.GetAttributes())
                .Concat(method.ContainingAssembly.GetAttributes()).Any(a =>
                    a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute"))
            return false;
        int stateFormals = 0;
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (parameter.RefKind == (stateType.TypeKind == TypeKind.Class ? RefKind.None : RefKind.Ref) &&
                SymbolEqualityComparer.Default.Equals(parameter.Type, stateType))
                stateFormals++;
            else if (parameter.RefKind != RefKind.None ||
                     Behavioral.RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null)
                return false;
        }
        return stateType.TypeKind == TypeKind.Class ? stateFormals >= 1 : stateFormals == 1;
    }

    private static bool HasUnsupportedEscapeOrCallEffect(IOperation field)
    {
        for (IOperation? current = field; current?.Parent is { } parent; current = parent)
        {
            if (parent is IArgumentOperation argument && argument.Parameter?.RefKind != RefKind.None)
                return true;
            if (parent is IAddressOfOperation) return true;
            if (parent is IInvocationOperation invocation && ReferenceEquals(invocation.Instance, current))
                return true;
            if (parent is ISimpleAssignmentOperation or ICompoundAssignmentOperation or
                IIncrementOrDecrementOperation) return false;
        }
        return false;
    }

    private static bool IsAssignmentTarget(IOperation field)
    {
        IOperation current = field;
        while (current.Parent is IParenthesizedOperation or IConversionOperation)
            current = current.Parent;
        return current.Parent switch
        {
            ISimpleAssignmentOperation assignment => ReferenceEquals(assignment.Target, current),
            ICompoundAssignmentOperation assignment => ReferenceEquals(assignment.Target, current),
            IIncrementOrDecrementOperation increment => ReferenceEquals(increment.Target, current),
            _ => false
        };
    }

    private static bool IsReadModifyWrite(IOperation field)
    {
        IOperation current = field;
        while (current.Parent is IParenthesizedOperation or IConversionOperation)
            current = current.Parent;
        return current.Parent is ICompoundAssignmentOperation or IIncrementOrDecrementOperation;
    }

    private static bool IsNestedAssignmentTarget(IOperation field)
    {
        IOperation current = field;
        while (current.Parent is IParenthesizedOperation or IConversionOperation or IFieldReferenceOperation or IPropertyReferenceOperation)
        {
            current = current.Parent;
            if (current.Parent is ISimpleAssignmentOperation simple && ReferenceEquals(simple.Target, current) ||
                current.Parent is ICompoundAssignmentOperation compound && ReferenceEquals(compound.Target, current) ||
                current.Parent is IIncrementOrDecrementOperation increment && ReferenceEquals(increment.Target, current))
                return !ReferenceEquals(current, field);
        }
        return false;
    }

    private static IOperation Unwrap(IOperation operation)
    {
        while (operation is IParenthesizedOperation or IConversionOperation)
            operation = operation switch
            {
                IParenthesizedOperation parenthesized => parenthesized.Operand,
                IConversionOperation conversion => conversion.Operand,
                _ => operation
            };
        return operation;
    }
}
