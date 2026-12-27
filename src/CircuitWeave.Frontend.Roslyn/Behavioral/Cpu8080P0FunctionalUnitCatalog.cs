namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Target-pinned functional units for the bounded 8080 CPU slice.</summary>
public static class Cpu8080P0FunctionalUnitCatalog
{
    public static BehavioralScheduleFunctionalUnitCatalog Dedicated { get; } =
        Create("dedicated");

    public static BehavioralScheduleFunctionalUnitCatalog Shared { get; } =
        Create("shared");

    private static BehavioralScheduleFunctionalUnitCatalog Create(string variant)
    {
        bool shared = variant == "shared";
        string arithmetic = shared ? "fu8080.shared.address_pc_increment_u16" : "fu8080.dedicated.address_pc_increment_u16";
        string shift = shared ? "fu8080.shared.shift" : "fu8080.dedicated.shift";
        string logic = shared ? "fu8080.shared.logic" : "fu8080.dedicated.logic";
        string conversion = shared ? "fu8080.shared.width_conversion" : "fu8080.dedicated.width_conversion";

        return new("cw.cpu8080.p0.fu/v1", variant, [
            Unit(arithmetic, "address-arithmetic+pc-increment", [],
                [Sig("Add", "ushort", "ushort", "ushort")]),
            Unit(shift, "shift", [], [
                Sig("ShiftLeft", "int", "int", "int"),
                Sig("ShiftRight", "int", "int", "int"),
                Sig("ShiftLeft", "uint", "uint", "int"),
                Sig("ShiftRight", "uint", "uint", "int"),
                Sig("ShiftLeft", "ulong", "ulong", "int"),
                Sig("ShiftRight", "ulong", "ulong", "int")]),
            Unit(logic, "or", [], [
                Sig("BitwiseOr", "int", "int", "int"),
                Sig("BitwiseOr", "ushort", "ushort", "ushort"),
                Sig("BitwiseOr", "uint", "uint", "uint"),
                Sig("BitwiseOr", "ulong", "ulong", "ulong")]),
            Unit(conversion, "width-conversion", [], [
                Sig("Convert.ZeroExtend", "int", "byte"),
                Sig("Convert.ZeroExtend", "ushort", "byte"),
                Sig("Convert.ZeroExtend", "uint", "ushort"),
                Sig("Convert.ZeroExtend", "ulong", "uint"),
                Sig("Convert.Truncate", "ushort", "uint"),
                Sig("Convert.Truncate", "uint", "ulong")])
        ]);
    }

    private static BehavioralScheduleFunctionalUnitSpec Unit(string id, string family,
        IReadOnlyList<string> prefixes, IReadOnlyList<string> signatures) =>
        new(id, family, prefixes, signatures, ResultLatencyCycles: 1,
            OccupancyCycles: 1, IssueIntervalCycles: 1, Capacity: 1);

    private static string Sig(string operation, string result, params string[] operands) =>
        operation + ":" + result + "(" + string.Join(",", operands) + ")";
}
