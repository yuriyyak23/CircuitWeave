using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Reconstructs the induction argument from SSA, independently of source syntax.
/// Called after TransactionMemoryVersions.Check. Removing the latch edges leaves
/// increasing block ordinals, so each of at most bound+1 segments visits each block once.</summary>
internal static class TransactionLoopBound
{
    internal static (int Minimum, int Maximum)? DynamicShiftBounds(int minimum, int maximum,
        int countMinimum, int countMaximum, BehavioralOpcode opcode, bool logical = false)
    {
        if (minimum > maximum || countMinimum > countMaximum ||
            opcode is not (BehavioralOpcode.ShiftLeft or BehavioralOpcode.ShiftRight) ||
            logical && opcode != BehavioralOpcode.ShiftRight) return null;
        long lower = long.MaxValue, upper = long.MinValue;
        for (long candidate = countMinimum; candidate <= Math.Min((long)countMaximum, (long)countMinimum + 31); candidate++)
        {
            int residue = (int)(candidate & 31);
            long low, high;
            if (logical && residue != 0)
            {
                if (minimum < 0 && maximum >= 0)
                {
                    low = 0;
                    high = uint.MaxValue >> residue;
                }
                else
                {
                    low = unchecked((uint)minimum) >> residue;
                    high = unchecked((uint)maximum) >> residue;
                }
            }
            else if (opcode == BehavioralOpcode.ShiftRight)
            {
                low = minimum >> residue;
                high = maximum >> residue;
            }
            else
            {
                low = (long)minimum << residue;
                high = (long)maximum << residue;
            }
            if (low < int.MinValue || high > int.MaxValue) return null;
            lower = Math.Min(lower, low);
            upper = Math.Max(upper, high);
        }
        return lower <= upper ? ((int)lower, (int)upper) : null;
    }

    internal static (long Low, long High) ProductBounds(int leftMin, int leftMax, int rightMin, int rightMax)
    {
        long minMin = (long)leftMin * rightMin;
        long minMax = (long)leftMin * rightMax;
        long maxMin = (long)leftMax * rightMin;
        long maxMax = (long)leftMax * rightMax;
        return (Math.Min(Math.Min(minMin, minMax), Math.Min(maxMin, maxMax)),
            Math.Max(Math.Max(minMin, minMax), Math.Max(maxMin, maxMax)));
    }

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
                    BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual) || comparison.Operands is not [var comparisonLeft, var comparisonRight] ||
                !comparison.Type.IsBoolean || comparison.Type.Width != 1 ||
                comparison.Type.ClrType is not ("bool" or "global::System.Boolean")) throw Invalid();
            if (comparison.Opcode is BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual)
                (comparisonLeft, comparisonRight) = (comparisonRight, comparisonLeft);
            Dictionary<(string BlockId, string Id), BehavioralBlockArgument> arguments = body.BlockArguments.ToDictionary(p => (p.BlockId, p.Id));
            bool descending = !arguments.ContainsKey((header.Id, comparisonLeft));
            if (descending) (comparisonLeft, comparisonRight) = (comparisonRight, comparisonLeft);
            if (!arguments.TryGetValue((header.Id, comparisonLeft), out BehavioralBlockArgument? induction) ||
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
            if (arguments.TryGetValue((header.Id, comparisonRight), out BehavioralBlockArgument? invariant))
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
                comparisonRight = sourceValue.Value;
            }
            BehavioralInstruction bound = Definition(owner, comparisonRight);
            if (bound.Type != induction.Type || comparison.EffectOrder is null || bound.EffectOrder is null ||
                owner == header && bound.EffectOrder >= comparison.EffectOrder) throw Invalid();
            int? input = null;
            int iterations;
            if (bound.Opcode == BehavioralOpcode.Constant && bound.ConstantBits is { } bits && bits <= RamLoopBound.IterationLimit)
                iterations = (int)bits;
            else if (bound is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.ZeroExtend,
                         Operands: [var unsignedSource] } && Definition(owner, unsignedSource) is { Opcode: BehavioralOpcode.Argument,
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
            else if (bound.Opcode is BehavioralOpcode.Convert or BehavioralOpcode.Add or BehavioralOpcode.Subtract or
                     BehavioralOpcode.Multiply or BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or
                     BehavioralOpcode.BitwiseXor or BehavioralOpcode.ShiftRight or BehavioralOpcode.ShiftLeft or
                     BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement)
            {
                int remaining = 256;
                var (sourceOrdinal, _, sourceMaximum, _) = Range(bound, 0);
                if (sourceMaximum < 0 || sourceMaximum > RamLoopBound.IterationLimit) throw Invalid();
                input = sourceOrdinal;
                iterations = sourceMaximum;

                static uint PossibleBits(uint? mask, int maximum) => mask ?? (maximum == 0 ? 0u :
                    uint.MaxValue >> System.Numerics.BitOperations.LeadingZeroCount((uint)maximum));

                (int Ordinal, int Minimum, int Maximum, uint? MayBits) Range(BehavioralInstruction instruction, int depth)
                {
                    if (depth > 8 || --remaining < 0 || instruction.Type != induction.Type || instruction.EffectOrder is not int order)
                        throw Invalid();
                    if (instruction is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Reinterpret,
                            Operands: [var shiftId] })
                    {
                        BehavioralInstruction shift = Definition(owner, shiftId);
                        if (shift is not { Opcode: BehavioralOpcode.ShiftRight, Type: { Width: 32, IsSigned: false }, Operands: [var inputBitsId, var countId] } ||
                            shift.EffectOrder is not int shiftOrder || shiftOrder >= order ||
                            Definition(owner, countId) is not { Type: { Width: 32, IsSigned: true } } logicalCount ||
                            logicalCount.EffectOrder is not int countOrder || countOrder >= shiftOrder ||
                            Definition(owner, inputBitsId) is not { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Reinterpret,
                                Type: { Width: 32, IsSigned: false }, Operands: [var signedInputId] } inputBits ||
                            inputBits.EffectOrder is not int inputBitsOrder || inputBitsOrder >= shiftOrder)
                            throw Invalid();
                        BehavioralInstruction signedInput = Definition(owner, signedInputId);
                        if (signedInput.Type != induction.Type || signedInput.EffectOrder is not int signedInputOrder || signedInputOrder >= inputBitsOrder)
                            throw Invalid();
                        if (logicalCount.Opcode != BehavioralOpcode.Constant)
                        {
                            var logicalInputRange = SignedInputRange(signedInput, depth);
                            var logicalCountRange = SignedInputRange(logicalCount, depth);
                            if (logicalInputRange.Ordinal != logicalCountRange.Ordinal) throw Invalid();
                            var logicalBounds = DynamicShiftBounds(logicalInputRange.Minimum, logicalInputRange.Maximum,
                                logicalCountRange.Minimum, logicalCountRange.Maximum, BehavioralOpcode.ShiftRight, logical: true);
                            if (logicalBounds is not { } provenLogicalBounds) throw Invalid();
                            return (logicalInputRange.Ordinal, provenLogicalBounds.Minimum, provenLogicalBounds.Maximum, null);
                        }
                        if (logicalCount.ConstantBits is not { } logicalBits || logicalBits < 0 || logicalBits > uint.MaxValue)
                            throw Invalid();
                        int amount = (int)((uint)logicalBits & 31);
                        if (amount == 0) return Range(signedInput, depth + 1);
                        var inputRange = signedInput is { Opcode: BehavioralOpcode.Argument,
                            ArgumentOrdinal: int formalOrdinal, Type: { Width: 32, IsSigned: true } } &&
                            (uint)formalOrdinal < (uint)boundary.Parameters.Count && boundary.Parameters[formalOrdinal].Ordinal == formalOrdinal &&
                            boundary.Parameters[formalOrdinal].Type == signedInput.Type
                            ? (formalOrdinal, int.MinValue, int.MaxValue, (uint?)null)
                            : Range(signedInput, depth + 1);
                        (int ordinal, int minimum, int maximum, uint? inputMayBits) = inputRange;
                        uint unsignedMinimum = unchecked((uint)minimum), unsignedMaximum = unchecked((uint)maximum);
                        uint? shiftedMayBits = inputMayBits >> amount;
                        return minimum < 0 && maximum >= 0
                            ? (ordinal, 0, (int)(uint.MaxValue >> amount), shiftedMayBits)
                            : (ordinal, (int)(unsignedMinimum >> amount), (int)(unsignedMaximum >> amount), shiftedMayBits);
                    }
                    if (instruction.Opcode is BehavioralOpcode.ShiftRight or BehavioralOpcode.ShiftLeft)
                    {
                        if (instruction.Operands is not [var value, var count]) throw Invalid();
                        BehavioralInstruction source = Definition(owner, value), shiftCount = Definition(owner, count);
                        if (source.Type != induction.Type || shiftCount.Type != induction.Type ||
                            source.EffectOrder is not int sourceOrder || shiftCount.EffectOrder is not int countOrder ||
                            sourceOrder >= order || countOrder >= order) throw Invalid();
                        if (shiftCount.Opcode != BehavioralOpcode.Constant)
                        {
                            var (valueOrdinal, valueMinimum, valueMaximum, _) = Range(source, depth + 1);
                            var countRange = shiftCount is { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int argumentOrdinal,
                                    Type: { Width: 32, IsSigned: true } } &&
                                (uint)argumentOrdinal < (uint)boundary.Parameters.Count &&
                                boundary.Parameters[argumentOrdinal].Ordinal == argumentOrdinal &&
                                boundary.Parameters[argumentOrdinal].Type == shiftCount.Type
                                    ? (argumentOrdinal, int.MinValue, int.MaxValue, (uint?)null)
                                    : Range(shiftCount, depth + 1);
                            var (countOrdinal, countMinimum, countMaximum, _) = countRange;
                            if (valueOrdinal != countOrdinal) throw Invalid();
                            var shiftBounds = DynamicShiftBounds(valueMinimum, valueMaximum, countMinimum, countMaximum, instruction.Opcode);
                            if (shiftBounds is not { } provenShiftBounds) throw Invalid();
                            return (valueOrdinal, provenShiftBounds.Minimum, provenShiftBounds.Maximum, null);
                        }
                        if (shiftCount.ConstantBits is not { } countBits || countBits < 0 || countBits > uint.MaxValue)
                            throw Invalid();
                        int amount = (int)((uint)countBits & 31);
                        var (ordinal, minimum, maximum, mayBits) = Range(source, depth + 1);
                        if (amount == 0) return (ordinal, minimum, maximum, mayBits);
                        uint? nonnegativeBits = mayBits is <= int.MaxValue ? mayBits : null;
                        if (instruction.Opcode == BehavioralOpcode.ShiftRight)
                            return (ordinal, minimum >> amount, maximum >> amount, nonnegativeBits >> amount);
                        long shiftedMinimum = (long)minimum << amount;
                        long shiftedMaximum = (long)maximum << amount;
                        if (shiftedMinimum < int.MinValue || shiftedMaximum > int.MaxValue) throw Invalid();
                        return (ordinal, (int)shiftedMinimum, (int)shiftedMaximum, nonnegativeBits << amount);
                    }
                    if (instruction.Opcode is BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement)
                    {
                        if (instruction.Operands is not [var unaryValue]) throw Invalid();
                        BehavioralInstruction unarySource = Definition(owner, unaryValue);
                        if (unarySource.Type != induction.Type || unarySource.Type is not { Width: 32, IsSigned: true } ||
                            unarySource.EffectOrder is not int unarySourceOrder || unarySourceOrder >= order)
                            throw Invalid();
                        var (unaryOrdinal, unaryMinimum, unaryMaximum, _) =
                            instruction.Opcode == BehavioralOpcode.OnesComplement && unarySource is
                                { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int complementOrdinal } &&
                            (uint)complementOrdinal < (uint)boundary.Parameters.Count &&
                            boundary.Parameters[complementOrdinal].Ordinal == complementOrdinal &&
                            boundary.Parameters[complementOrdinal].Type == unarySource.Type
                                ? (complementOrdinal, int.MinValue, int.MaxValue, (uint?)null) : Range(unarySource, depth + 1);
                        if (instruction.Opcode == BehavioralOpcode.OnesComplement)
                            return (unaryOrdinal, ~unaryMaximum, ~unaryMinimum, null);
                        if (unaryMinimum == int.MinValue) throw Invalid();
                        return (unaryOrdinal, -unaryMaximum, -unaryMinimum, null);
                    }
                    if (instruction.Opcode == BehavioralOpcode.BitwiseAnd && instruction.Operands is [var andLeftId, var andRightId])
                    {
                        BehavioralInstruction andLeft = Definition(owner, andLeftId);
                        BehavioralInstruction andRight = Definition(owner, andRightId);
                        if (andLeft.Opcode != BehavioralOpcode.Constant && andRight.Opcode != BehavioralOpcode.Constant)
                        {
                            if (andLeft.Type != induction.Type || andRight.Type != induction.Type ||
                                andLeft.EffectOrder is not int andLeftOrder || andRight.EffectOrder is not int andRightOrder ||
                                andLeftOrder >= order || andRightOrder >= order) throw Invalid();
                            var (leftOrdinal, leftMinimum, leftMaximum, leftMayBits) = Range(andLeft, depth + 1);
                            var (rightOrdinal, rightMinimum, rightMaximum, rightMayBits) = Range(andRight, depth + 1);
                            if (leftOrdinal != rightOrdinal || leftMinimum < 0 && rightMinimum < 0) throw Invalid();
                            uint leftBits = leftMinimum < 0 && leftMayBits is null
                                ? uint.MaxValue : PossibleBits(leftMayBits, leftMaximum);
                            uint rightBits = rightMinimum < 0 && rightMayBits is null
                                ? uint.MaxValue : PossibleBits(rightMayBits, rightMaximum);
                            uint combinedBits = leftBits & rightBits;
                            if (combinedBits > int.MaxValue) throw Invalid();
                            int combinedUpper = (int)combinedBits;
                            if (leftMinimum >= 0) combinedUpper = Math.Min(combinedUpper, leftMaximum);
                            if (rightMinimum >= 0) combinedUpper = Math.Min(combinedUpper, rightMaximum);
                            return (leftOrdinal, 0, combinedUpper, combinedBits);
                        }
                    }
                    if (instruction.Opcode is BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor)
                    {
                        if (instruction.Operands is not [var bitwiseLeftId, var bitwiseRightId]) throw Invalid();
                        BehavioralInstruction bitwiseLeft = Definition(owner, bitwiseLeftId);
                        BehavioralInstruction bitwiseRight = Definition(owner, bitwiseRightId);
                        if (bitwiseLeft.Type != induction.Type || bitwiseRight.Type != induction.Type ||
                            bitwiseLeft.EffectOrder is not int bitwiseLeftOrder ||
                            bitwiseRight.EffectOrder is not int bitwiseRightOrder ||
                            bitwiseLeftOrder >= order || bitwiseRightOrder >= order) throw Invalid();
                        BehavioralInstruction bitwiseLiteral = bitwiseLeft.Opcode == BehavioralOpcode.Constant
                            ? bitwiseLeft : bitwiseRight;
                        BehavioralInstruction bitwiseSource = bitwiseLeft.Opcode == BehavioralOpcode.Constant
                            ? bitwiseRight : bitwiseLeft;
                        if (bitwiseLeft.Opcode != BehavioralOpcode.Constant && bitwiseRight.Opcode != BehavioralOpcode.Constant)
                        {
                            var (leftOrdinal, leftMinimum, leftMaximum, leftMayBits) = Range(bitwiseLeft, depth + 1);
                            var (rightOrdinal, rightMinimum, rightMaximum, rightMayBits) = Range(bitwiseRight, depth + 1);
                            if (leftOrdinal != rightOrdinal) throw Invalid();
                            if (instruction.Opcode == BehavioralOpcode.BitwiseXor && leftMaximum < 0 && rightMaximum < 0)
                            {
                                uint negativeMask = PossibleBits(null, ~leftMinimum) | PossibleBits(null, ~rightMinimum);
                                return (leftOrdinal, 0, (int)negativeMask, negativeMask);
                            }
                            if (leftMinimum < 0 || rightMinimum < 0) throw Invalid();
                            uint combinedMask = PossibleBits(leftMayBits, leftMaximum) | PossibleBits(rightMayBits, rightMaximum);
                            if (combinedMask > int.MaxValue) throw Invalid();
                            int combinedLower = instruction.Opcode == BehavioralOpcode.BitwiseOr
                                ? Math.Max(leftMinimum, rightMinimum) : 0;
                            return (leftOrdinal, combinedLower, (int)combinedMask, combinedMask);
                        }
                        if (bitwiseLiteral is not { Opcode: BehavioralOpcode.Constant, ConstantBits: { } bitwiseBits } ||
                            bitwiseBits < 0 || bitwiseBits > int.MaxValue) throw Invalid();
                        var (bitwiseOrdinal, bitwiseMinimum, bitwiseMaximum, sourceMayBits) = Range(bitwiseSource, depth + 1);
                        if (bitwiseMinimum < 0) throw Invalid();
                        uint combinedBits = PossibleBits(sourceMayBits, bitwiseMaximum) | (uint)bitwiseBits;
                        if (combinedBits > int.MaxValue) throw Invalid();
                        int bitwiseLower = instruction.Opcode == BehavioralOpcode.BitwiseOr ? (int)bitwiseBits : 0;
                        return (bitwiseOrdinal, bitwiseLower, (int)combinedBits, combinedBits);
                    }
                    if (instruction.Opcode is not (BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply))
                        return FormalOperand(instruction, depth, order);
                    if (instruction.Operands is not [var a, var b]) throw Invalid();
                    BehavioralInstruction left = Definition(owner, a), right = Definition(owner, b);
                    if (left.Type != induction.Type || right.Type != induction.Type ||
                        left.EffectOrder is not int lo || right.EffectOrder is not int ro || lo >= order || ro >= order)
                        throw Invalid();
                    bool constantLeft = left.Opcode == BehavioralOpcode.Constant;
                    if (!constantLeft && right.Opcode != BehavioralOpcode.Constant)
                    {
                        var (leftOrdinal, leftMin, leftMax, _) = Range(left, depth + 1);
                        var (rightOrdinal, rightMin, rightMax, _) = Range(right, depth + 1);
                        if (leftOrdinal != rightOrdinal) throw Invalid();
                        (long low, long high) = instruction.Opcode switch
                        {
                            BehavioralOpcode.Add => ((long)leftMin + rightMin, (long)leftMax + rightMax),
                            BehavioralOpcode.Subtract => ((long)leftMin - rightMax, (long)leftMax - rightMin),
                            BehavioralOpcode.Multiply => ProductBounds(leftMin, leftMax, rightMin, rightMax),
                            _ => throw Invalid()
                        };
                        if (low < int.MinValue || high > int.MaxValue) throw Invalid();
                        return (leftOrdinal, (int)low, (int)high, null);
                    }
                    BehavioralInstruction literal = constantLeft ? left : right;
                    if (literal is not { Opcode: BehavioralOpcode.Constant, ConstantBits: { } literalBits } ||
                        literalBits < 0 || literalBits > uint.MaxValue) throw Invalid();
                    int literalAmount = unchecked((int)(uint)literalBits);
                    (int innerOrdinal, int innerMin, int innerMax, _) = Range(constantLeft ? right : left, depth + 1);
                    long min = innerMin, max = innerMax;
                    (long lower, long upper) = instruction.Opcode switch
                    {
                        BehavioralOpcode.Add => (min + literalAmount, max + literalAmount),
                        BehavioralOpcode.Subtract when constantLeft => (literalAmount - max, literalAmount - min),
                        BehavioralOpcode.Subtract => (min - literalAmount, max - literalAmount),
                        BehavioralOpcode.Multiply => (Math.Min(min * literalAmount, max * literalAmount), Math.Max(min * literalAmount, max * literalAmount)),
                        _ => throw Invalid()
                    };
                    if (lower < int.MinValue || upper > int.MaxValue) throw Invalid();
                    return (innerOrdinal, (int)lower, (int)upper, null);
                }

                (int Ordinal, int Minimum, int Maximum, uint? MayBits) SignedInputRange(BehavioralInstruction input, int depth)
                {
                    if (input is { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int inputOrdinal,
                            Type: { Width: 32, IsSigned: true } } &&
                        (uint)inputOrdinal < (uint)boundary.Parameters.Count &&
                        boundary.Parameters[inputOrdinal].Ordinal == inputOrdinal &&
                        boundary.Parameters[inputOrdinal].Type == input.Type && input.Type == induction.Type)
                        return (inputOrdinal, int.MinValue, int.MaxValue, null);
                    return Range(input, depth + 1);
                }

                (int Ordinal, int Minimum, int Maximum, uint? MayBits) FormalOperand(BehavioralInstruction operand, int depth, int operandOrder)
                {
                    if (operand is { Opcode: BehavioralOpcode.BitwiseAnd, Operands: [var a, var b] })
                    {
                        BehavioralInstruction formal = Definition(owner, a);
                        BehavioralInstruction mask = Definition(owner, b);
                        if (formal.Opcode == BehavioralOpcode.Constant) (formal, mask) = (mask, formal);
                        if (mask is not { Opcode: BehavioralOpcode.Constant, ConstantBits: { } maskBits } ||
                            mask.Type != induction.Type || maskBits < 0 || maskBits > RamLoopBound.IterationLimit ||
                            mask.EffectOrder is not int maskOrder || maskOrder >= operandOrder ||
                            formal.EffectOrder is not int sourceOrder || sourceOrder >= operandOrder)
                            throw Invalid();
                        if (formal.Opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or
                            BehavioralOpcode.Multiply or BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or
                            BehavioralOpcode.BitwiseXor or BehavioralOpcode.ShiftRight or BehavioralOpcode.ShiftLeft or
                            BehavioralOpcode.Negate or BehavioralOpcode.OnesComplement ||
                            formal is { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Reinterpret })
                        {
                            var (maskedOrdinal, _, _, _) = Range(formal, depth + 1);
                            return (maskedOrdinal, 0, (int)maskBits, (uint)maskBits);
                        }
                        formal = PromotedFormal(formal, allowInt: true, operandOrder);
                        return (formal.ArgumentOrdinal!.Value, 0, (int)maskBits, (uint)maskBits);
                    }
                    BehavioralInstruction narrowArgument = PromotedFormal(operand, allowInt: false, null);
                    return (narrowArgument.ArgumentOrdinal!.Value,
                        narrowArgument.Type.IsSigned ? sbyte.MinValue : byte.MinValue,
                        narrowArgument.Type.IsSigned ? sbyte.MaxValue : byte.MaxValue, null);
                }

                BehavioralInstruction PromotedFormal(BehavioralInstruction operand, bool allowInt, int? beforeOrder)
                {
                    if (operand.Type != induction.Type || operand.EffectOrder is not int formalOrder ||
                        beforeOrder is int limit && formalOrder >= limit) throw Invalid();
                    BehavioralInstruction formalArgument = operand;
                    if (operand is { Opcode: BehavioralOpcode.Convert, Operands: [var conversionSource] })
                    {
                        formalArgument = Definition(owner, conversionSource);
                        if (formalArgument.EffectOrder is not int argumentOrder || argumentOrder >= formalOrder ||
                            formalArgument.Type.Width != 8 || operand.ConversionKind != (formalArgument.Type.IsSigned
                                ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend))
                            throw Invalid();
                    }
                    else if (!allowInt) throw Invalid();
                    if (formalArgument is not { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int formalOrdinal } ||
                        (uint)formalOrdinal >= (uint)boundary.Parameters.Count ||
                        boundary.Parameters[formalOrdinal].Ordinal != formalOrdinal || boundary.Parameters[formalOrdinal].Type != formalArgument.Type ||
                        formalArgument.Type.Width is not (8 or 32) || formalArgument.Type.Width == 32 && !formalArgument.Type.IsSigned)
                        throw Invalid();
                    return formalArgument;
                }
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
