using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Reconstructs the induction argument from SSA, independently of source syntax.
/// Called after TransactionMemoryVersions.Check. Removing the unique latch edge leaves
/// increasing block ordinals, so each of at most bound+1 segments visits each block once.</summary>
internal static class TransactionLoopBound
{
    internal static RamLoopBound Derive(BehavioralFunctionBoundary boundary, string pin, int? maximum)
    {
        static InvalidDataException Invalid() => new("Transaction BIR does not establish the declared loop bound.");
        var body = boundary.Body;
        if (body.Blocks.Count is < 2 or > 64 || body.Blocks[0].Id != body.EntryBlock)
            throw Invalid();
        var blocks = body.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var phases = body.Blocks.Select((b, i) => new RamControlPhase(b.Id, i + 1, b.TrueTarget, b.FalseTarget))
            .ToDictionary(p => p.Block, StringComparer.Ordinal);
        var predecessors = blocks.Keys.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal));
        var back = new List<(string From, string To)>();
        int returns = 0;
        foreach (var b in body.Blocks)
        {
            switch (b.TerminatorKind)
            {
                case BehavioralTerminatorKind.Return when b.TrueTarget is null && b.FalseTarget is null:
                    returns++;
                    break;
                case BehavioralTerminatorKind.Branch when b.TrueTarget is not null && b.FalseTarget is null:
                case BehavioralTerminatorKind.ConditionalBranch when b.TrueTarget is not null &&
                    b.FalseTarget is not null && b.TrueTarget != b.FalseTarget:
                    break;
                default: throw Invalid();
            }
            foreach (string next in new[] { b.TrueTarget, b.FalseTarget }.OfType<string>())
            {
                if (!predecessors.TryGetValue(next, out var incoming) || !incoming.Add(b.Id)) throw Invalid();
                if (phases[next].Phase <= phases[b.Id].Phase) back.Add((b.Id, next));
            }
        }
        if (returns != 1 || back is not [var edge] || edge.To == body.EntryBlock ||
            predecessors[edge.To].Count != 2 || predecessors.Any(p => p.Key != body.EntryBlock && p.Value.Count == 0))
            throw Invalid();
        string preheader = predecessors[edge.To].Single(id => id != edge.From);
        var header = blocks[edge.To];
        var latch = blocks[edge.From];
        if (header.TerminatorKind != BehavioralTerminatorKind.ConditionalBranch ||
            header.TrueTarget is null || header.FalseTarget is null || latch.TerminatorKind != BehavioralTerminatorKind.Branch)
            throw Invalid();

        // Every path to the latch must first take the true comparison edge.
        var reachable = new HashSet<string>(StringComparer.Ordinal) { body.EntryBlock };
        foreach (var block in body.Blocks)
        {
            if (!reachable.Contains(block.Id)) continue;
            if (block.Id == latch.Id) throw Invalid();
            if (block.Id != header.Id && block.TrueTarget is { } yes) reachable.Add(yes);
            if (block.FalseTarget is { } no) reachable.Add(no);
        }
        if (!reachable.Contains(header.Id)) throw Invalid();

        BehavioralInstruction Definition(BehavioralFunctionBodyBlock block, string id) =>
            block.Instructions.SingleOrDefault(i => i.Result == id) ?? throw Invalid();
        var comparison = Definition(header, header.Condition ?? throw Invalid());
        if (comparison.Opcode is not (BehavioralOpcode.LessThan or BehavioralOpcode.LessThanOrEqual or
                BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual) || comparison.Operands is not [var left, var right] ||
            !comparison.Type.IsBoolean || comparison.Type.Width != 1 ||
            comparison.Type.ClrType is not ("bool" or "global::System.Boolean")) throw Invalid();
        if (comparison.Opcode is BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual)
            (left, right) = (right, left);
        var arguments = body.BlockArguments.ToDictionary(p => (p.BlockId, p.Id));
        bool descending = !arguments.ContainsKey((header.Id, left));
        if (descending) (left, right) = (right, left);
        if (!arguments.TryGetValue((header.Id, left), out var induction) ||
            induction.Type is not { Width: 32, IsSigned: true } ||
            induction.Type.ClrType is not ("int" or "global::System.Int32") ||
            !predecessors[header.Id].SetEquals(induction.IncomingByPredecessor.Keys)) throw Invalid();
        var initial = Definition(blocks[preheader], induction.IncomingByPredecessor[preheader]);
        var increment = Definition(latch, induction.IncomingByPredecessor[latch.Id]);
        if (initial.Opcode != BehavioralOpcode.Constant || initial.ConstantBits is not { } start ||
            start < 0 || start > RamLoopBound.IterationLimit ||
            initial.Type != induction.Type || initial.EffectOrder is null ||
            increment.Opcode != (descending ? BehavioralOpcode.Subtract : BehavioralOpcode.Add) || increment.Type != induction.Type ||
            increment.Operands is not [var carried, var oneId]) throw Invalid();
        var one = Definition(latch, oneId);
        if (one.Opcode != BehavioralOpcode.Constant || one.ConstantBits is not { } stride ||
            stride < 1 || stride > RamLoopBound.IterationLimit ||
            one.Type != induction.Type || increment.EffectOrder is null || one.EffectOrder is null ||
            one.EffectOrder >= increment.EffectOrder)
            throw Invalid();

        // Prove that the increment consumes the unchanged induction value on every path.
        var seen = new HashSet<(string, string)>();
        void CheckCarry(string block, string id, string expected)
        {
            if (block == header.Id)
            {
                if (id != expected) throw Invalid();
                return;
            }
            if (!seen.Add((block, id))) return;
            if (!arguments.TryGetValue((block, id), out var phi) || phi.Type != induction.Type ||
                phi.IncomingByPredecessor.Count == 0 ||
                !predecessors[block].SetEquals(phi.IncomingByPredecessor.Keys)) throw Invalid();
            foreach (var incoming in phi.IncomingByPredecessor) CheckCarry(incoming.Key, incoming.Value, expected);
        }
        CheckCarry(latch.Id, carried, induction.Id);
        var owner = header;
        if (arguments.TryGetValue((header.Id, right), out var invariant))
        {
            if (invariant.Type != induction.Type ||
                !predecessors[header.Id].SetEquals(invariant.IncomingByPredecessor.Keys)) throw Invalid();
            seen.Clear();
            CheckCarry(latch.Id, invariant.IncomingByPredecessor[latch.Id], invariant.Id);
            var pending = new Stack<(string Block, string Value)>();
            pending.Push((preheader, invariant.IncomingByPredecessor[preheader]));
            seen.Clear();
            (string Block, string Value)? origin = null;
            while (pending.TryPop(out var item))
            {
                if (!seen.Add(item)) continue;
                if (!arguments.TryGetValue(item, out var forwarding))
                {
                    if (origin is { } prior && prior != item) throw Invalid();
                    origin = item;
                    continue;
                }
                if (forwarding.Type != induction.Type || predecessors[item.Block].Count == 0 ||
                    !predecessors[item.Block].SetEquals(forwarding.IncomingByPredecessor.Keys)) throw Invalid();
                foreach (var (pred, value) in forwarding.IncomingByPredecessor)
                {
                    if (phases[pred].Phase >= phases[item.Block].Phase) throw Invalid();
                    pending.Push((pred, value));
                }
            }
            if (origin is not { } sourceValue) throw Invalid();
            owner = blocks[sourceValue.Block];
            right = sourceValue.Value;
        }
        var bound = Definition(owner, right);
        if (bound.Type != induction.Type || comparison.EffectOrder is null || bound.EffectOrder is null ||
            owner == header && bound.EffectOrder >= comparison.EffectOrder) throw Invalid();
        int? input = null;
        int iterations;
        if (bound.Opcode == BehavioralOpcode.Constant && bound.ConstantBits is { } bits && bits <= RamLoopBound.IterationLimit)
            iterations = (int)bits;
        else if (bound is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.ZeroExtend,
                     Operands: [var source] } && Definition(owner, source) is { Opcode: BehavioralOpcode.Argument,
                     ArgumentOrdinal: int ordinal, Type: { Width: 8, IsSigned: false } } argument &&
                 (uint)ordinal < (uint)boundary.Parameters.Count &&
                 boundary.Parameters[ordinal].Ordinal == ordinal && boundary.Parameters[ordinal].Type == argument.Type)
        {
            input = ordinal;
            iterations = byte.MaxValue;
        }
        else if (bound is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.SignExtend,
                     Operands: [var signedSource] } && Definition(owner, signedSource) is
                     { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int signedOrdinal,
                       Type: { Width: 8, IsSigned: true } } signedArgument &&
                 (uint)signedOrdinal < (uint)boundary.Parameters.Count &&
                 boundary.Parameters[signedOrdinal].Ordinal == signedOrdinal &&
                 boundary.Parameters[signedOrdinal].Type == signedArgument.Type)
        {
            input = signedOrdinal;
            iterations = sbyte.MaxValue;
        }
        else if (bound is { Opcode: BehavioralOpcode.BitwiseAnd, Operands: [var first, var second] })
        {
            var masked = Definition(owner, first);
            var literal = Definition(owner, second);
            if (masked.Opcode == BehavioralOpcode.Constant) (masked, literal) = (literal, masked);
            if (masked.Type != induction.Type) throw Invalid();
            if (masked is { Opcode: BehavioralOpcode.Convert, Operands: [var operand] })
            {
                var narrow = Definition(owner, operand);
                if (narrow.Type.Width != 8 || masked.ConversionKind != (narrow.Type.IsSigned
                        ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend))
                    throw Invalid();
                masked = narrow;
            }
            if (masked is not { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int parameter } ||
                (uint)parameter >= (uint)boundary.Parameters.Count ||
                boundary.Parameters[parameter].Ordinal != parameter || boundary.Parameters[parameter].Type != masked.Type ||
                literal is not { Opcode: BehavioralOpcode.Constant, ConstantBits: { } mask } ||
                literal.Type != induction.Type || mask < 0 || mask > RamLoopBound.IterationLimit) throw Invalid();
            input = parameter;
            iterations = (int)mask;
        }
        else throw Invalid();
        if (descending && (owner != header || bound.Opcode != BehavioralOpcode.Constant)) throw Invalid();
        var range = RamInductionRange.FromComparison((int)start, descending ? -(int)stride : (int)stride, iterations,
            comparison.Opcode is BehavioralOpcode.LessThanOrEqual or BehavioralOpcode.GreaterThanOrEqual);
        iterations = range.Trips(blocks.Count);
        if (iterations == 0) throw Invalid();
        int derivedMaximum = RamLoopBound.EdgeCeiling(iterations, blocks.Count);
        if (maximum is not null && maximum != derivedMaximum) throw Invalid();

        var banks = boundary.MemoryTargets.Select(t =>
        {
            var phi = boundary.MemoryPhis.SingleOrDefault(p => p.BlockId == header.Id && p.TargetId == t.Id)
                ?? throw Invalid();
            var effects = boundary.MemoryOperations.Where(e => e.TargetId == t.Id);
            return new RamLoopBank(t.Id, phi.OutputVersion, phi.IncomingByPredecessor[preheader],
                phi.IncomingByPredecessor[latch.Id], effects.OfType<BehavioralMemoryReadOperation>().Count(),
                effects.OfType<BehavioralMemoryWriteOperation>().Count());
        });
        return new(pin, body.EntryBlock, header.Id, latch.Id, preheader, induction.Id, initial.Result,
            increment.Result, comparison.Result, input, iterations, derivedMaximum,
            [.. body.Blocks.Select(b => phases[b.Id])], [.. banks])
            { Induction = start == 0 && range.Stride == 1 ? null : range };
    }
}
