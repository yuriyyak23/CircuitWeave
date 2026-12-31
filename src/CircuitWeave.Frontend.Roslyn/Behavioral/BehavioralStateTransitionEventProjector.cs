using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal abstract record BehavioralStateTransitionEvent;
internal sealed record BehavioralStateReadEvent(string State, int Version, string Value,
    BehavioralScalarType Type) : BehavioralStateTransitionEvent;
internal sealed record BehavioralComputeEvent(string Result, BehavioralOpcode Opcode,
    IReadOnlyList<string> Operands, BehavioralScalarType Type) : BehavioralStateTransitionEvent
{
    public System.Collections.Immutable.ImmutableArray<System.Numerics.BigInteger> RomWords { get; init; }
}
internal sealed record BehavioralControlFlowEvent(BehavioralTerminatorKind Kind, string? Condition,
    string? TrueTarget, string? FalseTarget,
    BehavioralPathPredicate? TruePath = null, BehavioralPathPredicate? FalsePath = null) : BehavioralStateTransitionEvent;
internal sealed record BehavioralPathPredicate(string ConditionValue, bool ExpectedValue, string TargetBlock);
internal sealed record BehavioralStateWriteEvent(string State, int InputVersion, int OutputVersion,
    string Value, BehavioralScalarType Type) : BehavioralStateTransitionEvent;
internal sealed record BehavioralMemoryOperationEvent(BehavioralMemoryOperation Operation) : BehavioralStateTransitionEvent;
internal sealed record BehavioralStateTransitionBlockEvents(string BlockId,
    ImmutableArray<BehavioralStateTransitionEvent> Events);

internal sealed record BehavioralStateTransitionProjectionResult(
    ImmutableArray<BehavioralStateTransitionBlockEvents> Blocks, string? Refusal)
{
    public bool Accepted => Refusal is null;

    public IEnumerable<BehavioralMemoryOperation> MemoryEffects(string blockId) =>
        Blocks.Single(block => block.BlockId == blockId).Events
            .OfType<BehavioralMemoryOperationEvent>().Select(item => item.Operation);

    public static BehavioralStateTransitionProjectionResult Refuse(string reason) => new([], reason);
}

/// <summary>
/// Projects an already validated, explicitly typed state and bounded memory boundary into
/// ordered per-block events. It does not infer helper calls, fault edges, clocks, or timing.
/// </summary>
internal static class BehavioralStateTransitionEventProjector
{
    public static BehavioralStateTransitionProjectionResult Project(BehavioralFunctionBoundary function) =>
        ProjectCore(function, false);

    internal static BehavioralStateTransitionProjectionResult ProjectCore(BehavioralFunctionBoundary function, bool immediate, bool sta = false, bool cma = false)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) ||
            !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Body is null || function.Body.EffectStatus != BehavioralFunctionEffectStatus.ExplicitStateTransition ||
            function.Body.Blocks is null || function.Body.Blocks.Count == 0 || function.StateCommits is null ||
            function.StateTargets is null ||
            function.Parameters is null || function.Results is null ||
            function.Selectors is null ||
            function.MemoryTargets is null || function.MemoryAliasProofs is null || function.MemoryOperations is null || function.MemoryPhis is null || function.MemoryPhis.Count > 512 ||
            string.IsNullOrWhiteSpace(function.Body.EntryBlock) ||
            function.Parameters.Any(parameter => parameter is null || parameter.Type is null))
            return BehavioralStateTransitionProjectionResult.Refuse("An explicit typed state or memory transition boundary is required.");

        if (function.StateCommits.Count == 0 && function.MemoryTargets.Count == 0)
            return BehavioralStateTransitionProjectionResult.Refuse("A state or memory transition is required.");
        // An independent snapshot is sound only for distinct backing regions.
        // Require one explicit disjointness proof per unordered pair.
        int count = function.MemoryTargets.Count;
        if (count > 16 || function.MemoryAliasProofs.Count != count * (count - 1) / 2 ||
            function.MemoryOperations.Count > 512 || function.MemoryOperations.Any(operation =>
                operation is null || string.IsNullOrWhiteSpace(operation.BlockId) ||
                string.IsNullOrWhiteSpace(operation.TargetId) || string.IsNullOrWhiteSpace(operation.IndexValueId)))
            return BehavioralStateTransitionProjectionResult.Refuse("Invalid memory domain or effect count.");
        // Only explicit local CPU evaluations can opt into a full 16-bit image.
        if (immediate || sta)
        {
            if (immediate == sta || function.MemoryTargets is not [{ ElementCount: 65536, ElementOffset: 0,
                    CurrentVersion: 0, ElementType: { Width: 8, IsSigned: false }, InitialElements.Length: 65536 }] ||
                function.Body.Blocks.Count != 1 || function.MemoryOperations.Count != (sta ? 3 : 2) ||
                function.MemoryOperations[0] is not BehavioralMemoryReadOperation { GuardValueId: null, InputVersion: 0 } low ||
                function.MemoryOperations[1] is not BehavioralMemoryReadOperation { GuardValueId: null, InputVersion: 0 } high ||
                low.Order >= high.Order || function.StateTargets.Count != (sta ? 2 : 0) ||
                function.StateCommits.Count != (sta ? 1 : 0) ||
                sta && (function.MemoryOperations[2] is not BehavioralMemoryWriteOperation
                    { GuardValueId: null, InputVersion: 0, OutputVersion: 1 } store || store.Order <= high.Order))
                return BehavioralStateTransitionProjectionResult.Refuse("Expected the ordered immediate pair and exact CPU state effects.");
        }
        if (cma && (immediate || sta || function.MemoryTargets is not [{ ElementCount: 65536, ElementOffset: 0,
                CurrentVersion: 0, ElementType: { Width: 8, IsSigned: false }, InitialElements.Length: 65536 }] ||
                function.Body.Blocks.Count != 1 || function.MemoryOperations is not [BehavioralMemoryReadOperation
                    { GuardValueId: null, HoldValueId: null, InputVersion: 0 }] ||
                function.StateTargets.Count != 2 || function.StateCommits.Count != 2))
            return BehavioralStateTransitionProjectionResult.Refuse("Expected the bounded CMA state and fetch effects.");
        int maximumElements = immediate || sta || cma ? 65536 : 4096;
        HashSet<string> regions = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, BehavioralMemoryRegionTarget> memoryTargets = new Dictionary<string, BehavioralMemoryRegionTarget>(StringComparer.Ordinal);
        foreach (BehavioralMemoryRegionTarget? target in function.MemoryTargets)
            if (target is null || string.IsNullOrWhiteSpace(target.Id) ||
                string.IsNullOrWhiteSpace(target.BackingRegionId) || target.ElementType is null ||
                !BehavioralScalarTypeRules.IsCanonical(target.ElementType) || target.ElementCount < 1 || target.ElementCount > maximumElements ||
                target.ElementOffset < 0 || target.CurrentVersion < 0 || target.CurrentVersion == int.MaxValue ||
                target.ReadDuringWrite is not (CircuitWeave.Contracts.HwReadDuringWrite.OldData or
                    CircuitWeave.Contracts.HwReadDuringWrite.NewData) ||
                target.InitialElements.IsDefaultOrEmpty || target.InitialElements.Length > maximumElements || target.ElementOffset > int.MaxValue - target.ElementCount ||
                target.InitialElements.Length < target.ElementOffset + target.ElementCount ||
                target.InitialElements.Any(bits => !FitsWidth(bits, target.ElementType.Width)) ||
                !regions.Add(target.BackingRegionId) || !memoryTargets.TryAdd(target.Id, target))
                return BehavioralStateTransitionProjectionResult.Refuse("Memory target identity, backing region, extent, initial image, or version is invalid.");
        HashSet<(string, string)> pairs = new HashSet<(string, string)>();
        foreach (BehavioralMemoryAliasProof proof in function.MemoryAliasProofs)
        {
            if (proof is not { Disposition: BehavioralMemoryAliasDisposition.ProvenDisjoint } ||
                string.IsNullOrWhiteSpace(proof.LeftTargetId) || string.IsNullOrWhiteSpace(proof.RightTargetId) ||
                !memoryTargets.ContainsKey(proof.LeftTargetId) || !memoryTargets.ContainsKey(proof.RightTargetId) ||
                proof.LeftTargetId == proof.RightTargetId)
                return BehavioralStateTransitionProjectionResult.Refuse("Memory domains lack disjointness evidence.");
            (string, string) pair = string.CompareOrdinal(proof.LeftTargetId, proof.RightTargetId) < 0
                ? (proof.LeftTargetId, proof.RightTargetId) : (proof.RightTargetId, proof.LeftTargetId);
            if (!pairs.Add(pair))
                return BehavioralStateTransitionProjectionResult.Refuse("Duplicate memory alias proof.");
        }
        Dictionary<string, BehavioralFunctionBodyBlock> blocks = new(StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock? block in function.Body.Blocks)
            if (block is null || string.IsNullOrWhiteSpace(block.Id) || block.Instructions is null ||
                block.ReturnValues is null || !blocks.TryAdd(block.Id, block))
                return BehavioralStateTransitionProjectionResult.Refuse("CFG block identity is missing or duplicated.");
        if (!blocks.ContainsKey(function.Body.EntryBlock))
            return BehavioralStateTransitionProjectionResult.Refuse("CFG entry block is undefined.");

        Dictionary<string, BehavioralReadState> stateReads = new Dictionary<string, BehavioralReadState>(StringComparer.Ordinal);
        List<BehavioralStateEffects> stateWrites = new List<BehavioralStateEffects>(function.StateCommits.Count);
        HashSet<string> writeTargets = new(StringComparer.Ordinal);
        Dictionary<string, BehavioralStateTarget> typedTargets = new(StringComparer.Ordinal);
        foreach (BehavioralStateTarget? target in function.StateTargets)
            if (target is null || string.IsNullOrWhiteSpace(target.Id) || target.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(target.Type) || target.CurrentVersion < 0 ||
                !typedTargets.TryAdd(target.Id, target))
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "State target registry identity, type, or version is invalid or duplicated.");
        foreach (BehavioralStateEffects? effects in function.StateCommits)
        {
            if (effects is null || effects.Reads is null || effects.Write is null || effects.Write.Type is null ||
                string.IsNullOrWhiteSpace(effects.Write.State) || !writeTargets.Add(effects.Write.State) ||
                effects.Target is not { } target || target.Id != effects.Write.State || target.Type != effects.Write.Type ||
                target.CurrentVersion < 0 || target.CurrentVersion == int.MaxValue ||
                !typedTargets.TryGetValue(target.Id, out BehavioralStateTarget? registeredWriteTarget) ||
                registeredWriteTarget != target ||
                effects.Write.Version != target.CurrentVersion + 1 || effects.Write.Incoming is null ||
                effects.Write.Incoming.Count != blocks.Values.Count(block =>
                    block.TerminatorKind == BehavioralTerminatorKind.Return))
                return BehavioralStateTransitionProjectionResult.Refuse("State target, version, or return-write signature is invalid.");
            foreach (BehavioralReadState? read in effects.Reads)
                if (read is null || read.Version < 0 || read.Type is null || string.IsNullOrWhiteSpace(read.State) ||
                    string.IsNullOrWhiteSpace(read.Value) ||
                    stateReads.TryGetValue(read.Value, out BehavioralReadState? priorRead) && priorRead != read)
                    return BehavioralStateTransitionProjectionResult.Refuse("State read identity or SSA value is missing or duplicated.");
                else stateReads.TryAdd(read.Value, read);

            stateWrites.Add(effects);
        }

        Dictionary<string, BehavioralInstruction> definitions = new(StringComparer.Ordinal);
        Dictionary<string, BehavioralScalarType> valueTypes = new(StringComparer.Ordinal);
        HashSet<int> argumentOrdinals = [];
        foreach (BehavioralFunctionBodyBlock block in blocks.Values)
            foreach (BehavioralInstruction? instruction in block.Instructions)
            {
                if (instruction is null || string.IsNullOrWhiteSpace(instruction.Result) || instruction.Type is null ||
                    instruction.Operands is null || !definitions.TryAdd(instruction.Result, instruction) ||
                    !valueTypes.TryAdd(instruction.Result, instruction.Type))
                    return BehavioralStateTransitionProjectionResult.Refuse("Instruction identity is missing or duplicated.");
                if (instruction.Opcode == BehavioralOpcode.Argument &&
                    (block.Id != function.Body.EntryBlock || instruction.Operands.Count != 0 ||
                     instruction.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)function.Parameters.Count ||
                     !argumentOrdinals.Add(ordinal) || instruction.Type != function.Parameters[ordinal].Type))
                    return BehavioralStateTransitionProjectionResult.Refuse("CFG arguments must be unique, typed entry formals.");
            }
        if (!argumentOrdinals.SetEquals(Enumerable.Range(0, function.Parameters.Count)))
            return BehavioralStateTransitionProjectionResult.Refuse("CFG formal argument ordinals are incomplete.");
        if (function.Body.BlockArguments is null)
            return BehavioralStateTransitionProjectionResult.Refuse("CFG block-argument collection is missing.");
        foreach (BehavioralBlockArgument? argument in function.Body.BlockArguments)
            if (argument is null || string.IsNullOrWhiteSpace(argument.Id) || argument.Type is null ||
                argument.IncomingByPredecessor is null || string.IsNullOrWhiteSpace(argument.BlockId) ||
                !blocks.ContainsKey(argument.BlockId) || !valueTypes.TryAdd(argument.Id, argument.Type))
                return BehavioralStateTransitionProjectionResult.Refuse("CFG block argument identity is missing or duplicated.");

        foreach (BehavioralMemoryReadOperation read in function.MemoryOperations.OfType<BehavioralMemoryReadOperation>())
        {
            BehavioralMemoryRegionTarget? target = string.IsNullOrWhiteSpace(read.TargetId) ? null : memoryTargets.GetValueOrDefault(read.TargetId);
            if (target is null || string.IsNullOrWhiteSpace(read.ResultValueId) ||
                !valueTypes.TryAdd(read.ResultValueId, target.ElementType))
                return BehavioralStateTransitionProjectionResult.Refuse("Memory read result SSA identity is missing or duplicated.");
        }

        foreach (BehavioralFunctionBodyBlock block in blocks.Values)
            if (block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                (block.Condition is null || !valueTypes.TryGetValue(block.Condition, out BehavioralScalarType? conditionType) ||
                 !BehavioralScalarTypeRules.IsCanonical(conditionType) || !conditionType.IsBoolean))
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "A conditional CFG edge must use a defined typed Boolean SSA value.");

        foreach ((string valueId, BehavioralReadState read) in stateReads)
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? instruction) ||
                instruction.Opcode != BehavioralOpcode.Argument || instruction.Type != read.Type ||
                instruction.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)function.Parameters.Count ||
                function.Parameters[ordinal].Type != read.Type ||
                !typedTargets.TryGetValue(read.State, out BehavioralStateTarget? target) ||
                read.Type != target.Type || read.Version != target.CurrentVersion)
                return BehavioralStateTransitionProjectionResult.Refuse("State read does not bind to a typed SSA formal.");

        BehavioralFunctionBodyBlock[] returnBlocks = blocks.Values.Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return)
            .ToArray();
        Dictionary<int, BehavioralFunctionResult> resultsByOrdinal = new();
        HashSet<string> resultNames = new(StringComparer.Ordinal);
        int expectedResultOrdinal = 0;
        foreach (BehavioralFunctionResult? result in function.Results)
            if (result is null || result.Ordinal != expectedResultOrdinal++ ||
                string.IsNullOrWhiteSpace(result.Name) || !resultNames.Add(result.Name) || result.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(result.Type) ||
                !resultsByOrdinal.TryAdd(result.Ordinal, result))
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "Function result names must be nonempty and unique; ordinals and types must be canonical.");
        if (resultsByOrdinal.Count == 0 ||
            !resultsByOrdinal.Keys.ToHashSet().SetEquals(Enumerable.Range(0, resultsByOrdinal.Count)))
            return BehavioralStateTransitionProjectionResult.Refuse("Function result ordinals must be contiguous and ordered.");
        if (returnBlocks.Length == 0 || blocks.Values.Any(block => block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => block.TrueTarget is null || !blocks.ContainsKey(block.TrueTarget) ||
                    block.FalseTarget is not null || block.Condition is not null,
                BehavioralTerminatorKind.ConditionalBranch => string.IsNullOrWhiteSpace(block.Condition) ||
                    block.TrueTarget is null || block.FalseTarget is null || block.TrueTarget == block.FalseTarget ||
                    !blocks.ContainsKey(block.TrueTarget) || !blocks.ContainsKey(block.FalseTarget),
                BehavioralTerminatorKind.Return => block.Condition is not null || block.TrueTarget is not null ||
                    block.FalseTarget is not null || block.ReturnValues is null,
                _ => true
            }))
            return BehavioralStateTransitionProjectionResult.Refuse("CFG terminator or successor identity is invalid.");
        if (!HasExactResultSelectors(function.Selectors, resultsByOrdinal, returnBlocks, blocks.Count == 1))
            return BehavioralStateTransitionProjectionResult.Refuse(
                "Function result selectors must bind every typed result to its exact return site.");
        if (!TryValidateCfgTopology(function.Body.EntryBlock, blocks, out string? topologyRefusal,
                out string[] topologicalOrder))
            return BehavioralStateTransitionProjectionResult.Refuse(topologyRefusal!);
        if (!TryValidateSsaEdges(function, blocks, valueTypes, resultsByOrdinal,
                topologicalOrder, out string? ssaRefusal))
            return BehavioralStateTransitionProjectionResult.Refuse(ssaRefusal!);

        // A state boundary can be supplied independently of the scalar/CFG builders.
        // Recheck each typed operation here so malformed or replay-mutated BIR cannot
        // cross the state projection boundary with an invalid opcode signature.
        foreach (BehavioralInstruction instruction in definitions.Values)
        {
            if (instruction.Origin is null || instruction.Origin.Path is null ||
                instruction.Origin.Start < 0 || instruction.Origin.Length < 0 ||
                instruction.Origin.Start > int.MaxValue - instruction.Origin.Length)
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "State transition instruction source origin is missing or malformed.");

            if (instruction.Operands.Any(operand => !valueTypes.ContainsKey(operand)) ||
                !BehavioralScalarOperationRules.IsExecutableInstruction(instruction,
                    instruction.Operands.Select(operand => valueTypes[operand]).ToArray()))
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "State transition instruction has an invalid typed operation signature.");

            if (instruction.Opcode == BehavioralOpcode.Constant)
            {
                if (instruction.ConstantBits is not { } bits || bits < System.Numerics.BigInteger.Zero ||
                    bits >= (System.Numerics.BigInteger.One << instruction.Type.Width) ||
                    instruction.ArgumentOrdinal is not null)
                    return BehavioralStateTransitionProjectionResult.Refuse(
                        "State transition constant bits or instruction metadata are invalid.");
            }
            else if (instruction.ConstantBits is not null)
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "Nonconstant state transition instruction carries constant bits.");

            if (instruction.Opcode != BehavioralOpcode.Argument && instruction.ArgumentOrdinal is not null)
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "Nonargument state transition instruction carries an argument ordinal.");

            if (instruction.Opcode == BehavioralOpcode.Convert)
            {
                if (instruction.ConversionKind is not { } conversion || instruction.Operands.Count != 1 ||
                    !BehavioralScalarOperationRules.IsConversionSignature(
                        valueTypes[instruction.Operands[0]], instruction.Type, conversion))
                    return BehavioralStateTransitionProjectionResult.Refuse(
                        "State transition conversion metadata does not match its typed operands.");
            }
            else if (instruction.ConversionKind is not null)
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "Nonconversion state transition instruction carries conversion metadata.");
        }

        foreach (BehavioralMemoryOperation? operation in function.MemoryOperations)
        {
            if (operation is null || string.IsNullOrWhiteSpace(operation.BlockId) || string.IsNullOrWhiteSpace(operation.TargetId) ||
                string.IsNullOrWhiteSpace(operation.IndexValueId) || !blocks.ContainsKey(operation.BlockId) || operation.Order < 0 ||
                !memoryTargets.TryGetValue(operation.TargetId, out BehavioralMemoryRegionTarget? target) ||
                !valueTypes.TryGetValue(operation.IndexValueId, out BehavioralScalarType? indexType) ||
                indexType.Width is < 1 or > 64 || operation is BehavioralMemoryWriteOperation write &&
                    (string.IsNullOrWhiteSpace(write.ValueId) || !valueTypes.TryGetValue(write.ValueId, out BehavioralScalarType? dataType) || dataType != target.ElementType ||
                     write.InputVersion == int.MaxValue || write.OutputVersion != write.InputVersion + 1) ||
                operation is not BehavioralMemoryReadOperation and not BehavioralMemoryWriteOperation ||
                operation is BehavioralMemoryReadOperation read &&
                    (!valueTypes.TryGetValue(read.ResultValueId, out BehavioralScalarType? resultType) || resultType != target.ElementType ||
                     read.GuardValueId is { } rg && (!valueTypes.TryGetValue(rg, out BehavioralScalarType? gt) || !gt.IsBoolean ||
                         read.HoldValueId is not { } hold || !valueTypes.TryGetValue(hold, out BehavioralScalarType? holdType) || holdType != target.ElementType) ||
                     read.GuardValueId is null && read.HoldValueId is not null) ||
                operation is BehavioralMemoryWriteOperation guardedWrite && guardedWrite.GuardValueId is { } wg &&
                    (!valueTypes.TryGetValue(wg, out BehavioralScalarType? wgt) || !wgt.IsBoolean))
                return BehavioralStateTransitionProjectionResult.Refuse("Memory operation has an invalid SSA operand, guard, version, or target.");
        }
        if ((function.MemoryOperations.Count != 0 || function.MemoryPhis.Count != 0) && !TryValidateMemorySsaFlow(function, blocks, memoryTargets,
                topologicalOrder, out string? memoryFlowRefusal))
            return BehavioralStateTransitionProjectionResult.Refuse(memoryFlowRefusal!);

        foreach (BehavioralStateEffects effects in stateWrites)
        {
            HashSet<string> selectedReturns = new(StringComparer.Ordinal);
            foreach (BehavioralFunctionResultSelector? selector in effects.Write.Incoming)
            {
                if (selector is null || string.IsNullOrWhiteSpace(selector.Value) || selector.ResultOrdinal < 0 ||
                    !resultsByOrdinal.TryGetValue(selector.ResultOrdinal, out BehavioralFunctionResult? selectedResult) ||
                    selectedResult.Type != effects.Write.Type ||
                    !valueTypes.TryGetValue(selector.Value, out BehavioralScalarType? selectedType) ||
                    selectedType != selectedResult.Type)
                    return BehavioralStateTransitionProjectionResult.Refuse("State write selector is malformed.");
                BehavioralFunctionBodyBlock? returnBlock = selector.BlockId is null && blocks.Count == 1
                    ? returnBlocks[0]
                    : selector.BlockId is not null && blocks.TryGetValue(selector.BlockId, out BehavioralFunctionBodyBlock? selected) &&
                      selected.TerminatorKind == BehavioralTerminatorKind.Return ? selected : null;
                if (returnBlock is null || selector.ResultOrdinal >= returnBlock.ReturnValues.Count ||
                    returnBlock.ReturnValues[selector.ResultOrdinal] != selector.Value ||
                    !selectedReturns.Add(returnBlock.Id))
                    return BehavioralStateTransitionProjectionResult.Refuse("State write selector is missing, duplicated, or not bound to a return site.");
            }
            if (selectedReturns.Count != returnBlocks.Length)
                return BehavioralStateTransitionProjectionResult.Refuse("State write does not cover every return path.");
        }

        bool explicitEffectOrder = stateReads.Values.Any(read => read.EffectOrder is not null) ||
            stateWrites.Any(effects => effects.Write.Incoming.Any(selector => selector.EffectOrder is not null)) ||
            definitions.Values.Any(instruction => instruction.EffectOrder is not null) || function.MemoryOperations.Count != 0;
        if (explicitEffectOrder)
        {
            if (stateReads.Values.Any(read => read.EffectOrder is not int order || order < 0) ||
                stateWrites.Any(effects => effects.Write.Incoming.Any(selector =>
                    selector.EffectOrder is not int order || order < 0)) ||
                definitions.Values.Any(instruction => instruction.Opcode is not
                    (BehavioralOpcode.Argument or BehavioralOpcode.Constant) &&
                    (instruction.EffectOrder is not int order || order < 0)) ||
                definitions.Values.Any(instruction => instruction.Opcode is
                    (BehavioralOpcode.Argument or BehavioralOpcode.Constant) && instruction.EffectOrder is not null))
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "Explicit effect order must cover every state read, compute, and state write exactly once.");

            Dictionary<string, HashSet<int>> ordersByBlock = blocks.Keys.ToDictionary(id => id,
                _ => new HashSet<int>(), StringComparer.Ordinal);
            Dictionary<string, string> stateReadBlocks = new(StringComparer.Ordinal);
            foreach (string value in stateReads.Keys)
            {
                string? matchingBlock = null;
                foreach (BehavioralFunctionBodyBlock block in blocks.Values)
                {
                    if (!block.Instructions.Any(instruction => instruction.Result == value))
                        continue;
                    if (matchingBlock is not null)
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "A state-read SSA value is defined in more than one CFG block.");
                    matchingBlock = block.Id;
                }
                if (matchingBlock is null)
                    return BehavioralStateTransitionProjectionResult.Refuse(
                        "A state-read SSA value has no defining CFG block.");
                stateReadBlocks.Add(value, matchingBlock);
            }
            foreach (BehavioralReadState read in stateReads.Values)
            {
                if (!ordersByBlock[stateReadBlocks[read.Value]].Add(read.EffectOrder!.Value))
                    return BehavioralStateTransitionProjectionResult.Refuse(
                        "Explicit event order is duplicated within a CFG block.");
            }
            foreach (BehavioralFunctionBodyBlock block in blocks.Values)
            {
                int previousOrder = -1;
                foreach (BehavioralInstruction instruction in block.Instructions.Where(instruction =>
                             instruction.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant)))
                {
                    int order = instruction.EffectOrder!.Value;
                    if (order <= previousOrder || !ordersByBlock[block.Id].Add(order))
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "Compute effect order must be unique and follow typed BIR instruction order.");
                    previousOrder = order;
                    foreach (string operand in instruction.Operands)
                        if (stateReads.TryGetValue(operand, out BehavioralReadState? read) &&
                            stateReadBlocks[read.Value] == block.Id &&
                            read.EffectOrder!.Value >= order)
                            return BehavioralStateTransitionProjectionResult.Refuse(
                                "A state read must precede every compute that consumes its SSA value.");
                }
                foreach (BehavioralMemoryOperation operation in function.MemoryOperations.Where(operation => operation.BlockId == block.Id))
                    if (!ordersByBlock[block.Id].Add(operation.Order))
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "Memory operation order duplicates another state or compute effect in its CFG block.");
            }
            foreach (BehavioralFunctionBodyBlock block in returnBlocks)
            {
                int lastEventOrder = ordersByBlock[block.Id].Count == 0 ? -1 : ordersByBlock[block.Id].Max();
                foreach (BehavioralStateEffects effects in stateWrites)
                {
                    BehavioralFunctionResultSelector? selector = FindReturnSelector(effects, block, blocks.Count == 1);
                    if (selector is null)
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "Explicit event order requires one state-write selector at each return site.");
                    int order = selector.EffectOrder!.Value;
                    if (order <= lastEventOrder || !ordersByBlock[block.Id].Add(order))
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "Return-site state writes must follow local reads/computes with unique effect order.");
                    lastEventOrder = order;
                }
            }
        }

        ImmutableArray<BehavioralStateTransitionBlockEvents>.Builder projected = ImmutableArray.CreateBuilder<BehavioralStateTransitionBlockEvents>(blocks.Count);
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        {
            ImmutableArray<BehavioralStateTransitionEvent>.Builder events = ImmutableArray.CreateBuilder<BehavioralStateTransitionEvent>();
            List<(int Order, BehavioralStateTransitionEvent Event)>? orderedEvents =
                explicitEffectOrder ? [] : null;
            List<(int Order, BehavioralStateWriteEvent Event)>? orderedWrites =
                explicitEffectOrder && block.TerminatorKind == BehavioralTerminatorKind.Return ? [] : null;
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (instruction.Opcode == BehavioralOpcode.Argument)
                {
                    if (stateReads.TryGetValue(instruction.Result, out BehavioralReadState? read))
                    {
                        BehavioralStateReadEvent readEvent = new BehavioralStateReadEvent(read.State, read.Version, read.Value, read.Type);
                        if (orderedEvents is null) events.Add(readEvent);
                        else orderedEvents.Add((read.EffectOrder!.Value, readEvent));
                    }
                    continue;
                }
                if (instruction.Opcode == BehavioralOpcode.Constant) continue;
                BehavioralComputeEvent computeEvent = new BehavioralComputeEvent(instruction.Result, instruction.Opcode,
                    Array.AsReadOnly(instruction.Operands.ToArray()), instruction.Type)
                    { RomWords = instruction.RomWords };
                if (orderedEvents is null) events.Add(computeEvent);
                else orderedEvents.Add((instruction.EffectOrder!.Value, computeEvent));
            }

            foreach (BehavioralMemoryOperation operation in function.MemoryOperations.Where(operation => operation.BlockId == block.Id))
            {
                BehavioralMemoryOperationEvent memoryEvent = new BehavioralMemoryOperationEvent(operation);
                if (orderedEvents is null) events.Add(memoryEvent);
                else orderedEvents.Add((operation.Order, memoryEvent));
            }

            if (orderedEvents is not null && block.TerminatorKind == BehavioralTerminatorKind.Return)
                foreach (BehavioralStateEffects effects in stateWrites)
                {
                    BehavioralFunctionResultSelector? selector = FindReturnSelector(effects, block, blocks.Count == 1);
                    if (selector is null)
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "Ordered state write has no unique selector for this return site.");
                    orderedWrites!.Add((selector.EffectOrder!.Value,
                        new BehavioralStateWriteEvent(effects.Write.State, effects.Target!.CurrentVersion,
                            effects.Write.Version, selector.Value, effects.Write.Type)));
                }
            if (orderedEvents is not null)
                foreach ((int _, BehavioralStateTransitionEvent orderedEvent) in orderedEvents.OrderBy(item => item.Order))
                    events.Add(orderedEvent);

            events.Add(new BehavioralControlFlowEvent(block.TerminatorKind, block.Condition,
                block.TrueTarget, block.FalseTarget,
                block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch
                    ? new BehavioralPathPredicate(block.Condition!, true, block.TrueTarget!) : null,
                block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch
                    ? new BehavioralPathPredicate(block.Condition!, false, block.FalseTarget!) : null));
            if (orderedWrites is not null)
                foreach ((int _, BehavioralStateWriteEvent writeEvent) in orderedWrites.OrderBy(item => item.Order))
                    events.Add(writeEvent);
            else if (block.TerminatorKind == BehavioralTerminatorKind.Return)
                foreach (BehavioralStateEffects effects in stateWrites)
                {
                    BehavioralFunctionResultSelector? selector = FindReturnSelector(effects, block, blocks.Count == 1);
                    if (selector is null)
                        return BehavioralStateTransitionProjectionResult.Refuse(
                            "State write has no unique selector for this return site.");
                    events.Add(new BehavioralStateWriteEvent(effects.Write.State,
                        effects.Target!.CurrentVersion, effects.Write.Version, selector.Value, effects.Write.Type));
                }
            projected.Add(new(block.Id, events.ToImmutable()));
        }

        return new(projected.ToImmutable(), null);
    }

    private static BehavioralFunctionResultSelector? FindReturnSelector(BehavioralStateEffects effects,
        BehavioralFunctionBodyBlock returnBlock, bool singleBlockBody)
    {
        if (effects.Write?.Incoming is null) return null;
        BehavioralFunctionResultSelector[] matches = effects.Write.Incoming.Where(selector => selector is not null &&
            (selector.BlockId == returnBlock.Id || selector.BlockId is null && singleBlockBody)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool HasExactResultSelectors(IReadOnlyList<BehavioralFunctionResultSelector> selectors,
        IReadOnlyDictionary<int, BehavioralFunctionResult> resultsByOrdinal,
        IReadOnlyList<BehavioralFunctionBodyBlock> returnBlocks, bool singleBlockBody)
    {
        if (selectors is null || selectors.Count != resultsByOrdinal.Count * returnBlocks.Count)
            return false;

        HashSet<(string? BlockId, int ResultOrdinal)> seen = [];
        foreach (BehavioralFunctionResultSelector? selector in selectors)
        {
            if (selector is null || string.IsNullOrWhiteSpace(selector.Value) ||
                !resultsByOrdinal.TryGetValue(selector.ResultOrdinal, out BehavioralFunctionResult? result))
                return false;

            BehavioralFunctionBodyBlock? returnBlock = selector.BlockId is null && singleBlockBody
                ? returnBlocks.Count == 1 ? returnBlocks[0] : null
                : selector.BlockId is not null
                    ? returnBlocks.FirstOrDefault(block => block.Id == selector.BlockId)
                    : null;
            if (returnBlock is null || selector.ResultOrdinal >= returnBlock.ReturnValues.Count ||
                returnBlock.ReturnValues[selector.ResultOrdinal] != selector.Value ||
                !seen.Add((returnBlock.Id, selector.ResultOrdinal)) || result.Type is null)
                return false;
        }

        return seen.Count == resultsByOrdinal.Count * returnBlocks.Count;
    }

    private static bool TryValidateMemorySsaFlow(BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralFunctionBodyBlock> blocks,
        IReadOnlyDictionary<string, BehavioralMemoryRegionTarget> targets,
        IReadOnlyList<string> topologicalOrder, out string? refusal)
    {
        refusal = null;
        Dictionary<string, HashSet<int>> definedVersions = targets.Values.ToDictionary(target => target.Id,
            target => new HashSet<int>([target.CurrentVersion]), StringComparer.Ordinal);
        foreach (BehavioralMemoryWriteOperation write in function.MemoryOperations.OfType<BehavioralMemoryWriteOperation>())
            if (!definedVersions[write.TargetId].Add(write.OutputVersion))
            {
                refusal = "Memory SSA write output versions must identify one unique write per logical target.";
                return false;
            }
        Dictionary<string, HashSet<string>> predecessors = blocks.Keys.ToDictionary(id => id,
            _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in blocks.Values)
        {
            IEnumerable<string> successors = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => [block.TrueTarget!],
                BehavioralTerminatorKind.ConditionalBranch => [block.TrueTarget!, block.FalseTarget!],
                _ => []
            };
            foreach (string successor in successors) predecessors[successor].Add(block.Id);
        }

        Dictionary<(string Block, string Target), BehavioralMemoryPhi> merges = new Dictionary<(string Block, string Target), BehavioralMemoryPhi>();
        foreach (BehavioralMemoryPhi? phi in function.MemoryPhis)
        {
            if (phi is null || string.IsNullOrWhiteSpace(phi.BlockId) || string.IsNullOrWhiteSpace(phi.TargetId) ||
                !predecessors.TryGetValue(phi.BlockId, out HashSet<string>? edges) || edges.Count < 2 ||
                !targets.TryGetValue(phi.TargetId, out BehavioralMemoryRegionTarget? target) || phi.OutputVersion <= target.CurrentVersion ||
                phi.IncomingByPredecessor is null || !edges.SetEquals(phi.IncomingByPredecessor.Keys) ||
                !merges.TryAdd((phi.BlockId, phi.TargetId), phi) ||
                !definedVersions[phi.TargetId].Add(phi.OutputVersion))
            {
                refusal = "Memory phi requires one fresh definition and the exact incoming CFG edges.";
                return false;
            }
        }
        Dictionary<string, Dictionary<string, int>> outgoing = new(StringComparer.Ordinal);
        foreach (string blockId in topologicalOrder)
        {
            Dictionary<string, int> incoming = new(StringComparer.Ordinal);
            if (blockId == function.Body.EntryBlock)
            {
                foreach (BehavioralMemoryRegionTarget target in targets.Values)
                    incoming.Add(target.Id, target.CurrentVersion);
            }
            else
            {
                string[] pred = predecessors[blockId].ToArray();
                if (pred.Length == 0 || pred.Any(id => !outgoing.ContainsKey(id)))
                {
                    refusal = "Memory SSA block has an unavailable predecessor version.";
                    return false;
                }
                foreach (BehavioralMemoryRegionTarget target in targets.Values)
                {
                    int[] versions = pred.Select(id => outgoing[id][target.Id]).Distinct().ToArray();
                    if (merges.TryGetValue((blockId, target.Id), out BehavioralMemoryPhi? phi))
                    {
                        if (versions.Length < 2 || pred.Any(id => phi.IncomingByPredecessor[id] != outgoing[id][target.Id]))
                        {
                            refusal = "Memory phi inputs must equal the actual outgoing versions on their edges.";
                            return false;
                        }
                        incoming.Add(target.Id, phi.OutputVersion);
                        continue;
                    }
                    if (versions.Length != 1)
                    {
                        refusal = "Different reaching memory versions require a memory phi.";
                        return false;
                    }
                    incoming.Add(target.Id, versions[0]);
                }
            }

            foreach (BehavioralMemoryOperation operation in function.MemoryOperations
                         .Where(operation => operation.BlockId == blockId).OrderBy(operation => operation.Order))
            {
                if (operation.InputVersion != incoming[operation.TargetId])
                {
                    refusal = "Memory operation input version does not match its CFG predecessor version.";
                    return false;
                }
                if (operation is BehavioralMemoryWriteOperation write)
                    incoming[operation.TargetId] = write.OutputVersion;
            }
            outgoing.Add(blockId, incoming);
        }
        return true;
    }
    private static bool TryValidateCfgTopology(string entryBlock,
        IReadOnlyDictionary<string, BehavioralFunctionBodyBlock> blocks, out string? refusal,
        out string[] topologicalOrder)
    {
        refusal = null;
        topologicalOrder = [];
        IEnumerable<string> Successors(BehavioralFunctionBodyBlock block) => block.TerminatorKind switch
        {
            BehavioralTerminatorKind.Branch => [block.TrueTarget!],
            BehavioralTerminatorKind.ConditionalBranch => [block.TrueTarget!, block.FalseTarget!],
            _ => []
        };

        HashSet<string> reachable = new(StringComparer.Ordinal);
        Queue<string> pending = new();
        pending.Enqueue(entryBlock);
        while (pending.TryDequeue(out string? current))
            if (reachable.Add(current))
                foreach (string successor in Successors(blocks[current])) pending.Enqueue(successor);
        if (reachable.Count != blocks.Count)
        {
            refusal = "CFG contains blocks unreachable from its entry.";
            return false;
        }

        Dictionary<string, int> incoming = reachable.ToDictionary(block => block, _ => 0,
            StringComparer.Ordinal);
        foreach (string block in reachable)
            foreach (string successor in Successors(blocks[block])) incoming[successor]++;
        SortedSet<string> ready = new SortedSet<string>(incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key),
            StringComparer.Ordinal);
        List<string> ordered = new List<string>(blocks.Count);
        while (ready.Count > 0)
        {
            string current = ready.Min!;
            ready.Remove(current);
            ordered.Add(current);
            foreach (string successor in Successors(blocks[current]))
                if (--incoming[successor] == 0) ready.Add(successor);
        }
        if (ordered.Count != reachable.Count)
        {
            refusal = "CFG backedges require a separate bounded-loop contract.";
            return false;
        }
        topologicalOrder = ordered.ToArray();
        return true;
    }

    private static bool TryValidateSsaEdges(BehavioralFunctionBoundary function,
        IReadOnlyDictionary<string, BehavioralFunctionBodyBlock> blocks,
        IReadOnlyDictionary<string, BehavioralScalarType> valueTypes,
        IReadOnlyDictionary<int, BehavioralFunctionResult> resultsByOrdinal,
        IReadOnlyList<string> topologicalOrder, out string? refusal)
    {
        refusal = null;
        Dictionary<string, HashSet<string>> predecessors = blocks.Keys.ToDictionary(id => id,
            _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in blocks.Values)
        {
            IEnumerable<string> successors = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => [block.TrueTarget!],
                BehavioralTerminatorKind.ConditionalBranch => [block.TrueTarget!, block.FalseTarget!],
                _ => []
            };
            foreach (string successor in successors) predecessors[successor].Add(block.Id);
        }

        Dictionary<string, HashSet<string>> dominators = new(StringComparer.Ordinal);
        foreach (string blockId in topologicalOrder)
        {
            if (blockId == function.Body.EntryBlock)
            {
                dominators.Add(blockId, new HashSet<string>([blockId], StringComparer.Ordinal));
                continue;
            }
            using HashSet<string>.Enumerator pred = predecessors[blockId].GetEnumerator();
            if (!pred.MoveNext())
            {
                refusal = "Reachable non-entry CFG block has no predecessor.";
                return false;
            }
            HashSet<string> current = new(dominators[pred.Current], StringComparer.Ordinal);
            while (pred.MoveNext()) current.IntersectWith(dominators[pred.Current]);
            current.Add(blockId);
            dominators.Add(blockId, current);
        }

        Dictionary<string, (string BlockId, int Order)> sites = new Dictionary<string, (string BlockId, int Order)>(StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in blocks.Values)
            for (int index = 0; index < block.Instructions.Count; index++)
            {
                BehavioralInstruction instruction = block.Instructions[index];
                int order = function.MemoryOperations.Count == 0 ? index :
                    instruction.EffectOrder ?? (instruction.Opcode is BehavioralOpcode.Argument or BehavioralOpcode.Constant
                        ? -1 : index);
                sites.Add(instruction.Result, (block.Id, order));
            }
        foreach (BehavioralMemoryReadOperation read in function.MemoryOperations.OfType<BehavioralMemoryReadOperation>())
            if (!sites.TryAdd(read.ResultValueId, (read.BlockId, read.Order)))
            {
                refusal = "Memory read result SSA identity is duplicated.";
                return false;
            }

        foreach (BehavioralBlockArgument? argument in function.Body.BlockArguments)
        {
            if (argument is null || argument.BlockId == function.Body.EntryBlock ||
                !BehavioralScalarTypeRules.IsCanonical(argument.Type) ||
                predecessors[argument.BlockId].Count < 2 ||
                !argument.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal)
                    .SetEquals(predecessors[argument.BlockId]) || !sites.TryAdd(argument.Id, (argument.BlockId, -1)))
            {
                refusal = "CFG block argument must have a unique typed identity and exact multi-predecessor edge set.";
                return false;
            }
        }
        foreach (BehavioralBlockArgument argument in function.Body.BlockArguments)
        {
            foreach ((string predecessor, string incomingValue) in argument.IncomingByPredecessor)
                if (string.IsNullOrWhiteSpace(incomingValue) ||
                    !valueTypes.TryGetValue(incomingValue, out BehavioralScalarType? incomingType) ||
                    incomingType != argument.Type || !sites.TryGetValue(incomingValue, out (string BlockId, int Order) site) ||
                    !dominators[predecessor].Contains(site.BlockId))
                {
                    refusal = "Block argument input must be available with the exact type on its named predecessor edge.";
                    return false;
                }
        }

        bool AvailableAt(string value, string blockId, int order) =>
            sites.TryGetValue(value, out (string BlockId, int Order) site) && dominators[blockId].Contains(site.BlockId) &&
            (site.BlockId != blockId || site.Order < order);

        foreach (BehavioralMemoryOperation operation in function.MemoryOperations)
        {
            IEnumerable<string?> inputs = operation switch
            {
                BehavioralMemoryReadOperation read => [read.IndexValueId, read.GuardValueId, read.HoldValueId],
                BehavioralMemoryWriteOperation write => [write.IndexValueId, write.ValueId, write.GuardValueId],
                _ => []
            };
            if (inputs.Where(value => value is not null).Any(value =>
                    !AvailableAt(value!, operation.BlockId, operation.Order)))
            {
                refusal = "Memory operation operands must be defined and available before their ordered effect.";
                return false;
            }
        }

        foreach (string blockId in topologicalOrder)
        {
            BehavioralFunctionBodyBlock block = blocks[blockId];
            for (int index = 0; index < block.Instructions.Count; index++)
            {
                BehavioralInstruction instruction = block.Instructions[index];
                if (!BehavioralScalarTypeRules.IsCanonical(instruction.Type) ||
                    instruction.Operands.Any(operand => string.IsNullOrWhiteSpace(operand) ||
                        !AvailableAt(operand, blockId, sites[instruction.Result].Order)))
                {
                    refusal = "Instruction operands must be defined and available in SSA order.";
                    return false;
                }
            }
            if (block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                !AvailableAt(block.Condition!, blockId, int.MaxValue) ||
                block.TerminatorKind == BehavioralTerminatorKind.Return &&
                (block.ReturnValues.Count != resultsByOrdinal.Count ||
                 block.ReturnValues.Where((value, ordinal) => string.IsNullOrWhiteSpace(value) ||
                     !resultsByOrdinal.TryGetValue(ordinal, out BehavioralFunctionResult? result) ||
                     !valueTypes.TryGetValue(value, out BehavioralScalarType? type) || type != result.Type ||
                     !AvailableAt(value, blockId, int.MaxValue)).Any()))
            {
                refusal = "CFG terminator values must be available and match the ordered typed result signature.";
                return false;
            }
        }
        return true;
    }

    private static bool IsLowerHexSha256(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool FitsWidth(ulong value, int width) => width is >= 1 and <= 64 &&
        (width == 64 || value < (1UL << width));
}
