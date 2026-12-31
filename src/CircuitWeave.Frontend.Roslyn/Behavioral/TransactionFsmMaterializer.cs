using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Maps typed BIR blocks and edge arguments to the bounded transaction FSM.</summary>
internal static partial class TransactionFsmMaterializer
{
    internal static HwDesign Build(BehavioralFunctionBoundary boundary,
        IReadOnlyList<string> orderedInputPorts, int maximumEnabledEdges,
        string moduleName, string semanticId, string clock, string output,
        HwToolchainIdentity toolchain, HwSourceOrigin origin, CancellationToken token, RamAllocationPlan? allocation = null,
        BehavioralStateSnapshotTransitionInterpreter.TransactionProgram? program = null)
    {
        const string resetSignal = "reset", enable = "enable";
        HwBitVectorType bit = new HwBitVectorType(1);
        HwBitVectorType octet = new HwBitVectorType(8);
        HwBitVectorType int32 = new HwBitVectorType(32, HwSignedness.Signed);
        HwResetContract reset = new HwResetContract(resetSignal, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "");
        BehavioralFunctionBody body = boundary.Body;
        if (body.EffectStatus != BehavioralFunctionEffectStatus.ExplicitStateTransition ||
            boundary.StateCommits.Count != boundary.StateTargets.Count ||
            body.Blocks.Count is < 2 or > 32 || maximumEnabledEdges is < 2 or > RamLoopBound.LogicalEdgeLimit ||
            boundary.MemoryTargets.Count is < 1 or > 4 ||
            boundary.Results is not [{ Ordinal: 0, Type: var resultType }] || Type(resultType) != octet && Type(resultType) != int32 ||
            boundary.Parameters.Count != orderedInputPorts.Count ||
            boundary.Parameters.Where((p, i) => p.Ordinal != i).Any())
            throw new InvalidDataException("Transaction BIR exceeds the bounded FSM profile.");
        MemoryBank[] banks = boundary.MemoryTargets.Select((target, ordinal) => new MemoryBank(target, ordinal)).ToArray();
        if (banks.Any(b => Type(b.Target.ElementType) != octet || b.Target.ElementOffset != 0 ||
                !RamAllocationPlan.SupportsBankDepth(b.Target.ElementCount) ||
                b.Target.InitialElements.Length != b.Target.ElementCount || b.Target.InitialElements.Any(v => v > 255)) ||
            banks.Select(b => b.Target.BackingRegionId).Distinct(StringComparer.Ordinal).Count() != banks.Length ||
            banks.Any(left => banks.Any(right => left != right &&
                !boundary.MemoryAliasProofs.Any(proof => proof.Disposition == BehavioralMemoryAliasDisposition.ProvenDisjoint &&
                    ((proof.LeftTargetId == left.Target.Id && proof.RightTargetId == right.Target.Id) ||
                     (proof.LeftTargetId == right.Target.Id && proof.RightTargetId == left.Target.Id))))))
            throw new InvalidDataException("Transaction BIR requires independently bound byte-memory images.");

        List<HwPortContract> ports = new List<HwPortContract>
        {
            new(clock, HwPortDirection.Input, bit, HwSignalKind.Clock),
            new(resetSignal, HwPortDirection.Input, bit, HwSignalKind.Reset),
            new(enable, HwPortDirection.Input, bit),
            new(output, HwPortDirection.Output, Type(resultType), ClockDomain: clock),
            new(HwClockedProfiles.ValidOutput, HwPortDirection.Output, bit, ClockDomain: clock)
        };
        ports.AddRange(boundary.Parameters.Select(p =>
            new HwPortContract(orderedInputPorts[p.Ordinal], HwPortDirection.Input, Type(p.Type))));
        HashSet<string> reserved = ports.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (reserved.Count != ports.Count || reserved.Any(p => p.StartsWith("cw_", StringComparison.Ordinal)))
            throw new InvalidDataException("Transaction FSM ports overlap control or reserved signal names.");

        if (program is not null && (!ReferenceEquals(program.Boundary, boundary) ||
            program.Bound.BirSha256 != allocation?.BirSha256 || program.Bound.MaximumEnabledEdges != maximumEnabledEdges))
            throw new InvalidDataException("Physical plan differs from the admitted transaction program.");
        Dictionary<string, TransactionBlockOrder> orders = program?.Orders ?? TransactionMemoryVersions.Check(boundary, token);
        // Direct materialization may not have opened a reference interpreter.
        RamLoopBound loop = program?.Bound ?? TransactionLoopBound.Derive(boundary, allocation?.BirSha256 ?? string.Empty, maximumEnabledEdges);
        System.Collections.Immutable.ImmutableArray<RamBankLayout> layouts = program?.Layouts ?? BehavioralStateSnapshotTransitionInterpreter.BankLayouts(boundary, loop.Phases, orders, token);
        PhysicalPlan physical = PhysicalPlan.Bind(boundary, orders, loop, layouts, allocation, [.. ports], clock, token);
        System.Collections.Immutable.ImmutableDictionary<string, FunctionalUnitReservation> reservations = physical.Reservations;
        List<HwNode> nodes = new List<HwNode>();
        HashSet<string> globalDefinitions = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, BehavioralHwirOperationMeaning> meanings = new Dictionary<string, BehavioralHwirOperationMeaning>(StringComparer.Ordinal);
        string[] inputRegisters = boundary.Parameters.Select(p => $"cw_arg_{p.Ordinal}").ToArray();
        BehavioralFunctionHwirMaterializationOptions options = new BehavioralFunctionHwirMaterializationOptions(moduleName, moduleName, semanticId,
            inputRegisters, [], new(0, 1), HwOverflowMode.Wrap, HwFaultSemantics.None, meanings, origin, toolchain, []);
        int nextId = 0;
        string Fresh(string? assigned = null)
        {
            if (nodes.Count >= 3500) throw new InvalidDataException("Transaction FSM exceeds its HWIR node budget.");
            string id = assigned ?? $"cw_v_{nextId++}";
            if (!reserved.Add(id)) throw new InvalidDataException("Duplicate transaction wire.");
            return id;
        }
        string Const(int value, HwBitVectorType type)
        {
            string id = Fresh();
            nodes.Add(new HwConstantNode(id, type, Bits(value, type.Width)));
            return id;
        }
        string Op(string opcode, HwBitVectorType type, params string[] operands)
        {
            string id = Fresh();
            nodes.Add(new HwOperationNode(id, opcode, operands, type));
            return id;
        }
        string Mux(string condition, string yes, string no, HwBitVectorType type, bool preserveEffect = false)
        {
            if (!preserveEffect && yes == no) return yes;
            string id = Fresh();
            nodes.Add(new HwMuxNode(id, condition, yes, no, type));
            return id;
        }
        void Register(string id, HwBitVectorType type, string next, string bits) =>
            nodes.Add(new HwRegisterNode(id, type, clock, next, enable, reset with { Value = bits },
                EnablePolicy: HwRegisterEnablePolicy.ResetDominatesHold));
        static string Bits(int v, int width) => Convert.ToString((long)v, 2).PadLeft(width, '0');
        static string Pc(int n) => $"cw_pc_{n}";
        string zero = Const(0, bit), one = Const(1, bit);
        Dictionary<string, int> slots = physical.Phases.ToDictionary(p => p.Block, p => p.Phase, StringComparer.Ordinal);
        Dictionary<(int From, int To), string> edges = new Dictionary<(int From, int To), string>();
        void Edge(int from, int to, string predicate)
        {
            string id = $"cw_edge_{from}_{to}";
            if (!edges.TryAdd((from, to), id))
                throw new InvalidDataException("Repeated transaction edge.");
            nodes.Add(new HwMuxNode(id, Pc(from), predicate, zero, bit));
        }
        int Launch(int phase) => physical.Launches[phase - 1];
        Edge(0, Launch(slots[body.EntryBlock]), one);
        foreach (int phase in slots.Values)
        {
            int launch = Launch(phase);
            if (launch == phase) continue;
            int count = physical.CommitOffsets[phase - 1];
            for (int i = 0; i < count; i++)
                Edge(launch + i, i + 1 == count ? phase : launch + i + 1, one);
        }
        foreach (BehavioralFunctionParameter p in boundary.Parameters)
        {
            string id = inputRegisters[p.Ordinal];
            Register(id, Type(p.Type), Mux(Pc(0), orderedInputPorts[p.Ordinal], id, Type(p.Type)), Bits(0, p.Type.Width));
        }
        Dictionary<string, Dictionary<string, (string Wire, BehavioralScalarType Type)>> frames = body.Blocks.ToDictionary(block => block.Id,
            _ => new Dictionary<string, (string Wire, BehavioralScalarType Type)>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        for (int i = 0; i < boundary.StateCommits.Count; i++)
        {
            BehavioralReadState read = boundary.StateCommits[i].Reads.Single();
            if (!globalDefinitions.Add(read.Value)) throw new InvalidDataException("Duplicate receiver input.");
            frames[body.EntryBlock].Add(read.Value, ($"cw_state_{i}", read.Type));
        }
        (BehavioralBlockArgument Argument, string Wire)[] blockArguments = body.BlockArguments.Select((argument, i) => (Argument: argument, Wire: $"cw_phi_{i}")).ToArray();
        foreach ((BehavioralBlockArgument? argument, string? wire) in blockArguments)
        {
            if (argument.BlockId == body.EntryBlock || !globalDefinitions.Add(argument.Id) ||
                !frames.TryGetValue(argument.BlockId, out Dictionary<string, (string Wire, BehavioralScalarType Type)>? frame))
                throw new InvalidDataException("Invalid scalar block argument in transaction BIR.");
            frame.Add(argument.Id, (wire, argument.Type));
        }

        token.ThrowIfCancellationRequested();
        string[] addresses = Enumerable.Range(0, banks.Max(bank => bank.Registers.Length))
            .Select(i => Const(i, int32)).ToArray();
        // Unknown ranges keep every physical cell. A proved empty range
        // cannot supply either a read default or a write destination.
        ulong BankCells(string blockId, string indexId, int length)
        {
            if (length is < 1 or > 64) throw new InvalidDataException("Invalid RAM bank width.");
            ulong mask = length == 64 ? ulong.MaxValue : (1UL << length) - 1;
            ulong cells = orders[blockId].PossibleCells(indexId);
            if (cells == ulong.MaxValue) return mask;
            if (cells == 0 || (cells & ~mask) != 0) throw new InvalidDataException("Invalid RAM cell proof.");
            return cells;
        }
        RamMemorySchedule? schedule = physical.Allocation?.MemorySchedule;
        Dictionary<(int Phase, int Order), RamScheduledMemoryAccess>? portRows = schedule?.Accesses.ToDictionary(a => (a.Phase, a.Order));
        string? result = null;
        string? returnBlock = null;
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
        {
            token.ThrowIfCancellationRequested();
            int phase = slots[block.Id];
            Dictionary<string, (string Wire, BehavioralScalarType Type)> frame = frames[block.Id];
            Dictionary<string, string[]> images = banks.ToDictionary(bank => bank.Target.Id, bank => bank.Registers.ToArray(), StringComparer.Ordinal);
            (Dictionary<int, BehavioralInstruction>? instructions, Dictionary<int, BehavioralMemoryOperation>? effects, int[]? order) = orders[block.Id];

            (string Wire, BehavioralScalarType Type) Reference(string id) =>
                frame.TryGetValue(id, out (string Wire, BehavioralScalarType Type) value) ? value :
                    throw new InvalidDataException($"Cyclic BIR value '{id}' is unavailable in block '{block.Id}'.");
            void Define(string id, string wire, BehavioralScalarType type)
            {
                if (!globalDefinitions.Add(id))
                    throw new InvalidDataException("Cyclic BIR redefines an SSA value.");
                frame.Add(id, (wire, type));
            }
            foreach (int position in order)
            {
                token.ThrowIfCancellationRequested();
                if (instructions.TryGetValue(position, out BehavioralInstruction? instruction))
                {
                    if (instruction.Opcode == BehavioralOpcode.Argument)
                    {
                        if (instruction.ArgumentOrdinal is not int n || n < 0 || n >= inputRegisters.Length ||
                            boundary.Parameters[n].Type != instruction.Type || instruction.Operands.Count != 0)
                            throw new InvalidDataException("Cyclic BIR argument is unbound.");
                        Define(instruction.Result, inputRegisters[n], instruction.Type);
                        continue;
                    }
                    RamUnitUse? binding = physical.Uses.GetValueOrDefault(instruction.Result);
                    // Keep the dedicated identity stable when an operation is folded into a shared FU.
                    string id = Fresh(allocation is null ? null : RamAllocationPlanner.OriginalNode(instruction.Opcode, phase, position));
                    if (binding is not null && (binding.OriginalNode != id || binding.Phase != phase ||
                        instruction.Operands is not [var left, var right] || left != binding.Left || right != binding.Right))
                        throw new InvalidDataException("RAM operand binding differs from its BIR instruction.");
                    Dictionary<string, (string Wire, BehavioralScalarType Type)> operands = instruction.Operands.Distinct(StringComparer.Ordinal)
                        .ToDictionary(x => x, Reference, StringComparer.Ordinal);
                    Dictionary<string, string> valueWires = operands.ToDictionary(p => p.Key, p => p.Value.Wire, StringComparer.Ordinal);
                    Dictionary<string, BehavioralScalarType> valueTypes = operands.ToDictionary(p => p.Key, p => p.Value.Type, StringComparer.Ordinal);
                    meanings.Add(id, new(HwOverflowMode.Wrap, HwFaultSemantics.None));
                    BehavioralFunctionHwirMaterializer.EmitInstruction(instruction with { Result = id },
                        options, nodes, valueWires, valueTypes, reserved);

                    Define(instruction.Result, valueWires[id], instruction.Type);
                    continue;
                }

                BehavioralMemoryOperation effect = effects[position];
                MemoryBank bank = banks.Single(b => b.Target.Id == effect.TargetId);
                string[] image = images[effect.TargetId];
                (string Wire, BehavioralScalarType Type) index = Reference(effect.IndexValueId);
                if (Type(index.Type) != int32)
                    throw new InvalidDataException("Cyclic BIR memory index must be a signed int.");
                if (portRows is not null)
                {
                    if (!portRows.Remove((phase, position), out RamScheduledMemoryAccess? row) || banks[row.Bank] != bank ||
                        row.Address != effect.IndexValueId || row.Region != bank.Target.BackingRegionId ||
                        row.InputVersion != effect.InputVersion) throw new InvalidDataException("Invalid scheduled memory identity.");
                    if (effect is BehavioralMemoryReadOperation load &&
                        row.OutputVersion is null && row.Data == load.ResultValueId && row.Guard == load.GuardValueId)
                        Define(load.ResultValueId, Fresh(row.ReadRegister()), bank.Target.ElementType);
                    else if (effect is not BehavioralMemoryWriteOperation store || row.OutputVersion != store.OutputVersion ||
                        row.Data != store.ValueId || row.Guard != store.GuardValueId ||
                        Reference(store.ValueId).Type != bank.Target.ElementType ||
                        row.Guard is { } predicateId && !Reference(predicateId).Type.IsBoolean)
                        throw new InvalidDataException("Invalid scheduled memory data or guard.");
                    continue;
                }
                ulong possible = BankCells(block.Id, effect.IndexValueId, image.Length);
                // A singleton read can be the very wire written back later.
                // Keep effect muxes explicit for reverse storage replay even then.
                int firstCell = System.Numerics.BitOperations.TrailingZeroCount(possible);
                string Match(int cell) => Op("eq", bit, index.Wire, addresses[cell]);
                switch (effect)
                {
                    case BehavioralMemoryReadOperation read:
                        string value = image[firstCell];
                        for (int i = firstCell + 1; i < image.Length; i++)
                            if ((possible & (1UL << i)) != 0)
                                value = Mux(Match(i), image[i], value, octet, preserveEffect: true);
                        if (read.GuardValueId is { } predicate)
                            value = Mux(Reference(predicate).Wire, value, Reference(read.HoldValueId!).Wire, octet, preserveEffect: true);
                        Define(read.ResultValueId, value, bank.Target.ElementType);
                        break;
                    case BehavioralMemoryWriteOperation write
                        when Reference(write.ValueId).Type == bank.Target.ElementType:
                        string next = Reference(write.ValueId).Wire;
                        for (int i = 0; i < image.Length; i++)
                            if ((possible & (1UL << i)) != 0)
                                image[i] = Mux(write.GuardValueId is { } guard
                                    ? Op("and", bit, Match(i), Reference(guard).Wire) : Match(i), next, image[i], octet, preserveEffect: true);
                        break;
                    default:
                        throw new InvalidDataException("Guarded effects must be represented by an explicit executing BIR block.");
                }
            }

            switch (block.TerminatorKind)
            {
                case BehavioralTerminatorKind.Return when block.ReturnValues is [var ret] && result is null &&
                    Reference(ret).Type == resultType:
                    result = Reference(ret).Wire;
                    returnBlock = block.Id;
                    Edge(phase, 0, one);
                    break;
                case BehavioralTerminatorKind.ConditionalBranch when block.Condition is { } condition &&
                    block.TrueTarget is { } yes && block.FalseTarget is { } no && Reference(condition).Type.IsBoolean:
                    string predicate = Reference(condition).Wire;
                    Edge(phase, Launch(slots[yes]), predicate);
                    Edge(phase, Launch(slots[no]), Op("not", bit, predicate));
                    break;
                case BehavioralTerminatorKind.Branch when block.TrueTarget is { } next && block.FalseTarget is null:
                    Edge(phase, Launch(slots[next]), one);
                    break;
                default:
                    throw new InvalidDataException("Unsupported cyclic BIR terminator.");
            }
            foreach (MemoryBank? bank in banks)
            {
                string[] image = images[bank.Target.Id];
                for (int i = 0; i < image.Length; i++)
                    if (image[i] != bank.Registers[i])
                        bank.Next[i] = Mux(Pc(phase), image[i], bank.Next[i], octet);
            }
        }
        if (portRows is { Count: > 0 }) throw new InvalidDataException("Unconsumed memory port reservation.");
        // Replay the same physical equations against immutable nodes during storage validation.
        int portStart = nextId;
        void Ports(RamMemorySchedule portsPlan, Dictionary<string, HwNode>? check)
        {
            int cursor = portStart;
            string Logic(string opcode, string left, string right)
            {
                if (check is null) return Op(opcode, bit, left, right);
                string wire = $"cw_v_{cursor++}";
                if (check[wire] is not HwOperationNode op || op.Opcode != opcode || op.ResultType != bit ||
                    op.Operands is not [var a, var b] || a != left || b != right) throw BadPort();
                return wire;
            }
            string Select(string test, string yes, string no, HwBitVectorType type)
            {
                if (yes == no) return yes;
                if (check is null) return Mux(test, yes, no, type);
                string wire = $"cw_v_{cursor++}";
                if (check[wire] is not HwMuxNode mux || mux.Condition != test || mux.WhenTrue != yes ||
                    mux.WhenFalse != no || mux.ResultType != type) throw BadPort();
                return wire;
            }
            static InvalidDataException BadPort() => new("RAM port steering differs from the ordered schedule.");
            string Wire(RamScheduledMemoryAccess row, string name) => frames[body.Blocks[row.Phase - 1].Id][name].Wire;
            ulong Cells(RamScheduledMemoryAccess row) =>
                BankCells(body.Blocks[row.Phase - 1].Id, row.Address, banks[row.Bank].Registers.Length);
            string Sample(RamScheduledMemoryAccess row) => Pc(Launch(row.Phase) + row.Cycle);
            ILookup<int, RamScheduledMemoryAccess> incoming = portsPlan.Dependencies.Where(d => !d.AcrossIteration && d.Hazard == RamMemoryHazard.Raw)
                .ToLookup(d => d.To, d => portsPlan.Accesses[d.From]);
            foreach (IGrouping<int, (RamScheduledMemoryAccess row, int i)> group in portsPlan.Accesses.Select((row, i) => (row, i)).GroupBy(x => x.row.Bank))
            {
                token.ThrowIfCancellationRequested();
                MemoryBank bank = banks[group.Key];
                (RamScheduledMemoryAccess row, int i)[] reads = group.Where(x => x.row.OutputVersion is null).ToArray();
                if (reads.Length != 0)
                {
                    // A shared read bus must cover the union across all phases and
                    // iterations, even when forwarding can be excluded in one phase.
                    ulong readable = 0;
                    foreach (var readRow in reads) readable |= Cells(readRow.row);
                    int first = System.Numerics.BitOperations.TrailingZeroCount(readable);
                    string address = addresses[first];
                    if (!System.Numerics.BitOperations.IsPow2(readable))
                        foreach ((RamScheduledMemoryAccess? read, int _) in reads)
                        {
                            string active = Sample(read);
                            if (read.Guard is { } predicate) active = Logic("and", active, Wire(read, predicate));
                            address = Select(active, Wire(read, read.Address), address, int32);
                        }
                    string bus = bank.Registers[first];
                    for (int i = first + 1; i < bank.Registers.Length; i++)
                        if ((readable & (1UL << i)) != 0)
                            bus = Select(Logic("eq", address, addresses[i]), bank.Registers[i], bus, octet);
                    foreach ((RamScheduledMemoryAccess? read, int index) in reads)
                    {
                        string value = bus;
                        foreach (RamScheduledMemoryAccess? prior in incoming[index].Where(w => w.Phase == read.Phase))
                        {
                            // Use the same proof as the port calendar. A disjoint
                            // write's operands need not be ready when this read issues.
                            if (!orders[body.Blocks[read.Phase - 1].Id].NeedsForwarding(prior.Order, read.Order))
                                continue;
                            string hit = Logic("eq", address, Wire(prior, prior.Address));
                            if (prior.Guard is { } guard) hit = Logic("and", hit, Wire(prior, guard));
                            value = Select(hit, Wire(prior, prior.Data), value, octet);
                        }
                        if (read.Guard is { } predicate)
                        {
                            BehavioralFunctionBodyBlock block = body.Blocks[read.Phase - 1];
                            if (orders[block.Id].Effects[read.Order] is not BehavioralMemoryReadOperation
                                { HoldValueId: { } hold }) throw BadPort();
                            value = Select(Wire(read, predicate), value, Wire(read, hold), octet);
                        }
                        string id = read.ReadRegister();
                        string input = Select(Sample(read), value, id, octet);
                        if (check is null) Register(id, octet, input, "00000000");
                        else if (check[id] is not HwRegisterNode reg || reg.NextValue != input ||
                            reg.Type != octet || reg.Reset != (reset with { Value = "00000000" }) ||
                            reg.Enable != enable || reg.Clock != clock ||
                            reg.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold) throw BadPort();
                    }
                }
                string[] next = bank.Registers.ToArray();
                foreach (IGrouping<int, RamScheduledMemoryAccess>? lane in group.Select(x => x.row).Where(w => w.OutputVersion.HasValue)
                    .GroupBy(w => w.Lane).OrderBy(g => g.Key))
                {
                    string address = addresses[0], data = bank.Registers[0], active = zero;
                    ulong writable = 0;
                    foreach (var row in lane) writable |= Cells(row);
                    bool fixedCell = System.Numerics.BitOperations.IsPow2(writable);
                    // A lane shared by guarded writes in one phase must select on
                    // the guard as well as the phase. Other lanes retain their
                    // original steering and node identities.
                    bool sharedPhase = lane.GroupBy(row => row.Phase).Any(rows => rows.Count() > 1);
                    foreach (RamScheduledMemoryAccess? write in lane)
                    {
                        string pc = Pc(write.Phase);
                        if (sharedPhase)
                        {
                            string enabled = write.Guard is { } guard ? Logic("and", pc, Wire(write, guard)) : pc;
                            if (!fixedCell) address = Select(enabled, Wire(write, write.Address), address, int32);
                            data = Select(enabled, Wire(write, write.Data), data, octet);
                            active = Logic("or", active, enabled);
                        }
                        else
                        {
                            if (!fixedCell) address = Select(pc, Wire(write, write.Address), address, int32);
                            data = Select(pc, Wire(write, write.Data), data, octet);
                            active = Select(pc, write.Guard is { } guard ? Wire(write, guard) : one, active, bit);
                        }
                    }
                    for (int i = 0; i < next.Length; i++)
                        if ((writable & (1UL << i)) != 0)
                            next[i] = Select(fixedCell ? active : Logic("and", Logic("eq", address, addresses[i]), active),
                                data, next[i], octet);
                }
                if (check is null) next.CopyTo(bank.Next, 0);
                else if (!next.SequenceEqual(bank.Next)) throw BadPort();
            }
        }
        if (schedule is not null) Ports(schedule, null);
        if (result is null || returnBlock is null || boundary.Selectors is not [{ ResultOrdinal: 0 } selector] ||
            selector.BlockId != returnBlock || body.Blocks.Single(b => b.Id == returnBlock).ReturnValues[0] != selector.Value ||
            edges.Keys.Count(edge => edge.To == 0) != 1)
            throw new InvalidDataException("Transaction FSM requires one exact result and completion edge.");

        foreach ((BehavioralBlockArgument? argument, string? wire) in blockArguments)
        {
            int target = Launch(slots[argument.BlockId]);
            Dictionary<string, string> incoming = edges.Where(edge => edge.Key.To == target && edge.Key.From > 0 && edge.Key.From <= slots.Count)
                .ToDictionary(edge => body.Blocks[edge.Key.From - 1].Id, edge => edge.Value, StringComparer.Ordinal);
            if (!incoming.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(argument.IncomingByPredecessor.Keys))
                throw new InvalidDataException("Scalar phi inputs differ from the exact CFG predecessors.");
            string next = wire;
            foreach ((string? predecessor, string? edge) in incoming.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!frames[predecessor].TryGetValue(argument.IncomingByPredecessor[predecessor], out (string Wire, BehavioralScalarType Type) value) ||
                    value.Type != argument.Type)
                    throw new InvalidDataException("Scalar phi references an unavailable or mistyped predecessor value.");
                next = Mux(edge, value.Wire, next, Type(argument.Type));
            }
            Register(wire, Type(argument.Type), next, Bits(0, argument.Type.Width));
        }

        for (int phase = 0; phase <= physical.PhysicalPhases; phase++)
        {
            string[] incoming = edges.Where(edge => edge.Key.To == phase).Select(edge => edge.Value).ToArray();
            if (incoming.Length == 0) throw new InvalidDataException("Transaction state has no incoming edge.");
            Register(Pc(phase), bit, incoming.Aggregate((left, right) => Op("or", bit, left, right)), phase == 0 ? "1" : "0");
        }
        foreach (MemoryBank? bank in banks)
            for (int i = 0; i < bank.Registers.Length; i++)
                Register(bank.Registers[i], octet, bank.Next[i], Bits((int)bank.Target.InitialElements[i], 8));
        string completion = edges.Single(edge => edge.Key.To == 0).Value;
        Register("cw_done", bit, completion, "0");
        for (int i = 0; i < boundary.StateCommits.Count; i++)
        {
            BehavioralStateTarget target = boundary.StateTargets[i];
            BehavioralFunctionResultSelector exit = boundary.StateCommits[i].Write.Incoming.Single();
            string id = $"cw_state_{i}";
            HwBitVectorType type = Type(target.Type);
            Register(id, type, Mux(completion, frames[exit.BlockId!][exit.Value].Wire, id, type),
                Convert.ToString((long)target.InitialBits!.Value, 2).PadLeft(type.Width, '0'));
        }
        Register("cw_result", Type(resultType), Mux(completion, result, "cw_result", Type(resultType)), Bits(0, resultType.Width));
        nodes.Add(new HwOutputDriveNode("cw_return_drive", output, "cw_result"));
        nodes.Add(new HwOutputDriveNode("cw_valid_drive", HwClockedProfiles.ValidOutput, "cw_done"));
        Dictionary<string, HwNode> dedicated = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        VerifyStorage();
        if (allocation is { Units.IsEmpty: false })
        {
            System.Collections.Immutable.ImmutableDictionary<string, RamChannelPool> pools = physical.Pools;
            foreach (RamSharedUnit unit in allocation.Units)
            foreach (RamUnitUse use in unit.Uses)
            {
                token.ThrowIfCancellationRequested();
                    Dictionary<string, (string Wire, BehavioralScalarType Type)> frame = frames[allocation.Phases[use.Phase - 1].Block];
                if (!reservations.TryGetValue(use.Result, out FunctionalUnitReservation? binding) ||
                    !pools.TryGetValue(binding.ResourceId, out RamChannelPool? pool) ||
                    pool.ChannelIds[binding.Instance] != unit.Id || binding.Capacity != pool.Capacity ||
                    frame[use.Result].Wire != use.OriginalNode ||
                    dedicated[use.OriginalNode] is not HwOperationNode { Operands: [var lhs, var rhs],
                        Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None } operation ||
                    operation.Opcode != pool.Opcode || operation.ResultType.Width != pool.Width ||
                    (operation.ResultType.Signedness == HwSignedness.Signed) != pool.Signed ||
                    Type(frame[use.Left].Type) != operation.ResultType || Type(frame[use.Right].Type) != operation.ResultType ||
                    lhs != frame[use.Left].Wire || rhs != frame[use.Right].Wire)
                    throw new InvalidDataException("Physical lane or dedicated wires differ from the scheduled SSA operation.");
            }
            RamFsmTemporalAllocation.Apply(nodes, allocation, clock, enable, reset, token);
            RamFsmTemporalAllocation.VerifyBindings(dedicated, nodes, allocation, token);
        }
        // Trace each register backwards through the phase muxes and each phase backwards
        // through its ordered writes. A read must see exactly the image at that SSA position.
        void VerifyStorage()
        {
            static InvalidDataException Invalid() => new("Transaction storage wiring differs from the ordered BIR effects.");
            string Next(string id, HwBitVectorType type, string initial)
            {
                if (dedicated.GetValueOrDefault(id) is not HwRegisterNode reg || reg.Type != type ||
                    reg.Clock != clock || reg.Enable != enable || reg.Reset != (reset with { Value = initial }) ||
                    reg.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold) throw Invalid();
                return reg.NextValue;
            }
            void Commit(string id, string source, HwBitVectorType type, string initial)
            {
                string next = Next(id, type, initial);
                if (source == id && next == id) return;
                if (dedicated.GetValueOrDefault(next) is not HwMuxNode mux || mux.Condition != completion ||
                    mux.WhenTrue != source || mux.WhenFalse != id || mux.ResultType != type) throw Invalid();
            }
            if (schedule is not null) Ports(schedule, dedicated);
            if (Next("cw_done", bit, "0") != completion) throw Invalid();
            Commit("cw_result", frames[returnBlock][selector.Value].Wire, Type(resultType), Bits(0, resultType.Width));
            for (int i = 0; i < boundary.StateTargets.Count; i++)
            {
                BehavioralStateTarget target = boundary.StateTargets[i];
                BehavioralStateEffects commit = boundary.StateCommits[i];
                string id = $"cw_state_{i}";
                if (frames[body.EntryBlock][commit.Reads.Single().Value].Wire != id) throw Invalid();
                Commit(id, frames[returnBlock][commit.Write.Incoming.Single().Value].Wire,
                    Type(target.Type), Convert.ToString((long)target.InitialBits!.Value, 2).PadLeft(target.Type.Width, '0'));
            }
            foreach (MemoryBank? bank in banks)
            {
                string[] next = bank.Registers.Select((id, i) =>
                    Next(id, octet, Bits((int)bank.Target.InitialElements[i], 8))).ToArray();
                if (schedule is not null)
                {
                    if (!next.SequenceEqual(bank.Next)) throw Invalid();
                    continue;
                }
                foreach (BehavioralFunctionBodyBlock? block in body.Blocks.Reverse())
                {
                    token.ThrowIfCancellationRequested();
                    BehavioralMemoryOperation[] effects = orders[block.Id].Effects.Values.Where(e => e.TargetId == bank.Target.Id)
                        .OrderByDescending(e => e.Order).ToArray();
                    string[] image = bank.Registers.ToArray();
                    ulong written = 0;
                    foreach (var store in effects.OfType<BehavioralMemoryWriteOperation>())
                        written |= BankCells(block.Id, store.IndexValueId, image.Length);
                    if (written != 0)
                        for (int i = 0; i < image.Length; i++)
                        {
                            if ((written & (1UL << i)) == 0) continue;
                            if (dedicated.GetValueOrDefault(next[i]) is not HwMuxNode mux ||
                                mux.Condition != Pc(slots[block.Id]) || mux.ResultType != octet) throw Invalid();
                            image[i] = mux.WhenTrue;
                            next[i] = mux.WhenFalse;
                        }
                    Dictionary<string, (string Wire, BehavioralScalarType Type)> frame = frames[block.Id];
                    foreach (BehavioralMemoryOperation? effect in effects)
                    {
                        ulong possible = BankCells(block.Id, effect.IndexValueId, image.Length);
                        string Previous(string wire, int cell, string data)
                        {
                            if (dedicated.GetValueOrDefault(wire) is not HwMuxNode mux || mux.ResultType != octet ||
                                mux.WhenTrue != data) throw Invalid();
                            string condition = mux.Condition;
                            if (effect is BehavioralMemoryWriteOperation { GuardValueId: { } guard })
                            {
                                if (dedicated.GetValueOrDefault(condition) is not HwOperationNode
                                    { Opcode: "and", Operands: [var match, var enable] } ||
                                    enable != frame[guard].Wire) throw Invalid();
                                condition = match;
                            }
                            if (dedicated.GetValueOrDefault(condition) is not HwOperationNode
                                { Opcode: "eq", Operands: [var address, var constant] } ||
                                address != frame[effect.IndexValueId].Wire || constant != addresses[cell]) throw Invalid();
                            return mux.WhenFalse;
                        }
                        if (effect is BehavioralMemoryWriteOperation write)
                            for (int i = 0; i < image.Length; i++)
                            {
                                if ((possible & (1UL << i)) != 0)
                                    image[i] = Previous(image[i], i, frame[write.ValueId].Wire);
                            }
                        else if (effect is BehavioralMemoryReadOperation read)
                        {
                            string wire = frame[read.ResultValueId].Wire;
                            if (read.GuardValueId is { } predicate)
                            {
                                if (dedicated.GetValueOrDefault(wire) is not HwMuxNode gate ||
                                    gate.ResultType != octet || gate.Condition != frame[predicate].Wire ||
                                    gate.WhenFalse != frame[read.HoldValueId!].Wire) throw Invalid();
                                wire = gate.WhenTrue;
                            }
                            int first = System.Numerics.BitOperations.TrailingZeroCount(possible);
                            for (int i = image.Length - 1; i > first; i--)
                                if ((possible & (1UL << i)) != 0) wire = Previous(wire, i, image[i]);
                            if (wire != image[first]) throw Invalid();
                        }
                        else throw Invalid();
                    }
                    if (!image.SequenceEqual(bank.Registers)) throw Invalid();
                }
                if (!next.SequenceEqual(bank.Registers)) throw Invalid();
            }
        }

        HwHardwareContract contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, physical.Ports, physical.Timing, reset);
        HwModule module = new HwModule(moduleName, moduleName, contract.Ports, nodes.ToArray(), [], contract, origin,
            ClockDomains: [new(clock, HwClockEdge.Rising, resetSignal)]);
        return new("hwir/v0.1", moduleName, [module],
            toolchain with { HardwareLanguageProfile = HwClockedProfiles.TransactionFsm }, []);
    }

    private sealed class MemoryBank(BehavioralMemoryRegionTarget target, int ordinal)
    {
        internal BehavioralMemoryRegionTarget Target { get; } = target;
        internal string[] Registers { get; } = Names(target, ordinal);
        internal string[] Next { get; } = Names(target, ordinal);

        private static string[] Names(BehavioralMemoryRegionTarget target, int ordinal) =>
            Enumerable.Range(0, target.ElementCount).Select(i => $"cw_mem_{ordinal}_{i}").ToArray();
    }

    private static HwBitVectorType Type(BehavioralScalarType type) =>
        new(type.Width, type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned);
}
