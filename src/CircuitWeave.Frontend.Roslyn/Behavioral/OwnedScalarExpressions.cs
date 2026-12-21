using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class OwnedScalarExpressions
{
    internal static IOperation? ReturnedValue(IOperation? body) => body switch
    {
        IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } => value,
        IReturnOperation { ReturnedValue: { } value } => value,
        _ => null
    };

    internal static IReadOnlyDictionary<IMethodSymbol, IOperation> Collect(Compilation compilation,
        IOperation root, Func<SyntaxTree, bool> isPinned, CancellationToken token,
        IReadOnlySet<IMethodSymbol>? stateMethods = null)
    {
        const int maxMethods = 32;
        const int maxOperations = 16_384;
        Dictionary<IMethodSymbol, IOperation> helpers = new Dictionary<IMethodSymbol, IOperation>(SymbolEqualityComparer.Default);
        Queue<IOperation> pending = new Queue<IOperation>();
        pending.Enqueue(root);
        int operations = 0;
        while (pending.TryDequeue(out IOperation? body))
        {
            foreach (IOperation operation in body.DescendantsAndSelf())
            {
                token.ThrowIfCancellationRequested();
                if (++operations > maxOperations)
                    throw new BehavioralExpressionRefusalException("Owned helper operation budget exceeded.");
                if (operation is not IInvocationOperation invocation) continue;
                IMethodSymbol method = invocation.TargetMethod;
                // Stateful helpers are composed by PackedStateSsaBuilder. Their arguments still
                // remain in this traversal, so pure scalar helpers used to compute arguments are
                // discovered normally.
                if (stateMethods?.Contains(method) == true) continue;
                if (helpers.ContainsKey(method)) continue;
                if (invocation.Instance is not null || !method.IsStatic || method.IsGenericMethod ||
                    method.MethodKind != MethodKind.Ordinary || method.IsExtern || method.IsAsync ||
                    method.ReturnsByRef || method.ReturnsByRefReadonly ||
                    method.GetAttributes().Concat(method.ContainingType.GetAttributes())
                        .Concat(method.ContainingAssembly.GetAttributes()).Any(a =>
                            a.AttributeClass?.ToDisplayString() == "CircuitWeave.Contracts.HwIgnoreAttribute") ||
                    RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null ||
                    method.Parameters.Any(p => p.RefKind != RefKind.None ||
                        RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                    !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) ||
                    method.DeclaringSyntaxReferences is not [var site] || !isPinned(site.SyntaxTree) ||
                    site.GetSyntax(token) is not MethodDeclarationSyntax syntax ||
                    helpers.Count == maxMethods)
                    throw new BehavioralExpressionRefusalException("Expected a bounded source-owned scalar helper.");
                SemanticModel model = compilation.GetSemanticModel(site.SyntaxTree);
                IMethodBodyOperation? methodBody = model.GetOperation(syntax, token) as IMethodBodyOperation;
                IOperation? value = ReturnedValue(methodBody?.BlockBody ?? methodBody?.ExpressionBody);
                if (value is null || !SymbolEqualityComparer.Default.Equals(value.Type, method.ReturnType))
                    throw new BehavioralExpressionRefusalException("Owned scalar helpers require one typed return expression.");
                helpers.Add(method, value);
                pending.Enqueue(value);
            }
        }
        return helpers;
    }
}
