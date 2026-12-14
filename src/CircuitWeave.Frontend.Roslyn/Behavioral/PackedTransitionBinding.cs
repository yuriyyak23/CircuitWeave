using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn;

// Intern typed expressions from both sources in the same table. A later assignment can
// consume an earlier version, while the pure equations see only the pre-edge values.
internal sealed class PackedTransitionBinding
{
    private readonly Dictionary<Node, int> nodes = [];
    private readonly Dictionary<string, int> outputs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BehavioralScalarType> inputs = new(StringComparer.Ordinal);
    private sealed record Node(BehavioralOpcode Opcode, BehavioralScalarType Type, string? Input,
        System.Numerics.BigInteger? Bits, BehavioralConversionKind? Conversion, int A, int B, int C);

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
                    Operand(0), Operand(1), Operand(2)));
            if (!values.TryAdd(op.Result, id)) return false;
        }
        return true;
    }

    internal bool Initialize(PackedStateProjectionResultV1 projection, PackedStateSelectionV1 selection,
        IEnumerable<string> destinations)
    {
        if (!projection.Accepted || projection.Method is not { IsStatic: true, ReturnsVoid: true } method ||
            projection.StateSsa is not { Joins.Length: 0 } ssa || selection.StateRefKind != RefKind.Ref ||
            method.DeclaringSyntaxReferences.Single().GetSyntax() is not MethodDeclarationSyntax
                { Body: { } body } || body.Statements.Any(s => s is not ExpressionStatementSyntax
                { Expression: AssignmentExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax }))
            return false;
        var states = destinations.ToHashSet(StringComparer.Ordinal);
        if (!states.SetEquals(selection.Fields.Select(f => f.FieldName)) ||
            !states.SetEquals(ssa.ExitVersions.Keys.Select(f => f.Name))) return false;
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var field in ssa.ExitVersions.Keys)
        {
            if (RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } type ||
                !inputs.TryAdd(field.Name, type)) return false;
            values.Add($"packed.state.{field.Name}.0",
                Intern(new(BehavioralOpcode.Argument, type, field.Name, null, null, 0, 0, 0)));
        }
        var names = method.Parameters.Select(p => p.Name).ToArray();
        names[selection.StateOrdinal] = "";
        foreach (var p in method.Parameters.Where(p => p.Ordinal != selection.StateOrdinal))
            if (p.RefKind != RefKind.None || RoslynBehavioralScalarBuilder.ScalarType(p.Type) is not { } type ||
                !inputs.TryAdd(p.Name, type)) return false;
        var writes = ssa.Effects.Where(e => e.Kind == PackedStateAccessKindV1.Write).ToArray();
        if (writes.Length != body.Statements.Count || writes.Select(w => w.Block).Distinct().Count() != 1)
            return false;
        foreach (var write in writes)
        {
            if (write.WriteValue is null || write.AssignedResultId is null ||
                !Add(write.AssignedInstructions, values, names) ||
                !values.TryGetValue(write.AssignedResultId, out int id) ||
                !values.TryAdd(write.WriteValue.Id, id)) return false;
        }
        foreach (var (field, version) in ssa.ExitVersions)
        {
            if (!values.TryGetValue($"packed.state.{field.Name}.{version}", out int id)) return false;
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
