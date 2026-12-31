using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Executes the bounded, pure scalar subset of a typed BIR state transition against one
/// immutable snapshot, then delegates the selected return's atomic write to the snapshot
/// committer. StartTransaction handles the clocked, single-backedge memory profile.
/// </summary>
internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    public static BehavioralStateSnapshotCommitResult TryEvaluateAndCommit(
        BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot,
        IReadOnlyList<ulong> dataArguments,
        IReadOnlyDictionary<string, BehavioralMemorySnapshotValue>? memorySnapshot = null)
    {
        BehavioralStateSnapshotEvaluationResult evaluation = TryEvaluate(function, snapshot, dataArguments, memorySnapshot);
        if (!evaluation.Accepted || evaluation.ReturnBlockId is null || evaluation.Results is null)
            return new(System.Collections.Immutable.ImmutableDictionary<string, BehavioralStateSnapshotValue>
                .Empty.WithComparers(StringComparer.Ordinal), evaluation.RefusalReason ?? "BIR evaluation refused.");
        BehavioralStateSnapshotCommitResult scalar = BehavioralStateSnapshotCommitter.TryCommitReturn(
            function, snapshot, evaluation.ReturnBlockId, evaluation.Results);
        return scalar.Accepted ? scalar with { MemorySnapshot = evaluation.MemorySnapshot } : scalar;
    }

    public static BehavioralStateSnapshotEvaluationResult TryEvaluate(
        BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot,
        IReadOnlyList<ulong> dataArguments,
        IReadOnlyDictionary<string, BehavioralMemorySnapshotValue>? memorySnapshot = null) =>
        EvaluateCore(function, snapshot, dataArguments, memorySnapshot, null);

    internal static BehavioralStateSnapshotEvaluationResult EvaluateImmediate(BehavioralFunctionBoundary function,
        ushort pc, List<(ushort Address, byte Value)> reads) =>
        EvaluateCore(function, ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty, [pc], null, reads);

    internal static BehavioralStateSnapshotEvaluationResult EvaluateSta(BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot, List<(ushort Address, byte Value)> reads,
        List<(ushort Address, byte Value)> writes) => EvaluateCore(function, snapshot, [], null, reads, writes);

    internal static BehavioralStateSnapshotEvaluationResult EvaluateCma(BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot) =>
        EvaluateCore(function, snapshot, [], null, null, cma: true);

    private static BehavioralStateSnapshotEvaluationResult EvaluateCore(BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot, IReadOnlyList<ulong> dataArguments,
        IReadOnlyDictionary<string, BehavioralMemorySnapshotValue>? memorySnapshot,
        List<(ushort Address, byte Value)>? immediateReads,
        List<(ushort Address, byte Value)>? staWrites = null, bool cma = false)
    {
        BehavioralStateSnapshotEvaluationResult Refuse(string reason) => new(false, reason, null, null);

        if (function is null || snapshot is null || dataArguments is null || function.Parameters is null ||
            function.Results is null || function.StateTargets is null || function.MemoryTargets is null ||
            function.Body?.Blocks is null ||
            function.Body.Blocks.Count is < 1 or > 64 || function.Body.BlockArguments is null ||
            function.StateCommits is null || function.StateTargets.Count > 16 ||
            function.StateTargets.Count == 0 && function.MemoryTargets.Count == 0 ||
            function.Parameters.Count != dataArguments.Count + function.StateTargets.Count ||
            BehavioralStateTransitionEventProjector.ProjectCore(function, immediateReads is not null && staWrites is null, staWrites is not null, cma) is not { Accepted: true } projection)
            return Refuse("A validated typed state boundary, snapshot, and complete non-state argument vector are required.");

        if (memorySnapshot is not null &&
            (memorySnapshot.Count != function.MemoryTargets.Count ||
             function.MemoryTargets.Any(target => !memorySnapshot.ContainsKey(target.Id))))
            return Refuse("The memory snapshot must contain exactly the declared logical targets.");

        ImmutableDictionary<string, BehavioralMemorySnapshotValue>.Builder memories = ImmutableDictionary.CreateBuilder<string, BehavioralMemorySnapshotValue>(StringComparer.Ordinal);
        foreach (BehavioralMemoryRegionTarget target in function.MemoryTargets)
        {
            BehavioralMemorySnapshotValue value;
            if (memorySnapshot is not null && memorySnapshot.TryGetValue(target.Id, out BehavioralMemorySnapshotValue? supplied)) value = supplied;
            else if (!target.InitialElements.IsDefaultOrEmpty)
                value = new(target.BackingRegionId, target.CurrentVersion,
                    System.Collections.Immutable.ImmutableArray.CreateRange(target.InitialElements));
            else return Refuse("An immutable initial memory image or matching snapshot is required.");
            if (value is null || value.BackingRegionId != target.BackingRegionId ||
                value.Version < target.CurrentVersion || value.Elements.IsDefault ||
                value.Elements.Length != target.InitialElements.Length ||
                value.Elements.Any(bits => !FitsWidth(bits, target.ElementType.Width)) || !memories.TryAdd(target.Id, value))
                return Refuse("A memory snapshot does not match the typed logical region, version, extent, or element width.");
        }
        ImmutableDictionary<string, BehavioralMemorySnapshotValue> initialMemories = memories.ToImmutable();
        HashSet<(string Target, int Address)> changedAddresses = new HashSet<(string Target, int Address)>();
        // SSA names are local to one invocation. Only writes advance the
        // persistent snapshot version. A phi selects an edge without a write.
        Dictionary<string, int> memoryVersions = function.MemoryTargets.ToDictionary(t => t.Id, t => t.CurrentVersion,
            StringComparer.Ordinal);
        ILookup<string, BehavioralMemoryPhi> memoryPhis = function.MemoryPhis.ToLookup(phi => phi.BlockId, StringComparer.Ordinal);
        int dataCount = dataArguments.Count;
        Dictionary<string, BehavioralFunctionBodyBlock> blocks = function.Body.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        ILookup<string, BehavioralBlockArgument> phis = function.Body.BlockArguments.ToLookup(argument => argument.BlockId, StringComparer.Ordinal);
        Dictionary<string, BehavioralScalarType> types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (BehavioralBlockArgument phi in function.Body.BlockArguments)
            if (phi is null || !types.TryAdd(phi.Id, phi.Type))
                return Refuse("The typed BIR contains a duplicate or malformed phi value.");
        foreach (BehavioralInstruction instruction in function.Body.Blocks.SelectMany(block => block.Instructions))
            if (instruction is null || !types.TryAdd(instruction.Result, instruction.Type))
                return Refuse("The typed BIR contains a duplicate or malformed SSA definition.");
        foreach (BehavioralMemoryReadOperation read in function.MemoryOperations.OfType<BehavioralMemoryReadOperation>())
            if (!types.TryAdd(read.ResultValueId,
                    function.MemoryTargets.Single(target => target.Id == read.TargetId).ElementType))
                return Refuse("The typed BIR contains a duplicate memory-read SSA definition.");
        Dictionary<string, ulong> values = new Dictionary<string, ulong>(StringComparer.Ordinal);
        BehavioralMemoryOperation[] blockMemoryOperations = [];
        int nextMemoryOperation = 0;
        string? ApplyMemory(BehavioralMemoryOperation operation)
        {
            BehavioralMemoryRegionTarget target = function.MemoryTargets.Single(item => item.Id == operation.TargetId);
            if (!memories.TryGetValue(operation.TargetId, out BehavioralMemorySnapshotValue? memory) ||
                !values.TryGetValue(operation.IndexValueId, out ulong indexBits) ||
                indexBits >= (ulong)target.ElementCount)
                return "A memory operation address or target is unavailable or outside the declared bounds.";
            if (memoryVersions[operation.TargetId] != operation.InputVersion)
                return "A memory operation input version does not match the current transition snapshot.";
            int address = checked((int)indexBits + target.ElementOffset);
            if ((uint)address >= (uint)memory.Elements.Length)
                return "A memory view address exceeds its backing region bounds.";
            string? guardId = operation switch
            {
                BehavioralMemoryReadOperation readGuard => readGuard.GuardValueId,
                BehavioralMemoryWriteOperation writeGuard => writeGuard.GuardValueId,
                _ => null
            };
            bool enabled = true;
            if (guardId is not null)
            {
                if (!values.TryGetValue(guardId, out ulong guardBits))
                    return "A memory operation guard value is unavailable at its effect order.";
                enabled = guardBits != 0;
            }
            if (operation is BehavioralMemoryReadOperation read)
            {
                ulong resultBits;
                if (!enabled)
                {
                    if (read.HoldValueId is null || !values.TryGetValue(read.HoldValueId, out resultBits))
                        return "A disabled memory read requires an available explicit hold value.";
                }
                else if (target.ReadDuringWrite ==
                         CircuitWeave.Contracts.HwReadDuringWrite.NewData &&
                         changedAddresses.Contains((read.TargetId, address)))
                    resultBits = memories[read.TargetId].Elements[address];
                else resultBits = initialMemories[read.TargetId].Elements[address];
                if (!values.TryAdd(read.ResultValueId, resultBits & Mask(target.ElementType.Width)))
                    return "A memory read result SSA value was defined more than once.";
                if (immediateReads is not null)
                {
                    if (nextMemoryOperation == 1) immediateReads.Add((checked((ushort)address), checked((byte)resultBits)));
                    else immediateReads.Add((checked((ushort)address), checked((byte)resultBits)));
                }
            }
            else if (operation is BehavioralMemoryWriteOperation write)
            {
                if (memory.Version == int.MaxValue)
                    return "The persistent memory version is exhausted.";
                int outputVersion = memory.Version + 1;
                if (enabled)
                {
                    if (!values.TryGetValue(write.ValueId, out ulong data))
                        return "A memory write data value is unavailable.";
                    ImmutableArray<ulong>.Builder elements = memory.Elements.ToBuilder();
                    elements[address] = data;
                    staWrites?.Add((checked((ushort)address), checked((byte)data)));
                    memories[write.TargetId] = memory with { Version = outputVersion, Elements = elements.ToImmutable() };
                    changedAddresses.Add((write.TargetId, address));
                }
                else memories[write.TargetId] = memory with { Version = outputVersion };
                memoryVersions[write.TargetId] = write.OutputVersion;
            }
            return null;
        }
        string current = function.Body.EntryBlock;
        string? predecessor = null;

        for (int step = 0; step < blocks.Count; step++)
        {
            if (!blocks.TryGetValue(current, out BehavioralFunctionBodyBlock? block))
                return Refuse("A BIR control-flow edge targets an unknown block.");

            foreach (BehavioralMemoryPhi? phi in memoryPhis[current])
            {
                if (predecessor is null || !phi.IncomingByPredecessor.TryGetValue(predecessor, out int selected) ||
                    memoryVersions[phi.TargetId] != selected)
                    return Refuse("Memory phi does not match the selected predecessor.");
                memoryVersions[phi.TargetId] = phi.OutputVersion;
            }
            foreach (BehavioralBlockArgument phi in phis[current])
            {
                if (predecessor is null || !phi.IncomingByPredecessor.TryGetValue(predecessor, out string? incoming) ||
                    !values.TryGetValue(incoming, out ulong bits) || !values.TryAdd(phi.Id, bits))
                    return Refuse("A BIR phi value has no value for the selected predecessor edge.");
            }

            blockMemoryOperations = projection.MemoryEffects(block.Id).ToArray();
            nextMemoryOperation = 0;
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                while (instruction.EffectOrder is int effectOrder && nextMemoryOperation < blockMemoryOperations.Length &&
                       blockMemoryOperations[nextMemoryOperation].Order < effectOrder)
                    if (ApplyMemory(blockMemoryOperations[nextMemoryOperation++]) is { } memoryError)
                        return Refuse(memoryError);
                List<BehavioralScalarType> operandTypes = new List<BehavioralScalarType>(instruction.Operands.Count);
                foreach (string operandId in instruction.Operands)
                {
                    if (!types.TryGetValue(operandId, out BehavioralScalarType? operandType))
                        return Refuse("A typed BIR operand has no definition.");
                    operandTypes.Add(operandType);
                }
                if (!BehavioralScalarOperationRules.IsExecutableInstruction(instruction, operandTypes))
                    return Refuse("The BIR instruction is outside the executable scalar contract: " + instruction.Opcode);

                ulong Operand(int ordinal)
                {
                    if ((uint)ordinal >= (uint)instruction.Operands.Count ||
                        !values.TryGetValue(instruction.Operands[ordinal], out ulong operand))
                        throw new InvalidDataException("A typed BIR operand is unavailable on the selected path.");
                    return operand;
                }

                ulong mask = Mask(instruction.Type.Width);
                ulong value;
                switch (instruction.Opcode)
                {
                    case BehavioralOpcode.Argument:
                    {
                        if (instruction.ArgumentOrdinal is not int ordinal ||
                            (uint)ordinal >= (uint)function.Parameters.Count ||
                            function.Parameters[ordinal].Type != instruction.Type)
                            return Refuse("A BIR argument has an invalid ordinal or type.");
                        ulong argument;
                        if (ordinal < dataCount)
                        {
                            argument = dataArguments[ordinal];
                            if (!FitsWidth(argument, instruction.Type.Width))
                                return Refuse("A data argument exceeds its declared BIR width.");
                        }
                        else
                        {
                            int targetOrdinal = ordinal - dataCount;
                            BehavioralStateTarget target = function.StateTargets[targetOrdinal];
                            if (!snapshot.TryGetValue(target.Id, out BehavioralStateSnapshotValue? state) ||
                                state is null || state.Type != target.Type || state.Version != target.CurrentVersion ||
                                instruction.Type != target.Type || !FitsWidth(state.Bits, state.Type.Width))
                                return Refuse("A trailing state argument does not match the typed input snapshot.");
                            argument = state.Bits;
                        }
                        value = argument;
                        break;
                    }
                    case BehavioralOpcode.Constant:
                        if (instruction.ConstantBits is not { } constant || constant < 0 || constant > mask)
                            return Refuse("A BIR constant is outside the supported unsigned bit representation.");
                        value = (ulong)constant;
                        break;
                    case BehavioralOpcode.RomRead:
                        if (!values.TryGetValue(instruction.Operands[0], out ulong address) ||
                            address >= (ulong)instruction.RomWords.Length)
                            return Refuse("The ROM address is unavailable or outside its immutable contents.");
                        value = (ulong)instruction.RomWords[(int)address];
                        break;
                    default:
                        try
                        {
                            value = EvaluateOperation(instruction, Operand, types);
                        }
                        catch (InvalidDataException ex)
                        {
                            return Refuse(ex.Message);
                        }
                        break;
                }
                if (!values.TryAdd(instruction.Result, value & mask))
                    return Refuse("The selected BIR path defined an SSA value more than once.");
            }

            while (nextMemoryOperation < blockMemoryOperations.Length)
                if (ApplyMemory(blockMemoryOperations[nextMemoryOperation++]) is { } memoryError)
                    return Refuse(memoryError);

            switch (block.TerminatorKind)
            {
                case BehavioralTerminatorKind.Return:
                {
                    if (block.ReturnValues.Count != function.Results.Count)
                        return Refuse("A selected BIR return has an incomplete result tuple.");
                        BehavioralStateResultValue[] results = new BehavioralStateResultValue[function.Results.Count];
                    for (int ordinal = 0; ordinal < results.Length; ordinal++)
                    {
                        BehavioralFunctionResult result = function.Results[ordinal];
                        if (result.Ordinal != ordinal || !values.TryGetValue(block.ReturnValues[ordinal], out ulong bits) ||
                            !FitsWidth(bits, result.Type.Width))
                            return Refuse("A selected BIR return result is unavailable or malformed.");
                        results[ordinal] = new(ordinal, result.Type, bits);
                    }
                    return new(true, null, block.Id, Array.AsReadOnly(results)) { MemorySnapshot = memories.ToImmutable() };
                }
                case BehavioralTerminatorKind.Branch when block.TrueTarget is not null:
                    predecessor = current;
                    current = block.TrueTarget;
                    break;
                case BehavioralTerminatorKind.ConditionalBranch when block.Condition is not null &&
                    block.TrueTarget is not null && block.FalseTarget is not null &&
                    values.TryGetValue(block.Condition, out ulong condition):
                    predecessor = current;
                    current = condition == 0 ? block.FalseTarget : block.TrueTarget;
                    break;
                default:
                    return Refuse("The selected BIR block has an unsupported or malformed terminator.");
            }
        }

        return Refuse("The selected BIR path did not terminate within the acyclic block bound.");
    }

    private static ulong EvaluateOperation(BehavioralInstruction instruction, Func<int, ulong> operand,
        IReadOnlyDictionary<string, BehavioralScalarType> types)
    {
        ulong left = operand(0);
        ulong right = instruction.Operands.Count > 1 ? operand(1) : 0;
        ulong mask = Mask(instruction.Type.Width);
        return instruction.Opcode switch
        {
            BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus => left,
            BehavioralOpcode.Convert => ConvertValue(left, types[instruction.Operands[0]], instruction),
            BehavioralOpcode.Add => unchecked(left + right),
            BehavioralOpcode.Subtract => unchecked(left - right),
            BehavioralOpcode.Multiply => unchecked(left * right),
            BehavioralOpcode.BitwiseAnd => left & right,
            BehavioralOpcode.BitwiseOr => left | right,
            BehavioralOpcode.BitwiseXor => left ^ right,
            BehavioralOpcode.ShiftLeft => left << ShiftCount(right, instruction.Type.Width),
            BehavioralOpcode.ShiftRight => ShiftRight(left, right, instruction.Type),
            BehavioralOpcode.Equal => left == right ? 1UL : 0UL,
            BehavioralOpcode.NotEqual => left != right ? 1UL : 0UL,
            BehavioralOpcode.LessThan => Compare(left, right, types[instruction.Operands[0]]) < 0 ? 1UL : 0UL,
            BehavioralOpcode.LessThanOrEqual => Compare(left, right, types[instruction.Operands[0]]) <= 0 ? 1UL : 0UL,
            BehavioralOpcode.GreaterThan => Compare(left, right, types[instruction.Operands[0]]) > 0 ? 1UL : 0UL,
            BehavioralOpcode.GreaterThanOrEqual => Compare(left, right, types[instruction.Operands[0]]) >= 0 ? 1UL : 0UL,
            BehavioralOpcode.Negate => unchecked(0UL - left),
            BehavioralOpcode.OnesComplement => ~left,
            BehavioralOpcode.LogicalNot => left == 0 ? 1UL : 0UL,
            BehavioralOpcode.Select => left != 0 ? right : operand(2),
            _ => throw new InvalidDataException("Opcode is outside the diagnostic BIR interpreter subset: " + instruction.Opcode)
        } & mask;
    }

    private static ulong ConvertValue(ulong value, BehavioralScalarType sourceType,
        BehavioralInstruction instruction)
    {
        if (instruction.ConversionKind is not { } kind)
            throw new InvalidDataException("A BIR conversion has no explicit conversion kind.");
        if (kind != BehavioralConversionKind.SignExtend) return value;
        ulong sign = 1UL << (sourceType.Width - 1);
        return (value & sign) == 0 ? value : value | (Mask(instruction.Type.Width) ^ Mask(sourceType.Width));
    }

    private static int Compare(ulong left, ulong right, BehavioralScalarType operandType)
    {
        if (!operandType.IsSigned) return left.CompareTo(right);
        return Signed(left, operandType.Width).CompareTo(Signed(right, operandType.Width));
    }

    private static ulong ShiftRight(ulong value, ulong count, BehavioralScalarType type)
    {
        int shift = ShiftCount(count, type.Width);
        if (!type.IsSigned) return value >> shift;
        return type.Width == 32
            ? unchecked((uint)(unchecked((int)(uint)value) >> shift))
            : unchecked((ulong)(unchecked((long)value) >> shift));
    }

    private static int ShiftCount(ulong count, int width) => (int)(count & (uint)(width - 1));

    private static long Signed(ulong bits, int width)
    {
        if (width == 64) return unchecked((long)bits);
        ulong sign = 1UL << (width - 1);
        ulong mask = Mask(width);
        return unchecked((long)(((bits & mask) ^ sign) - sign));
    }

    private static ulong Mask(int width) => width switch
    {
        >= 1 and < 64 => (1UL << width) - 1,
        64 => ulong.MaxValue,
        _ => throw new InvalidDataException("BIR scalar width is outside 1..64.")
    };

    private static bool FitsWidth(ulong value, int width) => width is >= 1 and <= 64 &&
        (width == 64 || value < (1UL << width));
}
