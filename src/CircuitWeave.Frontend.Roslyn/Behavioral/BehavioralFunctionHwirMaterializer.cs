using System.Collections.Immutable;
using System.Numerics;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Caller-selected meaning for one BIR instruction that becomes HWIR operations.</summary>
internal sealed record BehavioralHwirOperationMeaning(
    HwOverflowMode? Overflow,
    HwFaultSemantics? Faults);

/// <summary>An explicit binding from one ordered BIR result to one HWIR output port.</summary>
internal sealed record BehavioralHwirOutputBinding(
    int ResultOrdinal,
    string ResultName,
    string PortName,
    string DriveNodeId,
    HwBitVectorType Type,
    bool AllowAlias);

/// <summary>
/// All target and provenance inputs required by the materializer. No target,
/// source identity, timing, overflow, or fault defaults are synthesized here.
/// </summary>
internal sealed record BehavioralFunctionHwirMaterializationOptions(
    string ModuleId,
    string ModuleName,
    string SemanticId,
    IReadOnlyList<string> OrderedInputPorts,
    IReadOnlyList<BehavioralHwirOutputBinding> OrderedOutputs,
    HwTimingContract Timing,
    HwOverflowMode? ContractOverflow,
    HwFaultSemantics? ContractFaults,
    IReadOnlyDictionary<string, BehavioralHwirOperationMeaning> OperationMeanings,
    HwSourceOrigin SourceOrigin,
    HwToolchainIdentity Toolchain,
    IReadOnlyList<HwEvidenceReference> Evidence,
    Func<BehavioralOrigin, HwSourceOrigin>? ResolveOrigin = null)
{
    // Shared constants retain the first source origin in deterministic instruction order.
    public bool InternConstants { get; init; }
    public bool SharePureOperations { get; init; }
    public bool SimplifyPredicates { get; init; }
    public bool NarrowArithmetic { get; init; }
    public bool ShareArithmetic { get; init; }
    public bool BalancePredicates { get; init; }
}

internal sealed record BehavioralFunctionHwirMaterializationResult(
    HwDesign? Design,
    string? Refusal)
{
    public bool Accepted => Design is not null;

    public static BehavioralFunctionHwirMaterializationResult Refuse(string reason) => new(null, reason);
}

/// <summary>
/// Lower pure expressions and bounded acyclic CFGs. Source ownership and final HWIR
/// admission are checked independently by the frontend.
/// </summary>
internal static class BehavioralFunctionHwirMaterializer
{
    private const string SchemaVersion = "hwir/v0.1";

    public static BehavioralFunctionHwirMaterializationResult Materialize(
        BehavioralFunctionBoundary boundary,
        BehavioralFunctionHwirMaterializationOptions options)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        ArgumentNullException.ThrowIfNull(options);

        string? refusal = ValidateBoundaryAndOptions(boundary, options);
        if (refusal is not null)
            return BehavioralFunctionHwirMaterializationResult.Refuse(refusal);

        if (!IsExpressionBody(boundary.Body))
            return MaterializeAcyclicCfg(boundary, options);

        BehavioralFunctionBodyBlock body = boundary.Body.Blocks[0];
        List<HwPortContract> ports = new List<HwPortContract>(boundary.Parameters.Count + boundary.Results.Count);
        for (int i = 0; i < boundary.Parameters.Count; i++)
            ports.Add(new HwPortContract(options.OrderedInputPorts[i], HwPortDirection.Input,
                ToHwirType(boundary.Parameters[i].Type)));
        foreach (BehavioralHwirOutputBinding binding in options.OrderedOutputs)
            ports.Add(new HwPortContract(binding.PortName, HwPortDirection.Output, binding.Type));

        string[] portNames = options.OrderedInputPorts.Concat(
            options.OrderedOutputs.Select(output => output.PortName)).ToArray();
        List<HwNode> nodes = new List<HwNode>();
        Dictionary<string, string> signalByValue = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, BehavioralScalarType> typeByValue = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        HashSet<string> reservedNodeIds = portNames.ToHashSet(StringComparer.Ordinal);
        foreach (BehavioralInstruction instruction in body.Instructions)
            reservedNodeIds.Add(instruction.Result);
        foreach (BehavioralHwirOutputBinding binding in options.OrderedOutputs)
            reservedNodeIds.Add(binding.DriveNodeId);
        Dictionary<(HwBitVectorType Type, string Bits), string>? constants =
            options.InternConstants ? new() : null;
        Dictionary<(string Opcode, HwBitVectorType Type, HwOverflowMode Overflow,
            HwFaultSemantics Faults, string Operands), string>? expressions =
            options.SharePureOperations ? new() : null;
        Dictionary<(string Opcode, HwBitVectorType OperationType, HwBitVectorType ResultType,
            string Operands), string>? shiftExpressions = options.SharePureOperations ? new() : null;
        Dictionary<(BehavioralOpcode SourceOpcode, string Opcode, HwBitVectorType OperationType,
            HwBitVectorType ResultType, string Operands), string>? comparisonExpressions =
            options.SharePureOperations ? new() : null;
        Dictionary<(HwBitVectorType OperationType, HwBitVectorType ResultType, string Operand), string>? negateExpressions =
            options.SharePureOperations ? new() : null;
        Dictionary<string, string>? knownBits = options.SimplifyPredicates ? new(StringComparer.Ordinal) : null;

        bool ShareShiftEnvelope(int before, BehavioralInstruction instruction)
        {
            if (shiftExpressions is null || instruction.Opcode is not (BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight))
                return false;
            HwOperationNode? shift = nodes.Skip(before).OfType<HwOperationNode>().FirstOrDefault(node =>
                node.Opcode is "shl32_mask5" or "shl64_mask6" or "ashr32_mask5" or "ashr64_mask6" or
                    "lshr32_mask5" or "lshr64_mask6");
            if (shift is null || shift.Faults != HwFaultSemantics.None || shift.Overflow != HwOverflowMode.Wrap ||
                shift.ResultType.FourState || !signalByValue.TryGetValue(instruction.Result, out string? final))
                return false;
            var key = (shift.Opcode, shift.ResultType, ToHwirType(instruction.Type),
                string.Join('\u001f', shift.Operands));
            if (shiftExpressions.TryGetValue(key, out string? existing))
            {
                nodes.RemoveRange(before, nodes.Count - before);
                signalByValue[instruction.Result] = existing;
                return true;
            }
            shiftExpressions.Add(key, final);
            return false;
        }
        bool ShareComparisonEnvelope(int before, BehavioralInstruction instruction)
        {
            if (comparisonExpressions is null || instruction.Opcode is not
                (BehavioralOpcode.Equal or BehavioralOpcode.NotEqual or BehavioralOpcode.LessThan or
                 BehavioralOpcode.LessThanOrEqual or BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual))
                return false;
            HwOperationNode? comparison = nodes.Skip(before).OfType<HwOperationNode>().FirstOrDefault(node =>
                node.Opcode is "eq" or "lt_signed" or "lt_unsigned");
            if (comparison is null || comparison.Faults != HwFaultSemantics.None ||
                comparison.Overflow != HwOverflowMode.Wrap || comparison.ResultType.FourState ||
                !signalByValue.TryGetValue(instruction.Result, out string? final))
                return false;
            var key = (instruction.Opcode, comparison.Opcode, comparison.ResultType,
                ToHwirType(instruction.Type), string.Join('\u001f', comparison.Operands));
            if (comparisonExpressions.TryGetValue(key, out string? existing))
            {
                nodes.RemoveRange(before, nodes.Count - before);
                signalByValue[instruction.Result] = existing;
                return true;
            }
            comparisonExpressions.Add(key, final);
            return false;
        }

        bool ShareNegateEnvelope(int before, BehavioralInstruction instruction)
        {
            if (negateExpressions is null || instruction.Opcode != BehavioralOpcode.Negate)
                return false;
            HwOperationNode? negate = nodes.Skip(before).OfType<HwOperationNode>().FirstOrDefault(node =>
                node is { Opcode: "sub", Operands.Count: 2, Faults: HwFaultSemantics.None,
                    Overflow: HwOverflowMode.Wrap, ResultType.FourState: false } &&
                nodes.Skip(before).OfType<HwConstantNode>().Any(constant =>
                    constant.Id == node.Operands[0] && constant.Type == node.ResultType &&
                    constant.BitPattern.All(bit => bit == '0')));
            if (negate is null || !signalByValue.TryGetValue(instruction.Result, out string? final))
                return false;
            var key = (negate.ResultType, ToHwirType(instruction.Type), negate.Operands[1]);
            if (negateExpressions.TryGetValue(key, out string? existing))
            {
                nodes.RemoveRange(before, nodes.Count - before);
                signalByValue[instruction.Result] = existing;
                return true;
            }
            negateExpressions.Add(key, final);
            return false;
        }
        foreach (BehavioralInstruction instruction in body.Instructions)
        {
            if (constants is not null && instruction.Opcode == BehavioralOpcode.Constant)
            {
                HwBitVectorType type = ToHwirType(instruction.Type);
                BigInteger modulus = BigInteger.One << type.Width;
                BigInteger bits = ((instruction.ConstantBits!.Value % modulus) + modulus) % modulus;
                var key = (type, ToBitPattern(bits, type.Width));
                if (constants.TryGetValue(key, out string? existing))
                {
                    signalByValue.Add(instruction.Result, existing);
                    typeByValue.Add(instruction.Result, instruction.Type);
                    continue;
                }
                constants.Add(key, instruction.Result);
            }
            int before = nodes.Count;
            EmitInstruction(instruction, options, nodes, signalByValue, typeByValue, reservedNodeIds);
            if (ShareShiftEnvelope(before, instruction) || ShareComparisonEnvelope(before, instruction) ||
                ShareNegateEnvelope(before, instruction))
                continue;
            if (knownBits is not null && nodes.Count == before + 1)
            {
                if (nodes[before] is HwConstantNode { Type.Width: 1 } constant)
                    knownBits[constant.Id] = constant.BitPattern;
                else if (nodes[before] is HwOperationNode { Opcode: "mux", Faults: HwFaultSemantics.None,
                    ResultType.FourState: false, Operands: [var condition, var yes, var no] } &&
                    (yes == no || knownBits.ContainsKey(condition)))
                {
                    string selected = yes == no ? yes : knownBits[condition] == "1" ? yes : no;
                    nodes.RemoveAt(before);
                    signalByValue[instruction.Result] = selected;
                    continue;
                }
            }
            // Only single-node, wrapping, fault-free bit-vector operations can be shared.
            // Multi-node conversions and other node kinds keep their original identities.
            if (expressions is not null && nodes.Count == before + 1 &&
                nodes[before] is HwOperationNode { Overflow: HwOverflowMode.Wrap,
                    Faults: HwFaultSemantics.None, ResultType.FourState: false } operation &&
                operation.Opcode is "add" or "sub" or "mul" or "and" or "or" or "xor" or "not" or
                    "eq" or "lt_signed" or "lt_unsigned" or "bitcast" or "trunc" or "zext" or "sext" or "mux" or
                    "shl32_mask5" or "shl64_mask6" or "ashr32_mask5" or "ashr64_mask6" or
                    "lshr32_mask5" or "lshr64_mask6")
            {
                var key = (operation.Opcode, operation.ResultType, operation.Overflow, operation.Faults,
                    string.Join('\u001f', operation.Operands));
                if (expressions.TryGetValue(key, out string? existing))
                {
                    nodes.RemoveAt(before);
                    signalByValue[instruction.Result] = existing;
                }
                else expressions.Add(key, operation.Id);
            }
        }

        foreach (BehavioralHwirOutputBinding binding in options.OrderedOutputs)
        {
            BehavioralFunctionResultSelector selector = boundary.Selectors[binding.ResultOrdinal];
            string value = signalByValue[selector.Value];
            nodes.Add(new HwOutputDriveNode(binding.DriveNodeId, binding.PortName, value,
                SourceOrigin(options, body.Instructions.FirstOrDefault(instruction =>
                    instruction.Result == selector.Value)?.Origin)));
        }

        if (options.NarrowArithmetic)
            NarrowSingleUseArithmetic(nodes, reservedNodeIds);
        if (options.ShareArithmetic)
            ShareSingleUseArithmetic(nodes, reservedNodeIds);
        if (options.BalancePredicates)
            BalanceBooleanTrees(nodes, reservedNodeIds);

        HwHardwareContract contract = new HwHardwareContract(options.SemanticId, HwModuleKind.Combinational, ports,
            options.Timing, Overflow: options.ContractOverflow!.Value,
            Faults: options.ContractFaults!.Value);
        HwModule module = new(options.ModuleId, options.ModuleName, ports, nodes, [], contract,
            options.SourceOrigin);
        HwDesign design = new(SchemaVersion, options.ModuleId, [module], options.Toolchain,
            options.Evidence);
        return new BehavioralFunctionHwirMaterializationResult(design, null);
    }

    // Low-bit truncation commutes with wrapping add/sub/mul. Only replace a
    // single-use producer so that no observer can see its discarded high bits.
    private static void NarrowSingleUseArithmetic(List<HwNode> nodes, HashSet<string> reserved)
    {
        Dictionary<string, HwOperationNode> operations = nodes.OfType<HwOperationNode>()
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        Dictionary<string, int> uses = new(StringComparer.Ordinal);
        void Use(string id) => uses[id] = uses.GetValueOrDefault(id) + 1;
        foreach (HwNode node in nodes)
        {
            switch (node)
            {
                case HwOperationNode op:
                    foreach (string operand in op.Operands) Use(operand);
                    break;
                case HwOutputDriveNode drive: Use(drive.Value); break;
                case HwRomReadNode rom: Use(rom.Address); break;
                default:
                    if (node is not HwConstantNode) return;
                    break;
            }
        }
        Dictionary<string, HwNode[]> replacements = new(StringComparer.Ordinal);
        HashSet<string> removed = new(StringComparer.Ordinal);
        foreach (HwOperationNode trunc in operations.Values)
        {
            if (trunc is not { Opcode: "trunc", Operands: [var input], Faults: HwFaultSemantics.None,
                    Overflow: HwOverflowMode.Wrap, ResultType.FourState: false } ||
                !operations.TryGetValue(input, out HwOperationNode? wide) || uses.GetValueOrDefault(input) != 1 ||
                wide is not { Opcode: "add" or "sub" or "mul", Operands: [var left, var right],
                    Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap, ResultType.FourState: false } ||
                wide.ResultType.Width <= trunc.ResultType.Width)
                continue;
            string a = AllocateSafeId(reserved, trunc.Id + "_narrow_a");
            string b = AllocateSafeId(reserved, trunc.Id + "_narrow_b");
            replacements.Add(trunc.Id,
            [new HwOperationNode(a, "trunc", [left], trunc.ResultType, Origin: trunc.Origin),
             new HwOperationNode(b, "trunc", [right], trunc.ResultType, Origin: trunc.Origin),
             trunc with { Opcode = wide.Opcode, Operands = [a, b] }]);
            removed.Add(wide.Id);
        }
        if (removed.Count == 0) return;
        List<HwNode> result = new(nodes.Count + removed.Count);
        foreach (HwNode node in nodes)
        {
            if (removed.Contains(node.Id)) continue;
            if (replacements.TryGetValue(node.Id, out HwNode[]? replacement)) result.AddRange(replacement);
            else result.Add(node);
        }
        nodes.Clear();
        nodes.AddRange(result);
    }

    // Move a mux before two mutually exclusive, single-use wrapping operators.
    // Both branches must use the same operation and exact bit-vector type.
    private static void ShareSingleUseArithmetic(List<HwNode> nodes, HashSet<string> reserved)
    {
        Dictionary<string, HwOperationNode> operations = nodes.OfType<HwOperationNode>()
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        Dictionary<string, int> uses = new(StringComparer.Ordinal);
        void Use(string id) => uses[id] = uses.GetValueOrDefault(id) + 1;
        foreach (HwNode node in nodes)
        {
            switch (node)
            {
                case HwOperationNode op:
                    foreach (string operand in op.Operands) Use(operand);
                    break;
                case HwOutputDriveNode drive: Use(drive.Value); break;
                case HwRomReadNode rom: Use(rom.Address); break;
                default:
                    if (node is not HwConstantNode) return;
                    break;
            }
        }
        HashSet<string> removed = new(StringComparer.Ordinal);
        Dictionary<string, HwNode[]> replacements = new(StringComparer.Ordinal);
        foreach (HwOperationNode mux in operations.Values)
        {
            if (mux is not { Opcode: "mux", Operands: [var condition, var yes, var no],
                    Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap, ResultType.FourState: false } ||
                yes == no || uses.GetValueOrDefault(yes) != 1 || uses.GetValueOrDefault(no) != 1 ||
                !operations.TryGetValue(yes, out HwOperationNode? a) ||
                !operations.TryGetValue(no, out HwOperationNode? b) ||
                a is not { Opcode: "add" or "sub" or "mul" or "and" or "or" or "xor", Operands: [var a0, var a1],
                    Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } ||
                b is not { Operands: [var b0, var b1], Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } ||
                a.ResultType != mux.ResultType || b.ResultType != mux.ResultType ||
                removed.Contains(yes) || removed.Contains(no))
                continue;
            if (a.Opcode != b.Opcode)
            {
                if (mux.ResultType.Width <= 1 || a1 != b1 ||
                    !((a.Opcode == "add" && b.Opcode == "sub") ||
                      (a.Opcode == "sub" && b.Opcode == "add"))) continue;
                HwBitVectorType word = mux.ResultType;
                HwBitVectorType bit = new(1), signedBit = new(1, HwSignedness.Signed);
                HwBitVectorType unsignedWord = new(word.Width);
                HwBitVectorType signedWord = new(word.Width, HwSignedness.Signed);
                List<HwNode> shared = new();
                string Add(string suffix, string opcode, string[] operands, HwBitVectorType type)
                {
                    string id = AllocateSafeId(reserved, mux.Id + suffix);
                    shared.Add(new HwOperationNode(id, opcode, operands, type, Origin: mux.Origin));
                    return id;
                }
                string sub = a.Opcode == "sub" ? condition : Add("_sub", "not", [condition], bit);
                string sign = Add("_sign", "bitcast", [sub], signedBit);
                string mask = Add("_mask", "sext", [sign], signedWord);
                if (word != signedWord) mask = Add("_mask_bits", "bitcast", [mask], word);
                string carry = Add("_carry", "zext", [sub], unsignedWord);
                if (word != unsignedWord) carry = Add("_carry_bits", "bitcast", [carry], word);
                string lhs = Add("_lhs", "mux", [condition, a0, b0], word);
                string rhs = Add("_rhs", "xor", [a1, mask], word);
                string sum = Add("_sum", "add", [lhs, rhs], word);
                shared.Add(mux with { Opcode = "add", Operands = [sum, carry] });
                replacements.Add(mux.Id, shared.ToArray());
                removed.Add(yes);
                removed.Add(no);
                continue;
            }
            string x = AllocateSafeId(reserved, mux.Id + "_shared_a");
            string y = AllocateSafeId(reserved, mux.Id + "_shared_b");
            replacements.Add(mux.Id,
            [new HwOperationNode(x, "mux", [condition, a0, b0], mux.ResultType, Origin: mux.Origin),
             new HwOperationNode(y, "mux", [condition, a1, b1], mux.ResultType, Origin: mux.Origin),
             mux with { Opcode = a.Opcode, Operands = [x, y] }]);
            removed.Add(yes);
            removed.Add(no);
        }
        if (removed.Count == 0) return;
        List<HwNode> result = new(nodes.Count);
        foreach (HwNode node in nodes)
        {
            if (removed.Contains(node.Id)) continue;
            if (replacements.TryGetValue(node.Id, out HwNode[]? replacement)) result.AddRange(replacement);
            else result.Add(node);
        }
        nodes.Clear();
        nodes.AddRange(result);
    }

    // Rebalance single-use Boolean trees by estimated arrival depth. This
    // changes only associative two-state operations and never crosses a register.
    private static void BalanceBooleanTrees(List<HwNode> nodes, HashSet<string> reserved)
    {
        Dictionary<string, HwOperationNode> operations = nodes.OfType<HwOperationNode>()
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        Dictionary<string, int> uses = new(StringComparer.Ordinal), depth = new(StringComparer.Ordinal);
        void Use(string id) => uses[id] = uses.GetValueOrDefault(id) + 1;
        foreach (HwNode node in nodes)
        {
            switch (node)
            {
                case HwOperationNode op:
                    foreach (string operand in op.Operands) Use(operand);
                    depth[op.Id] = 1 + op.Operands.Select(id => depth.GetValueOrDefault(id)).DefaultIfEmpty().Max();
                    break;
                case HwOutputDriveNode drive: Use(drive.Value); break;
                case HwRomReadNode rom: Use(rom.Address); break;
                default: if (node is not HwConstantNode) return; break;
            }
        }
        HashSet<string> removed = new(StringComparer.Ordinal);
        Dictionary<string, HwNode[]> replacements = new(StringComparer.Ordinal);
        foreach (HwOperationNode root in nodes.OfType<HwOperationNode>().Reverse())
        {
            if (removed.Contains(root.Id) || root.Opcode is not ("and" or "or" or "xor") ||
                root.ResultType != new HwBitVectorType(1) || root.Operands.Count != 2 ||
                root.Overflow != HwOverflowMode.Wrap || root.Faults != HwFaultSemantics.None)
                continue;
            List<string> leaves = new();
            HashSet<string> inner = new(StringComparer.Ordinal);
            Stack<string> pending = new(root.Operands.Reverse());
            while (pending.TryPop(out string? id))
            {
                if (!removed.Contains(id) && uses.GetValueOrDefault(id) == 1 &&
                    operations.TryGetValue(id, out HwOperationNode? op) && op.Opcode == root.Opcode &&
                    op.ResultType == root.ResultType && op.Overflow == root.Overflow &&
                    op.Faults == root.Faults && op.Operands.Count == 2)
                {
                    inner.Add(id);
                    pending.Push(op.Operands[1]);
                    pending.Push(op.Operands[0]);
                }
                else leaves.Add(id);
            }
            if (leaves.Count < 4) continue;
            PriorityQueue<string, (int Depth, int Order)> queue = new();
            int order = 0;
            foreach (string leaf in leaves) queue.Enqueue(leaf, (depth.GetValueOrDefault(leaf), order++));
            List<(string Left, string Right, int Depth)> plan = new();
            while (queue.Count > 1)
            {
                queue.TryDequeue(out string? left, out var ld);
                queue.TryDequeue(out string? right, out var rd);
                int d = 1 + Math.Max(ld.Depth, rd.Depth);
                string marker = "#" + plan.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                plan.Add((left!, right!, d));
                queue.Enqueue(marker, (d, order++));
            }
            if (plan[^1].Depth >= depth[root.Id]) continue;
            Dictionary<string, string> markers = new(StringComparer.Ordinal);
            List<HwNode> generated = new();
            for (int i = 0; i < plan.Count; i++)
            {
                var (left, right, _) = plan[i];
                string id = i == plan.Count - 1 ? root.Id : AllocateSafeId(reserved, root.Id + "_balanced");
                string Resolve(string value) => markers.GetValueOrDefault(value, value);
                generated.Add(new HwOperationNode(id, root.Opcode, [Resolve(left), Resolve(right)],
                    root.ResultType, root.Overflow, root.Faults, root.Origin));
                markers.Add("#" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), id);
            }
            replacements.Add(root.Id, generated.ToArray());
            removed.UnionWith(inner);
        }
        if (removed.Count == 0) return;
        List<HwNode> result = new(nodes.Count);
        foreach (HwNode node in nodes)
        {
            if (removed.Contains(node.Id)) continue;
            if (replacements.TryGetValue(node.Id, out HwNode[]? replacement)) result.AddRange(replacement);
            else result.Add(node);
        }
        nodes.Clear();
        nodes.AddRange(result);
    }

    private static string? ValidateBoundaryAndOptions(BehavioralFunctionBoundary boundary,
        BehavioralFunctionHwirMaterializationOptions options)
    {
        if (string.IsNullOrWhiteSpace(boundary.ExactSymbol) || !IsSha256(boundary.SemanticTextSha256))
            return "The typed function boundary lacks an exact symbol or semantic-text digest.";
        if (boundary.StateCommits.Count != 0 || boundary.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure)
            return "Effect status is not proven pure; materialization refuses effects or unknown effect state.";
        if (!IsExpressionBody(boundary.Body))
            return ValidateAcyclicCfgBoundaryAndOptions(boundary, options);

        BehavioralFunctionBodyBlock body = boundary.Body.Blocks[0];
        if (boundary.Parameters.Select((parameter, ordinal) => parameter.Ordinal == ordinal &&
                IsSupportedScalarType(parameter.Type)).Any(isValid => !isValid))
            return "Parameter ordinals or scalar types are unsupported.";
        if (!HasSupportedResultSignature(boundary.Results))
            return "Result ordinals, names, or scalar types are unsupported.";
        if (!HasExactResultSelectors(boundary.Results, boundary.Selectors,
                [(null, (IReadOnlyList<string>)body.ReturnValues)]))
            return "Ordered result selectors do not exactly bind the expression body's ordered values.";

        if (string.IsNullOrWhiteSpace(options.ModuleId) || string.IsNullOrWhiteSpace(options.ModuleName) ||
            string.IsNullOrWhiteSpace(options.SemanticId))
            return "Module identity and semantic ID must be supplied explicitly.";
        if (options.ContractOverflow is null || options.ContractFaults is null || options.Timing is null)
            return "Module timing, overflow, and fault semantics must be explicit.";
        if (!Enum.IsDefined(options.ContractOverflow.Value) || !Enum.IsDefined(options.ContractFaults.Value) ||
            options.ContractOverflow != HwOverflowMode.Wrap || options.ContractFaults != HwFaultSemantics.None)
            return "The current bounded HWIR v0.1 route represents only explicit Wrap/None module semantics.";
        if (options.Timing.LatencyCycles < 0 || options.Timing.InitiationInterval < 1)
            return "Module timing must describe a nonnegative latency and positive initiation interval.";
        if (options.SourceOrigin is null || !IsSha256(options.SourceOrigin.IdentityDigest) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Repository) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Commit) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Path) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Assembly) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Type) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Member))
            return "Exact source origin must be supplied; synthetic or incomplete identity is not inferred.";
        if (options.Toolchain is null || string.IsNullOrWhiteSpace(options.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(options.Toolchain.LanguageVersion) ||
            string.IsNullOrWhiteSpace(options.Toolchain.HardwareLanguageProfile) ||
            string.IsNullOrWhiteSpace(options.Toolchain.BackendId))
            return "Toolchain identity must be supplied explicitly.";
        if (options.Evidence is null || options.OrderedInputPorts is null || options.OrderedOutputs is null ||
            options.OperationMeanings is null)
            return "Materialization inputs and evidence collections must be explicit.";
        if (options.OrderedInputPorts.Count != boundary.Parameters.Count ||
            options.OrderedInputPorts.Any(string.IsNullOrWhiteSpace) ||
            options.OrderedInputPorts.Distinct(StringComparer.Ordinal).Count() != options.OrderedInputPorts.Count)
            return "Every ordered formal parameter, including unused formals, needs one unique input port.";
        if (options.OrderedOutputs.Count != boundary.Results.Count ||
            options.OrderedOutputs.Select((binding, ordinal) => binding.ResultOrdinal == ordinal &&
                binding.ResultName == boundary.Results[ordinal].Name &&
                binding.Type == ToHwirType(boundary.Results[ordinal].Type) &&
                !string.IsNullOrWhiteSpace(binding.PortName) &&
                !string.IsNullOrWhiteSpace(binding.DriveNodeId)).Any(isValid => !isValid))
            return "Every ordered BIR result needs one matching explicit output binding.";

        string[] portNames = options.OrderedInputPorts.Concat(options.OrderedOutputs.Select(output => output.PortName))
            .ToArray();
        if (portNames.Distinct(StringComparer.Ordinal).Count() != portNames.Length)
            return "Input and output port names must be unique.";

        HashSet<string> resultNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (BehavioralInstruction instruction in body.Instructions)
        {
            if (string.IsNullOrWhiteSpace(instruction.Result) || !resultNames.Add(instruction.Result) ||
                !IsSupportedScalarType(instruction.Type))
                return "BIR result IDs must be unique and each instruction type must be supported.";
        }

        HashSet<int> seenArgumentOrdinals = new HashSet<int>();
        Dictionary<string, BehavioralScalarType> availableValues = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (BehavioralInstruction instruction in body.Instructions)
        {
            if (instruction.Opcode == BehavioralOpcode.Argument)
            {
                if (instruction.Operands.Count != 0 || instruction.ConstantBits is not null ||
                    instruction.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                    ordinal >= boundary.Parameters.Count ||
                    instruction.Type != boundary.Parameters[ordinal].Type ||
                    !seenArgumentOrdinals.Add(ordinal))
                    return "Argument ordinal/type does not match the ordered parameter signature.";
            }
            else if (instruction.Opcode == BehavioralOpcode.Constant)
            {
                if (instruction.Operands.Count != 0 || instruction.ConstantBits is null ||
                    instruction.ArgumentOrdinal is not null)
                    return "Constant BIR instruction is malformed.";
            }
            else
            {
                if (instruction.Operands.Any(operand => !availableValues.ContainsKey(operand)))
                    return "BIR operands must refer to prior instructions in topological order.";
                if (instruction.ArgumentOrdinal is not null || instruction.ConstantBits is not null)
                    return "Non-argument BIR instruction carries argument/constant-only metadata.";
            }

            if (instruction.Opcode == BehavioralOpcode.Argument)
            {
                if (options.OrderedInputPorts[instruction.ArgumentOrdinal!.Value] != instruction.Result &&
                    portNames.Contains(instruction.Result, StringComparer.Ordinal))
                    return "BIR value IDs cannot collide with differently bound HWIR ports.";
            }
            else
            {
                if (portNames.Contains(instruction.Result, StringComparer.Ordinal))
                    return "Non-argument BIR value IDs cannot collide with HWIR ports.";
                if (instruction.Opcode is not BehavioralOpcode.Constant &&
                    !ValidateInstruction(instruction, availableValues))
                    return "BIR instruction has unsupported arity, conversion, or operand/result types: " + instruction.Result;
            }

            if (instruction.Opcode is not (BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
            {
                bool needsMeaning = instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant);
                if (needsMeaning)
                {
                    if (!options.OperationMeanings.TryGetValue(instruction.Result,
                            out BehavioralHwirOperationMeaning? meaning) || meaning is null ||
                        meaning.Overflow is null || meaning.Faults is null)
                        return "Missing explicit overflow/fault meaning for BIR operation: " + instruction.Result;
                    if (!Enum.IsDefined(meaning.Overflow.Value) || !Enum.IsDefined(meaning.Faults.Value) ||
                        meaning.Overflow != HwOverflowMode.Wrap || meaning.Faults != HwFaultSemantics.None)
                        return "The current bounded HWIR v0.1 route cannot represent the supplied operation overflow/fault meaning.";
                }
            }

            availableValues.Add(instruction.Result, instruction.Type);
        }
        if (seenArgumentOrdinals.Count != boundary.Parameters.Count)
            return "Every declared parameter requires exactly one BIR argument instruction.";

        string[] expectedMeaningIds = body.Instructions
            .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or
                BehavioralOpcode.Constant or BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
            .Select(instruction => instruction.Result).ToArray();
        if (options.OperationMeanings.Keys.Except(expectedMeaningIds, StringComparer.Ordinal).Any())
            return "Operation semantics were supplied for a value that does not materialize as an HWIR operation.";

        foreach (BehavioralHwirOutputBinding binding in options.OrderedOutputs)
        {
            BehavioralFunctionResultSelector selector = boundary.Selectors[binding.ResultOrdinal];
            if (!availableValues.TryGetValue(selector.Value, out BehavioralScalarType? actualType) ||
                actualType != boundary.Results[binding.ResultOrdinal].Type)
                return "Result selector does not identify a value of the declared result type.";
        }
        foreach (IGrouping<string, BehavioralFunctionResultSelector> group in boundary.Selectors.GroupBy(selector => selector.Value, StringComparer.Ordinal))
            if (group.Count() > 1 && group.Any(selector => !options.OrderedOutputs[selector.ResultOrdinal].AllowAlias))
                return "Aliased results require explicit opt-in on every ordered output binding.";

        HashSet<string> nodeIds = new HashSet<string>(portNames, StringComparer.Ordinal);
        foreach (BehavioralInstruction instruction in body.Instructions)
        {
            if (instruction.Opcode is BehavioralOpcode.Argument or BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus)
                continue;
            if (!nodeIds.Add(instruction.Result))
                return "Generated HWIR value ID collides with a port or another node.";
        }
        foreach (BehavioralHwirOutputBinding output in options.OrderedOutputs)
            if (!nodeIds.Add(output.DriveNodeId))
                return "Output drive ID collides with a port or another node.";

        return null;
    }

    private static bool IsExpressionBody(BehavioralFunctionBody body) =>
        body.BlockArguments.Count == 0 && body.Blocks.Count == 1 &&
        body.Blocks[0].Id == body.EntryBlock &&
        body.Blocks[0].TerminatorKind == BehavioralTerminatorKind.Return &&
        body.Blocks[0].Condition is null && body.Blocks[0].TrueTarget is null &&
        body.Blocks[0].FalseTarget is null;

    private static bool HasSupportedResultSignature(IReadOnlyList<BehavioralFunctionResult> results) =>
        results.Count > 0 && results.Select((result, ordinal) =>
            result.Ordinal == ordinal && !string.IsNullOrWhiteSpace(result.Name) &&
            IsSupportedScalarType(result.Type)).All(isValid => isValid);

    /// <summary>
    /// Validates one shared ordered result-selector contract for expression and CFG bodies.
    /// The caller retains route-specific structural checks and refusal messages; this helper
    /// checks only that every declared result is bound exactly once at each expected return site.
    /// </summary>
    private static bool HasExactResultSelectors(
        IReadOnlyList<BehavioralFunctionResult> results,
        IReadOnlyList<BehavioralFunctionResultSelector> selectors,
        IReadOnlyList<(string? BlockId, IReadOnlyList<string> Values)> returns)
    {
        if (results.Count == 0 || returns.Count == 0 ||
            returns.Any(returnSite => returnSite.Values.Count != results.Count ||
                returnSite.Values.Any(string.IsNullOrWhiteSpace)) ||
            (long)returns.Count * results.Count != selectors.Count)
            return false;

        HashSet<string?> returnIds = new HashSet<string?>();
        foreach ((string? blockId, _) in returns)
        {
            if (!returnIds.Add(blockId))
                return false;
        }

        HashSet<(string? BlockId, int ResultOrdinal)> seen = new HashSet<(string? BlockId, int ResultOrdinal)>();
        foreach (BehavioralFunctionResultSelector selector in selectors)
        {
            if (selector.ResultOrdinal < 0 || selector.ResultOrdinal >= results.Count ||
                selector.Value is null || !returns.Any(returnSite =>
                    returnSite.BlockId == selector.BlockId &&
                    returnSite.Values[selector.ResultOrdinal] == selector.Value) ||
                !seen.Add((selector.BlockId, selector.ResultOrdinal)))
                return false;
        }

        return true;
    }

    private static string? ValidateAcyclicCfgBoundaryAndOptions(BehavioralFunctionBoundary boundary,
        BehavioralFunctionHwirMaterializationOptions options)
    {
        if (!HasSupportedResultSignature(boundary.Results))
            return "CFG result ordinals, names, or scalar types are unsupported.";
        if (!TryGetTopologicalCfg(boundary.Body, out IReadOnlyList<BehavioralFunctionBodyBlock> orderedBlocks,
                out Dictionary<string, string[]> predecessors, out string? graphRefusal))
            return graphRefusal;

        if (boundary.Parameters.Select((parameter, ordinal) => parameter.Ordinal == ordinal &&
                IsSupportedScalarType(parameter.Type)).Any(isValid => !isValid))
            return "Parameter ordinals or scalar types are unsupported.";
        Dictionary<string, BehavioralFunctionBodyBlock> returnBlocks = orderedBlocks.Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return)
            .ToDictionary(block => block.Id, StringComparer.Ordinal);
        if (returnBlocks.Count == 0 || returnBlocks.Values.Any(block => block.ReturnValues.Count != boundary.Results.Count ||
                block.ReturnValues.Any(string.IsNullOrWhiteSpace)))
            return "Every CFG return block must select one nonempty value for each ordered result.";
        if (orderedBlocks.Where(block => block.TerminatorKind != BehavioralTerminatorKind.Return)
            .Any(block => block.ReturnValues.Count != 0))
            return "Only CFG return terminators may carry result values.";
        if (!HasExactResultSelectors(boundary.Results, boundary.Selectors,
                returnBlocks.Values.Select(block => ((string?)block.Id,
                    (IReadOnlyList<string>)block.ReturnValues)).ToArray()))
            return "CFG result selectors must bind every result exactly once at every return site.";
        if (boundary.Body.BlockArguments.Any(argument => !predecessors.ContainsKey(argument.BlockId) ||
                argument.IncomingByPredecessor is null))
            return "CFG block argument refers to an unknown block or has no predecessor map.";

        if (!CommonOptionsValid(boundary, options, out string? commonRefusal))
            return commonRefusal;

        string[] portNames = options.OrderedInputPorts.Concat(options.OrderedOutputs.Select(output => output.PortName))
            .ToArray();
        Dictionary<string, BehavioralScalarType> allValueTypes = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> availableAtBlockExit = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        HashSet<int> seenArgumentOrdinals = new HashSet<int>();
        foreach (BehavioralHwirOutputBinding output in options.OrderedOutputs)
            if (output.DriveNodeId == output.PortName || portNames.Contains(output.DriveNodeId, StringComparer.Ordinal))
                return "Output drive ID collides with an input or output port.";
        foreach (BehavioralFunctionBodyBlock block in returnBlocks.Values)
            foreach (IGrouping<string, (string value, int ordinal)> group in block.ReturnValues.Select((value, ordinal) => (value, ordinal))
                         .GroupBy(item => item.value, StringComparer.Ordinal))
                if (group.Count() > 1 && group.Any(item => !options.OrderedOutputs[item.ordinal].AllowAlias))
                    return "Aliased results require explicit opt-in on every ordered output binding at each return site.";
        foreach (BehavioralFunctionBodyBlock block in orderedBlocks)
        {
            HashSet<string> expectedPreds = predecessors[block.Id].ToHashSet(StringComparer.Ordinal);
            HashSet<string> available = block.Id == boundary.Body.EntryBlock
                ? new HashSet<string>(StringComparer.Ordinal)
                : expectedPreds.Select(predecessor => availableAtBlockExit[predecessor])
                    .Aggregate((left, right) => left.Intersect(right, StringComparer.Ordinal)
                        .ToHashSet(StringComparer.Ordinal));
            foreach (BehavioralBlockArgument blockArgument in boundary.Body.BlockArguments
                         .Where(argument => argument.BlockId == block.Id))
            {
                if (blockArgument.BlockId == boundary.Body.EntryBlock ||
                    string.IsNullOrWhiteSpace(blockArgument.Id) ||
                    !IsSupportedScalarType(blockArgument.Type) ||
                    !expectedPreds.SetEquals(blockArgument.IncomingByPredecessor.Keys) ||
                    allValueTypes.ContainsKey(blockArgument.Id) || portNames.Contains(blockArgument.Id,
                        StringComparer.Ordinal))
                    return "CFG block argument has an invalid ID/type or an incomplete predecessor map.";
                if (blockArgument.IncomingByPredecessor.Values.Any(value =>
                        !allValueTypes.TryGetValue(value, out BehavioralScalarType? type) || type != blockArgument.Type) ||
                    blockArgument.IncomingByPredecessor.Any(pair =>
                        !availableAtBlockExit[pair.Key].Contains(pair.Value)))
                    return "CFG block argument input is unavailable or has a different scalar type.";
                allValueTypes.Add(blockArgument.Id, blockArgument.Type);
                available.Add(blockArgument.Id);
            }

            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (string.IsNullOrWhiteSpace(instruction.Result) || allValueTypes.ContainsKey(instruction.Result) ||
                    !IsSupportedScalarType(instruction.Type))
                    return "CFG instruction result IDs must be unique, non-port IDs with supported scalar types.";
                if (instruction.Opcode == BehavioralOpcode.Argument)
                {
                    if (block.Id != boundary.Body.EntryBlock || instruction.Operands.Count != 0 ||
                        instruction.ConstantBits is not null || instruction.ArgumentOrdinal is not int ordinal ||
                        ordinal < 0 || ordinal >= boundary.Parameters.Count ||
                        instruction.Type != boundary.Parameters[ordinal].Type ||
                        !seenArgumentOrdinals.Add(ordinal) ||
                        portNames.Contains(instruction.Result, StringComparer.Ordinal) &&
                        instruction.Result != options.OrderedInputPorts[ordinal])
                        return "CFG argument ordinal/type does not match the ordered parameter signature.";
                }
                else if (instruction.Opcode == BehavioralOpcode.Constant)
                {
                    if (instruction.Operands.Count != 0 || instruction.ConstantBits is null ||
                        instruction.ArgumentOrdinal is not null ||
                        portNames.Contains(instruction.Result, StringComparer.Ordinal))
                        return "CFG constant instruction is malformed.";
                }
                else
                {
                    if (portNames.Contains(instruction.Result, StringComparer.Ordinal) ||
                        instruction.Operands.Any(operand => !available.Contains(operand)) ||
                        instruction.ArgumentOrdinal is not null || instruction.ConstantBits is not null ||
                        !ValidateInstruction(instruction, allValueTypes))
                        return "CFG instruction has unavailable operands or unsupported arity/conversion/types: " +
                               instruction.Result;
                }

                if (instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant or
                    BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
                {
                    if (!options.OperationMeanings.TryGetValue(instruction.Result,
                            out BehavioralHwirOperationMeaning? meaning) || meaning?.Overflow is null ||
                        meaning.Faults is null || !Enum.IsDefined(meaning.Overflow.Value) ||
                        !Enum.IsDefined(meaning.Faults.Value) || meaning.Overflow != HwOverflowMode.Wrap ||
                        meaning.Faults != HwFaultSemantics.None)
                        return "CFG operation has missing or unsupported explicit overflow/fault semantics: " +
                               instruction.Result;
                }
                allValueTypes.Add(instruction.Result, instruction.Type);
                available.Add(instruction.Result);
            }

            availableAtBlockExit.Add(block.Id, available);

            if (block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                (block.Condition is null || !allValueTypes.TryGetValue(block.Condition,
                    out BehavioralScalarType? conditionType) || !IsBoolean(conditionType)))
                return "CFG conditional branch must select on an available Boolean value.";
            if (block.TerminatorKind == BehavioralTerminatorKind.Return && block.ReturnValues
                    .Select((value, ordinal) => allValueTypes.TryGetValue(value, out BehavioralScalarType? type) &&
                        type == boundary.Results[ordinal].Type).Any(valid => !valid))
                return "CFG return selector does not identify a value with the declared result type.";
        }

        if (seenArgumentOrdinals.Count != boundary.Parameters.Count)
            return "Every declared parameter requires exactly one CFG Argument instruction.";

        string[] expectedMeanings = orderedBlocks.SelectMany(block => block.Instructions)
            .Where(instruction => instruction.Opcode is not (BehavioralOpcode.Argument or
                BehavioralOpcode.Constant or BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus))
            .Select(instruction => instruction.Result).ToArray();
        if (options.OperationMeanings.Keys.Except(expectedMeanings, StringComparer.Ordinal).Any())
            return "Operation semantics were supplied for a value that does not materialize as an HWIR operation.";
        foreach (BehavioralFunctionBodyBlock block in orderedBlocks)
            if (block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                !availableAtBlockExit[block.Id].Contains(block.Condition!) ||
                block.TerminatorKind == BehavioralTerminatorKind.Return &&
                block.ReturnValues.Any(value => !availableAtBlockExit[block.Id].Contains(value)))
                return "CFG terminator refers to a value unavailable in its own block.";
        if (options.OrderedInputPorts.Distinct(StringComparer.Ordinal).Count() != boundary.Parameters.Count)
            return "CFG ordered input ports are not unique.";
        if (options.OrderedOutputs.Any(output => allValueTypes.ContainsKey(output.DriveNodeId)))
            return "Output drive ID collides with a BIR value ID.";
        return null;
    }

    private static BehavioralFunctionHwirMaterializationResult MaterializeAcyclicCfg(
        BehavioralFunctionBoundary boundary, BehavioralFunctionHwirMaterializationOptions options)
    {
        if (!TryGetTopologicalCfg(boundary.Body, out IReadOnlyList<BehavioralFunctionBodyBlock> orderedBlocks,
                out Dictionary<string, string[]> predecessors, out string? refusal))
            return BehavioralFunctionHwirMaterializationResult.Refuse(refusal ?? "CFG is not acyclic.");

        List<HwPortContract> ports = new List<HwPortContract>(boundary.Parameters.Count + boundary.Results.Count);
        for (int i = 0; i < boundary.Parameters.Count; i++)
            ports.Add(new HwPortContract(options.OrderedInputPorts[i], HwPortDirection.Input,
                ToHwirType(boundary.Parameters[i].Type)));
        foreach (BehavioralHwirOutputBinding output in options.OrderedOutputs)
            ports.Add(new HwPortContract(output.PortName, HwPortDirection.Output, output.Type));

        List<HwNode> nodes = new List<HwNode>();
        Dictionary<string, string> signalByValue = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, BehavioralScalarType> typeByValue = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        HashSet<string> reserved = ports.Select(port => port.Name).ToHashSet(StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in orderedBlocks)
        {
            foreach (BehavioralInstruction instruction in block.Instructions)
                reserved.Add(instruction.Result);
            foreach (BehavioralBlockArgument argument in boundary.Body.BlockArguments
                         .Where(argument => argument.BlockId == block.Id))
                reserved.Add(argument.Id);
        }
        foreach (BehavioralHwirOutputBinding output in options.OrderedOutputs)
            reserved.Add(output.DriveNodeId);
        int generatedOrdinal = 0;
        string GeneratedId(string role)
        {
            string id;
            do id = "__cfg_" + role + "_" + generatedOrdinal++;
            while (!reserved.Add(id));
            return id;
        }
        HwSourceOrigin? OriginFor(string value) => orderedBlocks.SelectMany(block => block.Instructions)
            .FirstOrDefault(instruction => instruction.Result == value) is { } instruction
            ? SourceOrigin(options, instruction.Origin) : options.SourceOrigin;
        string AddBooleanOperation(string opcode, params string[] operands)
        {
            string id = GeneratedId(opcode);
            nodes.Add(new HwOperationNode(id, opcode, operands, new HwBitVectorType(1),
                HwOverflowMode.Wrap, HwFaultSemantics.None, options.SourceOrigin));
            return id;
        }

        Dictionary<string, int> blockOrder = orderedBlocks.Select((block, ordinal) => (block.Id, ordinal))
            .ToDictionary(item => item.Id, item => item.ordinal, StringComparer.Ordinal);
        Dictionary<(string From, string To), string> edgeGuard = new Dictionary<(string From, string To), string>();
        List<(string Guard, string[] Values, string[] OriginValues)> returnValues = new List<(string Guard, string[] Values, string[] OriginValues)>();

        foreach (BehavioralFunctionBodyBlock block in orderedBlocks)
        {
            string guard;
            if (block.Id == boundary.Body.EntryBlock)
            {
                guard = GeneratedId("true");
                nodes.Add(new HwConstantNode(guard, new HwBitVectorType(1), "1", options.SourceOrigin));
            }
            else
            {
                string[] incoming = predecessors[block.Id].OrderBy(id => blockOrder[id])
                    .Select(id => edgeGuard[(id, block.Id)]).ToArray();
                guard = incoming.Length == 1 ? incoming[0] : incoming.Aggregate((left, right) =>
                    AddBooleanOperation("or", left, right));
            }
            string[] orderedPreds = predecessors[block.Id].OrderBy(id => blockOrder[id]).ToArray();
            foreach (BehavioralBlockArgument argument in boundary.Body.BlockArguments
                         .Where(argument => argument.BlockId == block.Id))
            {
                (string Guard, string Value)[] incoming = orderedPreds.Select(predecessor =>
                    (Guard: edgeGuard[(predecessor, block.Id)],
                        Value: signalByValue[argument.IncomingByPredecessor[predecessor]])).ToArray();
                string selected = incoming[0].Value;
                for (int index = 1; index < incoming.Length; index++)
                {
                    string muxId = index == incoming.Length - 1 ? argument.Id : GeneratedId("phi_mux");
                    nodes.Add(SelectNode(options.Toolchain.HardwareLanguageProfile == "hwp-scalar-v1",
                        muxId, incoming[index].Guard, incoming[index].Value, selected,
                        ToHwirType(argument.Type), options.SourceOrigin));
                    selected = muxId;
                }
                signalByValue.Add(argument.Id, selected);
                typeByValue.Add(argument.Id, argument.Type);
            }

            foreach (BehavioralInstruction instruction in block.Instructions)
                EmitInstruction(instruction, options, nodes, signalByValue, typeByValue, reserved);

            switch (block.TerminatorKind)
            {
                case BehavioralTerminatorKind.Branch:
                    edgeGuard.Add((block.Id, block.TrueTarget!), guard);
                    break;
                case BehavioralTerminatorKind.ConditionalBranch:
                {
                    string condition = signalByValue[block.Condition!];
                    string negated = AddBooleanOperation("not", condition);
                    edgeGuard.Add((block.Id, block.TrueTarget!), AddBooleanOperation("and", guard, condition));
                    edgeGuard.Add((block.Id, block.FalseTarget!), AddBooleanOperation("and", guard, negated));
                    break;
                }
                case BehavioralTerminatorKind.Return:
                    returnValues.Add((guard, block.ReturnValues.Select(value => signalByValue[value]).ToArray(),
                        block.ReturnValues.ToArray()));
                    break;
            }
        }

        for (int resultOrdinal = 0; resultOrdinal < options.OrderedOutputs.Count; resultOrdinal++)
        {
            BehavioralHwirOutputBinding output = options.OrderedOutputs[resultOrdinal];
            string selectedReturn = returnValues[0].Values[resultOrdinal];
            for (int index = 1; index < returnValues.Count; index++)
            {
                string muxId = GeneratedId("return_mux");
                nodes.Add(SelectNode(options.Toolchain.HardwareLanguageProfile == "hwp-scalar-v1",
                    muxId, returnValues[index].Guard, returnValues[index].Values[resultOrdinal],
                    selectedReturn, output.Type, OriginFor(returnValues[index].OriginValues[resultOrdinal])));
                selectedReturn = muxId;
            }
            nodes.Add(new HwOutputDriveNode(output.DriveNodeId, output.PortName, selectedReturn,
                OriginFor(returnValues[0].OriginValues[resultOrdinal])));
        }

        HwHardwareContract contract = new HwHardwareContract(options.SemanticId, HwModuleKind.Combinational, ports,
            options.Timing, Overflow: options.ContractOverflow!.Value,
            Faults: options.ContractFaults!.Value);
        HwModule module = new(options.ModuleId, options.ModuleName, ports, nodes, [], contract,
            options.SourceOrigin);
        HwDesign design = new(SchemaVersion, options.ModuleId, [module], options.Toolchain,
            options.Evidence);
        return new BehavioralFunctionHwirMaterializationResult(design, null);
    }

    // The production scalar validator and CIRCT lowerer accept the operation form of mux.
    // Keep the structural mux form for profiles with a separate graph contract.
    private static HwNode SelectNode(bool scalar, string id, string condition, string yes, string no,
        HwBitVectorType type, HwSourceOrigin? origin) => scalar
        ? new HwOperationNode(id, "mux", [condition, yes, no], type, Origin: origin)
        : new HwMuxNode(id, condition, yes, no, type, origin);

    private static bool CommonOptionsValid(BehavioralFunctionBoundary boundary,
        BehavioralFunctionHwirMaterializationOptions options, out string? refusal)
    {
        refusal = null;
        if (string.IsNullOrWhiteSpace(options.ModuleId) || string.IsNullOrWhiteSpace(options.ModuleName) ||
            string.IsNullOrWhiteSpace(options.SemanticId) || options.ContractOverflow != HwOverflowMode.Wrap ||
            options.ContractFaults != HwFaultSemantics.None || options.Timing is null ||
            options.Timing.LatencyCycles < 0 || options.Timing.InitiationInterval < 1 ||
            options.SourceOrigin is null || !IsSha256(options.SourceOrigin.IdentityDigest) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Repository) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Commit) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Path) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Assembly) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Type) ||
            string.IsNullOrWhiteSpace(options.SourceOrigin.Member) || options.Toolchain is null ||
            string.IsNullOrWhiteSpace(options.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(options.Toolchain.LanguageVersion) ||
            string.IsNullOrWhiteSpace(options.Toolchain.HardwareLanguageProfile) ||
            string.IsNullOrWhiteSpace(options.Toolchain.BackendId) || options.Evidence is null ||
            options.OrderedInputPorts is null || options.OrderedOutputs is null ||
            options.OperationMeanings is null)
        {
            refusal = "Module identity, timing, source/toolchain identity, evidence, and semantic policies must be explicit.";
            return false;
        }
        if (options.OrderedInputPorts.Count != boundary.Parameters.Count ||
            options.OrderedInputPorts.Any(string.IsNullOrWhiteSpace) ||
            options.OrderedInputPorts.Distinct(StringComparer.Ordinal).Count() != options.OrderedInputPorts.Count ||
            options.OrderedOutputs.Count != boundary.Results.Count ||
            options.OrderedOutputs.Select((output, ordinal) => output.ResultOrdinal == ordinal &&
                output.ResultName == boundary.Results[ordinal].Name &&
                output.Type == ToHwirType(boundary.Results[ordinal].Type) &&
                !string.IsNullOrWhiteSpace(output.PortName) &&
                !string.IsNullOrWhiteSpace(output.DriveNodeId)).Any(valid => !valid) ||
            options.OrderedOutputs.Select(output => output.DriveNodeId).Distinct(StringComparer.Ordinal).Count() !=
                options.OrderedOutputs.Count)
        {
            refusal = "CFG needs ordered formal ports and exactly one explicit result/output binding.";
            return false;
        }
        string[] portNames = options.OrderedInputPorts.Concat(options.OrderedOutputs.Select(output => output.PortName)).ToArray();
        if (portNames.Distinct(StringComparer.Ordinal).Count() != portNames.Length ||
            !Enum.IsDefined(options.ContractOverflow!.Value) || !Enum.IsDefined(options.ContractFaults!.Value))
        {
            refusal = "CFG port names or module arithmetic/fault policies are unsupported.";
            return false;
        }
        return true;
    }

    private static bool TryGetTopologicalCfg(BehavioralFunctionBody body,
        out IReadOnlyList<BehavioralFunctionBodyBlock> orderedBlocks,
        out Dictionary<string, string[]> predecessors, out string? refusal)
    {
        orderedBlocks = [];
        Dictionary<string, string[]> predecessorMap = new Dictionary<string, string[]>(StringComparer.Ordinal);
        predecessors = predecessorMap;
        refusal = null;
        if (body.Blocks.Count < 2 || string.IsNullOrWhiteSpace(body.EntryBlock) ||
            body.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)) ||
            body.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != body.Blocks.Count)
        {
            refusal = "CFG must contain uniquely identified blocks and at least one control-flow edge.";
            return false;
        }
        Dictionary<string, BehavioralFunctionBodyBlock> byId = body.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        if (!byId.ContainsKey(body.EntryBlock))
        {
            refusal = "CFG entry block does not exist.";
            return false;
        }
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
            predecessorMap.Add(block.Id, []);
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
        {
            IEnumerable<string> targets = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch when block.Condition is null && block.TrueTarget is not null &&
                    block.FalseTarget is null => [block.TrueTarget],
                BehavioralTerminatorKind.ConditionalBranch when block.Condition is not null &&
                    block.TrueTarget is not null && block.FalseTarget is not null &&
                    block.TrueTarget != block.FalseTarget => [block.TrueTarget, block.FalseTarget],
                BehavioralTerminatorKind.Return when block.Condition is null && block.TrueTarget is null &&
                    block.FalseTarget is null => [],
                _ => null!
            };
            if (targets is null)
            {
                refusal = "CFG terminator has missing or contradictory branch/return fields.";
                return false;
            }
            foreach (string target in targets)
            {
                if (!byId.ContainsKey(target))
                {
                    refusal = "CFG branch target does not exist.";
                    return false;
                }
                predecessorMap[target] = predecessorMap[target].Append(block.Id)
                    .Distinct(StringComparer.Ordinal).ToArray();
            }
        }
        if (predecessorMap[body.EntryBlock].Length != 0 || body.Blocks.Any(block => block.Id != body.EntryBlock &&
                predecessorMap[block.Id].Length == 0))
        {
            refusal = "CFG entry/predecessor topology is malformed or contains an unreachable root.";
            return false;
        }
        Dictionary<string, int> remaining = body.Blocks.ToDictionary(block => block.Id, block => predecessorMap[block.Id].Length,
            StringComparer.Ordinal);
        Queue<BehavioralFunctionBodyBlock> queue = new Queue<BehavioralFunctionBodyBlock>();
        queue.Enqueue(byId[body.EntryBlock]);
        List<BehavioralFunctionBodyBlock> sorted = new List<BehavioralFunctionBodyBlock>(body.Blocks.Count);
        while (queue.TryDequeue(out BehavioralFunctionBodyBlock? block))
        {
            sorted.Add(block);
            string[] targets = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => [block.TrueTarget!],
                BehavioralTerminatorKind.ConditionalBranch => [block.TrueTarget!, block.FalseTarget!],
                _ => []
            };
            foreach (string target in targets)
                if (--remaining[target] == 0)
                    queue.Enqueue(byId[target]);
        }
        if (sorted.Count != body.Blocks.Count)
        {
            refusal = "CFG contains a loop/backedge or unreachable block; only reachable acyclic CFGs are supported.";
            return false;
        }
        orderedBlocks = sorted;
        return true;
    }

    private static bool ValidateInstruction(BehavioralInstruction instruction,
        IReadOnlyDictionary<string, BehavioralScalarType> availableValues)
    {
        BehavioralScalarType[] operands = instruction.Operands.Select(operand => availableValues[operand]).ToArray();
        return BehavioralScalarOperationRules.IsExecutableInstruction(instruction, operands);
    }

    internal static void EmitInstruction(BehavioralInstruction instruction,
        BehavioralFunctionHwirMaterializationOptions options,
        List<HwNode> nodes,
        Dictionary<string, string> signalByValue,
        Dictionary<string, BehavioralScalarType> typeByValue,
        HashSet<string> reservedNodeIds)
    {
        switch (instruction.Opcode)
        {
            case BehavioralOpcode.Argument:
                signalByValue.Add(instruction.Result,
                    options.OrderedInputPorts[instruction.ArgumentOrdinal!.Value]);
                typeByValue.Add(instruction.Result, instruction.Type);
                return;
            case BehavioralOpcode.Constant:
            {
                HwBitVectorType resultType = ToHwirType(instruction.Type);
                BigInteger raw = instruction.ConstantBits!.Value;
                BigInteger modulus = BigInteger.One << resultType.Width;
                BigInteger normalized = ((raw % modulus) + modulus) % modulus;
                nodes.Add(new HwConstantNode(instruction.Result, resultType,
                    ToBitPattern(normalized, resultType.Width),
                    SourceOrigin(options, instruction.Origin)));
                signalByValue.Add(instruction.Result, instruction.Result);
                typeByValue.Add(instruction.Result, instruction.Type);
                return;
            }
            case BehavioralOpcode.Copy:
            case BehavioralOpcode.UnaryPlus:
                signalByValue.Add(instruction.Result, signalByValue[instruction.Operands[0]]);
                typeByValue.Add(instruction.Result, instruction.Type);
                return;
            default:
                EmitOperation(instruction, options.OperationMeanings[instruction.Result], options,
                    nodes, signalByValue, typeByValue, reservedNodeIds);
                return;
        }
    }

    private static void EmitOperation(BehavioralInstruction instruction,
        BehavioralHwirOperationMeaning meaning,
        BehavioralFunctionHwirMaterializationOptions options,
        List<HwNode> nodes,
        Dictionary<string, string> signalByValue,
        Dictionary<string, BehavioralScalarType> typeByValue,
        HashSet<string> reservedNodeIds)
    {
        string[] operands = instruction.Operands.Select(operand => signalByValue[operand]).ToArray();
        BehavioralScalarType[] operandTypes = instruction.Operands.Select(operand => typeByValue[operand]).ToArray();
        HwBitVectorType outputType = ToHwirType(instruction.Type);
        HwSourceOrigin? origin = SourceOrigin(options, instruction.Origin);
        HwOverflowMode overflow = meaning.Overflow!.Value;
        HwFaultSemantics faults = meaning.Faults!.Value;

        HwOperationNode Operation(string id, string opcode, IReadOnlyList<string> args, HwBitVectorType resultType) =>
            new(id, opcode, args, resultType, overflow, faults, origin);

        void Add(HwNode node) => nodes.Add(node);
        string resultSignal = instruction.Result;
        switch (instruction.Opcode)
        {
            case BehavioralOpcode.Convert:
            {
                BehavioralConversionKind conversion = instruction.ConversionKind!.Value;
                string opcode = conversion switch
                {
                    BehavioralConversionKind.SignExtend => "sext",
                    BehavioralConversionKind.ZeroExtend => "zext",
                    BehavioralConversionKind.Truncate => "trunc",
                    BehavioralConversionKind.Reinterpret => "bitcast",
                    _ => throw new InvalidOperationException("Unsupported conversion reached the emitter.")
                };
                HwBitVectorType conversionType = outputType;
                if (NeedsSignednessBridge(instruction, operandTypes[0]))
                {
                    bool sourceSigned = operandTypes[0].IsSigned;
                    conversionType = new HwBitVectorType(outputType.Width,
                        sourceSigned ? HwSignedness.Signed : HwSignedness.Unsigned);
                    string convertedId = AllocateSafeId(reservedNodeIds, instruction.Result + "_converted");
                    Add(Operation(convertedId, opcode, operands, conversionType));
                    Add(Operation(resultSignal, "bitcast", [convertedId], outputType));
                }
                else
                    Add(Operation(resultSignal, opcode, operands, conversionType));
                break;
            }
            case BehavioralOpcode.Add:
            case BehavioralOpcode.Subtract:
            case BehavioralOpcode.Multiply:
            case BehavioralOpcode.BitwiseAnd:
            case BehavioralOpcode.BitwiseOr:
            case BehavioralOpcode.BitwiseXor:
            {
                string opcode = instruction.Opcode switch
                {
                    BehavioralOpcode.Add => "add",
                    BehavioralOpcode.Subtract => "sub",
                    BehavioralOpcode.Multiply => "mul",
                    BehavioralOpcode.BitwiseAnd => "and",
                    BehavioralOpcode.BitwiseOr => "or",
                    BehavioralOpcode.BitwiseXor => "xor",
                    _ => throw new InvalidOperationException("Unsupported binary opcode reached the emitter.")
                };
                Add(Operation(resultSignal, opcode, operands, outputType));
                break;
            }
            case BehavioralOpcode.Equal:
            case BehavioralOpcode.NotEqual:
            case BehavioralOpcode.LessThan:
            case BehavioralOpcode.LessThanOrEqual:
            case BehavioralOpcode.GreaterThan:
            case BehavioralOpcode.GreaterThanOrEqual:
            {
                string opcode = instruction.Opcode is BehavioralOpcode.Equal or BehavioralOpcode.NotEqual
                    ? "eq" : operandTypes[0].IsSigned ? "lt_signed" : "lt_unsigned";
                IReadOnlyList<string> compareOperands = instruction.Opcode is
                    BehavioralOpcode.GreaterThan or BehavioralOpcode.LessThanOrEqual
                    ? [operands[1], operands[0]] : operands;
                bool invert = instruction.Opcode is BehavioralOpcode.NotEqual or
                    BehavioralOpcode.LessThanOrEqual or BehavioralOpcode.GreaterThanOrEqual;
                if (invert)
                {
                    string compareId = AllocateSafeId(reservedNodeIds, resultSignal + "_compare");
                    Add(Operation(compareId, opcode, compareOperands, outputType));
                    Add(Operation(resultSignal, "not", [compareId], outputType));
                }
                else
                    Add(Operation(resultSignal, opcode, compareOperands, outputType));
                break;
            }
            case BehavioralOpcode.ShiftLeft:
            case BehavioralOpcode.ShiftRight:
            {
                int width = outputType.Width;
                HwBitVectorType unsignedType = new(width, HwSignedness.Unsigned);
                HwBitVectorType unsignedCount32 = new(32, HwSignedness.Unsigned);
                string opcode = instruction.Opcode == BehavioralOpcode.ShiftLeft
                    ? width == 32 ? "shl32_mask5" : "shl64_mask6"
                    : operandTypes[0].IsSigned
                        ? width == 32 ? "ashr32_mask5" : "ashr64_mask6"
                        : width == 32 ? "lshr32_mask5" : "lshr64_mask6";
                string lhs = operands[0];
                if (operandTypes[0].IsSigned)
                {
                    lhs = AllocateSafeId(reservedNodeIds, resultSignal + "_lhs_bits");
                    Add(Operation(lhs, "bitcast", [operands[0]], unsignedType));
                }

                string rhs = AllocateSafeId(reservedNodeIds, resultSignal + "_rhs_bits");
                Add(Operation(rhs, "bitcast", [operands[1]], unsignedCount32));
                if (width == 64)
                {
                    string extendedCount = AllocateSafeId(reservedNodeIds, resultSignal + "_rhs_extended");
                    Add(Operation(extendedCount, "zext", [rhs], unsignedType));
                    rhs = extendedCount;
                }

                string shifted = outputType.Signedness == HwSignedness.Signed
                    ? AllocateSafeId(reservedNodeIds, resultSignal + "_shifted_bits") : resultSignal;
                Add(Operation(shifted, opcode, [lhs, rhs], unsignedType));
                if (outputType.Signedness == HwSignedness.Signed)
                    Add(Operation(resultSignal, "bitcast", [shifted], outputType));
                break;
            }
            case BehavioralOpcode.OnesComplement:
            case BehavioralOpcode.LogicalNot:
                Add(Operation(resultSignal, "not", operands, outputType));
                break;
            case BehavioralOpcode.Select:
                Add(Operation(resultSignal, "mux", operands, outputType));
                break;
            case BehavioralOpcode.RomRead:
            {
                BigInteger mask = (BigInteger.One << outputType.Width) - 1;
                Add(new HwRomReadNode(resultSignal, operands[0], outputType,
                    instruction.RomWords.Select(word => ToBitPattern(word & mask, outputType.Width)).ToImmutableArray(),
                    origin));
                break;
            }
            case BehavioralOpcode.Negate:
            {
                string zeroId = AllocateSafeId(reservedNodeIds, resultSignal + "_zero");
                Add(new HwConstantNode(zeroId, outputType, new string('0', outputType.Width), origin));
                Add(Operation(resultSignal, "sub", [zeroId, operands[0]], outputType));
                break;
            }
            default:
                throw new InvalidOperationException("Unsupported BIR opcode reached the materializer: " + instruction.Opcode);
        }

        signalByValue.Add(instruction.Result, resultSignal);
        typeByValue.Add(instruction.Result, instruction.Type);
    }

    private static string AllocateSafeId(HashSet<string> reservedNodeIds, string preferred)
    {
        if (reservedNodeIds.Add(preferred))
            return preferred;
        for (int suffix = 1; ; suffix++)
        {
            string candidate = preferred + "_" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (reservedNodeIds.Add(candidate))
                return candidate;
        }
    }

    private static bool NeedsSignednessBridge(BehavioralInstruction instruction,
        BehavioralScalarType source) => instruction.ConversionKind is
            BehavioralConversionKind.SignExtend or BehavioralConversionKind.ZeroExtend &&
        source.IsSigned != instruction.Type.IsSigned;

    private static bool IsSupportedScalarType(BehavioralScalarType type) =>
        type is not null && ToHwirTypeOrNull(type) is not null;

    private static bool IsBoolean(BehavioralScalarType type) =>
        type.IsBoolean && type.Width == 1 && !type.IsSigned;

    private static HwBitVectorType ToHwirType(BehavioralScalarType type) =>
        ToHwirTypeOrNull(type) ?? throw new InvalidDataException("Unsupported Behavioral scalar type.");

    private static HwBitVectorType? ToHwirTypeOrNull(BehavioralScalarType type)
    {
        return BehavioralScalarTypeRules.IsCanonical(type)
            ? new HwBitVectorType(type.Width, type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned)
            : null;
    }

    private static string ToBitPattern(BigInteger bits, int width)
    {
        char[] chars = new char[width];
        for (int bit = width - 1, index = 0; bit >= 0; bit--, index++)
            chars[index] = (bits & (BigInteger.One << bit)) == BigInteger.Zero ? '0' : '1';
        return new string(chars);
    }

    private static HwSourceOrigin SourceOrigin(BehavioralFunctionHwirMaterializationOptions options,
        BehavioralOrigin? location) =>
        location is null ? options.SourceOrigin : options.ResolveOrigin is not null
            ? options.ResolveOrigin(location)
            : options.SourceOrigin with
        {
            Path = location.Path,
            SpanStart = location.Start,
            SpanLength = location.Length
        };

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
