using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>A same-compilation owned helper that mutates one caller's packed state value.</summary>
internal sealed record PackedStateCall(IMethodSymbol Method, int StateOrdinal, PackedStateSsaV1 Ssa)
{
    // A negative ordinal denotes the implicit instance receiver.
    public bool HasInstanceReceiver => StateOrdinal < 0;
    // Populated only after every object argument has resolved to the same caller storage.
    internal IReadOnlySet<int>? ReceiverOrdinals { get; init; }
    internal bool IsReceiver(int ordinal) => ordinal == StateOrdinal || ReceiverOrdinals?.Contains(ordinal) == true;
    public bool IsSetter => Method.MethodKind == MethodKind.PropertySet;
}
