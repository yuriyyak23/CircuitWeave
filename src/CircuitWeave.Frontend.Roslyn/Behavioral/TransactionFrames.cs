namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Validate the same edge-local values for reference execution and physical lowering.
/// The predecessor frames are immutable after their block has been visited.</summary>
internal static class TransactionFrames
{
    internal static Dictionary<string, TransactionBlockOrder> Validate(BehavioralFunctionBoundary boundary,
        Dictionary<string, HashSet<string>> predecessors, CancellationToken token)
    {
        if (boundary.Body.EffectStatus != BehavioralFunctionEffectStatus.ExplicitStateTransition ||
            boundary.StateTargets.Count != boundary.StateCommits.Count || boundary.StateTargets.Count > 32 ||
            boundary.Results is not [{ Ordinal: 0, Type: var resultType }] ||
            resultType is not ({ Width: 8, IsSigned: false } or { Width: 32, IsSigned: true }) ||
            boundary.Selectors is not [{ ResultOrdinal: 0 } selector])
            throw new InvalidDataException("Expected a single byte or int result and explicit transaction memory effects.");
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < boundary.StateTargets.Count; i++)
        {
            BehavioralStateTarget target = boundary.StateTargets[i];
            BehavioralStateEffects commit = boundary.StateCommits[i];
            if (!ids.Add(target.Id) || target.CurrentVersion != 0 || target.InitialBits is not { } initial ||
                target.Type is not ({ Width: 8, IsSigned: false } or { Width: 32, IsSigned: true }) ||
                initial >= 1UL << target.Type.Width || commit.Target != target ||
                commit.Reads is not [var read] || read.State != target.Id || read.Type != target.Type ||
                read.Version != 0 || read.EffectOrder is not null ||
                commit.Write.State != target.Id || commit.Write.Type != target.Type || commit.Write.Version != 1 ||
                commit.Write.Incoming is not [var exit] || exit.BlockId != selector.BlockId ||
                exit.ResultOrdinal != i || exit.EffectOrder is not null)
                throw new InvalidDataException("Invalid persistent receiver read or commit.");
        }
        Dictionary<string, BehavioralMemoryRegionTarget> targets = boundary.MemoryTargets.ToDictionary(t => t.Id, StringComparer.Ordinal);
        if (targets.Values.Any(t => string.IsNullOrWhiteSpace(t.BackingRegionId) ||
                t.ElementOffset != 0 || !RamAllocationPlan.SupportsBankDepth(t.ElementCount) || t.InitialElements.IsDefault ||
                t.InitialElements.Length != t.ElementCount || t.InitialElements.Any(v => v > byte.MaxValue) ||
                !BehavioralScalarTypeRules.IsCanonical(t.ElementType) || t.ElementType is not { Width: 8, IsSigned: false }) ||
            targets.Values.Select(t => t.BackingRegionId).Distinct(StringComparer.Ordinal).Count() != targets.Count)
            throw new InvalidDataException("Cyclic banks require independent bounded byte images.");
        HashSet<(string, string)> pairs = boundary.MemoryTargets.SelectMany((left, i) => boundary.MemoryTargets.Skip(i + 1)
            .Select(right => (left.Id, right.Id))).ToHashSet();
        foreach (BehavioralMemoryAliasProof proof in boundary.MemoryAliasProofs)
            if (proof.Disposition != BehavioralMemoryAliasDisposition.ProvenDisjoint ||
                !pairs.Remove((proof.LeftTargetId, proof.RightTargetId)) &&
                !pairs.Remove((proof.RightTargetId, proof.LeftTargetId)))
                throw new InvalidDataException("Unexpected or repeated disjoint bank proof.");
        if (pairs.Count != 0) throw new InvalidDataException("Missing disjoint bank proof.");

        HashSet<string> definitions = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, Dictionary<string, BehavioralScalarType>> frames = new Dictionary<string, Dictionary<string, BehavioralScalarType>>(StringComparer.Ordinal);
        Dictionary<string, TransactionBlockOrder> orders = new Dictionary<string, TransactionBlockOrder>(StringComparer.Ordinal);
        ILookup<string, BehavioralMemoryOperation> memory = boundary.MemoryOperations.ToLookup(e => e.BlockId, StringComparer.Ordinal);
        ILookup<string, BehavioralBlockArgument> arguments = boundary.Body.BlockArguments.ToLookup(p => p.BlockId, StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in boundary.Body.Blocks)
        {
            token.ThrowIfCancellationRequested();
            Dictionary<string, BehavioralScalarType> frame = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
            void Define(string id, BehavioralScalarType type)
            {
                if (string.IsNullOrWhiteSpace(id) || !definitions.Add(id) || !BehavioralScalarTypeRules.IsCanonical(type))
                    throw new InvalidDataException("Duplicate or malformed transaction SSA definition.");
                frame.Add(id, type);
            }
            BehavioralScalarType TypeOf(string id) => frame.TryGetValue(id, out BehavioralScalarType? type) ? type :
                throw new InvalidDataException("Value unavailable at its transaction effect position.");
            if (block.Id == boundary.Body.EntryBlock)
                foreach (BehavioralStateEffects commit in boundary.StateCommits) Define(commit.Reads[0].Value, commit.Reads[0].Type);
            foreach (BehavioralBlockArgument? phi in arguments[block.Id]) Define(phi.Id, phi.Type);
            TransactionBlockOrder order = TransactionBlockOrder.Create(block, memory[block.Id]);
            orders.Add(block.Id, order);
            foreach (int position in order.Positions)
            {
                if (order.Instructions.TryGetValue(position, out BehavioralInstruction? instruction))
                {
                    if (!BehavioralScalarTypeRules.IsCanonical(instruction.Type) ||
                        instruction.Opcode == BehavioralOpcode.Constant &&
                            (instruction.ConstantBits is not { } bits || bits < 0 ||
                             bits >= (System.Numerics.BigInteger.One << instruction.Type.Width)) ||
                        !BehavioralScalarOperationRules.IsExecutableInstruction(instruction,
                            instruction.Operands.Select(TypeOf).ToArray()) ||
                        instruction.Opcode == BehavioralOpcode.Argument &&
                            (instruction.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)boundary.Parameters.Count ||
                             boundary.Parameters[ordinal].Type != instruction.Type))
                        throw new InvalidDataException("Invalid transaction instruction signature or argument.");
                    Define(instruction.Result, instruction.Type);
                    continue;
                }
                BehavioralMemoryOperation effect = order.Effects[position];
                BehavioralMemoryRegionTarget target = targets[effect.TargetId];
                if (TypeOf(effect.IndexValueId) is not { Width: 32, IsSigned: true })
                    throw new InvalidDataException("Transaction index must be a signed int.");
                switch (effect)
                {
                    case BehavioralMemoryReadOperation read when
                        read.GuardValueId is null && read.HoldValueId is null ||
                        read.GuardValueId is { } guard && TypeOf(guard).IsBoolean &&
                        read.HoldValueId is { } hold && TypeOf(hold) == target.ElementType:
                        Define(read.ResultValueId, target.ElementType);
                        break;
                    case BehavioralMemoryWriteOperation write when TypeOf(write.ValueId) == target.ElementType &&
                        (write.GuardValueId is null || TypeOf(write.GuardValueId).IsBoolean):
                        break;
                    default:
                        throw new InvalidDataException("Expected a typed transaction effect guarded by its CFG block.");
                }
            }
            if (block.TerminatorKind == BehavioralTerminatorKind.ConditionalBranch &&
                (block.Condition is null || !TypeOf(block.Condition).IsBoolean) ||
                block.TerminatorKind == BehavioralTerminatorKind.Return &&
                (block.ReturnValues is not [var result] || selector.BlockId != block.Id ||
                 selector.Value != result || TypeOf(result) != resultType))
                throw new InvalidDataException("Invalid transaction predicate or return value.");
            if (block.TerminatorKind == BehavioralTerminatorKind.Return &&
                boundary.StateCommits.Any(c => TypeOf(c.Write.Incoming[0].Value) != c.Write.Type))
                throw new InvalidDataException("Receiver commit type differs from its exit value.");
            frames.Add(block.Id, frame);
        }

        foreach (BehavioralBlockArgument phi in boundary.Body.BlockArguments)
        {
            if (!predecessors.TryGetValue(phi.BlockId, out HashSet<string>? incoming) || incoming.Count == 0 ||
                !incoming.SetEquals(phi.IncomingByPredecessor.Keys) ||
                phi.IncomingByPredecessor.Any(input =>
                    !frames[input.Key].TryGetValue(input.Value, out BehavioralScalarType? type) || type != phi.Type))
                throw new InvalidDataException("Typed SSA phi must bind each exact predecessor exit frame.");
        }
        return orders;
    }
}
