using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Recognizes only a newly created, immediately invoked static method group.</summary>
internal static class ImmediateStaticDelegate
{
    internal sealed record CapturedReceiver(IMethodSymbol Target, IMethodSymbol Invoke, SyntaxNode Call);

    internal static bool TryCaptureReceiver(IOperation value, SemanticModel model, CancellationToken token,
        out CapturedReceiver capture)
    {
        capture = null!;
        IOperation operand = UnwrapDelegate(value);
        if (value.Syntax.SyntaxTree != model.SyntaxTree ||
            operand is not IDelegateCreationOperation
                { Target: IMethodReferenceOperation { Instance: null, Method: { } capturedMethod } } ||
            value.Syntax.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault() is not { } site ||
            model.GetOperation(site, token) is not IInvocationOperation { Instance: { } receiver } invocation ||
            !TryResolve(invocation, out var target) ||
            !SymbolEqualityComparer.Default.Equals(target, capturedMethod) ||
            !SymbolEqualityComparer.Default.Equals(value.Type, receiver.Type) ||
            UnwrapDelegate(receiver) is not IDelegateCreationOperation
                { Target: IMethodReferenceOperation sourceReference } ||
            operand is not IDelegateCreationOperation { Target: IMethodReferenceOperation capturedReference } ||
            sourceReference.Syntax.SyntaxTree != capturedReference.Syntax.SyntaxTree ||
            sourceReference.Syntax.Span != capturedReference.Syntax.Span)
            return false;
        capture = new(target, invocation.TargetMethod, site);
        return true;
    }

    internal static bool TryResolveCaptured(IInvocationOperation invocation,
        IReadOnlyDictionary<CaptureId, CapturedReceiver>? captures, out IMethodSymbol target)
    {
        target = null!;
        if (captures is null || invocation.Instance is not { } receiver ||
            UnwrapDelegate(receiver) is not IFlowCaptureReferenceOperation reference ||
            !captures.TryGetValue(reference.Id, out var capture) ||
            capture.Call.SyntaxTree != invocation.Syntax.SyntaxTree || capture.Call.Span != invocation.Syntax.Span ||
            !SymbolEqualityComparer.Default.Equals(capture.Invoke, invocation.TargetMethod) ||
            !SymbolEqualityComparer.Default.Equals(capture.Invoke.ContainingType, reference.Type) ||
            !SymbolEqualityComparer.Default.Equals(capture.Invoke.ReturnType, invocation.Type) ||
            !HasExactArguments(invocation, capture.Invoke))
            return false;
        target = capture.Target;
        return true;
    }

    // Direct calls share the same closed, capture-free top-level local profile.
    internal static bool TryResolveDirectLocal(IInvocationOperation invocation, out IMethodSymbol target,
        SemanticModel? sourceModel = null)
    {
        target = null!;
        if (invocation.Instance is not null || invocation.TargetMethod is not
            { MethodKind: MethodKind.LocalFunction, IsStatic: true, IsGenericMethod: false,
              IsAsync: false, IsExtern: false, ReturnsVoid: false, ReturnsByRef: false,
              ReturnsByRefReadonly: false, DeclaringSyntaxReferences.Length: 1 } method ||
            method.DeclaringSyntaxReferences[0].GetSyntax() is not LocalFunctionStatementSyntax
                { Parent: BlockSyntax { Parent: MethodDeclarationSyntax } } syntax ||
            syntax.SyntaxTree != invocation.Syntax.SyntaxTree || !syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            ResolveLocalModel(invocation, method, sourceModel, immediate: false) is not { } model ||
            !SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(syntax), method) ||
            method.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary } owner ||
            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null ||
            !HasExactArguments(invocation, method) ||
            method.Parameters.Any(p => p.RefKind != RefKind.None ||
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null)) return false;
        if (!IsLocalCaller(invocation, model, owner)) return false;
        target = method;
        return true;
    }

    internal static bool TryResolve(IInvocationOperation invocation, out IMethodSymbol target,
        SemanticModel? sourceModel = null)
    {
        target = null!;
        IOperation? receiver = invocation.Instance is { } instance ? UnwrapDelegate(instance) : null;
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
            !HasExactArguments(invocation, invoke))
            return false;

        if (method.MethodKind == MethodKind.LocalFunction)
        {
            if (method.DeclaringSyntaxReferences[0].GetSyntax() is not LocalFunctionStatementSyntax localSyntax ||
                localSyntax.SyntaxTree != invocation.Syntax.SyntaxTree ||
                !localSyntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                ResolveLocalModel(invocation, method, sourceModel, immediate: true) is not { } semanticModel ||
                semanticModel.GetDeclaredSymbol(localSyntax) is not { } localSymbol ||
                !SymbolEqualityComparer.Default.Equals(localSymbol, method) ||
                method.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary } containingMethod ||
                localSyntax.Parent is not BlockSyntax { Parent: MethodDeclarationSyntax } ||
                !IsLocalCaller(invocation, semanticModel, containingMethod))
                return false;
        }

        for (int i = 0; i < method.Parameters.Length; i++)
            if (method.Parameters[i].RefKind != RefKind.None || invoke.Parameters[i].RefKind != RefKind.None ||
                Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.Parameters[i].Type) is null ||
                !SymbolEqualityComparer.Default.Equals(method.Parameters[i].Type, invoke.Parameters[i].Type))
                return false;
        target = method;
        return true;
    }

    // Bind omitted literals against the signature at the call site. A delegate's
    // Invoke and its method group may declare different optional values.
    private static bool HasExactArguments(IInvocationOperation invocation, IMethodSymbol signature)
    {
        if (invocation.Arguments.Length != signature.Parameters.Length) return false;
        var seen = new HashSet<int>();
        foreach (var argument in invocation.Arguments)
            if (argument.Parameter is not { } formal ||
                (argument.ArgumentKind != ArgumentKind.Explicit && !IsLiteralDefaultArgument(argument)) ||
                argument.InConversion.IsUserDefined || argument.OutConversion.IsUserDefined ||
                HasUserConversion(argument.Value) ||
                (uint)formal.Ordinal >= (uint)signature.Parameters.Length || !seen.Add(formal.Ordinal) ||
                !SymbolEqualityComparer.Default.Equals(formal, signature.Parameters[formal.Ordinal]) ||
                !SymbolEqualityComparer.Default.Equals(argument.Value.Type, formal.Type))
                return false;
        return true;
    }

    // Roslyn may put an argument conversion in Value rather than InConversion.
    // Such an operator is a call with its own effects and cannot be treated as
    // a scalar argument conversion when binding the owned helper.
    private static bool HasUserConversion(IOperation value)
    {
        while (true)
        {
            switch (value)
            {
                case IParenthesizedOperation parentheses:
                    value = parentheses.Operand;
                    break;
                case IConversionOperation conversion:
                    if (conversion.OperatorMethod is not null || conversion.Conversion.IsUserDefined) return true;
                    value = conversion.Operand;
                    break;
                default:
                    return false;
            }
        }
    }

    // Exclude attributed parameters and synthesized caller-dependent defaults.
    // Roslyn can represent a scalar default as either a literal or a typed
    // default operation. Both must match the exact declared constant.
    internal static bool IsLiteralDefaultArgument(IArgumentOperation argument) =>
        argument is
        {
            ArgumentKind: ArgumentKind.DefaultValue,
            IsImplicit: true,
            Parameter: { IsOptional: true, HasExplicitDefaultValue: true, RefKind: RefKind.None } formal,
            Value: { ConstantValue: { HasValue: true, Value: { } literal } } value
        } &&
        value is ILiteralOperation or IDefaultValueOperation &&
        Behavioral.RoslynBehavioralScalarBuilder.ScalarType(formal.Type) is not null &&
        formal.GetAttributes().IsEmpty &&
        SymbolEqualityComparer.Default.Equals(value.Type, formal.Type) &&
        Equals(literal, formal.ExplicitDefaultValue);

    // An identity conversion of the exact delegate type can only preserve the
    // receiver. Any conversion that changes its type remains outside this profile.
    private static IOperation? DelegateOperand(IOperation operation) => operation switch
    {
        IParenthesizedOperation group => group.Operand,
        IConversionOperation
        {
            Type: { TypeKind: TypeKind.Delegate } type,
            Operand: { Type: { } operandType } operand,
            OperatorMethod: null,
            Conversion: { Exists: true, IsIdentity: true, IsUserDefined: false }
        } when SymbolEqualityComparer.Default.Equals(type, operandType) => operand,
        _ => null
    };

    private static IOperation UnwrapDelegate(IOperation operation)
    {
        while (DelegateOperand(operation) is { } operand) operation = operand;
        return operation;
    }

    private static SemanticModel? ResolveLocalModel(IInvocationOperation invocation, IMethodSymbol method,
        SemanticModel? sourceModel, bool immediate)
    {
        if (invocation.SemanticModel is { } knownModel) return knownModel;
        // A CFG operation need not carry its semantic model. Rebind the exact
        // invocation syntax before using the CFG owner's model for local scope.
        if (sourceModel is null || sourceModel.SyntaxTree != invocation.Syntax.SyntaxTree ||
            sourceModel.GetOperation(invocation.Syntax) is not IInvocationOperation source ||
            !SymbolEqualityComparer.Default.Equals(source.TargetMethod, invocation.TargetMethod))
            return null;
        bool resolved = immediate ? TryResolve(source, out var target) : TryResolveDirectLocal(source, out target);
        return resolved && SymbolEqualityComparer.Default.Equals(target, method) ? sourceModel : null;
    }

    private static bool IsLocalCaller(IInvocationOperation invocation, SemanticModel model, IMethodSymbol owner)
    {
        // A sibling may call this function only from its own top-level static
        // declaration in the very same ordinary method.
        IMethodSymbol? caller = model.GetEnclosingSymbol(invocation.Syntax.SpanStart) as IMethodSymbol;
        if (!SymbolEqualityComparer.Default.Equals(caller, owner) &&
            !(caller is { MethodKind: MethodKind.LocalFunction, IsStatic: true, DeclaringSyntaxReferences.Length: 1 } &&
              SymbolEqualityComparer.Default.Equals(caller.ContainingSymbol, owner) &&
              caller.DeclaringSyntaxReferences[0].GetSyntax() is LocalFunctionStatementSyntax
                  { Parent: BlockSyntax { Parent: MethodDeclarationSyntax } } callerSyntax &&
              callerSyntax.SyntaxTree == model.SyntaxTree &&
              callerSyntax.Modifiers.Any(SyntaxKind.StaticKeyword) &&
              SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(callerSyntax), caller)))
            return false;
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

        // Follow only proven calls. A sibling declaration can be used solely
        // from another reachable sibling, so a scan of the root alone is
        // insufficient. Keep the same bounded, acyclic ownership contract.
        HashSet<IMethodSymbol> active = new(SymbolEqualityComparer.Default);
        HashSet<IMethodSymbol> visited = new(SymbolEqualityComparer.Default);
        int operations = 0;
        bool Visit(IOperation root)
        {
            Stack<IOperation> pending = new();
            pending.Push(root);
            while (pending.TryPop(out IOperation? operation))
            {
                token.ThrowIfCancellationRequested();
                if (++operations > 16_384) return false;
                if (!ReferenceEquals(operation, root) &&
                    operation is ILocalFunctionOperation or IAnonymousFunctionOperation)
                    continue;
                if (operation is IMethodReferenceOperation reference && reference.Method.MethodKind == MethodKind.LocalFunction)
                {
                    IOperation receiver = reference;
                    while (receiver.Parent is { } parent &&
                        (parent is IDelegateCreationOperation { Target: var target } && ReferenceEquals(target, receiver) ||
                         ReferenceEquals(DelegateOperand(parent), receiver)))
                        receiver = parent;
                    if (receiver.Parent is not IInvocationOperation call || !TryResolve(call, out var method) ||
                        !SymbolEqualityComparer.Default.Equals(method, reference.Method)) return false;
                }
                if (operation is IInvocationOperation invocation)
                {
                    bool immediate = TryResolve(invocation, out var target);
                    if (!immediate && invocation.TargetMethod.MethodKind == MethodKind.LocalFunction &&
                        !TryResolveDirectLocal(invocation, out target)) return false;
                    if ((immediate || invocation.TargetMethod.MethodKind == MethodKind.LocalFunction) &&
                        target.MethodKind == MethodKind.LocalFunction)
                    {
                        if (active.Contains(target)) return false;
                        if (!visited.Contains(target))
                        {
                            if (visited.Count + active.Count >= 32 ||
                                target.DeclaringSyntaxReferences is not [var site] ||
                                site.SyntaxTree != model.SyntaxTree ||
                                site.GetSyntax(token) is not LocalFunctionStatementSyntax
                                    { Parent: BlockSyntax { Parent: MethodDeclarationSyntax } } targetSyntax ||
                                GetOwnedBody(model, targetSyntax, token) is not { } targetBody)
                                return false;
                            active.Add(target);
                            if (!Visit(targetBody)) return false;
                            active.Remove(target);
                            visited.Add(target);
                        }
                    }
                }
                foreach (IOperation child in operation.ChildOperations)
                    pending.Push(child);
            }
            return true;
        }
        return Visit(body) && visited.Contains(local);
    }
}
