using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    /// <summary>Re-establish address safety from the executable SSA, including restored payloads.
    /// Must contains guaranteed one-bits, May contains possible one-bits. No path predicates are assumed.</summary>
    internal static IReadOnlyDictionary<string, TransactionAddressRange> CheckTransactionAddresses(
        BehavioralFunctionBoundary function, CancellationToken token, out IReadOnlyDictionary<string, TransactionGuard> guardSelectors)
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
            if (read.Type.Width == 32) masks.Add(read.Value, (0, uint.MaxValue));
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
                // Retain fixed address bits across a nonwrapping lane offset.
                nonnegativeAdds.Add(id, (source, lane));
                if (!dependents.TryGetValue(source, out List<string>? users)) dependents.Add(source, users = []);
                users.Add(id);
                Schedule(id);
            }
            else if (instruction.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract && operands.Count == 2)
                Equation(id, instruction.Opcode, [.. operands]);
            else if (instruction.Opcode == BehavioralOpcode.Multiply && operands.Count == 2)
                // Keep the row operand fixed through phi convergence.
                Equation(id, instruction.Opcode, constants.ContainsKey(operands[0])
                    ? [operands[1], operands[0]] : [.. operands]);
            else if (instruction.Opcode is BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement && operands.Count == 1)
                Equation(id, instruction.Opcode, [operands[0]]);
            else if (instruction.Opcode is BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or
                     BehavioralOpcode.BitwiseXor && operands.Count == 2)
                Equation(id, instruction.Opcode, [.. operands]);
            else if (instruction is { Opcode: BehavioralOpcode.Convert,
                         ConversionKind: BehavioralConversionKind.ZeroExtend or BehavioralConversionKind.SignExtend,
                         Operands: [var narrow] } && types.TryGetValue(narrow, out var narrowType) &&
                     narrowType.Width is 1 or 8 or 16)
            {
                // Narrow parameters, locals and block arguments do not have
                // 32-bit mask equations. Seed from the validated conversion
                // itself, so no arm of a subsequent join loses this input.
                uint possible = instruction.ConversionKind == BehavioralConversionKind.ZeroExtend
                    ? (uint)Mask(narrowType.Width) : uint.MaxValue;
                masks.Add(id, (0, possible));
            }
            else if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus ||
                     instruction is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Reinterpret })
                Equation(id, instruction.Opcode, [operands[0]]);
            else if (instruction.Opcode == BehavioralOpcode.ShiftLeft && operands.Count == 2 &&
                     constants.TryGetValue(operands[1], out ulong leftCount))
                Equation(id, instruction.Opcode, [operands[0]], (int)(leftCount & 31));
            else if (instruction.Opcode == BehavioralOpcode.ShiftRight && operands.Count == 2 &&
                     constants.TryGetValue(operands[1], out ulong count))
                Equation(id, instruction.Opcode, [operands[0]], (int)(count & 31));
            else if (instruction.Opcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight && operands.Count == 2 &&
                     types.TryGetValue(operands[0], out var valueType) && valueType.Width == 32 &&
                     valueType.IsSigned == instruction.Type.IsSigned &&
                     types.TryGetValue(operands[1], out var countType) && countType.Width == 32 && countType.IsSigned)
                Equation(id, instruction.Opcode, [.. operands]);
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
                    // Carry into each bit is monotone in the lower input bits.
                    // At both extremes, sum ^ input ^ lane gives that carry vector.
                    // A fixed input bit and a fixed carry determine the result bit.
                    uint lower = sourceBits.Must + add.Lane;
                    uint upper = sourceBits.May + add.Lane;
                    uint inputUnknown = sourceBits.Must ^ sourceBits.May;
                    uint carryUnknown = (lower ^ sourceBits.Must) ^ (upper ^ sourceBits.May);
                    uint unknown = inputUnknown | carryUnknown;
                    bounded = (lower & ~unknown, upper | unknown);
                }
                else bounded = AddBits(sourceBits, (add.Lane, add.Lane), false);
                if (masks.TryGetValue(id, out var previous) && previous == bounded) continue;
                masks[id] = bounded;
                if (dependents.TryGetValue(id, out List<string>? addUsers))
                    foreach (string user in addUsers) Schedule(user);
                continue;
            }
            var (op, inputs, shift) = equations[id];
            budget -= inputs.Length;
            if (budget < 0) throw new InvalidDataException("Address SSA exceeded its analysis budget.");
            if (inputs.Length == 2 && op is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight)
            {
                if (!masks.TryGetValue(inputs[0], out var shifted) || !masks.TryGetValue(inputs[1], out var countBits)) continue;
                bool signed = types[id].IsSigned;
                bool left = op == BehavioralOpcode.ShiftLeft;
                uint required = countBits.Must & 31, allowed = countBits.May & 31;
                uint must = uint.MaxValue, may = 0;
                for (int amount = 0; amount < 32; amount++)
                {
                    budget--;
                    if (budget < 0) throw new InvalidDataException("Address SSA exceeded its analysis budget.");
                    uint residue = (uint)amount;
                    if ((residue & required) != required || (residue & ~allowed) != 0) continue;
                    var (resultMust, resultMay) = ShiftBits(shifted, amount, left, signed);
                    must &= resultMust;
                    may |= resultMay;
                }
                var shiftedValue = (Must: must, May: may);
                if (masks.TryGetValue(id, out var previousShift) && shiftedValue == previousShift) continue;
                masks[id] = shiftedValue;
                if (dependents.TryGetValue(id, out List<string>? shiftUsers))
                    foreach (string user in shiftUsers) Schedule(user);
                continue;
            }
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
                    BehavioralOpcode.BitwiseXor => (
                        (prior.Must & ~bits.May) | (bits.Must & ~prior.May),
                        (prior.May & ~bits.Must) | (bits.May & ~prior.Must)),
                    BehavioralOpcode.Add => AddBits(prior, bits, false),
                    BehavioralOpcode.Subtract => AddBits(prior, bits, true),
                    BehavioralOpcode.Multiply => MultiplyBits(prior, bits),
                    _ => (prior.Must & bits.Must, prior.May | bits.May)
                };
            }
            if (result is not { } value) continue;
            if (op == BehavioralOpcode.OnesComplement)
                value = (~value.May, ~value.Must);
            else if (op == BehavioralOpcode.Negate)
                value = AddBits((~value.May, ~value.Must), (1, 1), false);
            if (op is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight)
                value = ShiftBits(value, shift, op == BehavioralOpcode.ShiftLeft, types[id].IsSigned);
            if (masks.TryGetValue(id, out var old) && value == old) continue;
            masks[id] = value;
            if (dependents.TryGetValue(id, out List<string>? users))
                foreach (string user in users) Schedule(user);
        }
        (uint Must, uint May) AddBits((uint Must, uint May) left, (uint Must, uint May) right, bool subtract)
        {
            budget -= 32;
            if (budget < 0) throw new InvalidDataException("Address SSA exceeded its analysis budget.");
            int carries = 1;
            uint must = 0, may = 0;
            for (int bit = 0; bit < 32; bit++)
            {
                uint flag = 1u << bit;
                int next = 0, values = 0;
                for (int x = 0; x <= 1; x++)
                for (int y = 0; y <= 1; y++)
                for (int carry = 0; carry <= 1; carry++)
                {
                    if ((carries & (1 << carry)) == 0 ||
                        x == 0 && (left.Must & flag) != 0 || x == 1 && (left.May & flag) == 0 ||
                        y == 0 && (right.Must & flag) != 0 || y == 1 && (right.May & flag) == 0) continue;
                    int value = subtract ? x - y - carry : x + y + carry;
                    values |= 1 << (value & 1);
                    next |= 1 << (subtract ? (value < 0 ? 1 : 0) : value >> 1);
                }
                if ((values & 2) != 0) may |= flag;
                if (values == 2) must |= flag;
                carries = next;
            }
            return (must, may);
        }
        (uint Must, uint May) MultiplyBits((uint Must, uint May) left, (uint Must, uint May) right)
        {
            // Bound dynamic partial products. As May grows, crossing the
            // limit can only widen the result to unknown.
            if (right.Must != right.May && System.Numerics.BitOperations.PopCount(right.May) > 8)
                return (0, uint.MaxValue);
            (uint Must, uint May) product = (0, 0);
            for (int shift = 0; shift < 32; shift++)
            {
                uint bit = 1u << shift;
                if ((right.May & bit) == 0) continue;
                uint required = (right.Must & bit) == 0 ? 0u : left.Must << shift;
                product = AddBits(product, (required, left.May << shift), false);
            }
            return product;
        }
        static (uint Must, uint May) ShiftBits((uint Must, uint May) bits, int amount, bool left, bool signed)
        {
            if (left) return (bits.Must << amount, bits.May << amount);
            // Arithmetic shifts replicate possible and guaranteed sign bits independently.
            if (signed) return (unchecked((uint)((int)bits.Must >> amount)), unchecked((uint)((int)bits.May >> amount)));
            return (bits.Must >> amount, bits.May >> amount);
        }
        if (dependents.Keys.Any(input => !masks.ContainsKey(input)))
            throw new InvalidDataException("Unresolved transaction address SSA input.");
        RamLoopBound? root = null;
        Dictionary<string, HashSet<string>> excluded = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var arguments = function.Body.BlockArguments.ToDictionary(p => p.Id, StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> predecessors = function.Body.Blocks.ToDictionary(
            block => block.Id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        foreach (string target in new[] { block.TrueTarget, block.FalseTarget }.OfType<string>())
            predecessors[target].Add(block.Id);
        bool MatchesCounter(RamLoopBound loop, string block, string id, string expectedPhi, int beforeOrder = int.MaxValue)
        {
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
            out string phiId, out long start, out long step, out long? secondSeed, out long? thirdSeed, out long? tailFirst,
            int beforeOrder = int.MaxValue)
        {
            phiId = loop.InductionPhi;
            start = loop.Induction?.Start ?? 0;
            step = loop.Induction?.Stride ?? 1;
            secondSeed = null;
            thirdSeed = null;
            tailFirst = null;
            if (MatchesCounter(loop, block, id, phiId, beforeOrder)) return true;
            if (root is null || !root.NestedLoops.IsDefault) return false;
            string[] latches = loop.Latches.ToArray();
            if (latches.Length == 0 || !predecessors.TryGetValue(loop.Header, out var headerIncoming) ||
                !headerIncoming.SetEquals(latches.Append(loop.Preheader))) return false;
            Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
            if (latches.Any(latch => !phases.TryGetValue(latch, out var phase) ||
                phase.TrueTarget != loop.Header || phase.FalseTarget is not null)) return false;
            int remainingSecondary = 256;
            foreach (BehavioralBlockArgument candidate in arguments.Values.Where(arg => arg.BlockId == loop.Header))
            {
                token.ThrowIfCancellationRequested();
                if (!MatchesCounter(loop, block, id, candidate.Id, beforeOrder)) continue;
                // Cache only within this chain so an earlier proof cannot bypass the depth limit.
                if (!TrySecondary(candidate, out long originStart, out long originStep, out long? originSecondSeed, out long? originThirdSeed,
                        out long? originTailFirst,
                        new(StringComparer.Ordinal), new(), 0)) return false;
                // Both progressions use this loop's iteration domain.
                phiId = loop.InductionPhi;
                start = originStart;
                step = originStep;
                secondSeed = originSecondSeed;
                thirdSeed = originThirdSeed;
                tailFirst = originTailFirst;
                return true;
            }
            return false;

            bool TrySecondary(BehavioralBlockArgument candidate, out long initialValue, out long delta,
                out long? affineSecondSeed, out long? affineThirdSeed, out long? affineTailFirst,
                HashSet<string> active,
                Dictionary<(string Id, int Depth), (long Start, long Step, long? SecondSeed, long? ThirdSeed, long? TailFirst)> cache, int depth)
            {
                initialValue = delta = 0;
                affineSecondSeed = null;
                affineThirdSeed = null;
                affineTailFirst = null;
                if (--remainingSecondary < 0 || depth >= 8 || active.Contains(candidate.Id)) return false;
                if (cache.TryGetValue((candidate.Id, depth), out var cached))
                {
                    (initialValue, delta, affineSecondSeed, affineThirdSeed, affineTailFirst) = cached;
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
                long? commonThirdSeed = null;
                long? commonTailFirst = null;
                List<RecurrenceStep>? commonTransform = null;
                string[]? commonSources = null;
                bool selfRecurrence = false;
                long? commonReset = null;
                foreach (string latchBlock in latches)
                {
                    token.ThrowIfCancellationRequested();
                    if (!candidate.IncomingByPredecessor.TryGetValue(latchBlock, out string? updateId)) return false;
                    BehavioralBlockArgument? SourcePhi(string operand, int before) =>
                        arguments.Values.FirstOrDefault(arg => arg.Id != candidate.Id && arg.BlockId == loop.Header &&
                            arg.Type is { Width: 32, IsSigned: true } &&
                            MatchesCounter(loop, latchBlock, operand, arg.Id, before));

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

                    // Every latch must use the same recurrence family. A reset
                    // changes the affine tail only after the first body visit.
                    if (Constant(updateId, int.MaxValue, out long reset))
                    {
                        if (selfRecurrence || commonTransform is not null ||
                            commonReset is long priorReset && priorReset != reset) return false;
                        commonReset = reset;
                        commonDelta = 0;
                        if (loop.MaximumIterations > 1 && reset != unchecked((int)(uint)initialBits))
                            commonTailFirst = reset;
                        continue;
                    }
                    if (commonReset.HasValue) return false;
                    if (MatchesCounter(loop, latchBlock, updateId, candidate.Id))
                    {
                        if (commonTransform is not null || commonDelta is long priorStep && priorStep != 0) return false;
                        selfRecurrence = true;
                        commonDelta = 0;
                        continue;
                    }

                    if (definitions.TryGetValue(updateId, out var update) && update.Block == latchBlock &&
                        update.Instruction.Type is { Width: 32, IsSigned: true } &&
                        (update.Instruction.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract) &&
                        update.Instruction.EffectOrder is int updateOrder &&
                        update.Instruction.Operands is [var selfLeft, var selfRight])
                    {
                        bool subtract = update.Instruction.Opcode == BehavioralOpcode.Subtract;
                        long? selfStep = MatchesCounter(loop, latchBlock, selfLeft, candidate.Id, updateOrder) &&
                            Constant(selfRight, updateOrder, out long rightLiteral)
                            ? subtract ? -rightLiteral : rightLiteral
                            : !subtract && MatchesCounter(loop, latchBlock, selfRight, candidate.Id, updateOrder) &&
                                Constant(selfLeft, updateOrder, out long leftLiteral) ? leftLiteral : null;
                        if (selfStep is long stride)
                        {
                            if (commonTransform is not null || commonDelta is long priorStride && priorStride != stride) return false;
                            selfRecurrence = true;
                            commonDelta = stride;
                            continue;
                        }
                    }

                    List<BehavioralBlockArgument> sources = [];
                    List<RecurrenceStep> steps = [];
                    int remainingStages = 8, remainingDefinitions = 32;
                    if (selfRecurrence || !Read(updateId, int.MaxValue) || sources.Count == 0) return false;
                    string[] sourceIds = sources.Select(source => source.Id).ToArray();
                    if (commonTransform is not null &&
                        (!commonTransform.SequenceEqual(steps) || !commonSources!.SequenceEqual(sourceIds, StringComparer.Ordinal)))
                        return false;
                    commonTransform = steps;
                    commonSources = sourceIds;
                    if (!AcceptTransform(sources, steps)) return false;

                    bool Read(string value, int before)
                    {
                        token.ThrowIfCancellationRequested();
                        if (Constant(value, before, out long literal))
                        {
                            steps.Add(new(Constant: (int)literal));
                            return true;
                        }
                        if (SourcePhi(value, before) is { } source)
                        {
                            int slot = sources.FindIndex(entry => entry.Id == source.Id);
                            if (slot < 0)
                            {
                                if (sources.Count == 4) return false;
                                slot = sources.Count;
                                sources.Add(source);
                            }
                            steps.Add(new(Dependency: slot));
                            return true;
                        }
                        if (--remainingDefinitions < 0 || !definitions.TryGetValue(value, out var definition) ||
                            definition.Block != latchBlock || definition.Instruction.EffectOrder is not int order || order >= before ||
                            definition.Instruction.Type is not { Width: 32, IsSigned: true }) return false;
                        BehavioralInstruction instruction = definition.Instruction;
                        if ((instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus) &&
                            instruction.Operands is [var copied]) return Read(copied, order);
                        if (instruction.Opcode is BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement &&
                            instruction.Operands is [var operand])
                        {
                            if (--remainingStages < 0) return false;
                            steps.Add(new(Constant: instruction.Opcode == BehavioralOpcode.Negate ? 0 : -1));
                            if (!Read(operand, order)) return false;
                            steps.Add(new(BehavioralOpcode.Subtract));
                            return true;
                        }
                        if (--remainingStages < 0 || instruction.Opcode is not
                            (BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply) ||
                            instruction.Operands is not [var a, var b]) return false;
                        bool aConstant = Constant(a, order, out long aValue);
                        bool bConstant = Constant(b, order, out long bValue);
                        if (instruction.Opcode == BehavioralOpcode.Multiply &&
                            (aConstant == bConstant || (aConstant ? aValue : bValue) == 0)) return false;
                        if (aConstant && instruction.Opcode is (BehavioralOpcode.Add or BehavioralOpcode.Multiply))
                            (a, b) = (b, a);
                        if (!Read(a, order) || !Read(b, order)) return false;
                        steps.Add(new(instruction.Opcode));
                        return true;
                    }
                }

                bool AcceptTransform(List<BehavioralBlockArgument> sources, List<RecurrenceStep> steps)
                {
                    int trips = loop.MaximumIterations;
                    Span<long> firstInputs = stackalloc long[4];
                    Span<long> secondInputs = stackalloc long[4];
                    Span<long> thirdInputs = stackalloc long[4];
                    Span<long> penultimateInputs = stackalloc long[4];
                    Span<long> lastInputs = stackalloc long[4];
                    Span<long> slopes = stackalloc long[4];
                    bool hasExceptionalSource = false;
                    bool hasTwoExceptionalSource = false;
                    for (int slot = 0; slot < sources.Count; slot++)
                    {
                        var dependency = sources[slot];
                        long sourceFirst = loop.Induction?.Start ?? 0;
                        long sourceStep = loop.Induction?.Stride ?? 1;
                        long? sourceSecondSeed = null, sourceThirdSeed = null, sourceTail = null;
                        if (dependency.Id != loop.InductionPhi &&
                            !TrySecondary(dependency, out sourceFirst, out sourceStep, out sourceSecondSeed, out sourceThirdSeed,
                                out sourceTail, active, cache, depth + 1)) return false;
                        if (sourceThirdSeed.HasValue) return false;
                        hasExceptionalSource |= sourceSecondSeed.HasValue || sourceTail.HasValue;
                        hasTwoExceptionalSource |= sourceSecondSeed.HasValue;
                        long sourceSecond = trips > 1 ? sourceSecondSeed ?? sourceTail ?? sourceFirst + sourceStep : sourceFirst;
                        long sourceThird = trips > 2 ? sourceSecondSeed.HasValue ? sourceTail ?? sourceSecond + sourceStep
                            : sourceSecond + sourceStep : sourceSecond;
                        long sourceLast = trips > 2 ? sourceThird + (trips - 3L) * sourceStep : sourceSecond;
                        firstInputs[slot] = sourceFirst;
                        secondInputs[slot] = sourceSecond;
                        thirdInputs[slot] = sourceThird;
                        penultimateInputs[slot] = trips > 3 ? sourceLast - sourceStep : trips == 3 ? sourceSecond : sourceFirst;
                        lastInputs[slot] = sourceLast;
                        slopes[slot] = sourceStep;
                    }
                    if (!TryEvaluateRecurrence(steps, firstInputs, false, out long firstUpdate) ||
                        !TryEvaluateRecurrence(steps, secondInputs, false, out long secondUpdate) ||
                        !TryEvaluateRecurrence(steps, thirdInputs, false, out long thirdUpdate) ||
                        !TryEvaluateRecurrence(steps, penultimateInputs, false, out _) ||
                        !TryEvaluateRecurrence(steps, lastInputs, false, out _) ||
                        !TryEvaluateRecurrence(steps, slopes, true, out long step)) return false;
                    long seed = unchecked((int)(uint)initialBits);
                    bool splitSource = trips > 1 && hasExceptionalSource;
                    long? computedSecondSeed = splitSource ? firstUpdate : null;
                    long? computedThirdSeed = splitSource && hasTwoExceptionalSource && trips > 2 ? secondUpdate : null;
                    long? tailStart = splitSource ? hasTwoExceptionalSource ? thirdUpdate : secondUpdate :
                        trips > 1 && seed != firstUpdate - step ? firstUpdate : null;
                    if (commonDelta is long prior &&
                        (prior != step || commonSecondSeed != computedSecondSeed || commonThirdSeed != computedThirdSeed || commonTailFirst != tailStart)) return false;
                    commonSecondSeed = computedSecondSeed;
                    commonThirdSeed = computedThirdSeed;
                    commonTailFirst = tailStart;
                    commonDelta = step;
                    return true;
                }

                if (commonDelta is not long provenDelta) return false;
                delta = provenDelta;
                initialValue = unchecked((int)(uint)initialBits);
                affineSecondSeed = commonSecondSeed;
                affineThirdSeed = commonThirdSeed;
                affineTailFirst = commonTailFirst;
                // For a self recurrence the final latch value is not otherwise sampled.
                // Transformed recurrences checked their exact last update in AcceptTransform.
                if (selfRecurrence)
                {
                    long finalValue = initialValue + (long)loop.MaximumIterations * delta;
                    if (finalValue < int.MinValue || finalValue > int.MaxValue) return false;
                }
                active.Remove(candidate.Id);
                cache[(candidate.Id, depth)] = (initialValue, delta, affineSecondSeed, affineThirdSeed, affineTailFirst);
                return true;
            }
        }
        bool TryComposite(RamLoopBound loop, string block, string address, int useOrder,
            out long first, out long last, out long? secondSeed, out long? thirdSeed, out long? tailFirst)
        {
            first = last = 0;
            secondSeed = null;
            thirdSeed = null;
            tailFirst = null;
            if (root is null || !root.NestedLoops.IsDefault || loop.MaximumIterations <= 0) return false;
            Dictionary<(string Id, int Before), (bool Varies, long Seed, long First, long Second, long Third, long Last, int Prefix)?> memo = new();
            int budget = 256;
            (bool Varies, long Seed, long First, long Second, long Third, long Last, int Prefix)? Visit(string id, int before, int depth)
            {
                token.ThrowIfCancellationRequested();
                if (depth >= 32 || --budget < 0) return null;
                var key = (id, before);
                if (memo.TryGetValue(key, out var cached)) return cached;
                (bool Varies, long Seed, long First, long Second, long Third, long Last, int Prefix)? result = null;
                if (definitions.TryGetValue(id, out var definition) && definition.Block == block)
                {
                    BehavioralInstruction instruction = definition.Instruction;
                    if (instruction.Type is not { Width: 32, IsSigned: true } ||
                        instruction.EffectOrder is not int order || order >= before) return null;
                    if (instruction.Opcode == BehavioralOpcode.Constant &&
                        instruction.ConstantBits is { } bits && bits >= 0 && bits <= uint.MaxValue)
                    {
                        long value = unchecked((int)(uint)bits);
                        result = (false, value, value, value, value, value, 0);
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
                        long w = instruction.Opcode switch
                        {
                            BehavioralOpcode.Add => a.Third + b.Third,
                            BehavioralOpcode.Subtract => a.Third - b.Third,
                            _ => a.Third * b.Third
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
                            (loop.MaximumIterations <= 3 || (w >= int.MinValue && w <= int.MaxValue)) &&
                            y >= int.MinValue && y <= int.MaxValue;
                        if (inRange) result = (varies, seed, x, z, w, y, prefix);
                    }
                }
                else if (TryProgression(loop, block, id, out _, out long start, out long step,
                    out long? explicitSecond, out long? explicitThird, out long? explicitTail, before))
                {
                    long trip1 = explicitSecond ?? explicitTail ?? start + step;
                    long trip2 = explicitThird ?? (explicitSecond is not null ? explicitTail ?? trip1 + step
                        : explicitTail is not null ? explicitTail.Value + step : start + 2 * step);
                    long trip3 = explicitThird.HasValue && explicitTail.HasValue ? explicitTail.Value : trip2 + step;
                    int prefix = explicitThird is not null ? 3 : explicitSecond is not null ? 2 : explicitTail is not null ? 1 : 0;
                    if (prefix == 3 && loop.MaximumIterations > 3 && explicitTail is null) return null;
                    if (prefix == 2 && loop.MaximumIterations > 2 && explicitTail is null) return null;
                    long end = loop.MaximumIterations switch
                    {
                        1 => start,
                        2 => trip1,
                        3 => trip2,
                        _ when prefix == 3 && explicitTail is not null => explicitTail.Value + (long)(loop.MaximumIterations - 4) * step,
                        _ when prefix == 3 => trip2,
                        _ when prefix == 2 && explicitTail is not null => explicitTail.Value + (long)(loop.MaximumIterations - 3) * step,
                        _ when prefix == 2 => trip1,
                        _ when prefix == 1 => explicitTail!.Value + (long)(loop.MaximumIterations - 2) * step,
                        _ => start + (long)(loop.MaximumIterations - 1) * step
                    };
                    bool inRange = start >= int.MinValue && start <= int.MaxValue && end >= int.MinValue && end <= int.MaxValue &&
                        (loop.MaximumIterations <= 1 || (trip1 >= int.MinValue && trip1 <= int.MaxValue)) &&
                        (loop.MaximumIterations <= 2 || (trip2 >= int.MinValue && trip2 <= int.MaxValue));
                    inRange &= loop.MaximumIterations <= 3 || (trip3 >= int.MinValue && trip3 <= int.MaxValue);
                    if (inRange) result = (true, start, trip1, trip2, trip3, end, prefix);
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
            else if (loop.MaximumIterations > 1 && proof.Prefix == 3)
            {
                secondSeed = proof.First;
                if (loop.MaximumIterations > 2) thirdSeed = proof.Second;
                if (loop.MaximumIterations > 3) tailFirst = proof.Third;
            }
            return true;
        }
        var blockOrder = function.Body.Blocks.Select((block, ordinal) => (block.Id, ordinal))
            .ToDictionary(item => item.Id, item => item.ordinal, StringComparer.Ordinal);

        // Only trace complete forward joins. Header recurrences retain their
        // fixed-point mask and the existing per-trip induction proof.
        bool ForwardJoin(string block) => predecessors[block].Count is > 0 and <= 8 &&
            predecessors[block].All(parent => blockOrder[parent] < blockOrder[block]);

        // Stop at the first unproved link. A Boolean copy or inversion is
        // transparent only when its input is already available in this frame.
        (TransactionSelector Test, bool Inverted) SelectorRoot(string block, string test, int before)
        {
            bool inverted = false;
            for (int depth = 0; depth < 8; depth++)
            {
                if (!definitions.TryGetValue(test, out var link) || link.Block != block ||
                    link.Instruction is not { Type.IsBoolean: true, EffectOrder: int order } || order >= before)
                    break;
                var op = link.Instruction;
                if (op is { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int ordinal, Operands.Count: 0 } &&
                    (uint)ordinal < (uint)function.Parameters.Count && function.Parameters[ordinal].Ordinal == ordinal &&
                    function.Parameters[ordinal].Type == op.Type)
                    return (new(null, ordinal), inverted);

                string input;
                bool negate;
                if (op.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.LogicalNot && op.Operands is [var copied])
                {
                    input = copied;
                    negate = op.Opcode == BehavioralOpcode.LogicalNot;
                }
                else if (op.Opcode is BehavioralOpcode.Equal or BehavioralOpcode.NotEqual or BehavioralOpcode.BitwiseXor &&
                         op.Operands is [var left, var right])
                {
                    string literal = constants.ContainsKey(right) ? right : left;
                    if (!constants.TryGetValue(literal, out ulong value) || value > 1 ||
                        !definitions.TryGetValue(literal, out var known) || known.Block != block ||
                        known.Instruction.Type != op.Type || known.Instruction.EffectOrder is not int at || at >= order)
                        break;
                    input = literal == right ? left : right;
                    negate = (op.Opcode == BehavioralOpcode.Equal) ^ (value == 1);
                }
                else break;
                if (!types.TryGetValue(input, out var type) || type != op.Type ||
                    (definitions.TryGetValue(input, out var prior) &&
                        (prior.Block != block || prior.Instruction.EffectOrder is not int earlier || earlier >= order)))
                    break;
                inverted ^= negate;
                test = input;
                before = order;
            }
            return (new(test, null), inverted);
        }

        // A latched input is stable for the transaction. Reconstruct the
        // polarity of a complete forward diamond from its actual CFG edges.
        Dictionary<string, (TransactionSelector Test, string Yes, string No)> diamonds = new(StringComparer.Ordinal);
        foreach (var split in function.Body.Blocks)
        {
            token.ThrowIfCancellationRequested();
            if (split is not { TerminatorKind: BehavioralTerminatorKind.ConditionalBranch,
                    Condition: { } condition, TrueTarget: { } yes, FalseTarget: { } no } || yes == no ||
                predecessors[yes].Count != 1 || predecessors[no].Count != 1 ||
                !ForwardJoin(yes) || !ForwardJoin(no)) continue;
            var yesArm = function.Body.Blocks[blockOrder[yes]];
            var noArm = function.Body.Blocks[blockOrder[no]];
            if (yesArm is not { TerminatorKind: BehavioralTerminatorKind.Branch, TrueTarget: { } join, FalseTarget: null } ||
                noArm.TerminatorKind != BehavioralTerminatorKind.Branch || noArm.TrueTarget != join ||
                noArm.FalseTarget is not null || !ForwardJoin(join) || predecessors[join].Count != 2) continue;
            var selector = SelectorRoot(split.Id, condition, int.MaxValue);
            if (selector.Test.Parameter.HasValue)
                diamonds.Add(join, (selector.Test, selector.Inverted ? no : yes, selector.Inverted ? yes : no));
        }

        void FindSelectors(string block, string id, int before, ref int remaining, List<TransactionSelector> tests,
            bool inputsOnly = false)
        {
            if (tests.Count == 3 || --remaining < 0) return;
            if (arguments.TryGetValue(id, out var phi) && phi.BlockId == block && ForwardJoin(block))
            {
                if (diamonds.TryGetValue(block, out var diamond) && !tests.Contains(diamond.Test))
                    tests.Add(diamond.Test);
                foreach (var (parent, incoming) in phi.IncomingByPredecessor.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    FindSelectors(parent, incoming, int.MaxValue, ref remaining, tests, inputsOnly: true);
                return;
            }
            if (!definitions.TryGetValue(id, out var definition) || definition.Block != block ||
                definition.Instruction.EffectOrder is not int order || order >= before) return;
            var instruction = definition.Instruction;
            if (instruction.Opcode == BehavioralOpcode.Select && instruction.Operands is [var test, var yes, var no])
            {
                var rootTest = SelectorRoot(block, test, order).Test;
                if ((!inputsOnly || rootTest.Parameter.HasValue) && !tests.Contains(rootTest)) tests.Add(rootTest);
                FindSelectors(block, yes, order, ref remaining, tests, inputsOnly);
                FindSelectors(block, no, order, ref remaining, tests, inputsOnly);
            }
            else if (instruction.Operands.Count is 1 or 2)
                foreach (string input in instruction.Operands)
                    FindSelectors(block, input, order, ref remaining, tests, inputsOnly);
        }

        bool TryBoundedSelection(string block, string? incomingBlock, int elementCount, string id, int before, int depth,
            ref int remaining, ref int pairs, HashSet<string> active,
            out ulong selectedCells, out bool sawSelect, bool shiftCount = false,
            (ImmutableArray<TransactionSelector> Tests, int Assignment, string Scope)? binding = null)
        {
            selectedCells = 0;
            sawSelect = false;
            if (depth > 16 || --remaining < 0 || !active.Add(id)) return false;
            try
            {
                if (arguments.TryGetValue(id, out var phi) && ForwardJoin(block))
                {
                    if (phi.BlockId != block || phi.Type is not { Width: 32, IsBoolean: false } ||
                        !predecessors[block].SetEquals(phi.IncomingByPredecessor.Keys)) return false;
                    if (binding is { } inputs && diamonds.TryGetValue(block, out var diamond))
                    {
                        int position = inputs.Tests.IndexOf(diamond.Test);
                        if (position >= 0)
                            incomingBlock = (inputs.Assignment & (1 << position)) != 0 ? diamond.Yes : diamond.No;
                    }
                    ulong union = 0;
                    foreach (var (parent, value) in phi.IncomingByPredecessor)
                    {
                        if (incomingBlock is not null && parent != incomingBlock) continue;
                        token.ThrowIfCancellationRequested();
                        if (!TryBoundedSelection(parent, null, elementCount, value, int.MaxValue, depth + 1,
                            ref remaining, ref pairs, active, out ulong arm, out bool nested, shiftCount, binding)) return false;
                        union |= arm;
                        sawSelect |= nested;
                    }
                    selectedCells = union;
                    sawSelect |= predecessors[block].Count > 1;
                    return union != 0;
                }
                if (definitions.TryGetValue(id, out var definition))
                {
                    BehavioralInstruction instruction = definition.Instruction;
                    if (definition.Block != block || instruction.EffectOrder is not int order || order >= before ||
                        instruction.Type is not { Width: 32, IsBoolean: false }) return false;
                    // Only the count consumes low bits. Never truncate an address or a data operand.
                    if (shiftCount && constants.TryGetValue(id, out ulong countBits))
                    {
                        selectedCells = 1UL << (int)(countBits & 31);
                        return true;
                    }
                    if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus &&
                        instruction.Operands is [var copied])
                        return TryBoundedSelection(block, incomingBlock, elementCount, copied, order, depth + 1, ref remaining, ref pairs, active,
                            out selectedCells, out sawSelect, shiftCount, binding);
                    // A proved cell is below 64, so changing only the sign
                    // interpretation of the same word cannot change its value.
                    if (instruction is { Opcode: BehavioralOpcode.Convert,
                            ConversionKind: BehavioralConversionKind.Reinterpret, Operands: [var original] } &&
                        types.TryGetValue(original, out var sourceType) &&
                        sourceType is { Width: 32, IsBoolean: false } && sourceType.IsSigned != instruction.Type.IsSigned)
                        return TryBoundedSelection(block, incomingBlock, elementCount, original, order, depth + 1,
                            ref remaining, ref pairs, active, out selectedCells, out sawSelect, shiftCount, binding);
                    if (instruction.Opcode == BehavioralOpcode.Select &&
                        instruction.Operands is [var test, var whenTrue, var whenFalse] &&
                        types.TryGetValue(test, out BehavioralScalarType testType) && testType.IsBoolean &&
                        (!definitions.TryGetValue(test, out var testDefinition) ||
                         testDefinition.Block == block && testDefinition.Instruction.EffectOrder is int testOrder && testOrder < order))
                    {
                        if (binding is { } choice)
                        {
                            var predicate = SelectorRoot(block, test, order);
                            int bit = choice.Tests.IndexOf(predicate.Test);
                            if (bit >= 0 && (choice.Scope == block || predicate.Test.Parameter.HasValue))
                            {
                                bool takeTrue = ((choice.Assignment & (1 << bit)) != 0) ^ predicate.Inverted;
                                sawSelect = true;
                                return TryBoundedSelection(block, incomingBlock, elementCount,
                                    takeTrue ? whenTrue : whenFalse, order, depth + 1, ref remaining, ref pairs,
                                    active, out selectedCells, out _, shiftCount, binding);
                            }
                        }
                        if (!TryBoundedSelection(block, incomingBlock, elementCount, whenTrue, order, depth + 1, ref remaining, ref pairs, active,
                                out ulong yes, out _, shiftCount, binding) ||
                            !TryBoundedSelection(block, incomingBlock, elementCount, whenFalse, order, depth + 1, ref remaining, ref pairs, active,
                                out ulong no, out _, shiftCount, binding)) return false;
                        selectedCells = yes | no;
                        sawSelect = true;
                        return true;
                    }
                    // Only these operations commute with reduction modulo 32.
                    // A divisor and the data input of a right shift still need full values.
                    if (shiftCount && instruction.Opcode is (BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement) &&
                        instruction.Operands is [var unaryInput] &&
                        TryBoundedSelection(block, incomingBlock, 64, unaryInput, order, depth + 1,
                            ref remaining, ref pairs, active, out ulong residues, out bool unarySelect, shiftCount: true, binding: binding))
                    {
                        for (; residues != 0; residues &= residues - 1)
                        {
                            if (--pairs < 0) return false;
                            int amount = System.Numerics.BitOperations.TrailingZeroCount(residues);
                            selectedCells |= 1UL << ((instruction.Opcode == BehavioralOpcode.Negate ? -amount : ~amount) & 31);
                        }
                        sawSelect = unarySelect;
                        return selectedCells != 0;
                    }
                    bool moduloOperands = shiftCount && instruction.Opcode is (BehavioralOpcode.Add or
                        BehavioralOpcode.Subtract or BehavioralOpcode.Multiply or BehavioralOpcode.BitwiseAnd or
                        BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor or BehavioralOpcode.ShiftLeft);
                    // A selected index may be transformed after the join.
                    // Convolve the possible values, including combinations
                    // that may not be jointly reachable. Never discard an
                    // out-of-range pair when deriving the result set.
                    if (instruction.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or
                        BehavioralOpcode.Multiply or BehavioralOpcode.Divide or BehavioralOpcode.ShiftLeft or
                        BehavioralOpcode.ShiftRight or BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or
                        BehavioralOpcode.BitwiseXor && instruction.Operands is [var lhs, var rhs] &&
                        TryBoundedSelection(block, incomingBlock, 64, lhs, order, depth + 1, ref remaining, ref pairs, active,
                            out ulong left, out bool leftSelect, shiftCount: moduloOperands, binding: binding) &&
                        TryBoundedSelection(block, incomingBlock, 64, rhs, order, depth + 1, ref remaining, ref pairs, active,
                            out ulong right, out bool rightSelect,
                            shiftCount: moduloOperands || instruction.Opcode is BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight,
                            binding: binding) &&
                        (shiftCount || leftSelect || rightSelect))
                    {
                        ulong image = 0;
                        bool bounded = true;
                        for (ulong xs = left; xs != 0 && bounded; xs &= xs - 1)
                        {
                            token.ThrowIfCancellationRequested();
                            int x = System.Numerics.BitOperations.TrailingZeroCount(xs);
                            for (ulong ys = right; ys != 0; ys &= ys - 1)
                            {
                                if (--pairs < 0) return false;
                                int y = System.Numerics.BitOperations.TrailingZeroCount(ys);
                                int result = instruction.Opcode switch
                                {
                                    BehavioralOpcode.Add => x + y,
                                    BehavioralOpcode.Subtract => x - y,
                                    BehavioralOpcode.BitwiseAnd => x & y,
                                    BehavioralOpcode.BitwiseOr => x | y,
                                    BehavioralOpcode.BitwiseXor => x ^ y,
                                    BehavioralOpcode.Divide => y == 0 ? -1 : x / y,
                                    BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight =>
                                        BehavioralScalarOperationRules.ShiftAddressCell(x, y,
                                            instruction.Opcode == BehavioralOpcode.ShiftLeft),
                                    _ => x * y
                                };
                                if (shiftCount && (instruction.Opcode != BehavioralOpcode.Divide || y != 0))
                                    result &= 31;
                                if (result < 0 || result >= elementCount)
                                {
                                    bounded = false;
                                    break;
                                }
                                image |= 1UL << result;
                            }
                        }
                        if (bounded && image != 0)
                        {
                            selectedCells = image;
                            sawSelect = leftSelect || rightSelect;
                            return true;
                        }
                    }
                    // Other instructions may be leaves only when the bit proof
                    // already confines every result to this bank.
                }
                if (!masks.TryGetValue(id, out var bits)) return false;
                if (shiftCount) bits = (bits.Must & 31u, bits.May & 31u);
                if ((bits.May & 0x80000000u) != 0 || bits.May >= (uint)elementCount)
                    return false;
                for (uint cell = 0; cell <= bits.May; cell++)
                    if ((cell & bits.Must) == bits.Must && (cell & ~bits.May) == 0)
                        selectedCells |= 1UL << (int)cell;
                return selectedCells != 0;
            }
            finally { active.Remove(id); }
        }

        // SSA IDs are unique across frames. Refine only the address at its use
        // inside the proved loop body, never the header phi on the exit edge.
        Dictionary<string, TransactionGuard> guards = new(StringComparer.Ordinal);
        guardSelectors = guards;
        Dictionary<string, TransactionAddressRange> ranges = new(StringComparer.Ordinal);
        Span<(long Scale, long Offset)> steps = stackalloc (long, long)[32];
        foreach (BehavioralMemoryOperation effect in function.MemoryOperations)
        {
            token.ThrowIfCancellationRequested();
            string? guardId = effect switch
            {
                BehavioralMemoryReadOperation load => load.GuardValueId,
                BehavioralMemoryWriteOperation store => store.GuardValueId,
                _ => null
            };
            if (guardId is not null && !guards.ContainsKey(guardId))
            {
                var guard = SelectorRoot(effect.BlockId, guardId, effect.Order);
                guards.Add(guardId, new(guard.Test, !guard.Inverted));
            }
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
            long? thirdSeed = null;
            long? tailFirst = null;
            int trips = 0;
            int selectedBudget = 64, pairBudget = 4096;
            bool selectedAddress = false;
            ImmutableDictionary<string, ulong>? cellsByParent = null;
            // Bind all block arguments to the same predecessor. For example,
            // (3,1) and (4,2) can only yield 2 under subtraction.
            if (ForwardJoin(effect.BlockId) && predecessors[effect.BlockId].Count > 1)
            {
                var partitions = ImmutableDictionary.CreateBuilder<string, ulong>(StringComparer.Ordinal);
                foreach (string parent in predecessors[effect.BlockId].Order(StringComparer.Ordinal))
                {
                    if (!TryBoundedSelection(effect.BlockId, parent, target.ElementCount, effect.IndexValueId, effect.Order, 0,
                            ref selectedBudget, ref pairBudget, new(StringComparer.Ordinal), out ulong partition,
                            out bool selected) || !selected) break;
                    partitions.Add(parent, partition);
                }
                if (partitions.Count == predecessors[effect.BlockId].Count)
                {
                    cellsByParent = partitions.ToImmutable();
                    foreach (ulong partition in partitions.Values) cells |= partition;
                    selectedAddress = true;
                }
            }
            if (!selectedAddress)
            {
                selectedBudget = 64;
                pairBudget = 4096;
                selectedAddress = TryBoundedSelection(effect.BlockId, null, target.ElementCount, effect.IndexValueId,
                    effect.Order, 0, ref selectedBudget, ref pairBudget, new(StringComparer.Ordinal),
                    out ulong selectedCells, out bool selectedHasBranch) && selectedHasBranch;
                if (selectedAddress) cells = selectedCells;
            }
            TransactionAddressPartition? byCondition = null;
            int searchBudget = 32;
            List<TransactionSelector> tests = new(3);
            FindSelectors(effect.BlockId, effect.IndexValueId, effect.Order, ref searchBudget, tests);
            // Require a complete table. If the wider proof runs out of budget,
            // retry the original single-selector split, unioning unbound arms.
            for (int width = tests.Count; width > 0; width = width > 1 ? 1 : 0)
            {
                ImmutableArray<TransactionSelector> selectors = [.. tests.Take(width)];
                ulong[] rows = new ulong[1 << width];
                int visits = width == 1 ? 64 : 256, products = 4096;
                ulong combined = 0;
                int assignment = 0;
                for (; assignment < rows.Length; assignment++)
                {
                    token.ThrowIfCancellationRequested();
                    if (!TryBoundedSelection(effect.BlockId, null, target.ElementCount, effect.IndexValueId, effect.Order, 0,
                            ref visits, ref products, new(StringComparer.Ordinal), out ulong row, out bool selected,
                            binding: (selectors, assignment, effect.BlockId)) || !selected || row == 0) break;
                    rows[assignment] = row;
                    combined |= row;
                }
                if (assignment != rows.Length) continue;
                byCondition = new(effect.BlockId, selectors, [.. rows]);
                cells = selectedAddress ? cells & combined : combined;
                selectedAddress = true;
                break;
            }
            if (!selectedAddress && address.May >= target.ElementCount)
            {
                root ??= TransactionLoopBound.Derive(function, string.Empty, null);
                RamLoopBound? compositeLoop = null;
                long compositeLast = 0;
                foreach (RamLoopBound candidate in root.AllLoops())
                    if (TryComposite(candidate, effect.BlockId, effect.IndexValueId, effect.Order,
                        out long compositeFirst, out compositeLast, out long? compositeSecond, out long? compositeThird, out long? compositeTail))
                    {
                        compositeLoop = candidate;
                        first = compositeFirst;
                        secondSeed = compositeSecond;
                        thirdSeed = compositeThird;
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
                            out long delta, out long? originSecond, out long? originThird, out long? originTail))
                        {
                            loop = candidate;
                            induction = phi;
                            first = origin;
                            stride = delta;
                            secondSeed = originSecond;
                            thirdSeed = originThird;
                            tailFirst = originTail;
                            break;
                        }
                    if (loop is null)
                        throw new InvalidDataException("Transaction index is not proven within its logical bank.");
                    trips = loop.MaximumIterations;
                    if (trips == 1) { secondSeed = null; thirdSeed = null; tailFirst = null; }
                    else if (trips <= 2 && secondSeed.HasValue) tailFirst = null;
                    if (trips <= 2) thirdSeed = null;
                    if (trips <= 3 && thirdSeed.HasValue) tailFirst = null;
                    if (trips > (thirdSeed.HasValue ? 3 : 2) && secondSeed.HasValue && tailFirst is null)
                        throw new InvalidDataException("Transaction induction proof is missing its affine tail.");
                    long legacyLast = thirdSeed is long third
                        ? trips == 3 ? third : tailFirst!.Value + (long)(trips - 4) * stride
                        : secondSeed is long second
                        ? trips <= 2 ? (trips == 1 ? first : second) : tailFirst!.Value + (long)(trips - 3) * stride
                        : tailFirst is long initialTail
                            ? trips == 1 ? first : initialTail + (long)(trips - 2) * stride
                            : first + (trips - 1L) * stride;
                    while (count != 0)
                    {
                        var transform = steps[--count];
                        long firstProduct = first * transform.Scale;
                        long secondProduct = secondSeed is long secondValue ? secondValue * transform.Scale : 0;
                        long thirdProduct = thirdSeed is long thirdValue ? thirdValue * transform.Scale : 0;
                        long tailProduct = tailFirst is long tail ? tail * transform.Scale : 0;
                        long lastProduct = legacyLast * transform.Scale;
                        if (firstProduct < int.MinValue || firstProduct > int.MaxValue ||
                            secondSeed.HasValue && (secondProduct < int.MinValue || secondProduct > int.MaxValue) ||
                            thirdSeed.HasValue && (thirdProduct < int.MinValue || thirdProduct > int.MaxValue) ||
                            tailFirst.HasValue && (tailProduct < int.MinValue || tailProduct > int.MaxValue) ||
                            lastProduct < int.MinValue || lastProduct > int.MaxValue)
                            throw new InvalidDataException("Transaction induction address product overflows Int32.");
                        first = firstProduct + transform.Offset;
                        if (secondSeed is not null) secondSeed = secondProduct + transform.Offset;
                        if (thirdSeed is not null) thirdSeed = thirdProduct + transform.Offset;
                        if (tailFirst is not null) tailFirst = tailProduct + transform.Offset;
                        legacyLast = lastProduct + transform.Offset;
                        if (first < int.MinValue || first > int.MaxValue || legacyLast < int.MinValue || legacyLast > int.MaxValue ||
                            secondSeed is < int.MinValue or > int.MaxValue ||
                            thirdSeed is < int.MinValue or > int.MaxValue ||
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
                if (trips > 2 && thirdSeed is long thirdAddress && (thirdAddress < 0 || thirdAddress >= target.ElementCount))
                    throw new InvalidDataException("Transaction induction address exceeds its logical bank.");
                int affineStart = thirdSeed.HasValue ? 3 : secondSeed.HasValue ? 2 : tailFirst.HasValue ? 1 : 0;
                if (trips > (thirdSeed.HasValue ? 3 : 2) && secondSeed.HasValue && tailFirst is null)
                    throw new InvalidDataException("Transaction induction proof is missing its affine tail.");
                long progressionStart = tailFirst ?? first;
                if (trips > affineStart && (progressionStart < 0 || progressionStart >= target.ElementCount))
                    throw new InvalidDataException("Transaction induction address exceeds its logical bank.");
                int countInProgression = Math.Max(0, trips - affineStart);
                stride = countInProgression <= 1 ? 0 : (last - progressionStart) / (countInProgression - 1);
                cells = 1UL << (int)first;
                if (trips > 1 && secondSeed is long secondCell) cells |= 1UL << (int)secondCell;
                if (trips > 2 && thirdSeed is long thirdCell) cells |= 1UL << (int)thirdCell;
                if (trips > affineStart) cells |= 1UL << (int)progressionStart;
                if (stride != 0)
                    for (int trip = 1; trip < countInProgression; trip++)
                        cells |= 1UL << (int)(progressionStart + trip * stride);
            }
            else if (!selectedAddress)
            {
                for (int cell = 0; cell < target.ElementCount; cell++)
                    if (((uint)cell & address.Must) == address.Must && ((uint)cell & ~address.May) == 0)
                        cells |= 1UL << cell;
            }
            if (cells == 0) throw new InvalidDataException("Inconsistent transaction address facts.");
            ranges[effect.IndexValueId] = new(cells, induction, first, stride, trips)
            {
                SecondSeed = secondSeed,
                ThirdSeed = thirdSeed,
                TailFirst = tailFirst,
                JoinBlock = cellsByParent is null ? null : effect.BlockId,
                CellsByParent = cellsByParent,
                CellsByCondition = byCondition
            };
        }
        return ranges;
    }

    private readonly record struct RecurrenceStep(BehavioralOpcode? Opcode = null, int? Constant = null, int? Dependency = null);

    private static bool TryEvaluateRecurrence(List<RecurrenceStep> steps, ReadOnlySpan<long> inputs,
        bool slope, out long result)
    {
        result = 0;
        Span<(Int128 Value, int Literal)> stack = stackalloc (Int128, int)[9];
        int count = 0;
        foreach (var step in steps)
        {
            if (step.Dependency is int slot)
            {
                stack[count++] = (inputs[slot], 0);
                continue;
            }
            if (step.Constant is int literal)
            {
                stack[count++] = (slope ? 0 : literal, literal);
                continue;
            }
            var right = stack[--count];
            var left = stack[--count];
            Int128 value = step.Opcode switch
            {
                BehavioralOpcode.Add => left.Value + right.Value,
                BehavioralOpcode.Subtract => left.Value - right.Value,
                _ when !slope => left.Value * right.Value,
                _ => left.Value * right.Literal
            };
            long minimum = slope ? -(long)uint.MaxValue : int.MinValue;
            long maximum = slope ? uint.MaxValue : int.MaxValue;
            if (value < minimum || value > maximum) return false;
            stack[count++] = (value, 0);
        }
        result = (long)stack[0].Value;
        return true;
    }

}
