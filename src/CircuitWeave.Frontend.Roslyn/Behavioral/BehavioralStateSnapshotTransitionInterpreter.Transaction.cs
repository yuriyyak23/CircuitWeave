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
        if (boundary is null || pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower) ||
            maximum is < 2 or > 65536)
            throw new InvalidDataException("Expected a pinned bounded transaction boundary.");
        var orders = TransactionMemoryVersions.Check(boundary, token);
        var blocks = boundary.Body.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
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
        internal ImmutableArray<RamFieldLayout> Fields { get; } = [.. Boundary.StateTargets.Select((t, i) =>
            new RamFieldLayout(t.Id, i, t.Type.Width, t.Type.IsSigned, t.InitialBits!.Value))];

        internal ImmutableArray<RamBankLayout> Layouts { get; } = [.. Boundary.MemoryTargets.Select((t, i) =>
            new RamBankLayout(t.Id, t.BackingRegionId, i, t.ElementOffset, t.ElementCount, t.CurrentVersion,
                [.. Bound.Phases.SelectMany(p => Orders[p.Block].Effects.Values.Where(e => e.TargetId == t.Id)
                    .OrderBy(e => e.Order).Select(e => e switch
                    {
                        BehavioralMemoryReadOperation read => new RamBankAccess(p.Phase, e.Order, e.IndexValueId,
                            read.ResultValueId, e.InputVersion, null),
                        BehavioralMemoryWriteOperation write => new RamBankAccess(p.Phase, e.Order, e.IndexValueId,
                            write.ValueId, e.InputVersion, write.OutputVersion) { GuardValueId = write.GuardValueId },
                        _ => throw new InvalidDataException("Unbound memory access.")
                    }))]))];

        internal ImmutableDictionary<string, int> FieldOrdinals { get; } = Boundary.StateTargets
            .Select((t, i) => (t.Id, i)).ToImmutableDictionary(pair => pair.Id, pair => pair.i, StringComparer.Ordinal);
        internal TransactionState Reset() => new(this, null, 0, false, 0, Initial, [], null, null,
            Boundary.StateTargets.ToImmutableDictionary(t => t.Id, t => t.InitialBits!.Value, StringComparer.Ordinal));
    }

    private sealed record TransactionState(TransactionProgram Program, string? NextBlock, int EnabledEdges,
        bool OutValid, ulong ResultBits, ImmutableDictionary<string, RamBankSnapshot> Banks,
        ImmutableArray<ulong> Inputs, string? Predecessor, Dictionary<string, ulong>? Previous,
        ImmutableDictionary<string, ulong> CommittedFields) : IRamTransactionState
    {
        public ImmutableArray<RamBankLayout> BankLayouts => Program.Layouts;
        public ImmutableArray<RamFieldLayout> FieldLayouts => Program.Fields;
        public ImmutableDictionary<string, int> FieldOrdinals => Program.FieldOrdinals;
        public byte Result => Program.Boundary.Results[0].Type.Width == 8 ? checked((byte)ResultBits) :
            throw new InvalidOperationException("Use ResultBits for non-byte transaction results.");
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
                return new TransactionState(Program, boundary.Body.EntryBlock, 1, false, ResultBits,
                    banks.ToImmutable(), sampled, null, null, CommittedFields);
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

            if (block.Id == boundary.Body.EntryBlock)
                foreach (var commit in boundary.StateCommits)
                    Define(commit.Reads[0].Value, commit.Reads[0].Type, CommittedFields[commit.Write.State]);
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
                    case BehavioralMemoryWriteOperation write:
                        bool enabled = write.GuardValueId is null || Read(write.GuardValueId) != 0;
                        banks[target.Id] = enabled ? new(write.OutputVersion, checked(bank.Writes + 1),
                            bank.Elements.SetItem((int)index, checked((byte)Read(write.ValueId)))) :
                            bank with { SsaVersion = write.OutputVersion };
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
                return new TransactionState(Program, null, edges, true, Read(result),
                    banks.ToImmutable(), [], null, null, boundary.StateCommits.ToImmutableDictionary(
                        c => c.Write.State, c => Read(c.Write.Incoming[0].Value), StringComparer.Ordinal));
            string next = block.TerminatorKind switch
            {
                BehavioralTerminatorKind.Branch when block.TrueTarget is { } successor => successor,
                BehavioralTerminatorKind.ConditionalBranch when block.Condition is { } condition &&
                    block.TrueTarget is { } yes && block.FalseTarget is { } no => Read(condition) == 0 ? no : yes,
                _ => throw new InvalidDataException("Invalid transaction terminator.")
            };
            if (edges >= MaximumEnabledEdges || !Program.Blocks.ContainsKey(next))
                throw new InvalidDataException("Transaction cannot complete within its enabled-edge budget.");
            return new TransactionState(Program, next, edges, false, ResultBits, banks.ToImmutable(), Inputs, block.Id, values, CommittedFields);
        }
    }
}
