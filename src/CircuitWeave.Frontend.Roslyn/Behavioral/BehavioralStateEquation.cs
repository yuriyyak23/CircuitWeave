namespace CircuitWeave.Frontend.Roslyn.Behavioral;

// The pure SSA value graph supplies mutually exclusive return sites for one edge commit.
internal static class BehavioralStateEquation
{
    // Typed target binding is diagnostic-only. It enriches the existing exact-name
    // compatibility binder without changing source admission or the clocked profile.
    internal static BehavioralFunctionBoundary? Bind(BehavioralFunctionBoundary function,
        string[] parameters, IReadOnlyList<BehavioralStateTarget> targets, string destination)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (targets.Count == 0 || targets.Any(target => target is null ||
                string.IsNullOrWhiteSpace(target.Id) || target.Type is null || target.CurrentVersion < 0) ||
            targets.Select(target => target.Id).Distinct(StringComparer.Ordinal).Count() != targets.Count)
            return null;
        BehavioralStateTarget? target = targets.SingleOrDefault(item =>
            StringComparer.Ordinal.Equals(item.Id, destination));
        if (target is null || target.CurrentVersion == int.MaxValue) return null;
        Dictionary<string, BehavioralStateTarget> targetsById = targets.ToDictionary(item => item.Id,
            StringComparer.Ordinal);
        var bound = Bind(function, parameters, targets.Select(item => item.Id)
            .ToHashSet(StringComparer.Ordinal), destination);
        if (bound?.StateEffects is not { } effects || effects.Write.Type != target.Type) return null;
        var typedReads = new List<BehavioralReadState>(effects.Reads.Count);
        foreach (BehavioralReadState read in effects.Reads)
        {
            if (!targetsById.TryGetValue(read.State, out BehavioralStateTarget? readTarget) ||
                read.Type != readTarget.Type) return null;
            typedReads.Add(read with { Version = readTarget.CurrentVersion });
        }
        var advanced = effects with
        {
            Reads = Array.AsReadOnly(typedReads.ToArray()),
            Write = effects.Write with { Version = target.NextVersion },
            Target = target
        };
        return bound with { StateCommits = Array.AsReadOnly(new[] { advanced }) };
    }

    internal static BehavioralFunctionBoundary? Bind(BehavioralFunctionBoundary function,
        string[] parameters, IReadOnlySet<string> states, string destination)
    {
        if (function.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure ||
            function.Results is not [var result] || parameters.Length != function.Parameters.Count ||
            !states.Contains(destination) || function.Selectors.Count == 0) return null;
        int target = Array.IndexOf(parameters, destination);
        if (target < 0 || function.Parameters[target].Type != result.Type) return null;
        var reads = new List<BehavioralReadState>();
        foreach (var block in function.Body.Blocks)
        {
            foreach (var instruction in block.Instructions)
            {
                if (instruction.Opcode != BehavioralOpcode.Argument) continue;
                if (instruction.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)parameters.Length ||
                    instruction.Type != function.Parameters[ordinal].Type) return null;
                if (states.Contains(parameters[ordinal]))
                    reads.Add(new(parameters[ordinal], 0, instruction.Result, instruction.Type, instruction.Origin));
            }
            if (block.TerminatorKind != BehavioralTerminatorKind.Return) continue;
            if (block.ReturnValues is not [var value] || function.Selectors.Count(s =>
                s.ResultOrdinal == 0 && s.BlockId == (function.Body.Blocks.Count == 1 ? null : block.Id) &&
                s.Value == value) != 1) return null;
        }
        if (function.Selectors.Count != function.Body.Blocks.Count(b =>
            b.TerminatorKind == BehavioralTerminatorKind.Return)) return null;
        return function with
        {
            Body = function.Body with { EffectStatus = BehavioralFunctionEffectStatus.ExplicitStateTransition },
            StateCommits = [new(reads.AsReadOnly(), new(destination, 1, result.Type,
                Array.AsReadOnly(function.Selectors.ToArray())))]
        };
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
        var definitions = block.Instructions.ToDictionary(i => i.Result, StringComparer.Ordinal);
        var effects = new List<BehavioralStateEffects>();
        for (int i = 0; i < values.Results.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var result = values.Results[i];
            var selector = values.Selectors[i];
            if (result.Ordinal != i || selector.ResultOrdinal != i || selector.BlockId is not null ||
                selector.Value != block.ReturnValues[i] || values.Parameters[dataCount + i].Type != result.Type ||
                !definitions.TryGetValue(selector.Value, out var output) || output.Type != result.Type)
                throw new InvalidDataException("State result and current-state formal have different signatures.");
            var pending = new Stack<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var reads = new List<BehavioralReadState>();
            pending.Push(selector.Value);
            while (pending.TryPop(out var id))
            {
                if (!seen.Add(id)) continue;
                if (!definitions.TryGetValue(id, out var value))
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
}
