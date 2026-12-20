using System.Collections.Immutable;
using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static partial class BehavioralStateSnapshotTransitionInterpreter
{
    // This entry consumes the source-admitted transaction boundary. The straight-line
    // snapshot API retains its own acyclic admission and atomic commit contract.
    internal static IRamTransactionState StartTransaction(BehavioralFunctionBoundary boundary,
        string pin, int maximum, CancellationToken token) =>
        PrepareTransaction(boundary, pin, maximum, token).Reset();

    // The admitted boundary, ordered effects and loop witness belong to one invocation.
    // Physical variants share them with the interpreter without reopening serialized input.
    internal static TransactionProgram PrepareTransaction(BehavioralFunctionBoundary boundary,
        string pin, int maximum, CancellationToken token)
    {
        if (boundary is null || pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower) ||
            maximum is < 2 or > RamLoopBound.LogicalEdgeLimit)
            throw new InvalidDataException("Expected a pinned bounded transaction boundary.");
        var orders = TransactionMemoryVersions.Check(boundary, token);
        var blocks = boundary.Body.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var bound = TransactionLoopBound.Derive(boundary, pin, maximum);
        var program = new TransactionProgram(boundary, bound, BankLayouts(boundary, bound.Phases, orders, token), blocks,
            orders,
            boundary.Body.BlockArguments.ToLookup(p => p.BlockId, StringComparer.Ordinal),
            boundary.MemoryPhis.ToDictionary(p => (p.BlockId, p.TargetId)),
            boundary.MemoryBlockVersions.ToDictionary(v => (v.BlockId, v.TargetId)),
            boundary.MemoryTargets.ToImmutableDictionary(t => t.Id,
                t => new RamBankSnapshot(t.CurrentVersion, 0,
                    t.InitialElements.Select(element => checked((byte)element)).ToImmutableArray()),
                StringComparer.Ordinal));
        return program;
    }

    internal static ImmutableArray<RamBankLayout> BankLayouts(BehavioralFunctionBoundary boundary,
        ImmutableArray<RamControlPhase> phases, Dictionary<string, TransactionBlockOrder> orders, CancellationToken token)
    {
        var targets = boundary.MemoryTargets;
        var ordinal = targets.Select((t, i) => (t.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var accesses = targets.Select(_ => ImmutableArray.CreateBuilder<RamBankAccess>()).ToArray();
        foreach (var phase in phases)
        {
            // Block arguments and state are sampled at entry. Each bank issues in
            // source order, so its latest required load subsumes all earlier ones.
            var producers = new Dictionary<string, int[]>(StringComparer.Ordinal);
            var pending = new int[targets.Count][];
            var (instructions, effects, positions) = orders[phase.Block];
            foreach (int position in positions)
            {
                token.ThrowIfCancellationRequested();
                var deps = new int[targets.Count];
                Array.Fill(deps, -1);
                void Include(int[]? inputs)
                {
                    if (inputs is null) return;
                    for (int i = 0; i < deps.Length; i++) deps[i] = Math.Max(deps[i], inputs[i]);
                }
                void Use(string id) => Include(producers.GetValueOrDefault(id));
                if (instructions.TryGetValue(position, out var inst))
                {
                    foreach (var operand in inst.Operands) Use(operand);
                    producers.Add(inst.Result, deps);
                    continue;
                }
                var e = effects[position];
                int bank = ordinal[e.TargetId];
                Include(pending[bank]);
                Use(e.IndexValueId);
                if (e is BehavioralMemoryWriteOperation write)
                {
                    Use(write.ValueId);
                    if (write.GuardValueId is { } guard) Use(guard);
                    pending[bank] = deps;
                    accesses[bank].Add(new RamBankAccess(phase.Phase, position, e.IndexValueId, write.ValueId,
                        e.InputVersion, write.OutputVersion) { GuardValueId = write.GuardValueId,
                        RequiredReadOrders = [.. deps.Where(d => d >= 0)] });
                }
                else if (e is BehavioralMemoryReadOperation read)
                {
                    if (read.GuardValueId is { } predicate) Use(predicate);
                    if (read.HoldValueId is { } hold) Use(hold);
                    accesses[bank].Add(new RamBankAccess(phase.Phase, position, e.IndexValueId,
                        read.ResultValueId, e.InputVersion, null) { GuardValueId = read.GuardValueId, RequiredReadOrders = [.. deps.Where(d => d >= 0)] });
                    deps[bank] = position;
                    producers.Add(read.ResultValueId, deps);
                }
                else throw new InvalidDataException("Unbound memory access.");
            }
        }
        return [.. targets.Select((t, i) => new RamBankLayout(t.Id, t.BackingRegionId, i, t.ElementOffset,
            t.ElementCount, t.CurrentVersion, accesses[i].ToImmutable()))];
    }

    internal sealed record TransactionProgram(BehavioralFunctionBoundary Boundary, RamLoopBound Bound,
        ImmutableArray<RamBankLayout> Layouts,
        Dictionary<string, BehavioralFunctionBodyBlock> Blocks, Dictionary<string, TransactionBlockOrder> Orders,
        ILookup<string, BehavioralBlockArgument> Arguments,
        Dictionary<(string, string), BehavioralMemoryPhi> Phis,
        Dictionary<(string, string), BehavioralMemoryBlockVersion> Versions,
        ImmutableDictionary<string, RamBankSnapshot> Initial)
    {
        internal RamAllocationPlanner.PreparedSharing Sharing { get; } = new();
        internal RamAllocationPlanner.PreparedDemand Demand { get; } = new();
        internal RamMemorySchedule.Prepared PortSchedule { get; } = new(Layouts, Bound);
        internal ImmutableDictionary<string, RamLoopBound> Headers { get; } =
            Bound.AllLoops().ToImmutableDictionary(loop => loop.Header, StringComparer.Ordinal);
        internal Lazy<RamMemorySsaView> MemorySsa { get; } = new(() => new(Bound.BirSha256,
            [.. Boundary.MemoryBlockVersions.Select(v => new RamBlockMemory(v.BlockId, v.TargetId,
                v.EntryVersion, v.ExitVersion, Phis.TryGetValue((v.BlockId, v.TargetId), out var phi)
                    ? phi.IncomingByPredecessor.ToImmutableSortedDictionary(StringComparer.Ordinal) : null))],
            [.. Boundary.MemoryVersionIdentities.Select(v =>
                new RamVersionSource(v.TargetId, v.Version, v.SourceVersionId))]));
        internal ImmutableArray<RamFieldLayout> Fields { get; } = [.. Boundary.StateTargets.Select((t, i) =>
            new RamFieldLayout(t.Id, i, t.Type.Width, t.Type.IsSigned, t.InitialBits!.Value))];


        internal ImmutableDictionary<string, int> FieldOrdinals { get; } = Boundary.StateTargets
            .Select((t, i) => (t.Id, i)).ToImmutableDictionary(pair => pair.Id, pair => pair.i, StringComparer.Ordinal);
        internal ImmutableDictionary<string, BehavioralMemoryRegionTarget> Targets { get; } =
            Boundary.MemoryTargets.ToImmutableDictionary(t => t.Id, StringComparer.Ordinal);
        internal IRamTransactionState Reset() => new TransactionState(this, null, 0, false, 0, Initial, [], null, null,
            Boundary.StateTargets.ToImmutableDictionary(t => t.Id, t => t.InitialBits!.Value, StringComparer.Ordinal));
    }

    private sealed record TransactionState(TransactionProgram Program, string? NextBlock, int EnabledEdges,
        bool OutValid, ulong ResultBits, ImmutableDictionary<string, RamBankSnapshot> Banks,
        ImmutableArray<ulong> Inputs, string? Predecessor, Dictionary<string, ulong>? Previous,
        ImmutableDictionary<string, ulong> CommittedFields) : IRamTransactionState
    {
        public ImmutableArray<RamBankLayout> BankLayouts => Program.Layouts;
        public RamMemorySsaView MemorySsa => Program.MemorySsa.Value;
        public ImmutableArray<RamFieldLayout> FieldLayouts => Program.Fields;
        public ImmutableDictionary<string, int> FieldOrdinals => Program.FieldOrdinals;
        public byte Result => Program.Boundary.Results[0].Type.Width == 8 ? checked((byte)ResultBits) :
            throw new InvalidOperationException("Use ResultBits for non-byte transaction results.");
        public RamLoopBound LoopBound => Program.Bound;
        public string BirSha256 => LoopBound.BirSha256;
        public int MaximumEnabledEdges => LoopBound.MaximumEnabledEdges;

        public bool TryReadLastValue(string block, string value, out ulong bits)
        {
            bits = 0;
            return Predecessor == block && Previous is not null && Previous.TryGetValue(value, out bits);
        }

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
                var target = Program.Targets[effect.TargetId];
                var bank = banks[target.Id];
                // A guarded access advances the memory version even when no
                // address is accessed. An inactive address may be out of range.
                bool active = effect switch
                {
                    BehavioralMemoryReadOperation r => r.GuardValueId is null || Read(r.GuardValueId) != 0,
                    BehavioralMemoryWriteOperation w => w.GuardValueId is null || Read(w.GuardValueId) != 0,
                    _ => throw new InvalidDataException("Transaction guards require explicit CFG edges.")
                };
                if (effect.InputVersion != bank.SsaVersion)
                    throw new InvalidDataException("Invalid transaction memory version.");
                if (!active)
                {
                    if (effect is BehavioralMemoryReadOperation held)
                        Define(held.ResultValueId, target.ElementType, Read(held.HoldValueId!));
                    else if (effect is BehavioralMemoryWriteOperation skipped)
                        banks[target.Id] = bank with { SsaVersion = skipped.OutputVersion };
                    continue;
                }
                ulong index = Read(effect.IndexValueId);
                if (index >= (ulong)bank.Elements.Length)
                    throw new InvalidDataException("Invalid transaction memory version or address.");
                // Each source read observes its exact SSA input, including earlier writes in this block.
                switch (effect)
                {
                    case BehavioralMemoryReadOperation read:
                        Define(read.ResultValueId, target.ElementType, bank.Elements[(int)index]);
                        break;
                    case BehavioralMemoryWriteOperation write:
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
                return new TransactionState(Program, null, edges, true, Read(result),
                    banks.ToImmutable(), [], block.Id, values, boundary.StateCommits.ToImmutableDictionary(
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
            if (Program.Headers.TryGetValue(next, out var header))
            {
                bool entering = block.Id == header.Preheader;
                var edge = entering || header.LatchBindings.IsDefault ? null :
                    header.LatchBindings.Single(item => item.Block == block.Id);
                for (int i = 0; i < header.Banks.Length; i++)
                {
                    var bank = header.Banks[i];
                    int expected = entering ? bank.PreheaderVersion : edge?.BankExitVersions[i] ?? bank.LatchVersion;
                    if (banks[bank.Target].SsaVersion != expected)
                        throw new InvalidDataException("Transaction header received an unexpected bank version.");
                }
            }
            return new TransactionState(Program, next, edges, false, ResultBits, banks.ToImmutable(), Inputs, block.Id, values, CommittedFields);
        }
    }
}
