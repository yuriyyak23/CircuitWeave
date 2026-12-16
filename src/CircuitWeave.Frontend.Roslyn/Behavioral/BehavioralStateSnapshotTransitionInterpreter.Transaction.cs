using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    // This entry consumes the source-admitted transaction boundary. The straight-line
    // snapshot API retains its own acyclic admission and atomic commit contract.
    internal static IRamTransactionState StartTransaction(BehavioralFunctionBoundary boundary,
        string pin, int maximum, CancellationToken token)
    {
        if (boundary is null) throw new InvalidDataException("Missing transaction BIR.");
        TransactionMemoryVersions.Check(boundary, token);
        if (boundary is null || pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower) ||
            maximum is < 2 or > 65536 || boundary.Body?.Blocks is not { Count: >= 2 and <= 64 } ||
            boundary.Parameters is null || boundary.MemoryTargets is not { Count: >= 1 and <= 4 } ||
            boundary.Body.BlockArguments is null)
            throw new InvalidDataException("Expected a pinned bounded transaction boundary.");
        var definitions = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        foreach (var phi in boundary.Body.BlockArguments)
            if (phi is null || phi.Type is null || !definitions.TryAdd(phi.Id, phi.Type))
                throw new InvalidDataException("Duplicate or malformed cyclic SSA phi.");
        foreach (var block in boundary.Body.Blocks)
        foreach (var instruction in block.Instructions)
            if (instruction is null || instruction.Type is null || !definitions.TryAdd(instruction.Result, instruction.Type))
                throw new InvalidDataException("Duplicate or malformed cyclic SSA definition.");
        var memoryTargets = boundary.MemoryTargets.ToDictionary(target => target.Id, StringComparer.Ordinal);
        if (memoryTargets.Count != boundary.MemoryTargets.Count)
            throw new InvalidDataException("Duplicate logical memory identity.");
        var targets = boundary.MemoryTargets.ToArray();
        if (targets.Any(target => string.IsNullOrWhiteSpace(target.BackingRegionId) ||
            target.ElementOffset != 0 || target.ElementCount <= 0) ||
            targets.Select(target => target.BackingRegionId).Distinct(StringComparer.Ordinal).Count() != targets.Length)
            throw new InvalidDataException("Cyclic transaction banks must own distinct bounded backing objects.");
        var requiredAliases = targets.SelectMany((left, index) => targets.Skip(index + 1)
            .Select(right => (left.Id, right.Id))).ToHashSet();
        if (boundary.MemoryAliasProofs.Count != requiredAliases.Count ||
            boundary.MemoryAliasProofs.Any(proof => proof.Disposition != BehavioralMemoryAliasDisposition.ProvenDisjoint ||
                !memoryTargets.ContainsKey(proof.LeftTargetId) || !memoryTargets.ContainsKey(proof.RightTargetId) ||
                !requiredAliases.Contains((proof.LeftTargetId, proof.RightTargetId)) &&
                !requiredAliases.Contains((proof.RightTargetId, proof.LeftTargetId))))
            throw new InvalidDataException("Cyclic transaction requires explicit disjoint logical bank proofs.");
        var memory = boundary.MemoryOperations.ToLookup(e => e.BlockId, StringComparer.Ordinal);
        var blocks = boundary.Body.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var orders = blocks.Values.ToDictionary(block => block.Id,
            block => TransactionBlockOrder.Create(block, memory[block.Id]), StringComparer.Ordinal);
        foreach (var block in boundary.Body.Blocks)
        {
            var order = orders[block.Id];
            var predecessors = boundary.Body.Blocks.Where(candidate =>
                candidate.TrueTarget == block.Id || candidate.FalseTarget == block.Id)
                .Select(candidate => candidate.Id).ToHashSet(StringComparer.Ordinal);
            var local = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
            foreach (var phi in boundary.Body.BlockArguments.Where(phi => phi.BlockId == block.Id))
            {
                if (phi.IncomingByPredecessor.Count != predecessors.Count ||
                    !predecessors.SetEquals(phi.IncomingByPredecessor.Keys))
                    throw new InvalidDataException("SSA phi must cover exactly the CFG predecessors.");
                foreach (var input in phi.IncomingByPredecessor)
                {
                    var predOrder = orders[input.Key];
                    var predBlock = blocks[input.Key];
                    var exitTypes = predOrder.Positions.Aggregate(
                        new Dictionary<string, BehavioralScalarType>(
                            boundary.Body.BlockArguments.Where(argument => argument.BlockId == predBlock.Id)
                                .ToDictionary(argument => argument.Id, argument => argument.Type, StringComparer.Ordinal),
                            StringComparer.Ordinal),
                        (frame, position) =>
                        {
                            if (predOrder.Instructions.TryGetValue(position, out var definition))
                                frame.Add(definition.Result, definition.Type);
                            else if (predOrder.Effects[position] is BehavioralMemoryReadOperation read)
                                frame.Add(read.ResultValueId, memoryTargets[read.TargetId].ElementType);
                            return frame;
                        });
                    if (!exitTypes.TryGetValue(input.Value, out var inputType) || inputType != phi.Type)
                        throw new InvalidDataException("Typed SSA phi input has an incompatible definition.");
                }
            }
            var phiIds = boundary.Body.BlockArguments.Where(phi => phi.BlockId == block.Id)
                .Select(phi => phi.Id).ToHashSet(StringComparer.Ordinal);
            foreach (int position in order.Positions)
            {
                if (order.Instructions.TryGetValue(position, out var instruction))
                {
                    if (instruction.Opcode == BehavioralOpcode.Argument)
                    {
                        int ordinal = instruction.ArgumentOrdinal ?? -1;
                        if ((uint)ordinal >= (uint)boundary.Parameters.Count ||
                            boundary.Parameters[ordinal].Ordinal != ordinal ||
                            boundary.Parameters[ordinal].Type != instruction.Type || instruction.Operands.Count != 0)
                            throw new InvalidDataException("Transaction argument differs from its typed parameter.");
                        local.Add(instruction.Result, instruction.Type);
                    }
                    else
                    {
                        foreach (string operand in instruction.Operands)
                            if (!local.ContainsKey(operand) && !phiIds.Contains(operand))
                                throw new InvalidDataException("Cyclic instruction reads a value unavailable in its block frame.");
                        local.Add(instruction.Result, instruction.Type);
                    }
                    continue;
                }
                var effect = order.Effects[position];
                if (!memoryTargets.TryGetValue(effect.TargetId, out var target) ||
                    effect.IndexValueId is null ||
                    !local.TryGetValue(effect.IndexValueId, out var indexType) &&
                    !phiIds.Contains(effect.IndexValueId) ||
                    definitions.GetValueOrDefault(effect.IndexValueId) is not { Width: 32, IsSigned: true })
                    throw new InvalidDataException("Memory effect index is not a signed 32-bit SSA value.");
                foreach (string id in effect is BehavioralMemoryWriteOperation write
                             ? [write.ValueId] : [])
                    if ((!local.ContainsKey(id) && !phiIds.Contains(id)) ||
                        definitions.GetValueOrDefault(id) != target.ElementType)
                        throw new InvalidDataException("Memory write value does not match its element type.");
                if (effect is BehavioralMemoryReadOperation read &&
                    (local.ContainsKey(read.ResultValueId) || !definitions.TryAdd(read.ResultValueId, target.ElementType)))
                    throw new InvalidDataException("Memory read SSA definition is duplicated.");
                if (effect is BehavioralMemoryReadOperation readDefinition)
                    local.Add(readDefinition.ResultValueId, target.ElementType);
                if (effect is BehavioralMemoryReadOperation { GuardValueId: not null } or
                    BehavioralMemoryReadOperation { HoldValueId: not null } or
                    BehavioralMemoryWriteOperation { GuardValueId: not null })
                    throw new InvalidDataException("Cyclic memory guards must be explicit CFG branches.");
            }
        }
        var program = new TransactionProgram(boundary, TransactionLoopBound.Derive(boundary, pin, maximum), blocks,
            orders,
            boundary.Body.BlockArguments.ToLookup(p => p.BlockId, StringComparer.Ordinal),
            boundary.MemoryPhis.ToDictionary(p => (p.BlockId, p.TargetId)),
            boundary.MemoryBlockVersions.ToDictionary(v => (v.BlockId, v.TargetId)),
            boundary.MemoryTargets.ToImmutableDictionary(t => t.Id,
                t => new RamBankSnapshot(t.CurrentVersion, 0,
                    t.InitialElements.Select(element => checked((byte)element)).ToImmutableArray()),
                StringComparer.Ordinal));
        return program.Reset();
    }

    private sealed record TransactionProgram(BehavioralFunctionBoundary Boundary, RamLoopBound Bound,
        Dictionary<string, BehavioralFunctionBodyBlock> Blocks, Dictionary<string, TransactionBlockOrder> Orders,
        ILookup<string, BehavioralBlockArgument> Arguments,
        Dictionary<(string, string), BehavioralMemoryPhi> Phis,
        Dictionary<(string, string), BehavioralMemoryBlockVersion> Versions,
        ImmutableDictionary<string, RamBankSnapshot> Initial)
    {
        internal TransactionState Reset() => new(this, null, 0, false, 0, Initial, [], null, null);
    }

    private sealed record TransactionState(TransactionProgram Program, string? NextBlock, int EnabledEdges,
        bool OutValid, byte Result, ImmutableDictionary<string, RamBankSnapshot> Banks,
        ImmutableArray<ulong> Inputs, string? Predecessor, Dictionary<string, ulong>? Previous) : IRamTransactionState
    {
        public RamLoopBound LoopBound => Program.Bound;
        public string BirSha256 => LoopBound.BirSha256;
        public int MaximumEnabledEdges => LoopBound.MaximumEnabledEdges;

        public IRamTransactionState RisingEdge(bool reset, bool enable, ReadOnlySpan<ulong> inputs,
            CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (reset) return Program.Reset();
            if (!enable) return this;
            var boundary = Program.Boundary;
            var banks = Banks.ToBuilder();
            if (NextBlock is null)
            {
                if (inputs.Length != boundary.Parameters.Count)
                    throw new ArgumentException("Expected one input per scalar BIR parameter.", nameof(inputs));
                var sampled = inputs.ToImmutableArray();
                foreach (var p in boundary.Parameters)
                    if (!FitsWidth(sampled[p.Ordinal], p.Type.Width))
                        throw new ArgumentException("RAM launch input exceeds its scalar width.", nameof(inputs));
                // SSA names restart at entry. Bank contents survive successive transactions.
                foreach (var t in boundary.MemoryTargets)
                    banks[t.Id] = banks[t.Id] with { SsaVersion = t.CurrentVersion };
                return new TransactionState(Program, boundary.Body.EntryBlock, 1, false, Result,
                    banks.ToImmutable(), sampled, null, null);
            }

            if (EnabledEdges >= MaximumEnabledEdges)
                throw new InvalidDataException("Transaction exceeded its enabled-edge budget.");
            var block = Program.Blocks[NextBlock];
            var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
            var types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
            void Define(string id, BehavioralScalarType type, ulong bits)
            {
                if (!FitsWidth(bits, type.Width) || !values.TryAdd(id, bits))
                    throw new InvalidDataException("Invalid transaction SSA definition.");
                types.Add(id, type);
            }
            ulong Read(string id) => values.TryGetValue(id, out var bits) ? bits :
                throw new InvalidDataException("Unavailable block-local SSA value.");

            // Parallel copies read only the previous frame, including on the backedge.
            foreach (var phi in Program.Arguments[block.Id])
            {
                if (Predecessor is null || Previous is null ||
                    !phi.IncomingByPredecessor.TryGetValue(Predecessor, out var incoming) ||
                    !Previous.TryGetValue(incoming, out var value))
                    throw new InvalidDataException("Missing transaction phi input.");
                Define(phi.Id, phi.Type, value);
            }
            foreach (var t in boundary.MemoryTargets)
            {
                var key = (block.Id, t.Id);
                var bank = banks[t.Id];
                if (Program.Phis.TryGetValue(key, out var phi))
                {
                    if (Predecessor is null || !phi.IncomingByPredecessor.TryGetValue(Predecessor, out int incoming) ||
                        incoming != bank.SsaVersion)
                        throw new InvalidDataException("Memory phi differs from the selected edge.");
                    banks[t.Id] = bank = bank with { SsaVersion = phi.OutputVersion };
                }
                if (Program.Versions[key].EntryVersion != bank.SsaVersion)
                    throw new InvalidDataException("Invalid transaction bank entry version.");
            }

            var order = Program.Orders[block.Id];
            foreach (int position in order.Positions)
            {
                token.ThrowIfCancellationRequested();
                if (order.Instructions.TryGetValue(position, out var instruction))
                {
                    var operands = instruction.Operands.Select(id => types[id]).ToArray();
                    if (!BehavioralScalarOperationRules.IsExecutableInstruction(instruction, operands))
                        throw new InvalidDataException("Unsupported transaction scalar instruction.");
                    ulong Operand(int n) => Read(instruction.Operands[n]);
                    ulong mask = Mask(instruction.Type.Width);
                    ulong bits = instruction.Opcode switch
                    {
                        BehavioralOpcode.Argument when instruction.ArgumentOrdinal is int i &&
                            (uint)i < (uint)Inputs.Length && boundary.Parameters[i].Type == instruction.Type => Inputs[i],
                        BehavioralOpcode.Constant when instruction.ConstantBits is { } c && c >= 0 && c <= mask => (ulong)c,
                        BehavioralOpcode.RomRead when Operand(0) < (ulong)instruction.RomWords.Length =>
                            (ulong)instruction.RomWords[(int)Operand(0)],
                        BehavioralOpcode.Argument or BehavioralOpcode.Constant or BehavioralOpcode.RomRead =>
                            throw new InvalidDataException("Invalid transaction scalar input."),
                        _ => EvaluateOperation(instruction, Operand, types)
                    };
                    if (instruction.Opcode == BehavioralOpcode.RomRead &&
                        (instruction.RomWords.IsDefaultOrEmpty || instruction.RomWords.Length > 256 ||
                         instruction.RomWords.Any(word => word < 0 || word > mask)))
                        throw new InvalidDataException("Cyclic ROM contents are invalid.");
                    Define(instruction.Result, instruction.Type, bits & mask);
                    continue;
                }

                var effect = order.Effects[position];
                var target = boundary.MemoryTargets.Single(t => t.Id == effect.TargetId);
                var bank = banks[target.Id];
                ulong index = Read(effect.IndexValueId);
                if (effect.InputVersion != bank.SsaVersion || index >= (ulong)bank.Elements.Length)
                    throw new InvalidDataException("Invalid transaction memory version or address.");
                // Each source read observes its exact SSA input, including earlier writes in this block.
                switch (effect)
                {
                    case BehavioralMemoryReadOperation { GuardValueId: null, HoldValueId: null } read:
                        Define(read.ResultValueId, target.ElementType, bank.Elements[(int)index]);
                        break;
                    case BehavioralMemoryWriteOperation { GuardValueId: null } write:
                        banks[target.Id] = new(write.OutputVersion, checked(bank.Writes + 1),
                            bank.Elements.SetItem((int)index, checked((byte)Read(write.ValueId))));
                        break;
                    default:
                        throw new InvalidDataException("Transaction guards require explicit CFG edges.");
                }
            }
            foreach (var t in boundary.MemoryTargets)
                if (banks[t.Id].SsaVersion != Program.Versions[(block.Id, t.Id)].ExitVersion)
                    throw new InvalidDataException("Invalid transaction bank exit version.");

            int edges = EnabledEdges + 1;
            if (block.TerminatorKind == BehavioralTerminatorKind.Return && block.ReturnValues is [var result])
                return new TransactionState(Program, null, edges, true, checked((byte)Read(result)),
                    banks.ToImmutable(), [], null, null);
            string next = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch when block.TrueTarget is { } successor => successor,
                BehavioralTerminatorKind.ConditionalBranch when block.Condition is { } condition &&
                    block.TrueTarget is { } yes && block.FalseTarget is { } no => Read(condition) == 0 ? no : yes,
                _ => throw new InvalidDataException("Invalid transaction terminator.")
            };
            if (edges >= MaximumEnabledEdges || !Program.Blocks.ContainsKey(next))
                throw new InvalidDataException("Transaction cannot complete within its enabled-edge budget.");
            return new TransactionState(Program, next, edges, false, Result, banks.ToImmutable(), Inputs, block.Id, values);
        }
    }
}
