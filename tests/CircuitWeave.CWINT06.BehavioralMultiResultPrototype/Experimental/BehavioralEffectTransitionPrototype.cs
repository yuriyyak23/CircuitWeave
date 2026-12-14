namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Diagnostic-only, non-serialized model separating ordinary SSA values from versioned state.
/// It is not a BIR/HWIR contract, source extractor, lowering route, or actual ADC representation.
/// </summary>
internal sealed record BehavioralEffectTransitionPrototype(
    string ModelName,
    IReadOnlyList<BehavioralEffectValue> Values,
    IReadOnlyList<BehavioralEffectStateTarget> StateTargets,
    IReadOnlyList<BehavioralEffectAliasProof> AliasProofs,
    IReadOnlyList<BehavioralEffectOperation> Prelude,
    IReadOnlyList<BehavioralEffectPath> Paths,
    BehavioralScalarType ReturnType,
    BehavioralEffectJoin? Join = null);

// One bounded convergence. Path returns become edge arguments when a join exists.
// The version label names an SSA definition, never a clock tick or a physical write.
internal sealed record BehavioralEffectStateArgument(string TargetId, int OutputVersion,
    IReadOnlyDictionary<string, int> IncomingByPredecessor);

internal sealed record BehavioralEffectJoin(BehavioralBlockArgument ValueArgument,
    IReadOnlyList<BehavioralEffectStateArgument> StateArguments,
    IReadOnlyList<BehavioralEffectOperation> Operations,
    IReadOnlyDictionary<string, int> ReturnStateVersions, string ReturnValueId);

/// <summary>A value in ordinary SSA space, distinct from a state version.</summary>
internal sealed record BehavioralEffectValue(string Id, BehavioralScalarType Type,
    BehavioralEffectValueKind Kind);

internal enum BehavioralEffectValueKind
{
    Input,
    ExistingSsa,
    StateRead,
    Computed,
    BlockArgument
}

/// <summary>An exact target identity and the type of the whole state object addressed by it.</summary>
internal sealed record BehavioralEffectStateTarget(string Id, BehavioralScalarType Type);

/// <summary>
/// The experiment admits only explicit disjointness between distinct target identities.
/// Unknown or possibly overlapping targets fail closed. Same storage must use one target ID.
/// </summary>
internal sealed record BehavioralEffectAliasProof(string LeftTargetId, string RightTargetId,
    BehavioralEffectAliasDisposition Disposition);

internal enum BehavioralEffectAliasDisposition
{
    ProvenDisjoint,
    MayAlias,
    Unknown
}

internal sealed record BehavioralEffectPredicate(string BooleanValueId, bool ExpectedValue);

internal abstract record BehavioralEffectOperation(int Order);

/// <summary>One pure typed value operation in the prototype's ordered effect stream.</summary>
internal sealed record BehavioralEffectCompute(int Order, BehavioralEffectComputeOpcode Opcode,
    string ResultValueId, IReadOnlyList<string> OperandValueIds) : BehavioralEffectOperation(Order);

internal enum BehavioralEffectComputeOpcode
{
    AddU8PromoteToI32,
    TruncateI32ToU16Unchecked,
    IncrementU16Unchecked,
    TruncateU16ToU8Unchecked
}

internal sealed record BehavioralEffectReadState(int Order, string TargetId, int StateVersion,
    string ResultValueId) : BehavioralEffectOperation(Order);

internal sealed record BehavioralEffectWriteState(int Order, string TargetId, int InputVersion,
    int OutputVersion, string ValueId) : BehavioralEffectOperation(Order);

/// <summary>
/// One path through the transition. Predicates are a conjunction; different paths must form
/// a complete, non-overlapping partition of the bounded Boolean predicate space.
/// </summary>
internal sealed record BehavioralEffectPath(string Id,
    IReadOnlyList<BehavioralEffectPredicate> Predicates,
    IReadOnlyList<BehavioralEffectOperation> Operations,
    IReadOnlyDictionary<string, int> ReturnStateVersions,
    string ReturnValueId);

internal sealed record BehavioralEffectValidationResult(bool Valid, string? Refusal)
{
    public static BehavioralEffectValidationResult Accept() => new(true, null);
    public static BehavioralEffectValidationResult Refuse(string reason) => new(false, reason);
}

internal sealed record BehavioralEffectEvaluation(string PathId, object ReturnValue,
    IReadOnlyDictionary<string, object> State, IReadOnlyList<string> OperationTrace);

/// <summary>Structural checks and a tiny interpreter for the model-level experiment only.</summary>
internal sealed class BehavioralEffectTransitionPrototypeValidator(BehavioralHelperBinding? helper = null)
{
    private const int MaxPredicateValues = 8;

    public BehavioralEffectValidationResult Validate(BehavioralEffectTransitionPrototype model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (string.IsNullOrWhiteSpace(model.ModelName) || model.Values.Count > 256 ||
            model.StateTargets.Count is < 1 or > 32 || model.Paths.Count is < 1 or > 256 ||
            !CanonicalType(model.ReturnType))
            return Refuse("Model identity, size budget, target/path bounds, or return type is invalid.");

        Dictionary<string, BehavioralEffectValue> values = new(StringComparer.Ordinal);
        foreach (BehavioralEffectValue value in model.Values)
        {
            if (string.IsNullOrWhiteSpace(value.Id) || !CanonicalType(value.Type) ||
                !Enum.IsDefined(value.Kind) || !values.TryAdd(value.Id, value))
                return Refuse("SSA value identity, type, kind, or uniqueness is invalid.");
        }

        Dictionary<string, BehavioralEffectStateTarget> targets = new(StringComparer.Ordinal);
        foreach (BehavioralEffectStateTarget target in model.StateTargets)
        {
            if (!ExactIdentity(target.Id) || !CanonicalType(target.Type) ||
                !targets.TryAdd(target.Id, target))
                return Refuse("State target identity, type, or uniqueness is invalid.");
        }

        if (!AliasProofsComplete(model.StateTargets, model.AliasProofs))
            return Refuse("Distinct state targets need explicit proven-disjoint alias facts; unknown overlap refuses.");

        Dictionary<string, int> preludeVersions = InitialVersions(targets.Keys);
        HashSet<string> preludeAvailable = values.Values
            .Where(value => value.Kind is BehavioralEffectValueKind.Input or BehavioralEffectValueKind.ExistingSsa)
            .Select(value => value.Id).ToHashSet(StringComparer.Ordinal);
        HashSet<string> stateReadDefinitions = new(StringComparer.Ordinal);
        HashSet<string> computeDefinitions = new(StringComparer.Ordinal);
        if (!ValidateOperations(model.Prelude, values, targets, preludeVersions, preludeAvailable,
                stateReadDefinitions, computeDefinitions, out string? preludeReason))
            return Refuse("Prelude: " + preludeReason);

        if (!PartitionComplete(model.Paths, values, out string? partitionReason))
            return Refuse(partitionReason!);

        HashSet<string> pathIds = new(StringComparer.Ordinal);
        foreach (BehavioralEffectPath path in model.Paths)
        {
            if (!ExactIdentity(path.Id) || !pathIds.Add(path.Id) ||
                string.IsNullOrWhiteSpace(path.ReturnValueId) ||
                !values.TryGetValue(path.ReturnValueId, out BehavioralEffectValue? returnValue) ||
                returnValue.Type != (model.Join?.ValueArgument.Type ?? model.ReturnType) ||
                path.ReturnStateVersions.Count != targets.Count ||
                path.ReturnStateVersions.Keys.Any(key => !targets.ContainsKey(key)) ||
                targets.Keys.Any(targetId => !path.ReturnStateVersions.ContainsKey(targetId)))
                return Refuse("Path identity, result binding, or complete state return binding is invalid.");

            Dictionary<string, int> versions = new(preludeVersions, StringComparer.Ordinal);
            HashSet<string> pathAvailable = new(preludeAvailable, StringComparer.Ordinal);
            if (path.Predicates.Any(predicate => !pathAvailable.Contains(predicate.BooleanValueId)))
                return Refuse($"Path '{path.Id}' predicate is not available before branch selection.");
            if (!ValidateOperations(path.Operations, values, targets, versions, pathAvailable,
                    stateReadDefinitions, computeDefinitions, out string? pathReason))
                return Refuse($"Path '{path.Id}': {pathReason}");
            if (!pathAvailable.Contains(path.ReturnValueId))
                return Refuse($"Path '{path.Id}' returns an SSA value unavailable on that path.");
            if (path.ReturnStateVersions.Any(pair => versions[pair.Key] != pair.Value))
                return Refuse($"Path '{path.Id}' returns a stale or unrelated state version.");
        }

        if (model.Join is { } join)
        {
            var argument = join.ValueArgument;
            if (pathIds.Count < 2 || !ExactIdentity(argument.BlockId) || pathIds.Contains(argument.BlockId) ||
                !values.TryGetValue(argument.Id, out var phi) || phi.Kind != BehavioralEffectValueKind.BlockArgument ||
                phi.Type != argument.Type || !ExactEdges(argument.IncomingByPredecessor, pathIds) ||
                model.Paths.Any(path => argument.IncomingByPredecessor[path.Id] != path.ReturnValueId))
                return Refuse("Join value argument must bind each predecessor's exact outgoing SSA value.");

            Dictionary<string, int> joined = new(StringComparer.Ordinal);
            foreach (var state in join.StateArguments)
            {
                if (!targets.ContainsKey(state.TargetId) || !joined.TryAdd(state.TargetId, state.OutputVersion) ||
                    !ExactEdges(state.IncomingByPredecessor, pathIds) ||
                    model.Paths.Any(path => state.IncomingByPredecessor[path.Id] !=
                        path.ReturnStateVersions[state.TargetId]) ||
                    state.OutputVersion != state.IncomingByPredecessor.Values.Max() + 1)
                    return Refuse("Join state argument has a missing, duplicate, stale or unrelated edge.");
            }
            if (joined.Count != targets.Count)
                return Refuse("Join must merge every state target exactly once.");

            // Only dominating definitions and the block argument survive convergence.
            var available = new HashSet<string>(preludeAvailable, StringComparer.Ordinal) { argument.Id };
            if (!ValidateOperations(join.Operations, values, targets, joined, available,
                    stateReadDefinitions, computeDefinitions, out var reason))
                return Refuse($"Join '{argument.BlockId}': {reason}");
            if (!available.Contains(join.ReturnValueId) || values[join.ReturnValueId].Type != model.ReturnType ||
                join.ReturnStateVersions.Count != joined.Count ||
                join.ReturnStateVersions.Any(pair => !joined.TryGetValue(pair.Key, out int version) ||
                    version != pair.Value))
                return Refuse("Join returns an unavailable SSA value, wrong type or stale state.");
        }

        foreach (BehavioralEffectValue value in model.Values)
        {
            if ((value.Kind == BehavioralEffectValueKind.BlockArgument) != (value.Id == model.Join?.ValueArgument.Id))
                return Refuse("Each block argument requires exactly one join definition.");
            if ((value.Kind == BehavioralEffectValueKind.StateRead) != stateReadDefinitions.Contains(value.Id))
                return Refuse("State-read SSA definitions must correspond one-to-one with ReadState operations.");
            if ((value.Kind == BehavioralEffectValueKind.Computed) != computeDefinitions.Contains(value.Id))
                return Refuse("Computed SSA definitions must correspond one-to-one with Compute operations.");
        }

        return BehavioralEffectValidationResult.Accept();
    }

    private static bool ExactEdges<T>(IReadOnlyDictionary<string, T> edges, HashSet<string> pathIds) =>
        edges.Count == pathIds.Count && pathIds.SetEquals(edges.Keys);

    public bool TryEvaluate(BehavioralEffectTransitionPrototype model,
        IReadOnlyDictionary<string, object> initialState,
        IReadOnlyDictionary<string, object> inputAndExistingSsaValues,
        out BehavioralEffectEvaluation? evaluation, out string? refusal)
    {
        evaluation = null;
        refusal = null;
        BehavioralEffectValidationResult validation = Validate(model);
        if (!validation.Valid)
        {
            refusal = validation.Refusal;
            return false;
        }

        Dictionary<string, BehavioralEffectValue> values = model.Values.ToDictionary(v => v.Id,
            StringComparer.Ordinal);
        Dictionary<string, BehavioralEffectStateTarget> targets = model.StateTargets.ToDictionary(t => t.Id,
            StringComparer.Ordinal);
        Dictionary<string, object> state = new(StringComparer.Ordinal);
        Dictionary<string, int> versions = InitialVersions(targets.Keys);
        Dictionary<string, object> valueEnvironment = new(StringComparer.Ordinal);

        foreach (string targetId in targets.Keys)
        {
            if (!initialState.TryGetValue(targetId, out object? initial) || initial is null ||
                !RuntimeTypeMatches(targets[targetId].Type, initial))
                return Fail($"Initial state for '{targetId}' is missing or has the wrong runtime type.", out refusal);
            state.Add(targetId, initial);
        }

        foreach (BehavioralEffectValue value in model.Values.Where(v =>
                     v.Kind is BehavioralEffectValueKind.Input or BehavioralEffectValueKind.ExistingSsa))
        {
            if (!inputAndExistingSsaValues.TryGetValue(value.Id, out object? supplied) || supplied is null ||
                !RuntimeTypeMatches(value.Type, supplied))
                return Fail($"SSA value '{value.Id}' is missing or has the wrong runtime type.", out refusal);
            valueEnvironment.Add(value.Id, supplied);
        }

        List<string> operationTrace = [];
        if (!Execute(model.Prelude, targets, values, state, versions, valueEnvironment,
                operationTrace, out refusal)) return false;

        BehavioralEffectPath? selected = null;
        foreach (BehavioralEffectPath path in model.Paths)
        {
            bool matches = true;
            foreach (BehavioralEffectPredicate predicate in path.Predicates)
            {
                if (!valueEnvironment.TryGetValue(predicate.BooleanValueId, out object? raw) || raw is not bool actual)
                    return Fail($"Predicate value '{predicate.BooleanValueId}' was not available as Boolean.", out refusal);
                if (actual != predicate.ExpectedValue) { matches = false; break; }
            }
            if (!matches) continue;
            if (selected is not null)
                return Fail("More than one path matched the runtime predicates.", out refusal);
            selected = path;
        }
        if (selected is null) return Fail("No path matched the runtime predicates.", out refusal);
        if (!Execute(selected.Operations, targets, values, state, versions, valueEnvironment,
                operationTrace, out refusal)) return false;

        string resultId = selected.ReturnValueId;
        var finalVersions = selected.ReturnStateVersions;
        if (model.Join is { } join)
        {
            var argument = join.ValueArgument;
            string incoming = argument.IncomingByPredecessor[selected.Id];
            if (!valueEnvironment.TryGetValue(incoming, out var edgeValue) ||
                !valueEnvironment.TryAdd(argument.Id, edgeValue))
                return Fail("Could not bind the selected SSA edge.", out refusal);
            operationTrace.Add($"Join:{argument.BlockId}:{selected.Id}:{incoming}->{argument.Id}");
            foreach (var target in join.StateArguments)
            {
                int version = target.IncomingByPredecessor[selected.Id];
                if (versions[target.TargetId] != version)
                    return Fail("Selected state edge does not match the executed path.", out refusal);
                versions[target.TargetId] = target.OutputVersion;
                operationTrace.Add($"StatePhi:{target.TargetId}@{version}->{target.OutputVersion}");
            }
            if (!Execute(join.Operations, targets, values, state, versions, valueEnvironment,
                    operationTrace, out refusal)) return false;
            resultId = join.ReturnValueId;
            finalVersions = join.ReturnStateVersions;
        }

        Dictionary<string, object> returnedState = new(StringComparer.Ordinal);
        foreach ((string targetId, int version) in finalVersions)
        {
            if (versions[targetId] != version)
                return Fail("Runtime state version differs from the declared return version.", out refusal);
            returnedState.Add(targetId, state[targetId]);
        }
        if (!valueEnvironment.TryGetValue(resultId, out object? returnValue) || returnValue is null ||
            !RuntimeTypeMatches(model.ReturnType, returnValue))
            return Fail("Return SSA value is missing or has the wrong runtime type.", out refusal);

        evaluation = new BehavioralEffectEvaluation(selected.Id, returnValue, returnedState, operationTrace);
        return true;
    }

    private bool ValidateOperations(IReadOnlyList<BehavioralEffectOperation> operations,
        IReadOnlyDictionary<string, BehavioralEffectValue> values,
        IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets,
        Dictionary<string, int> versions, HashSet<string> available,
        HashSet<string> stateReadDefinitions, HashSet<string> computeDefinitions, out string? reason)
    {
        reason = null;
        for (int index = 0; index < operations.Count; index++)
        {
            BehavioralEffectOperation operation = operations[index];
            if (operation.Order != index)
                return Fail("Effect order labels must match their exact list position.", out reason);

            switch (operation is BehavioralHelperCall call ? helper?.Resolve(call) : operation)
            {
                case BehavioralEffectCompute compute:
                    if (!values.TryGetValue(compute.ResultValueId, out BehavioralEffectValue? computedValue) ||
                        computedValue.Kind != BehavioralEffectValueKind.Computed ||
                        available.Contains(compute.ResultValueId) || !computeDefinitions.Add(compute.ResultValueId) ||
                        !compute.OperandValueIds.All(available.Contains) ||
                        !ComputeTypesMatch(compute.Opcode, compute.OperandValueIds, computedValue.Type, values))
                        return Fail("Compute opcode, ordered operands, or result definition/type is invalid.", out reason);
                    available.Add(compute.ResultValueId);
                    break;

                case BehavioralEffectReadState read:
                    if (!targets.TryGetValue(read.TargetId, out BehavioralEffectStateTarget? readTarget) ||
                        !versions.TryGetValue(read.TargetId, out int currentReadVersion) ||
                        read.StateVersion != currentReadVersion ||
                        !values.TryGetValue(read.ResultValueId, out BehavioralEffectValue? readResult) ||
                        readResult.Kind != BehavioralEffectValueKind.StateRead ||
                        readResult.Type != readTarget.Type || !stateReadDefinitions.Add(read.ResultValueId) ||
                        !available.Add(read.ResultValueId))
                        return Fail("ReadState target/version/result definition is invalid.", out reason);
                    break;

                case BehavioralEffectWriteState write:
                    if (!targets.TryGetValue(write.TargetId, out BehavioralEffectStateTarget? writeTarget) ||
                        !versions.TryGetValue(write.TargetId, out int currentWriteVersion) ||
                        write.InputVersion != currentWriteVersion || write.OutputVersion != write.InputVersion + 1 ||
                        !values.TryGetValue(write.ValueId, out BehavioralEffectValue? writeValue) ||
                        writeValue.Type != writeTarget.Type || !available.Contains(write.ValueId))
                        return Fail("WriteState target, version chain, or typed SSA input is invalid.", out reason);
                    versions[write.TargetId] = write.OutputVersion;
                    break;

                case null:
                    return Fail("Unbound helper or unproven fault boundary.", out reason);
                default:
                    return Fail("Unknown effect operation refuses.", out reason);
            }
        }
        return true;
    }

    private static bool PartitionComplete(IReadOnlyList<BehavioralEffectPath> paths,
        IReadOnlyDictionary<string, BehavioralEffectValue> values, out string? reason)
    {
        reason = null;
        HashSet<string> predicates = new(StringComparer.Ordinal);
        foreach (BehavioralEffectPath path in paths)
        {
            HashSet<string> pathPredicates = new(StringComparer.Ordinal);
            foreach (BehavioralEffectPredicate predicate in path.Predicates)
            {
                if (!pathPredicates.Add(predicate.BooleanValueId) ||
                    !values.TryGetValue(predicate.BooleanValueId, out BehavioralEffectValue? value) ||
                    value.Type != BoolType)
                    return Fail("Each path predicate must reference a unique Boolean SSA value.", out reason);
                predicates.Add(predicate.BooleanValueId);
            }
        }
        if (predicates.Count > MaxPredicateValues)
            return Fail("Boolean path partition exceeds its bounded predicate budget.", out reason);

        string[] predicateIds = predicates.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        int assignmentCount = 1 << predicateIds.Length;
        for (int mask = 0; mask < assignmentCount; mask++)
        {
            int matches = 0;
            foreach (BehavioralEffectPath path in paths)
            {
                bool pathMatches = path.Predicates.All(predicate =>
                {
                    int bit = Array.IndexOf(predicateIds, predicate.BooleanValueId);
                    return (((mask >> bit) & 1) != 0) == predicate.ExpectedValue;
                });
                if (pathMatches) matches++;
            }
            if (matches != 1)
                return Fail("Path predicates must partition all Boolean assignments exactly once.", out reason);
        }
        return true;
    }

    private static bool AliasProofsComplete(IReadOnlyList<BehavioralEffectStateTarget> targets,
        IReadOnlyList<BehavioralEffectAliasProof> proofs)
    {
        HashSet<(string Left, string Right)> seen = [];
        foreach (BehavioralEffectAliasProof proof in proofs)
        {
            if (StringComparer.Ordinal.Compare(proof.LeftTargetId, proof.RightTargetId) >= 0 ||
                !targets.Any(t => t.Id == proof.LeftTargetId) || !targets.Any(t => t.Id == proof.RightTargetId) ||
                proof.Disposition != BehavioralEffectAliasDisposition.ProvenDisjoint ||
                !seen.Add((proof.LeftTargetId, proof.RightTargetId)))
                return false;
        }
        for (int i = 0; i < targets.Count; i++)
            for (int j = i + 1; j < targets.Count; j++)
            {
                string left = targets[i].Id, right = targets[j].Id;
                if (StringComparer.Ordinal.Compare(left, right) > 0) (left, right) = (right, left);
                if (!seen.Contains((left, right))) return false;
            }
        return true;
    }

    private bool Execute(IReadOnlyList<BehavioralEffectOperation> operations,
        IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets,
        IReadOnlyDictionary<string, BehavioralEffectValue> valueDefinitions,
        Dictionary<string, object> state, Dictionary<string, int> versions,
        Dictionary<string, object> values, List<string> operationTrace, out string? refusal)
    {
        refusal = null;
        foreach (BehavioralEffectOperation operation in operations)
        {
            switch (operation is BehavioralHelperCall call ? helper?.Resolve(call) : operation)
            {
                case BehavioralEffectCompute compute:
                    if (!Compute(compute.Opcode, compute.OperandValueIds, values, out object? computed) ||
                        computed is null ||
                        !RuntimeTypeMatches(valueDefinitions[compute.ResultValueId].Type, computed) ||
                        !values.TryAdd(compute.ResultValueId, computed))
                        return Fail("Compute operation could not define its typed result.", out refusal);
                    if (operation is BehavioralHelperCall invoked)
                        operationTrace.Add($"Helper:{invoked.Symbol}:{invoked.Fault}");
                    operationTrace.Add($"Compute:{compute.Opcode}:{compute.ResultValueId}");
                    break;

                case BehavioralEffectReadState read:
                    if (versions[read.TargetId] != read.StateVersion ||
                        !values.TryAdd(read.ResultValueId, state[read.TargetId]))
                        return Fail("ReadState could not bind the exact current state version.", out refusal);
                    operationTrace.Add($"ReadState:{read.TargetId}@{read.StateVersion}");
                    break;
                case BehavioralEffectWriteState write:
                    if (versions[write.TargetId] != write.InputVersion ||
                        !values.TryGetValue(write.ValueId, out object? writeValue) || writeValue is null ||
                        !RuntimeTypeMatches(targets[write.TargetId].Type, writeValue))
                        return Fail("WriteState runtime input/version is invalid.", out refusal);
                    state[write.TargetId] = writeValue;
                    versions[write.TargetId] = write.OutputVersion;
                    operationTrace.Add($"WriteState:{write.TargetId}@{write.InputVersion}->{write.OutputVersion}");
                    break;
                default:
                    return Fail("Unknown runtime effect operation refuses.", out refusal);
            }
        }
        return true;
    }

    private static bool ComputeTypesMatch(BehavioralEffectComputeOpcode opcode,
        IReadOnlyList<string> operands, BehavioralScalarType result,
        IReadOnlyDictionary<string, BehavioralEffectValue> values)
    {
        BehavioralScalarType Byte = new("byte", 8, false, false);
        BehavioralScalarType Int32 = new("int", 32, true, false);
        BehavioralScalarType U16 = new("ushort", 16, false, false);
        BehavioralScalarType Int = new("int", 32, true, false);
        BehavioralScalarType U8 = new("byte", 8, false, false);

        return opcode switch
        {
            BehavioralEffectComputeOpcode.AddU8PromoteToI32 => operands.Count == 2 &&
                values[operands[0]].Type == Byte && values[operands[1]].Type == Byte && result == Int32,
            BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked => operands.Count == 1 &&
                values[operands[0]].Type == Int && result == U16,
            BehavioralEffectComputeOpcode.IncrementU16Unchecked => operands.Count == 1 &&
                values[operands[0]].Type == U16 && result == U16,
            BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked => operands.Count == 1 &&
                values[operands[0]].Type == U16 && result == U8,
            _ => false
        };
    }

    private static bool Compute(BehavioralEffectComputeOpcode opcode,
        IReadOnlyList<string> operandIds, IReadOnlyDictionary<string, object> values,
        out object? result)
    {
        result = null;
        switch (opcode)
        {
            case BehavioralEffectComputeOpcode.AddU8PromoteToI32 when operandIds.Count == 2 &&
                values.TryGetValue(operandIds[0], out object? left) && left is byte leftByte &&
                values.TryGetValue(operandIds[1], out object? right) && right is byte rightByte:
                result = leftByte + rightByte;
                return true;
            case BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked when operandIds.Count == 1 &&
                values.TryGetValue(operandIds[0], out object? integer) && integer is int intValue:
                result = unchecked((ushort)intValue);
                return true;
            case BehavioralEffectComputeOpcode.IncrementU16Unchecked when operandIds.Count == 1 &&
                values.TryGetValue(operandIds[0], out object? word) && word is ushort wordValue:
                result = unchecked((ushort)(wordValue + 1));
                return true;
            case BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked when operandIds.Count == 1 &&
                values.TryGetValue(operandIds[0], out object? narrow) && narrow is ushort wordToNarrow:
                result = unchecked((byte)wordToNarrow);
                return true;
            default:
                return false;
        }
    }

    private static Dictionary<string, int> InitialVersions(IEnumerable<string> targetIds) =>
        targetIds.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);

    private static bool ExactIdentity(string value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 256 && !value.Any(char.IsControl);

    private static bool CanonicalType(BehavioralScalarType type)
    {
        if (type.IsBoolean) return type.Width == 1 && !type.IsSigned &&
            type.ClrType is "bool" or "System.Boolean";
        return type.ClrType switch
        {
            "byte" or "System.Byte" => type.Width == 8 && !type.IsSigned,
            "sbyte" or "System.SByte" => type.Width == 8 && type.IsSigned,
            "ushort" or "System.UInt16" => type.Width == 16 && !type.IsSigned,
            "short" or "System.Int16" => type.Width == 16 && type.IsSigned,
            "uint" or "System.UInt32" => type.Width == 32 && !type.IsSigned,
            "int" or "System.Int32" => type.Width == 32 && type.IsSigned,
            "ulong" or "System.UInt64" => type.Width == 64 && !type.IsSigned,
            "long" or "System.Int64" => type.Width == 64 && type.IsSigned,
            _ => false
        };
    }

    private static bool RuntimeTypeMatches(BehavioralScalarType type, object value) => type.ClrType switch
    {
        "bool" or "System.Boolean" => value is bool,
        "byte" or "System.Byte" => value is byte,
        "sbyte" or "System.SByte" => value is sbyte,
        "ushort" or "System.UInt16" => value is ushort,
        "short" or "System.Int16" => value is short,
        "uint" or "System.UInt32" => value is uint,
        "int" or "System.Int32" => value is int,
        "ulong" or "System.UInt64" => value is ulong,
        "long" or "System.Int64" => value is long,
        _ => false
    };

    private static BehavioralScalarType BoolType { get; } = new("bool", 1, false, true);

    private static BehavioralEffectValidationResult Refuse(string reason) =>
        BehavioralEffectValidationResult.Refuse(reason);

    private static bool Fail(string reason, out string? target)
    {
        target = reason;
        return false;
    }
}
