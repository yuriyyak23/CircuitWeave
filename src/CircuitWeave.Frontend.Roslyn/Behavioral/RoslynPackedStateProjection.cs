using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One explicitly placed instance field in a caller-declared packed state layout.</summary>
public sealed record PackedStateFieldBindingV1(IFieldSymbol Field, int LeastSignificantBit,
    int Width);

/// <summary>Explicit packed-state contract. Constructed from Roslyn symbols, not source names.</summary>
public sealed record PackedStateLayoutV1(INamedTypeSymbol StateType, IParameterSymbol StateParameter,
    int PackedWidth, IReadOnlyList<PackedStateFieldBindingV1> Fields);

public enum PackedStateAccessKindV1 { Read, Write, ReadWrite }

/// <summary>A source operation mapped to one exact field range in the declared packed layout.</summary>
public sealed record PackedStateAccessV1(IFieldSymbol Field, int LeastSignificantBit, int Width,
    PackedStateAccessKindV1 Kind, string SyntaxTreePath, int SpanStart, int SpanLength);

public sealed record PackedStateProjectionResultV1(bool Accepted, string? Refusal,
    string? MethodIdentity, IReadOnlyList<PackedStateAccessV1> Accesses)
{
    public PackedStateSsaV1? StateSsa { get; init; }
    internal IMethodSymbol? Method { get; init; }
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
            cancellationToken, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default), 0, new int[1]);

    private static PackedStateProjectionResultV1 AnalyzeCore(Compilation compilation,
        IMethodSymbol method, IOperation body, PackedStateLayoutV1 layout, Func<SyntaxTree, bool> isPinned,
        CancellationToken cancellationToken, HashSet<IMethodSymbol> helperStack, int helperDepth, int[] helperBudget)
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
                layout.StateType.TypeKind != TypeKind.Struct || method.IsAbstract || method.IsGenericMethod || method.IsAsync ||
                method.DeclaringSyntaxReferences.Length != 1)
                return Refuse("Packed state requires a bounded explicit layout and one concrete non-generic method body.");

            if (!SymbolEqualityComparer.Default.Equals(layout.StateType, layout.StateParameter.Type) ||
                layout.StateParameter.ContainingSymbol is not IMethodSymbol parameterOwner ||
                !SymbolEqualityComparer.Default.Equals(parameterOwner, method) ||
                layout.StateParameter.RefKind is not (RefKind.Ref or RefKind.In or RefKind.RefReadOnlyParameter))
                return Refuse("State must be the exact ref/in parameter of the selected method and exact declared struct type.");

            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax methodSyntax)
                return Refuse("Packed state projection requires one ordinary method declaration.");
            SemanticModel semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
            if (!SymbolEqualityComparer.Default.Equals(semanticModel.GetDeclaredSymbol(methodSyntax, cancellationToken), method) ||
                semanticModel.GetOperation(methodSyntax, cancellationToken) is not IMethodBodyOperation exactBody ||
                body is not IMethodBodyOperation suppliedBody || suppliedBody.Syntax.Span != exactBody.Syntax.Span ||
                !ReferenceEquals(body.Syntax.SyntaxTree, declaration.SyntaxTree) ||
                !body.Syntax.Span.Equals(declaration.Span))
                return Refuse("IOperation body does not belong to the exact pinned method symbol.");
            if (helperDepth > 12 || !helperStack.Add(method))
                return Refuse("Packed state helper recursion or depth budget exceeded.");

            var bindings = new Dictionary<IFieldSymbol, PackedStateFieldBindingV1>(SymbolEqualityComparer.Default);
            var ranges = new List<(int Start, int End)>();
            foreach (PackedStateFieldBindingV1? binding in layout.Fields)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (binding?.Field is not { IsStatic: false, IsConst: false } field ||
                    !SymbolEqualityComparer.Default.Equals(field.ContainingType, layout.StateType) ||
                    binding.Width is < 1 or > 64 || binding.LeastSignificantBit < 0 ||
                    (long)binding.LeastSignificantBit + binding.Width > layout.PackedWidth ||
                    field.Type is null ||
                    Behavioral.RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } scalar ||
                    scalar.Width != binding.Width || !bindings.TryAdd(field, binding))
                    return Refuse("Every packed field must be an exact, unique scalar field with an explicit in-range width and offset.");
                int end = checked(binding.LeastSignificantBit + binding.Width);
                if (ranges.Any(range => binding.LeastSignificantBit < range.End && range.Start < end))
                    return Refuse("Packed field bit ranges overlap.");
                ranges.Add((binding.LeastSignificantBit, end));
            }

            var operations = new List<IOperation>();
            var pending = new Stack<IOperation>();
            pending.Push(exactBody);
            while (pending.TryPop(out IOperation? operation))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (operations.Count >= MaximumOperations)
                    return Refuse("Operation count exceeds the packed-state analysis bound.");
                operations.Add(operation);
                foreach (IOperation child in operation.ChildOperations.Reverse()) pending.Push(child);
            }

            var accessBySyntax = new Dictionary<(SyntaxTree Tree, int Start, int Length),
                (PackedStateFieldBindingV1 Binding, bool Read, bool Write)>();
            var stateCalls = new Dictionary<(int Start, int Length), Behavioral.PackedStateCall>();
            var ownedStateHelpers = new List<IMethodSymbol>();
            foreach (IOperation operation in operations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (operation is IInvalidOperation or IAnonymousFunctionOperation or ILocalFunctionOperation or
                    IDeconstructionAssignmentOperation or ISimpleAssignmentOperation { IsRef: true } or
                    IVariableDeclaratorOperation { Symbol.RefKind: not RefKind.None } ||
                    method.ReturnsByRef || method.ReturnsByRefReadonly)
                    return Refuse("Indirect assignments, references and nested executable bodies are unsupported.");
                if (operation is IParameterReferenceOperation reference &&
                    SymbolEqualityComparer.Default.Equals(reference.Parameter, layout.StateParameter) &&
                    reference.Parent is not IFieldReferenceOperation && !IsRefHelperActual(reference, layout.StateParameter))
                    return Refuse("Whole-state reads, writes and escapes require an explicit projection.");
                if (operation is IInvocationOperation invocation &&
                    (ReferencesParameter(invocation.Instance, layout.StateParameter) ||
                     invocation.Arguments.Any(argument => argument.Parameter?.RefKind != RefKind.None &&
                         ReferencesParameter(argument.Value, layout.StateParameter))))
                {
                    if (++helperBudget[0] > 256)
                        return Refuse("Packed state helper call budget exceeded.");
                    if (!TryStateArgument(invocation, layout.StateParameter, out int stateOrdinal) ||
                        !IsSupportedStateHelper(invocation.TargetMethod, layout.StateType, compilation, isPinned,
                            cancellationToken))
                        return Refuse("Calls that receive or mutate the packed state require an owned static ref helper.");
                    IMethodSymbol helper = invocation.TargetMethod;
                    SyntaxReference helperSite = helper.DeclaringSyntaxReferences[0];
                    SyntaxNode helperSyntax = helperSite.GetSyntax(cancellationToken);
                    SemanticModel helperModel = compilation.GetSemanticModel(helperSite.SyntaxTree);
                    if (helperSyntax is not MethodDeclarationSyntax helperDeclaration ||
                        helperModel.GetOperation(helperDeclaration, cancellationToken) is not IMethodBodyOperation helperBody ||
                        helper.Parameters[stateOrdinal].RefKind != RefKind.Ref)
                        return Refuse("Owned state helper requires one exact executable method body and ref state formal.");
                    var helperLayout = new PackedStateLayoutV1(layout.StateType, helper.Parameters[stateOrdinal],
                        layout.PackedWidth, layout.Fields);
                    PackedStateProjectionResultV1 nested = AnalyzeCore(compilation, helper, helperBody, helperLayout,
                        isPinned, cancellationToken, helperStack, helperDepth + 1, helperBudget);
                    helperStack.Remove(helper);
                    if (!nested.Accepted || nested.StateSsa is null)
                        return Refuse("Owned state helper refused: " + nested.Refusal);
                    ownedStateHelpers.Add(helper);
                    ownedStateHelpers.AddRange(nested.OwnedHelpers);
                    stateCalls[(invocation.Syntax.SpanStart, invocation.Syntax.Span.Length)] =
                        new(helper, stateOrdinal, nested.StateSsa);
                    continue;
                }
                if (operation is not IFieldReferenceOperation fieldReference) continue;
                bool mapsField = bindings.TryGetValue(fieldReference.Field, out PackedStateFieldBindingV1? binding);
                bool rootedAtState = IsRootedAtStateParameter(fieldReference, layout.StateParameter);
                if (!mapsField)
                {
                    if (rootedAtState || SymbolEqualityComparer.Default.Equals(
                        fieldReference.Field.ContainingType, layout.StateType))
                        return Refuse("Every accessed state field requires an explicit packed bit range.");
                    continue;
                }
                if (!rootedAtState)
                    return Refuse("A mapped state field is accessed through an alias or a different receiver.");
                if (HasUnsupportedEscapeOrCallEffect(fieldReference))
                    return Refuse("Packed state fields cannot escape by ref or be mutated through an unmodeled call.");
                if (IsNestedAssignmentTarget(fieldReference))
                    return Refuse("Nested field writes require a separately declared nested packed layout.");

                bool write = IsAssignmentTarget(fieldReference);
                if (write && layout.StateParameter.RefKind is RefKind.In or RefKind.RefReadOnlyParameter)
                    return Refuse("A read-only state parameter cannot contain packed-field writes.");
                if (write && fieldReference.Field.IsReadOnly)
                    return Refuse("A readonly field cannot be written by the selected method.");
                bool read = !write || IsReadModifyWrite(fieldReference);
                var key = (fieldReference.Syntax.SyntaxTree, fieldReference.Syntax.SpanStart,
                    fieldReference.Syntax.Span.Length);
                if (accessBySyntax.TryGetValue(key, out var previous))
                    accessBySyntax[key] = (binding, previous.Read || read, previous.Write || write);
                else accessBySyntax.Add(key, (binding, read, write));
            }

            PackedStateAccessV1[] accesses = accessBySyntax
                .OrderBy(item => item.Key.Start)
                .Select(item => new PackedStateAccessV1(item.Value.Binding.Field,
                    item.Value.Binding.LeastSignificantBit, item.Value.Binding.Width,
                    item.Value.Read && item.Value.Write ? PackedStateAccessKindV1.ReadWrite :
                    item.Value.Write ? PackedStateAccessKindV1.Write : PackedStateAccessKindV1.Read,
                    item.Key.Tree.FilePath, item.Key.Start, item.Key.Length)).ToArray();
            var helpers = Behavioral.OwnedScalarExpressions.Collect(compilation, exactBody, isPinned,
                cancellationToken, stateCalls.Values.Select(c => c.Method)
                    .ToHashSet<IMethodSymbol>(SymbolEqualityComparer.Default));
            return new(true, null,
                method.GetDocumentationCommentId() ?? method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                Array.AsReadOnly(accesses))
            {
                StateSsa = PackedStateSsaBuilder.Build(exactBody, accesses, method, layout.Fields,
                    helpers, stateCalls, cancellationToken),
                Method = method,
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

    private static bool IsRootedAtStateParameter(IFieldReferenceOperation field,
        IParameterSymbol stateParameter)
    {
        IOperation? current = field.Instance;
        while (current is not null)
        {
            current = Unwrap(current);
            if (current is IParameterReferenceOperation parameter)
                return SymbolEqualityComparer.Default.Equals(parameter.Parameter, stateParameter);
            if (current is IFieldReferenceOperation parentField)
                current = parentField.Instance;
            else return false;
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

    private static bool IsSupportedStateHelper(IMethodSymbol method, INamedTypeSymbol stateType,
        Compilation compilation, Func<SyntaxTree, bool> isPinned, CancellationToken token)
    {
        if (!method.IsStatic || method.IsGenericMethod || method.MethodKind != MethodKind.Ordinary ||
            method.IsExtern || method.IsAsync || !method.ReturnsVoid || method.ReturnsByRef ||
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
            if (parameter.RefKind == RefKind.Ref && SymbolEqualityComparer.Default.Equals(parameter.Type, stateType))
                stateFormals++;
            else if (parameter.RefKind != RefKind.None ||
                     Behavioral.RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null)
                return false;
        }
        return stateFormals == 1;
    }

    private static bool HasUnsupportedEscapeOrCallEffect(IFieldReferenceOperation field)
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

    private static bool IsAssignmentTarget(IFieldReferenceOperation field)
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

    private static bool IsReadModifyWrite(IFieldReferenceOperation field)
    {
        IOperation current = field;
        while (current.Parent is IParenthesizedOperation or IConversionOperation)
            current = current.Parent;
        return current.Parent is ICompoundAssignmentOperation or IIncrementOrDecrementOperation;
    }

    private static bool IsNestedAssignmentTarget(IFieldReferenceOperation field)
    {
        IOperation current = field;
        while (current.Parent is IParenthesizedOperation or IConversionOperation or IFieldReferenceOperation)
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
