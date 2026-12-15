using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Resolves exact storage paths, including source auto-properties with direct storage.</summary>
internal static class PackedStateLocation
{
    internal static IFieldSymbol? FindStorage(INamedTypeSymbol receiver, string name)
    {
        var members = receiver.GetMembers(name);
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
        bool instanceRoot = false)
    {
        binding = null;
        foreach (var candidate in bindings)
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
            }
            if (matches && IsRoot(current, root, instanceRoot))
            {
                binding = candidate;
                return true;
            }
        }
        return false;
    }

    internal static bool IsRoot(IOperation? operation, IParameterSymbol root, bool instanceRoot = false) =>
        instanceRoot
            ? operation is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance }
            : operation is IParameterReferenceOperation parameter &&
              SymbolEqualityComparer.Default.Equals(parameter.Parameter, root);

    internal static bool TryResolvePrefix(IOperation? operation, IParameterSymbol root,
        PackedStateFieldBindingV1 binding, out int prefixLength, bool instanceRoot = false)
    {
        prefixLength = 0;
        IReadOnlyList<IFieldSymbol> path = binding.Path ?? [binding.Field];
        IOperation? current = operation;
        var reversed = new List<IFieldSymbol>();
        while (current is not null && !IsRoot(current, root, instanceRoot))
        {
            IFieldSymbol? field = Storage(current);
            if (field is null || reversed.Count >= path.Count) return false;
            reversed.Add(field);
            current = Receiver(current);
        }
        if (!IsRoot(current, root, instanceRoot)) return false;
        for (int index = 0; index < reversed.Count; index++)
            if (!SymbolEqualityComparer.Default.Equals(reversed[reversed.Count - index - 1], path[index]))
                return false;
        prefixLength = reversed.Count;
        return true;
    }
}
