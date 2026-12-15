namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Executes the bounded, pure scalar subset of a typed BIR state transition against one
/// immutable snapshot, then delegates the selected return's atomic write to the snapshot
/// committer. This diagnostic interpreter defines no clock or timing profile.
/// </summary>
internal static class BehavioralStateSnapshotTransitionInterpreter
{
    public static BehavioralStateSnapshotCommitResult TryEvaluateAndCommit(
        BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot,
        IReadOnlyList<ulong> dataArguments)
    {
        BehavioralStateSnapshotEvaluationResult evaluation = TryEvaluate(function, snapshot, dataArguments);
        if (!evaluation.Accepted || evaluation.ReturnBlockId is null || evaluation.Results is null)
            return new(System.Collections.Immutable.ImmutableDictionary<string, BehavioralStateSnapshotValue>
                .Empty.WithComparers(StringComparer.Ordinal), evaluation.RefusalReason ?? "BIR evaluation refused.");
        return BehavioralStateSnapshotCommitter.TryCommitReturn(function, snapshot, evaluation.ReturnBlockId,
            evaluation.Results);
    }

    public static BehavioralStateSnapshotEvaluationResult TryEvaluate(
        BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralStateSnapshotValue> snapshot,
        IReadOnlyList<ulong> dataArguments)
    {
        BehavioralStateSnapshotEvaluationResult Refuse(string reason) => new(false, reason, null, null);

        if (function is null || snapshot is null || dataArguments is null || function.Parameters is null ||
            function.Results is null || function.StateTargets is null || function.Body?.Blocks is null ||
            function.Body.Blocks.Count is < 1 or > 64 || function.Body.BlockArguments is null ||
            function.StateCommits is null || function.StateTargets.Count is < 1 or > 16 ||
            function.Parameters.Count != dataArguments.Count + function.StateTargets.Count ||
            !BehavioralStateTransitionEventProjector.Project(function).Accepted)
            return Refuse("A validated typed state boundary, snapshot, and complete non-state argument vector are required.");

        int dataCount = dataArguments.Count;
        var blocks = function.Body.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        var phis = function.Body.BlockArguments.ToLookup(argument => argument.BlockId, StringComparer.Ordinal);
        var types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (BehavioralBlockArgument phi in function.Body.BlockArguments)
            if (phi is null || !types.TryAdd(phi.Id, phi.Type))
                return Refuse("The typed BIR contains a duplicate or malformed phi value.");
        foreach (BehavioralInstruction instruction in function.Body.Blocks.SelectMany(block => block.Instructions))
            if (instruction is null || !types.TryAdd(instruction.Result, instruction.Type))
                return Refuse("The typed BIR contains a duplicate or malformed SSA definition.");
        var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
        string current = function.Body.EntryBlock;
        string? predecessor = null;

        for (int step = 0; step < blocks.Count; step++)
        {
            if (!blocks.TryGetValue(current, out BehavioralFunctionBodyBlock? block))
                return Refuse("A BIR control-flow edge targets an unknown block.");

            foreach (BehavioralBlockArgument phi in phis[current])
            {
                if (predecessor is null || !phi.IncomingByPredecessor.TryGetValue(predecessor, out string? incoming) ||
                    !values.TryGetValue(incoming, out ulong bits) || !values.TryAdd(phi.Id, bits))
                    return Refuse("A BIR phi value has no value for the selected predecessor edge.");
            }

            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                var operandTypes = new List<BehavioralScalarType>(instruction.Operands.Count);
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

            switch (block.TerminatorKind)
            {
                case BehavioralTerminatorKind.Return:
                {
                    if (block.ReturnValues.Count != function.Results.Count)
                        return Refuse("A selected BIR return has an incomplete result tuple.");
                    var results = new BehavioralStateResultValue[function.Results.Count];
                    for (int ordinal = 0; ordinal < results.Length; ordinal++)
                    {
                        BehavioralFunctionResult result = function.Results[ordinal];
                        if (result.Ordinal != ordinal || !values.TryGetValue(block.ReturnValues[ordinal], out ulong bits) ||
                            !FitsWidth(bits, result.Type.Width))
                            return Refuse("A selected BIR return result is unavailable or malformed.");
                        results[ordinal] = new(ordinal, result.Type, bits);
                    }
                    return new(true, null, block.Id, Array.AsReadOnly(results));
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
