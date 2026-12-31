using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Proves the storage and receivers read by the normal Step guards.</summary>
internal static class StepControlStateBinding
{
    private static InvalidDataException Refuse() => new(
        "FG03-CONTROL-STORAGE: Step control guards require stable receivers and direct, typed storage.");

    private static bool IsThis(IOperation? instance, INamedTypeSymbol owner) =>
        instance is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } &&
        SymbolEqualityComparer.Default.Equals(instance.Type, owner);

    private static bool IsSourceAutoGetter(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences is [var declaration] &&
        declaration.GetSyntax() is PropertyDeclarationSyntax { ExpressionBody: null, AccessorList: { } accessors } &&
        accessors.Accessors.SingleOrDefault(accessor => accessor.IsKind(SyntaxKind.GetAccessorDeclaration)) is
            { Body: null, ExpressionBody: null } getter &&
        getter.SemicolonToken.IsKind(SyntaxKind.SemicolonToken) && !getter.SemicolonToken.IsMissing;

    private static ISymbol Storage(IOperation? operation, INamedTypeSymbol owner,
        SpecialType type, bool stableReference = false)
    {
        if (operation is IFieldReferenceOperation { Field: var field } fieldReference &&
            !field.IsStatic && !field.IsVolatile && field.RefKind == RefKind.None &&
            (!stableReference || field.IsReadOnly) &&
            SymbolEqualityComparer.Default.Equals(field.ContainingType, owner) &&
            IsThis(fieldReference.Instance, owner) && (type == SpecialType.None || field.Type.SpecialType == type))
            return field;
        if (operation is IPropertyReferenceOperation { Property: var property } propertyReference &&
            !property.IsStatic && !property.IsVirtual && !property.IsOverride && !property.IsAbstract &&
            property.GetMethod is not null && property.RefKind == RefKind.None &&
            IsSourceAutoGetter(property) &&
            (!stableReference || property.SetMethod is null) &&
            SymbolEqualityComparer.Default.Equals(property.ContainingType, owner) &&
            IsThis(propertyReference.Instance, owner) &&
            (type == SpecialType.None || property.Type.SpecialType == type) &&
            PackedStateLocation.PropertyStorage(property) is { IsStatic: false, IsVolatile: false, RefKind: RefKind.None } backing &&
            (!stableReference || backing.IsReadOnly))
            return property;
        throw Refuse();
    }

    private static ITypeSymbol StorageType(ISymbol symbol) => symbol switch
    {
        IFieldSymbol field => field.Type,
        IPropertySymbol property => property.Type,
        _ => throw Refuse()
    };

    internal static void Require(Compilation compilation, SemanticModel model, IMethodSymbol step,
        StatementSyntax interruptGuard, StatementSyntax haltGuard, CancellationToken token)
    {
        // The enclosing binder already requires the exact guard syntax and built-in &&.
        if (interruptGuard is not IfStatementSyntax
                { Condition: BinaryExpressionSyntax { Left: MemberAccessExpressionSyntax enabled,
                    Right: InvocationExpressionSyntax dequeue } } ||
            enabled.Expression is not IdentifierNameSyntax busName ||
            dequeue.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax queueName } ||
            haltGuard is not IfStatementSyntax halt)
            throw Refuse();

        var cpu = step.ContainingType;
        var bus = Storage(model.GetOperation(busName, token), cpu, SpecialType.None, stableReference: true);
        if (StorageType(bus) is not INamedTypeSymbol { TypeKind: TypeKind.Class } busType)
            throw Refuse();
        var enabledOperation = model.GetOperation(enabled, token) as IPropertyReferenceOperation;
        var enabledField = model.GetOperation(enabled, token) as IFieldReferenceOperation;
        IOperation? busReceiver = enabledOperation?.Instance ?? enabledField?.Instance;
        StorageOnReceiver(busReceiver, bus, cpu);
        // Validate the Boolean member's own auto accessor or field on the exact Bus type.
        ISymbol enabledMember = enabledOperation?.Property ?? (ISymbol?)enabledField?.Field ?? throw Refuse();
        RequireBooleanMember(enabledMember, busType);
        _ = Storage(model.GetOperation(halt.Condition, token), cpu, SpecialType.System_Boolean);

        if (model.GetOperation(queueName, token) is not IFieldReferenceOperation { Field: var queue } queueRef ||
            !queue.IsReadOnly || queue.IsStatic || queue.IsVolatile || queue.RefKind != RefKind.None ||
            !SymbolEqualityComparer.Default.Equals(queue.ContainingType, cpu) || !IsThis(queueRef.Instance, cpu) ||
            queue.Type is not INamedTypeSymbol { TypeArguments: [{ SpecialType: SpecialType.System_Byte }] } queueType ||
            compilation.GetTypeByMetadataName("System.Collections.Concurrent.ConcurrentQueue`1") is not { } frameworkQueue ||
            frameworkQueue.Locations.Any(location => location.IsInSource) ||
            !SymbolEqualityComparer.Default.Equals(queueType.OriginalDefinition, frameworkQueue) ||
            model.GetOperation(dequeue, token) is not IInvocationOperation { TargetMethod: var target,
                Arguments: [{ Parameter: { RefKind: RefKind.Out, Type.SpecialType: SpecialType.System_Byte } }],
                Instance: IFieldReferenceOperation queueInstance } ||
            !SymbolEqualityComparer.Default.Equals(queueInstance.Field, queue) ||
            target.Name != "TryDequeue" || target.IsStatic || target.IsVirtual ||
            target.ReturnType.SpecialType != SpecialType.System_Boolean ||
            !SymbolEqualityComparer.Default.Equals(target.ContainingType.OriginalDefinition, frameworkQueue))
            throw Refuse();
    }

    private static void StorageOnReceiver(IOperation? receiver, ISymbol expected, INamedTypeSymbol owner)
    {
        var actual = Storage(receiver, owner, SpecialType.None, stableReference: true);
        if (!SymbolEqualityComparer.Default.Equals(actual, expected)) throw Refuse();
    }

    private static void RequireBooleanMember(ISymbol member, INamedTypeSymbol owner)
    {
        if (!SymbolEqualityComparer.Default.Equals(member.ContainingType, owner)) throw Refuse();
        if (member is IFieldSymbol { IsStatic: false, IsVolatile: false, RefKind: RefKind.None,
                Type.SpecialType: SpecialType.System_Boolean }) return;
        if (member is IPropertySymbol { IsStatic: false, IsVirtual: false, IsOverride: false, IsAbstract: false,
                RefKind: RefKind.None, GetMethod: not null, Type.SpecialType: SpecialType.System_Boolean } property &&
            IsSourceAutoGetter(property) &&
            PackedStateLocation.PropertyStorage(property) is { IsStatic: false, IsVolatile: false, RefKind: RefKind.None }) return;
        throw Refuse();
    }

    internal static void RequireDelay(SemanticModel model, IMethodSymbol step, StatementSyntax interruptGuard,
        StatementSyntax statement, CancellationToken token)
    {
        // The syntax is pinned by StepSourceBinding. Both reads and the decrement
        // must denote the same writable instance field on this CPU.
        if (statement is not IfStatementSyntax conditional) throw Refuse();
        var names = conditional.Condition.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(name => name.Identifier.ValueText == "interruptEnableDelay").ToArray();
        if (names.Length != 2 || model.GetOperation(names[0], token) is not IFieldReferenceOperation first ||
            model.GetOperation(names[1], token) is not IFieldReferenceOperation second ||
            first.Field is not { IsStatic: false, IsVolatile: false, IsReadOnly: false,
                RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } ||
            !SymbolEqualityComparer.Default.Equals(first.Field, second.Field) ||
            !SymbolEqualityComparer.Default.Equals(first.Field.ContainingType, step.ContainingType) ||
            !IsThis(first.Instance, step.ContainingType) || !IsThis(second.Instance, step.ContainingType))
            throw Refuse();
        if (interruptGuard is not IfStatementSyntax
                { Condition: BinaryExpressionSyntax { Left: MemberAccessExpressionSyntax { Expression: var busName } } } ||
            conditional.Statement.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().ToArray() is not [var interrupt] ||
            model.GetOperation(interrupt, token) is not IInvocationOperation { TargetMethod: var target,
                Instance: var receiver, Arguments: [{ Value.ConstantValue: { HasValue: true, Value: true } }] } ||
            target.Name != "Interrupt" || target.IsStatic || target.IsVirtual || target.IsOverride ||
            target.Parameters is not [{ RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean }])
            throw Refuse();
        var bus = Storage(model.GetOperation(busName, token), step.ContainingType, SpecialType.None, stableReference: true);
        StorageOnReceiver(receiver, bus, step.ContainingType);
        if (!SymbolEqualityComparer.Default.Equals(target.ContainingType, StorageType(bus))) throw Refuse();
    }
}
