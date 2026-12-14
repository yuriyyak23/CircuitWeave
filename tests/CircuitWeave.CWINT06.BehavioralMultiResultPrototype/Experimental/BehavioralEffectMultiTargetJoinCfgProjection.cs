using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;

internal sealed record BehavioralEffectMultiTargetJoinCfgBinding(
    string ExactSymbol,
    string SemanticTextSha256,
    int CountParameterOrdinal,
    int SampleParameterOrdinal,
    int ResetValueParameterOrdinal,
    int ClearParameterOrdinal,
    int EnableParameterOrdinal,
    int CountResultOrdinal,
    int SampleResultOrdinal,
    string CountTargetId,
    string SampleTargetId,
    BehavioralEffectAliasDisposition TargetAliasDisposition);

internal sealed record BehavioralEffectMultiTargetJoinCfgProjectionResult(
    BehavioralEffectTransitionPrototype? Model, string? Refusal)
{
    public bool Accepted => Model is not null;
}

/// <summary>
/// Diagnostic-only projection of an exact three-return CFG into two independently versioned
/// state targets. It consumes the shared scalar CFG result boundary and does not infer hardware state.
/// </summary>
internal static class BehavioralEffectMultiTargetJoinCfgProjection
{
    private static readonly BehavioralScalarType Bool = new("bool", 1, false, true);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);

    public static BehavioralEffectMultiTargetJoinCfgProjectionResult TryBuild(
        BehavioralFunctionBoundary boundary, BehavioralEffectMultiTargetJoinCfgBinding binding)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        ArgumentNullException.ThrowIfNull(binding);
        BehavioralEffectMultiTargetJoinCfgProjectionResult Refuse(string reason) => new(null, reason);

        if (boundary.Parameters is null || boundary.Results is null || boundary.Selectors is null ||
            boundary.Body?.Blocks is null || boundary.Body.BlockArguments is null ||
            boundary.Parameters.Any(parameter => parameter is null) ||
            boundary.Results.Any(result => result is null) ||
            boundary.Selectors.Any(selector => selector is null) ||
            boundary.Body.Blocks.Any(block => block is null || block.Instructions is null || block.ReturnValues is null) ||
            boundary.Body.BlockArguments.Any(argument => argument is null || argument.IncomingByPredecessor is null))
            return Refuse("Shared CFG boundary contains a missing typed collection or node.");
        if (boundary.ExactSymbol != binding.ExactSymbol || boundary.SemanticTextSha256 != binding.SemanticTextSha256)
            return Refuse("Exact source symbol or semantic-text pin differs from the explicit transition binding.");
        if (!ValidSha256(binding.SemanticTextSha256) ||
            binding.CountParameterOrdinal == binding.SampleParameterOrdinal ||
            binding.CountParameterOrdinal == binding.ResetValueParameterOrdinal ||
            binding.CountParameterOrdinal == binding.ClearParameterOrdinal ||
            binding.CountParameterOrdinal == binding.EnableParameterOrdinal ||
            binding.SampleParameterOrdinal == binding.ResetValueParameterOrdinal ||
            binding.SampleParameterOrdinal == binding.ClearParameterOrdinal ||
            binding.SampleParameterOrdinal == binding.EnableParameterOrdinal ||
            binding.ResetValueParameterOrdinal == binding.ClearParameterOrdinal ||
            binding.ResetValueParameterOrdinal == binding.EnableParameterOrdinal ||
            binding.ClearParameterOrdinal == binding.EnableParameterOrdinal ||
            binding.CountResultOrdinal == binding.SampleResultOrdinal ||
            string.IsNullOrWhiteSpace(binding.CountTargetId) || string.IsNullOrWhiteSpace(binding.SampleTargetId) ||
            binding.CountTargetId == binding.SampleTargetId ||
            binding.TargetAliasDisposition != BehavioralEffectAliasDisposition.ProvenDisjoint)
            return Refuse("Explicit parameter, result, state-target bindings, or source pin are malformed.");
        if (boundary.Parameters.Count != 5 || boundary.Results.Count != 2 || boundary.Selectors.Count != 6 ||
            boundary.Parameters.Select(parameter => parameter.Ordinal).Where((ordinal, index) => ordinal != index).Any() ||
            boundary.Results.Select(result => result.Ordinal).Where((ordinal, index) => ordinal != index).Any() ||
            boundary.Parameters.Any(parameter => parameter.Type != U16 && parameter.Type != Bool) ||
            boundary.Results.Any(result => result.Type != U16) ||
            !OrdinalIs(binding.CountParameterOrdinal, 5) || !OrdinalIs(binding.SampleParameterOrdinal, 5) ||
            !OrdinalIs(binding.ResetValueParameterOrdinal, 5) ||
            !OrdinalIs(binding.ClearParameterOrdinal, 5) || !OrdinalIs(binding.EnableParameterOrdinal, 5) ||
            !OrdinalIs(binding.CountResultOrdinal, 2) || !OrdinalIs(binding.SampleResultOrdinal, 2) ||
            boundary.Parameters[binding.CountParameterOrdinal].Type != U16 ||
            boundary.Parameters[binding.SampleParameterOrdinal].Type != U16 ||
            boundary.Parameters[binding.ResetValueParameterOrdinal].Type != U16 ||
            boundary.Parameters[binding.ClearParameterOrdinal].Type != Bool ||
            boundary.Parameters[binding.EnableParameterOrdinal].Type != Bool ||
            boundary.Results[binding.CountResultOrdinal].Name != "NextCount" ||
            boundary.Results[binding.SampleResultOrdinal].Name != "NextSample")
            return Refuse("Transition signature must have three ushort inputs, two bool guards and ordered ushort results.");
        if (boundary.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure ||
            boundary.Body.Blocks.Count != 5 || boundary.Body.BlockArguments.Count != 0 ||
            string.IsNullOrWhiteSpace(boundary.Body.EntryBlock) ||
            boundary.Body.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != 5 ||
            boundary.Body.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)))
            return Refuse("Transition accepts only the pinned five-block pure clear/enable/hold CFG.");

        Dictionary<string, BehavioralFunctionBodyBlock> blocks = boundary.Body.Blocks
            .ToDictionary(block => block.Id, StringComparer.Ordinal);
        BehavioralInstruction[] allInstructions = boundary.Body.Blocks.SelectMany(block => block.Instructions).ToArray();
        if (allInstructions.Any(instruction => instruction is null || instruction.Operands is null ||
                string.IsNullOrWhiteSpace(instruction.Result)) ||
            allInstructions.Select(instruction => instruction.Result).Distinct(StringComparer.Ordinal).Count() !=
                allInstructions.Length)
            return Refuse("CFG instructions contain missing operands or duplicate SSA identities.");
        if (!blocks.TryGetValue(boundary.Body.EntryBlock, out BehavioralFunctionBodyBlock? clearBranch) ||
            clearBranch.TerminatorKind != BehavioralTerminatorKind.ConditionalBranch ||
            clearBranch.ReturnValues.Count != 0 ||
            !TryParameterOrdinal(clearBranch.Condition, out int clearConditionOrdinal) ||
            clearConditionOrdinal != binding.ClearParameterOrdinal ||
            clearBranch.TrueTarget is null || clearBranch.FalseTarget is null ||
            clearBranch.TrueTarget == clearBranch.FalseTarget ||
            !blocks.TryGetValue(clearBranch.TrueTarget, out BehavioralFunctionBodyBlock? clearReturn) ||
            !blocks.TryGetValue(clearBranch.FalseTarget, out BehavioralFunctionBodyBlock? enableBranch) ||
            clearReturn.TerminatorKind != BehavioralTerminatorKind.Return || clearReturn.Condition is not null ||
            clearReturn.TrueTarget is not null || clearReturn.FalseTarget is not null ||
            enableBranch.TerminatorKind != BehavioralTerminatorKind.ConditionalBranch ||
            enableBranch.ReturnValues.Count != 0 ||
            !TryParameterOrdinal(enableBranch.Condition, out int enableConditionOrdinal) ||
            enableConditionOrdinal != binding.EnableParameterOrdinal ||
            enableBranch.TrueTarget is null || enableBranch.FalseTarget is null ||
            enableBranch.TrueTarget == enableBranch.FalseTarget ||
            !blocks.TryGetValue(enableBranch.TrueTarget, out BehavioralFunctionBodyBlock? enableReturn) ||
            !blocks.TryGetValue(enableBranch.FalseTarget, out BehavioralFunctionBodyBlock? holdReturn) ||
            enableReturn.TerminatorKind != BehavioralTerminatorKind.Return || enableReturn.Condition is not null ||
            enableReturn.TrueTarget is not null || enableReturn.FalseTarget is not null ||
            holdReturn.TerminatorKind != BehavioralTerminatorKind.Return || holdReturn.Condition is not null ||
            holdReturn.TrueTarget is not null || holdReturn.FalseTarget is not null ||
            clearReturn.Id == enableReturn.Id || clearReturn.Id == holdReturn.Id || enableReturn.Id == holdReturn.Id ||
            boundary.Body.Blocks.Any(block => block.Id != clearBranch.Id && block.Id != clearReturn.Id &&
                block.Id != enableBranch.Id && block.Id != enableReturn.Id && block.Id != holdReturn.Id))
            return Refuse("CFG must branch on clear, then enable only on the clear-false edge, with three direct returns.");

        BehavioralInstruction[] arguments = allInstructions.Where(instruction =>
            instruction.Opcode == BehavioralOpcode.Argument).ToArray();
        if (arguments.Length != 5 || arguments.Select(argument => argument.ArgumentOrdinal).Distinct().Count() != 5 ||
            arguments.Any(argument => argument.ArgumentOrdinal is not int ordinal || ordinal is < 0 or > 4 ||
                argument.Operands.Count != 0 || argument.Type != boundary.Parameters[argument.ArgumentOrdinal!.Value].Type))
            return Refuse("CFG must define each exact typed parameter argument once.");
        Dictionary<int, string> argumentIds = arguments.ToDictionary(argument => argument.ArgumentOrdinal!.Value,
            argument => argument.Result);
        if (clearBranch.Condition != argumentIds[binding.ClearParameterOrdinal] ||
            enableBranch.Condition != argumentIds[binding.EnableParameterOrdinal])
            return Refuse("CFG branch conditions must bind directly to the explicit clear and enable arguments.");

        Dictionary<(string Block, int ResultOrdinal), string> selectedValues = [];
        foreach (BehavioralFunctionBodyBlock returnBlock in new[] { clearReturn, enableReturn, holdReturn })
        {
            BehavioralFunctionResultSelector[] selectors = boundary.Selectors.Where(selector =>
                selector.BlockId == returnBlock.Id).OrderBy(selector => selector.ResultOrdinal).ToArray();
            if (selectors.Length != 2 || selectors[0].ResultOrdinal != 0 || selectors[1].ResultOrdinal != 1 ||
                returnBlock.ReturnValues.Count != 2 || returnBlock.ReturnValues[0] != selectors[0].Value ||
                returnBlock.ReturnValues[1] != selectors[1].Value)
                return Refuse("Each return predecessor must expose both ordered tuple result selectors.");
            selectedValues.Add((returnBlock.Id, 0), selectors[0].Value);
            selectedValues.Add((returnBlock.Id, 1), selectors[1].Value);
        }
        if (boundary.Selectors.Any(selector => selector.BlockId is null ||
                !selectedValues.ContainsKey((selector.BlockId, selector.ResultOrdinal))))
            return Refuse("Result selectors contain a missing, foreign, or duplicate CFG predecessor.");

        Dictionary<string, BehavioralInstruction> definitions = allInstructions.ToDictionary(
            instruction => instruction.Result, StringComparer.Ordinal);
        Dictionary<string, string> valueMap = new(StringComparer.Ordinal)
        {
            [argumentIds[binding.CountParameterOrdinal]] = "state.count.read",
            [argumentIds[binding.SampleParameterOrdinal]] = "state.sample.read",
            [argumentIds[binding.ClearParameterOrdinal]] = "input.clear",
            [argumentIds[binding.EnableParameterOrdinal]] = "input.enable",
            [argumentIds[binding.ResetValueParameterOrdinal]] = "input.reset"
        };
        foreach (string valueId in selectedValues.Values.Distinct(StringComparer.Ordinal))
        {
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? instruction))
                return Refuse("Return selector references an undefined source SSA value.");
            if (instruction.Opcode == BehavioralOpcode.Argument && valueMap.ContainsKey(valueId)) continue;
            if (instruction.Opcode == BehavioralOpcode.Constant && instruction.Type == U16 &&
                instruction.ConstantBits == System.Numerics.BigInteger.Zero)
            {
                valueMap[valueId] = "value.zero";
                continue;
            }
            return Refuse("Return tuple values must be directly bound state arguments or the exact supported ushort constant.");
        }
        HashSet<string> selectedSourceValues = selectedValues.Values.ToHashSet(StringComparer.Ordinal);
        if (allInstructions.Any(instruction => instruction.Opcode != BehavioralOpcode.Argument &&
                (!selectedSourceValues.Contains(instruction.Result) || instruction.Opcode != BehavioralOpcode.Constant ||
                 instruction.Type != U16 || instruction.ConstantBits != System.Numerics.BigInteger.Zero)))
            return Refuse("CFG contains a non-argument operation outside the exact selected typed return values.");

        BehavioralEffectPath MakePath(BehavioralFunctionBodyBlock block, string pathId,
            bool clear, bool? enable)
        {
            string countValue = valueMap[selectedValues[(block.Id, binding.CountResultOrdinal)]];
            string sampleValue = valueMap[selectedValues[(block.Id, binding.SampleResultOrdinal)]];
            List<BehavioralEffectPredicate> predicates = [new("input.clear", clear)];
            if (enable is bool expectedEnable) predicates.Add(new("input.enable", expectedEnable));
            return new(pathId, predicates,
                [new BehavioralEffectWriteState(0, binding.CountTargetId, 0, 1, countValue),
                 new BehavioralEffectWriteState(1, binding.SampleTargetId, 0, 1, sampleValue)],
                new Dictionary<string, int>(StringComparer.Ordinal)
                { [binding.CountTargetId] = 1, [binding.SampleTargetId] = 1 }, countValue);
        }

        BehavioralEffectPath[] paths =
        [MakePath(clearReturn, "state-clear", true, null),
         MakePath(enableReturn, "state-enable", false, true),
         MakePath(holdReturn, "state-hold", false, false)];
        var joinedValue = new BehavioralBlockArgument("state.count.joined", "state.join",
            U16, paths.ToDictionary(path => path.Id, path => path.ReturnValueId, StringComparer.Ordinal));
        BehavioralEffectStateArgument countPhi = new(binding.CountTargetId, 2,
            paths.ToDictionary(path => path.Id, path => path.ReturnStateVersions[binding.CountTargetId], StringComparer.Ordinal));
        BehavioralEffectStateArgument samplePhi = new(binding.SampleTargetId, 2,
            paths.ToDictionary(path => path.Id, path => path.ReturnStateVersions[binding.SampleTargetId], StringComparer.Ordinal));
        var join = new BehavioralEffectJoin(joinedValue, [countPhi, samplePhi], [],
            new Dictionary<string, int>(StringComparer.Ordinal)
            { [binding.CountTargetId] = 2, [binding.SampleTargetId] = 2 }, joinedValue.Id);

        List<BehavioralEffectValue> values =
        [new("state.count.read", U16, BehavioralEffectValueKind.StateRead),
         new("state.sample.read", U16, BehavioralEffectValueKind.StateRead),
         new("input.reset", U16, BehavioralEffectValueKind.Input),
         new("input.clear", Bool, BehavioralEffectValueKind.Input),
         new("input.enable", Bool, BehavioralEffectValueKind.Input),
         new(joinedValue.Id, U16, BehavioralEffectValueKind.BlockArgument)];
        BehavioralEffectTransitionPrototype model = new("diagnostic.source-multitarget-state-join",
            values,
            [new(binding.CountTargetId, U16), new(binding.SampleTargetId, U16)],
            [StateAliasProof(binding.CountTargetId, binding.SampleTargetId, binding.TargetAliasDisposition)],
            [new BehavioralEffectReadState(0, binding.CountTargetId, 0, "state.count.read"),
             new BehavioralEffectReadState(1, binding.SampleTargetId, 0, "state.sample.read")],
            paths, U16, join);
        return new(model, null);

        bool TryParameterOrdinal(string? valueId, out int ordinal)
        {
            BehavioralInstruction? argument = allInstructions.FirstOrDefault(instruction =>
                instruction.Result == valueId && instruction.Opcode == BehavioralOpcode.Argument);
            ordinal = argument?.ArgumentOrdinal ?? -1;
            return argument is not null;
        }
    }

    private static BehavioralEffectAliasProof StateAliasProof(string firstTarget, string secondTarget,
        BehavioralEffectAliasDisposition disposition) =>
        StringComparer.Ordinal.Compare(firstTarget, secondTarget) < 0
            ? new(firstTarget, secondTarget, disposition)
            : new(secondTarget, firstTarget, disposition);

    private static bool OrdinalIs(int ordinal, int count) => ordinal >= 0 && ordinal < count;
    private static bool ValidSha256(string value) => value.Length == 64 && value.All(character =>
        character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
