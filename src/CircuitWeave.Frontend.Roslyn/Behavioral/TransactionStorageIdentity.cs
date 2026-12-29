using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Resolves a byte-array reference to its admitted backing formal.
/// Bindings are invocation-local. A view never creates a new memory version chain.</summary>
internal static class TransactionStorageIdentity
{
    internal enum Relation { MustAlias, MayAlias, Disjoint }

    // Distinct managed array formals can refer to the same array. Only an
    // identical canonical backing is a proof of aliasing here.
    internal static Relation Compare(IParameterSymbol left, IParameterSymbol right,
        IReadOnlySet<IParameterSymbol>? declaredDisjoint = null) =>
        SymbolEqualityComparer.Default.Equals(left, right) ? Relation.MustAlias :
        declaredDisjoint?.Contains(left) == true && declaredDisjoint.Contains(right)
            ? Relation.Disjoint : Relation.MayAlias;

    // A captured boolean chooses one of two immutable backing references.
    // The selector is a by-value input, never an expression to re-evaluate.
    internal sealed record Choice(IParameterSymbol Selector, IParameterSymbol Yes, IParameterSymbol No);

    // Follow a captured branch across call boundaries by symbol, never by
    // syntax or formal name. A copied view still denotes the same alternatives.
    internal static T? Lookup<T>(IOperation operation, IReadOnlyDictionary<ISymbol, T> bindings)
        where T : class => StripIdentity(operation) switch
    {
        ILocalReferenceOperation local => bindings.GetValueOrDefault(local.Local),
        IParameterReferenceOperation formal => bindings.GetValueOrDefault(formal.Parameter),
        _ => null
    };

    internal static Choice? ResolveChoice(IOperation operation, Func<IOperation, IParameterSymbol?> resolve)
    {
        if (StripIdentity(operation) is not IConditionalOperation { IsRef: false,
            Condition: var guard, WhenTrue: { } left, WhenFalse: { } right }) return null;
        if (guard is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, IsLifted: false,
            OperatorMethod: null, Operand: var operand })
        {
            guard = operand;
            (left, right) = (right, left);
        }
        if (guard is not IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                Type.SpecialType: SpecialType.System_Boolean } selector } ||
            resolve(left) is not { } yes || resolve(right) is not { } no) return null;
        return new(selector, yes, no);
    }

    // An identity conversion evaluates exactly its operand and cannot change
    // the backing object. Never peel a runtime cast or a user-defined operator.
    internal static IOperation? StripIdentity(IOperation? operation)
    {
        while (operation is IConversionOperation { OperatorMethod: null, Conversion.IsLifted: false,
            Conversion: { IsIdentity: true, IsUserDefined: false } } conversion &&
            SymbolEqualityComparer.Default.Equals(conversion.Type, conversion.Operand.Type))
            operation = conversion.Operand;
        return operation;
    }

    internal static IParameterSymbol? ResolveByteArray(IOperation? operation,
        IReadOnlyDictionary<ILocalSymbol, IParameterSymbol> locals,
        IReadOnlyDictionary<IParameterSymbol, IParameterSymbol>? arguments,
        IMethodSymbol? root = null)
    {
        operation = StripIdentity(operation);
        if (operation?.Type is not IArrayTypeSymbol
            { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte })
            return null;
        return operation switch
        {
            ILocalReferenceOperation local => locals.GetValueOrDefault(local.Local),
            IParameterReferenceOperation parameter when arguments is not null && arguments.TryGetValue(parameter.Parameter, out IParameterSymbol? backing)
                => backing,
            IParameterReferenceOperation parameter when root is not null && parameter.Parameter.RefKind == RefKind.None &&
                SymbolEqualityComparer.Default.Equals(parameter.Parameter.ContainingSymbol, root)
                => parameter.Parameter,
            _ => null
        };
    }
}
