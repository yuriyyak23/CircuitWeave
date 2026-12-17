using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Scalar replacement for exact nonescaping receivers. Formal images explicitly
/// attest non-null storage identity. Local allocations always have distinct identities.</summary>
internal sealed class TransactionLocalReceivers
{
    internal sealed record Slot(string Id, IFieldSymbol Field, ulong? Initial);
    internal List<Slot> Slots { get; } = [];
    internal Dictionary<ISymbol, Dictionary<string, int>> Locations { get; } = new(SymbolEqualityComparer.Default);
    internal Dictionary<IMethodSymbol, ImmutableArray<IOperation>> Updates { get; } = new(SymbolEqualityComparer.Default);
    internal Dictionary<IMethodSymbol, ImmutableArray<IOperation>> HelperBodies { get; } = new(SymbolEqualityComparer.Default);
    internal static ISymbol? Symbol(IOperation? op) => op switch
    {
        ILocalReferenceOperation local => local.Local,
        IParameterReferenceOperation formal => formal.Parameter,
        _ => null
    };
    internal int FieldIndex(IFieldReferenceOperation field) =>
        Symbol(field.Instance) is { } receiver && Locations.TryGetValue(receiver, out var fields) &&
        fields.TryGetValue(field.Field.Name, out int index) &&
        SymbolEqualityComparer.Default.Equals(Slots[index].Field, field.Field) ? index : -1;
    internal bool IsField(IFieldReferenceOperation field) => FieldIndex(field) >= 0;
    internal bool IsUpdate(IInvocationOperation call) => Symbol(call.Instance) is { } receiver &&
        Locations.ContainsKey(receiver) && (Updates.ContainsKey(call.TargetMethod) || HelperBodies.ContainsKey(call.TargetMethod)) &&
        call.Arguments.Length == call.TargetMethod.Parameters.Length &&
        call.Arguments.All(a => a.ArgumentKind == ArgumentKind.Explicit && a.Parameter?.RefKind == RefKind.None);

    internal static TransactionLocalReceivers Collect(Compilation compilation, IMethodSymbol root, IOperation body,
        ImmutableArray<RamReceiverImage> images, CancellationToken token)
    {
        var result = new TransactionLocalReceivers();
        static InvalidDataException Invalid() => new("RAM receivers require pinned, non-null, nonescaping objects with exact storage identities and bounded field updates.");
        var storage = new Dictionary<string, (ITypeSymbol Type, Dictionary<string, int> Fields)>(StringComparer.Ordinal);
        void Bind(ISymbol symbol, ITypeSymbol type, string id, RamReceiverImage? image)
        {
            if (type is not INamedTypeSymbol { IsSealed: true, IsRecord: false, IsGenericType: false,
                    BaseType.SpecialType: SpecialType.System_Object } owner ||
                owner.DeclaringSyntaxReferences is not [var site] || site.SyntaxTree != body.Syntax.SyntaxTree ||
                owner.GetAttributes().Length != 0 || owner.StaticConstructors.Length != 0 ||
                owner.GetMembers().Any(m => m is not (IFieldSymbol or IMethodSymbol
                    { MethodKind: MethodKind.Ordinary or MethodKind.Constructor }))) throw Invalid();
            var fields = owner.GetMembers().OfType<IFieldSymbol>().OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
            if (fields.Length is < 1 or > 16 || image is not null && image.Fields.Count != fields.Length) throw Invalid();
            bool alias = storage.TryGetValue(id, out var prior);
            if (alias && !SymbolEqualityComparer.Default.Equals(type, prior.Type)) throw Invalid();
            var indices = alias ? prior.Fields : new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                if (field is not { IsStatic: false, IsReadOnly: false, IsVolatile: false } ||
                    field.Type.SpecialType is not (SpecialType.System_Byte or SpecialType.System_Int32) ||
                    field.GetAttributes().Length != 0 || field.DeclaringSyntaxReferences is not [var fieldSite] ||
                    fieldSite.GetSyntax(token) is not VariableDeclaratorSyntax { Initializer: null }) throw Invalid();
                ulong? initial = null;
                if (image is not null)
                {
                    if (!image.Fields.TryGetValue(field.Name, out int value) ||
                        field.Type.SpecialType == SpecialType.System_Byte && (uint)value > 255) throw Invalid();
                    initial = unchecked((uint)value);
                }
                if (alias)
                {
                    if (result.Slots[indices[field.Name]].Initial != initial) throw Invalid();
                    continue;
                }
                if (result.Slots.Count >= 32) throw Invalid();
                indices.Add(field.Name, result.Slots.Count);
                result.Slots.Add(new(id + "." + field.Name, field, initial));
            }
            if (!alias) storage.Add(id, (type, indices));
            result.Locations.Add(symbol, indices);
        }
        if (!images.IsDefault)
        foreach (var image in images)
        {
            if (image is null || (uint)image.ParameterOrdinal >= root.Parameters.Length ||
                image.StorageId is not { Length: > 0 and <= 64 } || image.Fields is null ||
                image.StorageId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) throw Invalid();
            var p = root.Parameters[image.ParameterOrdinal];
            Bind(p, p.Type, "object:" + image.StorageId, image);
        }
        foreach (var declaration in body.DescendantsAndSelf().OfType<IVariableDeclaratorOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (declaration.Symbol.Type.TypeKind != TypeKind.Class) continue;
            if (declaration.Symbol.RefKind != RefKind.None) throw Invalid();
            if (Symbol(declaration.Initializer?.Value) is { } source && result.Locations.TryGetValue(source, out var existing))
                result.Locations.Add(declaration.Symbol, existing);
            else if (declaration.Initializer?.Value is IObjectCreationOperation
                { Constructor.IsImplicitlyDeclared: true, Arguments.Length: 0, Initializer: null } creation &&
                SymbolEqualityComparer.Default.Equals(declaration.Symbol.Type, creation.Type))
                Bind(declaration.Symbol, declaration.Symbol.Type, $"local:{declaration.Syntax.SpanStart}", null);
            else throw Invalid();
        }
        if (result.Locations.Count == 0) return result;
        // A receiver may be hidden below conversions, conditionals, or argument wrappers.
        // Inspect every reference to a bound identity and admit only the uses modeled below.
        foreach (var op in body.DescendantsAndSelf())
        {
            token.ThrowIfCancellationRequested();
            if (Symbol(op) is not { } symbol || !result.Locations.ContainsKey(symbol)) continue;
            if (op.Parent is IVariableInitializerOperation { Parent: IVariableDeclaratorOperation alias } &&
                result.Locations.ContainsKey(alias.Symbol)) continue;
            if (op.Parent is IFieldReferenceOperation read && result.IsField(read)) continue;
            if (op.Parent is IArgumentOperation argument &&
                (argument.Parent is not IInvocationOperation invocation || invocation.Instance is null ||
                 !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, op.Type) ||
                 invocation.TargetMethod.MethodKind != MethodKind.Ordinary ||
                 invocation.TargetMethod.IsVirtual || invocation.TargetMethod.IsStatic ||
                 invocation.TargetMethod.IsAsync || !invocation.TargetMethod.ReturnsVoid ||
                 invocation.TargetMethod.Parameters.Any(p => p.RefKind != RefKind.None ||
                     RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                 invocation.Arguments.Any(a => a.ArgumentKind != ArgumentKind.Explicit ||
                     a.Parameter?.RefKind != RefKind.None))) throw Invalid();
            if (op.Parent is IConversionOperation conversion && conversion.Conversion.IsIdentity &&
                conversion.Parent is IVariableInitializerOperation) continue;
            if (op.Parent is not IInvocationOperation call || call.Instance != op ||
                call.Parent is not IExpressionStatementOperation) throw Invalid();
            var method = call.TargetMethod;
            if (result.Updates.ContainsKey(method)) continue;
            if (method is not { MethodKind: MethodKind.Ordinary, IsVirtual: false, IsStatic: false,
                    IsOverride: false, IsGenericMethod: false, IsAsync: false, ReturnsVoid: true } ||
                !SymbolEqualityComparer.Default.Equals(method.ContainingType, op.Type) ||
                method.GetAttributes().Length != 0 || method.Parameters.Any(p => p.RefKind != RefKind.None ||
                    p.IsOptional || p.IsParams || RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                method.DeclaringSyntaxReferences is not [var site] || site.SyntaxTree != body.Syntax.SyntaxTree ||
                compilation.GetSemanticModel(site.SyntaxTree).GetOperation(site.GetSyntax(token), token)
                    is not IMethodBodyOperation { BlockBody: { } block }) throw Invalid();
            var updates = ImmutableArray.CreateBuilder<IOperation>();
            void CollectStatements(IBlockOperation statements)
            {
                foreach (var statement in statements.Operations)
                {
                    if (statement is IBlockOperation group) { CollectStatements(group); continue; }
                    if (statement is not IExpressionStatementOperation { Operation: var update } ||
                        updates.Count >= 32 || update.DescendantsAndSelf().Any(x =>
                        x is IPropertyReferenceOperation ||
                            x is IInvocationOperation nested && (nested.Instance is null || nested.TargetMethod.IsVirtual ||
                                nested.TargetMethod.IsStatic || nested.TargetMethod.IsAsync || !nested.TargetMethod.ReturnsVoid ||
                                !SymbolEqualityComparer.Default.Equals(nested.TargetMethod.ContainingType, method.ContainingType) ||
                                nested.TargetMethod.Parameters.Any(p => p.RefKind != RefKind.None ||
                                    RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null) ||
                                nested.Arguments.Any(a => a.ArgumentKind != ArgumentKind.Explicit || a.Parameter?.RefKind != RefKind.None)) ||
                            x is IFieldReferenceOperation field && (field.Instance is not IInstanceReferenceOperation ||
                                !SymbolEqualityComparer.Default.Equals(field.Field.ContainingType, method.ContainingType))))
                        throw Invalid();
                    updates.Add(update);
                }
            }
            CollectStatements(block);
            if (updates.Count == 0) throw Invalid();
            if (updates.Any(u => u.DescendantsAndSelf().OfType<IInvocationOperation>().Any()))
                result.HelperBodies.Add(method, updates.ToImmutable());
            else result.Updates.Add(method, updates.ToImmutable());
        }
        return result;
    }
}
