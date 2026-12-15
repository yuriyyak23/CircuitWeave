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
    BehavioralEffectJoin? Join = null,
    IReadOnlyList<BehavioralEffectMemoryTarget>? MemoryTargets = null,
    IReadOnlyList<BehavioralEffectMemoryAliasProof>? MemoryAliasProofs = null,
    BehavioralEffectMemoryJoin? MemoryJoin = null);

// One bounded convergence. Path returns become edge arguments when a join exists.
// The version label names an SSA definition, never a clock tick or a physical write.
internal sealed record BehavioralEffectStateArgument(string TargetId, int OutputVersion,
    IReadOnlyDictionary<string, int> IncomingByPredecessor);

internal sealed record BehavioralEffectJoin(BehavioralBlockArgument ValueArgument,
    IReadOnlyList<BehavioralEffectStateArgument> StateArguments,
    IReadOnlyList<BehavioralEffectOperation> Operations,
    IReadOnlyDictionary<string, int> ReturnStateVersions, string ReturnValueId,
    IReadOnlyDictionary<string, int>? ReturnMemoryVersions = null);

// Diagnostic memory SSA edge merge, keyed by immutable backing-region identity.
internal sealed record BehavioralEffectMemoryArgument(string BackingRegionKey, int OutputVersion,
    IReadOnlyDictionary<string, int> IncomingByPredecessor);

internal sealed record BehavioralEffectMemoryJoin(IReadOnlyList<BehavioralEffectMemoryArgument> Arguments);

/// <summary>A value in ordinary SSA space, distinct from a state version.</summary>
internal sealed record BehavioralEffectValue(string Id, BehavioralScalarType Type,
    BehavioralEffectValueKind Kind);

internal enum BehavioralEffectValueKind
{
    Input,
    ExistingSsa,
    StateRead,
    MemoryRead,
    Computed,
    BlockArgument
}

/// <summary>An exact target identity and the type of the whole state object addressed by it.</summary>
internal sealed record BehavioralEffectStateTarget(string Id, BehavioralScalarType Type,
    string? StorageRegionId = null, int RegionBitOffset = 0, int RegionBitWidth = 0);

internal enum BehavioralEffectStateOperationKind { ReadState, WriteState }

/// <summary>One shared typed binding consumed by the operation catalog and transition validator.</summary>
internal sealed record BehavioralEffectStateOperationBinding(BehavioralEffectStateOperationKind Kind,
    string TargetId, BehavioralScalarType TargetType, string ValueId, BehavioralScalarType ValueType,
    int InputVersion, int? OutputVersion)
{
    public static bool TryCreate(BehavioralEffectOperation operation,
        IReadOnlyDictionary<string, BehavioralEffectValue> values,
        IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets,
        out BehavioralEffectStateOperationBinding? binding, out string? refusal)
    {
        binding = null;
        refusal = null;
        string targetId;
        string valueId;
        BehavioralEffectStateOperationKind kind;
        int inputVersion;
        int? outputVersion;
        switch (operation)
        {
            case BehavioralEffectReadState read:
                targetId = read.TargetId;
                valueId = read.ResultValueId;
                kind = BehavioralEffectStateOperationKind.ReadState;
                inputVersion = read.StateVersion;
                outputVersion = null;
                break;
            case BehavioralEffectWriteState write:
                targetId = write.TargetId;
                valueId = write.ValueId;
                kind = BehavioralEffectStateOperationKind.WriteState;
                inputVersion = write.InputVersion;
                outputVersion = write.OutputVersion;
                break;
            default:
                refusal = "Operation is not a typed state read or write.";
                return false;
        }

        if (string.IsNullOrWhiteSpace(targetId) || targetId.Length > 256 || targetId.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(valueId) || valueId.Length > 256 || valueId.Any(char.IsControl) ||
            !targets.TryGetValue(targetId, out BehavioralEffectStateTarget? target) ||
            !values.TryGetValue(valueId, out BehavioralEffectValue? value) || value.Type != target.Type ||
            (kind == BehavioralEffectStateOperationKind.ReadState && value.Kind != BehavioralEffectValueKind.StateRead))
        {
            refusal = "State operation target and SSA value must have matching declared types and valid identities/roles.";
            return false;
        }

        binding = new(kind, targetId, target.Type, valueId, value.Type, inputVersion, outputVersion);
        return true;
    }
}

/// <summary>Fixture-supplied relation between typed projections of bounded backing storage.</summary>
internal sealed record BehavioralEffectAliasProof(string LeftTargetId, string RightTargetId,
    BehavioralEffectAliasDisposition Disposition);

/// <summary>A bounded byte-array view over one finite diagnostic backing region.</summary>
internal sealed record BehavioralEffectMemoryTarget(string Id, BehavioralScalarType ElementType,
    int ElementCount, string? StorageRegionId = null, int ElementOffset = 0);

internal sealed record BehavioralEffectMemoryAliasProof(string LeftTargetId, string RightTargetId,
    BehavioralEffectAliasDisposition Disposition);

internal sealed record BehavioralEffectFault(string Kind, string? TargetId, int? Index,
    string? OperationId = null, string? HelperSymbol = null)
{
    public BehavioralEffectFault(string kind, string targetId, int index)
        : this(kind, targetId, index, null) { }

    public static BehavioralEffectFault ForCompute(string kind, string operationId) =>
        new(kind, null, null, operationId);

    public static BehavioralEffectFault ForHelper(string kind, string operationId, string helperSymbol) =>
        new(kind, null, null, operationId, helperSymbol);
}

internal enum BehavioralEffectAliasDisposition
{
    ProvenDisjoint,
    MustAlias,
    MayAlias,
    Unknown
}

internal sealed record BehavioralEffectPredicate(string BooleanValueId, bool ExpectedValue);

internal abstract record BehavioralEffectOperation(int Order);

/// <summary>One pure typed value operation in the prototype's ordered effect stream.</summary>
internal sealed record BehavioralEffectCompute(int Order, BehavioralEffectComputeOpcode Opcode,
    string ResultValueId, IReadOnlyList<string> OperandValueIds) : BehavioralEffectOperation(Order);

/// <summary>Shared typed binding for Add/Subtract/Multiply/Convert diagnostic catalog rows.</summary>
internal sealed record BehavioralEffectComputeBinding(BehavioralOpcode Opcode,
    IReadOnlyList<string> OperandValueIds, IReadOnlyList<BehavioralScalarType> OperandTypes,
    string ResultValueId, BehavioralScalarType ResultType, BehavioralConversionKind? ConversionKind)
{
    public static bool TryCreate(BehavioralEffectCompute operation,
        IReadOnlyDictionary<string, BehavioralEffectValue> values,
        out BehavioralEffectComputeBinding? binding, out string? refusal)
    {
        binding = null;
        refusal = null;
        BehavioralOpcode opcode;
        BehavioralConversionKind? conversionKind;
        switch (operation.Opcode)
        {
            case BehavioralEffectComputeOpcode.ZeroExtendU8ToI32:
                opcode = BehavioralOpcode.Convert;
                conversionKind = BehavioralConversionKind.ZeroExtend;
                break;
            case BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked:
            case BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked:
                opcode = BehavioralOpcode.Convert;
                conversionKind = BehavioralConversionKind.Truncate;
                break;
            case BehavioralEffectComputeOpcode.AddI32Unchecked:
                opcode = BehavioralOpcode.Add;
                conversionKind = null;
                break;
            case BehavioralEffectComputeOpcode.SubtractI32Unchecked:
                opcode = BehavioralOpcode.Subtract;
                conversionKind = null;
                break;
            case BehavioralEffectComputeOpcode.MultiplyI32Unchecked:
                opcode = BehavioralOpcode.Multiply;
                conversionKind = null;
                break;
            case BehavioralEffectComputeOpcode.DivideI32:
                opcode = BehavioralOpcode.Divide;
                conversionKind = null;
                break;
            default:
                refusal = "Compute opcode has no shared Add/Subtract/Multiply/Divide/Convert catalog row.";
                return false;
        }

        if (operation.OperandValueIds is null || !IsIdentity(operation.ResultValueId) ||
            operation.OperandValueIds.Any(id => !IsIdentity(id) || !values.ContainsKey(id)) ||
            !values.TryGetValue(operation.ResultValueId, out BehavioralEffectValue? result))
        {
            refusal = "Compute operation references an unbound typed SSA value.";
            return false;
        }
        BehavioralScalarType[] operandTypes = operation.OperandValueIds
            .Select(id => values[id].Type).ToArray();
        bool signatureMatches = opcode switch
        {
            BehavioralOpcode.Add => BehavioralScalarOperationRules.IsAddSignature(operandTypes, result.Type),
            BehavioralOpcode.Subtract => BehavioralScalarOperationRules.IsSubtractSignature(operandTypes, result.Type),
            BehavioralOpcode.Multiply => BehavioralScalarOperationRules.IsMultiplySignature(operandTypes, result.Type),
            BehavioralOpcode.Divide => BehavioralScalarOperationRules.IsSignedInt32DivideSignature(operandTypes, result.Type),
            BehavioralOpcode.Convert => operandTypes.Length == 1 && conversionKind is { } kind &&
                BehavioralScalarOperationRules.IsConversionSignature(operandTypes[0], result.Type, kind),
            _ => false
        };
        if (!signatureMatches)
        {
            refusal = "Compute opcode, conversion kind, or typed signature does not match the shared scalar rules.";
            return false;
        }

        binding = new(opcode, operation.OperandValueIds.ToArray(), operandTypes,
            operation.ResultValueId, result.Type, conversionKind);
        return true;

        static bool IsIdentity(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
            !value.Any(char.IsControl);
    }
}

internal enum BehavioralEffectComputeOpcode
{
    AddU8PromoteToI32,
    AddI32Unchecked,
    SubtractI32Unchecked,
    MultiplyI32Unchecked,
    DivideI32,
    ZeroExtendU8ToI32,
    TruncateI32ToU16Unchecked,
    IncrementU16Unchecked,
    IncrementU16FaultOnZero,
    TruncateU16ToU8Unchecked,
    BooleanNot
}

internal sealed record BehavioralEffectReadState(int Order, string TargetId, int StateVersion,
    string ResultValueId) : BehavioralEffectOperation(Order);

internal sealed record BehavioralEffectWriteState(int Order, string TargetId, int InputVersion,
    int OutputVersion, string ValueId) : BehavioralEffectOperation(Order);

/// <summary>Read a bounded bit slice from a byte state target at its current version.</summary>
internal sealed record BehavioralEffectReadBits(int Order, string TargetId, int StateVersion,
    int BitOffset, int BitWidth, string ResultValueId) : BehavioralEffectOperation(Order);

/// <summary>Replace a bounded bit slice while preserving every other bit of the byte target.</summary>
internal sealed record BehavioralEffectWriteBits(int Order, string TargetId, int InputVersion,
    int OutputVersion, int BitOffset, int BitWidth, string ValueId) : BehavioralEffectOperation(Order);

internal sealed record BehavioralEffectReadMemory(int Order, string TargetId, int MemoryVersion,
    string IndexValueId, string ResultValueId) : BehavioralEffectOperation(Order);

internal sealed record BehavioralEffectWriteMemory(int Order, string TargetId, int InputVersion,
    int OutputVersion, string IndexValueId, string ValueId) : BehavioralEffectOperation(Order);

/// <summary>
/// One path through the transition. Predicates are a conjunction; different paths must form
/// a complete, non-overlapping partition of the bounded Boolean predicate space.
/// </summary>
internal sealed record BehavioralEffectPath(string Id,
    IReadOnlyList<BehavioralEffectPredicate> Predicates,
    IReadOnlyList<BehavioralEffectOperation> Operations,
    IReadOnlyDictionary<string, int> ReturnStateVersions,
    string ReturnValueId,
    IReadOnlyDictionary<string, int>? ReturnMemoryVersions = null);

internal sealed record BehavioralEffectValidationResult(bool Valid, string? Refusal)
{
    public static BehavioralEffectValidationResult Accept() => new(true, null);
    public static BehavioralEffectValidationResult Refuse(string reason) => new(false, reason);
}

internal sealed record BehavioralEffectEvaluation(string PathId, object? ReturnValue,
    IReadOnlyDictionary<string, object> State, IReadOnlyList<string> OperationTrace,
    IReadOnlyDictionary<string, IReadOnlyList<object>>? Memory = null,
    IReadOnlyDictionary<string, object>? SsaValues = null,
    IReadOnlyDictionary<string, int>? StateVersions = null,
    IReadOnlyDictionary<string, int>? MemoryVersions = null,
    bool Completed = true);

/// <summary>Structural checks and a tiny interpreter for the model-level experiment only.</summary>
internal sealed class BehavioralEffectTransitionPrototypeValidator(BehavioralHelperBinding? helper = null)
{
    private const int MaxPredicateValues = 8;

    public BehavioralEffectValidationResult Validate(BehavioralEffectTransitionPrototype model)
    {
        ArgumentNullException.ThrowIfNull(model);
        IReadOnlyList<BehavioralEffectMemoryTarget> memoryTargetList = model.MemoryTargets ?? [];
        if (string.IsNullOrWhiteSpace(model.ModelName) || model.Values.Count > 256 ||
            model.StateTargets.Count > 32 || memoryTargetList.Count > 16 ||
            model.StateTargets.Count == 0 && memoryTargetList.Count == 0 || model.Paths.Count is < 1 or > 256 ||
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
                ((target.StorageRegionId is null) != (target.RegionBitWidth == 0)) ||
                target.RegionBitOffset < 0 || target.RegionBitWidth < 0 ||
                target.StorageRegionId is null && target.RegionBitOffset != 0 ||
                target.StorageRegionId is not null &&
                    (!ExactIdentity(target.StorageRegionId) || target.RegionBitWidth != target.Type.Width ||
                     target.RegionBitOffset > 64 - target.RegionBitWidth) ||
                !targets.TryAdd(target.Id, target))
                return Refuse("State target identity, type, or uniqueness is invalid.");
        }

        Dictionary<string, BehavioralEffectMemoryTarget> memoryTargets = new(StringComparer.Ordinal);
        foreach (BehavioralEffectMemoryTarget target in memoryTargetList)
        {
            if (target is null || !ExactIdentity(target.Id) || target.ElementType != ByteType ||
                target.ElementCount is < 1 or > 16 || target.ElementOffset < 0 ||
                target.ElementOffset > 16 - target.ElementCount ||
                target.StorageRegionId is null && target.ElementOffset != 0 ||
                target.StorageRegionId is not null && !ExactIdentity(target.StorageRegionId) ||
                targets.ContainsKey(target.Id) || !memoryTargets.TryAdd(target.Id, target))
                return Refuse("Memory target identity, byte element type, or finite extent is invalid.");
        }
        if (!MemoryAliasProofsComplete(memoryTargetList, model.MemoryAliasProofs ?? []))
            return Refuse("Memory alias facts are missing, unknown, or inconsistent with the declared region windows.");
        if (model.Join is null && model.MemoryJoin is not null)
            return Refuse("Memory phi requires a CFG join.");
        if (model.Join is not null && memoryTargets.Count > 0 && model.MemoryJoin is null)
            return Refuse("Memory effects across CFG joins require an explicit memory phi.");
        if (model.MemoryJoin is not null && (model.Join is null || memoryTargets.Count == 0))
            return Refuse("Memory phi requires a CFG join and at least one declared memory target.");

        if (!AliasProofsComplete(model.StateTargets, model.AliasProofs))
            return Refuse("Distinct state targets need explicit alias facts consistent with their backing projections.");

        Dictionary<string, int> preludeVersions = InitialVersions(targets.Values);
        Dictionary<string, int> preludeMemoryVersions = InitialMemoryVersions(memoryTargets.Values);
        HashSet<string> preludeAvailable = values.Values
            .Where(value => value.Kind is BehavioralEffectValueKind.Input or BehavioralEffectValueKind.ExistingSsa)
            .Select(value => value.Id).ToHashSet(StringComparer.Ordinal);
        HashSet<string> stateReadDefinitions = new(StringComparer.Ordinal);
        HashSet<string> computeDefinitions = new(StringComparer.Ordinal);
        HashSet<string> memoryReadDefinitions = new(StringComparer.Ordinal);
        if (!ValidateOperations(model.Prelude, values, targets, memoryTargets, preludeVersions,
                preludeMemoryVersions, preludeAvailable, stateReadDefinitions, memoryReadDefinitions,
                computeDefinitions, out string? preludeReason))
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

            IReadOnlyDictionary<string, int> pathMemoryReturns = path.ReturnMemoryVersions ??
                new Dictionary<string, int>(StringComparer.Ordinal);
            if (pathMemoryReturns.Count != memoryTargets.Count ||
                pathMemoryReturns.Keys.Any(key => !memoryTargets.ContainsKey(key)) ||
                memoryTargets.Keys.Any(key => !pathMemoryReturns.ContainsKey(key)))
                return Refuse($"Path '{path.Id}' must return each memory version exactly once.");

            Dictionary<string, int> versions = new(preludeVersions, StringComparer.Ordinal);
            Dictionary<string, int> memoryVersions = new(preludeMemoryVersions, StringComparer.Ordinal);
            HashSet<string> pathAvailable = new(preludeAvailable, StringComparer.Ordinal);
            if (path.Predicates.Any(predicate => !pathAvailable.Contains(predicate.BooleanValueId)))
                return Refuse($"Path '{path.Id}' predicate is not available before branch selection.");
            if (!ValidateOperations(path.Operations, values, targets, memoryTargets, versions, memoryVersions,
                    pathAvailable, stateReadDefinitions, memoryReadDefinitions, computeDefinitions,
                    out string? pathReason))
                return Refuse($"Path '{path.Id}': {pathReason}");
            if (!pathAvailable.Contains(path.ReturnValueId))
                return Refuse($"Path '{path.Id}' returns an SSA value unavailable on that path.");
            if (path.ReturnStateVersions.Any(pair => versions[VersionKey(targets[pair.Key])] != pair.Value))
                return Refuse($"Path '{path.Id}' returns a stale or unrelated state version.");
            if (pathMemoryReturns.Any(pair =>
                    memoryVersions[MemoryVersionKey(memoryTargets[pair.Key])] != pair.Value))
                return Refuse($"Path '{path.Id}' returns a stale or unrelated memory version.");
        }

        if (model.Join is not null)
        {
            BehavioralEffectJoin join = model.Join!;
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
                    !TryNextVersion(state.IncomingByPredecessor.Values.Max(), out int nextJoinVersion) ||
                    state.OutputVersion != nextJoinVersion)
                    return Refuse("Join state argument has a missing, duplicate, stale or unrelated edge.");
            }
            if (joined.Count != targets.Count)
                return Refuse("Join must merge every state target exactly once.");
            foreach (var region in targets.Values.GroupBy(VersionKey, StringComparer.Ordinal))
            {
                int[] regionOutputs = region.Select(target => joined[target.Id]).Distinct().ToArray();
                if (regionOutputs.Length != 1)
                    return Refuse("Join state arguments for one backing region must share a version.");
            }
            Dictionary<string, int> joinedVersions = targets.Values
                .GroupBy(VersionKey, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => joined[group.First().Id], StringComparer.Ordinal);

            // Only dominating definitions and the block argument survive convergence.
            var available = new HashSet<string>(preludeAvailable, StringComparer.Ordinal) { argument.Id };
            Dictionary<string, int> joinedMemoryVersions = new(preludeMemoryVersions, StringComparer.Ordinal);
            var memoryArguments = join is not null ? model.MemoryJoin?.Arguments ?? [] : [];
            var expectedMemoryRegions = memoryTargets.Values.Select(MemoryVersionKey)
                .Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
            if (memoryArguments.Count != expectedMemoryRegions.Count ||
                memoryArguments.Select(argument => argument.BackingRegionKey).Distinct(StringComparer.Ordinal).Count() != memoryArguments.Count ||
                memoryArguments.Any(argument => !expectedMemoryRegions.Contains(argument.BackingRegionKey) ||
                    !ExactEdges(argument.IncomingByPredecessor, pathIds) ||
                    model.Paths.Any(path => !path.ReturnMemoryVersions!.TryGetValue(
                        memoryTargets.Values.First(target => MemoryVersionKey(target) == argument.BackingRegionKey).Id,
                        out int incoming) || argument.IncomingByPredecessor[path.Id] != incoming) ||
                    !TryNextVersion(argument.IncomingByPredecessor.Values.Max(), out int next) ||
                    argument.OutputVersion != next))
                return Refuse("Memory phi has a missing, duplicate, stale, unrelated or non-next edge.");
            foreach (var group in memoryTargets.Values.GroupBy(MemoryVersionKey, StringComparer.Ordinal))
            {
                var argumentForRegion = memoryArguments.SingleOrDefault(argument => argument.BackingRegionKey == group.Key);
                if (argumentForRegion is null) return Refuse("Memory phi must merge every backing region exactly once.");
                foreach (var target in group)
                {
                    if (model.Paths.Any(path => path.ReturnMemoryVersions![target.Id] !=
                            path.ReturnMemoryVersions![group.First().Id]))
                        return Refuse("Memory views sharing a backing region must return one edge version.");
                    joinedMemoryVersions[group.Key] = argumentForRegion.OutputVersion;
                }
            }
            if (!ValidateOperations(join!.Operations, values, targets, memoryTargets, joinedVersions,
                    joinedMemoryVersions, available,
                    stateReadDefinitions, memoryReadDefinitions, computeDefinitions, out var reason))
                return Refuse($"Join '{argument.BlockId}': {reason}");
            foreach (BehavioralEffectStateTarget target in targets.Values)
                joined[target.Id] = joinedVersions[VersionKey(target)];
            Dictionary<string, int> expectedJoinedMemoryReturns = memoryTargets.Values.ToDictionary(target => target.Id,
                target => joinedMemoryVersions[MemoryVersionKey(target)], StringComparer.Ordinal);
            var joinMemoryReturns = join.ReturnMemoryVersions ?? new Dictionary<string, int>(StringComparer.Ordinal);
            if (!ExactMap(joinMemoryReturns, expectedJoinedMemoryReturns) ||
                !available.Contains(join.ReturnValueId) || values[join.ReturnValueId].Type != model.ReturnType ||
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
            if ((value.Kind == BehavioralEffectValueKind.MemoryRead) != memoryReadDefinitions.Contains(value.Id))
                return Refuse("Memory-read SSA definitions must correspond one-to-one with ReadMemory operations.");
            if ((value.Kind == BehavioralEffectValueKind.Computed) != computeDefinitions.Contains(value.Id))
                return Refuse("Computed SSA definitions must correspond one-to-one with Compute operations.");
        }

        return BehavioralEffectValidationResult.Accept();
    }

    private static bool ExactEdges<T>(IReadOnlyDictionary<string, T> edges, HashSet<string> pathIds) =>
        edges.Count == pathIds.Count && pathIds.SetEquals(edges.Keys);

    private static bool ExactMap<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> actual,
        IReadOnlyDictionary<TKey, TValue> expected) where TKey : notnull =>
        actual.Count == expected.Count && expected.All(pair => actual.TryGetValue(pair.Key, out TValue? value) &&
            EqualityComparer<TValue>.Default.Equals(value, pair.Value));

    public bool TryEvaluate(BehavioralEffectTransitionPrototype model,
        IReadOnlyDictionary<string, object> initialState,
        IReadOnlyDictionary<string, object> inputAndExistingSsaValues,
        out BehavioralEffectEvaluation? evaluation, out string? refusal)
    {
        return TryEvaluateWithMemory(model, initialState,
            new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal), inputAndExistingSsaValues,
            out evaluation, out _, out refusal);
    }

    public bool TryEvaluateWithMemory(BehavioralEffectTransitionPrototype model,
        IReadOnlyDictionary<string, object> initialState,
        IReadOnlyDictionary<string, IReadOnlyList<object>> initialMemory,
        IReadOnlyDictionary<string, object> inputAndExistingSsaValues,
        out BehavioralEffectEvaluation? evaluation, out BehavioralEffectFault? fault, out string? refusal)
    {
        evaluation = null;
        fault = null;
        refusal = null;
        if (initialMemory is null)
            return Fail("Initial memory image map is null.", out refusal);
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
        Dictionary<string, BehavioralEffectMemoryTarget> memoryTargets = (model.MemoryTargets ?? [])
            .ToDictionary(t => t.Id, StringComparer.Ordinal);
        Dictionary<string, object> state = new(StringComparer.Ordinal);
        Dictionary<string, ulong> regionBits = new(StringComparer.Ordinal);
        Dictionary<string, int> versions = InitialVersions(targets.Values);
        Dictionary<string, int> memoryVersions = InitialMemoryVersions(memoryTargets.Values);
        Dictionary<string, byte[]> memories = new(StringComparer.Ordinal);
        Dictionary<string, bool[]> initializedMemory = new(StringComparer.Ordinal);
        Dictionary<string, object> valueEnvironment = new(StringComparer.Ordinal);

        if (initialMemory.Count != memoryTargets.Count)
            return Fail("Initial memory image must bind every declared finite region exactly once.", out refusal);
        foreach (var group in memoryTargets.Values.GroupBy(MemoryVersionKey, StringComparer.Ordinal))
        {
            int extent = group.Max(target => target.ElementOffset + target.ElementCount);
            memories.Add(group.Key, new byte[extent]);
            initializedMemory.Add(group.Key, new bool[extent]);
        }
        foreach (BehavioralEffectMemoryTarget memoryTarget in memoryTargets.Values)
        {
            if (!initialMemory.TryGetValue(memoryTarget.Id, out IReadOnlyList<object>? image) ||
                image is null || image.Count != memoryTarget.ElementCount ||
                image.Any(element => element is not byte))
                return Fail($"Initial memory image '{memoryTarget.Id}' has a wrong extent or element type.", out refusal);
            byte[] backing = memories[MemoryVersionKey(memoryTarget)];
            bool[] initialized = initializedMemory[MemoryVersionKey(memoryTarget)];
            for (int i = 0; i < image.Count; i++)
            {
                byte value = (byte)image[i];
                int absolute = memoryTarget.ElementOffset + i;
                if (initialized[absolute] && backing[absolute] != value)
                    return Fail("Initial memory views disagree on overlapping backing bytes.", out refusal);
                backing[absolute] = value;
                initialized[absolute] = true;
            }
        }

        foreach (string targetId in targets.Keys)
        {
            if (!initialState.TryGetValue(targetId, out object? initial) || initial is null ||
                !RuntimeTypeMatches(targets[targetId].Type, initial))
                return Fail($"Initial state for '{targetId}' is missing or has the wrong runtime type.", out refusal);
        }
        foreach (var region in targets.Values.GroupBy(VersionKey, StringComparer.Ordinal))
        foreach (var aliasGroup in region.GroupBy(target => (target.RegionBitOffset, target.RegionBitWidth)))
        {
            object[] initialViews = aliasGroup.Select(target => initialState[target.Id]).ToArray();
            if (initialViews.Skip(1).Any(value => !Equals(value, initialViews[0])))
                return Fail("Must-alias initial state projections disagree.", out refusal);
        }
        foreach (string targetId in targets.Keys)
        {
            object initial = initialState[targetId];
            if (!TryWriteRegionValue(targets[targetId], initial, regionBits, out string? regionFailure))
                return Fail(regionFailure ?? "Initial state projections conflict.", out refusal);
        }
        RefreshRegionViews(targets, regionBits, state);

        foreach (BehavioralEffectValue value in model.Values.Where(v =>
                     v.Kind is BehavioralEffectValueKind.Input or BehavioralEffectValueKind.ExistingSsa))
        {
            if (!inputAndExistingSsaValues.TryGetValue(value.Id, out object? supplied) || supplied is null ||
                !RuntimeTypeMatches(value.Type, supplied))
                return Fail($"SSA value '{value.Id}' is missing or has the wrong runtime type.", out refusal);
            valueEnvironment.Add(value.Id, supplied);
        }

        List<string> operationTrace = [];
        BehavioralEffectEvaluation FaultSnapshot(string pathId, BehavioralEffectFault explicitFault)
        {
            operationTrace.Add(explicitFault.HelperSymbol is { } helperSymbol && explicitFault.OperationId is { } helperOperationId
                ? $"Fault:{explicitFault.Kind}:Helper:{helperSymbol}:{helperOperationId}"
                : explicitFault.OperationId is { } operationId
                ? $"Fault:{explicitFault.Kind}:Compute:{operationId}"
                : $"Fault:{explicitFault.Kind}:{explicitFault.TargetId}[{explicitFault.Index}]");
            Dictionary<string, IReadOnlyList<object>> memorySnapshot = memoryTargets.Values.ToDictionary(
                target => target.Id,
                target => (IReadOnlyList<object>)memories[MemoryVersionKey(target)]
                    .Skip(target.ElementOffset).Take(target.ElementCount).Cast<object>().ToArray(),
                StringComparer.Ordinal);
            Dictionary<string, int> stateVersionSnapshot = targets.Values.ToDictionary(
                target => target.Id, target => versions[VersionKey(target)], StringComparer.Ordinal);
            Dictionary<string, int> memoryVersionSnapshot = memoryTargets.Values.ToDictionary(
                target => target.Id, target => memoryVersions[MemoryVersionKey(target)], StringComparer.Ordinal);
            return new(pathId, null, new Dictionary<string, object>(state, StringComparer.Ordinal),
                operationTrace.ToArray(), memorySnapshot,
                new Dictionary<string, object>(valueEnvironment, StringComparer.Ordinal),
                stateVersionSnapshot, memoryVersionSnapshot, Completed: false);
        }

        if (!Execute(model.Prelude, targets, memoryTargets, values, state, regionBits, memories,
                versions, memoryVersions, valueEnvironment, operationTrace, out fault, out refusal))
        {
            if (fault is { } preludeFault) evaluation = FaultSnapshot("prelude", preludeFault);
            return false;
        }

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
        if (!Execute(selected.Operations, targets, memoryTargets, values, state, regionBits, memories,
                versions, memoryVersions, valueEnvironment, operationTrace, out fault, out refusal))
        {
            if (fault is { } pathFault) evaluation = FaultSnapshot(selected.Id, pathFault);
            return false;
        }

        string resultId = selected.ReturnValueId;
        var finalVersions = selected.ReturnStateVersions;
        IReadOnlyDictionary<string, int> finalMemoryVersions = selected.ReturnMemoryVersions ??
            new Dictionary<string, int>(StringComparer.Ordinal);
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
                string regionKey = VersionKey(targets[target.TargetId]);
                if (versions[regionKey] != version)
                    return Fail("Selected state edge does not match the executed path.", out refusal);
                versions[regionKey] = target.OutputVersion;
                operationTrace.Add($"StatePhi:{target.TargetId}@{version}->{target.OutputVersion}");
            }
            foreach (var memoryArgument in model.MemoryJoin?.Arguments ?? [])
            {
                int incomingMemoryVersion = memoryArgument.IncomingByPredecessor[selected.Id];
                if (memoryVersions[memoryArgument.BackingRegionKey] != incomingMemoryVersion)
                    return Fail("Selected memory edge does not match the executed path.", out refusal);
                memoryVersions[memoryArgument.BackingRegionKey] = memoryArgument.OutputVersion;
                operationTrace.Add($"MemoryPhi:{memoryArgument.BackingRegionKey}@{incomingMemoryVersion}->{memoryArgument.OutputVersion}");
            }
            if (!Execute(join.Operations, targets, memoryTargets, values, state, regionBits, memories,
                    versions, memoryVersions, valueEnvironment, operationTrace, out fault, out refusal))
            {
                if (fault is { } joinFault) evaluation = FaultSnapshot(join.ValueArgument.BlockId, joinFault);
                return false;
            }
            resultId = join.ReturnValueId;
            finalVersions = join.ReturnStateVersions;
            finalMemoryVersions = join.ReturnMemoryVersions ?? new Dictionary<string, int>(StringComparer.Ordinal);
        }

        Dictionary<string, object> returnedState = new(StringComparer.Ordinal);
        foreach ((string targetId, int version) in finalVersions)
        {
            if (versions[VersionKey(targets[targetId])] != version)
                return Fail("Runtime state version differs from the declared return version.", out refusal);
            returnedState.Add(targetId, state[targetId]);
        }
        foreach ((string memoryTargetId, int memoryVersion) in finalMemoryVersions)
        {
            if (memoryVersions[MemoryVersionKey(memoryTargets[memoryTargetId])] != memoryVersion)
                return Fail("Runtime memory version differs from the declared return version.", out refusal);
        }
        if (!valueEnvironment.TryGetValue(resultId, out object? returnValue) || returnValue is null ||
            !RuntimeTypeMatches(model.ReturnType, returnValue))
            return Fail("Return SSA value is missing or has the wrong runtime type.", out refusal);

        var returnedMemory = memoryTargets.Values.ToDictionary(target => target.Id,
            target => (IReadOnlyList<object>)memories[MemoryVersionKey(target)]
                .Skip(target.ElementOffset).Take(target.ElementCount).Cast<object>().ToArray(), StringComparer.Ordinal);
        evaluation = new BehavioralEffectEvaluation(selected.Id, returnValue, returnedState, operationTrace,
            returnedMemory, new Dictionary<string, object>(valueEnvironment, StringComparer.Ordinal),
            targets.Values.ToDictionary(target => target.Id, target => versions[VersionKey(target)], StringComparer.Ordinal),
            memoryTargets.Values.ToDictionary(target => target.Id,
                target => memoryVersions[MemoryVersionKey(target)], StringComparer.Ordinal));
        return true;
    }

    private bool ValidateOperations(IReadOnlyList<BehavioralEffectOperation> operations,
        IReadOnlyDictionary<string, BehavioralEffectValue> values,
        IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets,
        IReadOnlyDictionary<string, BehavioralEffectMemoryTarget> memoryTargets,
        Dictionary<string, int> versions, Dictionary<string, int> memoryVersions,
        HashSet<string> available, HashSet<string> stateReadDefinitions,
        HashSet<string> memoryReadDefinitions, HashSet<string> computeDefinitions, out string? reason)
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
                        compute.Opcode == BehavioralEffectComputeOpcode.IncrementU16FaultOnZero &&
                            operation is not BehavioralHelperCall ||
                        !ComputeTypesMatch(compute, values))
                        return Fail("Compute opcode, ordered operands, or result definition/type is invalid.", out reason);
                    available.Add(compute.ResultValueId);
                    break;

                case BehavioralEffectReadState read:
                    if (!BehavioralEffectStateOperationBinding.TryCreate(read, values, targets,
                            out BehavioralEffectStateOperationBinding? readBinding, out _) ||
                        readBinding!.Kind != BehavioralEffectStateOperationKind.ReadState ||
                        !targets.TryGetValue(readBinding.TargetId, out BehavioralEffectStateTarget? readTarget) ||
                        !versions.TryGetValue(VersionKey(readTarget), out int currentReadVersion) ||
                        readBinding.InputVersion != currentReadVersion ||
                        !stateReadDefinitions.Add(readBinding.ValueId) || !available.Add(readBinding.ValueId))
                        return Fail("ReadState target/version/result definition is invalid.", out reason);
                    break;

                case BehavioralEffectReadBits readBits:
                    if (!TrySlice(readBits.BitOffset, readBits.BitWidth, out _) ||
                        !targets.TryGetValue(readBits.TargetId, out BehavioralEffectStateTarget? bitsTarget) ||
                        bitsTarget.Type != ByteType || !versions.TryGetValue(VersionKey(bitsTarget), out int bitsVersion) ||
                        bitsVersion != readBits.StateVersion ||
                        !values.TryGetValue(readBits.ResultValueId, out BehavioralEffectValue? bitsResult) ||
                        bitsResult.Kind != BehavioralEffectValueKind.StateRead ||
                        bitsResult.Type != (readBits.BitWidth == 1 ? BoolType : ByteType) ||
                        !stateReadDefinitions.Add(readBits.ResultValueId) || !available.Add(readBits.ResultValueId))
                        return Fail("ReadBits target, slice, version or result type is invalid.", out reason);
                    break;

                case BehavioralEffectWriteBits writeBits:
                    if (!TrySlice(writeBits.BitOffset, writeBits.BitWidth, out _) ||
                        !targets.TryGetValue(writeBits.TargetId, out BehavioralEffectStateTarget? writeBitsTarget) ||
                        writeBitsTarget.Type != ByteType ||
                        !versions.TryGetValue(VersionKey(writeBitsTarget), out int bitsInput) ||
                        bitsInput != writeBits.InputVersion ||
                        !TryNextVersion(writeBits.InputVersion, out int nextBitsVersion) ||
                        writeBits.OutputVersion != nextBitsVersion ||
                        !values.TryGetValue(writeBits.ValueId, out BehavioralEffectValue? bitsValue) ||
                        bitsValue.Type != (writeBits.BitWidth == 1 ? BoolType : ByteType) ||
                        !available.Contains(writeBits.ValueId))
                        return Fail("WriteBits target, slice, version or typed SSA input is invalid.", out reason);
                    versions[VersionKey(writeBitsTarget)] = writeBits.OutputVersion;
                    break;

                case BehavioralEffectWriteState write:
                    if (!BehavioralEffectStateOperationBinding.TryCreate(write, values, targets,
                            out BehavioralEffectStateOperationBinding? writeBinding, out _) ||
                        writeBinding!.Kind != BehavioralEffectStateOperationKind.WriteState ||
                        !targets.TryGetValue(writeBinding.TargetId, out BehavioralEffectStateTarget? writeTarget) ||
                        !versions.TryGetValue(VersionKey(writeTarget), out int currentWriteVersion) ||
                        writeBinding.InputVersion != currentWriteVersion ||
                        !TryNextVersion(writeBinding.InputVersion, out int nextWriteVersion) ||
                        writeBinding.OutputVersion != nextWriteVersion || !available.Contains(writeBinding.ValueId))
                        return Fail("WriteState target, version chain, or typed SSA input is invalid.", out reason);
                    versions[VersionKey(writeTarget)] = writeBinding.OutputVersion!.Value;
                    break;

                case BehavioralEffectReadMemory readMemory:
                    if (!ExactIdentity(readMemory.TargetId) || !ExactIdentity(readMemory.IndexValueId) ||
                        !ExactIdentity(readMemory.ResultValueId) ||
                        !memoryTargets.TryGetValue(readMemory.TargetId, out BehavioralEffectMemoryTarget? readMemoryTarget) ||
                        !memoryVersions.TryGetValue(MemoryVersionKey(readMemoryTarget), out int currentMemoryReadVersion) ||
                        readMemory.MemoryVersion != currentMemoryReadVersion ||
                        !values.TryGetValue(readMemory.IndexValueId, out BehavioralEffectValue? readIndex) ||
                        readIndex.Type != Int32Type || !available.Contains(readMemory.IndexValueId) ||
                        !values.TryGetValue(readMemory.ResultValueId, out BehavioralEffectValue? readMemoryResult) ||
                        readMemoryResult.Kind != BehavioralEffectValueKind.MemoryRead ||
                        readMemoryResult.Type != readMemoryTarget.ElementType ||
                        !memoryReadDefinitions.Add(readMemory.ResultValueId) || !available.Add(readMemory.ResultValueId))
                        return Fail("ReadMemory target, version, typed index or result definition is invalid.", out reason);
                    break;

                case BehavioralEffectWriteMemory writeMemory:
                    if (!ExactIdentity(writeMemory.TargetId) || !ExactIdentity(writeMemory.IndexValueId) ||
                        !ExactIdentity(writeMemory.ValueId) ||
                        !memoryTargets.TryGetValue(writeMemory.TargetId, out BehavioralEffectMemoryTarget? writeMemoryTarget) ||
                        !memoryVersions.TryGetValue(MemoryVersionKey(writeMemoryTarget), out int currentMemoryWriteVersion) ||
                        writeMemory.InputVersion != currentMemoryWriteVersion ||
                        !TryNextVersion(writeMemory.InputVersion, out int nextMemoryVersion) ||
                        writeMemory.OutputVersion != nextMemoryVersion ||
                        !values.TryGetValue(writeMemory.IndexValueId, out BehavioralEffectValue? writeIndex) ||
                        writeIndex.Type != Int32Type || !available.Contains(writeMemory.IndexValueId) ||
                        !values.TryGetValue(writeMemory.ValueId, out BehavioralEffectValue? memoryWriteValue) ||
                        memoryWriteValue.Type != writeMemoryTarget.ElementType || !available.Contains(writeMemory.ValueId))
                        return Fail("WriteMemory target, version, typed index or element value is invalid.", out reason);
                    memoryVersions[MemoryVersionKey(writeMemoryTarget)] = writeMemory.OutputVersion;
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
        Dictionary<(string Left, string Right), BehavioralEffectAliasDisposition> dispositions = [];
        foreach (BehavioralEffectAliasProof proof in proofs)
        {
            if (StringComparer.Ordinal.Compare(proof.LeftTargetId, proof.RightTargetId) >= 0 ||
                !targets.Any(t => t.Id == proof.LeftTargetId) || !targets.Any(t => t.Id == proof.RightTargetId) ||
                proof.Disposition is not (BehavioralEffectAliasDisposition.ProvenDisjoint or
                    BehavioralEffectAliasDisposition.MustAlias) ||
                !seen.Add((proof.LeftTargetId, proof.RightTargetId)))
                return false;
            dispositions.Add((proof.LeftTargetId, proof.RightTargetId), proof.Disposition);
        }
        for (int i = 0; i < targets.Count; i++)
            for (int j = i + 1; j < targets.Count; j++)
            {
                BehavioralEffectStateTarget leftTarget = targets[i], rightTarget = targets[j];
                // Every pair needs an explicit proof; shared regions additionally bind that
                // proof to the declared projection intervals below.
                string left = leftTarget.Id, right = rightTarget.Id;
                if (StringComparer.Ordinal.Compare(left, right) > 0) (left, right) = (right, left);
                if (!seen.Contains((left, right))) return false;
                if (leftTarget.StorageRegionId is not null &&
                    leftTarget.StorageRegionId == rightTarget.StorageRegionId)
                {
                    bool exactProjection = leftTarget.RegionBitOffset == rightTarget.RegionBitOffset &&
                        leftTarget.RegionBitWidth == rightTarget.RegionBitWidth &&
                        leftTarget.RegionBitWidth == leftTarget.Type.Width &&
                        rightTarget.RegionBitWidth == rightTarget.Type.Width;
                    bool disjointProjection = !RangesOverlap(leftTarget.RegionBitOffset,
                        leftTarget.RegionBitWidth, rightTarget.RegionBitOffset, rightTarget.RegionBitWidth) &&
                        leftTarget.RegionBitWidth == leftTarget.Type.Width &&
                        rightTarget.RegionBitWidth == rightTarget.Type.Width;
                    BehavioralEffectAliasDisposition disposition = dispositions[(left, right)];
                    if ((disposition == BehavioralEffectAliasDisposition.MustAlias && !exactProjection) ||
                        (disposition == BehavioralEffectAliasDisposition.ProvenDisjoint && !disjointProjection))
                        return false;
                }
                else if (dispositions[(left, right)] != BehavioralEffectAliasDisposition.ProvenDisjoint)
                    return false;
            }
        return true;
    }

    private static bool MemoryAliasProofsComplete(IReadOnlyList<BehavioralEffectMemoryTarget> targets,
        IReadOnlyList<BehavioralEffectMemoryAliasProof> proofs)
    {
        HashSet<(string Left, string Right)> seen = [];
        Dictionary<(string Left, string Right), BehavioralEffectAliasDisposition> dispositions = [];
        foreach (BehavioralEffectMemoryAliasProof proof in proofs)
        {
            if (proof is null || !ExactIdentity(proof.LeftTargetId) || !ExactIdentity(proof.RightTargetId) ||
                StringComparer.Ordinal.Compare(proof.LeftTargetId, proof.RightTargetId) >= 0 ||
                proof.Disposition is not (BehavioralEffectAliasDisposition.ProvenDisjoint or
                    BehavioralEffectAliasDisposition.MustAlias or BehavioralEffectAliasDisposition.MayAlias) ||
                !targets.Any(target => target.Id == proof.LeftTargetId) ||
                !targets.Any(target => target.Id == proof.RightTargetId) ||
                !seen.Add((proof.LeftTargetId, proof.RightTargetId)))
                return false;
            dispositions.Add((proof.LeftTargetId, proof.RightTargetId), proof.Disposition);
        }

        for (int leftIndex = 0; leftIndex < targets.Count; leftIndex++)
        for (int rightIndex = leftIndex + 1; rightIndex < targets.Count; rightIndex++)
        {
            BehavioralEffectMemoryTarget leftTarget = targets[leftIndex];
            BehavioralEffectMemoryTarget rightTarget = targets[rightIndex];
            string leftId = leftTarget.Id, rightId = rightTarget.Id;
            if (StringComparer.Ordinal.Compare(leftId, rightId) > 0) (leftId, rightId) = (rightId, leftId);
            if (!dispositions.TryGetValue((leftId, rightId), out BehavioralEffectAliasDisposition actual))
                return false;

            BehavioralEffectAliasDisposition expected = BehavioralEffectAliasDisposition.ProvenDisjoint;
            if (leftTarget.StorageRegionId is not null &&
                leftTarget.StorageRegionId == rightTarget.StorageRegionId)
            {
                bool exactWindow = leftTarget.ElementOffset == rightTarget.ElementOffset &&
                    leftTarget.ElementCount == rightTarget.ElementCount;
                bool overlaps = RangesOverlap(leftTarget.ElementOffset, leftTarget.ElementCount,
                    rightTarget.ElementOffset, rightTarget.ElementCount);
                expected = exactWindow ? BehavioralEffectAliasDisposition.MustAlias :
                    overlaps ? BehavioralEffectAliasDisposition.MayAlias :
                    BehavioralEffectAliasDisposition.ProvenDisjoint;
            }
            if (actual != expected) return false;
        }
        return seen.Count == targets.Count * (targets.Count - 1) / 2;
    }

    private bool Execute(IReadOnlyList<BehavioralEffectOperation> operations,
        IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets,
        IReadOnlyDictionary<string, BehavioralEffectMemoryTarget> memoryTargets,
        IReadOnlyDictionary<string, BehavioralEffectValue> valueDefinitions,
        Dictionary<string, object> state, Dictionary<string, ulong> regionBits,
        Dictionary<string, byte[]> memories, Dictionary<string, int> versions,
        Dictionary<string, int> memoryVersions, Dictionary<string, object> values,
        List<string> operationTrace, out BehavioralEffectFault? fault, out string? refusal)
    {
        fault = null;
        refusal = null;
        foreach (BehavioralEffectOperation operation in operations)
        {
            switch (operation is BehavioralHelperCall call ? helper?.Resolve(call) : operation)
            {
                case BehavioralEffectCompute compute:
                    if (operation is BehavioralHelperCall invoked)
                        operationTrace.Add($"Helper:{invoked.Symbol}:{invoked.Fault}");
                    bool computedSuccessfully = Compute(compute.Opcode, compute.OperandValueIds, values,
                        compute.ResultValueId, out object? computed, out fault);
                    if (!computedSuccessfully)
                    {
                        if (fault is { } computeFault)
                        {
                            if (operation is BehavioralHelperCall helperCall)
                            {
                                fault = BehavioralEffectFault.ForHelper(computeFault.Kind,
                                    compute.ResultValueId, helperCall.Symbol);
                                operationTrace.Add($"HelperFault:{helperCall.Symbol}:{compute.ResultValueId}:{computeFault.Kind}");
                            }
                            else
                                operationTrace.Add($"ComputeFault:{compute.Opcode}:{compute.ResultValueId}:{computeFault.Kind}");
                            refusal = null;
                            return false;
                        }
                        return Fail("Compute operation could not define its typed result.", out refusal);
                    }
                    if (computed is null ||
                        !RuntimeTypeMatches(valueDefinitions[compute.ResultValueId].Type, computed) ||
                        !values.TryAdd(compute.ResultValueId, computed))
                        return Fail("Compute operation could not define its typed result.", out refusal);
                    operationTrace.Add($"Compute:{compute.Opcode}:{compute.ResultValueId}");
                    break;

                case BehavioralEffectReadState read:
                    if (versions[VersionKey(targets[read.TargetId])] != read.StateVersion ||
                        !values.TryAdd(read.ResultValueId, state[read.TargetId]))
                        return Fail("ReadState could not bind the exact current state version.", out refusal);
                    operationTrace.Add($"ReadState:{read.TargetId}@{read.StateVersion}");
                    break;
                case BehavioralEffectReadBits readBits:
                    if (versions[VersionKey(targets[readBits.TargetId])] != readBits.StateVersion ||
                        state[readBits.TargetId] is not byte byteState ||
                        !values.TryAdd(readBits.ResultValueId, ExtractBits(byteState,
                            readBits.BitOffset, readBits.BitWidth)))
                        return Fail("ReadBits could not extract the exact current byte slice.", out refusal);
                    operationTrace.Add($"ReadBits:{readBits.TargetId}[{readBits.BitOffset}:{readBits.BitWidth}]@{readBits.StateVersion}");
                    break;

                case BehavioralEffectWriteBits writeBits:
                    if (versions[VersionKey(targets[writeBits.TargetId])] != writeBits.InputVersion ||
                        state[writeBits.TargetId] is not byte priorByte ||
                        !values.TryGetValue(writeBits.ValueId, out object? bitsValue) ||
                        !TryReplaceBits(priorByte, writeBits.BitOffset, writeBits.BitWidth, bitsValue,
                            out byte updatedByte))
                        return Fail("WriteBits runtime input/version is invalid.", out refusal);
                    if (!TryWriteRegionValue(targets[writeBits.TargetId], updatedByte, regionBits,
                            out string? writeBitsFailure))
                        return Fail(writeBitsFailure ?? "WriteBits backing region update failed.", out refusal);
                    RefreshRegionViews(targets, regionBits, state, VersionKey(targets[writeBits.TargetId]));
                    versions[VersionKey(targets[writeBits.TargetId])] = writeBits.OutputVersion;
                    operationTrace.Add($"WriteBits:{writeBits.TargetId}[{writeBits.BitOffset}:{writeBits.BitWidth}]@{writeBits.InputVersion}->{writeBits.OutputVersion}");
                    break;

                case BehavioralEffectWriteState write:
                    if (versions[VersionKey(targets[write.TargetId])] != write.InputVersion ||
                        !values.TryGetValue(write.ValueId, out object? writeValue) || writeValue is null ||
                        !RuntimeTypeMatches(targets[write.TargetId].Type, writeValue))
                        return Fail("WriteState runtime input/version is invalid.", out refusal);
                    if (!TryWriteRegionValue(targets[write.TargetId], writeValue, regionBits,
                            out string? writeFailure))
                        return Fail(writeFailure ?? "WriteState backing region update failed.", out refusal);
                    RefreshRegionViews(targets, regionBits, state, VersionKey(targets[write.TargetId]));
                    versions[VersionKey(targets[write.TargetId])] = write.OutputVersion;
                    operationTrace.Add($"WriteState:{write.TargetId}@{write.InputVersion}->{write.OutputVersion}");
                    break;

                case BehavioralEffectReadMemory readMemory:
                    if (!memoryTargets.TryGetValue(readMemory.TargetId, out BehavioralEffectMemoryTarget? readTarget) ||
                        !memoryVersions.TryGetValue(MemoryVersionKey(readTarget), out int currentReadMemoryVersion) ||
                        currentReadMemoryVersion != readMemory.MemoryVersion ||
                        !values.TryGetValue(readMemory.IndexValueId, out object? readIndexRaw) ||
                        readIndexRaw is not int readIndex || !memories.TryGetValue(MemoryVersionKey(readTarget), out byte[]? readRegion))
                        return Fail("ReadMemory runtime target, version or typed index is invalid.", out refusal);
                    if ((uint)readIndex >= (uint)readTarget.ElementCount)
                    {
                        fault = new("System.IndexOutOfRangeException", readMemory.TargetId, readIndex);
                        return Fail($"BoundsFault:{readMemory.TargetId}[{readIndex}] outside extent {readTarget.ElementCount}.", out refusal);
                    }
                    if (!values.TryAdd(readMemory.ResultValueId, readRegion[readTarget.ElementOffset + readIndex]))
                        return Fail("ReadMemory could not define its typed result.", out refusal);
                    operationTrace.Add($"ReadMemory:{readMemory.TargetId}[{readIndex}]@{readMemory.MemoryVersion}");
                    break;

                case BehavioralEffectWriteMemory writeMemory:
                    if (!memoryTargets.TryGetValue(writeMemory.TargetId, out BehavioralEffectMemoryTarget? writeTarget) ||
                        !memoryVersions.TryGetValue(MemoryVersionKey(writeTarget), out int currentWriteMemoryVersion) ||
                        currentWriteMemoryVersion != writeMemory.InputVersion ||
                        !values.TryGetValue(writeMemory.IndexValueId, out object? writeIndexRaw) ||
                        writeIndexRaw is not int writeIndex ||
                        !values.TryGetValue(writeMemory.ValueId, out object? writeElement) ||
                        writeElement is not byte byteElement ||
                        !memories.TryGetValue(MemoryVersionKey(writeTarget), out byte[]? writeRegion))
                        return Fail("WriteMemory runtime target, version, typed index or element is invalid.", out refusal);
                    if ((uint)writeIndex >= (uint)writeTarget.ElementCount)
                    {
                        fault = new("System.IndexOutOfRangeException", writeMemory.TargetId, writeIndex);
                        return Fail($"BoundsFault:{writeMemory.TargetId}[{writeIndex}] outside extent {writeTarget.ElementCount}.", out refusal);
                    }
                    writeRegion[writeTarget.ElementOffset + writeIndex] = byteElement;
                    memoryVersions[MemoryVersionKey(writeTarget)] = writeMemory.OutputVersion;
                    operationTrace.Add($"WriteMemory:{writeMemory.TargetId}[{writeIndex}]@{writeMemory.InputVersion}->{writeMemory.OutputVersion}");
                    break;
                default:
                    return Fail("Unknown runtime effect operation refuses.", out refusal);
            }
        }
        return true;
    }

    private static bool ComputeTypesMatch(BehavioralEffectCompute operation,
        IReadOnlyDictionary<string, BehavioralEffectValue> values)
    {
        if (BehavioralEffectComputeBinding.TryCreate(operation, values,
                out BehavioralEffectComputeBinding? binding, out _))
            return binding!.ResultType == values[operation.ResultValueId].Type;

        BehavioralEffectComputeOpcode opcode = operation.Opcode;
        IReadOnlyList<string> operands = operation.OperandValueIds;
        BehavioralScalarType result = values[operation.ResultValueId].Type;
        BehavioralScalarType Byte = new("byte", 8, false, false);
        BehavioralScalarType Int32 = new("int", 32, true, false);
        BehavioralScalarType U16 = new("ushort", 16, false, false);
        BehavioralScalarType Int = new("int", 32, true, false);
        BehavioralScalarType U8 = new("byte", 8, false, false);

        return opcode switch
        {
            BehavioralEffectComputeOpcode.AddI32Unchecked => false,
            BehavioralEffectComputeOpcode.SubtractI32Unchecked => false,
            BehavioralEffectComputeOpcode.MultiplyI32Unchecked => false,
            BehavioralEffectComputeOpcode.DivideI32 => false,
            BehavioralEffectComputeOpcode.ZeroExtendU8ToI32 => false,
            BehavioralEffectComputeOpcode.AddU8PromoteToI32 => operands.Count == 2 &&
                values[operands[0]].Type == Byte && values[operands[1]].Type == Byte && result == Int32,
            BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked => operands.Count == 1 &&
                values[operands[0]].Type == Int && result == U16,
            BehavioralEffectComputeOpcode.IncrementU16Unchecked => operands.Count == 1 &&
                values[operands[0]].Type == U16 && result == U16,
            BehavioralEffectComputeOpcode.IncrementU16FaultOnZero => operands.Count == 1 &&
                values[operands[0]].Type == U16 && result == U16,
            BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked => operands.Count == 1 &&
                values[operands[0]].Type == U16 && result == U8,
        BehavioralEffectComputeOpcode.BooleanNot => operands.Count == 1 &&
            values[operands[0]].Type.IsBoolean && result.IsBoolean &&
            values[operands[0]].Type.Width == 1 && result.Width == 1 &&
            !values[operands[0]].Type.IsSigned && !result.IsSigned,
            _ => false
        };
    }

    private static bool Compute(BehavioralEffectComputeOpcode opcode,
        IReadOnlyList<string> operandIds, IReadOnlyDictionary<string, object> values, string resultValueId,
        out object? result, out BehavioralEffectFault? fault)
    {
        result = null;
        fault = null;
        switch (opcode)
        {
            case BehavioralEffectComputeOpcode.AddI32Unchecked when operandIds.Count == 2 &&
                values.TryGetValue(operandIds[0], out object? integerLeft) && integerLeft is int leftInt &&
                values.TryGetValue(operandIds[1], out object? integerRight) && integerRight is int rightInt:
                result = unchecked(leftInt + rightInt);
                return true;
            case BehavioralEffectComputeOpcode.SubtractI32Unchecked when operandIds.Count == 2 &&
                values.TryGetValue(operandIds[0], out object? subtractLeft) && subtractLeft is int leftSubtract &&
                values.TryGetValue(operandIds[1], out object? subtractRight) && subtractRight is int rightSubtract:
                result = unchecked(leftSubtract - rightSubtract);
                return true;
            case BehavioralEffectComputeOpcode.MultiplyI32Unchecked when operandIds.Count == 2 &&
                values.TryGetValue(operandIds[0], out object? multiplyLeft) && multiplyLeft is int leftMultiply &&
                values.TryGetValue(operandIds[1], out object? multiplyRight) && multiplyRight is int rightMultiply:
                result = unchecked(leftMultiply * rightMultiply);
                return true;
            case BehavioralEffectComputeOpcode.DivideI32 when operandIds.Count == 2 &&
                values.TryGetValue(operandIds[0], out object? divideLeft) && divideLeft is int leftDivide &&
                values.TryGetValue(operandIds[1], out object? divideRight) && divideRight is int rightDivide:
                if (rightDivide == 0)
                {
                    fault = BehavioralEffectFault.ForCompute("System.DivideByZeroException", resultValueId);
                    return false;
                }
                if (leftDivide == int.MinValue && rightDivide == -1)
                {
                    fault = BehavioralEffectFault.ForCompute("System.OverflowException", resultValueId);
                    return false;
                }
                result = leftDivide / rightDivide;
                return true;
            case BehavioralEffectComputeOpcode.ZeroExtendU8ToI32 when operandIds.Count == 1 &&
                values.TryGetValue(operandIds[0], out object? narrowByte) && narrowByte is byte byteValue:
                result = (int)byteValue;
                return true;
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
            case BehavioralEffectComputeOpcode.IncrementU16FaultOnZero when operandIds.Count == 1 &&
                values.TryGetValue(operandIds[0], out object? faultingWord) && faultingWord is ushort faultingWordValue:
                if (faultingWordValue == 0)
                {
                    fault = BehavioralEffectFault.ForCompute("System.InvalidOperationException", resultValueId);
                    return false;
                }
                result = unchecked((ushort)(faultingWordValue + 1));
                return true;
            case BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked when operandIds.Count == 1 &&
                values.TryGetValue(operandIds[0], out object? narrow) && narrow is ushort wordToNarrow:
                result = unchecked((byte)wordToNarrow);
                return true;
        case BehavioralEffectComputeOpcode.BooleanNot when operandIds.Count == 1 &&
            values.TryGetValue(operandIds[0], out object? boolean) && boolean is bool booleanValue:
            result = !booleanValue;
            return true;
            default:
                return false;
        }
    }

    private static bool TrySlice(int offset, int width, out int mask)
    {
        mask = 0;
        if (width is < 1 or > 8 || offset < 0 || offset > 8 || width > 8 - offset) return false;
        mask = ((1 << width) - 1) << offset;
        return true;
    }

    internal static bool TryNextVersion(int inputVersion, out int outputVersion)
    {
        outputVersion = 0;
        if (inputVersion < 0 || inputVersion == int.MaxValue) return false;
        outputVersion = inputVersion + 1;
        return true;
    }

    private static object ExtractBits(byte source, int offset, int width)
    {
        int value = (source >> offset) & ((1 << width) - 1);
        return width == 1 ? value != 0 : (byte)value;
    }

    private static bool TryReplaceBits(byte source, int offset, int width, object value, out byte result)
    {
        result = source;
        if (!TrySlice(offset, width, out int mask)) return false;
        int field;
        if (width == 1 && value is bool bit) field = bit ? 1 : 0;
        else if (width > 1 && value is byte bits && bits < (1 << width)) field = bits;
        else return false;
        result = (byte)((source & ~mask) | ((field << offset) & mask));
        return true;
    }

    private static BehavioralScalarType ByteType { get; } = new("byte", 8, false, false);
    private static BehavioralScalarType Int32Type { get; } = new("int", 32, true, false);

    private static Dictionary<string, int> InitialVersions(IEnumerable<BehavioralEffectStateTarget> targets) =>
        targets.Select(VersionKey).Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, _ => 0, StringComparer.Ordinal);

    private static Dictionary<string, int> InitialMemoryVersions(IEnumerable<BehavioralEffectMemoryTarget> targets) =>
        targets.Select(MemoryVersionKey).Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, _ => 0, StringComparer.Ordinal);

    private static string MemoryVersionKey(BehavioralEffectMemoryTarget target) =>
        target.StorageRegionId is { } regionId ? $"memory-region:{regionId}" : $"memory-target:{target.Id}";

    private static string VersionKey(BehavioralEffectStateTarget target) =>
        target.StorageRegionId is { } regionId ? $"region:{regionId}" : $"target:{target.Id}";

    private static bool RangesOverlap(int leftOffset, int leftWidth, int rightOffset, int rightWidth) =>
        leftOffset < rightOffset + rightWidth && rightOffset < leftOffset + leftWidth;

    private static bool TryWriteRegionValue(BehavioralEffectStateTarget target, object value,
        Dictionary<string, ulong> regions, out string? refusal)
    {
        refusal = null;
        if (!TryEncode(target.Type, value, out ulong encoded))
        {
            refusal = $"State value for '{target.Id}' cannot be encoded in its typed backing projection.";
            return false;
        }
        int offset = target.StorageRegionId is null ? 0 : target.RegionBitOffset;
        int width = target.Type.Width;
        ulong mask = width == 64 ? ulong.MaxValue : (1UL << width) - 1;
        ulong shiftedMask = mask << offset;
        ulong prior = regions.TryGetValue(VersionKey(target), out ulong stored) ? stored : 0;
        regions[VersionKey(target)] = (prior & ~shiftedMask) | ((encoded & mask) << offset);
        return true;
    }

    private static void RefreshRegionViews(IReadOnlyDictionary<string, BehavioralEffectStateTarget> targets,
        IReadOnlyDictionary<string, ulong> regions, Dictionary<string, object> state,
        string? onlyRegion = null)
    {
        foreach (BehavioralEffectStateTarget target in targets.Values)
        {
            string key = VersionKey(target);
            if ((onlyRegion is not null && key != onlyRegion) || !regions.TryGetValue(key, out ulong bits))
                continue;
            int offset = target.StorageRegionId is null ? 0 : target.RegionBitOffset;
            int width = target.Type.Width;
            ulong mask = width == 64 ? ulong.MaxValue : (1UL << width) - 1;
            state[target.Id] = Decode(target.Type, (bits >> offset) & mask);
        }
    }

    private static bool TryEncode(BehavioralScalarType type, object value, out ulong encoded)
    {
        encoded = 0;
        if (!RuntimeTypeMatches(type, value)) return false;
        encoded = value switch
        {
            bool bit => bit ? 1UL : 0UL,
            byte number => number,
            sbyte number => unchecked((byte)number),
            ushort number => number,
            short number => unchecked((ushort)number),
            uint number => number,
            int number => unchecked((uint)number),
            ulong number => number,
            long number => unchecked((ulong)number),
            _ => 0
        };
        return true;
    }

    private static object Decode(BehavioralScalarType type, ulong bits) => type.ClrType switch
    {
        "bool" or "System.Boolean" => bits != 0,
        "byte" or "System.Byte" => (byte)bits,
        "sbyte" or "System.SByte" => unchecked((sbyte)bits),
        "ushort" or "System.UInt16" => (ushort)bits,
        "short" or "System.Int16" => unchecked((short)bits),
        "uint" or "System.UInt32" => (uint)bits,
        "int" or "System.Int32" => unchecked((int)bits),
        "ulong" or "System.UInt64" => bits,
        "long" or "System.Int64" => unchecked((long)bits),
        _ => throw new InvalidOperationException("Unsupported scalar type reached backing region decode.")
    };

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
