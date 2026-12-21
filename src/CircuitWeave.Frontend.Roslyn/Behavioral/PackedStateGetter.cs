using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class PackedStateGetter
{
    // Recover the storage read by an expression getter, including calls on the same this.
    // The caller records the read at the property site, where its state version is known.
    internal static PackedStateFieldBindingV1? Bind(IPropertyReferenceOperation access,
        PackedStateLayoutV1 layout, bool instanceRoot, Compilation compilation, Func<SyntaxTree, bool> pinned,
        Dictionary<IMethodSymbol, IOperation> expressions, CancellationToken token)
    {
        IPropertySymbol property = access.Property;
        if (property.GetMethod is not { } getter || property.IsIndexer || access.Instance is null ||
            property.DeclaringSyntaxReferences is not [var site] || !pinned(site.SyntaxTree) ||
            Ignored(property) || RoslynBehavioralScalarBuilder.ScalarType(property.Type) is null)
            return null;

        HashSet<IMethodSymbol> visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        IFieldSymbol? storage = null;
        int operations = 0;
        bool Inspect(IMethodSymbol method)
        {
            token.ThrowIfCancellationRequested();
            if (visited.Contains(method)) return true;
            if (visited.Count >= 32 || expressions.Count >= 128 && !expressions.ContainsKey(method) ||
                method.IsStatic || method.IsAbstract || method.IsVirtual || method.IsOverride || method.IsAsync ||
                method.IsExtern || method.IsGenericMethod || method.ReturnsByRef || method.ReturnsByRefReadonly ||
                method.MethodKind is not (MethodKind.PropertyGet or MethodKind.Ordinary) ||
                RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null ||
                method.Parameters.Any(p => p.RefKind != RefKind.None || Ignored(p) ||
                    RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                !SymbolEqualityComparer.Default.Equals(method.ContainingType, property.ContainingType) ||
                !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) ||
                Ignored(method) || Ignored(method.ContainingType) || Ignored(method.ContainingAssembly) ||
                method.DeclaringSyntaxReferences is not [var declaration] || !pinned(declaration.SyntaxTree))
                return false;
            visited.Add(method);
            if (!expressions.TryGetValue(method, out IOperation? expression))
            {
                SyntaxNode syntax = declaration.GetSyntax(token);
                ExpressionSyntax? value = syntax switch
                {
                    AccessorDeclarationSyntax a => a.ExpressionBody?.Expression ?? Returned(a.Body),
                    ArrowExpressionClauseSyntax arrow => arrow.Expression,
                    PropertyDeclarationSyntax p => p.ExpressionBody?.Expression,
                    MethodDeclarationSyntax m => m.ExpressionBody?.Expression ?? Returned(m.Body),
                    _ => null
                };
                // Roslyn binds the operation to the enclosed expression for redundant parentheses.
                while (value is ParenthesizedExpressionSyntax grouped)
                    value = grouped.Expression;
                if (value is null || compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(value, token)
                    is not { } op || !SymbolEqualityComparer.Default.Equals(op.Type, method.ReturnType))
                    return false;
                expression = op;
                expressions.Add(method, expression);
            }
            foreach (IOperation inner in expression.DescendantsAndSelf())
            {
                if (++operations > 4096) return false;
                if (inner is IInvocationOperation call && (call.Instance is not IInstanceReferenceOperation
                    { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } || !Inspect(call.TargetMethod)))
                    return false;
                if (inner is IFieldReferenceOperation { Field.IsConst: false } field)
                {
                    if (field.Instance is not IInstanceReferenceOperation
                        { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } ||
                        field.Field.IsVolatile || field.Field.RefKind != RefKind.None ||
                        storage is not null && !SymbolEqualityComparer.Default.Equals(storage, field.Field))
                        return false;
                    storage = field.Field;
                }
            }
            return true;
        }
        if (!Inspect(getter) || storage is null) return null;
        return layout.Fields.SingleOrDefault(binding =>
            SymbolEqualityComparer.Default.Equals(binding.Field, storage) &&
            PackedStateLocation.TryResolvePrefix(access.Instance, layout.StateParameter, binding,
                out int length, instanceRoot, layout.Aliases) && length == (binding.Path?.Count ?? 1) - 1);
    }

    private static ExpressionSyntax? Returned(BlockSyntax? body) =>
        body?.Statements is [ReturnStatementSyntax statement] ? statement.Expression : null;

    private static bool Ignored(ISymbol symbol) => symbol.GetAttributes().Any(attribute =>
        attribute.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute");
}
