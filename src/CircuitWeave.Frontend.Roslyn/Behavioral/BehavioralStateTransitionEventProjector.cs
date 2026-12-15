using System.Collections.Immutable;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal abstract record BehavioralStateTransitionEvent;
internal sealed record BehavioralStateReadEvent(string State, int Version, string Value,
    BehavioralScalarType Type) : BehavioralStateTransitionEvent;
internal sealed record BehavioralComputeEvent(string Result, BehavioralOpcode Opcode,
    IReadOnlyList<string> Operands, BehavioralScalarType Type) : BehavioralStateTransitionEvent;
internal sealed record BehavioralControlFlowEvent(BehavioralTerminatorKind Kind, string? Condition,
    string? TrueTarget, string? FalseTarget,
    BehavioralPathPredicate? TruePath = null, BehavioralPathPredicate? FalsePath = null) : BehavioralStateTransitionEvent;
internal sealed record BehavioralPathPredicate(string ConditionValue, bool ExpectedValue, string TargetBlock);
internal sealed record BehavioralStateWriteEvent(string State, int InputVersion, int OutputVersion,
    string Value, BehavioralScalarType Type) : BehavioralStateTransitionEvent;
internal sealed record BehavioralStateTransitionBlockEvents(string BlockId,
    ImmutableArray<BehavioralStateTransitionEvent> Events);

internal sealed record BehavioralStateTransitionProjectionResult(
    ImmutableArray<BehavioralStateTransitionBlockEvents> Blocks, string? Refusal)
{
    public bool Accepted => Refusal is null;

    public static BehavioralStateTransitionProjectionResult Refuse(string reason) => new([], reason);
}

/// <summary>
/// Projects an already validated, explicitly typed state boundary into ordered per-block events.
/// It does not infer helper calls, fault edges, clocks, timing, or memory effects.
/// </summary>
internal static class BehavioralStateTransitionEventProjector
{
    public static BehavioralStateTransitionProjectionResult Project(BehavioralFunctionBoundary function)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) ||
            !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Body is null || function.Body.EffectStatus != BehavioralFunctionEffectStatus.ExplicitStateTransition ||
            function.Body.Blocks is null || function.Body.Blocks.Count == 0 || function.StateCommits is null ||
            function.StateCommits.Count == 0 || function.StateTargets is null ||
            function.Parameters is null || function.Results is null ||
            function.Selectors is null ||
            function.MemoryTargets is null || function.MemoryAliasProofs is null || function.MemoryOperations is null ||
            string.IsNullOrWhiteSpace(function.Body.EntryBlock) ||
            function.Parameters.Any(parameter => parameter is null || parameter.Type is null))
            return BehavioralStateTransitionProjectionResult.Refuse("A nonempty explicit typed-state boundary is required.");

        // The shared transition event stream currently has no validated memory/alias contract.
        // Refuse rather than silently dropping memory data attached to the boundary.
        if (function.MemoryTargets.Count != 0 || function.MemoryAliasProofs.Count != 0 ||
            function.MemoryOperations.Count != 0)
            return BehavioralStateTransitionProjectionResult.Refuse(
                "Memory targets, alias proofs, and operations require the later validated memory-state slice.");

        Dictionary<string, BehavioralFunctionBodyBlock> blocks = new(StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock? block in function.Body.Blocks)
            if (block is null || string.IsNullOrWhiteSpace(block.Id) || block.Instructions is null ||
                block.ReturnValues is null || !blocks.TryAdd(block.Id, block))
                return BehavioralStateTransitionProjectionResult.Refuse("CFG block identity is missing or duplicated.");
        if (!blocks.ContainsKey(function.Body.EntryBlock))
            return BehavioralStateTransitionProjectionResult.Refuse("CFG entry block is undefined.");

        var stateReads = new Dictionary<string, BehavioralReadState>(StringComparer.Ordinal);
        var stateWrites = new List<BehavioralStateEffects>(function.StateCommits.Count);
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

        var returnBlocks = blocks.Values.Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return)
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
                !BehavioralScalarOperationRules.HasValidSignature(instruction.Opcode,
                    instruction.Operands.Select(operand => valueTypes[operand]).ToArray(), instruction.Type))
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
            if (!instruction.RomWords.IsDefaultOrEmpty)
                return BehavioralStateTransitionProjectionResult.Refuse(
                    "State transition instruction carries unsupported ROM payload metadata.");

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
                    : selector.BlockId is not null && blocks.TryGetValue(selector.BlockId, out var selected) &&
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
            definitions.Values.Any(instruction => instruction.EffectOrder is not null);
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

        var projected = ImmutableArray.CreateBuilder<BehavioralStateTransitionBlockEvents>(blocks.Count);
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        {
            var events = ImmutableArray.CreateBuilder<BehavioralStateTransitionEvent>();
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
                        var readEvent = new BehavioralStateReadEvent(read.State, read.Version, read.Value, read.Type);
                        if (orderedEvents is null) events.Add(readEvent);
                        else orderedEvents.Add((read.EffectOrder!.Value, readEvent));
                    }
                    continue;
                }
                if (instruction.Opcode == BehavioralOpcode.Constant) continue;
                if (instruction.Opcode == BehavioralOpcode.RomRead)
                    return BehavioralStateTransitionProjectionResult.Refuse("ROM effects require their separate versioned contract.");
                var computeEvent = new BehavioralComputeEvent(instruction.Result, instruction.Opcode,
                    Array.AsReadOnly(instruction.Operands.ToArray()), instruction.Type);
                if (orderedEvents is null) events.Add(computeEvent);
                else orderedEvents.Add((instruction.EffectOrder!.Value, computeEvent));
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
        var ready = new SortedSet<string>(incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key),
            StringComparer.Ordinal);
        var ordered = new List<string>(blocks.Count);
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

        var sites = new Dictionary<string, (string BlockId, int Order)>(StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in blocks.Values)
            for (int index = 0; index < block.Instructions.Count; index++)
                sites.Add(block.Instructions[index].Result, (block.Id, index));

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
                    incomingType != argument.Type || !sites.TryGetValue(incomingValue, out var site) ||
                    !dominators[predecessor].Contains(site.BlockId))
                {
                    refusal = "Block argument input must be available with the exact type on its named predecessor edge.";
                    return false;
                }
        }

        bool AvailableAt(string value, string blockId, int order) =>
            sites.TryGetValue(value, out var site) && dominators[blockId].Contains(site.BlockId) &&
            (site.BlockId != blockId || site.Order < order);

        foreach (string blockId in topologicalOrder)
        {
            BehavioralFunctionBodyBlock block = blocks[blockId];
            for (int index = 0; index < block.Instructions.Count; index++)
            {
                BehavioralInstruction instruction = block.Instructions[index];
                if (!BehavioralScalarTypeRules.IsCanonical(instruction.Type) ||
                    instruction.Operands.Any(operand => string.IsNullOrWhiteSpace(operand) ||
                        !AvailableAt(operand, blockId, index)))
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
}
