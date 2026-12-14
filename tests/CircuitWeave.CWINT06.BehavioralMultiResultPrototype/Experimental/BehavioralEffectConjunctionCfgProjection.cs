using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record BehavioralEffectConjunctionCfgBinding(string ExactSymbol, string SemanticTextSha256,
    int StateParameterOrdinal, int StepParameterOrdinal, int ArmedParameterOrdinal, string StateTargetId);

internal sealed record BehavioralEffectConjunctionCfgProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>Fixture-scoped projection for one pinned short-circuit CFG; no source intent is inferred.</summary>
internal static class BehavioralEffectConjunctionCfgProjection
{
    public static BehavioralEffectConjunctionCfgProjectionResult TryBuild(
        BehavioralScalarControlFlowFunction source, BehavioralEffectConjunctionCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binding);
        BehavioralEffectConjunctionCfgProjectionResult Refuse(string reason) => new(null, reason);

        if (source.Parameters is null || source.Blocks is null || source.BlockArguments is null ||
            source.ReturnType is null || source.Parameters.Any(type => type is null) ||
            source.Blocks.Any(block => block is null || block.Instructions is null || block.Terminator is null) ||
            source.BlockArguments.Any(argument => argument is null || argument.IncomingByPredecessor is null) ||
            source.Blocks.Where(block => block is not null).SelectMany(block => block.Instructions ?? [])
                .Any(instruction => instruction is null || instruction.Operands is null))
            return Refuse("Conjunction CFG contains a missing typed collection or node.");
        if (!StringComparer.Ordinal.Equals(source.ExactSymbol, binding.ExactSymbol) ||
            !StringComparer.Ordinal.Equals(source.SemanticTextSha256, binding.SemanticTextSha256))
            return Refuse("Exact source symbol or semantic-text pin differs from the explicit projection binding.");
        if (string.IsNullOrWhiteSpace(binding.StateTargetId) || source.Parameters.Count != 3 ||
            binding.StateParameterOrdinal < 0 || binding.StepParameterOrdinal < 0 || binding.ArmedParameterOrdinal < 0 ||
            binding.StateParameterOrdinal >= 3 || binding.StepParameterOrdinal >= 3 || binding.ArmedParameterOrdinal >= 3 ||
            new[] { binding.StateParameterOrdinal, binding.StepParameterOrdinal, binding.ArmedParameterOrdinal }
                .Distinct().Count() != 3 || !source.Parameters.All(IsCanonicalBoolean) ||
            !IsCanonicalBoolean(source.ReturnType))
            return Refuse("Conjunction binding must map three distinct Boolean parameters and one Boolean result.");
        if (source.Blocks.Count != 4 || source.BlockArguments.Count != 0 ||
            source.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != 4 ||
            source.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)) ||
            string.IsNullOrWhiteSpace(source.EntryBlock))
            return Refuse("Conjunction projector accepts only the pinned four-block short-circuit topology.");

        BehavioralInstruction[] instructions = source.Blocks.SelectMany(block => block.Instructions).ToArray();
        if (instructions.Any(instruction => string.IsNullOrWhiteSpace(instruction.Result)) ||
            instructions.Select(instruction => instruction.Result).Distinct(StringComparer.Ordinal).Count() != instructions.Length)
            return Refuse("Conjunction CFG contains empty or duplicate SSA identities.");

        BehavioralBasicBlock[] entries = source.Blocks.Where(block => block.Id == source.EntryBlock).ToArray();
        BehavioralInstruction[] arguments(int ordinal) => instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == ordinal).ToArray();
        if (entries.Length != 1 || entries[0].Instructions.Count != 3 ||
            entries[0].Instructions.Any(instruction => instruction.Opcode != BehavioralOpcode.Argument ||
                instruction.ArgumentOrdinal is not (0 or 1 or 2)))
            return Refuse("Conjunction CFG entry must contain exactly the three bound Boolean arguments.");
        BehavioralInstruction[] stateArgs = arguments(binding.StateParameterOrdinal);
        BehavioralInstruction[] stepArgs = arguments(binding.StepParameterOrdinal);
        BehavioralInstruction[] armedArgs = arguments(binding.ArmedParameterOrdinal);
        if (stateArgs.Length != 1 || stepArgs.Length != 1 || armedArgs.Length != 1)
            return Refuse("Conjunction CFG must define each bound parameter SSA value exactly once.");
        BehavioralInstruction state = stateArgs[0], step = stepArgs[0], armed = armedArgs[0];

        BehavioralBasicBlock[] branchBlocks = source.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
        BehavioralBasicBlock[] returnBlocks = source.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
        BehavioralBasicBlock? entry = entries[0];
        if (branchBlocks.Length != 2 || returnBlocks.Length != 2 ||
            entry.Terminator.Kind != BehavioralTerminatorKind.ConditionalBranch ||
            entry.Terminator.Condition != step.Result || entry.Terminator.TrueTarget is null ||
            entry.Terminator.FalseTarget is null || entry.Terminator.TrueTarget == entry.Terminator.FalseTarget ||
            entry.Terminator.ReturnValue is not null)
            return Refuse("Conjunction CFG entry must branch on the explicitly bound step parameter.");

        BehavioralBasicBlock[] nestedBlocks = source.Blocks.Where(block => block.Id == entry.Terminator.TrueTarget).ToArray();
        BehavioralBasicBlock[] holdBlocks = source.Blocks.Where(block => block.Id == entry.Terminator.FalseTarget).ToArray();
        if (nestedBlocks.Length != 1 || holdBlocks.Length != 1)
            return Refuse("Conjunction CFG entry successors must resolve to distinct nested and hold blocks.");
        BehavioralBasicBlock nested = nestedBlocks[0], hold = holdBlocks[0];
        if (nested.Terminator.Kind != BehavioralTerminatorKind.ConditionalBranch ||
            nested.Instructions.Count != 0 ||
            nested.Terminator.Condition != armed.Result || nested.Terminator.TrueTarget is null ||
            nested.Terminator.FalseTarget != hold.Id || nested.Terminator.ReturnValue is not null ||
            hold.Instructions.Count != 0 || hold.Terminator.Kind != BehavioralTerminatorKind.Return ||
            hold.Terminator.ReturnValue != state.Result || hold.Terminator.Condition is not null ||
            hold.Terminator.TrueTarget is not null || hold.Terminator.FalseTarget is not null)
            return Refuse("Conjunction nested branch must test armed and route its false edge to the current-state hold.");

        BehavioralBasicBlock[] toggleBlocks = source.Blocks.Where(block => block.Id == nested.Terminator.TrueTarget).ToArray();
        if (toggleBlocks.Length != 1 || toggleBlocks[0].Id == hold.Id)
            return Refuse("Conjunction nested true edge must resolve to a distinct toggle return block.");
        BehavioralBasicBlock toggle = toggleBlocks[0];
        BehavioralInstruction[] nots = toggle.Instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.LogicalNot).ToArray();
        string? toggleValueId = nots.Length == 1 ? nots[0].Result : null;
        BehavioralBasicBlock[] matchingToggleReturns = returnBlocks.Where(block =>
            block.Terminator.ReturnValue == toggleValueId).ToArray();
        if (toggle.Instructions.Count != 1 || nots.Length != 1 ||
            nots[0].Type != source.ReturnType || !nots[0].Operands.SequenceEqual([state.Result]) ||
            toggle.Terminator.Kind != BehavioralTerminatorKind.Return ||
            toggle.Terminator.ReturnValue != nots[0].Result || toggle.Terminator.Condition is not null ||
            toggle.Terminator.TrueTarget is not null || toggle.Terminator.FalseTarget is not null ||
            matchingToggleReturns.Length != 1 || !StringComparer.Ordinal.Equals(toggle.Id, matchingToggleReturns[0].Id))
            return Refuse("Conjunction true/true branch must return exactly NOT of the bound current state.");

        BehavioralEffectPath[] paths =
        [
            new(toggle.Id, [new(step.Result, true), new(armed.Result, true)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.BooleanNot, nots[0].Result, [state.Result]),
                 new BehavioralEffectWriteState(1, binding.StateTargetId, 0, 1, nots[0].Result)],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 1 }, nots[0].Result),
            new(hold.Id, [new(step.Result, false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, state.Result),
            new(nested.Id, [new(step.Result, true), new(armed.Result, false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, state.Result)
        ];
        BehavioralEffectValue[] values =
        [
            new(step.Result, source.Parameters[binding.StepParameterOrdinal], BehavioralEffectValueKind.Input),
            new(armed.Result, source.Parameters[binding.ArmedParameterOrdinal], BehavioralEffectValueKind.Input),
            new(state.Result, source.Parameters[binding.StateParameterOrdinal], BehavioralEffectValueKind.StateRead),
            new(nots[0].Result, source.ReturnType, BehavioralEffectValueKind.Computed)
        ];
        BehavioralEffectTransitionPrototype model = new("diagnostic.source-toggle-conjunction-cfg-projection",
            values, [new BehavioralEffectStateTarget(binding.StateTargetId,
                source.Parameters[binding.StateParameterOrdinal])], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, state.Result)], paths, source.ReturnType);
        return new(model, null);
    }

    private static bool IsCanonicalBoolean(BehavioralScalarType type) =>
        StringComparer.Ordinal.Equals(type.ClrType, "bool") && type.Width == 1 && !type.IsSigned && type.IsBoolean;
}
