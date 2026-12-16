using System.Collections.Immutable;
using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public sealed record ConditionalOperandBinding(int Slot, string InputMux, string TrueInput, string FalseInput);

/// <summary>Source operations and timing of a physical unit selected before scheduling.</summary>
public sealed record ConditionalUnitBinding(string ResourceId, string Opcode, string TrueValue, string FalseValue,
    string SelectorValue, ImmutableArray<ConditionalOperandBinding> Operands, string ResultValue,
    long DelayPicoseconds, int ResultLatencyCycles, int OccupancyCycles, int IssueIntervalCycles, int Capacity);

internal static class ConditionalUnitAllocation
{
    // For a pure, wrapping, total function F, p ? F(x,b) : F(y,b) is
    // F(p ? x : y,b). Both arms must be private to the same select. The new
    // muxes consume the original select's exact type and resource profile.
    internal static PreparedHardwareSchedule Allocate(PreparedHardwareSchedule source,
        HardwareScheduleRequest request, CancellationToken token)
    {
        var projection = source.Projection;
        var demand = source.Problem.Operations.Where(op => op.RequiredResourceId is not null)
            .GroupBy(op => op.RequiredResourceId!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var capacity = source.Problem.Resources.ToDictionary(r => r.Id, r => r.Capacity, StringComparer.Ordinal);
        if (demand.All(pair => pair.Value <= capacity[pair.Key])) return source;

        var module = source.Design.Modules.Single();
        var profiles = source.Problem.Operations.ToDictionary(op => op.Id, StringComparer.Ordinal);
        var logical = projection.Operations.ToDictionary(op => op.ResultValueId, StringComparer.Ordinal);
        var nodes = module.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var names = source.Names.Union(projection.InputValueIds).Union(nodes.Keys).ToBuilder();
        var physical = new Dictionary<string, List<BehavioralScheduleOperationV1>>(StringComparer.Ordinal);
        var bindings = ImmutableArray.CreateBuilder<ConditionalUnitBinding>();
        var removed = new HashSet<string>(StringComparer.Ordinal);
        var replacements = new Dictionary<string, List<HwOperationNode>>(StringComparer.Ordinal);
        var uses = module.Nodes.SelectMany(Inputs).ToLookup(id => id, StringComparer.Ordinal);
        var logicalUses = projection.Operations.SelectMany(op => op.OperandValueIds)
            .Concat(projection.ReturnValueIds).ToLookup(id => id, StringComparer.Ordinal);
        var ports = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
        string Signal(string id) => projection.InputArgumentOrdinals.TryGetValue(id, out int ordinal)
            ? (uint)ordinal < (uint)ports.Length ? ports[ordinal].Name :
                throw new InvalidDataException("Functional unit input is outside the root interface.") : id;

        foreach (var select in projection.Operations)
        {
            token.ThrowIfCancellationRequested();
            if (!select.Signature.StartsWith("Select:", StringComparison.Ordinal) ||
                select.OperandValueIds is not [var guard, var yes, var no] || yes == no ||
                !logical.TryGetValue(yes, out var left) || !logical.TryGetValue(no, out var right) ||
                left.Signature != right.Signature || left.OperandValueIds.Count != 2 || right.OperandValueIds.Count != 2 ||
                logicalUses[yes].Count() != 1 || logicalUses[no].Count() != 1 ||
                uses[yes].Count() != 1 || uses[no].Count() != 1 ||
                profiles[left.OperationId].RequiredResourceId is not { } resource ||
                demand[resource] <= capacity[resource] ||
                nodes.GetValueOrDefault(select.ResultValueId) is not HwOperationNode
                    { Opcode: "mux", Operands: [var predicate, var onTrue, var onFalse], Faults: HwFaultSemantics.None } mux ||
                predicate != Signal(guard) || onTrue != yes || onFalse != no ||
                nodes.GetValueOrDefault(yes) is not HwOperationNode a ||
                nodes.GetValueOrDefault(no) is not HwOperationNode b ||
                a.Opcode != b.Opcode || a.Opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor") ||
                a.Faults != HwFaultSemantics.None || b.Faults != HwFaultSemantics.None ||
                a.Overflow != HwOverflowMode.Wrap || b.Overflow != HwOverflowMode.Wrap ||
                a.ResultType != b.ResultType || a.ResultType != mux.ResultType ||
                !a.Operands.SequenceEqual(left.OperandValueIds.Select(Signal), StringComparer.Ordinal) ||
                !b.Operands.SequenceEqual(right.OperandValueIds.Select(Signal), StringComparer.Ordinal))
                continue;
            var slots = Enumerable.Range(0, 2).Where(i => a.Operands[i] != b.Operands[i]).ToArray();
            if (slots.Length == 0 || slots.Any(i =>
                    TypeOf(a.Operands[i]) != mux.ResultType || TypeOf(b.Operands[i]) != mux.ResultType) ||
                profiles[select.OperationId].RequiredResourceId is not { } muxResource)
                continue;
            // A second distinct operand needs a second real mux. Do not consume
            // spare arithmetic capacity by pretending that routing is free.
            if (slots.Length == 2 && (muxResource == resource || demand[muxResource] >= capacity[muxResource]))
                continue;
            var args = a.Operands.ToArray();
            var data = left.OperandValueIds.ToArray();
            var hardwareGroup = new List<HwOperationNode>();
            var scheduledGroup = new List<BehavioralScheduleOperationV1>();
            var routing = ImmutableArray.CreateBuilder<ConditionalOperandBinding>();
            foreach (int slot in slots)
            {
                string inputId = FormattableString.Invariant($"fu_input_{bindings.Count}_{slot}");
                while (!names.Add(inputId)) inputId += "_";
                args[slot] = inputId;
                data[slot] = inputId;
                hardwareGroup.Add(mux with { Id = inputId, Operands = [predicate, a.Operands[slot], b.Operands[slot]] });
                scheduledGroup.Add(select with { ResultValueId = inputId,
                    OperandValueIds = [guard, left.OperandValueIds[slot], right.OperandValueIds[slot]] });
                routing.Add(new(slot, inputId, left.OperandValueIds[slot], right.OperandValueIds[slot]));
            }
            hardwareGroup.Add(a with { Id = mux.Id, Operands = args, Origin = mux.Origin });
            scheduledGroup.Add(left with { ResultValueId = mux.Id, OperandValueIds = data });
            replacements.Add(mux.Id, hardwareGroup);
            physical.Add(mux.Id, scheduledGroup);
            removed.Add(yes);
            removed.Add(no);
            var unit = profiles[left.OperationId];
            var pool = source.Problem.Resources.Single(row => row.Id == resource);
            bindings.Add(new(resource, a.Opcode, yes, no, guard, routing.ToImmutable(), mux.Id,
                unit.CombinationalDelayPicoseconds!.Value, unit.ResultLatencyCycles!.Value,
                unit.ResourceOccupancyCycles, pool.IssueIntervalCycles, pool.Capacity));
            demand[resource]--;
            demand[muxResource] += slots.Length - 1;
        }
        if (bindings.Count == 0) return source;

        // Rebuild the actual physical dependence graph before invoking either solver.
        // No certificate for the parallel topology can be reused here.
        var mapped = bindings.ToImmutable();
        var digest = CompilerStageGraph.Hash("conditional-unit/v1", new { projection.BehavioralDigest, mapped });
        string prefix = BehavioralScheduleProjectionV1.OperationPrefix(projection.SymbolDigest, projection.TypedBodyDigest, digest);
        var rewritten = new List<BehavioralScheduleOperationV1>();
        var hardware = new List<HwNode>();
        foreach (var op in projection.Operations)
        {
            if (removed.Contains(op.ResultValueId)) continue;
            if (physical.TryGetValue(op.ResultValueId, out var group)) rewritten.AddRange(group);
            else rewritten.Add(op);
        }
        foreach (var node in module.Nodes)
        {
            if (removed.Contains(node.Id)) continue;
            if (replacements.TryGetValue(node.Id, out var group)) hardware.AddRange(group);
            else hardware.Add(node);
        }
        var allocated = projection with { BehavioralDigest = digest,
            Operations = rewritten.Select((op, i) => op with
                { OperationId = prefix + i.ToString("D4", CultureInfo.InvariantCulture) }).ToImmutableArray() };
        var built = ScheduleProblemBuilder.BuildStraightLinePure(allocated, request.ClockPort,
            request.PeriodPicoseconds, request.Timing, request.Resources);
        return source with
        {
            Design = source.Design with { Modules = [module with { Nodes = hardware.ToImmutableArray() }] },
            Projection = allocated, Problem = built.Problem ?? throw new InvalidDataException(built.Refusal),
            Names = names.ToImmutable(), ConditionalUnits = mapped
        };

        HwBitVectorType? TypeOf(string value) => nodes.GetValueOrDefault(value) switch
        {
            HwOperationNode op => op.ResultType, HwConstantNode constant => constant.Type,
            HwMuxNode select => select.ResultType, HwRomReadNode rom => rom.ResultType,
            _ => ports.SingleOrDefault(p => p.Name == value)?.Type
        };

        static IEnumerable<string> Inputs(HwNode node) => node switch
        {
            HwOperationNode op => op.Operands, HwMuxNode mux => [mux.Condition, mux.WhenTrue, mux.WhenFalse],
            HwRomReadNode rom => [rom.Address], HwOutputDriveNode output => [output.Value],
            HwConstantNode => [], _ => throw new InvalidDataException("Unsupported node in functional unit binding.")
        };
    }
}
