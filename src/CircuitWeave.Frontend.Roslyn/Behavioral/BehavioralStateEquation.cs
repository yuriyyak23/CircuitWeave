namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// The pure SSA value graph supplies mutually exclusive return sites for one edge commit.
internal static class BehavioralStateEquation
{
    // Typed target binding is diagnostic-only. It enriches the existing exact-name
    // compatibility binder without changing source admission or the clocked profile.
    internal static BehavioralFunctionBoundary? Bind(BehavioralFunctionBoundary function,
        string[] parameters, IReadOnlyList<BehavioralStateTarget> targets, string destination)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(targets);
        if (string.IsNullOrWhiteSpace(destination) || targets.Count == 0 || targets.Any(target => target is null ||
                string.IsNullOrWhiteSpace(target.Id) || target.Type is null || target.CurrentVersion < 0) ||
            targets.Select(target => target.Id).Distinct(StringComparer.Ordinal).Count() != targets.Count)
            return null;
        HashSet<string> targetIds = targets.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        if (!HasUniqueStateParameterBindings(parameters, targetIds)) return null;
        BehavioralStateTarget? target = targets.SingleOrDefault(item =>
            StringComparer.Ordinal.Equals(item.Id, destination));
        if (target is null || target.CurrentVersion == int.MaxValue) return null;
        Dictionary<string, BehavioralStateTarget> targetsById = targets.ToDictionary(item => item.Id,
            StringComparer.Ordinal);
        BehavioralFunctionBoundary? bound = Bind(function, parameters, targetIds, destination);
        if (bound?.StateEffects is not { } effects || effects.Write.Type != target.Type) return null;
        List<BehavioralReadState> typedReads = new List<BehavioralReadState>(effects.Reads.Count);
        foreach (BehavioralReadState read in effects.Reads)
        {
            if (!targetsById.TryGetValue(read.State, out BehavioralStateTarget? readTarget) ||
                read.Type != readTarget.Type) return null;
            typedReads.Add(read with { Version = readTarget.CurrentVersion });
        }
        BehavioralStateEffects advanced = effects with
        {
            Reads = Array.AsReadOnly(typedReads.ToArray()),
            Write = effects.Write with { Version = target.NextVersion },
            Target = target
        };
        return WithLocalEventOrder(bound with
        {
            StateCommits = Array.AsReadOnly(new[] { advanced }),
            StateTargets = Array.AsReadOnly(targets.ToArray())
        });
    }

    internal static BehavioralFunctionBoundary? Bind(BehavioralFunctionBoundary function,
        string[] parameters, IReadOnlySet<string> states, string destination)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(states);
        if (string.IsNullOrWhiteSpace(destination) || !HasUniqueStateParameterBindings(parameters, states) ||
            function.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure ||
            function.Results is not [var result] || parameters.Length != function.Parameters.Count ||
            !states.Contains(destination) || function.Selectors.Count == 0) return null;
        int target = Array.IndexOf(parameters, destination);
        if (target < 0 || function.Parameters[target].Type != result.Type) return null;
        List<BehavioralReadState> reads = new List<BehavioralReadState>();
        HashSet<int> seenArgumentOrdinals = [];
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        {
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (instruction.Opcode != BehavioralOpcode.Argument) continue;
                if (block.Id != function.Body.EntryBlock || instruction.Operands.Count != 0 ||
                    instruction.ArgumentOrdinal is not int ordinal ||
                    (uint)ordinal >= (uint)parameters.Length || !seenArgumentOrdinals.Add(ordinal) ||
                    instruction.Type != function.Parameters[ordinal].Type) return null;
                if (states.Contains(parameters[ordinal]))
                    reads.Add(new(parameters[ordinal], 0, instruction.Result, instruction.Type, instruction.Origin));
            }
            if (block.TerminatorKind != BehavioralTerminatorKind.Return) continue;
            if (block.ReturnValues is not [var value] || function.Selectors.Count(s =>
                s.ResultOrdinal == 0 && (s.BlockId == block.Id ||
                    s.BlockId is null && function.Body.Blocks.Count == 1) &&
                s.Value == value) != 1) return null;
        }
        if (!seenArgumentOrdinals.SetEquals(Enumerable.Range(0, parameters.Length))) return null;
        if (function.Selectors.Count != function.Body.Blocks.Count(b =>
            b.TerminatorKind == BehavioralTerminatorKind.Return)) return null;
        return function with
        {
            Body = function.Body with { EffectStatus = BehavioralFunctionEffectStatus.ExplicitStateTransition },
            StateCommits = [new(reads.AsReadOnly(), new(destination, 1, result.Type,
                Array.AsReadOnly(function.Selectors.ToArray())))]
        };
    }

    private static bool HasUniqueStateParameterBindings(string[] parameters, IReadOnlySet<string> states)
    {
        HashSet<string> boundStates = new(StringComparer.Ordinal);
        foreach (string? parameter in parameters)
        {
            if (parameter is null) return false;
            if (states.Contains(parameter) && !boundStates.Add(parameter)) return false;
        }
        return true;
    }

    // One edge commits all results simultaneously. Source-local versions and phi nodes
    // are combinational dependencies, never additional register writes.
    internal static BehavioralFunctionBoundary BindPackedResults(BehavioralFunctionBoundary values,
        int dataCount, CancellationToken token)
    {
        if (values.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure ||
            values.StateCommits.Count != 0 || values.Body.Blocks is not [var block] ||
            block.TerminatorKind != BehavioralTerminatorKind.Return || dataCount < 0 ||
            values.Results.Count == 0 || values.Parameters.Count != dataCount + values.Results.Count ||
            values.Selectors.Count != values.Results.Count || block.ReturnValues.Count != values.Results.Count)
            throw new InvalidDataException("A packed edge requires one pure, ordered multi-result datapath.");
        Dictionary<string, BehavioralInstruction> definitions = block.Instructions.ToDictionary(i => i.Result, StringComparer.Ordinal);
        List<BehavioralStateEffects> effects = new List<BehavioralStateEffects>();
        for (int i = 0; i < values.Results.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            BehavioralFunctionResult result = values.Results[i];
            BehavioralFunctionResultSelector selector = values.Selectors[i];
            if (result.Ordinal != i || selector.ResultOrdinal != i || selector.BlockId is not null ||
                selector.Value != block.ReturnValues[i] || values.Parameters[dataCount + i].Type != result.Type ||
                !definitions.TryGetValue(selector.Value, out BehavioralInstruction? output) || output.Type != result.Type)
                throw new InvalidDataException("State result and current-state formal have different signatures.");
            Stack<string> pending = new Stack<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<BehavioralReadState> reads = new List<BehavioralReadState>();
            pending.Push(selector.Value);
            while (pending.TryPop(out string? id))
            {
                if (!seen.Add(id)) continue;
                if (!definitions.TryGetValue(id, out BehavioralInstruction? value))
                    throw new InvalidDataException("State expression has an undefined operand.");
                if (value.Opcode == BehavioralOpcode.Argument)
                {
                    if (value.ArgumentOrdinal is not int ordinal || (uint)ordinal >= values.Parameters.Count ||
                        value.Type != values.Parameters[ordinal].Type)
                        throw new InvalidDataException("State expression has an invalid argument.");
                    if (ordinal >= dataCount)
                        reads.Add(new(values.Results[ordinal - dataCount].Name, 0, id, value.Type, value.Origin));
                }
                else foreach (string operand in value.Operands) pending.Push(operand);
            }
            effects.Add(new(reads.AsReadOnly(), new(result.Name, 1, result.Type, [selector])));
        }
        return values with
        {
            Body = values.Body with { EffectStatus = BehavioralFunctionEffectStatus.ExplicitStateTransition },
            StateCommits = effects.AsReadOnly()
        };
    }

    // Explicit target overload for a bounded pure packed transition. The compatibility
    // binder above remains single-block; this overload also admits acyclic typed CFG joins.
    internal static BehavioralFunctionBoundary BindPackedResults(BehavioralFunctionBoundary values,
        int dataCount, IReadOnlyList<BehavioralStateTarget> targets, CancellationToken token,
        bool hasScalarReturn = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(targets);
        if (values.Results is null || values.Parameters is null || dataCount is < 0 or > 64 ||
            values.Results.Count is < 1 or > 16 ||
            targets.Count < 1 || targets.Count + (hasScalarReturn ? 1 : 0) != values.Results.Count ||
            values.Parameters.Count != dataCount + targets.Count ||
            targets.Count > 16 ||
            values.Body is null || values.Body.Blocks is null || values.Body.BlockArguments is null ||
            values.Selectors is null || values.Selectors.Any(selector => selector is null) ||
            values.StateCommits is null ||
            values.Parameters.Any(parameter => parameter is null || parameter.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(parameter.Type)) ||
            values.Results.Any(result => result is null || string.IsNullOrWhiteSpace(result.Name) || result.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(result.Type)) ||
            values.Results.Select(result => result.Name).Distinct(StringComparer.Ordinal).Count() != values.Results.Count ||
            targets.Any(target => target is null ||
                string.IsNullOrWhiteSpace(target.Id) || target.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(target.Type) || target.CurrentVersion < 0 ||
                target.CurrentVersion == int.MaxValue) ||
            targets.Select(target => target.Id).Distinct(StringComparer.Ordinal).Count() != targets.Count)
            throw new InvalidDataException("Packed typed state targets must uniquely bind every ordered result.");

        for (int ordinal = 0; ordinal < targets.Count; ordinal++)
            if (targets[ordinal].Type != values.Results[ordinal].Type ||
                values.Parameters[dataCount + ordinal].Type != targets[ordinal].Type)
                throw new InvalidDataException("Packed typed state target, result, and trailing formal types must agree.");

        BehavioralFunctionBody body = values.Body;
        if (body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure || values.StateCommits.Count != 0 ||
            values.Parameters.Any(parameter => parameter is null || parameter.Type is null) ||
            body.Blocks.Count is < 1 or > 64 || string.IsNullOrWhiteSpace(body.EntryBlock) ||
            body.BlockArguments.Count > 1_024 ||
            body.Blocks.Any(block => block is null || string.IsNullOrWhiteSpace(block.Id) ||
                block.Instructions is null || block.ReturnValues is null) ||
            body.Blocks.Sum(block => block.Instructions.Count) > 16_384 ||
            body.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != body.Blocks.Count ||
            !body.Blocks.Any(block => block.Id == body.EntryBlock))
            throw new InvalidDataException("A packed state edge requires one bounded pure CFG with a defined entry.");

        Dictionary<string, BehavioralFunctionBodyBlock> blocks = body.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> predecessors = blocks.Keys.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
        {
            token.ThrowIfCancellationRequested();
            string[] successors = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch when block.TrueTarget is not null && block.FalseTarget is null &&
                    block.Condition is null && block.ReturnValues.Count == 0 => [block.TrueTarget],
                BehavioralTerminatorKind.ConditionalBranch when block.TrueTarget is not null &&
                    block.FalseTarget is not null && block.TrueTarget != block.FalseTarget &&
                    !string.IsNullOrWhiteSpace(block.Condition) && block.ReturnValues.Count == 0 =>
                        [block.TrueTarget, block.FalseTarget],
                BehavioralTerminatorKind.Return when block.Condition is null && block.TrueTarget is null &&
                    block.FalseTarget is null && block.ReturnValues.Count == values.Results.Count => [],
                _ => throw new InvalidDataException("Packed state CFG has an unsupported or malformed terminator.")
            };
            foreach (string successor in successors)
            {
                if (!predecessors.TryGetValue(successor, out HashSet<string>? incoming))
                    throw new InvalidDataException("Packed state CFG branches to an unknown block.");
                incoming.Add(block.Id);
            }
        }
        BehavioralFunctionBodyBlock[] returnBlocks = body.Blocks.Where(block => block.TerminatorKind == BehavioralTerminatorKind.Return).ToArray();
        if (returnBlocks.Length == 0 || predecessors[body.EntryBlock].Count != 0 || body.Blocks.Any(block => block.Id != body.EntryBlock &&
                predecessors[block.Id].Count == 0))
            throw new InvalidDataException("Packed state CFG requires reachable returns and no orphan blocks.");

        // Acyclic CFG is required until loop-carried state and recurrence semantics have their own slice.
        Dictionary<string, int> indegree = predecessors.ToDictionary(pair => pair.Key, pair => pair.Value.Count, StringComparer.Ordinal);
        Queue<string> ready = new Queue<string>(indegree.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        List<string> topological = new List<string>(blocks.Count);
        while (ready.TryDequeue(out string? current))
        {
            topological.Add(current);
            string[] successors = blocks[current].TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch => [blocks[current].TrueTarget!],
                BehavioralTerminatorKind.ConditionalBranch => [blocks[current].TrueTarget!, blocks[current].FalseTarget!],
                _ => []
            };
            foreach (string successor in successors)
                if (--indegree[successor] == 0) ready.Enqueue(successor);
        }
        HashSet<string> reachable = new HashSet<string>(StringComparer.Ordinal);
        Queue<string> reachability = new Queue<string>([body.EntryBlock]);
        while (reachability.TryDequeue(out string? current))
            if (reachable.Add(current))
            {
                string[] successors = blocks[current].TerminatorKind switch
                {
                    BehavioralTerminatorKind.Branch => [blocks[current].TrueTarget!],
                    BehavioralTerminatorKind.ConditionalBranch => [blocks[current].TrueTarget!, blocks[current].FalseTarget!],
                    _ => []
                };
                foreach (string successor in successors) reachability.Enqueue(successor);
            }
        if (topological.Count != blocks.Count || reachable.Count != blocks.Count)
            throw new InvalidDataException("Packed state CFG contains an unreachable block or cycle.");

        Dictionary<string, (BehavioralInstruction Instruction, string BlockId)> definitions = new Dictionary<string, (BehavioralInstruction Instruction, string BlockId)>(StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
            foreach (BehavioralInstruction instruction in block.Instructions)
                if (instruction is null || string.IsNullOrWhiteSpace(instruction.Result) || instruction.Type is null ||
                    !BehavioralScalarTypeRules.IsCanonical(instruction.Type) || instruction.Operands is null ||
                    instruction.Operands.Any(string.IsNullOrWhiteSpace) ||
                    !definitions.TryAdd(instruction.Result, (instruction, block.Id)))
                    throw new InvalidDataException("Packed state CFG has a malformed or duplicate SSA definition.");
        Dictionary<string, BehavioralBlockArgument> blockArguments = new Dictionary<string, BehavioralBlockArgument>(StringComparer.Ordinal);
        foreach (BehavioralBlockArgument argument in body.BlockArguments)
            if (argument is null || string.IsNullOrWhiteSpace(argument.Id) || argument.Type is null ||
                !BehavioralScalarTypeRules.IsCanonical(argument.Type) ||
                string.IsNullOrWhiteSpace(argument.BlockId) || !blocks.ContainsKey(argument.BlockId) ||
                argument.IncomingByPredecessor is null || !blockArguments.TryAdd(argument.Id, argument) ||
                definitions.ContainsKey(argument.Id) || argument.BlockId == body.EntryBlock ||
                argument.IncomingByPredecessor.Any(pair => string.IsNullOrWhiteSpace(pair.Key) ||
                    string.IsNullOrWhiteSpace(pair.Value)) ||
                !predecessors[argument.BlockId].SetEquals(argument.IncomingByPredecessor.Keys))
                throw new InvalidDataException("Packed state CFG has an invalid block argument or predecessor map.");

        Dictionary<int, string> entryArguments = new Dictionary<int, string>();
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
            foreach (BehavioralInstruction instruction in block.Instructions.Where(item => item.Opcode == BehavioralOpcode.Argument))
                if (block.Id != body.EntryBlock || instruction.Operands.Count != 0 ||
                    instruction.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)values.Parameters.Count ||
                    instruction.Type != values.Parameters[ordinal].Type || instruction.ConstantBits is not null ||
                    instruction.ConversionKind is not null || !instruction.RomWords.IsDefaultOrEmpty ||
                    !entryArguments.TryAdd(ordinal, instruction.Result))
                    throw new InvalidDataException("Packed state CFG has malformed or duplicate formal arguments.");
        if (!entryArguments.Keys.ToHashSet().SetEquals(Enumerable.Range(0, values.Parameters.Count)))
            throw new InvalidDataException("Packed state CFG does not define every ordered formal argument.");

        BehavioralFunctionResultSelector[][] selectorsByResult = new BehavioralFunctionResultSelector[values.Results.Count][];
        foreach (BehavioralFunctionResult result in values.Results)
        {
            if (result.Ordinal < 0 || result.Ordinal >= values.Results.Count || values.Results[result.Ordinal] != result)
                throw new InvalidDataException("Packed state result ordinals must be ordered and contiguous.");
            BehavioralFunctionResultSelector[] selectors = values.Selectors.Where(selector => selector.ResultOrdinal == result.Ordinal).ToArray();
            if (selectors.Length != returnBlocks.Length || selectors.Any(selector => selector is null ||
                    string.IsNullOrWhiteSpace(selector.Value)) ||
                selectors.Select(selector => selector.BlockId ?? (blocks.Count == 1 ? body.EntryBlock : null))
                    .Distinct(StringComparer.Ordinal).Count() != returnBlocks.Length)
                throw new InvalidDataException("Every packed result needs exactly one selector at every return site.");
            foreach (BehavioralFunctionResultSelector selector in selectors)
            {
                string returnId = selector.BlockId ?? (blocks.Count == 1 ? body.EntryBlock : "");
                if (!blocks.TryGetValue(returnId, out BehavioralFunctionBodyBlock? returnBlock) ||
                    returnBlock.TerminatorKind != BehavioralTerminatorKind.Return ||
                    selector.ResultOrdinal >= returnBlock.ReturnValues.Count ||
                    returnBlock.ReturnValues[selector.ResultOrdinal] != selector.Value)
                    throw new InvalidDataException("Packed result selector does not match its return site's ordered value.");
                string value = selector.Value;
                BehavioralScalarType? actualType = definitions.TryGetValue(value, out (BehavioralInstruction Instruction, string BlockId) definition)
                    ? definition.Instruction.Type
                    : blockArguments.TryGetValue(value, out BehavioralBlockArgument? phi) ? phi.Type : null;
                if (actualType != result.Type)
                    throw new InvalidDataException("Packed result selector has a mismatched or undefined SSA value.");
            }
            selectorsByResult[result.Ordinal] = selectors;
        }
        if (values.Selectors.Count != values.Results.Count * returnBlocks.Length)
            throw new InvalidDataException("Packed state boundary contains extra or missing result selectors.");

        Dictionary<string, BehavioralScalarType> valueTypeById = definitions.ToDictionary(pair => pair.Key, pair => pair.Value.Instruction.Type,
            StringComparer.Ordinal);
        foreach ((string id, BehavioralBlockArgument argument) in blockArguments)
            valueTypeById.Add(id, argument.Type);

        Dictionary<string, HashSet<string>> availableAtExit = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string blockId in topological)
        {
            BehavioralFunctionBodyBlock block = blocks[blockId];
            HashSet<string> available;
            if (blockId == body.EntryBlock)
                available = entryArguments.Values.ToHashSet(StringComparer.Ordinal);
            else
            {
                string[] incomingBlocks = predecessors[blockId].ToArray();
                available = new(availableAtExit[incomingBlocks[0]], StringComparer.Ordinal);
                foreach (string predecessor in incomingBlocks.Skip(1))
                    available.IntersectWith(availableAtExit[predecessor]);
            }
            foreach (BehavioralBlockArgument argument in body.BlockArguments.Where(argument => argument.BlockId == blockId))
            {
                if (!predecessors[blockId].SetEquals(argument.IncomingByPredecessor.Keys))
                    throw new InvalidDataException("Packed state phi map does not cover the CFG predecessors.");
                foreach ((string predecessor, string incomingValue) in argument.IncomingByPredecessor)
                {
                    if (!valueTypeById.TryGetValue(incomingValue, out BehavioralScalarType? incomingType) ||
                        incomingType != argument.Type || !availableAtExit[predecessor].Contains(incomingValue))
                        throw new InvalidDataException("Packed state phi input is unavailable or has a different type.");
                }
                available.Add(argument.Id);
            }
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (instruction.Opcode == BehavioralOpcode.Argument) continue;
                if (instruction.Operands.Any(operand => !available.Contains(operand) ||
                        !valueTypeById.ContainsKey(operand)) ||
                    !BehavioralScalarOperationRules.IsExecutableInstruction(instruction,
                        instruction.Operands.Select(operand => valueTypeById[operand]).ToArray()) ||
                    instruction.Opcode == BehavioralOpcode.Convert &&
                        (instruction.ConversionKind is not { } conversion || instruction.Operands.Count != 1 ||
                         !BehavioralScalarOperationRules.IsConversionSignature(
                             valueTypeById[instruction.Operands[0]], instruction.Type, conversion)) ||
                    instruction.Opcode != BehavioralOpcode.Convert && instruction.ConversionKind is not null ||
                    instruction.Opcode == BehavioralOpcode.Constant &&
                        (instruction.ConstantBits is not { } bits || bits < 0 ||
                         bits >= (System.Numerics.BigInteger.One << instruction.Type.Width)) ||
                    instruction.Opcode != BehavioralOpcode.Constant && instruction.ConstantBits is not null)
                    throw new InvalidDataException("Packed state instruction has an unavailable or untyped operand.");
                available.Add(instruction.Result);
            }
            if (block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                (block.Condition is null || !available.Contains(block.Condition) ||
                    valueTypeById[block.Condition] != new BehavioralScalarType("bool", 1, false, true)) ||
                block.TerminatorKind == BehavioralTerminatorKind.Return &&
                block.ReturnValues.Any(value => !available.Contains(value)))
                throw new InvalidDataException("Packed state terminator uses an unavailable value or invalid condition.");
            availableAtExit.Add(blockId, available);
        }
        List<BehavioralStateEffects> typedCommits = new List<BehavioralStateEffects>(targets.Count);
        Dictionary<string, int> targetOrdinalById = targets.Select((target, ordinal) => (target.Id, ordinal))
            .ToDictionary(item => item.Id, item => item.ordinal, StringComparer.Ordinal);
        for (int resultOrdinal = 0; resultOrdinal < targets.Count; resultOrdinal++)
        {
            token.ThrowIfCancellationRequested();
            BehavioralStateTarget target = targets[resultOrdinal];
            Dictionary<string, BehavioralReadState> readsByValue = new Dictionary<string, BehavioralReadState>(StringComparer.Ordinal);
            Stack<(string BlockId, string Value)> work = new Stack<(string BlockId, string Value)>();
            foreach (BehavioralFunctionResultSelector selector in selectorsByResult[resultOrdinal])
                work.Push((selector.BlockId ?? body.EntryBlock, selector.Value));
            HashSet<(string BlockId, string Value)> visitedValues = new HashSet<(string BlockId, string Value)>();
            while (work.TryPop(out (string BlockId, string Value) use))
            {
                token.ThrowIfCancellationRequested();
                if (!visitedValues.Add(use)) continue;
                if (definitions.TryGetValue(use.Value, out (BehavioralInstruction Instruction, string BlockId) definition))
                {
                    BehavioralInstruction instruction = definition.Instruction;
                    if (instruction.Opcode == BehavioralOpcode.Argument)
                    {
                        int ordinal = instruction.ArgumentOrdinal!.Value;
                        if (ordinal >= dataCount)
                        {
                            int stateOrdinal = ordinal - dataCount;
                            if (values.Parameters[ordinal].Type != targets[stateOrdinal].Type)
                                throw new InvalidDataException("Packed state formal type differs from its target.");
                            readsByValue.TryAdd(instruction.Result, new(targets[stateOrdinal].Id,
                                targets[stateOrdinal].CurrentVersion, instruction.Result, instruction.Type,
                                instruction.Origin));
                        }
                    }
                    else foreach (string operand in instruction.Operands)
                        work.Push((definition.BlockId, operand));
                }
                else if (blockArguments.TryGetValue(use.Value, out BehavioralBlockArgument? argument))
                {
                    if (argument.BlockId != use.BlockId)
                        throw new InvalidDataException("Packed state block argument is used outside its defining block.");
                    foreach ((string predecessor, string incomingValue) in argument.IncomingByPredecessor)
                    {
                        if (!valueTypeById.TryGetValue(incomingValue, out BehavioralScalarType? incomingType) ||
                            incomingType != argument.Type)
                            throw new InvalidDataException("Packed state phi input is undefined or has a different type.");
                        work.Push((predecessor, incomingValue));
                    }
                }
                else throw new InvalidDataException("Packed state result depends on an undefined SSA value.");
            }
            BehavioralFunctionResultSelector[] incoming = selectorsByResult[resultOrdinal];
            BehavioralReadState[] orderedReads = readsByValue.Values
                .OrderBy(read => targetOrdinalById[read.State]).ToArray();
            typedCommits.Add(new(Array.AsReadOnly(orderedReads),
                new(target.Id, target.NextVersion, target.Type, Array.AsReadOnly(incoming)))
                { Target = target });
        }
        BehavioralFunctionBoundary bound = WithLocalEventOrder(values with
        {
            Body = body with { EffectStatus = BehavioralFunctionEffectStatus.ExplicitStateTransition },
            StateCommits = Array.AsReadOnly(typedCommits.ToArray()),
            StateTargets = Array.AsReadOnly(targets.ToArray())
        });
        BehavioralStateTransitionProjectionResult projected = BehavioralStateTransitionEventProjector.Project(bound);
        if (!projected.Accepted)
            throw new InvalidDataException("Typed packed state CFG failed event validation: " + projected.Refusal);
        return bound;
    }

    // The local event index records BIR/read/write order only; it is not a cycle,
    // latency, or scheduling annotation. Preserve caller-supplied ordering verbatim
    // so the projector can reject incomplete or inconsistent explicit order data.
    private static BehavioralFunctionBoundary WithLocalEventOrder(BehavioralFunctionBoundary function)
    {
        if (function.StateCommits.Count == 0 ||
            function.Body.Blocks.SelectMany(block => block.Instructions)
                .Any(instruction => instruction.EffectOrder is not null) ||
            function.StateCommits.SelectMany(effects => effects.Reads)
                .Any(read => read.EffectOrder is not null) ||
            function.StateCommits.SelectMany(effects => effects.Write.Incoming)
                .Any(selector => selector.EffectOrder is not null))
            return function;

        HashSet<string> readValues = function.StateCommits.SelectMany(effects => effects.Reads)
            .Select(read => read.Value).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, int> readOrders = new(StringComparer.Ordinal);
        Dictionary<(int Commit, int Selector), int> writeOrders = [];
        BehavioralFunctionBodyBlock[] blocks = function.Body.Blocks.Select(block =>
        {
            int order = 0;
            BehavioralInstruction[] instructions = block.Instructions.Select(instruction =>
            {
                if (readValues.Contains(instruction.Result))
                {
                    readOrders.TryAdd(instruction.Result, order++);
                    return instruction;
                }
                if (instruction.Opcode is BehavioralOpcode.Argument or BehavioralOpcode.Constant)
                    return instruction;
                return instruction with { EffectOrder = order++ };
            }).ToArray();

            if (block.TerminatorKind == BehavioralTerminatorKind.Return)
                for (int commitIndex = 0; commitIndex < function.StateCommits.Count; commitIndex++)
                {
                    IReadOnlyList<BehavioralFunctionResultSelector> selectors =
                        function.StateCommits[commitIndex].Write.Incoming;
                    for (int selectorIndex = 0; selectorIndex < selectors.Count; selectorIndex++)
                    {
                        BehavioralFunctionResultSelector selector = selectors[selectorIndex];
                        if (selector.BlockId == block.Id ||
                            selector.BlockId is null && function.Body.Blocks.Count == 1)
                            writeOrders.Add((commitIndex, selectorIndex), order++);
                    }
                }

            return block with { Instructions = Array.AsReadOnly(instructions) };
        }).ToArray();

        BehavioralStateEffects[] commits = function.StateCommits.Select((effects, commitIndex) =>
        {
            BehavioralReadState[] reads = effects.Reads.Select(read => read with
            {
                EffectOrder = readOrders.TryGetValue(read.Value, out int order) ? order : -1
            }).ToArray();
            BehavioralFunctionResultSelector[] selectors = effects.Write.Incoming.Select((selector, selectorIndex) =>
                selector with
                {
                    EffectOrder = writeOrders.TryGetValue((commitIndex, selectorIndex), out int order) ? order : -1
                }).ToArray();
            return effects with
            {
                Reads = Array.AsReadOnly(reads),
                Write = effects.Write with { Incoming = Array.AsReadOnly(selectors) }
            };
        }).ToArray();

        return function with
        {
            Body = function.Body with { Blocks = Array.AsReadOnly(blocks) },
            StateCommits = Array.AsReadOnly(commits)
        };
    }
}
