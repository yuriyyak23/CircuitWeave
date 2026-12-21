using System.Collections.Immutable;
using System.Numerics;
using CircuitWeave.Frontend;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Bind one-hot phases before HWIR exists. A retained plan is checked against
/// the ordered SSA graph without running the grouping heuristic again.</summary>
internal static class RamAllocationPlanner
{
    // One bit per candidate keeps transitive dependency sets bounded even on long SSA chains.
    internal sealed record Candidate(RamUnitUse Use, string Opcode, BehavioralScalarType Type, BigInteger Bit, BigInteger Ancestors);

    internal sealed record SharingInputs(Dictionary<string, Candidate> Candidates,
        Dictionary<string, SortedSet<string>> Consumers);

    internal sealed class PreparedDemand
    {
        private sealed record Counts(int Add, int Mul);
        private Counts? counts;

        internal (int Add, int Mul) Get(BehavioralFunctionBoundary boundary, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Volatile.Read(ref counts) is { } existing) return (existing.Add, existing.Mul);
            var (add, mul) = CountDemand(boundary, token);
            var computed = new Counts(add, mul);
            var result = Interlocked.CompareExchange(ref counts, computed, null) ?? computed;
            return (result.Add, result.Mul);
        }
    }

    private static (int Add, int Mul) CountDemand(BehavioralFunctionBoundary boundary, CancellationToken token)
    {
        int add = 0, mul = 0;
        foreach (var block in boundary.Body.Blocks)
        {
            token.ThrowIfCancellationRequested();
            foreach (var instruction in block.Instructions)
                if (instruction.Opcode == BehavioralOpcode.Add) add++;
                else if (instruction.Opcode == BehavioralOpcode.Multiply) mul++;
        }
        token.ThrowIfCancellationRequested();
        return (add, mul);
    }

    // Per prepared BIR, sized ADD/MUL searches differ only in lane counts
    // and whether the registered bank reads exclude the address cone.
    // Publish only completed analyses. Each binding gets its own calendar.
    internal sealed class PreparedSharing
    {
        private readonly SharingInputs?[] slots = new SharingInputs?[2];

        internal SharingInputs Get(bool portConstrained, Func<SharingInputs> analyze)
        {
            ref var slot = ref slots[portConstrained ? 1 : 0];
            if (Volatile.Read(ref slot) is { } existing) return existing;
            var computed = analyze();
            return Interlocked.CompareExchange(ref slot, computed, null) ?? computed;
        }
    }

    internal static string? OriginalNode(BehavioralOpcode opcode, int phase, int position) =>
        opcode is BehavioralOpcode.Add or BehavioralOpcode.Subtract or BehavioralOpcode.Multiply or
            BehavioralOpcode.BitwiseAnd or BehavioralOpcode.BitwiseOr or BehavioralOpcode.BitwiseXor
            ? $"cw_alloc_{phase}_{position}" : null;

    internal static RamAllocationPlan Prepare(BehavioralFunctionBoundary boundary, string pin,
        string? opcode, RamAllocationPlan? retained, CancellationToken token, bool exploring = false,
        BehavioralStateSnapshotTransitionInterpreter.TransactionProgram? program = null)
    {
        token.ThrowIfCancellationRequested();
        if (program is not null && (!ReferenceEquals(program.Boundary, boundary) || program.Bound.BirSha256 != pin))
            throw Invalid();
        var body = boundary.Body;
        RamAllocationPlan WithDemand(RamAllocationPlan allocation)
        {
            var (add, mul) = program?.Demand.Get(boundary, token) ?? CountDemand(boundary, token);
            foreach (var unit in allocation.Units)
            {
                // Each steering group replaces N original operators by one.
                switch (unit.Opcode ?? opcode)
                {
                    case "add": add -= unit.Uses.Length - 1; break;
                    case "mul": mul -= unit.Uses.Length - 1; break;
                }
                if (opcode == "mul3") add++; // split-product recombination
            }
            if (add < 0 || mul < 0) throw Invalid();
            return allocation with { MinimumOperators = new(add, mul) };
        }
        if (body.Blocks.Count is < 2 or > 32 || boundary.MemoryTargets.Count is < 1 or > 4 ||
            boundary.MemoryTargets.Any(t => t.ElementOffset != 0 || t.ElementType.Width != 8 ||
                !RamAllocationPlan.SupportsBankDepth(t.ElementCount)) ||
            boundary.MemoryTargets.Select(t => t.BackingRegionId).Distinct(StringComparer.Ordinal).Count() !=
                boundary.MemoryTargets.Count)
            throw new InvalidDataException("RAM allocation requires bounded independent register banks.");
        var phases = program?.Bound.Phases ?? body.Blocks.Select((b, i) => new RamControlPhase(b.Id, i + 1, b.TrueTarget, b.FalseTarget))
            .ToImmutableArray();
        var banks = boundary.MemoryTargets.Select((t, i) => new RamRegisterBank(t.Id, i, t.ElementCount))
            .ToImmutableArray();
        if (retained is not null && (retained.BirSha256 != pin || retained.Opcode != opcode ||
            retained.Phases.IsDefault || !phases.SequenceEqual(retained.Phases) ||
            retained.Banks.IsDefault || !banks.SequenceEqual(retained.Banks) || retained.Units.IsDefault))
            throw Invalid();
        var policy = RamMemoryPortPolicy.Parse(opcode);
        string? registered = RamAllocationPlan.RegisteredOpcode(opcode);
        RamAllocationPlan BindPorts(ImmutableArray<RamSharedUnit> channels)
        {
            var result = new RamAllocationPlan(pin, opcode, phases, banks, channels);
            if (policy is null) return result;
            token.ThrowIfCancellationRequested();
            var prepared = program?.PortSchedule ?? new RamMemorySchedule.Prepared(
                BehavioralStateSnapshotTransitionInterpreter.BankLayouts(
                    boundary, phases, TransactionMemoryVersions.Check(boundary, token), token),
                TransactionLoopBound.Derive(boundary, pin, null));
            var schedule = result.BindMemoryPorts(prepared, policy, token, exploring && retained is null);
            if (retained is not null && !schedule.SameSchedule(retained.MemorySchedule)) throw Invalid();
            return result with { MemorySchedule = schedule };
        }
        if (retained is not null && (policy is null) != (retained.MemorySchedule is null)) throw Invalid();
        if (policy is not null && registered is null && !RamAllocationPlan.TryChannelCounts(opcode, out _, out _))
        {
            var portPlan = BindPorts([]);
            if (retained is null && exploring && portPlan.PhysicalPhaseCount() > RamAllocationPlan.MaximumPhysicalPhases)
                // With no shared FU choices, each bank read is placed at its
                // earliest legal cycle and commits follow the final read.
                // No alternate binding can reduce this phase count.
                throw new RamCapacityUnavailableException("Earliest port schedule exceeds the physical phase limit.");
            if (retained is not null && !retained.Units.IsEmpty || !portPlan.TryReservations(out _)) throw Invalid();
            return WithDemand(portPlan);
        }
        if (opcode is null)
        {
            if (retained is not null && !retained.Units.IsEmpty) throw Invalid();
            return WithDemand(retained ?? new(pin, null, phases, banks, []));
        }
        bool sized = RamAllocationPlan.TryChannelCounts(opcode, out int addCount, out int mulCount);
        Exception Unavailable(string message) => (sized || exploring) && retained is null
            ? new RamCapacityUnavailableException(message)
            : new InvalidDataException(message);
        bool combined = sized || (registered ?? opcode) == "add,mul";
        HashSet<string>? induction = null;
        if (registered is "add" or "add,mul" or "sub")
        {
            var loop = program?.Bound ?? TransactionLoopBound.Derive(boundary, pin, null);
            induction = new(StringComparer.Ordinal);
            foreach (var header in loop.AllLoops())
            {
                var counter = body.BlockArguments.Single(a => a.BlockId == header.Header && a.Id == header.InductionPhi);
                foreach (string id in header.Latches) induction.Add(counter.IncomingByPredecessor[id]);
            }
        }
        bool staged = registered is not null || opcode == "mul3";
        var wanted = (registered ?? opcode) switch
        {
            _ when combined => BehavioralOpcode.Add,
            "add" => BehavioralOpcode.Add, "sub" => BehavioralOpcode.Subtract,
            "mul" or "mul3" => BehavioralOpcode.Multiply, "and" => BehavioralOpcode.BitwiseAnd,
            "or" => BehavioralOpcode.BitwiseOr, "xor" => BehavioralOpcode.BitwiseXor,
            _ => throw Invalid()
        };
        SharingInputs AnalyzeSharing()
        {
            BigInteger neededByReads = BigInteger.Zero;
            var found = new Dictionary<string, Candidate>(StringComparer.Ordinal);
            var consumers = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            void Use(string id, string consumer)
            {
                if (!consumers.TryGetValue(id, out var rows)) consumers.Add(id, rows = new(StringComparer.Ordinal));
                rows.Add(consumer);
            }
            foreach (var phi in body.BlockArguments)
                foreach (var value in phi.IncomingByPredecessor.Values) Use(value, phi.Id);
            var memory = program is not null ? null : boundary.MemoryOperations.ToLookup(e => e.BlockId, StringComparer.Ordinal);
            foreach (var phase in phases)
            {
                var block = body.Blocks[phase.Phase - 1];
                var (instructions, effects, order) = program?.Orders[block.Id] ?? TransactionBlockOrder.Create(block, memory![block.Id]);
                // Block arguments and bank inputs cross a register. Within the block, reads
                // depend on the address and all preceding writes to the same bank.
                var paths = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
                var writes = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
                foreach (int position in order)
                {
                    token.ThrowIfCancellationRequested();
                    var ancestors = BigInteger.Zero;
                    void Input(string id, string destination)
                    {
                        Use(id, destination);
                        if (paths.TryGetValue(id, out var prior)) ancestors |= prior;
                    }
                    if (instructions.TryGetValue(position, out var inst))
                    {
                        foreach (string id in inst.Operands) Input(id, inst.Result);
                        if (induction?.Contains(inst.Result) != true && (inst.Opcode == wanted || combined && inst.Opcode == BehavioralOpcode.Multiply))
                        {
                            if (inst.Operands is not [var left, var right] || found.Count >= 3500) throw Invalid();
                            var use = new RamUnitUse(inst.Result, OriginalNode(inst.Opcode, phase.Phase, position)!, phase.Phase,
                                left, right, null, null, []);
                            var bit = BigInteger.One << found.Count;
                            found.Add(inst.Result, new(use, combined ? (inst.Opcode == BehavioralOpcode.Add ? "add" : "mul") : opcode == "mul3" ? "mul" : registered ?? opcode, inst.Type, bit, ancestors));
                            ancestors |= bit;
                        }
                        paths.Add(inst.Result, ancestors);
                        continue;
                    }
                    var effect = effects[position];
                    if (writes.TryGetValue(effect.TargetId, out var previous)) ancestors |= previous;
                    if (effect is BehavioralMemoryWriteOperation write)
                    {
                        string destination = $"{write.TargetId}@{write.OutputVersion}";
                        Input(write.IndexValueId, destination);
                        Input(write.ValueId, destination);
                        if (write.GuardValueId is { } guard) Input(guard, destination);
                        writes[write.TargetId] = ancestors;
                    }
                    else if (effect is BehavioralMemoryReadOperation read)
                    {
                        Input(read.IndexValueId, read.ResultValueId);
                        if (read.GuardValueId is { } predicate) Input(predicate, read.ResultValueId);
                        if (read.HoldValueId is { } hold) Input(hold, read.ResultValueId);
                        // The port stage precedes FU issue. Keep the entire same-block
                        // address and forwarding cone available combinationally.
                        if (policy is not null) neededByReads |= ancestors;
                        paths.Add(read.ResultValueId, ancestors);
                    }
                    else throw Invalid();
                }
                if (block.Condition is { } condition) Use(condition, $"branch:{block.Id}");
                foreach (string value in block.ReturnValues) Use(value, "cw_result");
            }
            if (!neededByReads.IsZero)
                foreach (var c in found.Values.Where(c => !(neededByReads & c.Bit).IsZero).ToArray())
                    found.Remove(c.Use.Result);
            token.ThrowIfCancellationRequested();
            return new(found, consumers);
        }
        var (candidates, uses) = program is not null && combined && !staged
            ? program.Sharing.Get(policy is not null, AnalyzeSharing)
            : AnalyzeSharing();
        if (candidates.Count < (staged ? 1 : 2))
            throw Unavailable(staged ? "No eligible operation for the requested registered unit." :
                "Requested capacity cannot be met because fewer than two matching operations occur in the BIR.");
        if (sized && candidates.Values.GroupBy(c => c.Opcode).Any(g => g.Select(c => (c.Type.Width, c.Type.IsSigned)).Distinct().Count() != 1))
            throw Unavailable("Requested capacity cannot be met because matching operations have incompatible width or signedness.");

        if (opcode == "mul3" && candidates.Values.Any(c => c.Type.Width is not (32 or 64)))
            throw Unavailable("Split MUL requires 32- or 64-bit wrapping operands.");
        // Contract all uses of each physical lane into one vertex. An SSA path
        // through unshared instructions, guarded writes or read forwarding still
        // contributes an edge. Block arguments already cut paths at registers.
        // This is also the retained-plan check, independent of the search order.
        bool Acyclic(List<List<Candidate>> lanes)
        {
            BigInteger pending = BigInteger.Zero;
            var vertices = new List<(BigInteger Members, BigInteger Inputs)>();
            foreach (var lane in lanes)
            {
                token.ThrowIfCancellationRequested();
                BigInteger members = 0, inputs = 0;
                foreach (var c in lane)
                {
                    if (!((pending | members) & c.Bit).IsZero) return false;
                    members |= c.Bit;
                    inputs |= c.Ancestors;
                }
                pending |= members;
                vertices.Add((members, inputs));
            }
            while (!pending.IsZero)
            {
                token.ThrowIfCancellationRequested();
                var prior = pending;
                foreach (var vertex in vertices)
                    if ((pending & vertex.Inputs).IsZero) pending &= ~vertex.Members;
                if (prior == pending) return false;
            }
            return true;
        }

        var selected = BigInteger.Zero;
        var dependencies = BigInteger.Zero;
        // Conservative fallback for a cyclic first assignment. The split product
        // must also have all operands ready before its launch phase.
        var multiplyBits = candidates.Values.Where(c => c.Opcode == "mul")
            .Aggregate(BigInteger.Zero, (bits, c) => bits | c.Bit);
        bool Independent(Candidate c) => (selected & c.Bit).IsZero && (staged ||
            (dependencies & c.Bit).IsZero &&
            (selected & c.Ancestors & (!staged && combined && c.Opcode == "add" ? ~multiplyBits : BigInteger.MinusOne)).IsZero);
        void SelectCandidate(Candidate c)
        {
            selected |= c.Bit;
            dependencies |= !staged && combined && c.Opcode == "add" ? c.Ancestors & ~multiplyBits : c.Ancestors;
        }
        var groups = new List<List<Candidate>>();
        var resources = candidates.Values.GroupBy(c => (c.Opcode, c.Type.Width, c.Type.IsSigned))
            .OrderBy(g => g.Key.Opcode, StringComparer.Ordinal).ThenBy(g => g.Key.Width).ThenBy(g => g.Key.IsSigned)
            .Select(g => (g.Key, Rows: g.GroupBy(c => c.Use.Phase).OrderBy(row => row.Key)
                .Select(row => row.ToArray()).ToArray())).ToArray();
        bool cyclicAttempt = false;
        if (retained is null && !staged)
        {
            // First try one lane per simultaneous issue, without assuming an
            // opcode ordering. Keep canonical pool and operand steering order.
            var calendar = new FunctionalUnitReservation.Calendar();
            foreach (var pool in resources)
            {
                token.ThrowIfCancellationRequested();
                var rows = pool.Rows;
                int peak = rows.Max(row => row.Length);
                int capacity = !sized ? peak : pool.Key.Opcode == "add" ? addCount : mulCount;
                if (capacity > peak) { groups.Clear(); break; }
                int start = groups.Count;
                // Use the same typed pool identity as retained allocation replay.
                string poolId = RamChannelPool.FormatResourceId(pool.Key.Opcode, pool.Key.Width, pool.Key.IsSigned);
                var descriptor = new ResourceDescriptor(poolId, ResourceKind.FunctionalUnit,
                    ResourceTimeDomain.EnabledCycles, poolId, capacity);
                var resource = new FunctionalUnitReservation(poolId, capacity, 0, 0, 1, 1, null);
                var lanes = Enumerable.Range(0, capacity).Select(_ => new List<Candidate>()).ToArray();
                foreach (var row in rows)
                foreach (var operation in row.Take(capacity))
                {
                    int phase = operation.Use.Phase;
                    if (!calendar.TryPlace(resource, descriptor, phase, phase, token, out _, out int lane))
                        throw Invalid();
                    lanes[lane].Add(operation);
                }
                groups.AddRange(lanes.Where(members => members.Count >= 2));
                if (sized && groups.Count - start != capacity) { groups.Clear(); break; }
            }
            cyclicAttempt = !Acyclic(groups);
            if (cyclicAttempt) groups.Clear();
        }
        bool checkedAssignment = groups.Count != 0;
        if (retained is null && !checkedAssignment)
        {
            foreach (var resource in resources)
            {
                var rows = resource.Rows;
                int available = rows.Max(row => row.Length);
                int width = sized ? (resource.Key.Opcode == "add" ? addCount : mulCount) : available;
                if (width > available)
                    throw Unavailable("Requested channel capacity exceeds simultaneous operations in the BIR.");
                // Every shared lane needs two distinct phases, and can accept
                // at most one issue per phase. Ignoring dependencies gives an
                // upper bound, so a deficit here is proven, not search exhaustion.
                if (sized && rows.Sum(row => Math.Min(width, row.Length)) < 2 * width)
                    throw Unavailable("Too few distinct phase issues to populate every requested shared lane.");
                var before = (selected, dependencies, count: groups.Count);
                for (int i = 0; i < width; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var group = sized
                        ? rows.Select(row => row.FirstOrDefault(Independent)).OfType<Candidate>().ToList()
                        : rows.Where(row => i < row.Length).Select(row => row[i])
                        .Where(Independent).ToList();
                    if (group.Count < 2) continue;
                    foreach (var c in group)
                    {
                        SelectCandidate(c);
                    }
                    groups.Add(group);
                }
                // A dense first lane can strand a singleton on a later lane. Keep successful
                // historical bindings stable. For an underfilled pool distribute independent
                // issues cyclically, at most once per phase on each lane.
                if (sized && groups.Count - before.count < width)
                {
                    groups.RemoveRange(before.count, groups.Count - before.count);
                    if (!Distribute(false, false) && !Distribute(true, false) &&
                        !Distribute(false, true) && !Distribute(true, true) &&
                        !Distribute(false, false, preferShallow: true))
                        throw new RamCapacityUnavailableException("Bounded channel search exhausted the bounded issue orders without a valid binding.", searchExhausted: true);

                    bool Distribute(bool reverse, bool reversePhases, bool preferShallow = false)
                    {
                        selected = before.selected;
                        dependencies = before.dependencies;
                        var lanes = Enumerable.Range(0, width).Select(_ => new List<Candidate>()).ToArray();
                        int cursor = 0;
                        foreach (var row in reversePhases ? rows.Reverse() : rows.AsEnumerable())
                        {
                            token.ThrowIfCancellationRequested();
                            int issued = 0;
                            // Keep successful historical assignments stable.
                            // One final bounded pass prefers smaller dependency
                            // cones, breaking ties in BIR order. The ordinary
                            // independence and cycle checks still decide legality.
                            var ordered = preferShallow ? row.OrderBy(c => BigInteger.PopCount(c.Ancestors))
                                : reverse ? row.Reverse() : row.AsEnumerable();
                            foreach (var candidate in ordered)
                            {
                                if (!Independent(candidate)) continue;
                                lanes[cursor].Add(candidate);
                                SelectCandidate(candidate);
                                cursor = (cursor + 1) % width;
                                if (++issued == width) break;
                            }
                        }
                        if (lanes.Any(lane => lane.Count < 2))
                            return false;
                        if (reversePhases)
                            foreach (var lane in lanes) lane.Reverse();
                        groups.AddRange(lanes);
                        return true;
                    }
                }
            }
        }
        else if (retained is not null)
        {
            foreach (var unit in retained.Units)
            {
                token.ThrowIfCancellationRequested();
                if (unit is null || unit.Uses.IsDefault || unit.Uses.Length < (staged ? 1 : 2) || unit.Uses.Length > phases.Length)
                    throw Invalid();
                var group = new List<Candidate>();
                foreach (var use in unit.Uses)
                {
                    if (use?.Result is null || !candidates.TryGetValue(use.Result, out var c) ||
                        staged && !Independent(c) ||
                        group.Count > 0 && (group[^1].Use.Phase >= c.Use.Phase || group[0].Opcode != c.Opcode ||
                            group[0].Type.Width != c.Type.Width || group[0].Type.IsSigned != c.Type.IsSigned)) throw Invalid();
                    SelectCandidate(c);
                    group.Add(c);
                }
                groups.Add(group);
            }
        }
        // Preserve existing shared bindings. A single static operation can issue
        // repeatedly across loop iterations and needs no steering mux. Only fill
        // missing registered opcodes. Schedule their dependencies below.
        if (staged && retained is null)
        {
            foreach (var pool in resources)
            {
                if (groups.Any(g => g[0].Opcode == pool.Key.Opcode)) continue;
                var single = pool.Rows.SelectMany(row => row).FirstOrDefault(Independent);
                if (single is null) continue;
                SelectCandidate(single);
                groups.Add([single]);
            }
        }
        if (!staged && !checkedAssignment && !Acyclic(groups))
        {
            if (retained is null && (exploring || sized))
                throw new RamCapacityUnavailableException("Bounded lane search produced a cyclic assignment.", searchExhausted: true);
            throw Invalid();
        }
        if (groups.Count == 0 || combined && groups.Select(g => g[0].Opcode).Distinct().Count() != 2)
        {
            if (retained is null && (sized || exploring) && (cyclicAttempt || staged &&
                resources.Any(pool => pool.Rows.Length >= 2)))
                throw new RamCapacityUnavailableException("Bounded lane search exhausted without a legal independent assignment.", searchExhausted: true);
            throw Unavailable("No compatible sharing group in distinct phases was selected.");
        }
        // Registered outputs break combinational paths. Within a block the bit
        // ordinal is the ordered BIR position, including memory forwarding edges.
        // Recompute the same earliest issue schedule when opening a retained plan.
        var offsets = new Dictionary<string, (int Cycle, string? Predecessor)>(StringComparer.Ordinal);
        if (staged)
        {
            int latency = RamAllocationPlan.UnitTiming(opcode)!.ResultLatency;
            foreach (var phase in groups.SelectMany(group => group).GroupBy(c => c.Use.Phase))
            {
                var ready = new List<(BigInteger Bit, int Cycle, string Result)>();
                foreach (var candidate in phase.OrderBy(c => c.Bit))
                {
                    token.ThrowIfCancellationRequested();
                    int issue = 0;
                    string? predecessor = null;
                    foreach (var producer in ready)
                        if (producer.Cycle > issue && !(candidate.Ancestors & producer.Bit).IsZero)
                            (issue, predecessor) = (producer.Cycle, producer.Result);
                    offsets.Add(candidate.Use.Result, (issue, predecessor));
                    ready.Add((candidate.Bit, FunctionalUnitReservation.ResultReadyAt(issue, latency), candidate.Use.Result));
                }
            }
        }
        var units = groups.Select((group, i) =>
        {
            string prefix = groups.Count == 1 ? "cw_ram_share_operand_" : $"cw_ram_share_operand_{i}_";
            var type = group[0].Type;
            return new RamSharedUnit(i == 0 ? "cw_ram_shared_fu" : $"cw_ram_shared_fu_{i}", type.Width, type.IsSigned,
                [.. group.Select((c, j) => c.Use with
                {
                    IssueOffset = offsets.GetValueOrDefault(c.Use.Result).Cycle,
                    ReadyAfter = offsets.GetValueOrDefault(c.Use.Result).Predecessor,
                    LeftMux = j == 0 ? null : $"{prefix}0_{j}",
                    RightMux = j == 0 ? null : $"{prefix}1_{j}",
                    Consumers = uses.TryGetValue(c.Use.Result, out var consumers) ? [.. consumers] : []
                })], combined || staged ? group[0].Opcode : null,
                RamAllocationPlan.UnitTiming(opcode));
        }).ToImmutableArray();
        if (retained is not null)
        {
            for (int i = 0; i < units.Length; i++)
            {
                var saved = retained.Units[i];
                if (saved with { Uses = units[i].Uses } != units[i]) throw Invalid();
                for (int j = 0; j < saved.Uses.Length; j++)
                {
                    var expected = units[i].Uses[j];
                    var actual = saved.Uses[j];
                    if (actual.Consumers.IsDefault || !actual.Consumers.SequenceEqual(expected.Consumers) ||
                        actual with { Consumers = expected.Consumers } != expected) throw Invalid();
                }
            }
            if (policy is not null) _ = BindPorts(units);
            if (!retained.TryReservations(out _) || !retained.MatchesChannelPolicy()) throw Invalid();
            return WithDemand(retained);
        }
        var plan = BindPorts(units);
        if (!plan.TryReservations(out _))
        {
            if (exploring || sized)
                throw new RamCapacityUnavailableException("Selected lanes violate phase readiness or reservation limits.", searchExhausted: true);
            throw Unavailable("Requested capacity violates the phase-derived occupancy or issue-interval reservation constraints.");
        }
        if (!plan.MatchesChannelPolicy())
            throw Unavailable("Requested addN,mulM capacity cannot be represented by the bound physical channels.");
        return WithDemand(plan);
    }

    private static InvalidDataException Invalid() =>
        new("RAM allocation differs from the pinned BIR, bank layout or independent phase assignments.");
}
