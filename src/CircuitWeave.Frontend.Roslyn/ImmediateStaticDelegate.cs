using Microsoft.CodeAnalysis;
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
            method is not { IsStatic: true, MethodKind: MethodKind.Ordinary, IsGenericMethod: false,
                IsAsync: false, IsExtern: false, IsVirtual: false, IsAbstract: false, IsOverride: false, ReturnsVoid: false, ReturnsByRef: false, ReturnsByRefReadonly: false,
                DeclaringSyntaxReferences.Length: 1 } ||
            invoke.ReturnsByRef || invoke.ReturnsByRefReadonly ||
            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null ||
            !SymbolEqualityComparer.Default.Equals(method.ReturnType, invoke.ReturnType) ||
            !SymbolEqualityComparer.Default.Equals(invocation.Type, invoke.ReturnType) ||
            method.Parameters.Length != invoke.Parameters.Length ||
            invocation.Arguments.Length != method.Parameters.Length)
            return false;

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
}
