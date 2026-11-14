using System.Collections.ObjectModel;
using CircuitWeave.Contracts;

namespace CircuitWeave.Components;

/// <summary>Compile-time width markers, never CLR storage layouts. This bounded DSL is unsigned only.</summary>
public interface IHwBits { static abstract int Width { get; } }
public readonly struct U1 : IHwBits { public static int Width => 1; }
public readonly struct U2 : IHwBits { public static int Width => 2; }
public readonly struct U8 : IHwBits { public static int Width => 8; }
public readonly struct U16 : IHwBits { public static int Width => 16; }
public readonly struct U32 : IHwBits { public static int Width => 32; }
public readonly struct U64 : IHwBits { public static int Width => 64; }
public readonly struct U128 : IHwBits { public static int Width => 128; }

// Public constructors preserve the original DTO shape, but do NOT grant ownership.
// Only builder-minted, identity-registered tokens can be consumed by the DSL.
public sealed record HwExpr<TBits>(string NodeId) where TBits : IHwBits
{
    internal HwModuleBuilder? Owner { get; init; }
}
public sealed record HwPort<TBits>(string Name, HwPortDirection Direction, string NodeId) where TBits : IHwBits
{
    internal HwModuleBuilder? Owner { get; init; }
}
public sealed record HwReg<TBits>(string Name, string NodeId, string ClockDomain) where TBits : IHwBits;
public sealed record HwMemory<TBits>(string Name, string NodeId, int Depth) where TBits : IHwBits;
public sealed record HwChannel<TPayload>(string Name, string ValidSignal, string ReadySignal);
public sealed record HwClock(string Name, HwClockEdge Edge);
public sealed record HwReset(string Name, HwResetPolarity Polarity, HwResetKind Kind);
public sealed record HwInstance(string Name, string ModuleType,
    IReadOnlyDictionary<string, string> PortConnections)
{
    internal HwModuleBuilder? Owner { get; init; }
    internal object? Identity { get; init; }
}
