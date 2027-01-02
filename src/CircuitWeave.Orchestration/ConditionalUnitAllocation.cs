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
    private sealed record Arm(HwOperationNode Operation, string Kind, bool Reversed = false,
        HwOperationNode? ResultWrapper = null, ShiftChain? Shift = null, string? InputSelect = null,
        string? NegationZero = null);

    // The logical shift takes a signed Int32 count. HWIR carries it as
    // unsigned bits, zero-extended for a 64-bit shift.
    private sealed record ShiftChain(HwOperationNode? DataCast, HwOperationNode CountCast,
        HwOperationNode? ExtendedCount, HwOperationNode Shift, HwOperationNode? ResultCast)
    {
        internal void RemoveFromGraph(HashSet<string> removed)
        {
            if (DataCast is not null) removed.Add(DataCast.Id);
            removed.Add(CountCast.Id);
            if (ExtendedCount is not null) removed.Add(ExtendedCount.Id);
            removed.Add(Shift.Id);
        }

        internal void Emit(List<HwOperationNode> group, HwOperationNode mux, string[] inputs)
        {
            if (DataCast is not null)
                group.Add(DataCast with { Operands = [inputs[0]], Origin = mux.Origin });
            group.Add(CountCast with { Operands = [inputs[1]], Origin = mux.Origin });
            if (ExtendedCount is not null) group.Add(ExtendedCount with { Origin = mux.Origin });
            group.Add(Shift with
            {
                Id = ResultCast is null ? mux.Id : Shift.Id,
                Operands = [DataCast?.Id ?? inputs[0], ExtendedCount?.Id ?? CountCast.Id],
                Origin = mux.Origin
            });
            if (ResultCast is not null) group.Add(ResultCast with { Id = mux.Id, Origin = mux.Origin });
        }
    }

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
                left.OperandValueIds.Count is not (1 or 2) ||
                right.OperandValueIds.Count != left.OperandValueIds.Count ||
                logicalUses[yes].Count() != 1 || logicalUses[no].Count() != 1 ||
                uses[yes].Count() != 1 || uses[no].Count() != 1 ||
                profiles[left.OperationId] is not { RequiredResourceId: { } resource, ResourceModelKnown: true,
                    CombinationalDelayPicoseconds: { } delay, ResultLatencyCycles: { } latency } unit ||
                profiles[right.OperationId] != (unit with { Id = right.OperationId }) ||
                nodes.GetValueOrDefault(select.ResultValueId) is not HwOperationNode
                    { Opcode: "mux", Operands: [var predicate, var onTrue, var onFalse], Faults: HwFaultSemantics.None } mux ||
                predicate != Signal(guard) || onTrue != yes || onFalse != no ||
                ResolveArm(left, select.Signature) is not { Operation: var a } first ||
                ResolveArm(right, select.Signature) is not { Operation: var b } second ||
                (first.Shift is null) != (second.Shift is null) ||
                (first.ResultWrapper is null) != (second.ResultWrapper is null) ||
                (first.NegationZero is null) != (second.NegationZero is null) ||
                first.InputSelect != second.InputSelect ||
                a.Opcode != b.Opcode ||
                (first.Shift is null && first.InputSelect is null &&
                    (a.Operands.Count == 1 ? a.Opcode != "not" :
                        a.Opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor" or "eq" or "lt_signed" or "lt_unsigned"))) ||
                a.Faults != HwFaultSemantics.None || b.Faults != HwFaultSemantics.None ||
                a.Overflow != HwOverflowMode.Wrap || b.Overflow != HwOverflowMode.Wrap ||
                a.ResultType != b.ResultType || (first.ResultWrapper ?? a).ResultType != mux.ResultType ||
                (second.ResultWrapper ?? b).ResultType != mux.ResultType)
                continue;
            // Align commutative operands only when that reduces routing.
            bool swapFalse = a.Operands.Count == 2 && (a.Opcode is "add" or "mul" or "and" or "or" or "xor" or "eq") &&
                a.Operands[0] != b.Operands[0] && a.Operands[1] != b.Operands[1] &&
                (a.Operands[0] == b.Operands[1] || a.Operands[1] == b.Operands[0]);
            int FalseSlot(int slot) => swapFalse ? 1 - slot : slot;
            // Negate lowers to sub(0, value). The two private zeros are
            // interchangeable and only the value can require a route.
            int firstSlot = first.NegationZero is null ? 0 : 1;
            int[] slots = Enumerable.Range(firstSlot, a.Operands.Count - firstSlot)
                .Where(i => a.Operands[i] != b.Operands[FalseSlot(i)]).ToArray();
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
                // The two relational forms can use the same physical comparator
                // when their polarity, operand types and complete FU profiles agree.
                if (type is null || !MatchesComparison(left, first.Kind) || !MatchesComparison(right, second.Kind) ||
                    a.Opcode != "eq" && (a.Opcode == "lt_signed") != (operand.Signedness == HwSignedness.Signed))
                    continue;
                bool MatchesComparison(BehavioralScheduleOperationV1 arm, string kind) =>
                    arm.Signature == $"{kind}:bool({type},{type})" && (a.Opcode == "eq"
                        ? kind is "Equal" or "NotEqual"
                        : kind is "LessThan" or "GreaterThan" or "LessThanOrEqual" or "GreaterThanOrEqual");
                inputType = operand;
                inputSignature = $"Select:{type}(bool,{type},{type})";
                inputResource = request.Timing.FirstOrDefault(row => row.Signature == inputSignature)?.RequiredResourceId;
            }
            else if (left.Signature != right.Signature)
                continue;
            else if (first.InputSelect is { } conversionSelect)
            {
                if (TypeOf(a.Operands[0]) is not { } sourceType) continue;
                inputType = sourceType;
                inputSignature = conversionSelect;
                inputResource = request.Timing.FirstOrDefault(row => row.Signature == inputSignature)?.RequiredResourceId;
            }
            // Count routing is typed independently from the data path. Releasing
            // the result mux can pay for one route in the same pool.
            var routes = new Dictionary<int, (HwBitVectorType Type, string Signature, string? Resource)>();
            foreach (int slot in slots)
            {
                if (first.Shift is not null && slot == 1)
                {
                    const string countSignature = "Select:int(bool,int,int)";
                    routes.Add(slot, (new(32, HwSignedness.Signed), countSignature,
                        request.Timing.FirstOrDefault(row => row.Signature == countSignature)?.RequiredResourceId));
                }
                else routes.Add(slot, (inputType, inputSignature, inputResource));
            }
            if (routes.Any(pair => pair.Value.Resource is null || !capacity.ContainsKey(pair.Value.Resource) ||
                TypeOf(a.Operands[pair.Key]) != pair.Value.Type || TypeOf(b.Operands[FalseSlot(pair.Key)]) != pair.Value.Type))
                continue;
            var charges = routes.Values.GroupBy(route => route.Resource!, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            int PoolDelta(string poolId) => charges.GetValueOrDefault(poolId) -
                (poolId == muxResource ? 1 : 0) - (poolId == resource ? 1 : 0);
            if (!(unitOverCapacity && PoolDelta(resource) < 0) &&
                !(muxOverCapacity && PoolDelta(muxResource!) < 0))
                continue;
            if (charges.Any(pair =>
            {
                // Charge against the post-rewrite pool: this candidate releases
                // one arm reservation as well as the original result mux.
                int extra = PoolDelta(pair.Key);
                return extra > 0 && demand.GetValueOrDefault(pair.Key) + extra > capacity[pair.Key];
            })) continue;
            string[] args = a.Operands.ToArray();
            // Routing slots name physical inputs. Keep the BIR operands in
            // source order even when Roslyn lowered a > b to b < a.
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
                int logicalSlot = first.Reversed ? 1 - slot : slot - firstSlot;
                string trueInput = left.OperandValueIds[logicalSlot];
                string falseInput = right.OperandValueIds[second.Reversed ? 1 - falseSlot : falseSlot - firstSlot];
                data[logicalSlot] = inputId;
                var route = routes[slot];
                hardwareGroup.Add(mux with { Id = inputId, ResultType = route.Type,
                    Operands = [predicate, a.Operands[slot], b.Operands[falseSlot]] });
                scheduledGroup.Add(select with { ResultValueId = inputId, Signature = route.Signature,
                    OperandValueIds = [guard, trueInput, falseInput], ResultType = route.Type });
                routing.Add(new(slot, inputId, trueInput, falseInput));
            }
            if (first.Shift is { } shiftA && second.Shift is { } shiftB)
            {
                shiftA.RemoveFromGraph(removed);
                shiftB.RemoveFromGraph(removed);
                shiftA.Emit(hardwareGroup, mux, args);
            }
            else if (first.ResultWrapper is { } wrapper)
            {
                // Inversion and signedness bridges belong to the same scheduled
                // operation as their private producer.
                removed.Add(a.Id);
                removed.Add(b.Id);
                hardwareGroup.Add(a with { Operands = args, Origin = mux.Origin });
                hardwareGroup.Add(wrapper with { Id = mux.Id, Origin = mux.Origin });
            }
            else
                hardwareGroup.Add(a with { Id = mux.Id, Operands = args, Origin = mux.Origin });
            scheduledGroup.Add(left with { ResultValueId = mux.Id, OperandValueIds = data });
            replacements.Add(mux.Id, hardwareGroup);
            physical.Add(mux.Id, scheduledGroup);
            removed.Add(yes);
            removed.Add(no);
            if (second.NegationZero is { } unusedZero) removed.Add(unusedZero);
            ScheduleResourceCapacity pool = source.Problem.Resources.Single(row => row.Id == resource);
            bindings.Add(new(resource, a.Opcode, yes, no, guard, routing.ToImmutable(), mux.Id,
                delay, latency,
                unit.ResourceOccupancyCycles, pool.IssueIntervalCycles, pool.Capacity));
            demand[resource]--;
            if (muxResource is not null) demand[muxResource]--;
            foreach (var (poolId, count) in charges)
                demand[poolId] = demand.GetValueOrDefault(poolId) + count;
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

        Arm? ResolveArm(BehavioralScheduleOperationV1 arm, string selectSignature)
        {
            if (nodes.GetValueOrDefault(arm.ResultValueId) is not HwOperationNode result) return null;
            string kind = arm.Signature.Split(':', 2)[0];
            if (kind == "Negate")
            {
                if (MatchNegation(arm, result, Signal, TypeOf, id => nodes.GetValueOrDefault(id) as HwConstantNode)
                        is not { } zero ||
                    uses[zero].Count() != 1 || logicalUses[zero].Any() || projection.InputValueIds.Contains(zero))
                    return null;
                string name = IntegralType(result.ResultType)!;
                if (selectSignature != $"Select:{name}(bool,{name},{name})")
                    return null;
                return new(result, kind, NegationZero: zero);
            }
            if (kind.StartsWith("Convert.", StringComparison.Ordinal))
                return ResolveConversion(arm, result, selectSignature);
            if (kind is "ShiftLeft" or "ShiftRight")
            {
                var shift = ResolveShift(arm, result, kind, selectSignature);
                if (shift is null) return null;
                // Expose the original signed data and count to the routing pass.
                return new(shift.Shift with { ResultType = result.ResultType,
                    Operands = arm.OperandValueIds.Select(Signal).ToArray() }, kind, Shift: shift);
            }
            bool inverted = kind is "NotEqual" or "LessThanOrEqual" or "GreaterThanOrEqual";
            HwOperationNode operation = result;
            if (inverted)
            {
                if (result is not { Opcode: "not", Operands: [var inner], ResultType: { Width: 1 },
                    Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } ||
                    nodes.GetValueOrDefault(inner) is not HwOperationNode comparison ||
                    comparison.Opcode is not ("eq" or "lt_signed" or "lt_unsigned") ||
                    comparison.ResultType != result.ResultType || uses[inner].Count() != 1 ||
                    logical.ContainsKey(inner) || logicalUses[inner].Any())
                    return null;
                operation = comparison;
            }
            var inputs = arm.OperandValueIds.Select(Signal);
            bool reversed = kind is "GreaterThan" or "LessThanOrEqual";
            if (reversed) inputs = inputs.Reverse();
            if (!operation.Operands.SequenceEqual(inputs, StringComparer.Ordinal)) return null;
            return new(operation, kind, reversed, inverted ? result : null);
        }

        Arm? ResolveConversion(BehavioralScheduleOperationV1 arm, HwOperationNode result, string selectSignature)
        {
            if (arm.OperandValueIds is not [var value]) return null;
            var matched = MatchConversion(arm, result, Signal(value), TypeOf,
                id => !logical.ContainsKey(id) && !logicalUses[id].Any() && uses[id].Count() == 1
                    ? nodes.GetValueOrDefault(id) as HwOperationNode : null, out string? targetType);
            return matched is not null && selectSignature == $"Select:{targetType}(bool,{targetType},{targetType})"
                ? matched : null;
        }

        ShiftChain? ResolveShift(BehavioralScheduleOperationV1 arm, HwOperationNode result, string kind,
            string selectSignature)
        {
            if (arm.OperandValueIds is not [var data, var count] || IntegralType(result.ResultType) is not { } type ||
                selectSignature != $"Select:{type}(bool,{type},{type})")
                return null;
            return MatchShift(arm, result, kind, Signal(data), Signal(count), TypeOf,
                id => !logical.ContainsKey(id) && !logicalUses[id].Any() && uses[id].Count() == 1
                    ? nodes.GetValueOrDefault(id) as HwOperationNode : null);
        }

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

    private static string? IntegralType(HwBitVectorType type) => (type.Width, type.Signedness) switch
    {
        (8, HwSignedness.Signed) => "sbyte",
        (8, HwSignedness.Unsigned) => "byte",
        (16, HwSignedness.Signed) => "short",
        (16, HwSignedness.Unsigned) => "ushort",
        (32, HwSignedness.Signed) => "int",
        (32, HwSignedness.Unsigned) => "uint",
        (64, HwSignedness.Signed) => "long",
        (64, HwSignedness.Unsigned) => "ulong",
        _ => null
    };

    internal static string? MatchNegation(BehavioralScheduleOperationV1 operation, HwNode node,
        Func<string, string> signal, Func<string, HwBitVectorType?> typeOf, Func<string, HwConstantNode?> constantOf)
    {
        if (operation.OperandValueIds is not [var operand] || node is not HwOperationNode
            {
                Opcode: "sub", Operands: [var zero, var input],
                ResultType: { Signedness: HwSignedness.Signed, Width: 32 or 64, FourState: false } type,
                Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None
            } ||
            input != signal(operand) || typeOf(input) != type ||
            constantOf(zero) is not { } constant || constant.Type != type ||
            constant.BitPattern.Length != type.Width || constant.BitPattern.Any(bit => bit != '0'))
            return null;
        string name = IntegralType(type)!;
        return operation.Signature == $"Negate:{name}({name})" ? zero : null;
    }

    internal static bool MatchesFixedConversion(BehavioralScheduleOperationV1 operation, HwNode node,
        Func<string, string> signal, Func<string, HwBitVectorType?> typeOf, Func<string, HwOperationNode?> auxiliary) =>
        node is HwOperationNode result && operation.OperandValueIds is [var value] &&
        MatchConversion(operation, result, signal(value), typeOf, auxiliary, out _) is not null;

    private static Arm? MatchConversion(BehavioralScheduleOperationV1 arm, HwOperationNode result, string source,
        Func<string, HwBitVectorType?> typeOf, Func<string, HwOperationNode?> auxiliary, out string? targetType)
    {
        targetType = null;
        if (typeOf(source) is not { FourState: false } input || result.ResultType.FourState ||
            result.Overflow != HwOverflowMode.Wrap || result.Faults != HwFaultSemantics.None)
            return null;
        var output = result.ResultType;
        string? from = IntegralType(input), to = IntegralType(output);
        if (from is null || to is null) return null;
        // HWIR represents char and ushort by the same bits. The BIR signature
        // still identifies which scalar type the target resource accepts.
        if (from == "ushort" && arm.Signature.EndsWith("(char)", StringComparison.Ordinal)) from = "char";
        bool widening = output.Width > input.Width;
        var (kind, opcode) = widening
            ? input.Signedness == HwSignedness.Signed ? ("SignExtend", "sext") : ("ZeroExtend", "zext")
            : output.Width < input.Width ? ("Truncate", "trunc") : ("Reinterpret", "bitcast");
        if (to == "ushort" && arm.Signature == $"Convert.{kind}:char({from})") to = "char";
        if (arm.Signature != $"Convert.{kind}:{to}({from})") return null;

        HwOperationNode operation = result;
        bool bridge = widening && input.Signedness != output.Signedness;
        if (bridge)
        {
            if (result is not { Opcode: "bitcast", Operands: [var inner] } ||
                auxiliary(inner) is not { Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } extension ||
                extension.ResultType != new HwBitVectorType(output.Width, input.Signedness))
                return null;
            operation = extension;
        }
        if (operation.Opcode != opcode || operation.Operands is not [var sourceId] || sourceId != source)
            return null;
        targetType = to;
        return new(operation, kind, ResultWrapper: bridge ? result : null, InputSelect: $"Select:{from}(bool,{from},{from})");
    }

    internal static bool MatchesFixedShift(BehavioralScheduleOperationV1 operation, HwNode node, string kind,
        Func<string, string> signal, Func<string, HwBitVectorType?> typeOf, Func<string, HwOperationNode?> auxiliary) =>
        node is HwOperationNode result && operation.OperandValueIds is [var data, var count] &&
        MatchShift(operation, result, kind, signal(data), signal(count), typeOf, auxiliary) is not null;

    private static ShiftChain? MatchShift(BehavioralScheduleOperationV1 arm, HwOperationNode result, string kind,
        string data, string count, Func<string, HwBitVectorType?> typeOf, Func<string, HwOperationNode?> auxiliary)
    {
        if (result.ResultType is not { Width: 32 or 64, FourState: false } output ||
            output.Signedness is not (HwSignedness.Signed or HwSignedness.Unsigned) ||
            typeOf(data) != output || typeOf(count) != new HwBitVectorType(32, HwSignedness.Signed))
            return null;

        bool signed = output.Signedness == HwSignedness.Signed;
        string type = output.Width == 32 ? signed ? "int" : "uint" : signed ? "long" : "ulong";
        if (arm.Signature != $"{kind}:{type}({type},int)" ||
            result.Overflow != HwOverflowMode.Wrap || result.Faults != HwFaultSemantics.None)
            return null;
        var bits = new HwBitVectorType(output.Width);
        string direction = kind == "ShiftLeft" ? "shl" : signed ? "ashr" : "lshr";
        string opcode = direction + (output.Width == 32 ? "32_mask5" : "64_mask6");

        HwOperationNode? Auxiliary(string id, string expected, HwBitVectorType type) =>
            auxiliary(id) is { Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } node &&
            node.Opcode == expected && node.ResultType == type ? node : null;

        HwOperationNode? shift = result;
        if (signed)
        {
            if (result.Opcode != "bitcast" || result.Operands is not [var shiftId]) return null;
            shift = Auxiliary(shiftId, opcode, bits);
        }
        if (shift is null || shift.Opcode != opcode || shift.ResultType != bits ||
            shift.Operands is not [var lhs, var rhs]) return null;
        HwOperationNode? dataCast = null;
        if (signed)
        {
            dataCast = Auxiliary(lhs, "bitcast", bits);
            if (dataCast?.Operands is not [var source]) return null;
            lhs = source;
        }
        if (lhs != data) return null;
        HwOperationNode? extension = null;
        if (output.Width == 64)
        {
            extension = Auxiliary(rhs, "zext", bits);
            if (extension?.Operands is not [var source]) return null;
            rhs = source;
        }
        var countCast = Auxiliary(rhs, "bitcast", new HwBitVectorType(32));
        if (countCast?.Operands is not [var originalCount] || originalCount != count) return null;
        return new(dataCast, countCast, extension, shift, signed ? result : null);
    }
}
