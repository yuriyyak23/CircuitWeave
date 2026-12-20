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
                        e.InputVersion, write.OutputVersion) { SourceSpan = e.Origin is { } origin ? new(origin.Path, origin.Start, origin.Length, origin.SourceSha256) : null, GuardValueId = write.GuardValueId,
                        RequiredReadOrders = [.. deps.Where(d => d >= 0)] });
                }
                else if (e is BehavioralMemoryReadOperation read)
                {
                    if (read.GuardValueId is { } predicate) Use(predicate);
                    if (read.HoldValueId is { } hold) Use(hold);
                    accesses[bank].Add(new RamBankAccess(phase.Phase, position, e.IndexValueId,
                        read.ResultValueId, e.InputVersion, null) { SourceSpan = e.Origin is { } origin ? new(origin.Path, origin.Start, origin.Length, origin.SourceSha256) : null, GuardValueId = read.GuardValueId, RequiredReadOrders = [.. deps.Where(d => d >= 0)] });
                    deps[bank] = position;
                    producers.Add(read.ResultValueId, deps);
                }
                else throw new InvalidDataException("Unbound memory access.");
            }
        }
        return [.. targets.Select((t, i) => new RamBankLayout(t.Id, t.BackingRegionId, i, t.ElementOffset,
            t.ElementCount, t.CurrentVersion, accesses[i].ToImmutable()))];
    }

    // This projection is requested only by consumers that need the full dataflow.
    // Ordinary transaction execution and retained certificates do not require it.
    private static ImmutableArray<RamPhaseOperation> PhaseOperations(TransactionProgram program, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (program.Orders.Values.Sum(order => (long)order.Positions.Length) > 1024)
            throw new InvalidDataException("Phase dataflow exceeds the supported operation bound.");

        var boundary = program.Boundary;
        var banks = boundary.MemoryTargets.Select((target, index) => (target, index))
            .ToDictionary(pair => pair.target.Id, StringComparer.Ordinal);
        // Scalar origins do not carry a file hash. Only attach one when the checked
        // memory origins provide an unambiguous hash for that exact path.
        var sourceHashes = boundary.MemoryOperations.Select(effect => effect.Origin)
            .OfType<BehavioralMemoryOrigin>().GroupBy(origin => origin.Path, StringComparer.Ordinal)
            .Where(group => group.Select(origin => origin.SourceSha256).Distinct(StringComparer.Ordinal).Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().SourceSha256, StringComparer.Ordinal);
        string TypeIdentity(BehavioralScalarType type) => type.IsBoolean ? "bool" :
            FormattableString.Invariant($"{(type.IsSigned ? 's' : 'u')}{type.Width}");
        var result = ImmutableArray.CreateBuilder<RamPhaseOperation>();
        int edgeCount = 0;
        foreach (var phase in program.Bound.Phases)
        {
            token.ThrowIfCancellationRequested();
            var order = program.Orders[phase.Block];
            var values = new Dictionary<string, int>(StringComparer.Ordinal);
            var boundaryValues = program.Arguments[phase.Block].Select(argument => argument.Id)
                .ToHashSet(StringComparer.Ordinal);
            if (phase.Block == boundary.Body.EntryBlock)
                foreach (var read in boundary.StateCommits.SelectMany(commit => commit.Reads))
                    boundaryValues.Add(read.Value);
            var lastWrites = new Dictionary<string, int>(StringComparer.Ordinal);
            var readsSinceWrite = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (int position in order.Positions)
            {
                token.ThrowIfCancellationRequested();
                var inputs = new SortedSet<int>();
                void Use(string? id)
                {
                    if (id is null) return;
                    if (values.TryGetValue(id, out int producer)) inputs.Add(producer);
                    else if (!boundaryValues.Contains(id))
                        throw new InvalidDataException("Phase dataflow references an unavailable BIR value.");
                }
                void Add(string? value, string opcode, string? type, RamSourceSpan? span, int? bank, bool write)
                {
                    edgeCount = checked(edgeCount + inputs.Count);
                    if (edgeCount > 16384) throw new InvalidDataException("Phase dataflow exceeds the supported edge bound.");
                    result.Add(new(phase.Phase, position, value, opcode, type, span, [.. inputs], bank, write));
                    if (value is not null && !values.TryAdd(value, position))
                        throw new InvalidDataException("Phase dataflow redefines a BIR value.");
                }
                if (order.Instructions.TryGetValue(position, out var instruction))
                {
                    foreach (string operand in instruction.Operands) Use(operand);
                    var origin = instruction.Origin;
                    RamSourceSpan? span = origin is not null && sourceHashes.TryGetValue(origin.Path, out string? hash)
                        ? new(origin.Path, origin.Start, origin.Length, hash) : null;
                    Add(instruction.Result, instruction.Opcode.ToString(), TypeIdentity(instruction.Type), span, null, false);
                    result[^1] = result[^1] with
                    {
                        ScalarOperands = [.. instruction.Operands],
                        ScalarConstantBits = instruction.ConstantBits,
                        ScalarConversion = instruction.ConversionKind?.ToString()
                    };
                    continue;
                }
                var effect = order.Effects[position];
                var (target, bank) = banks[effect.TargetId];
                string backing = target.BackingRegionId;
                Use(effect.IndexValueId);
                if (lastWrites.TryGetValue(backing, out int previousWrite)) inputs.Add(previousWrite);
                RamSourceSpan? source = effect.Origin is { } sourceOrigin
                    ? new(sourceOrigin.Path, sourceOrigin.Start, sourceOrigin.Length, sourceOrigin.SourceSha256) : null;
                if (effect is BehavioralMemoryReadOperation read)
                {
                    Use(read.GuardValueId);
                    Use(read.HoldValueId);
                    if (!readsSinceWrite.TryGetValue(backing, out var reads)) readsSinceWrite.Add(backing, reads = []);
                    reads.Add(position);
                    Add(read.ResultValueId, "MemoryRead", TypeIdentity(target.ElementType), source, bank, false);
                }
                else if (effect is BehavioralMemoryWriteOperation write)
                {
                    Use(write.ValueId);
                    Use(write.GuardValueId);
                    if (readsSinceWrite.TryGetValue(backing, out var reads))
                    {
                        inputs.UnionWith(reads);
                        reads.Clear();
                    }
                    lastWrites[backing] = position;
                    Add(null, "MemoryWrite", null, source, bank, true);
                }
                else throw new InvalidDataException("Unknown phase dataflow effect.");
            }
        }
        return result.ToImmutable();
    }

    private static ImmutableArray<RamPhaseTransfer> PhaseTransfers(TransactionProgram program, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var phases = program.Bound.Phases;
        var predecessors = phases.ToDictionary(phase => phase.Block, _ => new List<RamControlPhase>(), StringComparer.Ordinal);
        foreach (var phase in phases)
        {
            token.ThrowIfCancellationRequested();
            foreach (string target in new[] { phase.TrueTarget, phase.FalseTarget }.OfType<string>().Distinct(StringComparer.Ordinal))
            {
                if (!predecessors.TryGetValue(target, out var incoming))
                    throw new InvalidDataException("Phase transfer refers to an unknown CFG successor.");
                incoming.Add(phase);
            }
        }

        // Match the physical cw_phi_<ordinal> naming in TransactionFsmMaterializer.
        // IDs are globally unique in the checked transaction boundary.
        var argumentOrdinals = new Dictionary<string, (string Block, int Ordinal)>(StringComparer.Ordinal);
        int ordinal = 0;
        foreach (var argument in program.Boundary.Body.BlockArguments)
        {
            token.ThrowIfCancellationRequested();
            if (!argumentOrdinals.TryAdd(argument.Id, (argument.BlockId, ordinal++)))
                throw new InvalidDataException("Duplicate scalar block argument in transaction BIR.");
        }
        var definitions = PhaseDefinitions(program, token);
        var transfers = ImmutableArray.CreateBuilder<RamPhaseTransfer>();
        foreach (var phase in phases.OrderBy(phase => phase.Phase))
        foreach (var argument in program.Arguments[phase.Block].OrderBy(argument => argument.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (!argumentOrdinals.TryGetValue(argument.Id, out var identity) || identity.Block != phase.Block)
                throw new InvalidDataException("Block argument differs from its checked physical identity.");
            var incoming = predecessors[phase.Block];
            if (argument.IncomingByPredecessor.Count != incoming.Count ||
                incoming.Any(prior => !argument.IncomingByPredecessor.ContainsKey(prior.Block)))
                throw new InvalidDataException("Block argument differs from its checked CFG predecessors.");
            foreach (var prior in incoming.OrderBy(prior => prior.Phase))
            {
                token.ThrowIfCancellationRequested();
                string value = argument.IncomingByPredecessor[prior.Block];
                if (!definitions[prior.Block].TryGetValue(value, out int? order))
                    throw new InvalidDataException("Block argument references an unavailable predecessor value.");
                if (transfers.Count >= 16384) throw new InvalidDataException("Phase transfers exceed the supported bound.");
                transfers.Add(new(prior.Phase, order, phase.Phase, argument.Id, value)
                {
                    ArgumentOrdinal = identity.Ordinal
                });
            }
        }
        return transfers.ToImmutable();
    }

    private static Dictionary<string, Dictionary<string, int?>> PhaseDefinitions(TransactionProgram program, CancellationToken token)
    {
        // Null denotes an entry value (block argument or state read). All other
        // values are resolved to the producing instruction or memory read.
        var definitions = new Dictionary<string, Dictionary<string, int?>>(StringComparer.Ordinal);
        foreach (var phase in program.Bound.Phases)
        {
            token.ThrowIfCancellationRequested();
            var values = new Dictionary<string, int?>(StringComparer.Ordinal);
            foreach (var argument in program.Arguments[phase.Block]) values.Add(argument.Id, null);
            if (phase.Block == program.Boundary.Body.EntryBlock)
                foreach (var read in program.Boundary.StateCommits.SelectMany(commit => commit.Reads))
                    values.Add(read.Value, null);
            var order = program.Orders[phase.Block];
            foreach (int position in order.Positions)
            {
                token.ThrowIfCancellationRequested();
                if (order.Instructions.TryGetValue(position, out var instruction)) values.Add(instruction.Result, position);
                else if (order.Effects[position] is BehavioralMemoryReadOperation read) values.Add(read.ResultValueId, position);
            }
            definitions.Add(phase.Block, values);
        }
        return definitions;
    }

    private static ImmutableArray<RamPhaseBranch> PhaseBranches(TransactionProgram program, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var phases = program.Bound.Phases;
        var byBlock = phases.ToDictionary(phase => phase.Block, StringComparer.Ordinal);
        var definitions = PhaseDefinitions(program, token);
        var branches = ImmutableArray.CreateBuilder<RamPhaseBranch>();
        foreach (var phase in phases.OrderBy(phase => phase.Phase))
        {
            token.ThrowIfCancellationRequested();
            var block = program.Blocks[phase.Block];
            if (block.TrueTarget != phase.TrueTarget || block.FalseTarget != phase.FalseTarget)
                throw new InvalidDataException("Phase branch differs from the checked CFG.");
            if (block.TerminatorKind != BehavioralTerminatorKind.ConditionalBranch)
            {
                if (phase.FalseTarget is not null) throw new InvalidDataException("Unexpected conditional CFG edge.");
                continue;
            }
            if (block.Condition is not { } condition || phase.TrueTarget is not { } trueTarget ||
                phase.FalseTarget is not { } falseTarget || !byBlock.TryGetValue(trueTarget, out var whenTrue) ||
                !byBlock.TryGetValue(falseTarget, out var whenFalse) ||
                !definitions[phase.Block].TryGetValue(condition, out int? order))
                throw new InvalidDataException("Conditional terminator has an unavailable predicate or target.");
            if (branches.Count >= 16384) throw new InvalidDataException("Phase branches exceed the supported bound.");
            branches.Add(new(phase.Phase, condition, order, whenTrue.Phase, whenFalse.Phase)
            {
                HeaderFusionEligible = IsFusionHeader(phase.Block, condition, order)
            });
        }
        return branches.ToImmutable();

        bool IsFusionHeader(string id, string condition, int? producer)
        {
            // This projection only admits a hypothetical scalar placement. It never
            // authorizes moving effects or executing an unverified schedule.
            if (!program.Headers.TryGetValue(id, out var loop) || producer is not int conditionOrder ||
                id == program.Boundary.Body.EntryBlock || loop.Latches.Count() != 1)
                return false;
            string latch = loop.Latches.Single();
            if (!program.Blocks.TryGetValue(latch, out var latchBlock) ||
                latchBlock.TerminatorKind != BehavioralTerminatorKind.Branch ||
                latchBlock.TrueTarget != id || latchBlock.FalseTarget is not null)
                return false;
            var incoming = phases.Where(p => p.TrueTarget == id || p.FalseTarget == id).Select(p => p.Block).ToArray();
            if (incoming.Length != 2 || !incoming.Contains(latch) || !incoming.Contains(loop.Preheader)) return false;
            var local = program.Orders[id];
            if (local.Positions.Length is < 1 or > 16 || local.Effects.Count != 0 ||
                !local.Instructions.TryGetValue(conditionOrder, out var predicate) || !predicate.Type.IsBoolean ||
                predicate.Result != condition || !IsComparison(predicate.Opcode) ||
                program.Blocks[id].ReturnValues.Count != 0 ||
                program.Boundary.Selectors.Any(s => s.BlockId is null || s.BlockId == id) ||
                program.Boundary.StateCommits.Any(c => c.Write.Incoming.Any(s => s.BlockId is null || s.BlockId == id)))
                return false;
            var available = program.Arguments[id].Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
            foreach (int position in local.Positions)
            {
                var instruction = local.Instructions[position];
                if (instruction.Type.Width is < 1 or > 64 || !IsScalar(instruction.Opcode) ||
                    instruction.Operands.Any(operand => !available.Contains(operand)) || !available.Add(instruction.Result))
                    return false;
            }
            return available.Contains(condition);
        }

        static bool IsComparison(BehavioralOpcode opcode) => opcode is BehavioralOpcode.Equal or
            BehavioralOpcode.NotEqual or BehavioralOpcode.LessThan or BehavioralOpcode.LessThanOrEqual or
            BehavioralOpcode.GreaterThan or BehavioralOpcode.GreaterThanOrEqual;
        static bool IsScalar(BehavioralOpcode opcode) => IsComparison(opcode) || opcode is
            BehavioralOpcode.Constant or BehavioralOpcode.Copy or BehavioralOpcode.Convert or
            BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.BitwiseAnd or
            BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor or BehavioralOpcode.LogicalNot;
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
        public ImmutableArray<RamPhaseOperation> GetPhaseOperations(CancellationToken token = default) =>
            PhaseOperations(Program, token);
        public ImmutableArray<RamPhaseTransfer> GetPhaseTransfers(CancellationToken token = default) =>
            PhaseTransfers(Program, token);
        public ImmutableArray<RamPhaseBranch> GetPhaseBranches(CancellationToken token = default) =>
            PhaseBranches(Program, token);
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
