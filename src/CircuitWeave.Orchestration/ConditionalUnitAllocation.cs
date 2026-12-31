using System.Collections.Immutable;
using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public sealed record ConditionalOperandBinding(int Slot, string InputMux, string TrueInput, string FalseInput);

/// <summary>Source operations, physical operand muxes and timing of a unit selected before scheduling.
/// Identical data paths have no operand muxes.</summary>
public sealed record ConditionalUnitBinding(string ResourceId, string Opcode, string TrueValue, string FalseValue,
    string SelectorValue, ImmutableArray<ConditionalOperandBinding> Operands, string ResultValue,
    long DelayPicoseconds, int ResultLatencyCycles, int OccupancyCycles, int IssueIntervalCycles, int Capacity);

internal static class ConditionalUnitAllocation
{
    // Both arms of a pure wrapping operation must be private to the same
    // select. Operand muxes need the profile of their data type.
    internal static PreparedHardwareSchedule Allocate(PreparedHardwareSchedule source,
        HardwareScheduleRequest request, CancellationToken token)
    {
        BehavioralScheduleProjectionV1 projection = source.Projection;
        Dictionary<string, int> demand = source.Problem.Operations.Where(op => op.RequiredResourceId is not null)
            .GroupBy(op => op.RequiredResourceId!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        Dictionary<string, int> capacity = source.Problem.Resources.ToDictionary(r => r.Id, r => r.Capacity, StringComparer.Ordinal);
        if (demand.All(pair => pair.Value <= capacity[pair.Key])) return source;

        HwModule module = source.Design.Modules.Single();
        Dictionary<string, ScheduleOperationProfile> profiles = source.Problem.Operations.ToDictionary(op => op.Id, StringComparer.Ordinal);
        Dictionary<string, BehavioralScheduleOperationV1> logical = projection.Operations.ToDictionary(op => op.ResultValueId, StringComparer.Ordinal);
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        ImmutableHashSet<string>.Builder names = source.Names.Union(projection.InputValueIds).Union(nodes.Keys).ToBuilder();
        Dictionary<string, List<BehavioralScheduleOperationV1>> physical = new Dictionary<string, List<BehavioralScheduleOperationV1>>(StringComparer.Ordinal);
        ImmutableArray<ConditionalUnitBinding>.Builder bindings = ImmutableArray.CreateBuilder<ConditionalUnitBinding>();
        HashSet<string> removed = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, List<HwOperationNode>> replacements = new Dictionary<string, List<HwOperationNode>>(StringComparer.Ordinal);
        ILookup<string, string> uses = module.Nodes.SelectMany(Inputs).ToLookup(id => id, StringComparer.Ordinal);
        ILookup<string, string> logicalUses = projection.Operations.SelectMany(op => op.OperandValueIds)
            .Concat(projection.ReturnValueIds).ToLookup(id => id, StringComparer.Ordinal);
        HwPortContract[] ports = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
        string Signal(string id) => projection.InputArgumentOrdinals.TryGetValue(id, out int ordinal)
            ? (uint)ordinal < (uint)ports.Length ? ports[ordinal].Name :
                throw new InvalidDataException("Functional unit input is outside the root interface.") : id;

        foreach (BehavioralScheduleOperationV1 select in projection.Operations)
        {
            token.ThrowIfCancellationRequested();
            if (!select.Signature.StartsWith("Select:", StringComparison.Ordinal) ||
                select.OperandValueIds is not [var guard, var yes, var no] || yes == no ||
                !logical.TryGetValue(yes, out BehavioralScheduleOperationV1? left) || !logical.TryGetValue(no, out BehavioralScheduleOperationV1? right) ||
                left.Signature != right.Signature || left.OperandValueIds.Count is not (1 or 2) ||
                right.OperandValueIds.Count != left.OperandValueIds.Count ||
                logicalUses[yes].Count() != 1 || logicalUses[no].Count() != 1 ||
                uses[yes].Count() != 1 || uses[no].Count() != 1 ||
                profiles[left.OperationId] is not { RequiredResourceId: { } resource, ResourceModelKnown: true,
                    CombinationalDelayPicoseconds: { } delay, ResultLatencyCycles: { } latency } unit ||
                profiles[right.OperationId] != (unit with { Id = right.OperationId }) ||
                nodes.GetValueOrDefault(select.ResultValueId) is not HwOperationNode
                    { Opcode: "mux", Operands: [var predicate, var onTrue, var onFalse], Faults: HwFaultSemantics.None } mux ||
                predicate != Signal(guard) || onTrue != yes || onFalse != no ||
                nodes.GetValueOrDefault(yes) is not HwOperationNode a ||
                nodes.GetValueOrDefault(no) is not HwOperationNode b ||
                a.Opcode != b.Opcode ||
                (a.Operands.Count == 1 ? a.Opcode != "not" :
                    a.Opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor" or "eq" or "lt_signed" or "lt_unsigned")) ||
                a.Faults != HwFaultSemantics.None || b.Faults != HwFaultSemantics.None ||
                a.Overflow != HwOverflowMode.Wrap || b.Overflow != HwOverflowMode.Wrap ||
                a.ResultType != b.ResultType || a.ResultType != mux.ResultType ||
                !a.Operands.SequenceEqual(left.OperandValueIds.Select(Signal), StringComparer.Ordinal) ||
                !b.Operands.SequenceEqual(right.OperandValueIds.Select(Signal), StringComparer.Ordinal))
                continue;
            // Align commutative operands only when that reduces routing.
            bool swapFalse = a.Operands.Count == 2 && (a.Opcode is "add" or "mul" or "and" or "or" or "xor" or "eq") &&
                a.Operands[0] != b.Operands[0] && a.Operands[1] != b.Operands[1] &&
                (a.Operands[0] == b.Operands[1] || a.Operands[1] == b.Operands[0]);
            int FalseSlot(int slot) => swapFalse ? 1 - slot : slot;
            int[] slots = Enumerable.Range(0, a.Operands.Count).Where(i => a.Operands[i] != b.Operands[FalseSlot(i)]).ToArray();
            string? muxResource = profiles[select.OperationId].RequiredResourceId;
            bool unitOverCapacity = demand[resource] > capacity[resource];
            bool muxOverCapacity = muxResource is not null && demand[muxResource] > capacity[muxResource];
            if (!unitOverCapacity && !muxOverCapacity)
                continue;
            HwBitVectorType inputType = mux.ResultType;
            string inputSignature = select.Signature;
            string? inputResource = muxResource;
            if (a.Opcode is "eq" or "lt_signed" or "lt_unsigned")
            {
                if (select.Signature != "Select:bool(bool,bool,bool)" || mux.ResultType != new HwBitVectorType(1) ||
                    TypeOf(a.Operands[0]) is not { FourState: false } operand ||
                    a.Operands.Concat(b.Operands).Any(id => TypeOf(id) != operand))
                    continue;
                string? type = (operand.Width, operand.Signedness) switch
                {
                    (1, HwSignedness.Unsigned) when a.Opcode == "eq" => "bool",
                    (32, HwSignedness.Signed) => "int",
                    (32, HwSignedness.Unsigned) => "uint",
                    (64, HwSignedness.Signed) => "long",
                    (64, HwSignedness.Unsigned) => "ulong",
                    _ => null
                };
                string comparison = a.Opcode == "eq" ? "Equal" : "LessThan";
                if (type is null || left.Signature != $"{comparison}:bool({type},{type})" ||
                    a.Opcode != "eq" && (a.Opcode == "lt_signed") != (operand.Signedness == HwSignedness.Signed))
                    continue;
                inputType = operand;
                inputSignature = $"Select:{type}(bool,{type},{type})";
                inputResource = request.Timing.FirstOrDefault(row => row.Signature == inputSignature)?.RequiredResourceId;
            }
            if (slots.Length != 0)
            {
                // Moving a Boolean result mux to a different data pool may
                // relieve pressure even when comparators are plentiful.
                if (!unitOverCapacity && inputResource == muxResource) continue;
                if (inputResource is null || !capacity.TryGetValue(inputResource, out int limit) ||
                    slots.Any(i => TypeOf(a.Operands[i]) != inputType ||
                        TypeOf(b.Operands[FalseSlot(i)]) != inputType))
                    continue;
                // Release the original result mux before charging the new routes.
                // A route sharing the overloaded unit pool must still reduce demand.
                int extra = slots.Length - (inputResource == muxResource ? 1 : 0);
                if (extra > 0 && (inputResource == resource || demand.GetValueOrDefault(inputResource) + extra > limit))
                    continue;
            }
            string[] args = a.Operands.ToArray();
            string[] data = left.OperandValueIds.ToArray();
            List<HwOperationNode> hardwareGroup = new List<HwOperationNode>();
            List<BehavioralScheduleOperationV1> scheduledGroup = new List<BehavioralScheduleOperationV1>();
            ImmutableArray<ConditionalOperandBinding>.Builder routing = ImmutableArray.CreateBuilder<ConditionalOperandBinding>();
            foreach (int slot in slots)
            {
                int falseSlot = FalseSlot(slot);
                string inputId = FormattableString.Invariant($"fu_input_{bindings.Count}_{slot}");
                while (!names.Add(inputId)) inputId += "_";
                args[slot] = inputId;
                data[slot] = inputId;
                hardwareGroup.Add(mux with { Id = inputId, ResultType = inputType,
                    Operands = [predicate, a.Operands[slot], b.Operands[falseSlot]] });
                scheduledGroup.Add(select with { ResultValueId = inputId, Signature = inputSignature,
                    OperandValueIds = [guard, left.OperandValueIds[slot], right.OperandValueIds[falseSlot]] });
                routing.Add(new(slot, inputId, left.OperandValueIds[slot], right.OperandValueIds[falseSlot]));
            }
            hardwareGroup.Add(a with { Id = mux.Id, Operands = args, Origin = mux.Origin });
            scheduledGroup.Add(left with { ResultValueId = mux.Id, OperandValueIds = data });
            replacements.Add(mux.Id, hardwareGroup);
            physical.Add(mux.Id, scheduledGroup);
            removed.Add(yes);
            removed.Add(no);
            ScheduleResourceCapacity pool = source.Problem.Resources.Single(row => row.Id == resource);
            bindings.Add(new(resource, a.Opcode, yes, no, guard, routing.ToImmutable(), mux.Id,
                delay, latency,
                unit.ResourceOccupancyCycles, pool.IssueIntervalCycles, pool.Capacity));
            demand[resource]--;
            if (muxResource is not null) demand[muxResource]--;
            if (slots.Length != 0)
                demand[inputResource!] = demand.GetValueOrDefault(inputResource!) + slots.Length;
        }
        if (bindings.Count == 0) return source;

        // Rebuild the actual physical dependence graph before invoking either solver.
        // No certificate for the parallel topology can be reused here.
        ImmutableArray<ConditionalUnitBinding> mapped = bindings.ToImmutable();
        string digest = CompilerStageGraph.Hash("conditional-unit/v1", new { projection.BehavioralDigest, mapped });
        string prefix = BehavioralScheduleProjectionV1.OperationPrefix(projection.SymbolDigest, projection.TypedBodyDigest, digest);
        List<BehavioralScheduleOperationV1> rewritten = new List<BehavioralScheduleOperationV1>();
        List<HwNode> hardware = new List<HwNode>();
        foreach (BehavioralScheduleOperationV1 op in projection.Operations)
        {
            if (removed.Contains(op.ResultValueId)) continue;
            if (physical.TryGetValue(op.ResultValueId, out List<BehavioralScheduleOperationV1>? group)) rewritten.AddRange(group);
            else rewritten.Add(op);
        }
        foreach (HwNode node in module.Nodes)
        {
            if (removed.Contains(node.Id)) continue;
            if (replacements.TryGetValue(node.Id, out List<HwOperationNode>? group)) hardware.AddRange(group);
            else hardware.Add(node);
        }
        BehavioralScheduleProjectionV1 allocated = projection with { BehavioralDigest = digest,
            Operations = rewritten.Select((op, i) => op with
                { OperationId = prefix + i.ToString("D4", CultureInfo.InvariantCulture) }).ToImmutableArray() };
        ScheduleProblemBuildResult built = ScheduleProblemBuilder.BuildStraightLinePure(allocated, request.ClockPort,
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
