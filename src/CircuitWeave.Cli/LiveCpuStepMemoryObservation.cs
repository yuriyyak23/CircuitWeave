using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

/// <summary>Check an independently supplied RAM observation against the live Step bus contract.</summary>
internal static class LiveCpuStepMemoryObservation
{
    private readonly record struct IssueCalendar(int Low, int High, int Store, int Retire, int AddressCapture)
    {
        internal int RequestAt(int phase) => phase switch
        {
            <= 0 => -1,
            1 => 0,
            _ when phase - 1 == Low => 1,
            _ when phase - 1 == High => 2,
            _ when phase - 1 == Store => 3,
            _ => -1
        };
    }

    private sealed record Event(int RisingEdge, string Kind, ushort Address, byte Data);
    private sealed record Observation(string Schema, Guid AttemptId, string RequestSha256, string CpuInputSha256,
        string SnapshotSha256, string ExpectationSha256, string Profile, string HwirSha256, string NativeRtlSha256,
        string PlanSha256, string ClockSha256, string Top, string HostProfileSha256, string RtlCaptureSha256,
        string ExpectedSha256, string ResetPolicy, string InitialImageSha256, string FinalImageSha256,
        ImmutableArray<Event> Events);
    private sealed record CirctEnvelope(string Schema, string ReceiptSha256, string CirctRtlSha256,
        string CirctInvocationSha256, Observation Observation);
    private sealed record NativeEnvelope(string Schema, string ReceiptSha256, string NativeRtlSha256,
        string NativeInvocationSha256, Observation Observation);
    private sealed record Context(Guid AttemptId, string RequestSha256, string CpuInputSha256,
        string SnapshotSha256, string ExpectationSha256, string Profile);
    internal sealed record Summary(string MemoryContract, string MemoryObservationSha256,
        string InitialImageSha256, string FinalImageSha256, int Reads, int Writes);

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 16
    };

    internal static Summary Check(CpuLiveStepInspectCommand.HostProfile host, LiveCpuStepBusArtifacts plan,
        CpuWindowCapturedInput input, string hostPin, string capturePin, string expectedPin,
        string observationPath, string observationPin, CancellationToken token)
        => CheckCore(new(host.AttemptId, host.RequestSha256, host.CpuInputSha256, host.SnapshotSha256,
            host.ExpectationSha256, host.Profile), plan, input, hostPin, capturePin, expectedPin,
            observationPath, observationPin, token);

    internal static Summary CheckCirct(ClockedParityResult pair, LiveCpuStepBusArtifacts plan,
        CpuWindowCapturedInput input, IReadOnlyDictionary<string, string> options, CancellationToken token)
        => CheckPaired(pair, plan, input, options, "--memory-observation", native: false, token);

    internal static Summary CheckPairedNative(ClockedParityResult pair, LiveCpuStepBusArtifacts plan,
        CpuWindowCapturedInput input, IReadOnlyDictionary<string, string> options, CancellationToken token)
        => CheckPaired(pair, plan, input, options, "--native-memory-observation", native: true, token);

    private static Summary CheckPaired(ClockedParityResult pair, LiveCpuStepBusArtifacts plan,
        CpuWindowCapturedInput input, IReadOnlyDictionary<string, string> options, string key, bool native,
        CancellationToken token)
    {
        // Receipt.Read has already required byte-for-byte canonical encoding of both runs.
        string capturePin = ExternalSimulationDigests.Sha256(
            JsonSerializer.SerializeToUtf8Bytes(native ? pair.Native : pair.Circt, ClockedParityCommand.Strict));
        return CheckCore(new(input.AttemptId, options["--request-sha256"], options["--cpu-input-sha256"],
            input.SnapshotSha256, input.ExpectationSha256, options["--step-bus-plan"]), plan, input,
            options["--host-profile-sha256"], capturePin, pair.Plan.ExpectedSha256,
            options[key], options[key + "-sha256"], token, pair, options["--receipt-sha256"], native);
    }

    private static (IssueCalendar[] Frames, int Cooldown) BindIssueCalendar(CpuWindowPlan witness,
        CpuWindowCapturedInput input, CancellationToken token)
    {
        static InvalidDataException Invalid() =>
            new("T29-LIVE-STEP-MEMORY: Issued serial calendar differs from the independent CPU frames.");
        if (witness.AttemptId != input.AttemptId || witness.Frames.IsDefault ||
            witness.Frames.Length != input.Frames.Length || witness.Schedules.IsDefault ||
            witness.Schedules.Length != witness.Frames.Length || witness.Schedules[0] is not { } entry ||
            CpuWindowPlan.ExpectationDigest(witness.AttemptId, witness.Frames) != input.ExpectationSha256)
            throw Invalid();

        static int Slot(StepStaScheduleV1 schedule, string id)
        {
            var matches = schedule.Certificate.Assignments.Where(assignment => assignment.OperationId == id).ToArray();
            return matches is [{ StartCycle: >= 0 and <= 254 } issue] ? issue.StartCycle : throw Invalid();
        }

        var frames = new IssueCalendar[witness.Frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (input.Frames[i] is not { } frame) throw Invalid();
            if (frame.Write is null)
            {
                if (frame.Reads.Length != 1 || witness.Schedules[i] is not null) throw Invalid();
                int retire = CpuWindowSchedule.NopRetirementCycle(entry);
                if (retire is < 1 or > 254) throw Invalid();
                frames[i] = new(-1, -1, -1, retire, -1);
                continue;
            }
            if (frame.Reads.Length != 3 || witness.Schedules[i] is not { } schedule ||
                Slot(schedule, "step.fetch-opcode") != 0)
                throw Invalid();
            int low = Slot(schedule, "sta.read-low");
            int high = Slot(schedule, "sta.read-high");
            int store = Slot(schedule, "sta.write-accumulator");
            if (schedule.Problem.Operations.Where(op => op.Id == "sta.form-address").ToArray()
                is not [{ ResultLatencyCycles: >= 1 and <= 2 } address])
                throw Invalid();
            int addressCapture = Slot(schedule, "sta.form-address") + address.ResultLatencyCycles!.Value;
            if (low <= 0 || high <= low || store <= high ||
                addressCapture <= high || addressCapture > store ||
                schedule.RetirementCycle <= store || schedule.RetirementCycle > 254)
                throw Invalid();
            frames[i] = new(low, high, store, schedule.RetirementCycle, addressCapture);
        }
        int cooldown = Math.Max(entry.Problem.Resources.Max(unit => unit.IssueIntervalCycles),
            Math.Max(entry.Problem.Operations.Max(operation => operation.ResourceOccupancyCycles),
                witness.OperandAddress?.ResourceOccupancyCycles ?? 0));
        if (cooldown is < 1 or > 255) throw Invalid();
        return (frames, cooldown);
    }

    private static Summary CheckCore(Context host, LiveCpuStepBusArtifacts plan, CpuWindowCapturedInput input,
        string hostPin, string capturePin, string expectedPin, string observationPath, string observationPin,
        CancellationToken token, ClockedParityResult? pair = null, string? receiptPin = null, bool native = false)
    {
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidDataException("T29-LIVE-STEP-MEMORY: " + reason);
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        bool storeReset = host.Profile is "reset-before-store" or "reset-after-store";
        bool fetchReset = host.Profile is "parity-reset" or "store-stall";
        bool staleFetch = host.Profile == "reset-stale-fetch";
        bool storeStall = host.Profile == "store-stall";
        bool busyStart = host.Profile == "busy-start";
        int earlyOperand = host.Profile switch
        {
            "early-low-response" => 1,
            "early-high-response" => 2,
            _ => 0
        };
        bool faultProbe = earlyOperand != 0 || host.Profile is "missing-fetch-response" or "unsupported-opcode" or
            "unsolicited-response" or "late-low-response" or "late-high-response";
        Require(storeReset || fetchReset || staleFetch || faultProbe ||
            host.Profile is "sta-nop" or "busy-start" or "post-store-response",
            "Unsupported memory observation profile.");
        byte[] bytes = CpuWindowInspectCommand.ReadPinnedJson(observationPath, observationPin, 1024 * 1024, token);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = Strict.MaxDepth });
        int tokens = 0;
        while (reader.Read())
        {
            if (++tokens > 160_000) throw new InvalidDataException("Memory observation exceeds the token budget.");
            if ((tokens & 4095) == 0) token.ThrowIfCancellationRequested();
        }
        Observation observed;
        if (pair is null)
            observed = JsonSerializer.Deserialize<Observation>(bytes, Strict) ??
                throw new InvalidDataException("Missing memory observation.");
        else if (native)
        {
            var envelope = JsonSerializer.Deserialize<NativeEnvelope>(bytes, ClockedParityCommand.Strict) ??
                throw new InvalidDataException("T29-LIVE-STEP-MEMORY: Missing paired native memory envelope.");
            Require(envelope.Schema == "circuitweave.live-step-native-memory/v1" &&
                envelope.ReceiptSha256 == receiptPin && envelope.NativeRtlSha256 == pair.Plan.NativeRtlSha256 &&
                envelope.NativeInvocationSha256 == pair.Native.ToolInvocationSha256,
                "Paired native receipt, RTL or invocation differs.");
            observed = envelope.Observation;
        }
        else
        {
            var envelope = JsonSerializer.Deserialize<CirctEnvelope>(bytes, ClockedParityCommand.Strict) ??
                throw new InvalidDataException("T29-LIVE-STEP-MEMORY: Missing CIRCT memory envelope.");
            Require(envelope.Schema == "circuitweave.live-step-circt-memory/v1" &&
                envelope.ReceiptSha256 == receiptPin && envelope.CirctRtlSha256 == pair.Plan.CirctRtlSha256 &&
                envelope.CirctInvocationSha256 == pair.Circt.ToolInvocationSha256,
                "CIRCT receipt, RTL or invocation differs.");
            observed = envelope.Observation;
        }
        Require(observed.Schema == "circuitweave.live-cpu-step-memory-observation/v1" &&
            observed.AttemptId == host.AttemptId && input.AttemptId == host.AttemptId &&
            observed.RequestSha256 == host.RequestSha256 && observed.CpuInputSha256 == host.CpuInputSha256 &&
            observed.SnapshotSha256 == host.SnapshotSha256 && observed.ExpectationSha256 == host.ExpectationSha256 &&
            observed.Profile == host.Profile && observed.HwirSha256 == plan.HwirSha256 &&
            observed.NativeRtlSha256 == plan.NativeRtlSha256 && observed.PlanSha256 == plan.PlanSha256 &&
            observed.ClockSha256 == plan.ClockSha256 && observed.Top == plan.ModuleName &&
            observed.HostProfileSha256 == hostPin && observed.RtlCaptureSha256 == capturePin &&
            observed.ExpectedSha256 == expectedPin && observed.ResetPolicy == "accept-on-enable-without-reset" &&
            input.InitialImage is { Length: 65_536 } && observed.InitialImageSha256 == Hash(input.InitialImage) &&
            !observed.Events.IsDefault && observed.Events.Length <= plan.EdgeCount,
            "Memory observation identities or initial image differ.");

        int latency = input.Target.Memory.ReadLatencyCycles;
        Require(latency is >= 0 and <= 30 && plan.EdgeCount is >= 2 and <= 4096 &&
            plan.Scenario.Vectors.Count == 2 * plan.EdgeCount - 1 &&
            !input.Frames.IsDefault && input.Frames.Length is >= 2 and <= 64,
            "Unsupported memory calendar.");
        var (calendars, cooldown) = BindIssueCalendar(plan.Calendar, input, token);
        int phase = 0, gap = 0;
        bool halted = false;
        var initialFrame = input.Frames[0] ??
            throw new InvalidDataException("T29-LIVE-STEP-MEMORY: Missing initial frame.");
        var contract = plan.Scenario.ClockedPair ?? throw new InvalidDataException("Missing clock contract.");
        byte[] image = input.InitialImage.ToArray();
        var pending = new Dictionary<int, (int Ordinal, byte Data)>();
        int eventIndex = 0, reads = 0, writes = 0, resets = 0;
        int slot = 0, retired = 0, frameReads = 0, heldStores = 0, idleAfterBusy = 0;
        bool heldAfterStore = false;
        int firstStoreEdge = -1;
        bool committed = false;
        bool faultSeen = false, retried = false, staleIgnored = false;
        int staleResetEdge = -1;
        string version = observed.InitialImageSha256;
        string Bit(IReadOnlyDictionary<string, string> map, string port) =>
            map.TryGetValue(port, out string? value) ? value : throw new InvalidDataException("Missing bus port " + port);
        ulong Number(IReadOnlyDictionary<string, string> map, string port) =>
            ulong.Parse(Bit(map, port), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

        void MatchEvent(int edge, string kind, ushort address, byte data)
        {
            Require(eventIndex < observed.Events.Length, $"Missing accepted {kind} at rising edge {edge}.");
            var actual = observed.Events[eventIndex++];
            Require(actual is not null && actual.RisingEdge == edge && actual.Kind == kind &&
                actual.Address == address && actual.Data == data,
                $"Accepted {kind} at rising edge {edge} differs at event index {eventIndex - 1}.");
        }

        for (int edge = 0; edge < plan.EdgeCount; edge++)
        {
            token.ThrowIfCancellationRequested();
            var high = plan.Scenario.Vectors[2 * edge];
            bool reset = Bit(high.Inputs, contract.ResetPort) == "1";
            bool enable = Bit(high.Inputs, "enable") == "1";
            bool start = Bit(high.Inputs, "start") == "1";
            if (edge == 0)
            {
                var q = high.ExpectedOutputs;
                Require(reset && !enable && !start && Bit(high.Inputs, "response_valid") == "0" &&
                    Number(high.Inputs, "read_data") == 0 && Number(q, "pc") == initialFrame.ProgramCounter &&
                    Number(q, "accumulator") == initialFrame.Accumulator &&
                    Number(q, "write_data") == initialFrame.Accumulator &&
                    Number(q, "ordinal") == 0 && Bit(q, "retired") == "0" &&
                    Bit(q, "request") == "0" && Bit(q, "write") == "0" && Bit(q, "fault") == "0" &&
                    Number(q, "phase") == 0 && Number(q, "gap") == 0 && Number(q, "address") == 0 &&
                    Number(q, "opcode") == 0 && Number(q, "low") == 0 && Number(q, "high") == 0 &&
                    Number(q, "next_pc") == 0 && Number(q, "cycles") == 0,
                    "Initial reset differs from the independent CPU frame.");
                continue;
            }
            var prior = plan.Scenario.Vectors[2 * edge - 2].ExpectedOutputs;
            var low = plan.Scenario.Vectors[2 * edge - 1];
            Require(prior.Count == low.ExpectedOutputs.Count &&
                prior.All(p => low.ExpectedOutputs.TryGetValue(p.Key, out string? value) && value == p.Value),
                "Low sample differs from pre-edge Q.");
            bool request = Bit(prior, "request") == "1";
            bool write = Bit(prior, "write") == "1";
            var calendar = retired < calendars.Length ? calendars[retired] : default;
            Require(phase == 0 || retired < calendars.Length, "Active phase after the final retirement.");
            int scheduled = calendar.RequestAt(phase);
            Require(Number(prior, "phase") == (ulong)phase && Number(prior, "gap") == (ulong)gap &&
                Bit(prior, "fault") == (halted ? "1" : "0") &&
                request == (scheduled >= 0) && write == (scheduled == 3),
                $"RAM issue or controller phase differs from the certified calendar at edge {edge}.");
            if (scheduled is >= 0 and < 3)
                Require(Number(prior, "address") == input.Frames[retired].Reads[scheduled].Address,
                    $"Visible read address differs from the independent frame at edge {edge}.");

            // HWIR captures the completed PC on phase Retire, one enabled
            // edge before publishing the architectural state at Retire + 1.
            bool captureNextPc = enable && !reset && !halted && phase > 0 && phase == calendar.Retire;
            bool launchFetch = enable && !reset && !halted && phase == 0 && gap == 0 && start;
            ulong expectedAddress = Number(prior, "address");
            if (launchFetch)
                expectedAddress = Number(prior, "pc");
            else if (enable && !reset && phase > 0 && Number(prior, "opcode") == 0x32)
            {
                var addressFrame = input.Frames[retired];
                if (phase == calendar.Low)
                    expectedAddress = addressFrame.Reads[1].Address;
                else if (phase == calendar.High)
                    expectedAddress = addressFrame.Reads[2].Address;
                else if (phase == calendar.AddressCapture)
                    expectedAddress = addressFrame.Write!.Address;
            }
            bool retirement = false;
            if (reset)
            {
                phase = gap = 0;
                halted = false;
            }
            else if (!enable)
            {
                retirement = Bit(prior, "retired") == "1";
            }
            else
            {
                // Reset and the one explicit response fault cancel this
                // instruction. Disabled physical edges never advance it.
                bool injectFault = faultProbe && edge == plan.EdgeCount - 4;
                retirement = !halted && !injectFault && phase > 0 && phase - 1 == calendar.Retire;
                bool launch = !halted && phase == 0 && gap == 0 && start;
                halted |= injectFault;
                if (halted || retirement) phase = 0;
                else if (phase > 0 || launch) phase++;
                gap = retirement ? cooldown : Math.Max(0, gap - 1);
            }
            var nextState = high.ExpectedOutputs;
            Require(Number(nextState, "phase") == (ulong)phase && Number(nextState, "gap") == (ulong)gap &&
                Bit(nextState, "retired") == (retirement ? "1" : "0") &&
                Bit(nextState, "fault") == (halted ? "1" : "0"),
                $"Enabled advance, reset, or retirement differs from the certified calendar at edge {edge}.");
            if (!reset)
            {
                ulong expectedNextPc = captureNextPc && !halted
                    ? input.Frames[retired].NextPc : Number(prior, "next_pc");
                Require(Number(nextState, "next_pc") == expectedNextPc &&
                    Number(nextState, "write_data") == Number(prior, "accumulator") &&
                    Number(nextState, "address") == expectedAddress,
                    $"Next-PC latch, RAM address or write-data output differs from the certified frame at edge {edge}.");
            }
            // A disabled edge can hold a previous retired pulse. It cannot
            // publish a second update to the architectural state.
            if (!reset && !(enable && retirement))
                Require(Number(nextState, "pc") == Number(prior, "pc") &&
                    Number(nextState, "accumulator") == Number(prior, "accumulator") &&
                    Number(nextState, "ordinal") == Number(prior, "ordinal") &&
                    Number(nextState, "cycles") == Number(prior, "cycles"),
                    $"Architectural state changed without a certified retirement at edge {edge}.");
            // Validate the visible store even when reset or a hold prevents
            // acceptance. Only the enabled, non-reset path consumes an event.
            if (write)
            {
                Require(retired < input.Frames.Length && !committed && pending.Count == 0 && frameReads == 3 &&
                    input.Frames[retired] is { Reads.Length: 3, Write: { } store } sta &&
                    Number(prior, "address") == store.Address && Number(prior, "write_data") == store.Value &&
                    Number(prior, "opcode") == 0x32 && Number(prior, "low") == sta.Reads[1].Value &&
                    Number(prior, "high") == sta.Reads[2].Value && Number(prior, "pc") == sta.ProgramCounter &&
                    Number(prior, "accumulator") == sta.Accumulator && Number(prior, "ordinal") == (ulong)retired &&
                    Bit(prior, "retired") == "0" && Bit(prior, "fault") == "0",
                    $"Pending store differs from the independent STA frame at edge {edge}.");
            }
            // The producer offers the same unsolicited byte on a disabled
            // slot and the following enabled slot, up to and including retirement.
            bool afterStore = host.Profile == "post-store-response" && retired == 0 && committed;
            if (afterStore)
            {
                Require(firstStoreEdge >= 0 && enable == ((edge - firstStoreEdge) % 2 == 0) &&
                    !reset && !start && !request && pending.Count == 0 && frameReads == 3 &&
                    Bit(high.Inputs, "response_valid") == "1" &&
                    Number(high.Inputs, "read_data") == initialFrame.Reads[2].Value,
                    $"Post-store response stimulus differs at edge {edge}.");
                var next = high.ExpectedOutputs;
                bool retiring = Bit(next, "retired") == "1";
                Require(Bit(next, "fault") == "0" && Bit(next, "request") == "0" &&
                    Bit(next, "write") == "0" && Number(next, "accumulator") == initialFrame.Accumulator &&
                    Number(next, "opcode") == initialFrame.Reads[0].Value &&
                    Number(next, "low") == initialFrame.Reads[1].Value &&
                    Number(next, "high") == initialFrame.Reads[2].Value &&
                    (retiring || Number(next, "pc") == initialFrame.ProgramCounter &&
                        Number(next, "ordinal") == 0 && Bit(next, "cycles") == Bit(prior, "cycles") &&
                        Number(next, "phase") == Number(prior, "phase") + (enable ? 1UL : 0UL)),
                    $"Post-store response changed the STA state at edge {edge}.");
            }
            if (reset)
            {
                resets++;
                Require(high.ExpectedOutputs.Count == plan.Scenario.Vectors[0].ExpectedOutputs.Count &&
                    high.ExpectedOutputs.All(p => plan.Scenario.Vectors[0].ExpectedOutputs.TryGetValue(p.Key, out string? value) &&
                        value == p.Value), "Controller did not return to its reset state.");
                if (faultProbe)
                {
                    Require(edge == plan.EdgeCount - 2 && retried && !enable && !request && start &&
                        Bit(high.Inputs, "response_valid") == "0" && Number(high.Inputs, "read_data") == 0 &&
                        Bit(prior, "fault") == "1" && Bit(high.ExpectedOutputs, "fault") == "0",
                        "Expected disabled reset after the fault retry.");
                    // Pending responses belong to the cancelled instruction, never to its restart.
                    pending.Clear();
                    continue;
                }
                if (staleFetch)
                {
                    Require(retired == 0 && reads == 1 && writes == 0 && !write && !start &&
                        Bit(high.Inputs, "response_valid") == "0" && Number(high.Inputs, "read_data") == 0 &&
                        (resets == 1
                            ? enable && !request && latency > 0 && pending.Count == 1 && pending.ContainsKey(slot)
                            : resets == 2 && edge == staleResetEdge + 5 && !enable && request &&
                                staleIgnored && pending.Count == 0),
                        "Fetch cancellation or retry differs from the memory calendar.");
                    if (resets == 1) staleResetEdge = edge;
                    // Reset suppresses CPU delivery. Keep the external byte until the next enabled slot.
                    frameReads = 0;
                    continue;
                }
                Require(pending.Count == 0 && retired == 0, "Reset interrupted an unexpected memory transaction.");
                if (fetchReset)
                    Require(eventIndex == 0 && !write && (resets == 1 ? enable && !request && start : !enable && request && !start),
                        "Reset must cancel the initial fetch before acceptance.");
                else
                {
                    Require(storeReset && edge == plan.EdgeCount - 2 && enable && start &&
                        Bit(high.Inputs, "response_valid") == "1" &&
                        Number(high.Inputs, "read_data") == byte.MaxValue && reads == 3 && !input.Frames.IsDefaultOrEmpty,
                        "Reset does not match the selected store boundary.");
                    var first = input.Frames[0];
                    bool beforeStore = host.Profile == "reset-before-store";
                    Require(first is not null && first.Write is not null &&
                        first.InitialImageSha256 == observed.InitialImageSha256 && version == first.InitialImageSha256 &&
                        (beforeStore ? write && writes == 0 && !committed : !request && writes == 1 && committed) &&
                        Hash(image) == (beforeStore ? first.InitialImageSha256 : first.ResultImageSha256),
                        "Reset does not match the selected store boundary or independent image version.");
                }
                continue;
            }
            if (storeReset && resets == 1)
            {
                var first = input.Frames[0];
                var restarted = high.ExpectedOutputs;
                // This edge launches the fetch. RAM cannot accept it until a
                // subsequent enabled edge, which is outside the probe.
                Require(enable && start && !request && pending.Count == 0 &&
                    Bit(high.Inputs, "response_valid") == "0" && Number(high.Inputs, "read_data") == 0 &&
                    Bit(restarted, "request") == "1" && Bit(restarted, "write") == "0" &&
                    Bit(restarted, "retired") == "0" && Bit(restarted, "fault") == "0" &&
                    Number(restarted, "address") == first.ProgramCounter &&
                    Number(restarted, "pc") == first.ProgramCounter &&
                    Number(restarted, "accumulator") == first.Accumulator &&
                    Number(restarted, "ordinal") == 0,
                    "Expected one unaccepted fetch from the initial PC after store reset.");
                continue;
            }
            if (storeStall && writes == 1 && !heldAfterStore)
            {
                Require(!enable && !request && start && Bit(high.Inputs, "response_valid") == "1" &&
                    Number(high.Inputs, "read_data") == (ulong)(input.Frames[0].Write!.Value ^ byte.MaxValue),
                    "Expected the disabled response probe immediately after the first store.");
                heldAfterStore = true;
            }
            if (staleFetch && resets == 1)
            {
                bool responseValid = Bit(high.Inputs, "response_valid") == "1";
                ulong data = Number(high.Inputs, "read_data");
                Require((edge - staleResetEdge) switch
                {
                    1 or 2 => enable == (edge == staleResetEdge + 2) && !start && !request &&
                        responseValid && pending.TryGetValue(slot, out var stale) && data == stale.Data,
                    3 => enable && start && !request && !responseValid && data == 0 && staleIgnored,
                    4 => !enable && !start && request && !responseValid && data == 0,
                    _ => false
                }, $"Stale fetch stimulus differs at edge {edge}.");
            }
            if (!enable)
            {
                Require(prior.Count == high.ExpectedOutputs.Count &&
                    prior.All(p => high.ExpectedOutputs.TryGetValue(p.Key, out string? value) && value == p.Value),
                    "Controller changed while memory acceptance was disabled.");
                if (storeStall && write && writes == 0)
                {
                    ulong data = Number(prior, "write_data");
                    Require(heldStores < 3 && start == (heldStores == 0) &&
                        Bit(high.Inputs, "response_valid") == (heldStores < 2 ? "1" : "0") &&
                        Number(high.Inputs, "read_data") == (heldStores == 0 ? data ^ byte.MaxValue : heldStores == 1 ? data : 0),
                        "Store hold stimulus differs from the selected profile.");
                    heldStores++;
                }
                continue;
            }
            // Events name physical edges. The memory schedule advances only on enabled slots.
            Require(retired < input.Frames.Length, "Extra enabled edge after the last retirement.");
            var frame = input.Frames[retired];
            if (busyStart)
            {
                bool idle = Number(prior, "phase") == 0 && Number(prior, "gap") == 0 && !request;
                if (!start)
                {
                    Require(idle && retired > 0 && idleAfterBusy == retired - 1 &&
                        prior.Count == high.ExpectedOutputs.Count &&
                        prior.All(p => high.ExpectedOutputs.TryGetValue(p.Key, out string? value) && value == p.Value),
                        "Busy start did not leave an idle edge after cooldown.");
                    idleAfterBusy++;
                }
                else if (idle)
                    Require(idleAfterBusy == retired && Bit(high.ExpectedOutputs, "request") == "1" &&
                        Bit(high.ExpectedOutputs, "write") == "0" &&
                        Number(high.ExpectedOutputs, "address") == frame.ProgramCounter,
                        "A fresh start must launch exactly one fetch after the idle edge.");
            }
            if (request)
            {
                ushort address = checked((ushort)Number(prior, "address"));
                if (write)
                {
                    Require(!storeStall || writes > 0 || heldStores == 3, "Missing hold sequence before the first store.");
                    byte data = checked((byte)Number(prior, "write_data"));
                    Require(Bit(high.ExpectedOutputs, "retired") == "0" && Bit(high.ExpectedOutputs, "fault") == "0" &&
                        Bit(high.ExpectedOutputs, "request") == "0" && Bit(high.ExpectedOutputs, "write") == "0" &&
                        Number(high.ExpectedOutputs, "pc") == frame.ProgramCounter &&
                        Number(high.ExpectedOutputs, "accumulator") == frame.Accumulator &&
                        Number(high.ExpectedOutputs, "ordinal") == (ulong)retired,
                        "Store acceptance must clear the request before retirement.");
                    MatchEvent(edge, "write", address, data);
                    if (writes == 0) firstStoreEdge = edge;
                    image[address] = data;
                    committed = true;
                    writes++;
                }
                else
                {
                    byte data = image[address];
                    Require(!committed && frameReads < frame.Reads.Length &&
                        frame.Reads[frameReads].Address == address && frame.Reads[frameReads].Value == data,
                        "Read differs from the independent frame or follows its store.");
                    MatchEvent(edge, "read", address, data);
                    Require(pending.TryAdd(checked(slot + latency), (frameReads, data)), "Read responses overlap.");
                    frameReads++;
                    reads++;
                }
            }
            bool due = pending.Remove(slot++, out var scheduledRead);
            byte response = scheduledRead.Data;
            bool valid = Bit(high.Inputs, "response_valid") == "1";
            ulong busData = Number(high.Inputs, "read_data");
            if (faultProbe && edge >= plan.EdgeCount - 4)
            {
                var q = high.ExpectedOutputs;
                Require(!write && !committed && Bit(q, "write") == "0" && Bit(q, "retired") == "0",
                    "A response probe wrote memory or retired.");
                if (edge == plan.EdgeCount - 1)
                {
                    Require(retried && resets == 1 && !request && start && !valid && !due &&
                        Bit(q, "fault") == "0" && Bit(q, "request") == "1" &&
                        Number(q, "address") == initialFrame.ProgramCounter &&
                        Number(q, "pc") == initialFrame.ProgramCounter &&
                        Number(q, "accumulator") == initialFrame.Accumulator && Number(q, "ordinal") == 0,
                        "Expected an unaccepted fetch at the reset PC.");
                    continue;
                }
                Require(Bit(q, "fault") == "1" && Bit(q, "request") == "0" &&
                    Number(q, "phase") == 0 && Number(q, "pc") == frame.ProgramCounter &&
                    Number(q, "accumulator") == frame.Accumulator && Number(q, "ordinal") == (ulong)retired &&
                    Bit(q, "cycles") == Bit(prior, "cycles") && Bit(q, "opcode") == Bit(prior, "opcode") &&
                    Bit(q, "low") == Bit(prior, "low") && Bit(q, "high") == Bit(prior, "high"),
                    $"Response fault or retry changed architectural state at edge {edge}.");
                if (!faultSeen)
                {
                    var heldOffer = plan.Scenario.Vectors[2 * edge - 2].Inputs;
                    Require(Bit(heldOffer, contract.ResetPort) == "0" &&
                        Bit(heldOffer, "enable") == "0" && Bit(heldOffer, "start") == "0" &&
                        Bit(heldOffer, "response_valid") == (valid ? "1" : "0") &&
                        Number(heldOffer, "read_data") == busData,
                        $"Expected the same response offer on the disabled edge before fault at edge {edge}.");
                    Require(edge == plan.EdgeCount - 4 && !start && frameReads > 0 && (host.Profile switch
                    {
                        "missing-fetch-response" => frameReads == 1 && due && !valid && busData == response,
                        "unsupported-opcode" => frameReads == 1 && due && valid && busData == 0xff &&
                            response == frame.Reads[0].Value,
                        "unsolicited-response" => !due && valid && busData == 0,
                        "early-low-response" or "early-high-response" =>
                            frameReads == earlyOperand + 1 && !due && valid && latency > 0 &&
                            pending.TryGetValue(slot, out var next) && next.Ordinal == earlyOperand &&
                            busData == next.Data && next.Data == frame.Reads[earlyOperand].Value,
                        "late-low-response" => frameReads == 2 && due && scheduledRead.Ordinal == 1 && !valid && busData == response,
                        "late-high-response" => frameReads == 3 && due && scheduledRead.Ordinal == 2 && !valid && busData == response,
                        _ => false
                    }), "Injected response differs from the selected fault profile.");
                    faultSeen = true;
                }
                else
                {
                    int retryOperand = host.Profile switch
                    {
                        "late-low-response" => 1,
                        "late-high-response" => 2,
                        _ => earlyOperand
                    };
                    Require(edge == plan.EdgeCount - 3 && !request && start && valid == (retryOperand != 0) &&
                        (retryOperand != 0 ? busData == frame.Reads[retryOperand].Value : busData == 0) &&
                        (earlyOperand == 0 || due && scheduledRead.Ordinal == earlyOperand && response == busData),
                        "Expected a sticky fault on the immediate retry.");
                    retried = true;
                }
                continue;
            }
            if (staleFetch && resets == 1 && !staleIgnored)
            {
                Require(!request && due && valid && busData == response &&
                    Bit(high.ExpectedOutputs, "request") == "0" && Bit(high.ExpectedOutputs, "fault") == "0" &&
                    Bit(high.ExpectedOutputs, "retired") == "0" && Bit(high.ExpectedOutputs, "write") == "0" &&
                    Number(high.ExpectedOutputs, "phase") == 0 && Number(high.ExpectedOutputs, "ordinal") == 0 &&
                    Number(high.ExpectedOutputs, "pc") == initialFrame.ProgramCounter &&
                    Number(high.ExpectedOutputs, "accumulator") == initialFrame.Accumulator,
                    "Stale fetch was not ignored after reset.");
                staleIgnored = true;
            }
            else if (staleFetch && resets == 1)
            {
                var restarted = high.ExpectedOutputs;
                Require(!due && Bit(restarted, "request") == "1" && Bit(restarted, "write") == "0" &&
                    Bit(restarted, "retired") == "0" && Bit(restarted, "fault") == "0" &&
                    Number(restarted, "address") == initialFrame.ProgramCounter &&
                    Number(restarted, "pc") == initialFrame.ProgramCounter &&
                    Number(restarted, "accumulator") == initialFrame.Accumulator && Number(restarted, "ordinal") == 0,
                    "Expected an unaccepted fetch after ignoring the stale response.");
            }
            else if (afterStore)
                Require(!due, "The post-store probe overlapped a scheduled response.");
            else
                Require(valid == due && (!due || busData == response),
                    "Read response differs from the memory image or latency.");
            // A cancelled fetch may still arrive at the bus, but it no
            // longer owns a destination in the controller.
            int destination = due && !(staleFetch && resets == 1) ? scheduledRead.Ordinal : -1;
            var outputs = high.ExpectedOutputs;
            Require(destination is >= -1 and <= 2 &&
                Number(outputs, "opcode") == (destination == 0 ? response : Number(prior, "opcode")) &&
                Number(outputs, "low") == (destination == 1 ? response : Number(prior, "low")) &&
                Number(outputs, "high") == (destination == 2 ? response : Number(prior, "high")),
                $"Read response changed the wrong CPU latch or missed its destination at edge {edge}.");
            if (Bit(high.ExpectedOutputs, "retired") == "1")
            {
                Require(!storeReset && pending.Count == 0 && frameReads == frame.Reads.Length &&
                    committed == (frame.Write is not null) && version == frame.InitialImageSha256 &&
                    Bit(high.ExpectedOutputs, "request") == "0" && Bit(high.ExpectedOutputs, "write") == "0" &&
                    Bit(high.ExpectedOutputs, "fault") == "0" && Number(high.ExpectedOutputs, "phase") == 0 &&
                    Number(high.ExpectedOutputs, "ordinal") == (ulong)retired + 1 &&
                    Number(high.ExpectedOutputs, "pc") == frame.NextPc,
                    $"Retirement {retired} differs from the memory frame.");
                Require(Number(high.ExpectedOutputs, "accumulator") == frame.Accumulator &&
                    Number(high.ExpectedOutputs, "cycles") == (ulong)frame.Cycles,
                    $"Retirement {retired} accumulator or cycles differ from the independent CPU frame.");
                if (committed) version = Hash(image);
                Require(version == frame.ResultImageSha256, "Memory version differs at retirement.");
                retired++;
                frameReads = 0;
                committed = false;
            }
        }
        string finalImage = Hash(image);
        Require(resets == (storeReset || faultProbe ? 1 : fetchReset || staleFetch ? 2 : 0) &&
            (faultProbe ? retried && finalImage == version :
                storeReset ? writes == (host.Profile == "reset-after-store" ? 1 : 0) &&
                    !input.Frames.IsDefaultOrEmpty && finalImage == (host.Profile == "reset-after-store"
                        ? input.Frames[0].ResultImageSha256 : input.Frames[0].InitialImageSha256) : retired == input.Frames.Length) &&
            (!storeStall || heldStores == 3 && heldAfterStore) &&
            (!busyStart || idleAfterBusy == input.Frames.Length - 1) &&
            pending.Count == 0 && eventIndex == observed.Events.Length && finalImage == observed.FinalImageSha256,
            "Memory event count, reset boundary or final image differs.");
        token.ThrowIfCancellationRequested();
        return new("Matched", observationPin, observed.InitialImageSha256, finalImage, reads, writes);
    }
}
