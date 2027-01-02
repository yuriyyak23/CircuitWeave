using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>One sampled clock edge of the live Step bus.</summary>
public sealed record LiveCpuStepBusEdge(bool Enabled, bool Reset, IReadOnlyDictionary<string, ulong> Inputs,
    IReadOnlyDictionary<string, ulong> Outputs);

/// <summary>Executes a pinned STA/NOP controller while deriving bus data from live memory.</summary>
public static class LiveCpuStepReplay
{
    /// <summary>Drive the byte bus from the observed requests and match the resulting retirements to the witness.</summary>
    public static ImmutableArray<CpuWindowFrame> Observe(ClockedStateEvaluator graph,
        CpuWindowPlan witness, ReadOnlyMemory<byte> initialImage, CancellationToken token = default) =>
        ObserveCore(graph, witness, initialImage, null, token).Frames;

    /// <summary>Observe the normal retirements and a bounded normal or fault-probe bus trace.</summary>
    public static (ImmutableArray<CpuWindowFrame> Frames, ImmutableArray<LiveCpuStepBusEdge> Edges)
        ObserveWithBusPlan(ClockedStateEvaluator graph, CpuWindowPlan witness, ReadOnlyMemory<byte> initialImage,
            string profile, CancellationToken token = default)
    {
        if (!SupportsBusProfile(profile))
            throw new VerificationRefusal("FG03-LIVE-STEP", "Unsupported live Step bus profile.");
        return ObserveCore(graph, witness, initialImage, profile, token);
    }

    public static bool SupportsBusProfile(string? profile) => profile is
        "sta-nop" or "missing-fetch-response" or "unsupported-opcode" or "unsolicited-response" or "late-low-response"
        or "late-high-response" or "post-store-response" or "busy-start" or "parity-reset"
        or "reset-stale-fetch" or "store-stall" or "early-low-response" or "early-high-response" or "reset-before-store" or "reset-after-store";

    private static (ImmutableArray<CpuWindowFrame> Frames, ImmutableArray<LiveCpuStepBusEdge> Edges)
        ObserveCore(ClockedStateEvaluator graph, CpuWindowPlan witness, ReadOnlyMemory<byte> initialImage,
            string? profile, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(witness);
        static void Require(bool condition, string message)
        {
            if (!condition) throw new VerificationRefusal("FG03-LIVE-STEP", message);
        }

        token.ThrowIfCancellationRequested();
        Require(initialImage.Length == 65_536 && witness.AttemptId != Guid.Empty &&
            !witness.Frames.IsDefault && witness.Frames.Length is >= 2 and <= 64 &&
            !witness.Schedules.IsDefault && witness.Schedules.Length == witness.Frames.Length &&
            witness.CmaComplement is null && !witness.UsesEarlyOperandAddress(),
            "Invalid live STA/NOP profile.");
        Require(graph.SemanticId == witness.SemanticId + "_live_sta_nop_v1",
            "The live Step graph identity differs.");

        var requiredOutputs = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["request"] = 1, ["write"] = 1, ["retired"] = 1, ["fault"] = 1,
            ["address"] = 16, ["write_data"] = 8, ["pc"] = 16, ["phase"] = 8,
            ["low"] = 8, ["high"] = 8, ["cycles"] = 8, ["next_pc"] = 16,
            ["opcode"] = 8, ["ordinal"] = 8, ["gap"] = 8, ["accumulator"] = 8
        };
        Require(graph.OutputTypes.Count == requiredOutputs.Count &&
            requiredOutputs.All(pair => graph.OutputTypes.TryGetValue(pair.Key, out var type) &&
                type.Width == pair.Value), "The live Step output profile differs.");
        Require(graph.InputTypes.Count == 3 && graph.InputTypes.TryGetValue("start", out var startType) &&
            startType.Width == 1 && graph.InputTypes.TryGetValue("response_valid", out var validType) &&
            validType.Width == 1 && graph.InputTypes.TryGetValue("read_data", out var dataType) &&
            dataType.Width == 8, "The live Step input profile differs.");

        var memoryPort = witness.Schedules[0]?.Problem.MemoryPorts.SingleOrDefault() ??
            throw new VerificationRefusal("FG03-LIVE-STEP", "Missing memory port profile.");
        int latency = memoryPort.ReadLatencyCycles;
        Require(latency is >= 0 and <= 30, "Unsupported read latency.");
        int earlyOperand = profile switch
        {
            "early-low-response" => 1,
            "early-high-response" => 2,
            _ => 0
        };
        if (earlyOperand != 0)
            Require(latency > 0, "An early operand response requires positive memory latency.");
        byte[] image = initialImage.ToArray();
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        var state = requiredOutputs.Keys.ToImmutableDictionary(name => name, _ => 0UL, StringComparer.Ordinal);
        var frames = ImmutableArray.CreateBuilder<CpuWindowFrame>(witness.Frames.Length);
        var edges = ImmutableArray.CreateBuilder<LiveCpuStepBusEdge>();
        bool recording = profile is not null;
        bool capturedProbe = false;
        bool busyStart = profile == "busy-start";
        ImmutableDictionary<string, ulong> Evaluate(IReadOnlyDictionary<string, ulong> busInputs,
            bool enabled, bool reset, IReadOnlyDictionary<string, ulong> prior)
        {
            var next = graph.Evaluate(prior, busInputs, enabled, reset, token);
            if (recording)
            {
                Require(edges.Count < 4096, "Live Step bus trace exceeds 4096 edges.");
                edges.Add(new(enabled, reset, busInputs.ToImmutableDictionary(StringComparer.Ordinal),
                    next));
            }
            return next;
        }
        var inputs = new Dictionary<string, ulong>(StringComparer.Ordinal)
        {
            ["start"] = 0, ["response_valid"] = 0, ["read_data"] = 0
        };

        state = Evaluate(inputs, enabled: false, reset: true, state);
        var resetState = state;
        if (profile is "parity-reset" or "store-stall")
        {
            // Exercise both reset priorities on a pending read before the first
            // architectural frame. No response is consumed or store issued.
            inputs["start"] = 1;
            var priority = Evaluate(inputs, enabled: true, reset: true, state);
            Require(SameOutputs(priority, resetState), "Reset did not dominate start.");
            state = Evaluate(inputs, enabled: true, reset: false, priority);
            Require(state["request"] == 1 && state["write"] == 0 && state["address"] == resetState["pc"] &&
                state["retired"] == 0 && state["fault"] == 0, "Expected one fetch before reset.");
            inputs["start"] = 0;
            Hold();
            state = Evaluate(inputs, enabled: false, reset: true, state);
            Require(SameOutputs(state, resetState), "Disabled reset did not cancel the pending fetch.");
            capturedProbe = profile == "parity-reset";
        }
        if (profile == "reset-stale-fetch")
        {
            Require(latency > 0, "A cancelled outstanding fetch requires positive memory latency.");
            inputs["start"] = 1;
            var issued = Evaluate(inputs, enabled: true, reset: false, state);
            Require(issued["request"] == 1 && issued["write"] == 0 && issued["address"] == resetState["pc"],
                "Expected a fetch before cancellation.");
            inputs["start"] = 0;
            // The memory accepts the request here and retains its response across reset.
            var pending = Evaluate(inputs, enabled: true, reset: false, issued);
            Require(pending["phase"] == 2 && pending["request"] == 0 && pending["fault"] == 0 &&
                pending["retired"] == 0 && pending["write"] == 0 &&
                pending["pc"] == resetState["pc"], "Fetch did not remain pending before reset.");
            inputs["start"] = 1;
            var stalled = Evaluate(inputs, enabled: false, reset: false, pending);
            Require(SameOutputs(stalled, pending), "Pending fetch changed while start was held under stall.");
            inputs["start"] = 0;
            // Keep the response outstanding until its scheduled edge, counting
            // only enabled slots. Reset wins on the slot where data was due.
            var waiting = stalled;
            for (int slot = 1; slot < latency; slot++)
            {
                waiting = Evaluate(inputs, enabled: true, reset: false, waiting);
                Require(waiting["phase"] == (ulong)slot + 2 && waiting["request"] == 0 &&
                    waiting["write"] == 0 && waiting["retired"] == 0 && waiting["fault"] == 0 &&
                    waiting["pc"] == resetState["pc"], "Cancelled fetch advanced before its response.");
            }
            var cancelled = Evaluate(inputs, enabled: true, reset: true, waiting);
            Require(SameOutputs(cancelled, resetState), "Enabled reset did not cancel the fetch.");
            var cleanHeld = graph.Evaluate(cancelled, inputs, enabled: false, reset: false, token);
            var clean = graph.Evaluate(cancelled, inputs, enabled: true, reset: false, token);
            inputs["response_valid"] = 1;
            inputs["read_data"] = image[checked((ushort)issued["address"])];
            var held = Evaluate(inputs, enabled: false, reset: false, cancelled);
            Require(SameOutputs(held, cleanHeld) && SameOutputs(held, cancelled),
                "Stale fetch response changed disabled state.");
            var ignored = Evaluate(inputs, enabled: true, reset: false, cancelled);
            Require(SameOutputs(ignored, clean) && ignored["request"] == 0 && ignored["write"] == 0 &&
                ignored["retired"] == 0 && ignored["fault"] == 0,
                "Stale fetch response affected the reset controller.");
            inputs["response_valid"] = inputs["read_data"] = 0;
            inputs["start"] = 1;
            var restarted = Evaluate(inputs, enabled: true, reset: false, ignored);
            Require(restarted["request"] == 1 && restarted["write"] == 0 && restarted["retired"] == 0 &&
                restarted["fault"] == 0 && restarted["address"] == resetState["pc"] && restarted["ordinal"] == 0,
                "Step did not restart after the stale fetch response.");
            inputs["start"] = 0;
            var restartHold = Evaluate(inputs, enabled: false, reset: false, restarted);
            Require(SameOutputs(restartHold, restarted), "Restarted fetch changed during hold.");
            state = Evaluate(inputs, enabled: false, reset: true, restartHold);
            Require(SameOutputs(state, resetState), "Reset after the fetch probe did not restore the initial state.");
            capturedProbe = true;
        }
        ImmutableDictionary<string, ulong> Hold()
        {
            var held = Evaluate(inputs, enabled: false, reset: false, state);
            Require(state.All(pair => held[pair.Key] == pair.Value), "Live Step changed state on a disabled edge.");
            return held;
        }
        static bool SameOutputs(IReadOnlyDictionary<string, ulong> left, IReadOnlyDictionary<string, ulong> right) =>
            left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out ulong value) && value == pair.Value);

        void ProbeStoreReset(IReadOnlyDictionary<string, ulong> prior)
        {
            var probe = new Dictionary<string, ulong>(StringComparer.Ordinal)
            {
                ["start"] = 1, ["response_valid"] = 1, ["read_data"] = byte.MaxValue
            };
            // Reset dominates both enabled and disabled edges. The memory consumer must
            // suppress a write on the reset edge; the controller's Q is still visible before it.
            var disabled = graph.Evaluate(prior, probe, enabled: false, reset: true, token);
            Require(SameOutputs(disabled, resetState), "Disabled reset did not clear the pending store.");
            var reset = Evaluate(probe, enabled: true, reset: true, prior);
            Require(SameOutputs(reset, resetState), "Enabled reset did not clear the store state.");
            probe["response_valid"] = probe["read_data"] = 0;
            var restarted = Evaluate(probe, enabled: true, reset: false, reset);
            Require(restarted["request"] == 1 && restarted["write"] == 0 && restarted["retired"] == 0 &&
                restarted["fault"] == 0 && restarted["address"] == resetState["pc"] &&
                restarted["pc"] == resetState["pc"] && restarted["accumulator"] == resetState["accumulator"] &&
                restarted["ordinal"] == 0, "Step did not restart from its reset state.");
            capturedProbe = true;
            // The clean architectural replay continues from its own state and image.
            recording = false;
        }

        void RequireResponseFault(ulong valid, ulong data, int frame, int cycle, string probeProfile,
            bool selected = true, byte? late = null, bool localOnly = false)
        {
            var probe = new Dictionary<string, ulong>(StringComparer.Ordinal)
            {
                ["start"] = 0, ["response_valid"] = valid, ["read_data"] = data
            };
            bool capture = recording && !capturedProbe && profile == probeProfile && selected && !localOnly;
            var held = capture ? Evaluate(probe, false, false, state) :
                graph.Evaluate(state, probe, enabled: false, reset: false, token);
            Require(state.All(pair => held[pair.Key] == pair.Value),
                $"Invalid response changed disabled Step {frame} at edge {cycle}.");

            void RequireFaulted(IReadOnlyDictionary<string, ulong> observed)
            {
                Require(observed["fault"] == 1 && observed["phase"] == 0 &&
                    observed["request"] == 0 && observed["write"] == 0 && observed["retired"] == 0 &&
                    observed["pc"] == state["pc"] && observed["accumulator"] == state["accumulator"] &&
                    observed["ordinal"] == state["ordinal"] && observed["cycles"] == state["cycles"] &&
                    observed["opcode"] == state["opcode"] && observed["low"] == state["low"] &&
                    observed["high"] == state["high"],
                    $"Invalid response did not stop Step {frame} at edge {cycle}.");
            }

            var faulted = capture ? Evaluate(probe, true, false, state) :
                graph.Evaluate(state, probe, enabled: true, reset: false, token);
            RequireFaulted(faulted);
            probe["start"] = 1;
            probe["response_valid"] = late.HasValue ? 1UL : 0UL;
            probe["read_data"] = late.GetValueOrDefault();
            var retried = capture ? Evaluate(probe, true, false, faulted) :
                graph.Evaluate(faulted, probe, enabled: true, reset: false, token);
            RequireFaulted(retried);
            if (capture)
            {
                probe["response_valid"] = 0;
                probe["read_data"] = 0;
                var recovered = Evaluate(probe, false, true, retried);
                Require(resetState.All(p => recovered[p.Key] == p.Value), "Live Step reset did not recover from fault.");
                var restarted = Evaluate(probe, true, false, recovered);
                Require(restarted["request"] == 1 && restarted["write"] == 0 &&
                    restarted["retired"] == 0 && restarted["fault"] == 0 &&
                    restarted["address"] == resetState["pc"] && restarted["pc"] == resetState["pc"] &&
                    restarted["accumulator"] == resetState["accumulator"] && restarted["ordinal"] == 0,
                    "Live Step did not restart from its reset state.");
                capturedProbe = true;
                recording = false;
            }
        }

        Require(witness.Schedules[0] is not null, "Missing initial STA calendar for live replay.");
        var entry = witness.Schedules[0]!;
        int Slot(StepStaScheduleV1? schedule, string operationId)
        {
            Require(schedule is not null && schedule.Certificate is not null &&
                !schedule.Certificate.Assignments.IsDefault,
                $"Missing certified schedule for {operationId}.");
            var matches = schedule!.Certificate.Assignments
                .Where(assignment => assignment.OperationId == operationId).ToArray();
            Require(matches.Length == 1 && matches[0].StartCycle is >= 0 and <= 254,
                $"Expected one bounded certified slot for {operationId}.");
            return matches[0].StartCycle;
        }
        int staStoreSlot = Slot(entry, "sta.write-accumulator");
        int edgeLimit = Math.Max(witness.Schedules.Where(schedule => schedule is not null)
            .Max(schedule => schedule!.RetirementCycle), CpuWindowSchedule.NopRetirementCycle(entry)) + 1;
        Require(edgeLimit is >= 1 and <= 255, "Unsupported live Step edge budget.");
        int cooldown = Math.Max(entry.Problem.Resources.Max(r => r.IssueIntervalCycles),
            Math.Max(entry.Problem.Operations.Max(op => op.ResourceOccupancyCycles),
                witness.OperandAddress?.ResourceOccupancyCycles ?? 0));

        for (int i = 0; i < witness.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ushort pc = checked((ushort)state["pc"]);
            byte accumulator = checked((byte)state["accumulator"]);
            string before = Hash(image);
            Require(state["fault"] == 0 && state["ordinal"] == (ulong)i &&
                state["phase"] == 0 && state["request"] == 0 &&
                state["gap"] == (ulong)(i == 0 ? 0 : cooldown), $"Invalid entry state for Step {i}.");

            inputs["start"] = 1;
            for (int wait = 0; i > 0 && wait < cooldown; wait++)
            {
                if (busyStart) Hold();
                state = Evaluate(inputs, enabled: true, reset: false, state);
                Require(state["phase"] == 0 && state["request"] == 0 && state["write"] == 0 &&
                    state["fault"] == 0 && state["retired"] == 0 && state["ordinal"] == (ulong)i &&
                    state["gap"] == (ulong)(cooldown - wait - 1) &&
                    state["pc"] == pc && state["accumulator"] == accumulator, "Live Step started during resource cooldown.");
            }

            if (busyStart && i > 0)
            {
                // Once the last reservation expires, the earlier busy start must
                // not have been queued. Only a new start can issue the next fetch.
                inputs["start"] = 0;
                var idle = Evaluate(inputs, enabled: true, reset: false, state);
                Require(SameOutputs(state, idle), $"Busy start queued a second Step before frame {i}.");
                state = idle;
                inputs["start"] = 1;
                capturedProbe = true;
            }
            Hold();
            state = Evaluate(inputs, enabled: true, reset: false, state);
            Require(state["request"] == 1 && state["write"] == 0 && state["address"] == pc,
                "Live Step must begin with a fetch at architectural PC.");
            inputs["start"] = 0;

            var reads = ImmutableArray.CreateBuilder<StaOracleRead>(3);
            StaOracleWrite? write = null;
            bool postStoreObserved = false;
            var responses = new Dictionary<int, byte>();
            bool checkedUnsolicitedResponse = false;
            byte dispatchedOpcode = image[pc];
            Require(dispatchedOpcode is 0x00 or 0x32, "The live memory contains an unsupported dispatched opcode.");
            bool staBranch = dispatchedOpcode == 0x32;
            var frameSchedule = staBranch ? witness.Schedules[i] : entry;
            int fetchSlot = Slot(frameSchedule, "step.fetch-opcode");
            int lowSlot = staBranch ? Slot(frameSchedule, "sta.read-low") : int.MaxValue;
            int highSlot = staBranch ? Slot(frameSchedule, "sta.read-high") : int.MaxValue;
            int storeSlot = staBranch ? Slot(frameSchedule, "sta.write-accumulator") : staStoreSlot;
            Require(fetchSlot == 0 && (!staBranch ||
                lowSlot > fetchSlot && highSlot > lowSlot && storeSlot > highSlot &&
                storeSlot < frameSchedule!.RetirementCycle),
                $"The certified serial slots are not ordered from the explicit start edge at frame {i}.");
            int retirementSlot = staBranch
                ? frameSchedule!.RetirementCycle : CpuWindowSchedule.NopRetirementCycle(entry);
            for (int cycle = 0; cycle < edgeLimit; cycle++)
            {
                token.ThrowIfCancellationRequested();
                Require(state["phase"] == (ulong)cycle + 1 && state["pc"] == pc && state["ordinal"] == (ulong)i &&
                    state["accumulator"] == accumulator, $"Architectural state changed before retirement {i}.");
                bool fetchIssue = cycle == fetchSlot;
                bool lowIssue = staBranch && cycle == lowSlot;
                bool highIssue = staBranch && cycle == highSlot;
                bool storeIssue = staBranch && cycle == storeSlot;
                bool scheduledIssue = fetchIssue || lowIssue || highIssue || storeIssue;
                Require((state["request"] == 1) == scheduledIssue &&
                    (state["write"] == 1) == storeIssue,
                    $"Live Step bus issue differs from the certified calendar at Step {i}, edge {cycle}.");
                StaOracleWrite? acceptedWrite = null;
                if (state["request"] == 1)
                {
                    ushort address = checked((ushort)state["address"]);
                    if (state["write"] == 1)
                    {
                        byte value = checked((byte)state["write_data"]);
                        Require(reads.Count == 3 && reads[0].Value == 0x32 && write is null &&
                            address == (ushort)(reads[1].Value | reads[2].Value << 8) &&
                            value == accumulator && responses.Count == 0, $"Unexpected store at Step {i}.");
                        acceptedWrite = new(address, value);
                    }
                    else
                    {
                        Require(write is null && reads.Count < 3 &&
                            (reads.Count == 0 || reads[0].Value == 0x32) &&
                            address == unchecked((ushort)(pc + reads.Count)) &&
                            (fetchIssue && reads.Count == 0 || lowIssue && reads.Count == 1 ||
                                highIssue && reads.Count == 2),
                            $"Unexpected or mistimed read at Step {i}.");
                        byte value = image[address];
                        reads.Add(new(address, value));
                        Require(responses.TryAdd(cycle + latency, value), "Multiple reads share a response edge.");
                    }
                }
                else
                    Require(state["write"] == 0, "Write asserted without a request.");

                bool valid = responses.Remove(cycle, out byte data);
                // Probe from the same pre-edge state. Only the normal edge below
                // advances the trace or commits a store to the image.
                if (earlyOperand != 0 && !capturedProbe && staBranch &&
                    cycle == (earlyOperand == 1 ? lowSlot : highSlot) + latency - 1)
                {
                    Require(!valid && state["write"] == 0 && write is null && reads.Count == earlyOperand + 1 &&
                        reads[earlyOperand].Address == unchecked((ushort)(pc + earlyOperand)) &&
                        responses.TryGetValue(cycle + 1, out byte earlyData) &&
                        earlyData == reads[earlyOperand].Value && earlyData == image[reads[earlyOperand].Address],
                        "An early response requires the outstanding operand byte and no due response or store.");
                    RequireResponseFault(1, reads[earlyOperand].Value, i, cycle, profile!, late: reads[earlyOperand].Value);
                }
                if (valid)
                {
                    int lateOperand = !staBranch ? 0 :
                        profile == "late-low-response" && cycle == lowSlot + latency ? 1 :
                        profile == "late-high-response" && cycle == highSlot + latency ? 2 : 0;
                    if (lateOperand != 0)
                        Require(reads.Count == lateOperand + 1 &&
                            reads[lateOperand].Address == unchecked((ushort)(pc + lateOperand)) &&
                            reads[lateOperand].Value == data && write is null,
                            "The late response must correspond to the observed operand read before the store.");
                    RequireResponseFault(0, data, i, cycle,
                        lateOperand != 0 ? profile! : "missing-fetch-response", lateOperand != 0 || cycle == latency,
                        lateOperand != 0 ? data : null);
                    if (cycle == latency && profile == "unsupported-opcode" && !capturedProbe)
                    {
                        // Check the entire unsupported byte domain on isolated graph
                        // evaluations. Only the existing 0xFF probe enters the bus trace.
                        for (int opcode = 0; opcode <= byte.MaxValue; opcode++)
                        {
                            if (opcode is 0x00 or 0x32) continue;
                            RequireResponseFault(1, (ulong)opcode, i, cycle, "unsupported-opcode", localOnly: true);
                        }
                    }
                    if (cycle == latency)
                        RequireResponseFault(1, 0xFF, i, cycle, "unsupported-opcode", true);
                }
                else if (cycle < staStoreSlot && !checkedUnsolicitedResponse)
                {
                    RequireResponseFault(1, 0, i, cycle, "unsolicited-response");
                    checkedUnsolicitedResponse = true;
                }
                inputs["response_valid"] = valid ? 1UL : 0UL;
                inputs["read_data"] = data;
                bool resetBeforeStore = profile == "reset-before-store" && !capturedProbe && acceptedWrite is not null;
                bool resetAfterStore = profile == "reset-after-store" && !capturedProbe && write is not null;
                if (resetBeforeStore)
                {
                    Require(!valid && responses.Count == 0 && write is null && state["request"] == 1 &&
                        state["write"] == 1 && state["retired"] == 0 && reads.Count == 3,
                        "Reset before store requires a pending unaccepted write.");
                    ProbeStoreReset(state);
                }
                if (resetAfterStore)
                {
                    Require(!valid && responses.Count == 0 && write is { } committed &&
                        image[committed.Address] == committed.Value && state["request"] == 0 &&
                        state["write"] == 0 && state["retired"] == 0 && reads.Count == 3,
                        "Reset after store requires one committed write before retirement.");
                    ProbeStoreReset(state);
                }
                // While stalled the request remains visible, but memory samples it only
                // on an enabled edge. Change both inputs without changing any Q.
                bool stallStore = profile == "store-stall" && !capturedProbe && acceptedWrite is not null;
                if (stallStore)
                {
                    Require(!valid && responses.Count == 0 && write is null,
                        "Store stall requires a single outstanding write and no memory response.");
                    inputs["start"] = 1;
                    inputs["response_valid"] = 1;
                    inputs["read_data"] = (byte)(accumulator ^ byte.MaxValue);
                    Hold();
                    inputs["start"] = 0;
                    inputs["read_data"] = accumulator;
                    Hold();
                    inputs["response_valid"] = inputs["read_data"] = 0;
                }
                bool afterStore = profile == "post-store-response" && !capturedProbe && write is not null;
                ImmutableDictionary<string, ulong>? clean = null;
                ImmutableDictionary<string, ulong>? cleanHeld = null;
                if (afterStore)
                {
                    Require(!valid && responses.Count == 0 && cycle > storeSlot && reads.Count == 3 &&
                        state["request"] == 0 && state["write"] == 0,
                        "Post-store response requires one accepted write and no outstanding request.");
                    clean = graph.Evaluate(state, inputs, enabled: true, reset: false, token);
                    inputs["response_valid"] = 1;
                    inputs["read_data"] = reads[2].Value;
                    postStoreObserved = true;
                }
                if (busyStart)
                {
                    var cleanInputs = new Dictionary<string, ulong>(inputs, StringComparer.Ordinal) { ["start"] = 0 };
                    clean = graph.Evaluate(state, cleanInputs, enabled: true, reset: false, token);
                    cleanHeld = graph.Evaluate(state, cleanInputs, enabled: false, reset: false, token);
                    inputs["start"] = 1;
                }
                var held = Hold();
                if (cleanHeld is not null)
                    Require(SameOutputs(cleanHeld, held),
                        $"Busy start changed disabled Step outputs at Step {i}, edge {cycle}.");
                state = Evaluate(inputs, enabled: true, reset: false, state);
                if (clean is not null)
                    Require(SameOutputs(clean, state), busyStart
                        ? $"Busy start changed the Step transition at Step {i}, edge {cycle}."
                        : "An unsolicited response after the accepted store changed the Step transition.");
                if (busyStart) inputs["start"] = 0;
                Require(state["fault"] == 0, $"The live controller refused the response at Step {i}, edge {cycle}.");
                Require((state["retired"] == 1) == (cycle == retirementSlot),
                    $"Live Step retirement differs from the certified calendar at Step {i}, edge {cycle}.");
                if (acceptedWrite is { } store)
                {
                    write = store;
                    image[store.Address] = store.Value;
                    if (stallStore)
                    {
                        Require(state["write"] == 0 && state["request"] == 0 && state["retired"] == 0,
                            "The accepted store issued another request or retired early.");
                        inputs["start"] = inputs["response_valid"] = 1;
                        inputs["read_data"] = (byte)(store.Value ^ byte.MaxValue);
                        Hold();
                        inputs["start"] = inputs["response_valid"] = inputs["read_data"] = 0;
                        capturedProbe = true;
                    }
                }
                if (state["retired"] == 1) break;
            }

            if (postStoreObserved) capturedProbe = true;
            var expected = witness.Frames[i];
            var observedReads = reads.ToImmutable();
            string after = Hash(image);
            Require(state["retired"] == 1 && state["ordinal"] == (ulong)i + 1 &&
                state["phase"] == 0 && state["request"] == 0 && state["write"] == 0 &&
                state["accumulator"] == accumulator && responses.Count == 0 &&
                pc == expected.ProgramCounter && accumulator == expected.Accumulator &&
                state["pc"] == expected.NextPc && state["cycles"] == (ulong)expected.Cycles &&
                observedReads.SequenceEqual(expected.Reads) && write == expected.Write &&
                before == expected.InitialImageSha256 && after == expected.ResultImageSha256,
                $"Live effects differ from the independent expectation at retirement {i}.");

            frames.Add(expected with
            {
                ProgramCounter = pc, Accumulator = accumulator, NextPc = checked((ushort)state["pc"]),
                Cycles = checked((int)state["cycles"]), Reads = observedReads, Write = write,
                InitialImageSha256 = before, ResultImageSha256 = after
            });
            inputs["response_valid"] = inputs["read_data"] = 0;
        }
        token.ThrowIfCancellationRequested();
        Require(profile is null or "sta-nop" || capturedProbe, "The selected bus probe is unreachable in this calendar.");
        return (frames.MoveToImmutable(), edges.ToImmutable());
    }
}
