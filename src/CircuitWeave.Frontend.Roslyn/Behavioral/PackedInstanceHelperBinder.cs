using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class PackedInstanceHelperBinder
{
    internal static bool TryRebase(IInvocationOperation invocation, PackedStateLayoutV1 layout,
        bool instanceRoot, out IReadOnlyList<PackedStateFieldBindingV1> fields) =>
        TryRebaseReceiver(invocation.Instance, layout, instanceRoot, out fields);

    internal static bool TryRebaseReceiver(IOperation? receiver, PackedStateLayoutV1 layout,
        bool instanceRoot, out IReadOnlyList<PackedStateFieldBindingV1> fields)
    {
        fields = [];
        List<IFieldSymbol> prefix = new List<IFieldSymbol>();
        IOperation? current = layout.Aliases?.Resolve(receiver) ?? receiver;
        while (current is not null)
        {
            if (current is IParenthesizedOperation parenthesized)
            {
                current = parenthesized.Operand;
                continue;
            }
            IFieldSymbol? storage = PackedStateLocation.Storage(current);
            if (storage is null) break;
            // A value-returning property or readonly field would invoke a defensive copy.
            bool stableReference = layout.NonNullSelectedPaths &&
                storage.Type is INamedTypeSymbol { TypeKind: TypeKind.Class };
            bool writableValue = storage.Type.TypeKind == TypeKind.Struct && !storage.IsReadOnly;
            bool directAutoProperty = current is IPropertyReferenceOperation property &&
                PropertyHasDirectStorage(property.Property);
            if (storage.IsStatic || (!writableValue && !stableReference) ||
                current is IPropertyReferenceOperation && (!stableReference || !directAutoProperty)) return false;
            prefix.Add(storage);
            current = PackedStateLocation.Receiver(current);
            if (layout.Aliases is { } aliases) current = aliases.Resolve(current);
        }
        if (!PackedStateLocation.IsRoot(current, layout.StateParameter, instanceRoot, layout.Aliases)) return false;
        prefix.Reverse();
        List<PackedStateFieldBindingV1> rebased = new List<PackedStateFieldBindingV1>();
        foreach (PackedStateFieldBindingV1 binding in layout.Fields)
        {
            IReadOnlyList<IFieldSymbol> path = binding.Path ?? [binding.Field];
            if (path.Count <= prefix.Count || prefix.Where((field, index) =>
                    !SymbolEqualityComparer.Default.Equals(field, path[index])).Any())
                continue;
            rebased.Add(binding with { Path = path.Skip(prefix.Count).ToArray(), CallerLocation = binding.Location });
        }
        if (rebased.Count == 0) return false;
        fields = rebased;
        return true;
    }

    private static bool PropertyHasDirectStorage(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences is [var site] &&
        site.GetSyntax() is PropertyDeclarationSyntax syntax &&
        syntax.ExpressionBody is null && syntax.Initializer is null &&
        syntax.AccessorList is { } accessors &&
        accessors.Accessors.Count > 0 &&
        accessors.Accessors.All(accessor => accessor.Body is null &&
            accessor.ExpressionBody is null && !accessor.SemicolonToken.IsMissing);

    // The caller must additionally prove that the receiver is a writable,
    // uniquely identified state location. This check establishes the callee.
    internal static bool IsExactOwnedTarget(IInvocationOperation invocation, Compilation compilation,
        Func<SyntaxTree, bool> isPinned, CancellationToken token) =>
        !invocation.IsVirtual && IsExactOwnedTarget(invocation.TargetMethod, invocation.Instance,
            compilation, isPinned, token);

    internal static bool IsExactOwnedSetter(IPropertyReferenceOperation property, Compilation compilation,
        Func<SyntaxTree, bool> isPinned, CancellationToken token) =>
        property.Arguments.Length == 0 && property.Property.SetMethod is { } setter &&
        !property.Property.IsVirtual && !property.Property.IsOverride && !property.Property.IsAbstract &&
        IsExactOwnedTarget(setter, property.Instance, compilation, isPinned, token);

    private static bool IsExactOwnedTarget(IMethodSymbol method, IOperation? receiver,
        Compilation compilation, Func<SyntaxTree, bool> isPinned, CancellationToken token)
    {
        if (receiver is null || method.IsStatic ||
            method.IsVirtual || method.IsOverride || method.IsAbstract || method.IsGenericMethod ||
            method.IsExtern || method.IsAsync || method.ReturnsByRef || method.ReturnsByRefReadonly ||
            method.MethodKind is not (MethodKind.Ordinary or MethodKind.PropertySet) ||
            (!method.ReturnsVoid && RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null) ||
            (method.ContainingType.TypeKind != TypeKind.Struct &&
             method.ContainingType.TypeKind != TypeKind.Class) ||
            method.ContainingType.IsRefLikeType ||
            !SymbolEqualityComparer.Default.Equals(receiver.Type, method.ContainingType) ||
            !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None ||
                RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null) ||
            method.DeclaringSyntaxReferences is not [var site] || !isPinned(site.SyntaxTree))
            return false;

        token.ThrowIfCancellationRequested();
        return site.GetSyntax(token) is MethodDeclarationSyntax or AccessorDeclarationSyntax &&
            !method.GetAttributes().Concat(method.ContainingType.GetAttributes())
            .Concat(method.ContainingAssembly.GetAttributes()).Any(attribute =>
                attribute.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute");
    }
}
