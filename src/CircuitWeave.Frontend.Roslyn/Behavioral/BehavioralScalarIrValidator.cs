using System.Numerics;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Fail-closed structural and scalar typing checks for the experimental scalar graph.</summary>
internal sealed class BehavioralScalarIrValidator(int maxInstructions = 256)
{
    public bool Validate(BehavioralScalarControlFlowFunction function, out string? reason)
    {
        reason = null;
        if (function.BlockArguments.Count == 1 && function.Blocks.Count == 6 &&
            ValidateNestedAssignmentJoin(function, out reason))
            return true;
        bool legacyFourBlockShape = function.Blocks.Count == 4 && function.BlockArguments.Count is >= 1 and <= 8 &&
            function.Blocks.Select(block => block.Id).ToHashSet(StringComparer.Ordinal)
                .SetEquals(["entry", "true", "false", "join"]);
        if (legacyFourBlockShape && ValidateFourBlockAssignmentJoin(function, out reason))
            return true;
        return ValidateGenericBlockArguments(function, out reason);
    }

    private bool ValidateFourBlockAssignmentJoin(BehavioralScalarControlFlowFunction function, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) || !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Parameters.Count > 64 || function.Parameters.Any(parameter => !CanonicalType(parameter)) ||
            function.Blocks.Count != 4 || function.BlockArguments.Count is < 1 or > 8 ||
            function.EntryBlock != "entry" || !CanonicalType(function.ReturnType))
            return Fail("Only the bounded entry/true/false/join CFG is supported.", out reason);
        var blocks = function.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        if (blocks.Count != 4 || !blocks.ContainsKey("entry") || !blocks.ContainsKey("true") ||
            !blocks.ContainsKey("false") || !blocks.ContainsKey("join"))
            return Fail("CFG block identities are invalid or duplicated.", out reason);
        var definitions = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        var argumentOrdinals = new HashSet<int>();
        int instructionCount = 0;
        bool AddInstructions(BehavioralBasicBlock block, Dictionary<string, BehavioralScalarType> visible)
        {
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (++instructionCount > maxInstructions || string.IsNullOrWhiteSpace(instruction.Result) ||
                    !CanonicalType(instruction.Type) || instruction.Origin.Start < 0 || instruction.Origin.Length < 0 ||
                    definitions.ContainsKey(instruction.Result) || instruction.Operands.Any(o => !visible.ContainsKey(o)) ||
                    !SignatureValid(instruction, visible) || !InstructionMetadataValid(instruction, visible) ||
                    (instruction.Opcode == BehavioralOpcode.Argument &&
                     (block.Id != function.EntryBlock || instruction.ArgumentOrdinal is not int ordinal ||
                      ordinal >= function.Parameters.Count || function.Parameters[ordinal] != instruction.Type ||
                      !argumentOrdinals.Add(ordinal)))) return false;
                definitions.Add(instruction.Result, instruction.Type);
                visible.Add(instruction.Result, instruction.Type);
            }
            return true;
        }
        BehavioralBasicBlock entry = blocks["entry"], whenTrue = blocks["true"], whenFalse = blocks["false"], join = blocks["join"];
        var entryValues = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        if (!AddInstructions(entry, entryValues))
            return Fail("Entry instruction identity, dominance, signature, or budget is invalid.", out reason);
        var trueValues = new Dictionary<string, BehavioralScalarType>(entryValues, StringComparer.Ordinal);
        if (!AddInstructions(whenTrue, trueValues))
            return Fail("True-arm instruction identity, dominance, signature, or budget is invalid.", out reason);
        var falseValues = new Dictionary<string, BehavioralScalarType>(entryValues, StringComparer.Ordinal);
        if (!AddInstructions(whenFalse, falseValues))
            return Fail("False-arm instruction identity, dominance, signature, or budget is invalid.", out reason);
        var joinValues = new Dictionary<string, BehavioralScalarType>(entryValues, StringComparer.Ordinal);
        var blockArgumentIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (BehavioralBlockArgument merge in function.BlockArguments)
        {
            if (merge.BlockId != "join" || string.IsNullOrWhiteSpace(merge.Id) ||
                definitions.ContainsKey(merge.Id) || !blockArgumentIds.Add(merge.Id) ||
                !CanonicalType(merge.Type) || merge.IncomingByPredecessor.Count != 2 ||
                !merge.IncomingByPredecessor.TryGetValue("true", out string? trueValue) ||
                !merge.IncomingByPredecessor.TryGetValue("false", out string? falseValue) ||
                !trueValues.TryGetValue(trueValue, out BehavioralScalarType? trueType) || trueType != merge.Type ||
                !falseValues.TryGetValue(falseValue, out BehavioralScalarType? falseType) || falseType != merge.Type ||
                !joinValues.TryAdd(merge.Id, merge.Type))
                return Fail("Each join argument must have a unique ID and exact typed values from both arm predecessors.", out reason);
        }
        if (!AddInstructions(join, joinValues))
            return Fail("Join instruction identity, dominance, signature, or budget is invalid.", out reason);
        if (entry.Terminator is not { Kind: BehavioralTerminatorKind.ConditionalBranch,
                Condition: { } condition, TrueTarget: "true", FalseTarget: "false", ReturnValue: null } ||
            !entryValues.TryGetValue(condition, out BehavioralScalarType? predicate) || !predicate.IsBoolean || predicate.Width != 1 ||
            whenTrue.Terminator is not { Kind: BehavioralTerminatorKind.Branch, Condition: null,
                TrueTarget: "join", FalseTarget: null, ReturnValue: null } ||
            whenFalse.Terminator is not { Kind: BehavioralTerminatorKind.Branch, Condition: null,
                TrueTarget: "join", FalseTarget: null, ReturnValue: null } ||
            join.Terminator is not { Kind: BehavioralTerminatorKind.Return, Condition: null,
                TrueTarget: null, FalseTarget: null, ReturnValue: { } returnValue })
            return Fail("CFG terminators do not match the single acyclic if/else join profile.", out reason);
        if (function.BlockArguments.Count == 1 &&
            (join.Instructions.Count != 0 || function.BlockArguments[0].Type != function.ReturnType ||
             !StringComparer.Ordinal.Equals(returnValue, function.BlockArguments[0].Id)))
            return Fail("The one-local compatibility form must directly return its exact merged value.", out reason);
        if (function.BlockArguments.Count > 1)
        {
            var live = new HashSet<string>(StringComparer.Ordinal) { returnValue };
            foreach (BehavioralInstruction instruction in join.Instructions.Reverse())
                if (live.Contains(instruction.Result))
                    foreach (string operand in instruction.Operands) live.Add(operand);
            if (function.BlockArguments.Any(merge => !live.Contains(merge.Id)))
                return Fail("Every merged value must transitively reach the join return.", out reason);
        }
        return true;
    }

    /// <summary>
    /// Validates the diagnostic CFG profile independently of any source topology. Values that
    /// cross a non-dominating predecessor boundary must be carried by a block argument whose
    /// keys are exactly the graph's direct predecessor block IDs.
    /// </summary>
    private bool ValidateGenericBlockArguments(BehavioralScalarControlFlowFunction function, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) || !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Parameters.Count > 64 || function.Parameters.Any(parameter => !CanonicalType(parameter)) ||
            function.Blocks.Count is < 1 or > 64 || function.BlockArguments.Count > maxInstructions ||
            string.IsNullOrWhiteSpace(function.EntryBlock) || !CanonicalType(function.ReturnType))
            return Fail("Generic bounded CFG identity, signature, or graph budget is invalid.", out reason);
        if (function.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)) ||
            function.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != function.Blocks.Count)
            return Fail("Generic CFG block identities are empty or duplicated.", out reason);
        var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        if (!blocks.ContainsKey(function.EntryBlock))
            return Fail("Generic CFG must contain its unique entry block.", out reason);

        var outgoing = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var predecessors = blocks.Keys.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        int edgeCount = 0;
        int returnCount = 0;
        foreach (BehavioralBasicBlock block in function.Blocks)
        {
            string[] targets;
            BehavioralTerminator terminator = block.Terminator;
            switch (terminator.Kind)
            {
                case BehavioralTerminatorKind.Branch:
                    if (terminator.Condition is not null || terminator.TrueTarget is not { } target ||
                        terminator.FalseTarget is not null || terminator.ReturnValue is not null || !blocks.ContainsKey(target))
                        return Fail("Generic branch terminator must carry exactly one known target.", out reason);
                    targets = [target];
                    break;
                case BehavioralTerminatorKind.ConditionalBranch:
                    if (terminator.Condition is null || terminator.TrueTarget is not { } trueTarget ||
                        terminator.FalseTarget is not { } falseTarget || terminator.ReturnValue is not null ||
                        trueTarget == falseTarget || !blocks.ContainsKey(trueTarget) || !blocks.ContainsKey(falseTarget))
                        return Fail("Generic conditional terminator must carry a value and two distinct known targets.", out reason);
                    targets = [trueTarget, falseTarget];
                    break;
                case BehavioralTerminatorKind.Return:
                    if (terminator.Condition is not null || terminator.TrueTarget is not null ||
                        terminator.FalseTarget is not null || terminator.ReturnValue is null)
                        return Fail("Generic return terminator must carry only a return value.", out reason);
                    targets = [];
                    returnCount++;
                    break;
                default:
                    return Fail("Generic CFG contains an unknown terminator kind.", out reason);
            }
            edgeCount += targets.Length;
            if (edgeCount > 128)
                return Fail("Generic bounded CFG exceeds the 128-edge cap.", out reason);
            outgoing.Add(block.Id, targets);
            foreach (string target in targets)
                if (!predecessors[target].Add(block.Id))
                    return Fail("Generic CFG contains a duplicate predecessor edge.", out reason);
        }
        if (returnCount == 0 || predecessors[function.EntryBlock].Count != 0 ||
            blocks.Keys.Any(id => id != function.EntryBlock && predecessors[id].Count == 0))
            return Fail("Generic CFG requires a predecessor-free entry and at least one return; all other blocks need predecessors.", out reason);

        // Kahn's algorithm proves acyclicity and supplies a stable topological order for
        // dominator/value checks without depending on block serialization order.
        var remaining = predecessors.ToDictionary(pair => pair.Key, pair => pair.Value.Count, StringComparer.Ordinal);
        var ready = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string id in blocks.Keys)
            if (remaining[id] == 0) ready.Add(id);
        var topological = new List<string>(blocks.Count);
        while (ready.Count != 0)
        {
            string id = ready.Min!;
            ready.Remove(id);
            topological.Add(id);
            foreach (string target in outgoing[id])
                if (--remaining[target] == 0) ready.Add(target);
        }
        if (topological.Count != blocks.Count || topological[0] != function.EntryBlock)
            return Fail("Generic CFG must be acyclic with the declared entry first.", out reason);

        var reachable = new HashSet<string>(StringComparer.Ordinal) { function.EntryBlock };
        foreach (string id in topological)
            if (reachable.Contains(id))
                foreach (string target in outgoing[id]) reachable.Add(target);
        if (reachable.Count != blocks.Count)
            return Fail("Generic CFG must be fully reachable from its declared entry.", out reason);
        var canReachReturn = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in topological.AsEnumerable().Reverse())
            if (blocks[id].Terminator.Kind == BehavioralTerminatorKind.Return || outgoing[id].Any(canReachReturn.Contains))
                canReachReturn.Add(id);
        if (canReachReturn.Count != blocks.Count)
            return Fail("Every reachable generic CFG block must lead to a return.", out reason);

        var dominators = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string id in topological)
        {
            if (id == function.EntryBlock)
            {
                dominators.Add(id, new HashSet<string>([id], StringComparer.Ordinal));
                continue;
            }
            using var predEnumerator = predecessors[id].GetEnumerator();
            if (!predEnumerator.MoveNext()) return Fail("Generic non-entry block has no predecessor.", out reason);
            var dom = new HashSet<string>(dominators[predEnumerator.Current], StringComparer.Ordinal);
            while (predEnumerator.MoveNext()) dom.IntersectWith(dominators[predEnumerator.Current]);
            dom.Add(id);
            dominators.Add(id, dom);
        }

        var argumentsByBlock = blocks.Keys.ToDictionary(id => id, _ => new List<BehavioralBlockArgument>(), StringComparer.Ordinal);
        var definitionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (BehavioralBlockArgument argument in function.BlockArguments)
        {
            if (string.IsNullOrWhiteSpace(argument.Id) || !blocks.ContainsKey(argument.BlockId) ||
                argument.BlockId == function.EntryBlock || predecessors[argument.BlockId].Count < 2 ||
                !CanonicalType(argument.Type) || !definitionIds.Add(argument.Id) ||
                !argument.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(predecessors[argument.BlockId]))
                return Fail("Generic block argument identity, type, or exact predecessor-key set is invalid.", out reason);
            argumentsByBlock[argument.BlockId].Add(argument);
        }

        var definitionsByBlock = blocks.Keys.ToDictionary(id => id,
            _ => new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal), StringComparer.Ordinal);
        var exitValues = new Dictionary<string, Dictionary<string, BehavioralScalarType>>(StringComparer.Ordinal);
        var parameterOrdinals = new HashSet<int>();
        int instructionCount = 0;
        foreach (string id in topological)
        {
            var visible = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
            foreach (string dominator in dominators[id].Where(dominator => dominator != id))
                foreach (var definition in definitionsByBlock[dominator])
                    if (!visible.TryAdd(definition.Key, definition.Value))
                        return Fail("Generic CFG contains duplicate SSA definitions in dominating blocks.", out reason);

            foreach (BehavioralBlockArgument argument in argumentsByBlock[id])
            {
                foreach (string predecessor in predecessors[id])
                {
                    if (!exitValues.TryGetValue(predecessor, out Dictionary<string, BehavioralScalarType>? values) ||
                        !values.TryGetValue(argument.IncomingByPredecessor[predecessor], out BehavioralScalarType? incomingType) ||
                        incomingType != argument.Type)
                        return Fail("Every block argument input must be available with the exact type at its named predecessor edge.", out reason);
                }
                if (!visible.TryAdd(argument.Id, argument.Type))
                    return Fail("Generic block argument ID collides with another definition.", out reason);
                definitionsByBlock[id].Add(argument.Id, argument.Type);
            }

            foreach (BehavioralInstruction instruction in blocks[id].Instructions)
            {
                if (++instructionCount > maxInstructions || string.IsNullOrWhiteSpace(instruction.Result) ||
                    !CanonicalType(instruction.Type) || instruction.Origin.Start < 0 || instruction.Origin.Length < 0 ||
                    !definitionIds.Add(instruction.Result) || instruction.Operands.Any(operand => !visible.ContainsKey(operand)) ||
                    !SignatureValid(instruction, visible) || !InstructionMetadataValid(instruction, visible))
                    return Fail("Generic CFG instruction identity, dominance, signature, metadata, or budget is invalid.", out reason);
                if (instruction.Opcode == BehavioralOpcode.Argument)
                {
                    if (id != function.EntryBlock || instruction.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                        ordinal >= function.Parameters.Count || function.Parameters[ordinal] != instruction.Type ||
                        !parameterOrdinals.Add(ordinal))
                        return Fail("Only entry instructions may define complete unique generic parameter ordinals.", out reason);
                }
                else if (instruction.ArgumentOrdinal is not null)
                    return Fail("Only argument instructions may carry a parameter ordinal.", out reason);
                visible.Add(instruction.Result, instruction.Type);
                definitionsByBlock[id].Add(instruction.Result, instruction.Type);
            }
            if (id == function.EntryBlock && !parameterOrdinals.SetEquals(Enumerable.Range(0, function.Parameters.Count)))
                return Fail("Generic CFG entry parameter ordinals are incomplete.", out reason);

            BehavioralTerminator terminator = blocks[id].Terminator;
            if (terminator.Kind == BehavioralTerminatorKind.ConditionalBranch &&
                (!visible.TryGetValue(terminator.Condition!, out BehavioralScalarType? conditionType) ||
                 !conditionType.IsBoolean || conditionType.Width != 1))
                return Fail("Generic CFG branch predicate must be visible and Boolean.", out reason);
            if (terminator.Kind == BehavioralTerminatorKind.Return &&
                (!visible.TryGetValue(terminator.ReturnValue!, out BehavioralScalarType? returnType) || returnType != function.ReturnType))
                return Fail("Generic CFG return must be visible and match the exact declared return type.", out reason);
            exitValues.Add(id, visible);
        }
        return true;
    }

    private bool ValidateNestedAssignmentJoin(BehavioralScalarControlFlowFunction function, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) || !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Parameters.Count > 64 || function.Parameters.Any(parameter => !CanonicalType(parameter)) ||
            function.EntryBlock != "entry" || !CanonicalType(function.ReturnType) ||
            function.Blocks.Count != 6 || function.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)) ||
            function.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != 6)
            return Fail("Nested assignment-join identity, signature, or six-block bound is invalid.", out reason);

        var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        if (!blocks.TryGetValue(function.EntryBlock, out BehavioralBasicBlock? entry) ||
            entry.Terminator.Kind != BehavioralTerminatorKind.ConditionalBranch)
            return Fail("Nested assignment-join must begin with a conditional entry block.", out reason);
        BehavioralBasicBlock[] returns = function.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.Return).ToArray();
        BehavioralBasicBlock[] conditions = function.Blocks.Where(block =>
            block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch).ToArray();
        if (returns.Length != 1 || conditions.Length != 2)
            return Fail("Nested assignment-join requires two predicate blocks and one return join.", out reason);
        BehavioralBasicBlock join = returns[0];
        BehavioralBasicBlock nested = conditions.SingleOrDefault(block => block.Id != entry.Id)!;
        if (nested is null || join.Id == entry.Id || join.Id == nested.Id ||
            join.Instructions.Count != 0 || function.BlockArguments.Count != 1 ||
            function.BlockArguments[0].BlockId != join.Id ||
            function.BlockArguments[0].Type != function.ReturnType ||
            join.Terminator.ReturnValue != function.BlockArguments[0].Id)
            return Fail("Nested assignment-join must return its sole exact-type merge argument directly.", out reason);

        BehavioralBasicBlock[] leaves = function.Blocks.Where(block => block.Id != entry.Id && block.Id != nested.Id &&
            block.Id != join.Id && block.Terminator.Kind == BehavioralTerminatorKind.Branch &&
            block.Terminator.TrueTarget == join.Id).ToArray();
        if (leaves.Length != 3 || function.Blocks.Any(block => block.Id != entry.Id && block.Id != nested.Id &&
            block.Id != join.Id && !leaves.Contains(block)))
            return Fail("The nested profile requires exactly three assignment predecessor leaves.", out reason);

        var outgoing = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var predecessors = blocks.Keys.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (BehavioralBasicBlock block in function.Blocks)
        {
            string[] targets;
            switch (block.Terminator)
            {
                case { Kind: BehavioralTerminatorKind.Branch, Condition: null, TrueTarget: { } target,
                    FalseTarget: null, ReturnValue: null } when blocks.ContainsKey(target):
                    targets = [target];
                    break;
                case { Kind: BehavioralTerminatorKind.ConditionalBranch, Condition: { } condition,
                    TrueTarget: { } trueTarget, FalseTarget: { } falseTarget, ReturnValue: null }
                    when trueTarget != falseTarget && blocks.ContainsKey(trueTarget) && blocks.ContainsKey(falseTarget):
                    targets = [trueTarget, falseTarget];
                    break;
                case { Kind: BehavioralTerminatorKind.Return, Condition: null, TrueTarget: null,
                    FalseTarget: null, ReturnValue: { } returnValue }
                    when block.Id == join.Id && returnValue == function.BlockArguments[0].Id:
                    targets = [];
                    break;
                default:
                    return Fail("Nested assignment-join contains an unknown or malformed edge/terminator.", out reason);
            }
            outgoing.Add(block.Id, targets);
            foreach (string target in targets) predecessors[target].Add(block.Id);
        }

        if (predecessors[entry.Id].Count != 0 || predecessors[join.Id].Count != 3 ||
            !predecessors[join.Id].SetEquals(leaves.Select(block => block.Id)))
            return Fail("Nested assignment-join predecessor sets do not match all three assignment leaves.", out reason);
        string[] entryTargets = outgoing[entry.Id];
        string[] nestedTargets = outgoing[nested.Id];
        if (entryTargets.Length != 2 || nestedTargets.Length != 2 ||
            entryTargets.Count(target => target == nested.Id) != 1 ||
            entryTargets.Count(target => leaves.Any(leaf => leaf.Id == target)) != 1 ||
            nestedTargets.Any(target => !leaves.Any(leaf => leaf.Id == target)) ||
            nestedTargets.Distinct(StringComparer.Ordinal).Count() != 2 ||
            !predecessors[nested.Id].SetEquals([entry.Id]) ||
            leaves.Any(leaf => !predecessors[leaf.Id].SetEquals([entryTargets.Single(target => target != nested.Id) == leaf.Id
                ? entry.Id : nested.Id])))
            return Fail("Predicate edges must form one nested split with three distinct leaf-to-join paths.", out reason);

        if (outgoing.Values.Sum(targets => targets.Length) > 16)
            return Fail("Nested assignment-join exceeds its 16-edge hard cap.", out reason);
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string id)
        {
            if (!visiting.Add(id)) return false;
            if (!visited.Add(id)) { visiting.Remove(id); return true; }
            reachable.Add(id);
            foreach (string target in outgoing[id]) if (!Visit(target)) return false;
            visiting.Remove(id);
            return true;
        }
        if (!Visit(entry.Id) || reachable.Count != blocks.Count)
            return Fail("Nested assignment-join must be fully reachable and acyclic.", out reason);

        var dominators = blocks.Keys.ToDictionary(id => id,
            id => id == entry.Id ? new HashSet<string>([entry.Id], StringComparer.Ordinal) :
                new HashSet<string>(blocks.Keys, StringComparer.Ordinal), StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (string id in blocks.Keys.Where(id => id != entry.Id))
            {
                string[] preds = predecessors[id].ToArray();
                if (preds.Length == 0) return Fail("Reachable non-entry block has no predecessor.", out reason);
                var next = new HashSet<string>(dominators[preds[0]], StringComparer.Ordinal);
                foreach (string predecessor in preds.Skip(1)) next.IntersectWith(dominators[predecessor]);
                next.Add(id);
                if (!next.SetEquals(dominators[id])) { dominators[id] = next; changed = true; }
            }
        } while (changed);

        var definitionsByBlock = blocks.Keys.ToDictionary(id => id,
            _ => new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal), StringComparer.Ordinal);
        var allDefinitions = new HashSet<string>(StringComparer.Ordinal);
        var parameterOrdinals = new HashSet<int>();
        int instructionCount = 0;
        foreach (BehavioralBasicBlock block in function.Blocks.OrderBy(block => dominators[block.Id].Count))
        {
            var visible = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
            foreach (string dominator in dominators[block.Id].Where(id => id != block.Id))
                foreach (var definition in definitionsByBlock[dominator])
                    if (!visible.TryAdd(definition.Key, definition.Value))
                        return Fail("Nested CFG contains a duplicate SSA definition in dominating blocks.", out reason);

            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (++instructionCount > maxInstructions || string.IsNullOrWhiteSpace(instruction.Result) ||
                    !CanonicalType(instruction.Type) || instruction.Origin.Start < 0 || instruction.Origin.Length < 0 ||
                    !allDefinitions.Add(instruction.Result) || instruction.Operands.Any(operand => !visible.ContainsKey(operand)) ||
                    !SignatureValid(instruction, visible) || !InstructionMetadataValid(instruction, visible))
                    return Fail("Nested CFG instruction identity, dominance, signature, metadata, or budget is invalid.", out reason);
                if (instruction.Opcode == BehavioralOpcode.Argument)
                {
                    if (block.Id != entry.Id || instruction.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                        ordinal >= function.Parameters.Count || function.Parameters[ordinal] != instruction.Type ||
                        !parameterOrdinals.Add(ordinal))
                        return Fail("Only entry instructions may define complete unique parameters.", out reason);
                }
                else if (instruction.ArgumentOrdinal is not null)
                    return Fail("Only argument instructions may carry a parameter ordinal.", out reason);
                visible.Add(instruction.Result, instruction.Type);
                definitionsByBlock[block.Id].Add(instruction.Result, instruction.Type);
            }
            if (block.Id == entry.Id && !parameterOrdinals.SetEquals(Enumerable.Range(0, function.Parameters.Count)))
                return Fail("Entry parameter ordinals are incomplete.", out reason);
            if (block.Terminator.Kind == BehavioralTerminatorKind.ConditionalBranch &&
                (block.Terminator.Condition is not { } condition || !visible.TryGetValue(condition, out BehavioralScalarType? conditionType) ||
                 !conditionType.IsBoolean || conditionType.Width != 1))
                return Fail("Every branch predicate must be a visible canonical Boolean value.", out reason);
        }
        BehavioralBlockArgument joinArgument = function.BlockArguments[0];
        if (string.IsNullOrWhiteSpace(joinArgument.Id) || !CanonicalType(joinArgument.Type) ||
            !allDefinitions.Add(joinArgument.Id) ||
            !joinArgument.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(predecessors[join.Id]))
            return Fail("Join argument identity/type or predecessor-key set is invalid.", out reason);
        foreach (string predecessor in predecessors[join.Id])
        {
            string incoming = joinArgument.IncomingByPredecessor[predecessor];
            BehavioralScalarType? localType = null;
            bool found = dominators[predecessor].Any(dominator =>
                definitionsByBlock[dominator].TryGetValue(incoming, out localType));
            if (!found) return Fail("Each return-live local must have a typed value on every predecessor edge.", out reason);
            if (localType != joinArgument.Type)
                return Fail("Every incoming assignment must match the exact merge scalar type.", out reason);
        }
        return true;
    }

    private bool ValidateDirectBranchReturns(BehavioralScalarControlFlowFunction function, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(function.ExactSymbol) || !IsLowerHexSha256(function.SemanticTextSha256) ||
            function.Parameters.Count > 64 || function.Parameters.Any(parameter => !CanonicalType(parameter)) ||
            function.Blocks.Count is < 1 or > 64 || function.EntryBlock != "entry" || !CanonicalType(function.ReturnType))
            return Fail("Pure branch-return CFG identity, bounds, signature, or digest is invalid.", out reason);

        if (function.Blocks.Any(block => string.IsNullOrWhiteSpace(block.Id)) ||
            function.Blocks.Select(block => block.Id).Distinct(StringComparer.Ordinal).Count() != function.Blocks.Count)
            return Fail("Pure branch-return CFG block identities are empty or duplicated.", out reason);
        var blocks = function.Blocks.ToDictionary(block => block.Id, StringComparer.Ordinal);
        if (blocks.Count != function.Blocks.Count || !blocks.ContainsKey(function.EntryBlock))
            return Fail("Pure branch-return CFG must contain its unique entry block.", out reason);

        var globalDefinitions = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        var parameterOrdinals = new HashSet<int>();
        var visibleByBlock = new Dictionary<string, Dictionary<string, BehavioralScalarType>>(StringComparer.Ordinal);
        var definitionsByBlock = new Dictionary<string, Dictionary<string, BehavioralScalarType>>(StringComparer.Ordinal);
        int instructionCount = 0;

        // Validate the entry first regardless of serialized block order so its
        // parameter definitions are the only values visible to every branch.
        foreach (BehavioralBasicBlock block in function.Blocks.OrderByDescending(block => block.Id == function.EntryBlock))
        {
            var visible = block.Id == function.EntryBlock
                ? new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal)
                : new Dictionary<string, BehavioralScalarType>(
                    definitionsByBlock[function.EntryBlock], StringComparer.Ordinal);
            var localDefinitions = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
            foreach (BehavioralInstruction instruction in block.Instructions)
            {
                if (++instructionCount > maxInstructions || string.IsNullOrWhiteSpace(instruction.Result) ||
                    !CanonicalType(instruction.Type) || instruction.Origin.Start < 0 || instruction.Origin.Length < 0 ||
                    globalDefinitions.ContainsKey(instruction.Result) || instruction.Operands.Any(operand => !visible.ContainsKey(operand)) ||
                    !SignatureValid(instruction, visible) || !InstructionMetadataValid(instruction, visible))
                    return Fail("Branch-return instruction identity, dominance, signature, metadata, or budget is invalid.", out reason);

                if (instruction.Opcode == BehavioralOpcode.Argument)
                {
                    if (block.Id != function.EntryBlock || instruction.ArgumentOrdinal is not int ordinal || ordinal < 0 ||
                        ordinal >= function.Parameters.Count || function.Parameters[ordinal] != instruction.Type ||
                        !parameterOrdinals.Add(ordinal))
                        return Fail("Only entry instructions may define complete unique parameter ordinals.", out reason);
                }
                else if (instruction.ArgumentOrdinal is not null)
                    return Fail("Only argument instructions may carry a parameter ordinal.", out reason);

                globalDefinitions.Add(instruction.Result, instruction.Type);
                localDefinitions.Add(instruction.Result, instruction.Type);
                visible.Add(instruction.Result, instruction.Type);
            }
            if (block.Id == function.EntryBlock &&
                !parameterOrdinals.SetEquals(Enumerable.Range(0, function.Parameters.Count)))
                return Fail("Entry parameter ordinals are incomplete.", out reason);
            definitionsByBlock.Add(block.Id, localDefinitions);
            visibleByBlock.Add(block.Id, visible);
        }

        var outgoing = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        int edgeCount = 0;
        foreach (BehavioralBasicBlock block in function.Blocks)
        {
            var edges = new List<string>();
            BehavioralTerminator terminator = block.Terminator;
            switch (terminator.Kind)
            {
                case BehavioralTerminatorKind.Branch:
                    if (terminator.Condition is not null || terminator.TrueTarget is not { } target ||
                        terminator.FalseTarget is not null || terminator.ReturnValue is not null ||
                        !blocks.ContainsKey(target))
                        return Fail("Branch terminator must carry exactly one known target.", out reason);
                    edges.Add(target);
                    break;

                case BehavioralTerminatorKind.ConditionalBranch:
                    if (terminator.Condition is not { } condition || terminator.TrueTarget is not { } trueTarget ||
                        terminator.FalseTarget is not { } falseTarget || terminator.ReturnValue is not null ||
                        trueTarget == falseTarget || !blocks.ContainsKey(trueTarget) || !blocks.ContainsKey(falseTarget) ||
                        !visibleByBlock[block.Id].TryGetValue(condition, out BehavioralScalarType? predicate) ||
                        !predicate.IsBoolean || predicate.Width != 1)
                        return Fail("Conditional branch must have a defined Boolean predicate and two distinct known targets.", out reason);
                    edges.Add(trueTarget);
                    edges.Add(falseTarget);
                    break;

                case BehavioralTerminatorKind.Return:
                    if (terminator.Condition is not null || terminator.TrueTarget is not null ||
                        terminator.FalseTarget is not null || terminator.ReturnValue is not { } returnValue ||
                        !visibleByBlock[block.Id].TryGetValue(returnValue, out BehavioralScalarType? actualReturnType) ||
                        actualReturnType != function.ReturnType)
                        return Fail("Return terminator must return a visible value of the exact function return type.", out reason);
                    break;

                default:
                    return Fail("Unknown branch-return terminator kind.", out reason);
            }
            edgeCount += edges.Count;
            outgoing.Add(block.Id, edges);
        }
        if (edgeCount > 128)
            return Fail("Pure branch-return CFG exceeds the 128-edge budget.", out reason);

        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string blockId)
        {
            if (!visiting.Add(blockId)) return false;
            if (!visited.Add(blockId))
            {
                visiting.Remove(blockId);
                return true;
            }
            reachable.Add(blockId);
            foreach (string target in outgoing[blockId])
                if (!Visit(target)) return false;
            visiting.Remove(blockId);
            return true;
        }
        if (!Visit(function.EntryBlock) || reachable.Count != function.Blocks.Count)
            return Fail("Pure branch-return CFG must be fully reachable and acyclic.", out reason);

        return true;
    }

    public bool Validate(IReadOnlyList<BehavioralInstruction> instructions, BehavioralScalarType returnType,
        string returnValue, out string? reason)
    {
        reason = null;
        if (instructions.Count is < 1 || instructions.Count > maxInstructions || string.IsNullOrEmpty(returnValue))
            return Fail("Instruction/return budget or return identity is invalid.", out reason);
        var values = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (BehavioralInstruction instruction in instructions)
        {
            if (string.IsNullOrWhiteSpace(instruction.Result) || instruction.Type.Width is < 1 or > 64 ||
                !CanonicalType(instruction.Type) ||
                instruction.Origin.Start < 0 || instruction.Origin.Length < 0 || values.ContainsKey(instruction.Result))
                return Fail("Duplicate identity, invalid type width, or invalid origin.", out reason);
            if (instruction.Operands.Any(operand => !values.ContainsKey(operand)))
                return Fail("Operand is undefined or does not dominate its use.", out reason);
            if (!SignatureValid(instruction, values))
                return Fail("Opcode operand/result type signature is invalid.", out reason);
            if (instruction.Opcode == BehavioralOpcode.Constant)
            {
                if (instruction.ConstantBits is not { } bits || bits < 0 || bits >= (BigInteger.One << instruction.Type.Width))
                    return Fail("Constant bit pattern does not fit its declared width.", out reason);
            }
            else if (instruction.ConstantBits is not null)
                return Fail("Nonconstant instruction carries constant bits.", out reason);
            if (instruction.Opcode == BehavioralOpcode.Argument)
            {
                if (instruction.ArgumentOrdinal is not int ordinal || ordinal < 0)
                    return Fail("Argument ordinal is missing or negative.", out reason);
            }
            else if (instruction.ArgumentOrdinal is not null)
                return Fail("Nonargument instruction carries an argument ordinal.", out reason);
            if (instruction.Opcode == BehavioralOpcode.Convert)
            {
                if (instruction.ConversionKind is not { } conversion ||
                    !ConversionSignatureValid(instruction, values, conversion))
                    return Fail("Integral conversion source, target, or conversion kind is invalid.", out reason);
            }
            else if (instruction.ConversionKind is not null)
                return Fail("Nonconversion instruction carries conversion metadata.", out reason);
            values.Add(instruction.Result, instruction.Type);
        }
        if (!CanonicalType(returnType) || !values.TryGetValue(returnValue, out BehavioralScalarType? actual) || actual != returnType)
            return Fail("Return value is undefined or differs from the function return type.", out reason);
        return true;
    }

    private static bool CanonicalType(BehavioralScalarType type)
    {
        (int Width, bool Signed, bool Boolean)? expected = type.ClrType switch
        {
            "bool" or "global::System.Boolean" => (1, false, true),
            "sbyte" or "global::System.SByte" => (8, true, false),
            "byte" or "global::System.Byte" => (8, false, false),
            "short" or "global::System.Int16" => (16, true, false),
            "ushort" or "global::System.UInt16" => (16, false, false),
            "char" or "global::System.Char" => (16, false, false),
            "int" or "global::System.Int32" => (32, true, false),
            "uint" or "global::System.UInt32" => (32, false, false),
            "long" or "global::System.Int64" => (64, true, false),
            "ulong" or "global::System.UInt64" => (64, false, false),
            _ => null
        };
        return expected is { } shape && type.Width == shape.Width &&
            type.IsSigned == shape.Signed && type.IsBoolean == shape.Boolean;
    }

    private static bool IsLowerHexSha256(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool SignatureValid(BehavioralInstruction i, Dictionary<string, BehavioralScalarType> values)
    {
        bool Arity(int n) => i.Operands.Count == n;
        BehavioralScalarType Operand(int n) => values[i.Operands[n]];
        switch (i.Opcode)
        {
            case BehavioralOpcode.Argument: return Arity(0) && i.ConstantBits is null;
            case BehavioralOpcode.Constant: return Arity(0);
            case BehavioralOpcode.Copy: return Arity(1) && Operand(0) == i.Type;
            case BehavioralOpcode.Convert: return Arity(1) && !Operand(0).IsBoolean && !i.Type.IsBoolean;
            case BehavioralOpcode.Add: case BehavioralOpcode.Subtract: case BehavioralOpcode.Multiply:
            case BehavioralOpcode.BitwiseAnd: case BehavioralOpcode.BitwiseOr: case BehavioralOpcode.BitwiseXor:
                return Arity(2) && Operand(0) == Operand(1) && Operand(0) == i.Type && !i.Type.IsBoolean;
            case BehavioralOpcode.ShiftLeft: case BehavioralOpcode.ShiftRight:
                return Arity(2) && (i.Type.Width is 32 or 64) && Operand(0) == i.Type &&
                    Operand(1) is { Width: 32, IsSigned: true, IsBoolean: false } count &&
                    count.ClrType is "int" or "global::System.Int32" && !i.Type.IsBoolean;
            case BehavioralOpcode.Equal: case BehavioralOpcode.NotEqual:
                return Arity(2) && Operand(0) == Operand(1) && i.Type.IsBoolean && i.Type.Width == 1;
            case BehavioralOpcode.LessThan: case BehavioralOpcode.LessThanOrEqual:
            case BehavioralOpcode.GreaterThan: case BehavioralOpcode.GreaterThanOrEqual:
                return Arity(2) && Operand(0) == Operand(1) && !Operand(0).IsBoolean && i.Type.IsBoolean && i.Type.Width == 1;
            case BehavioralOpcode.UnaryPlus: case BehavioralOpcode.Negate: case BehavioralOpcode.OnesComplement:
                return Arity(1) && Operand(0) == i.Type && !i.Type.IsBoolean;
            case BehavioralOpcode.LogicalNot:
                return Arity(1) && Operand(0).IsBoolean && i.Type.IsBoolean && i.Type.Width == 1;
            case BehavioralOpcode.Select:
                return Arity(3) && Operand(0).IsBoolean && Operand(0).Width == 1 &&
                    Operand(1) == Operand(2) && Operand(1) == i.Type;
            default: return false;
        }
    }

    private static bool InstructionMetadataValid(BehavioralInstruction instruction,
        Dictionary<string, BehavioralScalarType> values)
    {
        if (instruction.Opcode == BehavioralOpcode.Constant)
        {
            if (instruction.ConstantBits is not { } bits || bits < 0 || bits >= (BigInteger.One << instruction.Type.Width))
                return false;
        }
        else if (instruction.ConstantBits is not null)
            return false;

        if (instruction.Opcode == BehavioralOpcode.Argument)
        {
            if (instruction.ArgumentOrdinal is not int ordinal || ordinal < 0) return false;
        }
        else if (instruction.ArgumentOrdinal is not null)
            return false;

        if (instruction.Opcode == BehavioralOpcode.Convert)
            return instruction.ConversionKind is { } conversion && ConversionSignatureValid(instruction, values, conversion);
        return instruction.ConversionKind is null;
    }

    private static bool ConversionSignatureValid(BehavioralInstruction instruction,
        Dictionary<string, BehavioralScalarType> values, BehavioralConversionKind kind)
    {
        if (instruction.Operands.Count != 1 || !values.TryGetValue(instruction.Operands[0], out BehavioralScalarType? source) ||
            source.IsBoolean || instruction.Type.IsBoolean)
            return false;
        BehavioralConversionKind expected = instruction.Type.Width > source.Width
            ? source.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend
            : instruction.Type.Width < source.Width
                ? BehavioralConversionKind.Truncate
                : BehavioralConversionKind.Reinterpret;
        return kind == expected;
    }

    private static bool Fail(string message, out string? reason) { reason = message; return false; }
}
