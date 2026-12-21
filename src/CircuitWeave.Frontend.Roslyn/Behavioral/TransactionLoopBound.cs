using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Reconstructs the induction argument from SSA, independently of source syntax.
/// Called after TransactionMemoryVersions.Check. Removing the latch edges leaves
/// increasing block ordinals, so each of at most bound+1 segments visits each block once.</summary>
internal static class TransactionLoopBound
{
    internal static RamLoopBound Derive(BehavioralFunctionBoundary boundary, string pin, int? maximum)
    {
        static InvalidDataException Invalid() => new("Transaction BIR does not establish the declared loop bound.");
        BehavioralFunctionBody body = boundary.Body;
        if (body.Blocks.Count is < 2 or > 64 || body.Blocks[0].Id != body.EntryBlock)
            throw Invalid();
        Dictionary<string, BehavioralFunctionBodyBlock> blocks = body.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        ImmutableArray<RamControlPhase> orderedPhases = body.Blocks.Select((b, i) => new RamControlPhase(b.Id, i + 1, b.TrueTarget, b.FalseTarget))
            .ToImmutableArray();
        Dictionary<string, RamControlPhase> phases = orderedPhases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> predecessors = blocks.Keys.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal));
        List<(string From, string To)> back = new List<(string From, string To)>();
        int returns = 0;
        foreach (BehavioralFunctionBodyBlock b in body.Blocks)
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
                if (!predecessors.TryGetValue(next, out HashSet<string>? incoming) || !incoming.Add(b.Id)) throw Invalid();
                if (phases[next].Phase <= phases[b.Id].Phase) back.Add((b.Id, next));
            }
        }
        if (returns != 1 || back.Count == 0 || back.Any(e => e.From == e.To || e.To == body.EntryBlock) ||
            predecessors.Any(p => p.Key != body.EntryBlock && p.Value.Count == 0)) throw Invalid();
        IGrouping<string, (string From, string To)>[] groups = back.GroupBy(e => e.To).OrderBy(g => phases[g.Key].Phase).ToArray();
        RamLoopBound Prove(List<(string From, string To)> back)
        {
            if (predecessors[back[0].To].Except(back.Select(e => e.From)).Count() != 1) throw Invalid();
            BehavioralFunctionBodyBlock[] latches = back.Select(e => blocks[e.From]).OrderBy(b => phases[b.Id].Phase).ToArray();
            string preheader = predecessors[back[0].To].Single(id => !latches.Any(l => l.Id == id));
            BehavioralFunctionBodyBlock header = blocks[back[0].To];
            BehavioralFunctionBodyBlock latch = latches[0];
            if (header.TerminatorKind != BehavioralTerminatorKind.ConditionalBranch ||
                header.TrueTarget is null || header.FalseTarget is null)
                throw Invalid();

            // The comparison true edge must dominate all latches, including nested paths.
            HashSet<string> reachable = new HashSet<string>();
            Stack<string> pendingBlocks = new Stack<string>();
            pendingBlocks.Push(body.EntryBlock);
            while (pendingBlocks.TryPop(out string? id))
            {
                if (!reachable.Add(id)) continue;
                if (latches.Any(l => l.Id == id)) throw Invalid();
                BehavioralFunctionBodyBlock block = blocks[id];
                if (id != header.Id && block.TrueTarget is {} yes) pendingBlocks.Push(yes);
                if (block.FalseTarget is {} no) pendingBlocks.Push(no);
            }
            if (!reachable.Contains(header.Id)) throw Invalid();

            BehavioralInstruction Definition(BehavioralFunctionBodyBlock block, string id) =>
                block.Instructions.SingleOrDefault(i => i.Result == id) ?? throw Invalid();
            BehavioralInstruction comparison = Definition(header, header.Condition ?? throw Invalid());
            if (comparison.Opcode is not (BehavioralOpcode.LessThan or BehavioralOpcode.LessThanOrEqual or
                    BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual) || comparison.Operands is not [var left, var right] ||
                !comparison.Type.IsBoolean || comparison.Type.Width != 1 ||
                comparison.Type.ClrType is not ("bool" or "global::System.Boolean")) throw Invalid();
            if (comparison.Opcode is BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual)
                (left, right) = (right, left);
            Dictionary<(string BlockId, string Id), BehavioralBlockArgument> arguments = body.BlockArguments.ToDictionary(p => (p.BlockId, p.Id));
            bool descending = !arguments.ContainsKey((header.Id, left));
            if (descending) (left, right) = (right, left);
            if (!arguments.TryGetValue((header.Id, left), out BehavioralBlockArgument? induction) ||
                induction.Type is not { Width: 32, IsSigned: true } ||
                induction.Type.ClrType is not ("int" or "global::System.Int32") ||
                !predecessors[header.Id].SetEquals(induction.IncomingByPredecessor.Keys)) throw Invalid();
            BehavioralInstruction initial = Definition(blocks[preheader], induction.IncomingByPredecessor[preheader]);
            BehavioralInstruction increment = Definition(latch, induction.IncomingByPredecessor[latch.Id]);
            if (initial.Opcode != BehavioralOpcode.Constant || initial.ConstantBits is not { } start ||
                start < 0 || start > RamLoopBound.IterationLimit ||
                initial.Type != induction.Type || initial.EffectOrder is null ||
                increment.Opcode != (descending ? BehavioralOpcode.Subtract : BehavioralOpcode.Add) || increment.Type != induction.Type ||
                increment.Operands is not [var carried, var oneId]) throw Invalid();
            BehavioralInstruction one = Definition(latch, oneId);
            if (one.Opcode != BehavioralOpcode.Constant || one.ConstantBits is not { } stride ||
                stride < 1 || stride > RamLoopBound.IterationLimit ||
                one.Type != induction.Type || increment.EffectOrder is null || one.EffectOrder is null ||
                one.EffectOrder >= increment.EffectOrder)
                throw Invalid();

            // Prove that the increment consumes the unchanged induction value on every path.
            HashSet<(string, string)> seen = new HashSet<(string, string)>();
            void CheckCarry(string block, string id, string expected)
            {
                if (block == header.Id)
                {
                    if (id != expected) throw Invalid();
                    return;
                }
                if (!seen.Add((block, id))) return;
                if (!arguments.TryGetValue((block, id), out BehavioralBlockArgument? phi) || phi.Type != induction.Type ||
                    phi.IncomingByPredecessor.Count == 0 ||
                    !predecessors[block].SetEquals(phi.IncomingByPredecessor.Keys)) throw Invalid();
                foreach (KeyValuePair<string, string> incoming in phi.IncomingByPredecessor) CheckCarry(incoming.Key, incoming.Value, expected);
            }
            foreach (BehavioralFunctionBodyBlock? edgeLatch in latches)
            {
                BehavioralInstruction step = Definition(edgeLatch, induction.IncomingByPredecessor[edgeLatch.Id]);
                if (step.Opcode != increment.Opcode || step.Type != induction.Type ||
                    step.Operands is not [var prior, var amount] || step.EffectOrder is null) throw Invalid();
                BehavioralInstruction constant = Definition(edgeLatch, amount);
                if (constant.Opcode != BehavioralOpcode.Constant || constant.ConstantBits != stride ||
                    constant.Type != induction.Type || constant.EffectOrder is null ||
                    constant.EffectOrder >= step.EffectOrder) throw Invalid();
                seen.Clear();
                CheckCarry(edgeLatch.Id, prior, induction.Id);
            }
            BehavioralFunctionBodyBlock owner = header;
            if (arguments.TryGetValue((header.Id, right), out BehavioralBlockArgument? invariant))
            {
                if (invariant.Type != induction.Type ||
                    !predecessors[header.Id].SetEquals(invariant.IncomingByPredecessor.Keys)) throw Invalid();
                seen.Clear();
                foreach (BehavioralFunctionBodyBlock? edgeLatch in latches)
                {
                    seen.Clear();
                    CheckCarry(edgeLatch.Id, invariant.IncomingByPredecessor[edgeLatch.Id], invariant.Id);
                }
                Stack<(string Block, string Value)> pending = new Stack<(string Block, string Value)>();
                pending.Push((preheader, invariant.IncomingByPredecessor[preheader]));
                seen.Clear();
                (string Block, string Value)? origin = null;
                while (pending.TryPop(out (string Block, string Value) item))
                {
                    if (!seen.Add(item)) continue;
                    if (!arguments.TryGetValue(item, out BehavioralBlockArgument? forwarding))
                    {
                        if (origin is { } prior && prior != item) throw Invalid();
                        origin = item;
                        continue;
                    }
                    if (forwarding.Type != induction.Type || predecessors[item.Block].Count == 0 ||
                        !predecessors[item.Block].SetEquals(forwarding.IncomingByPredecessor.Keys)) throw Invalid();
                    foreach ((string? pred, string? value) in forwarding.IncomingByPredecessor)
                    {
                        // Follow outer-loop phis too. The visited pair set terminates cycles;
                        // every non-phi path must still reach the same definition.
                        pending.Push((pred, value));
                    }
                }
                if (origin is not { } sourceValue) throw Invalid();
                owner = blocks[sourceValue.Block];
                right = sourceValue.Value;
            }
            BehavioralInstruction bound = Definition(owner, right);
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
                BehavioralInstruction masked = Definition(owner, first);
                BehavioralInstruction literal = Definition(owner, second);
                if (masked.Opcode == BehavioralOpcode.Constant) (masked, literal) = (literal, masked);
                if (masked.Type != induction.Type) throw Invalid();
                if (masked is { Opcode: BehavioralOpcode.Convert, Operands: [var operand] })
                {
                    BehavioralInstruction narrow = Definition(owner, operand);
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
            RamInductionRange range = RamInductionRange.FromComparison((int)start, descending ? -(int)stride : (int)stride, iterations,
                comparison.Opcode is BehavioralOpcode.LessThanOrEqual or BehavioralOpcode.GreaterThanOrEqual);
            iterations = range.Trips(blocks.Count);
            if (iterations == 0) throw Invalid();
            int derivedMaximum = RamLoopBound.EdgeCeiling(iterations, blocks.Count);

            Dictionary<string, BehavioralMemoryPhi> bankPhis = new Dictionary<string, BehavioralMemoryPhi>(StringComparer.Ordinal);
            foreach (BehavioralMemoryPhi? phi in boundary.MemoryPhis.Where(phi => phi.BlockId == header.Id))
                if (!predecessors[header.Id].SetEquals(phi.IncomingByPredecessor.Keys) ||
                    !bankPhis.TryAdd(phi.TargetId, phi))
                    throw Invalid();
            if (bankPhis.Count != boundary.MemoryTargets.Count)
                throw Invalid();
            ImmutableArray<RamLoopBank> banks = boundary.MemoryTargets.Select(t =>
            {
                if (!bankPhis.TryGetValue(t.Id, out BehavioralMemoryPhi? phi)) throw Invalid();
                IEnumerable<BehavioralMemoryOperation> effects = boundary.MemoryOperations.Where(e => e.TargetId == t.Id);
                // Multi-latch transactions carry the selected predecessor's exact
                // memory version in RamLatchBinding. Keep the legacy summary field
                // aligned with the first deterministic latch for older readers.
                return new RamLoopBank(t.Id, phi.OutputVersion, phi.IncomingByPredecessor[preheader],
                    phi.IncomingByPredecessor[latch.Id], effects.OfType<BehavioralMemoryReadOperation>().Count(),
                    effects.OfType<BehavioralMemoryWriteOperation>().Count());
            }).ToImmutableArray();
            ImmutableArray<RamLatchBinding> bindings = latches.Length == 1 ? default :
                [.. latches.Select(from => new RamLatchBinding(from.Id, induction.IncomingByPredecessor[from.Id],
                    [.. boundary.MemoryTargets.Select(t => bankPhis[t.Id].IncomingByPredecessor[from.Id])]))];
            return new(pin, body.EntryBlock, header.Id, latch.Id, preheader, induction.Id, initial.Result,
                increment.Result, comparison.Result, input, iterations, derivedMaximum,
                orderedPhases, banks)
                { Induction = start == 0 && range.Stride == 1 ? null : range, LatchBindings = bindings };
        }
        RamLoopBound[] proofs = groups.Select(g => Prove(g.ToList())).ToArray();
        long extent = 1;
        foreach (RamLoopBound? proof in proofs)
        {
            extent = checked(extent * (proof.MaximumIterations + 1L));
            if (extent > RamLoopBound.LogicalEdgeLimit) throw Invalid();
        }
        int ceiling = RamLoopBound.EdgeCeiling((int)extent - 1, blocks.Count);
        if (maximum is not null && maximum != ceiling) throw Invalid();
        return proofs[0] with { MaximumEnabledEdges = ceiling,
            NestedLoops = proofs.Length == 1 ? default : [.. proofs.Skip(1)] };
    }
}
