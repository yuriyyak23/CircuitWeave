using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Recognizes only a newly created, immediately invoked static method group.</summary>
internal static class ImmediateStaticDelegate
{
    internal static bool TryResolve(IInvocationOperation invocation, out IMethodSymbol target)
    {
        target = null!;
        IOperation? receiver = invocation.Instance;
        while (receiver is IParenthesizedOperation parenthesized)
            receiver = parenthesized.Operand;
        if (invocation.TargetMethod is not { MethodKind: MethodKind.DelegateInvoke } invoke ||
            receiver is not IDelegateCreationOperation
            {
                Target: IMethodReferenceOperation { Instance: null, Method: { } method }, Type: { } delegateType
            } ||
            !SymbolEqualityComparer.Default.Equals(delegateType, invoke.ContainingType) ||
            method is not { IsStatic: true, MethodKind: MethodKind.Ordinary or MethodKind.LocalFunction, IsGenericMethod: false,
                IsAsync: false, IsExtern: false, IsVirtual: false, IsAbstract: false, IsOverride: false, ReturnsVoid: false, ReturnsByRef: false, ReturnsByRefReadonly: false,
                DeclaringSyntaxReferences.Length: 1 } ||
            invoke.ReturnsByRef || invoke.ReturnsByRefReadonly ||
            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null ||
            !SymbolEqualityComparer.Default.Equals(method.ReturnType, invoke.ReturnType) ||
            !SymbolEqualityComparer.Default.Equals(invocation.Type, invoke.ReturnType) ||
            method.Parameters.Length != invoke.Parameters.Length ||
            invocation.Arguments.Length != method.Parameters.Length)
            return false;

        if (method.MethodKind == MethodKind.LocalFunction)
        {
            if (method.DeclaringSyntaxReferences[0].GetSyntax() is not LocalFunctionStatementSyntax localSyntax ||
                localSyntax.SyntaxTree != invocation.Syntax.SyntaxTree ||
                !localSyntax.Modifiers.Any(SyntaxKind.StaticKeyword) || invocation.SemanticModel is not { } semanticModel ||
                semanticModel.GetDeclaredSymbol(localSyntax) is not { } localSymbol ||
                !SymbolEqualityComparer.Default.Equals(localSymbol, method) ||
                method.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary } containingMethod ||
                !SymbolEqualityComparer.Default.Equals(semanticModel.GetEnclosingSymbol(invocation.Syntax.SpanStart), containingMethod))
                return false;
        }

        for (int i = 0; i < method.Parameters.Length; i++)
            if (method.Parameters[i].RefKind != RefKind.None || invoke.Parameters[i].RefKind != RefKind.None ||
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.Parameters[i].Type) is null ||
                !SymbolEqualityComparer.Default.Equals(method.Parameters[i].Type, invoke.Parameters[i].Type))
                return false;
        var seen = new HashSet<int>();
        foreach (var argument in invocation.Arguments)
            if (argument is not { ArgumentKind: ArgumentKind.Explicit, Parameter: { } formal } ||
                formal.Ordinal < 0 || formal.Ordinal >= invoke.Parameters.Length || !seen.Add(formal.Ordinal) ||
                !SymbolEqualityComparer.Default.Equals(formal, invoke.Parameters[formal.Ordinal]) ||
                !SymbolEqualityComparer.Default.Equals(argument.Value.Type, formal.Type))
                return false;

        target = method;
        return true;
    }

    internal static IOperation? GetOwnedBody(SemanticModel model, SyntaxNode declaration,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(declaration);
        token.ThrowIfCancellationRequested();
        return declaration switch
        {
            MethodDeclarationSyntax method when method.SyntaxTree == model.SyntaxTree &&
                model.GetDeclaredSymbol(method, token) is { } symbol &&
                symbol.MethodKind == MethodKind.Ordinary &&
                model.GetOperation(method, token) is IMethodBodyOperation body => body.BlockBody ?? body.ExpressionBody,
            LocalFunctionStatementSyntax local when local.SyntaxTree == model.SyntaxTree &&
                local.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                model.GetDeclaredSymbol(local, token) is { MethodKind: MethodKind.LocalFunction, IsStatic: true } symbol &&
                model.GetOperation(local, token) is ILocalFunctionOperation function &&
                SymbolEqualityComparer.Default.Equals(function.Symbol, symbol) => function.Body,
            _ => null
        };
    }

    internal static bool IsOwnedLocalDeclaration(ILocalFunctionOperation declaration, IOperation body,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(body);
        token.ThrowIfCancellationRequested();
        if (declaration.Symbol is not { IsStatic: true, MethodKind: MethodKind.LocalFunction } local ||
            declaration.Syntax is not LocalFunctionStatementSyntax syntax ||
            !syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            declaration.SemanticModel is not { } model ||
            syntax.SyntaxTree != model.SyntaxTree ||
            model.GetDeclaredSymbol(syntax, token) is not { } symbol ||
            !SymbolEqualityComparer.Default.Equals(symbol, local) ||
            !ReferenceEquals(declaration.Parent, body) || body is not IBlockOperation ||
            declaration.Body is null || GetOwnedBody(model, syntax, token) is null)
            return false;

        Stack<IOperation> pending = new Stack<IOperation>();
        pending.Push(body);
        while (pending.TryPop(out IOperation? operation))
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(operation, body) &&
                operation is ILocalFunctionOperation or IAnonymousFunctionOperation)
                continue;
            if (operation is IInvocationOperation invocation && TryResolve(invocation, out var target) &&
                SymbolEqualityComparer.Default.Equals(target, local))
                return true;
            foreach (IOperation child in operation.ChildOperations)
                pending.Push(child);
        }
        return false;
    }
}
