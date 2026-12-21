using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

internal static class TemporalAllocation
{
    internal static ImmutableArray<string> SupportedOpcodes { get; } =
        ["add", "sub", "mul", "and", "or", "xor"];

    // The slot register is part of this reservation. Its Q is usable at
    // the next enabled phase, including when enable has stalled the machine.
    internal static readonly FunctionalUnitReservation SlotUnit =
        new("cw_shared_fu", Capacity: 1, Instance: 0, ResultLatency: 1,
            Occupancy: 1, IssueInterval: 1, MinimumLaunchGap: 1);

    internal static bool Supports(string? opcode) => opcode is not null && SupportedOpcodes.Contains(opcode);

    internal const string SharedLogic = "and,or";
    internal const string SharedArithmetic = "add,sub";

    internal static bool SupportsSelection(string? selection) => selection is SharedLogic or SharedArithmetic || Supports(selection);

    internal sealed record IssuePlan(string PhysicalOpcode, ImmutableArray<HwOperationNode> Operations,
        ImmutableArray<TemporalBinding> Bindings, int Period);

    internal static IssuePlan Bind(HwModule module, string opcode, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(module);
        token.ThrowIfCancellationRequested();
        if (module.Instances.Count != 0 || module.Contract?.Kind != HwModuleKind.Clocked ||
            !SupportsSelection(opcode))
            throw new InvalidDataException("Temporal allocation requires a standalone clocked module and a supported binary opcode selection.");

        bool mixedLogic = opcode == SharedLogic;
        bool mixedArithmetic = opcode == SharedArithmetic;
        bool Matches(string operation) => mixedLogic ? operation is "and" or "or"
            : mixedArithmetic ? operation is "add" or "sub" : operation == opcode;
        HwOperationNode[] selected = module.Nodes.OfType<HwOperationNode>()
            .Where(node => Matches(node.Opcode))
            .OrderBy(node => node.Id, StringComparer.Ordinal).ToArray();
        if ((mixedLogic || mixedArithmetic) && selected.Select(op => op.Opcode).Distinct().Count() != 2)
            throw new InvalidDataException("Mixed operation sharing requires both selected opcodes in the same transaction.");
        if (selected.Length is < 2 or > 16)
            throw new InvalidDataException("Temporal allocation requires between 2 and 16 operations in one unit.");
        if (selected.Any(node => node.Operands.Count != 2 || node.Overflow != HwOverflowMode.Wrap ||
                node.Faults != HwFaultSemantics.None || node.ResultType is null))
            throw new InvalidDataException("Temporal allocation supports only binary, wrapping, no-fault operations.");
        HwBitVectorType commonType = selected[0].ResultType;
        if (selected.Any(node => node.ResultType != commonType))
            throw new InvalidDataException("Temporal allocation operations must have an identical result type.");

        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        Dictionary<string, HwPortContract> ports = module.Ports.ToDictionary(port => port.Name, StringComparer.Ordinal);
        Dictionary<string, string[]> drivers = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (HwNode node in module.Nodes)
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

        foreach (HwOperationNode? operation in selected)
        {
            token.ThrowIfCancellationRequested();
            if (operation.Operands.Any(operand => SignalType(operand) != commonType))
                throw new InvalidDataException("Temporal allocation operands must match the exact common operation type.");
        }

        // Each bit denotes one of the at most 16 selected operations. Memoize
        // shared cones across issues, cutting at register Q. Explicit exit
        // frames keep deep combinational paths off the process call stack.
        Dictionary<string, int> bits = selected.Select((op, i) => (op.Id, Bit: 1 << i))
            .ToDictionary(pair => pair.Id, pair => pair.Bit, StringComparer.Ordinal);
        Dictionary<string, int> masks = new Dictionary<string, int>(StringComparer.Ordinal);
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        Stack<(string Signal, bool Exit)> pending = new Stack<(string Signal, bool Exit)>();
        Dictionary<string, string[]> dependencies = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (HwOperationNode? operation in selected)
        {
            pending.Push((operation.Id, false));
            while (pending.TryPop(out (string Signal, bool Exit) frame))
            {
                token.ThrowIfCancellationRequested();
                string signal = frame.Signal;
                if (masks.ContainsKey(signal) || !drivers.TryGetValue(signal, out string[]? inputs)) continue;
                if (frame.Exit)
                {
                    int mask = bits.GetValueOrDefault(signal);
                    foreach (string input in inputs) mask |= masks.GetValueOrDefault(input);
                    masks.Add(signal, mask);
                    active.Remove(signal);
                    continue;
                }
                if (!active.Add(signal))
                    throw new InvalidDataException("Temporal allocation found a combinational dependency cycle.");
                pending.Push((signal, true));
                foreach (string input in inputs) pending.Push((input, false));
            }
            int parents = masks[operation.Id] & ~bits[operation.Id];
            dependencies.Add(operation.Id, [.. bits.Where(pair => (parents & pair.Value) != 0).Select(pair => pair.Key)]);
        }

        HashSet<string> remaining = selected.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        int period = selected.Length + 2;
        FunctionalUnitReservation.Calendar calendar = new FunctionalUnitReservation.Calendar(period);
        ResourceDescriptor slot = new ResourceDescriptor(SlotUnit.ResourceId, ResourceKind.FunctionalUnit,
            ResourceTimeDomain.EnabledCycles, SlotUnit.ResourceId, SlotUnit.Capacity);
        Dictionary<string, int> ready = new Dictionary<string, int>(StringComparer.Ordinal);
        ImmutableArray<HwOperationNode>.Builder ordered = ImmutableArray.CreateBuilder<HwOperationNode>(selected.Length);
        while (remaining.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            int launch = ordered.Count + 1;
            string? next = remaining.Where(id => dependencies[id].All(parent =>
                    ready.TryGetValue(parent, out int phase) && phase <= launch))
                .OrderBy(id => id, StringComparer.Ordinal).FirstOrDefault();
            if (next is null) throw new InvalidDataException("Temporal allocation found a dependency cycle between selected operations.");
            ordered.Add((HwOperationNode)nodes[next]);
            if (!calendar.TryReserve(SlotUnit, slot, launch, out _, token) || SlotUnit.ReadyCycle(launch) > period - 1)
                throw new InvalidDataException("Temporal unit cannot supply its result before commit.");
            ready.Add(next, SlotUnit.ReadyCycle(launch));
            remaining.Remove(next);
        }
        // Modular subtraction is ~(~a + b). OR is ~(~a & ~b).
        // Both identities use exactly the admitted width, including signed wrap.
        ImmutableArray<TemporalBinding> bindings = ordered.Select((op, index) =>
        {
            bool invert = mixedLogic && op.Opcode == "or" || mixedArithmetic && op.Opcode == "sub";
            string slot = $"cw_slot_{index + 1}";
            return new TemporalBinding(op.Id, SlotUnit.ResourceId, SlotUnit.ResourceId, index + 1,
                slot, [.. op.Operands], op.Origin)
            {
                LogicalOpcode = mixedLogic || mixedArithmetic ? op.Opcode : null,
                DecodedValue = invert ? $"cw_decode_{index + 1}" : mixedLogic || mixedArithmetic ? slot : null,
                InvertedOperands = invert ? mixedLogic ? 3 : 1 : 0
            };
        }).ToImmutableArray();
        return new(mixedLogic ? "and" : mixedArithmetic ? "add" : opcode, ordered.ToImmutable(), bindings, period);

        HwBitVectorType? SignalType(string id)
        {
            if (nodes.TryGetValue(id, out HwNode? node))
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
            return ports.TryGetValue(id, out HwPortContract? port) ? port.Type : null;
        }
    }
}
