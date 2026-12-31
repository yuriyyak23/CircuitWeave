using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Independent external-bus stimulus and architectural expectations for a certified CPU window.</summary>
public static class CpuWindowRtlScenario
{
    public static ExternalSimulationScenario Build(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        string expectedTraceSha256, CancellationToken token = default) =>
        BuildCore(plan, initialImage, expectedTraceSha256, holdPendingWrite: false, holdBoundaries: false,
            missingHighResponse: false, token);

    /// <summary>Hold every store, read response and retirement boundary for one disabled edge.</summary>
    public static ExternalSimulationScenario BuildWithBoundaryHolds(CpuWindowPlan plan,
        ReadOnlyMemory<byte> initialImage, string expectedTraceSha256, CancellationToken token = default) =>
        BuildCore(plan, initialImage, expectedTraceSha256, holdPendingWrite: false, holdBoundaries: true,
            missingHighResponse: false, token);

    /// <summary>Diagnostic trace for a missing high-byte response and sticky controller fault.</summary>
    public static ExternalSimulationScenario BuildWithMissingHighResponse(CpuWindowPlan plan,
        ReadOnlyMemory<byte> initialImage, string expectedTraceSha256, CancellationToken token = default)
        => BuildCore(plan, initialImage, expectedTraceSha256, holdPendingWrite: false, holdBoundaries: false,
            missingHighResponse: true, token);

    /// <summary>Optionally hold the first pending write for one disabled edge before accepting it.</summary>
    public static ExternalSimulationScenario Build(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        string expectedTraceSha256, bool holdPendingWrite, CancellationToken token)
        => BuildCore(plan, initialImage, expectedTraceSha256, holdPendingWrite, holdBoundaries: false,
            missingHighResponse: false, token);

    private static ExternalSimulationScenario BuildCore(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        string expectedTraceSha256, bool holdPendingWrite, bool holdBoundaries, bool missingHighResponse,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        static void Require(bool ok, string why)
        {
            if (!ok) throw new VerificationRefusal("HWV1043", "CPU window RTL scenario: " + why);
        }
        static string Sha(byte[] image) => Convert.ToHexStringLower(SHA256.HashData(image));
        Require(plan is not null && initialImage.Length == 65536 && ExternalSimulationDigests.IsSha256(expectedTraceSha256) &&
            CpuWindowPlan.ExpectationDigest(plan.AttemptId, plan.Frames) == expectedTraceSha256, "invalid independent pins.");
        Require(!missingHighResponse || plan.Frames[0].Write is not null,
            "the diagnostic requires a first STA frame.");
        var dispatch = plan.CertifyDispatch(token);
        var target = plan.Schedules[0]!.Problem;
        var memory = target.MemoryPorts.Single();
        int latency = memory.ReadLatencyCycles;
        int pcLatency = target.Operations.Single(op => op.Id == "step.next-pc").ResultLatencyCycles
            ?? throw new VerificationRefusal("HWV1043", "CPU window RTL scenario: missing PC result latency.");
        int addressLatency = target.Operations.Single(op => op.Id == "sta.form-address").ResultLatencyCycles
            ?? throw new VerificationRefusal("HWV1043", "CPU window RTL scenario: missing address result latency.");
        Require(latency is >= 0 and <= 30, "unsupported memory latency.");
        byte[] image = initialImage.ToArray();
        bool mixed = plan.CmaComplement is not null;
        var ports = mixed ? ExternalSimulationDigests.CpuWindowMixedPorts : ExternalSimulationDigests.CpuWindowPorts;
        var vectors = new List<ExternalSimulationVector>();
        var state = ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
            .ToDictionary(p => p.Name, _ => 0, StringComparer.Ordinal);
        state["pc"] = plan.Frames[0].ProgramCounter;
        state["write_data"] = plan.Frames[0].Accumulator;
        if (mixed)
        {
            state["accumulator"] = plan.Frames[0].Accumulator;
            state["next_accumulator"] = plan.Frames[0].Accumulator;
        }
        void Sample(int clk, int reset, int enable, int start, int valid, int data)
        {
            token.ThrowIfCancellationRequested();
            Require(vectors.Count < 32768, "vector budget exceeded.");
            var inputs = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["clk"] = clk.ToString("x"), ["reset"] = reset.ToString("x"), ["enable"] = enable.ToString("x"),
                ["start"] = start.ToString("x"), ["response_valid"] = valid.ToString("x"), ["read_data"] = data.ToString("x2")
            };
            var outputs = ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
                .ToDictionary(p => p.Name, p => state[p.Name].ToString("x").PadLeft((p.Width + 3) / 4, '0'),
                    StringComparer.Ordinal);
            vectors.Add(new(inputs, outputs));
        }
        void Edge(int start, int valid, int data, Action transition)
        {
            Sample(0, 0, 1, start, valid, data);
            // The registered bus samples pre-edge A, including on CMA retirement.
            if (mixed) state["write_data"] = state["accumulator"];
            transition();
            Sample(1, 0, 1, start, valid, data);
        }
        void HoldBoundary(int valid = 0, int data = 0)
        {
            Sample(0, 0, 0, 0, valid, data);
            Sample(1, 0, 0, 0, valid, data);
        }
        Sample(1, 1, 0, 0, 0, 0);
        Edge(1, 0, 0, () =>
        {
            state["request"] = 1;
            state["address"] = state["pc"];
            state["phase"] = 1;
        });
        // Hold the first outstanding request for one disabled edge. The RAM
        // shares the same enable, so this edge creates no accepted effect.
        Sample(0, 0, 0, 0, 0, 0);
        Sample(1, 0, 0, 0, 0, 0);
        int edges = 0;
        bool earlyOperandAddress = plan.UsesEarlyOperandAddress();
        for (int i = 0; i < plan.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var frame = plan.Frames[i];
            bool sta = frame.Write is not null;
            int pc = frame.ProgramCounter;
            bool cma = frame.IsCma();
            Require(Sha(image) == frame.InitialImageSha256 && state["pc"] == pc &&
                state["ordinal"] == i && image[pc] == (sta ? 0x32 : cma ? 0x2F : 0) &&
                (!cma || mixed) && (!mixed || state["accumulator"] == frame.Accumulator), $"image/state lineage at {i}.");
            var reads = new List<StaOracleRead> { new((ushort)pc, image[pc]) };
            StaOracleWrite? write = null;
            if (sta)
            {
                if (i == 0) ClockedStaReplay.RequireSemVector(frame.AsSta(), frame.InitialImageSha256);
                ushort lo = unchecked((ushort)(pc + 1)), hi = unchecked((ushort)(pc + 2));
                reads.Add(new(lo, image[lo]));
                reads.Add(new(hi, image[hi]));
                write = new((ushort)(image[lo] | image[hi] << 8), frame.Accumulator);
            }
            byte? nextAccumulator = cma ? unchecked((byte)~frame.Accumulator) : null;
            Require(reads.SequenceEqual(frame.Reads) && write == frame.Write &&
                frame.NextPc == unchecked((ushort)(pc + (sta ? 3 : 1))) && frame.Cycles == (sta ? 13 : 4) &&
                (cma ? frame.NextAccumulator == nextAccumulator : frame.NextAccumulator is null),
                $"architectural effects at {i}.");
            var schedule = plan.Schedules[i];
            var slots = schedule?.Certificate.Assignments.ToDictionary(a => a.OperationId, a => a.StartCycle, StringComparer.Ordinal);
            int retire = sta ? schedule!.RetirementCycle : cma
                ? CpuWindowSchedule.CmaRetirementCycle(plan.Schedules[0]!, plan.CmaComplement!)
                : CpuWindowSchedule.NopRetirementCycle(plan.Schedules[0]!);
            int pcCapture = retire - 1;
            bool overlap = sta && schedule!.IsNextPcOverlapped();
            bool storeAccepted = false;
            int? addressCapture = sta ? checked(slots!["sta.form-address"] + addressLatency - 1) : null;
            int? operandLowCapture = sta && plan.OperandAddress?.ResultLatencyCycles == 2
                ? checked(slots!["sta.read-low"] - 1) : null;
            int? discardedOperandCompletion = !sta && earlyOperandAddress ? latency + 1 : null;
            int? operandHighCapture = sta && plan.OperandAddress?.ResultLatencyCycles == 2
                ? checked(slots!["sta.read-high"] - 1) : null;
            var responses = new Dictionary<int, int>();
            for (int c = 0; c <= retire; c++, edges++)
            {
                token.ThrowIfCancellationRequested();
                Require(state["phase"] == c + 1 && state["fault"] == 0 && state["pc"] == pc, $"phase at {i}/{c}.");
                string? op = null;
                if (sta)
                {
                    foreach (string id in new[] { "step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator" })
                        if (slots![id] == c) op = id;
                }
                else if (c == 0) op = "step.fetch-opcode";
                Require(state["request"] == (op is null ? 0 : 1) &&
                    state["write"] == (op == "sta.write-accumulator" ? 1 : 0), $"request at {i}/{c}.");
                if (op is not null)
                {
                    int address = state["address"];
                    if (op == "sta.write-accumulator")
                    {
                        Require(write is not null && address == write.Address && state["write_data"] == write.Value,
                            $"store at {i}/{c}.");
                    }
                    else
                    {
                        int index = op == "step.fetch-opcode" ? 0 : op == "sta.read-low" ? 1 : 2;
                        Require(address == reads[index].Address && image[address] == reads[index].Value &&
                            responses.TryAdd(checked(c + latency), image[address]), $"read at {i}/{c}.");
                    }
                }
                bool valid = responses.Remove(c, out int data);
                int phase = c + 1;
                bool fetch = phase == (sta ? slots!["step.fetch-opcode"] : 0) + latency + 1;
                bool low = sta && phase == slots!["sta.read-low"] + latency + 1;
                bool high = sta && phase == slots!["sta.read-high"] + latency + 1;
                Require(valid == (fetch || low || high), $"response at {i}/{c}.");
                if (missingHighResponse && i == 0 && sta && high)
                {
                    Require(valid && data == reads[2].Value && state["fault"] == 0,
                        "the expected high-byte response is unavailable.");
                    // The response is deliberately absent. Keep its data pin at the
                    // expected byte so the diagnostic isolates valid/ready handling.
                    HoldBoundary(0, data);
                    Sample(0, 0, 1, 0, 0, data);
                    state["phase"] = 0;
                    state["request"] = 0;
                    state["write"] = 0;
                    state["retired"] = 0;
                    state["fault"] = 1;
                    Sample(1, 0, 1, 0, 0, data);
                    // A retry with a valid byte must leave the faulted state sticky.
                    Sample(0, 0, 1, 1, 1, data);
                    Sample(1, 0, 1, 1, 1, data);
                    token.ThrowIfCancellationRequested();
                    return new(ports, vectors.ToImmutableArray(), true,
                        ExternalSimulationDigests.CpuWindowClockContract);
                }
                bool done = c == retire;
                bool acceptingWrite = op == "sta.write-accumulator";
                if (overlap && c == pcCapture)
                    Require(acceptingWrite && !storeAccepted, $"overlapped PC capture lacks a store at {i}/{c}.");
                if (overlap && done)
                    Require(storeAccepted && state["next_pc"] == frame.NextPc,
                        $"overlapped retirement lacks an accepted store and captured PC at {i}/{c}.");
                if ((acceptingWrite && i == 0 && holdPendingWrite) ||
                    (holdBoundaries && (acceptingWrite || valid || done || cma && c == pcCapture ||
                        pcLatency == 2 && c == pcCapture || addressLatency == 2 && c == addressCapture ||
                        c == operandLowCapture || c == operandHighCapture || c == discardedOperandCompletion)))
                    HoldBoundary(valid ? 1 : 0, valid ? data : 0);
                int gap = dispatch.Gaps[i];
                bool immediate = done && i + 1 < plan.Frames.Length && gap == 0;
                Edge(0, valid ? 1 : 0, valid ? data : 0, () =>
                {
                    if (fetch) state["opcode"] = data;
                    if (low) state["low"] = data;
                    if (high) state["high"] = data;
                    if (addressCapture == c) state["address"] = write!.Address;
                    if (pcCapture == c) state["next_pc"] = frame.NextPc;
                    if (cma && c == pcCapture) state["next_accumulator"] = nextAccumulator!.Value;
                    state["retired"] = done ? 1 : 0;
                    if (done)
                    {
                        state["pc"] = state["next_pc"];
                        if (cma) state["accumulator"] = state["next_accumulator"];
                        state["cycles"] = frame.Cycles;
                        state["ordinal"] = i + 1;
                        state["gap"] = gap;
                    }
                    state["phase"] = done ? (immediate ? 1 : 0) : phase + 1;
                    int next = c + 1;
                    bool readLow = !done && sta && next == slots!["sta.read-low"];
                    bool readHigh = !done && sta && next == slots!["sta.read-high"];
                    bool store = !done && sta && next == slots!["sta.write-accumulator"];
                    state["request"] = immediate || readLow || readHigh || store ? 1 : 0;
                    state["write"] = store ? 1 : 0;
                    if (readLow) state["address"] = unchecked((ushort)(pc + 1));
                    if (readHigh) state["address"] = unchecked((ushort)(pc + 2));
                    if (immediate) state["address"] = frame.NextPc;
                });
                if (overlap && c == pcCapture)
                    Require(state["pc"] == pc && state["ordinal"] == i && state["retired"] == 0 &&
                        state["next_pc"] == frame.NextPc, $"early architectural PC or retirement at {i}/{c}.");
                if (acceptingWrite)
                {
                    image[write!.Address] = write.Value;
                    storeAccepted = true;
                }
            }
            Require(responses.Count == 0 && Sha(image) == frame.ResultImageSha256, $"result image at {i}.");
            for (int wait = dispatch.Gaps[i]; wait > 0; wait--, edges++)
            {
                int remaining = wait;
                Edge(0, 0, 0, () =>
                {
                    state["retired"] = 0;
                    state["gap"] = remaining - 1;
                    state["phase"] = remaining == 1 ? 1 : 0;
                    state["request"] = remaining == 1 ? 1 : 0;
                    if (remaining == 1) state["address"] = state["pc"];
                });
            }
        }
        Require(edges == dispatch.EnabledEdges, "enabled edge count differs.");
        Edge(0, 0, 0, () => { state["retired"] = 0; });
        token.ThrowIfCancellationRequested();
        return new(ports, vectors.ToImmutableArray(), true,
            ExternalSimulationDigests.CpuWindowClockContract);
    }
}
