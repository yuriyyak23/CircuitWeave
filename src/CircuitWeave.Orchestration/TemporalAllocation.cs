using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

internal static class TemporalAllocation
{
    private static readonly HashSet<string> SupportedOpcodes = new(StringComparer.Ordinal)
        { "add", "sub", "mul", "and", "or", "xor" };

    internal static bool Supports(string? opcode) => opcode is not null && SupportedOpcodes.Contains(opcode);

    internal static ImmutableArray<HwOperationNode> Bind(HwModule module, string opcode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(module);
        token.ThrowIfCancellationRequested();
        if (module.Instances.Count != 0 || module.Contract?.Kind != HwModuleKind.Clocked ||
            !Supports(opcode))
            throw new InvalidDataException("Temporal allocation requires a standalone clocked module and a supported binary opcode.");

        var selected = module.Nodes.OfType<HwOperationNode>()
            .Where(node => string.Equals(node.Opcode, opcode, StringComparison.Ordinal))
            .OrderBy(node => node.Id, StringComparer.Ordinal).ToArray();
        if (selected.Length is < 2 or > 16)
            throw new InvalidDataException("Temporal allocation requires between 2 and 16 operations for one opcode.");
        if (selected.Any(node => node.Operands.Count != 2 || node.Overflow != HwOverflowMode.Wrap ||
                node.Faults != HwFaultSemantics.None || node.ResultType is null))
            throw new InvalidDataException("Temporal allocation supports only binary, wrapping, no-fault operations.");
        var commonType = selected[0].ResultType;
        if (selected.Any(node => node.ResultType != commonType))
            throw new InvalidDataException("Temporal allocation operations must have an identical result type.");

        var nodes = module.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var ports = module.Ports.ToDictionary(port => port.Name, StringComparer.Ordinal);
        var drivers = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var node in module.Nodes)
        {
            token.ThrowIfCancellationRequested();
            drivers[node.Id] = node switch
            {
                HwOperationNode op => op.Operands.ToArray(),
                HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
                HwRomReadNode rom => [rom.Address],
                HwRegisterNode => [],
                HwConstantNode or HwWireNode or HwMemoryNode or HwRam1R1WNode or HwChannelNode or
                    HwAssertionNode => [],
                HwOutputDriveNode output => [output.Value],
                _ => throw new InvalidDataException("Temporal allocation encountered an unsupported node.")
            };
        }

        foreach (var operation in selected)
        {
            token.ThrowIfCancellationRequested();
            if (operation.Operands.Any(operand => SignalType(operand) != commonType))
                throw new InvalidDataException("Temporal allocation operands must match the exact common operation type.");
        }

        // Resolve every operation's transitive combinational dependencies. Register outputs
        // are roots, while register next-state cones remain separate from their Q outputs.
        var dependencies = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var operation in selected)
        {
            token.ThrowIfCancellationRequested();
            var ancestors = new HashSet<string>(StringComparer.Ordinal);
            var active = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            void Visit(string signal)
            {
                token.ThrowIfCancellationRequested();
                if (!nodes.TryGetValue(signal, out var node) || node is HwRegisterNode) return;
                if (visited.Contains(signal)) return;
                if (!active.Add(signal)) throw new InvalidDataException("Temporal allocation found a combinational dependency cycle.");
                if (node is HwOperationNode ancestor && ancestor.Id != operation.Id &&
                    string.Equals(ancestor.Opcode, opcode, StringComparison.Ordinal))
                    ancestors.Add(ancestor.Id);
                if (drivers.TryGetValue(signal, out var inputs))
                    foreach (var input in inputs) Visit(input);
                active.Remove(signal);
                visited.Add(signal);
            }
            foreach (var operand in operation.Operands) Visit(operand);
            dependencies[operation.Id] = ancestors;
        }

        var remaining = selected.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        var ordered = ImmutableArray.CreateBuilder<HwOperationNode>(selected.Length);
        while (remaining.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            string? next = remaining.Where(id => dependencies[id].All(emitted.Contains))
                .OrderBy(id => id, StringComparer.Ordinal).FirstOrDefault();
            if (next is null) throw new InvalidDataException("Temporal allocation found a dependency cycle between selected operations.");
            ordered.Add((HwOperationNode)nodes[next]);
            emitted.Add(next);
            remaining.Remove(next);
        }
        return ordered.ToImmutable();

        HwBitVectorType? SignalType(string id)
        {
            if (nodes.TryGetValue(id, out var node))
                return node switch
                {
                    HwOperationNode op => op.ResultType,
                    HwMuxNode mux => mux.ResultType,
                    HwRomReadNode rom => rom.ResultType,
                    HwRegisterNode register => register.Type,
                    HwConstantNode constant => constant.Type,
                    HwWireNode wire => wire.WireType,
                    HwRam1R1WNode => new HwBitVectorType(8),
                    HwChannelNode channel => channel.PayloadType,
                    _ => null
                };
            return ports.TryGetValue(id, out var port) ? port.Type : null;
        }
    }
}
