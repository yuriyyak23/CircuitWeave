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
            Sig("ShiftLeft", "long", "long", "int"), Sig("ShiftRight", "long", "long", "int"),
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
            Sig("Convert.Truncate", "uint", "ulong")]),
        Unit(prefix + ".wide_conversion", "wide-conversion", [
            Sig("Convert.SignExtend", "long", "int"), Sig("Convert.SignExtend", "ulong", "int"),
            Sig("Convert.ZeroExtend", "long", "uint"), Sig("Convert.ZeroExtend", "ulong", "uint"),
            Sig("Convert.Truncate", "int", "long"), Sig("Convert.Truncate", "int", "ulong"),
            Sig("Convert.Truncate", "uint", "long"),
            Sig("Convert.Reinterpret", "uint", "int"), Sig("Convert.Reinterpret", "int", "uint"),
            Sig("Convert.Reinterpret", "ulong", "long"), Sig("Convert.Reinterpret", "long", "ulong")]),
        Unit(prefix + ".logical_not", "logical-not", [Sig("LogicalNot", "bool", "bool")]),
        .. new[] { "int", "long" }.Select(type => Unit(prefix + ".negate_" + type, "negate",
            [Sig("Negate", type, type)])),
        .. new[] { "int", "uint", "long", "ulong" }.Select(type =>
            Unit(prefix + ".ones_complement_" + type, "ones-complement", [Sig("OnesComplement", type, type)])),
        .. ComparisonUnits(prefix),
        .. new[] { "byte", "ushort" }.Select(type => Unit(prefix + ".select_" + type, "select",
            [Sig("Select", type, "bool", type, type)]))
    ];

    internal static ImmutableArray<string> ComparisonTypes { get; } = ["bool", "int", "uint", "long", "ulong"];

    private static readonly (string Opcode, string Resource)[] Comparisons =
    [
        ("Equal", "equal"), ("NotEqual", "not_equal"),
        ("LessThan", "less_than"), ("GreaterThan", "greater_than"),
        ("LessThanOrEqual", "less_than_or_equal"), ("GreaterThanOrEqual", "greater_than_or_equal")
    ];

    private static IEnumerable<(string Signature, string Resource)> ComparisonsFor(string type) =>
        Comparisons.Where(pair => type != "bool" || pair.Opcode is "Equal" or "NotEqual")
            .Select(pair => (Sig(pair.Opcode, "bool", type, type), pair.Resource));

    internal static IEnumerable<string> ComparisonSignatures(string type) =>
        ComparisonsFor(type).Select(pair => pair.Signature);

    // Alternative target rows. Only an explicit pin replaces the two
    // individual templates, so a signature always has a single owner.
    internal static ImmutableArray<BehavioralScheduleFunctionalUnitSpec> SharedOrderPools()
    {
        var pools = ImmutableArray.CreateBuilder<BehavioralScheduleFunctionalUnitSpec>();
        foreach (string type in ComparisonTypes)
        {
            if (type == "bool") continue;
            pools.Add(Unit("fu8080.shared.order_" + type, "order",
                [Sig("LessThan", "bool", type, type), Sig("GreaterThan", "bool", type, type)]));
            pools.Add(Unit("fu8080.shared.order_inverted_" + type, "order-inverted",
                [Sig("LessThanOrEqual", "bool", type, type), Sig("GreaterThanOrEqual", "bool", type, type)]));
        }
        return pools.ToImmutable();
    }

    private static IEnumerable<BehavioralScheduleFunctionalUnitSpec> ComparisonUnits(string prefix)
    {
        // Separate timing rows: a one-bit result mux cannot stand in for
        // a data mux, and signed and unsigned comparisons need distinct pins.
        foreach (string type in ComparisonTypes)
        {
            yield return Unit(prefix + ".select_" + type, "select",
                [Sig("Select", type, "bool", type, type)]);
            foreach (var (signature, resource) in ComparisonsFor(type))
                yield return Unit(prefix + "." + resource + "_" + type, resource.Replace('_', '-'),
                    [signature]);
        }
    }

    private static BehavioralScheduleFunctionalUnitSpec Unit(string id, string family,
        IReadOnlyList<string> signatures) =>
        new(id, family, [], signatures, null, null, null, null);

    private static string Sig(string operation, string result, params string[] operands) =>
        BehavioralScheduleOperationSignature.Create(operation, result, operands);
}
