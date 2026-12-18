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

    internal static IParameterSymbol? ResolveByteArray(IOperation? operation,
        IReadOnlyDictionary<ILocalSymbol, IParameterSymbol> locals,
        IReadOnlyDictionary<IParameterSymbol, IParameterSymbol> arguments,
        IMethodSymbol? root = null)
    {
        if (operation?.Type is not IArrayTypeSymbol
            { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte })
            return null;
        return operation switch
        {
            ILocalReferenceOperation local => locals.GetValueOrDefault(local.Local),
            IParameterReferenceOperation parameter when arguments.TryGetValue(parameter.Parameter, out var backing)
                => backing,
            IParameterReferenceOperation parameter when root is not null &&
                SymbolEqualityComparer.Default.Equals(parameter.Parameter.ContainingSymbol, root)
                => parameter.Parameter,
            _ => null
        };
    }
}
