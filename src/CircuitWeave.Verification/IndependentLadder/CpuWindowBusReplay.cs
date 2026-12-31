using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Observes a bounded normal instruction window against the external byte bus.</summary>
public static class CpuWindowBusReplay
{
    public static ImmutableArray<CpuWindowFrame> Observe(ClockedStateEvaluator graph,
        CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (graph is null || plan is null || plan.AttemptId == Guid.Empty ||
            string.IsNullOrWhiteSpace(plan.SemanticId) || graph.SemanticId != plan.SemanticId ||
            initialImage.Length != 65_536 || plan.Frames.IsDefault ||
            plan.Frames.Length is < 2 or > 64 || plan.Schedules.IsDefault ||
            plan.Schedules.Length != plan.Frames.Length)
            throw Refuse("Invalid window identity, image or frame count.");

        var inputs = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal)
        {
            ["start"] = new(1), ["response_valid"] = new(1), ["read_data"] = new(8)
        };
        var outputs = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal)
        {
            ["request"] = new(1), ["write"] = new(1), ["retired"] = new(1), ["fault"] = new(1),
            ["address"] = new(16), ["write_data"] = new(8), ["pc"] = new(16), ["phase"] = new(8),
            ["low"] = new(8), ["high"] = new(8), ["cycles"] = new(8), ["next_pc"] = new(16),
            ["opcode"] = new(8), ["ordinal"] = new(8), ["gap"] = new(8)
        };
        bool mixed = plan.CmaComplement is not null;
        if (mixed)
        {
            outputs.Add("accumulator", new(8));
            outputs.Add("next_accumulator", new(8));
        }
        static bool TypesMatch(IReadOnlyDictionary<string, HwBitVectorType> actual,
            IReadOnlyDictionary<string, HwBitVectorType> expected) =>
            actual.Count == expected.Count && expected.All(p => actual.TryGetValue(p.Key, out var type) && type == p.Value);
        if (!TypesMatch(graph.InputTypes, inputs) || !TypesMatch(graph.OutputTypes, outputs))
            throw Refuse("Window graph interface differs from the external bus profile.");

        static bool DigestValid(string? value) => value is { Length: 64 } &&
            value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        byte[] image = initialImage.ToArray();
        ScheduleMemoryPortConstraint? target = null;
        int interval = 0;
        var calendars = new Dictionary<int, string>?[plan.Frames.Length];
        for (int i = 0; i < plan.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var frame = plan.Frames[i];
            if (frame is null || frame.AttemptId != plan.AttemptId || frame.Ordinal != i ||
                !DigestValid(frame.InitialImageSha256) || !DigestValid(frame.ResultImageSha256) ||
                !DigestValid(frame.SourceSha256) || !DigestValid(frame.CanonicalBirSha256) ||
                (frame.EffectMapSha256 is not null && !DigestValid(frame.EffectMapSha256)) ||
                (i > 0 && (frame.ProgramCounter != plan.Frames[i - 1].NextPc ||
                            frame.InitialImageSha256 != plan.Frames[i - 1].ResultImageSha256 ||
                            frame.Accumulator != (plan.Frames[i - 1].NextAccumulator ?? plan.Frames[i - 1].Accumulator))))
                throw Refuse($"Frame {i} has inconsistent identity or state lineage.");
            var schedule = plan.Schedules[i];
            if (frame.Write is null)
            {
                if (schedule is not null || frame.Cycles != 4 ||
                    frame.NextPc != unchecked((ushort)(frame.ProgramCounter + 1)) ||
                    frame.Reads.IsDefault || frame.Reads.Length != 1 ||
                    frame.Reads[0] != new StaOracleRead(frame.ProgramCounter, frame.IsCma() ? (byte)0x2F : (byte)0))
                    throw Refuse($"Fetch-only frame {i} is malformed.");
                continue;
            }
            if (schedule?.Problem?.BirIntent is not { } intent || schedule.Certificate is null ||
                intent.TypedBodyDigest != frame.CanonicalBirSha256 || intent.SymbolDigest != graph.Origin.IdentityDigest ||
                schedule.Problem.MemoryPorts.IsDefault || schedule.Problem.MemoryPorts.Length != 1 ||
                schedule.Problem.MemoryPorts[0] is not { ResourceId: "memory", ReadLatencyCycles: >= 0 and <= 30 } memory ||
                schedule.Problem.Resources.IsDefault)
                throw Refuse($"STA frame {i} has no matching typed calendar.");
            var resources = schedule.Problem.Resources.Where(r => r is not null && r.Id == "memory").ToArray();
            if (resources.Length != 1)
                throw Refuse($"STA frame {i} requires one memory resource.");
            int currentInterval = resources[0].IssueIntervalCycles;
            var check = schedule.CheckMemoryCalendar(intent, memory, currentInterval, 0, memory.ReadLatencyCycles + 1);
            if (!check.Feasible || (target is not null && (target != memory || interval != currentInterval)))
                throw Refuse($"STA frame {i} calendar or memory target differs. {check.Refusal}");
            target = memory;
            interval = currentInterval;
            var assignments = schedule.Certificate.Assignments.ToDictionary(a => a.OperationId, a => a.StartCycle,
                StringComparer.Ordinal);
            calendars[i] = new[] { "step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator" }
                .ToDictionary(id => assignments[id], id => id);
            if (schedule.RetirementCycle is < 1 or > 254 ||
                calendars[i]!.Keys.Any(c => c < 0 || c > schedule.RetirementCycle))
                throw Refuse($"STA frame {i} exceeds the bounded calendar.");
        }
        if (target is null) throw Refuse("The window requires an explicit STA memory target.");

        _ = CpuWindowPlan.ExpectationDigest(plan.AttemptId, plan.Frames);
        var dispatch = plan.CertifyDispatch(token);
        int pcLatency = plan.Schedules[0]!.Problem.Operations.Single(op => op.Id == "step.next-pc")
            .ResultLatencyCycles!.Value;
        int addressLatency = plan.Schedules[0]!.Problem.Operations.Single(op => op.Id == "sta.form-address")
            .ResultLatencyCycles!.Value;
        var gaps = dispatch.Gaps;
        var reservations = dispatch.Reservations.Where(row => row.ResourceId == target.ResourceId)
            .ToDictionary(row => row.IssueCycle);
        var arithmetic = dispatch.Reservations.Where(row => row.ResourceId != target.ResourceId)
            .ToLookup(row => checked(row.CompletionCycle - 1));
        var pcIssues = dispatch.Reservations.Where(row => row.OperationId.EndsWith(".step.next-pc", StringComparison.Ordinal))
            .ToDictionary(row => row.IssueCycle);
        var delayedAddressIssues = dispatch.Reservations.Where(row =>
            row.OperationId.EndsWith(".sta.form-address", StringComparison.Ordinal) && addressLatency == 2)
            .Select(row => row.IssueCycle).ToHashSet();
        var delayedOperandIssues = dispatch.Reservations.Where(row => plan.OperandAddress?.ResultLatencyCycles == 2 &&
            (row.OperationId.EndsWith(".sta.low-address", StringComparison.Ordinal) ||
             row.OperationId.EndsWith(".sta.high-address", StringComparison.Ordinal)))
            .ToDictionary(row => row.IssueCycle);
        bool earlyOperandAddress = plan.UsesEarlyOperandAddress();
        int edge = 0;
        var observations = ImmutableArray.CreateBuilder<CpuWindowFrame>(plan.Frames.Length);
        var signals = new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["start"] = 0, ["response_valid"] = 0, ["read_data"] = 0
        };
        var state = graph.Evaluate(outputs.Keys.ToDictionary(k => k, _ => 0UL, StringComparer.Ordinal),
            signals, enabled: true, reset: true, token);
        if (state["phase"] != 0 || state["pc"] != plan.Frames[0].ProgramCounter ||
            mixed && state["accumulator"] != plan.Frames[0].Accumulator ||
            state["ordinal"] != 0 || state["request"] != 0 || state["retired"] != 0 || state["fault"] != 0)
            throw Refuse("Reset did not establish the initial window state.");
        signals["start"] = 1;
        state = graph.Evaluate(state, signals, enabled: true, reset: false, token);
        signals["start"] = 0;

        static bool SameState(IReadOnlyDictionary<string, ulong> left, IReadOnlyDictionary<string, ulong> right) =>
            left.Count == right.Count &&
            left.All(output => right.TryGetValue(output.Key, out ulong value) && value == output.Value);

        // A disabled edge advances neither the physical calendar nor the RAM.
        // Present the same inputs again on the enabled edge, including valid data.
        void RequireHold(int frame, int cycle)
        {
            var held = graph.Evaluate(state, signals, enabled: false, reset: false, token);
            if (!SameState(state, held))
                throw Refuse($"Frame {frame} changed across a disabled edge at {cycle}.");
            state = held;
        }

        // Evaluate from the current register snapshot without advancing the good
        // trace or mutating its memory. This also covers faults after earlier
        // retirements, using the bytes of the current committed image.
        void CheckResponseRefusal(int frame, int cycle, ulong valid, ulong data, bool checkDisabledEdge)
        {
            var bad = new Dictionary<string, ulong>(StringComparer.Ordinal)
            {
                ["start"] = 0, ["response_valid"] = valid, ["read_data"] = data
            };
            if (checkDisabledEdge && !SameState(state, graph.Evaluate(state, bad, enabled: false, reset: false, token)))
                throw Refuse($"Frame {frame} latched a response fault on a disabled edge at {cycle}.");

            void RequireFault(IReadOnlyDictionary<string, ulong> observed)
            {
                if (observed["fault"] != 1 || observed["request"] != 0 || observed["write"] != 0 ||
                    observed["retired"] != 0 || observed["phase"] != 0 || observed["gap"] != 0 ||
                    observed["pc"] != state["pc"] || observed["ordinal"] != state["ordinal"] ||
                    observed["cycles"] != state["cycles"] || observed["opcode"] != state["opcode"] ||
                    mixed && (observed["accumulator"] != state["accumulator"] ||
                        observed["next_accumulator"] != state["next_accumulator"]) ||
                    observed["low"] != state["low"] || observed["high"] != state["high"])
                    throw Refuse($"Frame {frame} did not suppress retirement and writes after a bad response at {cycle}.");
            }

            var faulted = graph.Evaluate(state, bad, enabled: true, reset: false, token);
            RequireFault(faulted);
            bad["start"] = bad["response_valid"] = 1;
            RequireFault(graph.Evaluate(faulted, bad, enabled: true, reset: false, token));
        }

        for (int i = 0; i < plan.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            CpuWindowFrame expected = plan.Frames[i];
            ushort pc = expected.ProgramCounter;
            string initialSha = Digest(image);
            byte opcode = image[pc];
            bool sta = opcode == 0x32;
            bool cma = opcode == 0x2F;
            byte nextAccumulator = cma ? unchecked((byte)~expected.Accumulator) : expected.Accumulator;
            if (initialSha != expected.InitialImageSha256 || opcode is not (0 or 0x32 or 0x2F) ||
                cma != expected.IsCma() || cma && !mixed ||
                sta != (expected.Write is not null) || (sta != (calendars[i] is not null)))
                throw Refuse($"Frame {i} opcode or image version differs.");
            var expectedReads = ImmutableArray.CreateBuilder<StaOracleRead>(sta ? 3 : 1);
            expectedReads.Add(new(pc, opcode));
            StaOracleWrite? expectedWrite = null;
            if (sta)
            {
                ushort lo = unchecked((ushort)(pc + 1)), hi = unchecked((ushort)(pc + 2));
                expectedReads.Add(new(lo, image[lo]));
                expectedReads.Add(new(hi, image[hi]));
                expectedWrite = new((ushort)(image[lo] | image[hi] << 8), expected.Accumulator);
            }
            if (expected.Reads.IsDefault || !expectedReads.SequenceEqual(expected.Reads) || expectedWrite != expected.Write ||
                expected.NextPc != unchecked((ushort)(pc + (sta ? 3 : 1))) || expected.Cycles != (sta ? 13 : 4))
                throw Refuse($"Frame {i} differs from the architectural oracle.");

            var reads = ImmutableArray.CreateBuilder<StaOracleRead>(sta ? 3 : 1);
            StaOracleWrite? write = null;
            var responses = new Dictionary<int, byte>();
            bool checkedUnsolicitedResponse = false;
            int retirement = sta ? plan.Schedules[i]!.RetirementCycle :
                cma ? CpuWindowSchedule.CmaRetirementCycle(plan.Schedules[0]!, plan.CmaComplement!) :
                    CpuWindowSchedule.NopRetirementCycle(plan.Schedules[0]!);
            bool overlap = sta && plan.Schedules[i]!.IsNextPcOverlapped();
            bool storeAccepted = false;
            for (int c = 0; c <= retirement; c++, edge++)
            {
                token.ThrowIfCancellationRequested();
                if (state["phase"] != (ulong)(c + 1) || state["pc"] != pc ||
                    mixed && state["accumulator"] != expected.Accumulator ||
                    state["ordinal"] != (ulong)i || state["fault"] != 0 ||
                    state["gap"] != 0 || state["retired"] != (i > 0 && c == 0 && gaps[i - 1] == 0 ? 1UL : 0UL))
                    throw Refuse($"Frame {i} has unexpected control before edge {c}.");
                if (pcIssues.TryGetValue(edge, out var pcIssue) &&
                    (pcIssue.OperationId != FormattableString.Invariant($"i{i}.step.next-pc") ||
                     state["opcode"] != opcode))
                    throw Refuse($"Frame {i} PC FU operands differ at issue edge {edge}.");
                string? op = null;
                if (sta) calendars[i]!.TryGetValue(c, out op);
                else if (c == 0) op = "step.fetch-opcode";
                bool request = op is not null;
                bool occupied = reservations.Remove(edge, out var port);
                if (occupied != request || request &&
                    (port!.ResourceInstance != 0 || port.OperationId != FormattableString.Invariant($"i{i}.{op}") ||
                     port.OccupancyCycles != (op == "sta.write-accumulator" ? 1 : target.ReadLatencyCycles + 1)))
                    throw Refuse($"The physical request differs from the joined memory reservation at edge {edge}.");
                bool isWrite = op == "sta.write-accumulator";
                if (state["request"] != (request ? 1UL : 0UL) || state["write"] != (isWrite ? 1UL : 0UL))
                    throw Refuse($"Frame {i} request or direction differs at edge {c}.");
                if (isWrite)
                {
                    signals["response_valid"] = signals["read_data"] = 0;
                    RequireHold(i, c);
                }
                if (request)
                {
                    ushort address = checked((ushort)state["address"]);
                    if (isWrite)
                    {
                        byte data = checked((byte)state["write_data"]);
                        if (write is not null || reads.Count != 3 || expectedWrite != new StaOracleWrite(address, data))
                            throw Refuse($"Frame {i} has an unexpected or duplicate write.");
                        write = new(address, data);
                        image[address] = data;
                    }
                    else
                    {
                        int index = op switch { "step.fetch-opcode" => 0, "sta.read-low" => 1,
                            "sta.read-high" => 2, _ => throw Refuse("Unknown bus operation.") };
                        byte data = image[address];
                        if (index != reads.Count || index >= expectedReads.Count ||
                            expectedReads[index] != new StaOracleRead(address, data))
                            throw Refuse($"Frame {i} read {index} differs.");
                        reads.Add(new(address, data));
                        if (!responses.TryAdd(checked(c + target.ReadLatencyCycles), data))
                            throw Refuse("Multiple read responses share an edge.");
                    }
                }
                bool response = responses.Remove(c, out byte responseData);
                signals["response_valid"] = response ? 1UL : 0UL;
                signals["read_data"] = response ? responseData : 0UL;
                if (response)
                {
                    CheckResponseRefusal(i, c, 0, responseData, checkDisabledEdge: false);
                    CheckResponseRefusal(i, c, 1, (byte)(responseData ^ 1), checkDisabledEdge: true);
                }
                else if (!checkedUnsolicitedResponse && c < retirement && write is null)
                {
                    CheckResponseRefusal(i, c, 1, 0, checkDisabledEdge: false);
                    checkedUnsolicitedResponse = true;
                }
                if (overlap && c == retirement - 1 && (!isWrite || storeAccepted))
                    throw Refuse($"Frame {i} lacks the overlapped store at edge {c}.");
                if (overlap && c == retirement && (!storeAccepted || state["next_pc"] != expected.NextPc))
                    throw Refuse($"Frame {i} retired without an accepted store and captured PC.");
                if (!isWrite && (response || c == retirement)) RequireHold(i, c);
                ulong previousNextPc = state["next_pc"];
                ulong previousNextAccumulator = mixed ? state["next_accumulator"] : 0;
                ulong previousAddress = state["address"];
                bool HasAddressOperands() => sta && state["opcode"] == opcode && reads.Count == 3 &&
                    state["low"] == reads[1].Value && state["high"] == reads[2].Value;
                bool delayedAddressIssue = delayedAddressIssues.Contains(edge);
                bool delayedOperandIssue = delayedOperandIssues.TryGetValue(edge, out var operandIssue);
                if (delayedOperandIssue && earlyOperandAddress)
                {
                    bool lowIssue = operandIssue!.OperationId == FormattableString.Invariant($"i{i}.sta.low-address");
                    bool highIssue = operandIssue!.OperationId == FormattableString.Invariant($"i{i}.sta.high-address");
                    if ((!lowIssue && !highIssue) || (highIssue && !sta) || !response ||
                        responseData != (lowIssue ? opcode : expectedReads[1].Value))
                        throw Refuse($"The early operand issue lacks its certified response at edge {edge}.");
                }
                if (delayedAddressIssue && !HasAddressOperands())
                    throw Refuse($"The address FU operands differ at issue edge {edge}.");
                var next = graph.Evaluate(state, signals, enabled: true, reset: false, token);
                if (write is not null)
                {
                    // This command is already registered and accepted on this edge.
                    // A late response cannot retroactively suppress its retirement.
                    var late = new Dictionary<string, ulong>(StringComparer.Ordinal)
                    {
                        ["start"] = 0, ["response_valid"] = 1, ["read_data"] = 0xff
                    };
                    if (!SameState(next, graph.Evaluate(state, late, enabled: true, reset: false, token)))
                        throw Refuse($"Frame {i} changed an accepted store due to a late response at {c}.");
                }
                state = next;
                if (delayedAddressIssue && (!HasAddressOperands() || state["address"] != previousAddress || state["request"] != 0))
                    throw Refuse($"The address FU changed state before completion at edge {edge}.");
                if (delayedOperandIssue && (state["opcode"] != opcode || state["address"] != previousAddress ||
                    state["request"] != 0 || state["write"] != 0))
                    throw Refuse($"The operand request appeared before its address completed at edge {edge}.");
                bool pcCaptured = false;
                bool accumulatorCaptured = false;
                var completing = arithmetic[edge];
                if (completing.Count() > 1 && !cma && (sta || !earlyOperandAddress))
                    throw Refuse($"Unexpected simultaneous FU completions at edge {edge}.");
                foreach (var unit in completing)
                {
                    int operandOffset = unit.OperationId == FormattableString.Invariant($"i{i}.sta.low-address") ? 1 :
                        unit.OperationId == FormattableString.Invariant($"i{i}.sta.high-address") ? 2 : 0;
                    if (operandOffset != 0)
                    {
                        if (plan.OperandAddress is not { } addressUnit ||
                            (!sta && (operandOffset != 1 || !earlyOperandAddress)) ||
                            unit.ResourceId != addressUnit.RequiredResourceId || unit.ResourceInstance != 0 ||
                            unit.OccupancyCycles != addressUnit.ResourceOccupancyCycles ||
                            unit.CompletionCycle != unit.IssueCycle + addressUnit.ResultLatencyCycles)
                            throw Refuse($"The operand-address FU reservation differs at edge {edge}.");
                        if (sta
                            ? state["request"] != 1 || state["write"] != 0 ||
                                state["address"] != unchecked((ushort)(pc + operandOffset))
                            : state["request"] != 0 || state["write"] != 0 || state["address"] != previousAddress ||
                                state["retired"] != 0)
                            throw Refuse($"The operand-address FU capture differs at edge {edge}.");
                    }
                    else if (unit.OperationId == FormattableString.Invariant($"i{i}.cma.complement"))
                    {
                        if (!cma || plan.CmaComplement is not { } complement || c != retirement - 1 ||
                            unit.ResourceId != complement.RequiredResourceId || unit.ResourceInstance != 0 ||
                            unit.OccupancyCycles != complement.ResourceOccupancyCycles ||
                            unit.CompletionCycle != unit.IssueCycle + complement.ResultLatencyCycles ||
                            state["next_accumulator"] != nextAccumulator)
                            throw Refuse($"The complement FU capture differs at edge {edge}.");
                        accumulatorCaptured = true;
                    }
                    else if (unit.OperationId == FormattableString.Invariant($"i{i}.sta.form-address"))
                    {
                        if (!HasAddressOperands() || expectedWrite is null || state["address"] != expectedWrite.Address ||
                            state["next_pc"] != previousNextPc)
                            throw Refuse($"The address FU capture differs at edge {edge}.");
                    }
                    else if (unit.OperationId != FormattableString.Invariant($"i{i}.step.next-pc") ||
                        unit.CompletionCycle != unit.IssueCycle + pcLatency ||
                        state["opcode"] != opcode ||
                        state["next_pc"] != expected.NextPc)
                        throw Refuse($"The PC FU capture differs at edge {edge}.");
                    else
                        pcCaptured = true;
                }
                if (overlap && c == retirement - 1)
                {
                    if (!pcCaptured || state["pc"] != pc || state["ordinal"] != (ulong)i || state["retired"] != 0)
                        throw Refuse($"Frame {i} committed architectural state before the overlapped store completed.");
                    storeAccepted = true;
                }
                else if (isWrite)
                    storeAccepted = true;
                if (!pcCaptured && state["next_pc"] != previousNextPc)
                    throw Refuse($"The PC result changed without a reservation at edge {edge}.");
                if (mixed && !accumulatorCaptured && state["next_accumulator"] != previousNextAccumulator)
                    throw Refuse($"The accumulator result changed without a reservation at edge {edge}.");
            }
            bool more = i + 1 < plan.Frames.Length;
            bool immediate = more && gaps[i] == 0;
            string resultSha = Digest(image);
            if (state["retired"] != 1 || state["fault"] != 0 || state["opcode"] != opcode ||
                mixed && state["accumulator"] != nextAccumulator ||
                state["pc"] != expected.NextPc || state["next_pc"] != expected.NextPc ||
                state["cycles"] != (ulong)expected.Cycles || state["ordinal"] != (ulong)(i + 1) ||
                state["phase"] != (immediate ? 1UL : 0UL) || state["request"] != (immediate ? 1UL : 0UL) ||
                state["write"] != 0 || (immediate && state["address"] != expected.NextPc) ||
                state["gap"] != (ulong)gaps[i] ||
                reads.Count != expectedReads.Count || write != expectedWrite || responses.Count != 0 ||
                (sta && (state["low"] != reads[1].Value || state["high"] != reads[2].Value)) ||
                resultSha != expected.ResultImageSha256)
                throw Refuse($"Frame {i} retirement or effects differ.");
            observations.Add(new(plan.AttemptId, i, pc, expected.Accumulator, initialSha, resultSha,
                checked((ushort)state["pc"]), checked((int)state["cycles"]), reads.ToImmutable(), write,
                expected.SourceSha256, expected.CanonicalBirSha256, expected.EffectMapSha256)
            { NextAccumulator = cma ? checked((byte)state["accumulator"]) : null });
            signals["response_valid"] = signals["read_data"] = 0;
            for (int wait = gaps[i]; wait > 0; wait--)
            {
                token.ThrowIfCancellationRequested();
                if (reservations.ContainsKey(edge) || arithmetic.Contains(edge))
                    throw Refuse($"Retirement {i} holds a command in the dispatch gap.");
                edge++;
                state = graph.Evaluate(state, signals, enabled: true, reset: false, token);
                if (state["gap"] != (ulong)(wait - 1) || state["request"] != (wait == 1 ? 1UL : 0UL) ||
                    state["phase"] != (wait == 1 ? 1UL : 0UL) || state["write"] != 0 || state["fault"] != 0 ||
                    state["retired"] != 0 || state["pc"] != expected.NextPc || state["ordinal"] != (ulong)i + 1 ||
                    mixed && state["accumulator"] != nextAccumulator ||
                    (wait == 1 && state["address"] != expected.NextPc))
                    throw Refuse($"Instruction {i} released a reserved resource early or duplicated a commit.");
            }
        }
        token.ThrowIfCancellationRequested();
        if (edge != dispatch.EnabledEdges || reservations.Count != 0 || arithmetic.Any(group => group.Key >= edge))
            throw Refuse("The final retirement left calendar edges or physical reservations unobserved.");
        return observations.MoveToImmutable();
    }

    private static VerificationRefusal Refuse(string reason) => new("HWV1041", reason);
}
