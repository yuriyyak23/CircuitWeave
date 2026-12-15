using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>A same-compilation owned helper that mutates one caller's packed state value.</summary>
internal sealed record PackedStateCall(IMethodSymbol Method, int StateOrdinal, PackedStateSsaV1 Ssa)
{
    // A negative ordinal denotes the implicit instance receiver.
    public bool HasInstanceReceiver => StateOrdinal < 0;
    public bool IsSetter => Method.MethodKind == MethodKind.PropertySet;
}
