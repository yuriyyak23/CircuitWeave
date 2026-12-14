using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

/// <summary>Fixture-scoped diagnostic projector. The binding is supplied by the test and is not inferred as hardware intent.</summary>
internal sealed record BehavioralEffectToggleCfgBinding(string ExactSymbol, string SemanticTextSha256,
    int StateParameterOrdinal, int GuardParameterOrdinal, string StateTargetId);

internal sealed record BehavioralEffectToggleCfgProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? Refusal)
{
    public bool Accepted => Model is not null;
}

internal static class BehavioralEffectToggleCfgProjection
{
    public static BehavioralEffectToggleCfgProjectionResult TryBuild(
        BehavioralScalarControlFlowFunction source, BehavioralEffectToggleCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binding);
        BehavioralEffectToggleCfgProjectionResult Refuse(string reason) => new(null, reason);

        if (source.Parameters is null || source.Blocks is null || source.BlockArguments is null ||
            source.ReturnType is null || source.Parameters.Any(type => type is null) ||
            source.Blocks.Any(block => block is null || block.Instructions is null || block.Terminator is null) ||
            source.BlockArguments.Any(argument => argument is null || argument.IncomingByPredecessor is null) ||
            source.Blocks.Where(block => block is not null).SelectMany(block => block.Instructions ?? [])
                .Any(instruction => instruction is null || instruction.Operands is null))
            return Refuse("Toggle CFG contains a missing typed collection or node.");
        if (string.IsNullOrWhiteSpace(source.EntryBlock) || source.Blocks.Any(block =>
                string.IsNullOrWhiteSpace(block.Id)) ||
            source.Blocks.SelectMany(block => block.Instructions).Any(instruction =>
                string.IsNullOrWhiteSpace(instruction.Result)))
            return Refuse("Toggle CFG contains an empty block or SSA identity.");
        if (!StringComparer.Ordinal.Equals(source.ExactSymbol, binding.ExactSymbol) ||
            !StringComparer.Ordinal.Equals(source.SemanticTextSha256, binding.SemanticTextSha256))
            return Refuse("Exact source symbol or semantic-text pin differs from the explicit projection binding.");
        if (string.IsNullOrWhiteSpace(binding.StateTargetId) || binding.StateParameterOrdinal < 0 ||
            binding.GuardParameterOrdinal < 0 || binding.StateParameterOrdinal == binding.GuardParameterOrdinal ||
            binding.StateParameterOrdinal >= source.Parameters.Count ||
            binding.GuardParameterOrdinal >= source.Parameters.Count || source.Parameters.Count != 2 ||
            !source.Parameters.All(IsCanonicalBoolean) || !IsCanonicalBoolean(source.ReturnType))
            return Refuse("Toggle binding must map two distinct Boolean parameters and one Boolean result.");
        if (source.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != source.Blocks.Count)
            return Refuse("Toggle CFG contains duplicate block identities.");
        if (source.Blocks.Count != 3 || source.BlockArguments.Count > 1)
            return Refuse("Toggle projector accepts only a pinned three-block direct-return or single-merge CFG topology.");

        BehavioralInstruction[] instructions = source.Blocks.SelectMany(block => block.Instructions).ToArray();
        BehavioralBasicBlock[] entries = source.Blocks.Where(block => block.Id == source.EntryBlock).ToArray();
        if (entries.Length != 1 || entries[0].Instructions.Count != 2 ||
            entries[0].Instructions.Any(instruction => instruction.Opcode != BehavioralOpcode.Argument ||
                instruction.ArgumentOrdinal is not (0 or 1)) ||
            instructions.Select(instruction => instruction.Result).Distinct(StringComparer.Ordinal).Count() != instructions.Length ||
            source.BlockArguments.Any(argument => instructions.Any(instruction => instruction.Result == argument.Id)))
            return Refuse("Toggle CFG has unexpected entry instructions or non-unique typed SSA identities.");
        BehavioralInstruction[] stateArguments = instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == binding.StateParameterOrdinal).ToArray();
        BehavioralInstruction[] guardArguments = instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.Argument && instruction.ArgumentOrdinal == binding.GuardParameterOrdinal).ToArray();
        BehavioralInstruction? stateArgument = stateArguments.Length == 1 ? stateArguments[0] : null;
        BehavioralInstruction? guardArgument = guardArguments.Length == 1 ? guardArguments[0] : null;
        BehavioralBasicBlock[] branches = source.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
        BehavioralBasicBlock? branch = branches.Length == 1 ? branches[0] : null;
        if (stateArgument is null || guardArgument is null || branch is null ||
            branch.Id != source.EntryBlock ||
            branch.Terminator.Condition != guardArgument.Result || branch.Terminator.TrueTarget is null ||
            branch.Terminator.FalseTarget is null || branch.Terminator.ReturnValue is not null)
            return Refuse("Toggle CFG must contain one conditional branch using the explicitly bound guard parameter.");

        BehavioralBasicBlock[] trueArms = source.Blocks.Where(block => block.Id == branch.Terminator.TrueTarget).ToArray();
        BehavioralBasicBlock[] falseArms = source.Blocks.Where(block => block.Id == branch.Terminator.FalseTarget).ToArray();
        if (trueArms.Length != 1 || falseArms.Length != 1 ||
            StringComparer.Ordinal.Equals(branch.Terminator.TrueTarget, branch.Terminator.FalseTarget))
            return Refuse("Toggle CFG branch target is missing.");
        BehavioralBasicBlock trueArm = trueArms[0];
        BehavioralBasicBlock falseArm = falseArms[0];
        BehavioralInstruction[] nots = trueArm.Instructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.LogicalNot).ToArray();
        if (nots.Length != 1 || trueArm.Instructions.Count != 1 || nots[0].Type != source.ReturnType ||
            !nots[0].Operands.SequenceEqual([stateArgument.Result]))
            return Refuse("Toggle true arm must compute one Boolean NOT of the explicitly bound state parameter.");

        BehavioralBasicBlock[] returns = source.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
        string trueValue;
        string falseValue;
        if (trueArm.Terminator.Kind == BehavioralTerminatorKind.Branch)
        {
            if (source.BlockArguments.Count != 1 || returns.Length != 1 ||
                trueArm.Terminator.TrueTarget != falseArm.Id || trueArm.Terminator.Condition is not null ||
                trueArm.Terminator.FalseTarget is not null || trueArm.Terminator.ReturnValue is not null ||
                falseArm.Instructions.Count != 0 || falseArm.Terminator.Kind != BehavioralTerminatorKind.Return ||
                falseArm.Terminator.ReturnValue is null || falseArm.Terminator.Condition is not null ||
                falseArm.Terminator.TrueTarget is not null || falseArm.Terminator.FalseTarget is not null)
                return Refuse("Toggle merge CFG must directly join the true compute arm and false edge at one empty return.");
            BehavioralBlockArgument[] returnArguments = source.BlockArguments.Where(argument =>
                argument.Id == falseArm.Terminator.ReturnValue).ToArray();
            if (returnArguments.Length != 1 || returnArguments[0].BlockId != falseArm.Id ||
                returnArguments[0].Type != source.ReturnType ||
                !returnArguments[0].IncomingByPredecessor.TryGetValue(trueArm.Id, out string? mergedTrue) ||
                !returnArguments[0].IncomingByPredecessor.TryGetValue(source.EntryBlock, out string? mergedFalse) ||
                returnArguments[0].IncomingByPredecessor.Count != 2 || mergedTrue != nots[0].Result ||
                mergedFalse != stateArgument.Result)
                return Refuse("Toggle return merge must select NOT(state) on true and current state on false.");
            trueValue = mergedTrue;
            falseValue = mergedFalse;
        }
        else if (trueArm.Terminator.Kind == BehavioralTerminatorKind.Return)
        {
            if (source.BlockArguments.Count != 0 || returns.Length != 2 ||
                trueArm.Terminator.ReturnValue != nots[0].Result || trueArm.Terminator.Condition is not null ||
                trueArm.Terminator.TrueTarget is not null || trueArm.Terminator.FalseTarget is not null ||
                falseArm.Instructions.Count != 0 || falseArm.Terminator.Kind != BehavioralTerminatorKind.Return ||
                falseArm.Terminator.ReturnValue != stateArgument.Result || falseArm.Terminator.Condition is not null ||
                falseArm.Terminator.TrueTarget is not null || falseArm.Terminator.FalseTarget is not null)
                return Refuse("Toggle direct-return CFG must return NOT(state) on true and current state on false.");
            trueValue = nots[0].Result;
            falseValue = stateArgument.Result;
        }
        else
        {
            return Refuse("Toggle true arm must branch to a merge or return directly.");
        }

        if (stateArgument.Type != source.Parameters[binding.StateParameterOrdinal] ||
            guardArgument.Type != source.Parameters[binding.GuardParameterOrdinal] ||
            nots[0].Operands.Count != 1)
            return Refuse("Toggle parameter or operation SSA type does not match the typed binding.");

        string currentId = stateArgument.Result;
        string guardId = guardArgument.Result;
        string nextId = nots[0].Result;
        string truePathId = branch.Terminator.TrueTarget;
        string falsePathId = branch.Terminator.FalseTarget;
        BehavioralEffectPath[] paths =
        [
            new(truePathId, [new(guardId, true)],
                [new BehavioralEffectCompute(0, BehavioralEffectComputeOpcode.BooleanNot, nextId, [currentId]),
                 new BehavioralEffectWriteState(1, binding.StateTargetId, 0, 1, trueValue)],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 1 }, trueValue),
            new(falsePathId, [new(guardId, false)], [],
                new Dictionary<string, int>(StringComparer.Ordinal) { [binding.StateTargetId] = 0 }, falseValue)
        ];
        BehavioralEffectValue[] values =
        [
            new(guardId, source.Parameters[binding.GuardParameterOrdinal], BehavioralEffectValueKind.Input),
            new(currentId, source.Parameters[binding.StateParameterOrdinal], BehavioralEffectValueKind.StateRead),
            new(nextId, source.ReturnType, BehavioralEffectValueKind.Computed)
        ];
        var model = new BehavioralEffectTransitionPrototype("diagnostic.source-toggle-cfg-projection",
            values, [new BehavioralEffectStateTarget(binding.StateTargetId,
                source.Parameters[binding.StateParameterOrdinal])], [],
            [new BehavioralEffectReadState(0, binding.StateTargetId, 0, currentId)], paths, source.ReturnType);
        return new(model, null);
    }

    private static bool IsCanonicalBoolean(BehavioralScalarType type) =>
        StringComparer.Ordinal.Equals(type.ClrType, "bool") && type.Width == 1 && !type.IsSigned && type.IsBoolean;
}
