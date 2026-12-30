namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    /// <summary>Re-establish address safety from the executable SSA, including restored payloads.
    /// Must contains guaranteed one-bits, May contains possible one-bits. No path predicates are assumed.</summary>
    internal static IReadOnlyDictionary<string, TransactionAddressRange> CheckTransactionAddresses(BehavioralFunctionBoundary function, CancellationToken token)
    {
        Dictionary<string, BehavioralScalarType> types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        Dictionary<string, ulong> constants = new Dictionary<string, ulong>(StringComparer.Ordinal);
        Dictionary<string, (uint Must, uint May)> masks = new(StringComparer.Ordinal);
        Dictionary<string, List<string>> dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Dictionary<string, (BehavioralOpcode? Op, string[] Inputs, int Shift)> equations = new(StringComparer.Ordinal);
        Dictionary<string, (string Source, uint Lane)> nonnegativeAdds = new(StringComparer.Ordinal);
        Dictionary<string, (string Block, BehavioralInstruction Instruction)> definitions =
            new(StringComparer.Ordinal);
        Queue<string> pending = new Queue<string>();
        HashSet<string> queued = new HashSet<string>(StringComparer.Ordinal);
        void Schedule(string id)
        {
            if (queued.Add(id)) pending.Enqueue(id);
        }
        void Equation(string id, BehavioralOpcode? op, string[] inputs, int shift = 0)
        {
            if (inputs.Length == 0) throw new InvalidDataException("Empty address SSA definition.");
            equations.Add(id, (op, inputs, shift));
            foreach (string input in inputs)
            {
                if (!dependents.TryGetValue(input, out List<string>? users)) dependents.Add(input, users = []);
                users.Add(id);
            }
            Schedule(id);
        }
        bool TryGetNonnegativeAdd(string first, string second, out string source, out uint lane)
        {
            source = null!;
            lane = 0;
            if (constants.TryGetValue(second, out ulong secondBits) && secondBits <= int.MaxValue &&
                types.TryGetValue(first, out BehavioralScalarType firstType) && firstType is { Width: 32, IsSigned: true })
            {
                source = first;
                lane = (uint)secondBits;
                return true;
            }
            if (constants.TryGetValue(first, out ulong firstBits) && firstBits <= int.MaxValue &&
                types.TryGetValue(second, out BehavioralScalarType secondType) && secondType is { Width: 32, IsSigned: true })
            {
                source = second;
                lane = (uint)firstBits;
                return true;
            }
            return false;
        }

        Dictionary<string, (string Counter, long Scale, long Offset)> affineSteps = new(StringComparer.Ordinal);
        foreach (BehavioralReadState? read in function.StateCommits.SelectMany(c => c.Reads))
        {
            types.Add(read.Value, read.Type);
            if (read.Type is { Width: 32, IsSigned: true }) masks.Add(read.Value, (0, uint.MaxValue));
        }
        foreach (BehavioralBlockArgument phi in function.Body.BlockArguments)
        {
            types.Add(phi.Id, phi.Type);
            if (phi.Type.Width == 32)
                Equation(phi.Id, null, [.. phi.IncomingByPredecessor.Values]);
        }
        Dictionary<string, BehavioralMemoryRegionTarget> targets = function.MemoryTargets.ToDictionary(t => t.Id, StringComparer.Ordinal);
        foreach (BehavioralMemoryReadOperation read in function.MemoryOperations.OfType<BehavioralMemoryReadOperation>())
        {
            BehavioralScalarType elementType = targets[read.TargetId].ElementType;
            types.Add(read.ResultValueId, elementType);
            if (!elementType.IsSigned && elementType.Width < 32)
                masks.Add(read.ResultValueId, (0, (uint)Mask(elementType.Width)));
        }
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        foreach (BehavioralInstruction? instruction in block.Instructions.OrderBy(i => i.EffectOrder))
        {
            token.ThrowIfCancellationRequested();
            string id = instruction.Result;
            definitions.Add(id, (block.Id, instruction));
            types.Add(id, instruction.Type);
            IReadOnlyList<string> operands = instruction.Operands;
            // Use the same wrap, conversion and shift semantics as reference execution for
            // folded source masks such as (1 << 3) - 1, including their older checkpoints.
            if (instruction.Opcode == BehavioralOpcode.Constant && instruction.ConstantBits is { } bits &&
                bits >= 0 && bits <= Mask(instruction.Type.Width))
                constants.Add(id, (ulong)bits);
            else if (operands.Count != 0 && instruction.Opcode != BehavioralOpcode.RomRead &&
                operands.All(constants.ContainsKey))
                constants.Add(id, EvaluateOperation(instruction, i => constants[operands[i]], types));

            if (instruction.Type.Width != 32) continue;
            if (instruction.Type.IsSigned && operands.Count == 1 &&
                instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus)
                affineSteps.Add(id, (operands[0], 1, 0));
            else if (instruction.Type.IsSigned && operands.Count == 2 &&
                instruction.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply)
            {
                if (constants.TryGetValue(operands[1], out ulong right))
                {
                    long value = unchecked((int)right);
                    if (instruction.Opcode == BehavioralOpcode.Multiply)
                    {
                        if (value != 0) affineSteps.Add(id, (operands[0], value, 0));
                    }
                    else affineSteps.Add(id, (operands[0], 1, instruction.Opcode == BehavioralOpcode.Add ? value : -value));
                }
                else if (constants.TryGetValue(operands[0], out ulong left))
                {
                    long value = unchecked((int)left);
                    if (instruction.Opcode == BehavioralOpcode.Add) affineSteps.Add(id, (operands[1], 1, value));
                    else if (instruction.Opcode == BehavioralOpcode.Subtract) affineSteps.Add(id, (operands[1], -1, value));
                    else if (instruction.Opcode == BehavioralOpcode.Multiply && value != 0)
                        affineSteps.Add(id, (operands[1], value, 0));
                }
            }
            if (constants.TryGetValue(id, out ulong constant)) masks.Add(id, ((uint)constant, (uint)constant));
            else if (instruction.Type is { Width: 32, IsSigned: true } &&
                     instruction.Opcode == BehavioralOpcode.Add && operands.Count == 2 &&
                     TryGetNonnegativeAdd(operands[0], operands[1], out string source, out uint lane))
            {
                // A constant lane preserves the source's bounded nonnegative domain only
                // when the sum cannot wrap the signed Int32 range. The May mask covers
                // every bit through that upper bound; Must stays empty.
                nonnegativeAdds.Add(id, (source, lane));
                if (!dependents.TryGetValue(source, out List<string>? users)) dependents.Add(source, users = []);
                users.Add(id);
                Schedule(id);
            }
            else if (instruction.Opcode is BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or
                     BehavioralOpcode.BitwiseXor && operands.Count == 2)
                Equation(id, instruction.Opcode, [.. operands]);
            else if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus ||
                     instruction is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.ZeroExtend } ||
                     instruction is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Reinterpret })
                Equation(id, instruction.Opcode, [operands[0]]);
            else if (instruction.Opcode == BehavioralOpcode.ShiftRight && !instruction.Type.IsSigned &&
                     constants.TryGetValue(operands[1], out ulong count))
                Equation(id, instruction.Opcode, [operands[0]], (int)(count & 31));
            else if (instruction.Opcode == BehavioralOpcode.Select)
                Equation(id, null, [operands[1], operands[2]]);
            else masks.Add(id, (0, uint.MaxValue));
        }

        // May grows and Must shrinks. A phi can be seeded by its preheader before
        // the latch is known. Any unseeded component remains unavailable and is refused.
        int budget = 2_000_000;
        while (pending.TryDequeue(out string? id))
        {
            token.ThrowIfCancellationRequested();
            queued.Remove(id);
            if (nonnegativeAdds.TryGetValue(id, out var add))
            {
                budget--;
                if (budget < 0) throw new InvalidDataException("Address SSA exceeded its analysis budget.");
                if (!masks.TryGetValue(add.Source, out var sourceBits)) continue;
                (uint Must, uint May) bounded = (0, uint.MaxValue);
                if ((sourceBits.May & 0x80000000u) == 0 &&
                    sourceBits.May <= (uint)int.MaxValue - add.Lane)
                {
                    uint upper = sourceBits.May + add.Lane;
                    uint may = 0;
                    for (uint remaining = upper; remaining != 0; remaining >>= 1) may = (may << 1) | 1;
                    bounded = (0, may);
                }
                if (masks.TryGetValue(id, out var previous) && previous == bounded) continue;
                masks[id] = bounded;
                if (dependents.TryGetValue(id, out List<string>? addUsers))
                    foreach (string user in addUsers) Schedule(user);
                continue;
            }
            var (op, inputs, shift) = equations[id];
            budget -= inputs.Length;
            if (budget < 0) throw new InvalidDataException("Address SSA exceeded its analysis budget.");
            // A join unions possible bits and intersects guaranteed bits. For a
            // computation wait for every operand before using any guaranteed bit.
            (uint Must, uint May)? result = null;
            foreach (string input in inputs)
            {
                if (!masks.TryGetValue(input, out var bits))
                {
                    if (op is not null) { result = null; break; }
                    continue;
                }
                if (result is not { } prior) { result = bits; continue; }
                result = op switch
                {
                    BehavioralOpcode.BitwiseAnd => (prior.Must & bits.Must, prior.May & bits.May),
                    BehavioralOpcode.BitwiseOr => (prior.Must | bits.Must, prior.May | bits.May),
                    BehavioralOpcode.BitwiseXor => (0u, prior.May | bits.May),
                    _ => (prior.Must & bits.Must, prior.May | bits.May)
                };
            }
            if (result is not { } value) continue;
            value = (value.Must >> shift, value.May >> shift);
            if (masks.TryGetValue(id, out var old) && value == old) continue;
            masks[id] = value;
            if (dependents.TryGetValue(id, out List<string>? users))
                foreach (string user in users) Schedule(user);
        }
        if (dependents.Keys.Any(input => !masks.ContainsKey(input)))
            throw new InvalidDataException("Unresolved transaction address SSA input.");
        RamLoopBound? root = null;
        Dictionary<string, HashSet<string>> excluded = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        Dictionary<string, BehavioralBlockArgument>? arguments = null;
        Dictionary<string, HashSet<string>> predecessors = function.Body.Blocks.ToDictionary(
            block => block.Id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        foreach (string target in new[] { block.TrueTarget, block.FalseTarget }.OfType<string>())
            predecessors[target].Add(block.Id);
        bool MatchesCounter(RamLoopBound loop, string block, string id, string expectedPhi, int beforeOrder = int.MaxValue)
        {
            arguments ??= function.Body.BlockArguments.ToDictionary(p => p.Id, StringComparer.Ordinal);
            if (!excluded.TryGetValue(loop.Header, out HashSet<string>? forbidden))
            {
                // Remove the true edge. All blocks still reachable may see the final i == bound.
                excluded.Add(loop.Header, forbidden = new(StringComparer.Ordinal));
                Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
                Stack<string> pending = new Stack<string>();
                pending.Push(loop.Entry);
                while (pending.TryPop(out string? current))
                {
                    if (!forbidden.Add(current)) continue;
                    RamControlPhase p = phases[current];
                    if (p.Block != loop.Header && p.TrueTarget is { } yes) pending.Push(yes);
                    if (p.FalseTarget is { } no) pending.Push(no);
                }
            }
            if (forbidden.Contains(block)) return false;
            HashSet<(string Block, string Value)> seen = new();
            Stack<(string Block, string Value, int Before)> copies = new();
            copies.Push((block, id, beforeOrder));
            bool reachesCounter = false;
            while (copies.TryPop(out var copy))
            {
                token.ThrowIfCancellationRequested();
                if (copy.Block == loop.Header)
                {
                    if (copy.Value != expectedPhi) return false;
                    reachesCounter = true;
                    continue;
                }
                if (forbidden.Contains(copy.Block)) return false;
                if (definitions.TryGetValue(copy.Value, out var definition))
                {
                    if (definition.Block != copy.Block ||
                        definition.Instruction.Type is not { Width: 32, IsSigned: true } ||
                        definition.Instruction.EffectOrder is not int order || order >= copy.Before ||
                        definition.Instruction.Opcode is not (BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus) ||
                        definition.Instruction.Operands is not [var source]) return false;
                    copies.Push((copy.Block, source, order));
                    continue;
                }
                if (!seen.Add((copy.Block, copy.Value))) continue;
                if (!arguments.TryGetValue(copy.Value, out BehavioralBlockArgument? phi) ||
                    phi.BlockId != copy.Block || phi.Type is not { Width: 32, IsSigned: true } ||
                    phi.IncomingByPredecessor.Count == 0 ||
                    !predecessors.TryGetValue(copy.Block, out var incomingBlocks) ||
                    !incomingBlocks.SetEquals(phi.IncomingByPredecessor.Keys)) return false;
                foreach (var incoming in phi.IncomingByPredecessor)
                    copies.Push((incoming.Key, incoming.Value, int.MaxValue));
            }
            return reachesCounter;
        }

        bool TryProgression(RamLoopBound loop, string block, string id,
            out string phiId, out long start, out long step, out long? secondSeed, out long? tailFirst,
            int beforeOrder = int.MaxValue)
        {
            phiId = loop.InductionPhi;
            start = loop.Induction?.Start ?? 0;
            step = loop.Induction?.Stride ?? 1;
            secondSeed = null;
            tailFirst = null;
            if (MatchesCounter(loop, block, id, phiId, beforeOrder)) return true;
            if (root is null || !root.NestedLoops.IsDefault || arguments is null) return false;
            string[] latches = loop.Latches.ToArray();
            if (latches.Length == 0 || !predecessors.TryGetValue(loop.Header, out var headerIncoming) ||
                !headerIncoming.SetEquals(latches.Append(loop.Preheader))) return false;
            Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
            if (latches.Any(latch => !phases.TryGetValue(latch, out var phase) ||
                phase.TrueTarget != loop.Header || phase.FalseTarget is not null)) return false;
            foreach (BehavioralBlockArgument candidate in arguments.Values.Where(arg => arg.BlockId == loop.Header))
            {
                token.ThrowIfCancellationRequested();
                if (!MatchesCounter(loop, block, id, candidate.Id, beforeOrder)) continue;
                // Cache only within this chain so an earlier proof cannot bypass the depth limit.
                if (!TrySecondary(candidate, out long originStart, out long originStep, out long? originSecondSeed,
                        out long? originTailFirst,
                        new(StringComparer.Ordinal), new(StringComparer.Ordinal), 0)) return false;
                // Both progressions use this loop's iteration domain.
                phiId = loop.InductionPhi;
                start = originStart;
                step = originStep;
                secondSeed = originSecondSeed;
                tailFirst = originTailFirst;
                return true;
            }
            return false;

            bool TrySecondary(BehavioralBlockArgument candidate, out long initialValue, out long delta,
                out long? affineSecondSeed, out long? affineTailFirst,
                HashSet<string> active,
                Dictionary<string, (long Start, long Step, long? SecondSeed, long? TailFirst)> cache, int depth)
            {
                initialValue = delta = 0;
                affineSecondSeed = null;
                affineTailFirst = null;
                if (depth >= 8) return false;
                if (cache.TryGetValue(candidate.Id, out var cached))
                {
                    (initialValue, delta, affineSecondSeed, affineTailFirst) = cached;
                    return true;
                }
                if (!active.Add(candidate.Id)) return false;
                if (candidate.Type is not { Width: 32, IsSigned: true } ||
                    !candidate.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(headerIncoming) ||
                    !candidate.IncomingByPredecessor.TryGetValue(loop.Preheader, out string? initialId) ||
                    !definitions.TryGetValue(initialId, out var initial) || initial.Block != loop.Preheader ||
                    initial.Instruction.Opcode != BehavioralOpcode.Constant ||
                    initial.Instruction.Type is not { Width: 32, IsSigned: true } ||
                    initial.Instruction.ConstantBits is not { } initialBits || initialBits < 0 || initialBits > uint.MaxValue ||
                    initial.Instruction.EffectOrder is null) return false;

                long? commonDelta = null;
                long? commonSecondSeed = null;
                long? commonTailFirst = null;
                ImmutableArray<(long Scale, long Offset)>? commonTransform = null;
                string? commonSource = null;
                bool selfRecurrence = false;
                foreach (string latchBlock in latches)
                {
                    token.ThrowIfCancellationRequested();
                    if (!candidate.IncomingByPredecessor.TryGetValue(latchBlock, out string? updateId)) return false;
                    BehavioralBlockArgument? SourcePhi(string operand, int before) =>
                        arguments.Values.FirstOrDefault(arg => arg.Id != candidate.Id && arg.BlockId == loop.Header &&
                            MatchesCounter(loop, latchBlock, operand, arg.Id, before));

                    if (SourcePhi(updateId, int.MaxValue) is { } direct)
                    {
                        if (!AcceptTransform(direct, ImmutableArray<(BehavioralOpcode, int, bool)>.Empty)) return false;
                        continue;
                    }
                    if (!definitions.TryGetValue(updateId, out var update) || update.Block != latchBlock ||
                        update.Instruction.Type is not { Width: 32, IsSigned: true } ||
                        update.Instruction.Opcode is not (BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply) ||
                        update.Instruction.EffectOrder is not int updateOrder ||
                        update.Instruction.Operands is not [var left, var right]) return false;

                    bool Constant(string operand, int producerOrder, out long value)
                    {
                        value = 0;
                        int before = producerOrder;
                        bool negate = false;
                        HashSet<string> visited = new(StringComparer.Ordinal);
                        while (visited.Add(operand) && definitions.TryGetValue(operand, out var definition) &&
                               definition.Block == latchBlock && definition.Instruction.EffectOrder is int order && order < before &&
                               definition.Instruction.Type is { Width: 32, IsSigned: true })
                        {
                            token.ThrowIfCancellationRequested();
                            if (definition.Instruction.Opcode == BehavioralOpcode.Constant &&
                                definition.Instruction.ConstantBits is { } bits && bits >= 0 && bits <= uint.MaxValue)
                            {
                                value = unchecked((int)(uint)bits);
                                if (negate) value = unchecked(-(int)value);
                                return true;
                            }
                            if (definition.Instruction.Opcode is not (BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus or BehavioralOpcode.Negate) ||
                                definition.Instruction.Operands is not [var source]) return false;
                            if (definition.Instruction.Opcode == BehavioralOpcode.Negate) negate = !negate;
                            operand = source;
                            before = order;
                        }
                        return false;
                    }

                    bool TryReadTransform(string operand, int before, out BehavioralBlockArgument? dependency,
                        out ImmutableArray<(long Scale, long Offset)> operations)
                    {
                        dependency = null;
                        operations = ImmutableArray<(long, long)>.Empty;
                        BehavioralBlockArgument? foundDependency = null;
                        ImmutableArray<(long, long)> foundOperations = ImmutableArray<(long, long)>.Empty;
                        HashSet<string> visited = new(StringComparer.Ordinal);
                        int visitedDefinitions = 0;
                        bool Visit(string id, int limit)
                        {
                            if (SourcePhi(id, limit) is { } phi)
                            { foundDependency = phi; return true; }
                            if (!visited.Add(id) || ++visitedDefinitions > 32 || !definitions.TryGetValue(id, out var definition) ||
                                definition.Block != latchBlock || definition.Instruction.EffectOrder is not int order || order >= limit ||
                                definition.Instruction.Type is not { Width: 32, IsSigned: true }) return false;
                            BehavioralInstruction instruction = definition.Instruction;
                            if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus &&
                                instruction.Operands is [var copied]) return Visit(copied, order);
                            if (instruction.Opcode is not (BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply) ||
                                instruction.Operands is not [var left, var right]) return false;
                            bool leftConstant = Constant(left, order, out long leftValue);
                            bool rightConstant = Constant(right, order, out long rightValue);
                            if (leftConstant == rightConstant) return false;
                            string child = leftConstant ? right : left;
                            int constant = (int)(leftConstant ? leftValue : rightValue);
                            if ((leftConstant ? leftValue : rightValue) is < int.MinValue or > int.MaxValue ||
                                (instruction.Opcode == BehavioralOpcode.Multiply && constant == 0) || foundOperations.Length >= 8 ||
                                !Visit(child, order)) return false;
                            (long stageScale, long stageOffset) = instruction.Opcode switch
                            {
                                BehavioralOpcode.Add => (1, constant),
                                BehavioralOpcode.Subtract when leftConstant => (-1, constant),
                                BehavioralOpcode.Subtract => (1, -(long)constant),
                                _ => (constant, 0)
                            };
                            foundOperations = foundOperations.Add((stageScale, stageOffset));
                            return true;
                        }
                        if (!Visit(operand, before) || foundDependency is null || foundOperations.Length is < 1 or > 8) return false;
                        dependency = foundDependency;
                        operations = foundOperations;
                        return true;
                    }
                    bool AcceptTransform(BehavioralBlockArgument dependency,
                        ImmutableArray<(long Scale, long Offset)> operations)
                    {
                        if (selfRecurrence || operations.Length > 8) return false;
                        if ((commonTransform is { } priorTransform && !priorTransform.SequenceEqual(operations)) ||
                            (commonSource is not null && commonSource != dependency.Id)) return false;
                        commonTransform = operations;
                        commonSource = dependency.Id;
                        long sourceStart = loop.Induction?.Start ?? 0;
                        long sourceStep = loop.Induction?.Stride ?? 1;
                        long? sourceSecondSeed = null;
                        long? sourceTail = null;
                        if (dependency.Id != loop.InductionPhi &&
                            !TrySecondary(dependency, out sourceStart, out sourceStep, out sourceSecondSeed,
                                out sourceTail, active, cache, depth + 1))
                            return false;
                        // A two-prefix source would need a third exceptional destination value.
                        if (sourceSecondSeed is not null) return false;
                        Int128 scale = 1;
                        foreach (var operation in operations)
                        {
                            if (operation.Opcode == BehavioralOpcode.Multiply) scale *= operation.Constant;
                            else if (operation.Opcode == BehavioralOpcode.Subtract && operation.ConstantLeft) scale = -scale;
                            if (scale < -(Int128)uint.MaxValue || scale > uint.MaxValue) return false;
                        }
                        Int128 wideDelta = scale * sourceStep;
                        if (wideDelta < -(long)uint.MaxValue || wideDelta > uint.MaxValue) return false;
                        bool TryApply(long source, out long value)
                        {
                            Int128 current = source;
                            foreach (var operation in operations)
                            {
                                current = operation.Opcode switch
                                {
                                    BehavioralOpcode.Add => current + operation.Constant,
                                    BehavioralOpcode.Subtract => operation.ConstantLeft ? operation.Constant - current : current - operation.Constant,
                                    _ => current * operation.Constant
                                };
                                if (current < int.MinValue || current > int.MaxValue) { value = 0; return false; }
                            }
                            value = (long)current;
                            return true;
                        }
                        long seed = unchecked((int)(uint)initialBits);
                        if (!TryApply(sourceStart, out long candidateSecond)) return false;
                        Int128 mappedPrefix = (Int128)candidateSecond - wideDelta;
                        long candidateTail;
                        if (sourceTail is long exceptionalSource)
                        {
                            if (!TryApply(exceptionalSource, out candidateTail)) return false;
                        }
                        else if (loop.MaximumIterations > 1)
                        {
                            if (!TryApply(sourceStart + sourceStep, out candidateTail)) return false;
                        }
                        else candidateTail = candidateSecond;
                        if (loop.MaximumIterations > 1 && sourceTail is not null)
                        {
                            if (commonSecondSeed is long priorSecond && priorSecond != candidateSecond) return false;
                            if (commonTailFirst is long priorTail && priorTail != candidateTail) return false;
                            commonSecondSeed = candidateSecond;
                            commonTailFirst = candidateTail;
                        }
                        else if (loop.MaximumIterations > 1 && mappedPrefix != seed)
                        {
                            if (commonTailFirst is long priorTail && priorTail != candidateSecond) return false;
                            commonTailFirst = candidateSecond;
                        }
                        long lastSource = sourceStart + (long)Math.Max(0, loop.MaximumIterations - 1) * sourceStep;
                        if (sourceTail is long sourceTripOne && loop.MaximumIterations > 1)
                            lastSource = sourceTripOne + (long)(loop.MaximumIterations - 2) * sourceStep;
                        if (loop.MaximumIterations > 2)
                        {
                            long penultimateSource = sourceTail is long exceptionalPenultimate
                                ? exceptionalPenultimate + (long)(loop.MaximumIterations - 3) * sourceStep
                                : sourceStart + (long)(loop.MaximumIterations - 2) * sourceStep;
                            if (!TryApply(penultimateSource, out _)) return false;
                        }
                        if (!TryApply(lastSource, out _)) return false;
                        long transformedDelta = (long)wideDelta;
                        if (commonDelta is long priorDelta && priorDelta != transformedDelta) return false;
                        commonDelta = transformedDelta;
                        return true;
                    }
                    bool constantLeft = Constant(left, updateOrder, out long leftAmount);
                    bool constantRight = Constant(right, updateOrder, out long rightAmount);
                    bool selfLeft = MatchesCounter(loop, latchBlock, left, candidate.Id, updateOrder);
                    bool selfRight = MatchesCounter(loop, latchBlock, right, candidate.Id, updateOrder);
                    if (update.Instruction.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract &&
                        (selfLeft && constantRight || update.Instruction.Opcode == BehavioralOpcode.Add && selfRight && constantLeft))
                    {
                        if (commonTransform is not null || selfRecurrence && commonSource is not null) return false;
                        long amount = selfLeft ? rightAmount : leftAmount;
                        long offset = update.Instruction.Opcode == BehavioralOpcode.Subtract ? -amount : amount;
                        selfRecurrence = true;
                        if (commonDelta is long prior && prior != offset) return false;
                        commonDelta = offset;
                        continue;
                    }
                    if (!TryReadTransform(updateId, int.MaxValue, out BehavioralBlockArgument? dependency,
                            out var operations) || !AcceptTransform(dependency!, operations)) return false;
                }

                if (commonDelta is not long provenDelta) return false;
                delta = provenDelta;
                initialValue = unchecked((int)(uint)initialBits);
                affineSecondSeed = commonSecondSeed;
                affineTailFirst = commonTailFirst;
                // For a self recurrence the final latch value is not otherwise sampled.
                // Transformed recurrences checked their exact last update in AcceptTransform.
                if (selfRecurrence)
                {
                    long finalValue = initialValue + (long)loop.MaximumIterations * delta;
                    if (finalValue < int.MinValue || finalValue > int.MaxValue) return false;
                }
                active.Remove(candidate.Id);
                cache[candidate.Id] = (initialValue, delta, affineSecondSeed, affineTailFirst);
                return true;
            }
        }
        bool TryComposite(RamLoopBound loop, string block, string address, int useOrder,
            out long first, out long last, out long? secondSeed, out long? tailFirst)
        {
            first = last = 0;
            secondSeed = null;
            tailFirst = null;
            if (root is null || !root.NestedLoops.IsDefault || loop.MaximumIterations <= 0) return false;
            Dictionary<(string Id, int Before), (bool Varies, long Seed, long First, long Second, long Last, int Prefix)?> memo = new();
            int budget = 256;
            (bool Varies, long Seed, long First, long Second, long Last, int Prefix)? Visit(string id, int before, int depth)
            {
                token.ThrowIfCancellationRequested();
                if (depth >= 32 || --budget < 0) return null;
                var key = (id, before);
                if (memo.TryGetValue(key, out var cached)) return cached;
                (bool Varies, long Seed, long First, long Second, long Last, int Prefix)? result = null;
                if (definitions.TryGetValue(id, out var definition) && definition.Block == block)
                {
                    BehavioralInstruction instruction = definition.Instruction;
                    if (instruction.Type is not { Width: 32, IsSigned: true } ||
                        instruction.EffectOrder is not int order || order >= before) return null;
                    if (instruction.Opcode == BehavioralOpcode.Constant &&
                        instruction.ConstantBits is { } bits && bits >= 0 && bits <= uint.MaxValue)
                    {
                        long value = unchecked((int)(uint)bits);
                        result = (false, value, value, value, value, 0);
                    }
                    else if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus &&
                             instruction.Operands is [var source])
                        result = Visit(source, order, depth + 1);
                    else if (instruction.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply &&
                             instruction.Operands is [var left, var right] &&
                             Visit(left, order, depth + 1) is { } a &&
                             Visit(right, order, depth + 1) is { } b)
                    {
                        if (instruction.Opcode == BehavioralOpcode.Multiply && a.Varies && b.Varies) return null;
                        long x = instruction.Opcode switch
                        {
                            BehavioralOpcode.Add => a.First + b.First,
                            BehavioralOpcode.Subtract => a.First - b.First,
                            _ => a.First * b.First
                        };
                        long z = instruction.Opcode switch
                        {
                            BehavioralOpcode.Add => a.Second + b.Second,
                            BehavioralOpcode.Subtract => a.Second - b.Second,
                            _ => a.Second * b.Second
                        };
                        long y = instruction.Opcode switch
                        {
                            BehavioralOpcode.Add => a.Last + b.Last,
                            BehavioralOpcode.Subtract => a.Last - b.Last,
                            _ => a.Last * b.Last
                        };
                        long seed = instruction.Opcode switch
                        {
                            BehavioralOpcode.Add => a.Seed + b.Seed,
                            BehavioralOpcode.Subtract => a.Seed - b.Seed,
                            _ => a.Seed * b.Seed
                        };
                        bool varies = a.Varies || b.Varies;
                        int prefix = Math.Max(a.Varies ? a.Prefix : 0, b.Varies ? b.Prefix : 0);
                        bool inRange = seed >= int.MinValue && seed <= int.MaxValue &&
                            (loop.MaximumIterations <= 1 || (x >= int.MinValue && x <= int.MaxValue)) &&
                            (loop.MaximumIterations <= 2 || (z >= int.MinValue && z <= int.MaxValue)) &&
                            y >= int.MinValue && y <= int.MaxValue;
                        if (inRange) result = (varies, seed, x, z, y, prefix);
                    }
                }
                else if (TryProgression(loop, block, id, out _, out long start, out long step,
                    out long? explicitSecond, out long? explicitTail, before))
                {
                    long trip1 = explicitSecond ?? explicitTail ?? start + step;
                    long trip2 = explicitSecond is not null ? explicitTail ?? trip1 + step
                        : explicitTail is not null ? explicitTail.Value + step : start + 2 * step;
                    int prefix = explicitSecond is not null ? 2 : explicitTail is not null ? 1 : 0;
                    if (prefix == 2 && loop.MaximumIterations > 2 && explicitTail is null) return null;
                    long end = loop.MaximumIterations switch
                    {
                        1 => start,
                        2 => trip1,
                        _ when prefix == 2 && explicitTail is not null => explicitTail.Value + (long)(loop.MaximumIterations - 3) * step,
                        _ when prefix == 2 => trip1,
                        _ when prefix == 1 => explicitTail!.Value + (long)(loop.MaximumIterations - 2) * step,
                        _ => start + (long)(loop.MaximumIterations - 1) * step
                    };
                    bool inRange = start >= int.MinValue && start <= int.MaxValue && end >= int.MinValue && end <= int.MaxValue &&
                        (loop.MaximumIterations <= 1 || (trip1 >= int.MinValue && trip1 <= int.MaxValue)) &&
                        (loop.MaximumIterations <= 2 || (trip2 >= int.MinValue && trip2 <= int.MaxValue));
                    if (inRange) result = (true, start, trip1, trip2, end, prefix);
                }
                memo[key] = result;
                return result;
            }
            if (Visit(address, useOrder, 0) is not { Varies: true } proof) return false;
            first = proof.Seed;
            last = proof.Last;
            if (loop.MaximumIterations > 1 && proof.Prefix == 1) tailFirst = proof.First;
            else if (loop.MaximumIterations > 1 && proof.Prefix == 2)
            {
                secondSeed = proof.First;
                if (loop.MaximumIterations > 2) tailFirst = proof.Second;
            }
            return true;
        }
        // SSA IDs are unique across frames. Refine only the address at its use
        // inside the proved loop body, never the header phi on the exit edge.
        Dictionary<string, TransactionAddressRange> ranges = new(StringComparer.Ordinal);
        Span<(long Scale, long Offset)> steps = stackalloc (long, long)[32];
        foreach (BehavioralMemoryOperation effect in function.MemoryOperations)
        {
            token.ThrowIfCancellationRequested();
            BehavioralMemoryRegionTarget target = targets[effect.TargetId];
            if (!masks.TryGetValue(effect.IndexValueId, out var address) || target.ElementOffset != 0 ||
                target.ElementCount <= 0)
                throw new InvalidDataException("Transaction index is not proven within its logical bank.");
            if (target.ElementCount > 64)
                throw new InvalidDataException("Transaction bank exceeds the cell-set width.");
            ulong cells = 0;
            string? induction = null;
            long first = 0, stride = 0;
            long? secondSeed = null;
            long? tailFirst = null;
            int trips = 0;
            if (address.May >= target.ElementCount)
            {
                root ??= TransactionLoopBound.Derive(function, string.Empty, null);
                RamLoopBound? compositeLoop = null;
                long compositeLast = 0;
                foreach (RamLoopBound candidate in root.AllLoops())
                    if (TryComposite(candidate, effect.BlockId, effect.IndexValueId, effect.Order,
                        out long compositeFirst, out compositeLast, out long? compositeSecond, out long? compositeTail))
                    {
                        compositeLoop = candidate;
                        first = compositeFirst;
                        secondSeed = compositeSecond;
                        tailFirst = compositeTail;
                        break;
                    }
                if (compositeLoop is null)
                {
                    // Preserve the existing single-origin proof, including folded constants
                    // and nested domains, when the composite proof is unavailable.
                    string counter = effect.IndexValueId;
                    int count = 0;
                    while (affineSteps.TryGetValue(counter, out var step))
                    {
                        if (count == steps.Length)
                            throw new InvalidDataException("Transaction induction address exceeds its affine expression limit.");
                        steps[count++] = (step.Scale, step.Offset);
                        counter = step.Counter;
                    }
                    RamLoopBound? loop = null;
                    foreach (RamLoopBound candidate in root.AllLoops())
                        if (TryProgression(candidate, effect.BlockId, counter, out string phi, out long origin,
                            out long delta, out long? originSecond, out long? originTail))
                        {
                            loop = candidate;
                            induction = phi;
                            first = origin;
                            stride = delta;
                            secondSeed = originSecond;
                            tailFirst = originTail;
                            break;
                        }
                    if (loop is null)
                        throw new InvalidDataException("Transaction index is not proven within its logical bank.");
                    trips = loop.MaximumIterations;
                    if (trips == 1) { secondSeed = null; tailFirst = null; }
                    else if (trips <= 2 && secondSeed.HasValue) tailFirst = null;
                    if (trips > 2 && secondSeed.HasValue && tailFirst is null)
                        throw new InvalidDataException("Transaction induction proof is missing its affine tail.");
                    long legacyLast = secondSeed is long second
                        ? trips <= 2 ? (trips == 1 ? first : second) : tailFirst!.Value + (long)(trips - 3) * stride
                        : tailFirst is long initialTail
                            ? trips == 1 ? first : initialTail + (long)(trips - 2) * stride
                            : first + (trips - 1L) * stride;
                    while (count != 0)
                    {
                        var transform = steps[--count];
                        long firstProduct = first * transform.Scale;
                        long secondProduct = secondSeed is long secondValue ? secondValue * transform.Scale : 0;
                        long tailProduct = tailFirst is long tail ? tail * transform.Scale : 0;
                        long lastProduct = legacyLast * transform.Scale;
                        if (firstProduct < int.MinValue || firstProduct > int.MaxValue ||
                            secondSeed.HasValue && (secondProduct < int.MinValue || secondProduct > int.MaxValue) ||
                            tailFirst.HasValue && (tailProduct < int.MinValue || tailProduct > int.MaxValue) ||
                            lastProduct < int.MinValue || lastProduct > int.MaxValue)
                            throw new InvalidDataException("Transaction induction address product overflows Int32.");
                        first = firstProduct + transform.Offset;
                        if (secondSeed is not null) secondSeed = secondProduct + transform.Offset;
                        if (tailFirst is not null) tailFirst = tailProduct + transform.Offset;
                        legacyLast = lastProduct + transform.Offset;
                        if (first < int.MinValue || first > int.MaxValue || legacyLast < int.MinValue || legacyLast > int.MaxValue ||
                            secondSeed is < int.MinValue or > int.MaxValue ||
                            tailFirst is < int.MinValue or > int.MaxValue)
                            throw new InvalidDataException("Transaction induction address intermediate overflows Int32.");
                    }
                    compositeLoop = loop;
                    compositeLast = legacyLast;
                }
                trips = compositeLoop.MaximumIterations;
                induction = compositeLoop.InductionPhi;
                long last = compositeLast;
                if (first < 0 || first >= target.ElementCount || last < 0 || last >= target.ElementCount)
                    throw new InvalidDataException("Transaction induction address exceeds its logical bank.");
                if (trips > 1 && secondSeed is long secondAddress &&
                    (secondAddress < 0 || secondAddress >= target.ElementCount))
                    throw new InvalidDataException("Transaction induction address exceeds its logical bank.");
                int affineStart = secondSeed.HasValue ? 2 : tailFirst.HasValue ? 1 : 0;
                if (trips > 2 && secondSeed.HasValue && tailFirst is null)
                    throw new InvalidDataException("Transaction induction proof is missing its affine tail.");
                long progressionStart = tailFirst ?? first;
                if (trips > affineStart && (progressionStart < 0 || progressionStart >= target.ElementCount))
                    throw new InvalidDataException("Transaction induction address exceeds its logical bank.");
                int countInProgression = Math.Max(0, trips - affineStart);
                stride = countInProgression <= 1 ? 0 : (last - progressionStart) / (countInProgression - 1);
                cells = 1UL << (int)first;
                if (trips > 1 && secondSeed is long secondCell) cells |= 1UL << (int)secondCell;
                if (trips > affineStart) cells |= 1UL << (int)progressionStart;
                if (stride != 0)
                    for (int trip = 1; trip < countInProgression; trip++)
                        cells |= 1UL << (int)(progressionStart + trip * stride);
            }
            else
            {
                for (int cell = 0; cell < target.ElementCount; cell++)
                    if (((uint)cell & address.Must) == address.Must && ((uint)cell & ~address.May) == 0)
                        cells |= 1UL << cell;
            }
            if (cells == 0) throw new InvalidDataException("Inconsistent transaction address facts.");
            ranges[effect.IndexValueId] = new(cells, induction, first, stride, trips)
            {
                SecondSeed = secondSeed,
                TailFirst = tailFirst
            };
        }
        return ranges;
    }
}
