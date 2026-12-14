using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record BehavioralEffectRepeatedToggleCfgBinding(string ExactSymbol, string SemanticTextSha256,
    int StateParameterOrdinal, int StepParameterOrdinal, string StateTargetId);

internal sealed record BehavioralEffectRepeatedToggleCfgProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>Fixture-scoped projection for one pinned repeated-write CFG; assignments are not inferred as hardware state.</summary>
internal static class BehavioralEffectRepeatedToggleCfgProjection
{
    public static BehavioralEffectRepeatedToggleCfgProjectionResult TryBuild(
        BehavioralScalarControlFlowFunction source, BehavioralEffectRepeatedToggleCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binding);
        BehavioralEffectRepeatedToggleCfgProjectionResult Refuse(string reason) => new(null, reason);

        if (source.Parameters is null || source.Blocks is null || source.BlockArguments is null ||
            source.ReturnType is null || source.Parameters.Any(type => type is null) ||
            source.Blocks.Any(block => block is null || block.Instructions is null || block.Terminator is null) ||
            source.BlockArguments.Any(argument => argument is null || argument.IncomingByPredecessor is null) ||
            source.Blocks.Where(block => block is not null).SelectMany(block => block.Instructions ?? [])
                .Any(instruction => instruction is null || instruction.Operands is null))
            return Refuse("Repeated-toggle CFG contains a missing typed collection or node.");
        if (!StringComparer.Ordinal.Equals(source.ExactSymbol, binding.ExactSymbol) ||
            !StringComparer.Ordinal.Equals(source.SemanticTextSha256, binding.SemanticTextSha256))
            return Refuse("Exact source symbol or semantic-text pin differs from the explicit projection binding.");
        if (string.IsNullOrWhiteSpace(binding.StateTargetId) || source.Parameters.Count != 2 ||
            binding.StateParameterOrdinal < 0 || binding.StepParameterOrdinal < 0 ||
            binding.StateParameterOrdinal >= 2 || binding.StepParameterOrdinal >= 2 ||
            binding.StateParameterOrdinal == binding.StepParameterOrdinal ||
            !source.Parameters.All(IsCanonicalBoolean) || !IsCanonicalBoolean(source.ReturnType))
            return Refuse("Repeated-toggle binding must map distinct Boolean state/step parameters and one Boolean result.");
        if (source.Blocks.Count != 3 || source.BlockArguments.Count != 1 ||
            source.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != 3 ||
            source.BlockArguments.Select(argument => argument.Id).Distinct(StringComparer.Ordinal).Count() != 1 ||
            source.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)) ||
            string.IsNullOrWhiteSpace(source.EntryBlock))
            return Refuse("Repeated-toggle projector accepts only the pinned three-block merge CFG topology.");

        BehavioralInstruction[] instructions = source.Blocks.SelectMany(block => block.Instructions).ToArray();
        if (instructions.Any(instruction => string.IsNullOrWhiteSpace(instruction.Result)) ||
            instructions.Select(instruction => instruction.Result).Distinct(StringComparer.Ordinal).Count() != instructions.Length ||
            source.BlockArguments.Any(argument => instructions.Any(instruction =>
                StringComparer.Ordinal.Equals(instruction.Result, argument.Id))))
            return Refuse("Repeated-toggle CFG contains empty or duplicate SSA identities.");
        BehavioralBasicBlock[] entries = source.Blocks.Where(block => block.Id == source.EntryBlock).ToArray();
        if (entries.Length != 1 || entries[0].Instructions.Count != 2 ||
            entries[0].Instructions.Any(instruction => instruction.Opcode != BehavioralOpcode.Argument ||
                instruction.ArgumentOrdinal is not (0 or 1)))
            return Refuse("Repeated-toggle entry must contain exactly the state and step arguments.");

        BehavioralInstruction[] stateArguments = instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == binding.StateParameterOrdinal).ToArray();
        BehavioralInstruction[] stepArguments = instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == binding.StepParameterOrdinal).ToArray();
        if (stateArguments.Length != 1 || stepArguments.Length != 1)
            return Refuse("Repeated-toggle CFG must define each explicitly bound parameter exactly once.");
        BehavioralInstruction state = stateArguments[0], step = stepArguments[0];
        if (state.Type != source.Parameters[binding.StateParameterOrdinal] ||
            step.Type != source.Parameters[binding.StepParameterOrdinal])
            return Refuse("Repeated-toggle argument SSA types must match their explicitly bound parameter types.");

        BehavioralBasicBlock[] branches = source.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
        BehavioralBasicBlock[] returns = source.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
        BehavioralBasicBlock entry = entries[0];
        if (branches.Length != 1 || returns.Length != 1 || entry.Terminator.Kind != BehavioralTerminatorKind.ConditionalBranch ||
            entry.Terminator.Condition != step.Result || entry.Terminator.TrueTarget is null ||
            entry.Terminator.FalseTarget is null || entry.Terminator.TrueTarget == entry.Terminator.FalseTarget ||
            entry.Terminator.ReturnValue is not null)
            return Refuse("Repeated-toggle entry must branch on the explicitly bound step parameter.");

        BehavioralBasicBlock[] activeBlocks = source.Blocks.Where(block => block.Id == entry.Terminator.TrueTarget).ToArray();
        BehavioralBasicBlock[] mergeBlocks = source.Blocks.Where(block => block.Id == entry.Terminator.FalseTarget).ToArray();
        if (activeBlocks.Length != 1 || mergeBlocks.Length != 1 || activeBlocks[0].Id == mergeBlocks[0].Id)
            return Refuse("Repeated-toggle branch successors must resolve to distinct active and merge blocks.");
        BehavioralBasicBlock active = activeBlocks[0], merge = mergeBlocks[0];
        BehavioralInstruction[] nots = active.Instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.LogicalNot).ToArray();
        if (active.Instructions.Count != 2 || nots.Length != 2 ||
            nots.Any(instruction => instruction.Type != source.ReturnType || instruction.Operands.Count != 1) ||
            !nots[0].Operands.SequenceEqual([state.Result]) || !nots[1].Operands.SequenceEqual([nots[0].Result]) ||
            active.Terminator.Kind != BehavioralTerminatorKind.Branch || active.Terminator.Condition is not null ||
            active.Terminator.TrueTarget != merge.Id || active.Terminator.FalseTarget is not null ||
            active.Terminator.ReturnValue is not null || merge.Instructions.Count != 0 ||
            merge.Terminator.Kind != BehavioralTerminatorKind.Return || merge.Terminator.Condition is not null ||
            merge.Terminator.TrueTarget is not null || merge.Terminator.FalseTarget is not null ||
            merge.Terminator.ReturnValue is null)
            return Refuse("Active path must contain exactly two ordered Boolean NOT operations then branch to an empty return merge.");

        BehavioralBlockArgument[] mergeArguments = source.BlockArguments.Where(argument =>
            argument.Id == merge.Terminator.ReturnValue).ToArray();
        if (mergeArguments.Length != 1 || mergeArguments[0].BlockId != merge.Id ||
            mergeArguments[0].Type != source.ReturnType || mergeArguments[0].IncomingByPredecessor.Count != 2 ||
            !mergeArguments[0].IncomingByPredecessor.TryGetValue(entry.Id, out string? heldValue) ||
            heldValue != state.Result ||
            !mergeArguments[0].IncomingByPredecessor.TryGetValue(active.Id, out string? activeValue) ||
            activeValue != nots[1].Result)
            return Refuse("Repeated-toggle return merge must select the second NOT result on active and current state on hold.");

        BehavioralEffectPath[] paths =
        [
            new(active.Id, [new(step.Result, true)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.BooleanNot, nots[0].Result, [state.Result]),
                 new BehavioralEffectWriteState(1, binding.StateTargetId, 0, 1, nots[0].Result),
                 new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.BooleanNot, nots[1].Result, [nots[0].Result]),
                 new BehavioralEffectWriteState(3, binding.StateTargetId, 1, 2, nots[1].Result)],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 2 }, activeValue),
            new(merge.Id, [new(step.Result, false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, heldValue)
        ];
        BehavioralEffectValue[] values =
        [
            new(step.Result, source.Parameters[binding.StepParameterOrdinal], BehavioralEffectValueKind.Input),
            new(state.Result, source.Parameters[binding.StateParameterOrdinal], BehavioralEffectValueKind.StateRead),
            new(nots[0].Result, source.ReturnType, BehavioralEffectValueKind.Computed),
            new(nots[1].Result, source.ReturnType, BehavioralEffectValueKind.Computed)
        ];
        BehavioralEffectTransitionPrototype model = new("diagnostic.source-toggle-twice-cfg-projection",
            values, [new BehavioralEffectStateTarget(binding.StateTargetId,
                source.Parameters[binding.StateParameterOrdinal])], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, state.Result)], paths, source.ReturnType);
        return new(model, null);
    }

    private static bool IsCanonicalBoolean(BehavioralScalarType type) =>
        StringComparer.Ordinal.Equals(type.ClrType, "bool") && type.Width == 1 && !type.IsSigned && type.IsBoolean;
}
