using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

// A local reference is transparent only if its declaration names one stable
// selected receiver and every use preserves that identity. Struct copies never alias.
internal sealed class PackedReceiverAliases
{
    private readonly Dictionary<ILocalSymbol, IOperation> values = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IParameterSymbol> _receiverFormals = new(SymbolEqualityComparer.Default);
    internal bool Contains(IParameterSymbol symbol) => _receiverFormals.Contains(symbol);
    internal bool Contains(ILocalSymbol symbol) => values.ContainsKey(symbol);

    internal IOperation? Resolve(IOperation? operation)
    {
        while (true)
        {
            if (operation is IParenthesizedOperation group) operation = group.Operand;
            else if (operation is ILocalReferenceOperation local && values.TryGetValue(local.Local, out IOperation? value))
                operation = value;
            else return operation;
        }
    }

    internal bool IsInitializer(IOperation operation) =>
        operation.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declaration } &&
        values.TryGetValue(declaration.Symbol, out IOperation? value) && ReferenceEquals(operation, value);

    internal static PackedReceiverAliases Analyze(IEnumerable<IOperation> operations, PackedStateLayoutV1 layout,
        bool instanceRoot, CancellationToken token)
    {
        PackedReceiverAliases aliases = new PackedReceiverAliases();
        if (!layout.NonNullSelectedPaths) return aliases;
        foreach (IParameterSymbol formal in layout.ReceiverFormals)
            aliases._receiverFormals.Add(formal);
        foreach (IVariableDeclaratorOperation declaration in operations.OfType<IVariableDeclaratorOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (declaration.Symbol is not { RefKind: RefKind.None, Type.TypeKind: TypeKind.Class } local ||
                declaration.Initializer?.Value is not { } value ||
                !SymbolEqualityComparer.Default.Equals(local.Type, value.Type)) continue;
            if (layout.Fields.Any(binding => PackedStateLocation.TryResolvePrefix(value, layout.StateParameter,
                    binding, out int length, instanceRoot, aliases) && length < (binding.Path?.Count ?? 1)))
                aliases.values.Add(local, value);
        }
        foreach (ILocalReferenceOperation reference in operations.OfType<ILocalReferenceOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (!aliases.Contains(reference.Local)) continue;
            IOperation use = reference;
            while (use.Parent is IParenthesizedOperation group) use = group;
            if (aliases.IsInitializer(use)) continue;
            // AnalyzeCore must subsequently bind this exact argument to a recursively
            // admitted state formal. No other use as an argument is transparent.
            if (reference.Parent is IArgumentOperation { Parameter.RefKind: RefKind.None,
                Parent: IInvocationOperation { TargetMethod.IsStatic: true } }) continue;
            if (use.Parent is not { } parent ||
                !ReferenceEquals(PackedStateLocation.Receiver(parent), use) &&
                !(parent is IInvocationOperation call && ReferenceEquals(call.Instance, use)))
                throw new InvalidOperationException("A packed receiver alias cannot be reassigned, passed or returned.");
        }
        return aliases;
    }
}

/// <summary>Resolves exact storage paths, including source auto-properties with direct storage.</summary>
internal static class PackedStateLocation
{
    internal static IFieldSymbol? FindStorage(INamedTypeSymbol receiver, string name)
    {
        ImmutableArray<ISymbol> members = receiver.GetMembers(name);
        if (members is [IFieldSymbol field] && !field.IsImplicitlyDeclared)
            return field;
        if (members is not [IPropertySymbol property] || property.IsStatic || property.IsIndexer ||
            property.IsVirtual || property.IsOverride || property.IsAbstract || property.ReturnsByRef ||
            property.ReturnsByRefReadonly || property.ExplicitInterfaceImplementations.Length != 0 ||
            property.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax() is not PropertyDeclarationSyntax syntax ||
            syntax.ExpressionBody is not null || syntax.Initializer is not null ||
            syntax.AccessorList is null || syntax.AccessorList.Accessors.Any(a =>
                a.Body is not null || a.ExpressionBody is not null || a.SemicolonToken.IsMissing))
            return null;

        return receiver.GetMembers().OfType<IFieldSymbol>().SingleOrDefault(candidate =>
            SymbolEqualityComparer.Default.Equals(candidate.AssociatedSymbol, property));
    }

    internal static IFieldSymbol? Storage(IOperation operation) => operation switch
    {
        IFieldReferenceOperation field => field.Field,
        IPropertyReferenceOperation property when property.Arguments.Length == 0 =>
            PropertyStorage(property.Property),
        _ => null
    };

    internal static IFieldSymbol? PropertyStorage(IPropertySymbol property)
    {
        IFieldSymbol? field = FindStorage(property.ContainingType, property.Name);
        return field is not null && SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property)
            ? field : null;
    }

    internal static IOperation? Receiver(IOperation operation) => operation switch
    {
        IFieldReferenceOperation field => field.Instance,
        IPropertyReferenceOperation property => property.Instance,
        _ => null
    };

    internal static bool TryResolve(IOperation operation, IParameterSymbol root,
        IReadOnlyList<PackedStateFieldBindingV1> bindings, out PackedStateFieldBindingV1? binding,
        bool instanceRoot = false, PackedReceiverAliases? aliases = null)
    {
        binding = null;
        foreach (PackedStateFieldBindingV1 candidate in bindings)
        {
            IReadOnlyList<IFieldSymbol> path = candidate.Path ?? [candidate.Field];
            IOperation? current = operation;
            bool matches = true;
            for (int index = path.Count - 1; index >= 0; index--)
            {
                if (current is null || !SymbolEqualityComparer.Default.Equals(Storage(current), path[index]))
                {
                    matches = false;
                    break;
                }
                current = Receiver(current);
                if (aliases is not null) current = aliases.Resolve(current);
            }
            if (matches && IsRoot(current, root, instanceRoot, aliases))
            {
                binding = candidate;
                return true;
            }
        }
        return false;
    }

    internal static bool IsRoot(IOperation? operation, IParameterSymbol root, bool instanceRoot = false,
        PackedReceiverAliases? aliases = null) =>
        instanceRoot
            ? operation is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance }
            : operation is IParameterReferenceOperation parameter &&
              (SymbolEqualityComparer.Default.Equals(parameter.Parameter, root) || aliases?.Contains(parameter.Parameter) == true);

    internal static bool TryResolvePrefix(IOperation? operation, IParameterSymbol root,
        PackedStateFieldBindingV1 binding, out int prefixLength, bool instanceRoot = false,
        PackedReceiverAliases? aliases = null)
    {
        prefixLength = 0;
        IReadOnlyList<IFieldSymbol> path = binding.Path ?? [binding.Field];
        IOperation? current = aliases is null ? operation : aliases.Resolve(operation);
        List<IFieldSymbol> reversed = new List<IFieldSymbol>();
        while (current is not null && !IsRoot(current, root, instanceRoot, aliases))
        {
            IFieldSymbol? field = Storage(current);
            if (field is null || reversed.Count >= path.Count) return false;
            reversed.Add(field);
            current = Receiver(current);
            if (aliases is not null) current = aliases.Resolve(current);
        }
        if (!IsRoot(current, root, instanceRoot, aliases)) return false;
        for (int index = 0; index < reversed.Count; index++)
            if (!SymbolEqualityComparer.Default.Equals(reversed[reversed.Count - index - 1], path[index]))
                return false;
        prefixLength = reversed.Count;
        return true;
    }
}
