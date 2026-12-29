using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn;

internal static class Cpu8080P0ResourceCatalog
{
    internal static ImmutableArray<BehavioralScheduleFunctionalUnitSpec> Create(string prefix) => [
        Unit(prefix + ".address_pc_increment_u16", "address-arithmetic+pc-increment",
            [Sig("Add", "ushort", "ushort", "ushort")]),
        Unit(prefix + ".shift", "shift", [
            Sig("ShiftLeft", "int", "int", "int"), Sig("ShiftRight", "int", "int", "int"),
            Sig("ShiftLeft", "uint", "uint", "int"), Sig("ShiftRight", "uint", "uint", "int"),
            Sig("ShiftLeft", "ulong", "ulong", "int"), Sig("ShiftRight", "ulong", "ulong", "int")]),
        Unit(prefix + ".logic_and", "and", [
            Sig("BitwiseAnd", "uint", "uint", "uint"), Sig("BitwiseAnd", "ulong", "ulong", "ulong")]),
        Unit(prefix + ".logic_or", "or", [
            Sig("BitwiseOr", "int", "int", "int"), Sig("BitwiseOr", "ushort", "ushort", "ushort"),
            Sig("BitwiseOr", "uint", "uint", "uint"), Sig("BitwiseOr", "ulong", "ulong", "ulong")]),
        Unit(prefix + ".width_conversion", "width-conversion", [
            Sig("Convert.ZeroExtend", "int", "byte"), Sig("Convert.ZeroExtend", "int", "ushort"),
            Sig("Convert.ZeroExtend", "ushort", "byte"),
            Sig("Convert.ZeroExtend", "uint", "ushort"), Sig("Convert.ZeroExtend", "ulong", "uint"),
            Sig("Convert.Truncate", "ushort", "int"), Sig("Convert.Truncate", "ushort", "uint"),
            Sig("Convert.Truncate", "uint", "ulong")])
    ];

    private static BehavioralScheduleFunctionalUnitSpec Unit(string id, string family,
        IReadOnlyList<string> signatures) =>
        new(id, family, [], signatures, null, null, null, null);

    private static string Sig(string operation, string result, params string[] operands) =>
        BehavioralScheduleOperationSignature.Create(operation, result, operands);
}
