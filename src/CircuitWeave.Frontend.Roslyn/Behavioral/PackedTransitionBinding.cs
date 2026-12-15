using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

// Intern typed expressions from both sources in the same table. A later assignment can
// consume an earlier version, while the pure equations see only the pre-edge values.
internal sealed class PackedTransitionBinding
{
    private readonly Dictionary<Node, int> nodes = [];
    private readonly Dictionary<string, int> outputs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BehavioralScalarType> inputs = new(StringComparer.Ordinal);
    private sealed record Node(BehavioralOpcode Opcode, BehavioralScalarType Type, string? Input,
        System.Numerics.BigInteger? Bits, BehavioralConversionKind? Conversion, int A, int B, int C,
        string? RomWords = null);

    private int Intern(Node node)
    {
        if (nodes.TryGetValue(node, out int id)) return id;
        nodes.Add(node, nodes.Count + 1);
        return nodes.Count;
    }

    private bool Add(IReadOnlyList<BehavioralInstruction> instructions,
        Dictionary<string, int> values, string[] parameters)
    {
        foreach (var op in instructions)
        {
            if (op.Operands.Count > 3 || op.Operands.Any(x => !values.ContainsKey(x))) return false;
            int Operand(int index) => op.Operands.Count > index ? values[op.Operands[index]] : 0;
            string? name = null;
            if (op.Opcode == BehavioralOpcode.Argument)
            {
                if (op.ArgumentOrdinal is not int ordinal || (uint)ordinal >= parameters.Length ||
                    !inputs.TryGetValue(name = parameters[ordinal], out var type) || type != op.Type) return false;
            }
            int id = op.Opcode == BehavioralOpcode.Copy && op.Operands.Count == 1
                ? Operand(0) : Intern(new(op.Opcode, op.Type, name, op.ConstantBits, op.ConversionKind,
                    Operand(0), Operand(1), Operand(2), op.RomWords.IsDefaultOrEmpty ? null :
                        string.Join(",", op.RomWords.Select(word =>
                            word.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
            if (!values.TryAdd(op.Result, id)) return false;
        }
        return true;
    }

    internal bool Initialize(PackedStateProjectionResultV1 projection, PackedStateSelectionV1 selection,
        IEnumerable<string> destinations)
    {
        if (!projection.Accepted || projection.Method is not { IsStatic: true, ReturnsVoid: true } method ||
            projection.StateSsa is not { } ssa || selection.StateRefKind != RefKind.Ref ||
            ssa.ExecutableInstructions.IsDefaultOrEmpty) return false;
        var states = destinations.ToHashSet(StringComparer.Ordinal);
        if (!states.SetEquals(selection.Fields.Select(f => f.FieldName)) ||
            !states.SetEquals(ssa.ExitValues.Keys.Select(f => f.Name))) return false;
        foreach (var field in ssa.InitialValues.Keys)
            if (RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } type ||
                !inputs.TryAdd(field.Name, type)) return false;
        var names = method.Parameters.Select(p => p.Name)
            .Concat(selection.Fields.Select(f => f.FieldName)).ToArray();
        names[selection.StateOrdinal] = "";
        foreach (var p in method.Parameters.Where(p => p.Ordinal != selection.StateOrdinal))
            if (p.RefKind != RefKind.None || RoslynBehavioralScalarBuilder.ScalarType(p.Type) is not { } type ||
                !inputs.TryAdd(p.Name, type)) return false;
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!Add(ssa.ExecutableInstructions, values, names)) return false;
        foreach (var (field, result) in ssa.ExitValues)
        {
            if (!values.TryGetValue(result, out int id)) return false;
            outputs.Add(field.Name, id);
        }
        return true;
    }

    internal bool Matches(BehavioralFunctionBoundary function, string[] names, string state)
    {
        if (function.Body.Blocks is not [var block] || block.ReturnValues is not [var result] ||
            names.Length != inputs.Count || names.Length != function.Parameters.Count ||
            names.Where((name, i) => !inputs.TryGetValue(name, out var type) ||
                type != function.Parameters[i].Type).Any()) return false;
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        return Add(block.Instructions, values, names) && values.TryGetValue(result, out int actual) &&
            outputs.TryGetValue(state, out int expected) && expected == actual;
    }
}
