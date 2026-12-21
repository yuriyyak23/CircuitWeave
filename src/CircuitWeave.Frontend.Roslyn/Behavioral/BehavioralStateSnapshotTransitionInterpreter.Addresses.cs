namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    /// <summary>Re-establish address safety from the executable SSA, including restored payloads.
    /// Each fact is a superset of the bits which can be one. No path predicates are assumed.</summary>
    internal static void CheckTransactionAddresses(BehavioralFunctionBoundary function, CancellationToken token)
    {
        Dictionary<string, BehavioralScalarType> types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        Dictionary<string, ulong> constants = new Dictionary<string, ulong>(StringComparer.Ordinal);
        Dictionary<string, uint> masks = new Dictionary<string, uint>(StringComparer.Ordinal);
        Dictionary<string, List<string>> dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Dictionary<string, (bool And, string[] Inputs)> equations = new Dictionary<string, (bool And, string[] Inputs)>(StringComparer.Ordinal);
        Queue<string> pending = new Queue<string>();
        HashSet<string> queued = new HashSet<string>(StringComparer.Ordinal);
        void Schedule(string id)
        {
            if (queued.Add(id)) pending.Enqueue(id);
        }
        void Equation(string id, bool and, string[] inputs)
        {
            if (inputs.Length == 0) throw new InvalidDataException("Empty address SSA definition.");
            equations.Add(id, (and, inputs));
            foreach (string input in inputs)
            {
                if (!dependents.TryGetValue(input, out List<string>? users)) dependents.Add(input, users = []);
                users.Add(id);
            }
            Schedule(id);
        }

        foreach (BehavioralReadState? read in function.StateCommits.SelectMany(c => c.Reads))
        {
            types.Add(read.Value, read.Type);
            if (read.Type is { Width: 32, IsSigned: true }) masks.Add(read.Value, uint.MaxValue);
        }
        foreach (BehavioralBlockArgument phi in function.Body.BlockArguments)
        {
            types.Add(phi.Id, phi.Type);
            if (phi.Type is { Width: 32, IsSigned: true })
                Equation(phi.Id, false, [.. phi.IncomingByPredecessor.Values]);
        }
        Dictionary<string, BehavioralMemoryRegionTarget> targets = function.MemoryTargets.ToDictionary(t => t.Id, StringComparer.Ordinal);
        foreach (BehavioralMemoryReadOperation read in function.MemoryOperations.OfType<BehavioralMemoryReadOperation>())
            types.Add(read.ResultValueId, targets[read.TargetId].ElementType);
        foreach (BehavioralFunctionBodyBlock block in function.Body.Blocks)
        foreach (BehavioralInstruction? instruction in block.Instructions.OrderBy(i => i.EffectOrder))
        {
            token.ThrowIfCancellationRequested();
            string id = instruction.Result;
            types.Add(id, instruction.Type);
                IReadOnlyList<string> operands = instruction.Operands;
            // Use the same wrap, conversion and shift semantics as reference execution for
            // folded source masks such as (1 << 3) - 1, including their older checkpoints.
            if (instruction.Opcode == BehavioralOpcode.Constant && instruction.ConstantBits is { } bits &&
                bits >= 0 && bits <= Mask(instruction.Type.Width))
                constants.Add(id, (ulong)bits);
            else if (operands.Count != 0 && instruction.Opcode != BehavioralOpcode.RomRead &&
                operands.All(constants.ContainsKey))
                constants.Add(id, EvaluateOperation(instruction, i => constants[operands[i]], types));

            if (instruction.Type is not { Width: 32, IsSigned: true }) continue;
            if (constants.TryGetValue(id, out ulong constant)) masks.Add(id, (uint)constant);
            else if (instruction.Opcode == BehavioralOpcode.BitwiseAnd && operands.Count == 2)
                Equation(id, true, [.. operands]);
            else if (instruction.Opcode is BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor && operands.Count == 2)
                Equation(id, false, [.. operands]);
            else if (instruction.Opcode is BehavioralOpcode.Copy or BehavioralOpcode.UnaryPlus && operands.Count == 1)
                Equation(id, false, [operands[0]]);
            else masks.Add(id, uint.MaxValue);
        }

        // Solve by increasing bit sets. A phi can be seeded by its preheader before
        // the latch is known. Any unseeded component remains unavailable and is refused.
        int budget = 2_000_000;
        while (pending.TryDequeue(out string? id))
        {
            token.ThrowIfCancellationRequested();
            queued.Remove(id);
            (bool and, string[]? inputs) = equations[id];
            budget -= inputs.Length;
            if (budget < 0) throw new InvalidDataException("Address SSA exceeded its analysis budget.");
            uint value = and ? uint.MaxValue : 0;
            bool available = false;
            foreach (string input in inputs)
            {
                if (!masks.TryGetValue(input, out uint bits))
                {
                    if (and) { available = false; break; }
                    continue;
                }
                available = true;
                value = and ? value & bits : value | bits;
            }
            if (!available || masks.TryGetValue(id, out uint old) && value == old) continue;
            masks[id] = value;
            if (dependents.TryGetValue(id, out List<string>? users))
                foreach (string user in users) Schedule(user);
        }
        if (dependents.Keys.Any(input => !masks.ContainsKey(input)))
            throw new InvalidDataException("Unresolved transaction address SSA input.");
        RamLoopBound? root = null;
        Dictionary<string, HashSet<string>> excluded = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        Dictionary<string, BehavioralBlockArgument>? arguments = null;
        bool IsInduction(string block, string id, int length)
        {
            root ??= TransactionLoopBound.Derive(function, string.Empty, null);
            return root.AllLoops().Any(loop => MatchesCounter(loop, block, id, length));
        }
        bool MatchesCounter(RamLoopBound loop, string block, string id, int length)
        {
            if ((loop.Induction?.RequiredElements(loop.Phases.Length) ?? loop.MaximumIterations) > length) return false;
            arguments ??= function.Body.BlockArguments.ToDictionary(p => p.Id, StringComparer.Ordinal);
            if (!excluded.TryGetValue(loop.Header, out HashSet<string>? forbidden))
            {
                // Remove the true edge. All blocks still reachable may see the final i == bound.
                excluded.Add(loop.Header, forbidden = new(StringComparer.Ordinal));
                Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
                Stack<string> pending = new Stack<string>();
                pending.Push(loop.Entry);
                while (pending.TryPop(out string? current))
                {
                    if (!forbidden.Add(current)) continue;
                    RamControlPhase p = phases[current];
                    if (p.Block != loop.Header && p.TrueTarget is { } yes) pending.Push(yes);
                    if (p.FalseTarget is { } no) pending.Push(no);
                }
            }
            if (forbidden.Contains(block)) return false;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            bool CopyOfInduction(string location, string value)
            {
                if (location == loop.Header) return value == loop.InductionPhi;
                if (forbidden.Contains(location) || !arguments.TryGetValue(value, out BehavioralBlockArgument? phi) ||
                    phi.BlockId != location || phi.IncomingByPredecessor.Count == 0) return false;
                return !seen.Add(value) || phi.IncomingByPredecessor.All(p => CopyOfInduction(p.Key, p.Value));
            }
            return CopyOfInduction(block, id);
        }
        foreach (BehavioralMemoryOperation effect in function.MemoryOperations)
        {
            BehavioralMemoryRegionTarget target = targets[effect.TargetId];
            if (!masks.TryGetValue(effect.IndexValueId, out uint upper) || target.ElementOffset != 0 ||
                target.ElementCount <= 0 || upper >= target.ElementCount && !IsInduction(effect.BlockId, effect.IndexValueId, target.ElementCount))
                throw new InvalidDataException("Transaction index is not proven within its logical bank.");
        }
    }
}
