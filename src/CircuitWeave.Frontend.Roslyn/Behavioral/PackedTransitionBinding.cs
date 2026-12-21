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
        foreach (BehavioralInstruction op in instructions)
        {
            if (op.Operands.Count > 3 || op.Operands.Any(x => !values.ContainsKey(x))) return false;
            int Operand(int index) => op.Operands.Count > index ? values[op.Operands[index]] : 0;
            string? name = null;
            if (op.Opcode == BehavioralOpcode.Argument)
            {
                if (op.ArgumentOrdinal is not int ordinal || (uint)ordinal >= parameters.Length ||
                    !inputs.TryGetValue(name = parameters[ordinal], out BehavioralScalarType? type) || type != op.Type) return false;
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
            projection.StateSsa is not { } ssa || (uint)selection.StateOrdinal >= method.Parameters.Length ||
            !(selection.StateRefKind == RefKind.Ref && method.Parameters[selection.StateOrdinal].Type.TypeKind == TypeKind.Struct ||
              selection.StateRefKind == RefKind.None && method.Parameters[selection.StateOrdinal].Type.TypeKind == TypeKind.Class) ||
            ssa.ExecutableInstructions.IsDefaultOrEmpty) return false;
        HashSet<string> states = destinations.ToHashSet(StringComparer.Ordinal);
        if (!states.SetEquals(selection.Fields.Select(f => f.FieldName)) ||
            projection.FieldBindings.Count != selection.Fields.Count ||
            !ssa.ExitValues.Keys.ToHashSet()
                .SetEquals(projection.FieldBindings.Select(f => f.Location))) return false;
        for (int i = 0; i < projection.FieldBindings.Count; i++)
        {
            IFieldSymbol field = projection.FieldBindings[i].Field;
            if (RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } type ||
                !inputs.TryAdd(selection.Fields[i].FieldName, type)) return false;
        }
        string[] names = method.Parameters.Select(p => p.Name)
            .Concat(selection.Fields.Select(f => f.FieldName)).ToArray();
        names[selection.StateOrdinal] = "";
        foreach (IParameterSymbol? p in method.Parameters.Where(p => p.Ordinal != selection.StateOrdinal))
            if (p.RefKind != RefKind.None || RoslynBehavioralScalarBuilder.ScalarType(p.Type) is not { } type ||
                !inputs.TryAdd(p.Name, type)) return false;
        Dictionary<string, int> values = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!Add(ssa.ExecutableInstructions, values, names)) return false;
        foreach ((PackedStateFieldBindingV1? field, string? result) in ssa.ExitValues)
        {
            if (!values.TryGetValue(result, out int id)) return false;
            int index = projection.FieldBindings.ToList().FindIndex(binding =>
                binding.Location == field);
            if (index < 0) return false;
            outputs.Add(selection.Fields[index].FieldName, id);
        }
        return true;
    }

    internal bool Matches(BehavioralFunctionBoundary function, string[] names, string state)
    {
        if (function.Body.Blocks is not [var block] || block.ReturnValues is not [var result] ||
            names.Length != inputs.Count || names.Length != function.Parameters.Count ||
            names.Where((name, i) => !inputs.TryGetValue(name, out BehavioralScalarType? type) ||
                type != function.Parameters[i].Type).Any()) return false;
        Dictionary<string, int> values = new Dictionary<string, int>(StringComparer.Ordinal);
        return Add(block.Instructions, values, names) && values.TryGetValue(result, out int actual) &&
            outputs.TryGetValue(state, out int expected) && expected == actual;
    }
}
