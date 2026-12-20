using System.Collections.Immutable;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Projects the admitted, non-overlapping RAM lowering into independently
/// checked enabled-cycle calendars. CFG transitions and carried memory versions remain
/// checked by the loop and memory witnesses at the allocation boundary.</summary>
internal static class RamScheduleProjection
{
    internal static void Verify(BehavioralFunctionBoundary boundary,
        IReadOnlyDictionary<string, TransactionBlockOrder> orders, RamAllocationPlan allocation,
        IReadOnlyDictionary<string, FunctionalUnitReservation> bindings, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (allocation.BirSha256 is not { Length: 64 } digest || !digest.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("RAM schedule lacks an exact BIR identity.");

        var memory = allocation.MemorySchedule;
        var accesses = (memory?.Accesses ?? []).ToDictionary(a => (a.Phase, a.Order));
        var units = allocation.Units.SelectMany(unit => unit.Uses.Select(use => (unit, use)))
            .ToDictionary(pair => pair.use.Result, StringComparer.Ordinal);
        var incomingRaw = (memory?.Dependencies ?? []).Where(d => !d.AcrossIteration &&
            d.Hazard == RamMemoryHazard.Raw).ToLookup(d => d.To);
        var memoryIndices = (memory?.Accesses ?? []).Select((access, index) => (access, index))
            .ToDictionary(pair => (pair.access.Phase, pair.access.Order), pair => pair.index);
        var accessOps = new Dictionary<int, string>();
        var intentOps = new Dictionary<int, string>();
        var usedUnits = new HashSet<string>(StringComparer.Ordinal);
        var usedAccesses = new HashSet<(int, int)>();

        for (int phase = 1; phase <= boundary.Body.Blocks.Count; phase++)
        {
            token.ThrowIfCancellationRequested();
            var block = boundary.Body.Blocks[phase - 1];
            if (phase > allocation.Phases.Length || allocation.Phases[phase - 1].Block != block.Id)
                throw new InvalidDataException("RAM phase differs from the admitted BIR.");
            var order = orders[block.Id];
            var operations = new List<ScheduleOperationProfile>();
            var assignments = new List<ScheduleAssignment>();
            var edges = new HashSet<ScheduleDependence>();
            var descriptors = new Dictionary<string, ResourceDescriptor>(StringComparer.Ordinal);
            var resources = new Dictionary<string, ScheduleResourceCapacity>(StringComparer.Ordinal);
            var resourceAliases = new Dictionary<(ResourceKind Kind, string Id), string>();
            var ready = new Dictionary<string, (string? Op, int Cycle)>(StringComparer.Ordinal);
            var legacyWrites = new Dictionary<string, List<(string? Op, int Cycle)>>(StringComparer.Ordinal);
            foreach (var argument in boundary.Body.BlockArguments.Where(a => a.BlockId == block.Id))
                ready.Add(argument.Id, (null, 0));
            if (block.Id == boundary.Body.EntryBlock)
                foreach (var state in boundary.StateCommits.SelectMany(s => s.Reads))
                    ready.Add(state.Value, (null, 0));

            (string? Op, int Cycle) Value(string id) => ready.TryGetValue(id, out var value) ? value :
                throw new InvalidDataException($"RAM schedule references unavailable BIR value '{id}'.");

            string Resource(ResourceKind kind, string id, string backing, int capacity, int interval)
            {
                if (resourceAliases.TryGetValue((kind, id), out string? alias))
                {
                    if (descriptors[alias].BackingId != backing || resources[alias].Capacity != capacity ||
                        resources[alias].IssueIntervalCycles != interval)
                        throw new InvalidDataException("RAM schedule disagrees on one resource's backing or capacity.");
                    return alias;
                }
                alias = FormattableString.Invariant($"r{resourceAliases.Count}");
                resourceAliases.Add((kind, id), alias);
                descriptors.Add(alias, new(alias, kind, ResourceTimeDomain.EnabledCycles, backing, capacity));
                resources.Add(alias, new(alias, capacity, interval));
                return alias;
            }

            string Operation(int start, int latency, string? resource = null, int? lane = null, int occupancy = 0)
            {
                string id = FormattableString.Invariant($"o{operations.Count}");
                operations.Add(new(id, latency, null, true, resource, occupancy));
                assignments.Add(new(id, start, resource, lane));
                return id;
            }

            void Depend((string? Op, int Cycle) from, string to, int separation, ScheduleDependenceKind kind)
            {
                if (from.Op is { } producer && producer != to)
                    edges.Add(new(producer, to, separation, 0, kind));
            }

            int Latency((string? Op, int Cycle) value) => value.Op is null ? 0 :
                operations[int.Parse(value.Op.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture)].ResultLatencyCycles!.Value;

            void BindValue(string id, string? op, int cycle)
            {
                if (!ready.TryAdd(id, (op, cycle)))
                    throw new InvalidDataException("RAM schedule redefines a BIR value.");
            }

            foreach (int position in order.Positions)
            {
                token.ThrowIfCancellationRequested();
                if (order.Instructions.TryGetValue(position, out var instruction))
                {
                    if (instruction.Opcode == BehavioralOpcode.Argument)
                    {
                        BindValue(instruction.Result, null, 0);
                        continue;
                    }
                    var operands = instruction.Operands.Select(Value).ToArray();
                    int earliest = operands.Select(v => v.Cycle).DefaultIfEmpty().Max();
                    int start = earliest, latency = 0, occupancy = 0;
                    string? resource = null;
                    int? lane = null;
                    if (units.TryGetValue(instruction.Result, out var selected))
                    {
                        if (selected.use.Phase != phase || !bindings.TryGetValue(instruction.Result, out var binding))
                            throw new InvalidDataException("RAM unit differs from BIR phase.");
                        usedUnits.Add(instruction.Result);
                        start = allocation.IssueCycle(selected.use);
                        if (start < earliest) throw new InvalidDataException("RAM unit launches before its operands are ready.");
                        latency = binding.ResultLatency;
                        occupancy = binding.Occupancy;
                        resource = Resource(ResourceKind.FunctionalUnit, binding.ResourceId, binding.ResourceId,
                            binding.Capacity, binding.IssueInterval);
                        lane = binding.Instance;
                    }
                    string op = Operation(start, latency, resource, lane, occupancy);
                    foreach (var operand in operands)
                        Depend(operand, op, Latency(operand), ScheduleDependenceKind.Value);
                    BindValue(instruction.Result, op, checked(start + latency));
                    continue;
                }

                if (!order.Effects.TryGetValue(position, out var effect))
                    throw new InvalidDataException("RAM schedule lacks an admitted effect.");
                if (memory is null)
                {
                    // Legacy allocation uses combinational register-bank reads and
                    // source-ordered forwarding, with one atomic commit per block.
                    var inputs = effect switch
                    {
                        BehavioralMemoryReadOperation oldRead => new[] { oldRead.IndexValueId, oldRead.GuardValueId, oldRead.HoldValueId },
                        BehavioralMemoryWriteOperation oldWrite => new[] { oldWrite.IndexValueId, oldWrite.ValueId, oldWrite.GuardValueId },
                        _ => throw new InvalidDataException("Unknown RAM effect.")
                    };
                    var values = inputs.OfType<string>().Select(Value).ToList();
                    if (effect is BehavioralMemoryReadOperation legacyRead)
                    {
                        if (legacyWrites.TryGetValue(effect.TargetId, out var previous))
                            values.AddRange(previous);
                        int cycle = values.Select(v => v.Cycle).DefaultIfEmpty().Max();
                        string op = Operation(cycle, 0);
                        foreach (var value in values)
                            Depend(value, op, Latency(value), ScheduleDependenceKind.Value);
                        BindValue(legacyRead.ResultValueId, op, cycle);
                    }
                    else
                    {
                        int cycle = values.Select(v => v.Cycle).DefaultIfEmpty().Max();
                        string intent = Operation(cycle, 0);
                        foreach (var value in values)
                            Depend(value, intent, Latency(value), ScheduleDependenceKind.Value);
                        if (!legacyWrites.TryGetValue(effect.TargetId, out var previous))
                            legacyWrites.Add(effect.TargetId, previous = []);
                        previous.Add((intent, cycle));
                    }
                    continue;
                }
                if (
                    !accesses.TryGetValue((phase, position), out var access) ||
                    access.Region != boundary.MemoryTargets.Single(t => t.Id == effect.TargetId).BackingRegionId ||
                    access.Address != effect.IndexValueId || access.InputVersion != effect.InputVersion)
                    throw new InvalidDataException("RAM access differs from the admitted BIR.");
                usedAccesses.Add((phase, position));
                int index = memoryIndices[(phase, position)];
                string backing = $"bank:{access.Bank}:{access.Region}";
                if (effect is BehavioralMemoryReadOperation read && access.OutputVersion is null &&
                    access.Data == read.ResultValueId && access.Guard == read.GuardValueId)
                {
                    var inputs = new[] { read.IndexValueId, read.GuardValueId, read.HoldValueId }
                        .OfType<string>().Select(Value).ToList();
                    foreach (var dependency in incomingRaw[index].Where(d => memory!.Accesses[d.From].Phase == phase))
                    {
                        if (!intentOps.TryGetValue(dependency.From, out string? intent))
                            throw new InvalidDataException("RAM forwarding producer is unavailable.");
                        inputs.Add((intent, 0));
                    }
                    if (inputs.Any(v => v.Cycle > access.Cycle))
                        throw new InvalidDataException("RAM read launches before its address, guard or forwarded data is ready.");
                    string resource = Resource(ResourceKind.MemoryReadPort, $"bank:{access.Bank}", backing, 1, 1);
                    string op = Operation(access.Cycle, 1, resource, access.Lane, 1);
                    foreach (var input in inputs)
                    {
                        Depend(input, op, Latency(input), ScheduleDependenceKind.Value);
                    }
                    accessOps.Add(index, op);
                    BindValue(read.ResultValueId, op, checked(access.Cycle + 1));
                }
                else if (effect is BehavioralMemoryWriteOperation write && access.OutputVersion == write.OutputVersion &&
                    access.Data == write.ValueId && access.Guard == write.GuardValueId)
                {
                    var inputs = new[] { write.IndexValueId, write.ValueId, write.GuardValueId }
                        .OfType<string>().Select(Value).ToArray();
                    int earliest = inputs.Select(v => v.Cycle).DefaultIfEmpty().Max();
                    if (earliest > access.Cycle)
                        throw new InvalidDataException("RAM write commits before its operands are ready.");
                    // Forwarding uses the logical write's operands before the physical
                    // atomic commit. Keep these two events distinct.
                    string intent = Operation(earliest, 0);
                    foreach (var input in inputs)
                    {
                        Depend(input, intent, Latency(input), ScheduleDependenceKind.Value);
                    }
                    intentOps.Add(index, intent);
                    string resource = Resource(ResourceKind.MemoryWritePort, $"bank:{access.Bank}", backing,
                        memory!.Policy.WritePorts, 1);
                    string op = Operation(access.Cycle, 0, resource, access.Lane, 1);
                    Depend((intent, earliest), op, 0, ScheduleDependenceKind.Control);
                    accessOps.Add(index, op);
                }
                else throw new InvalidDataException("RAM access kind or SSA version differs from the BIR.");
            }

            if (memory is not null)
                foreach (var dependency in memory.Dependencies.Where(d => !d.AcrossIteration &&
                    memory.Accesses[d.From].Phase == phase && memory.Accesses[d.To].Phase == phase))
                {
                    // RAW is forwarded from the write intent to the read. WAR and
                    // WAW constrain the physical commit, with ordered same-edge writes.
                    if (dependency.Hazard == RamMemoryHazard.Raw) continue;
                    var from = memory.Accesses[dependency.From];
                    edges.Add(new(accessOps[dependency.From], accessOps[dependency.To],
                        from.OutputVersion is null ? 1 : 0, 0,
                        from.OutputVersion is null ? ScheduleDependenceKind.EffectOrder : ScheduleDependenceKind.Control));
                }

            int commit = allocation.CommitOffset(phase);
            string commitOp = Operation(commit, 0);
            for (int i = 0; i < operations.Count - 1; i++)
                edges.Add(new(operations[i].Id, commitOp, operations[i].ResultLatencyCycles!.Value,
                    0, ScheduleDependenceKind.Control));
            var problem = new ScheduleProblemInput(FormattableString.Invariant($"bir:{digest}:phase:{phase}"), 0, null,
                [.. operations], [.. edges.OrderBy(e => e.ProducerId, StringComparer.Ordinal)
                    .ThenBy(e => e.ConsumerId, StringComparer.Ordinal).ThenBy(e => e.Kind)
                    .ThenBy(e => e.MinimumSeparationCycles)],
                [.. resources.Values]);
            var certificate = new ScheduleCertificate(
                ScheduleCertificateVerifier.ComputeEnabledCyclesDigest(problem, descriptors, token), [.. assignments]);
            var check = ScheduleCertificateVerifier.VerifyEnabledCycles(problem, certificate, descriptors, token);
            if (!check.Feasible)
                throw new InvalidDataException($"RAM phase {phase} schedule rejected: {check.Refusal}");
        }
        if (usedUnits.Count != units.Count || usedAccesses.Count != accesses.Count)
            throw new InvalidDataException("RAM schedule contains unconsumed bindings.");
    }
}
