using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Scalar replacement of nonescaping, independently created one-field receivers.
/// Each local owns one storage slot. The helper RHS reads the pre-call value of that slot.</summary>
internal sealed class TransactionLocalReceivers
{
    internal Dictionary<ILocalSymbol, IFieldSymbol> Fields { get; } = new(SymbolEqualityComparer.Default);
    internal Dictionary<IMethodSymbol, IOperation> Updates { get; } = new(SymbolEqualityComparer.Default);

    internal bool IsField(IFieldReferenceOperation field) =>
        field.Instance is ILocalReferenceOperation local && Fields.TryGetValue(local.Local, out var owned) &&
        SymbolEqualityComparer.Default.Equals(field.Field, owned);

    internal bool IsUpdate(IInvocationOperation call) => call.Instance is ILocalReferenceOperation receiver &&
        Fields.ContainsKey(receiver.Local) && Updates.ContainsKey(call.TargetMethod) &&
        call.Arguments.Length == call.TargetMethod.Parameters.Length &&
        call.Arguments.All(a => a.ArgumentKind == ArgumentKind.Explicit && a.Parameter is { RefKind: RefKind.None });

    internal static TransactionLocalReceivers Collect(Compilation compilation, IOperation body, CancellationToken token)
    {
        var result = new TransactionLocalReceivers();
        static InvalidDataException Invalid() => new("RAM receivers require independent local allocations, one byte field and nonescaping scalar updates.");
        foreach (var declaration in body.DescendantsAndSelf().OfType<IVariableDeclaratorOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (declaration.Symbol.Type.TypeKind != TypeKind.Class) continue;
            if (declaration.Symbol is not { RefKind: RefKind.None, Type: INamedTypeSymbol
                    { IsSealed: true, IsRecord: false, IsGenericType: false, BaseType.SpecialType: SpecialType.System_Object } type } ||
                declaration.Initializer?.Value is not IObjectCreationOperation
                    { Constructor.IsImplicitlyDeclared: true, Arguments.Length: 0, Initializer: null } creation ||
                !SymbolEqualityComparer.Default.Equals(type, creation.Type) ||
                type.DeclaringSyntaxReferences is not [var site] || site.SyntaxTree != body.Syntax.SyntaxTree ||
                type.GetAttributes().Length != 0 || type.StaticConstructors.Length != 0 ||
                type.GetMembers().Any(m => m is not (IFieldSymbol or IMethodSymbol
                    { MethodKind: MethodKind.Ordinary or MethodKind.Constructor })) ||
                type.GetMembers().OfType<IFieldSymbol>().ToArray() is not
                    [{ IsStatic: false, IsReadOnly: false, IsVolatile: false, Type.SpecialType: SpecialType.System_Byte } field] ||
                field.GetAttributes().Length != 0 || field.DeclaringSyntaxReferences is not [var fieldSite] ||
                fieldSite.GetSyntax(token) is not VariableDeclaratorSyntax { Initializer: null } ||
                result.Fields.Count >= 16) throw Invalid();
            result.Fields.Add(declaration.Symbol, field);
        }
        if (result.Fields.Count == 0) return result;

        foreach (var local in body.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (!result.Fields.TryGetValue(local.Local, out var field)) continue;
            if (local.Parent is IFieldReferenceOperation read && result.IsField(read)) continue;
            if (local.Parent is not IInvocationOperation call || call.Instance != local ||
                call.Parent is not IExpressionStatementOperation) throw Invalid();
            var method = call.TargetMethod;
            if (result.Updates.ContainsKey(method)) continue;
            if (method is not { MethodKind: MethodKind.Ordinary, IsVirtual: false, IsStatic: false,
                    IsOverride: false, IsGenericMethod: false, IsAsync: false, ReturnsVoid: true } ||
                !SymbolEqualityComparer.Default.Equals(method.ContainingType, field.ContainingType) ||
                method.GetAttributes().Length != 0 || method.Parameters.Any(p => p.RefKind != RefKind.None ||
                    p.IsOptional || p.IsParams || RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                method.DeclaringSyntaxReferences is not [var site] || site.SyntaxTree != body.Syntax.SyntaxTree ||
                compilation.GetSemanticModel(site.SyntaxTree).GetOperation(site.GetSyntax(token), token)
                    is not IMethodBodyOperation { BlockBody.Operations: [IExpressionStatementOperation
                        { Operation: ISimpleAssignmentOperation { IsRef: false, Target: IFieldReferenceOperation
                            { Instance: IInstanceReferenceOperation } target } write }] } ||
                !SymbolEqualityComparer.Default.Equals(target.Field, field) ||
                write.Value.DescendantsAndSelf().Any(op => op is IInvocationOperation or IPropertyReferenceOperation ||
                    op is IFieldReferenceOperation access && (access.Instance is not IInstanceReferenceOperation ||
                        !SymbolEqualityComparer.Default.Equals(access.Field, field)))) throw Invalid();
            result.Updates.Add(method, write.Value);
        }
        return result;
    }
}
