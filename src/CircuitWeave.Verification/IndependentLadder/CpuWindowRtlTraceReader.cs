using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Reopens a matched EXT03 trace and independently reconstructs CPU bus effects.
/// Transport invocation and bytecode hashes are retained observations. Their raw
/// executable identity, audit input and bytecode are outside this reader's inputs.
/// </summary>
public static class CpuWindowRtlTraceReader
{
    private static readonly Regex Row = new(@"\ACWEXT03\|([0-9]+)\|([0-9a-fA-F]+)\z",
        RegexOptions.CultureInvariant);

    public static ImmutableArray<CpuWindowFrame> Read(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        ExternalSimulationRequest request, ExternalSimulationObservation observation, CancellationToken token = default) =>
        ReadCore(plan, initialImage, request, observation, holdPendingWrite: false,
            boundaryHolds: false, missingHighResponse: false, token);

    public static ImmutableArray<CpuWindowFrame> Read(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        ExternalSimulationRequest request, ExternalSimulationObservation observation, bool holdPendingWrite,
        CancellationToken token = default) =>
        ReadCore(plan, initialImage, request, observation, holdPendingWrite,
            boundaryHolds: false, missingHighResponse: false, token);

    /// <summary>Read a trace whose pending bus effects and retirement edges each include disabled boundary holds.</summary>
    public static ImmutableArray<CpuWindowFrame> ReadWithBoundaryHolds(CpuWindowPlan plan,
        ReadOnlyMemory<byte> initialImage, ExternalSimulationRequest request,
        ExternalSimulationObservation observation, CancellationToken token = default) =>
        ReadCore(plan, initialImage, request, observation, holdPendingWrite: false,
            boundaryHolds: true, missingHighResponse: false, token);

    /// <summary>Validate the missing-high-response fault and retry diagnostic trace.</summary>
    public static void ReadMissingHighResponse(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        ExternalSimulationRequest request, ExternalSimulationObservation observation,
        CancellationToken token = default) =>
        _ = ReadCore(plan, initialImage, request, observation, holdPendingWrite: false,
            boundaryHolds: false, missingHighResponse: true, token);

    private static ImmutableArray<CpuWindowFrame> ReadCore(CpuWindowPlan plan, ReadOnlyMemory<byte> initialImage,
        ExternalSimulationRequest request, ExternalSimulationObservation observation, bool holdPendingWrite,
        bool boundaryHolds, bool missingHighResponse, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Require(plan is not null && request is not null && observation is not null, "Missing input.");
            string expectation = CpuWindowPlan.ExpectationDigest(plan.AttemptId, plan.Frames);
            var scenario = boundaryHolds
                ? CpuWindowRtlScenario.BuildWithBoundaryHolds(plan, initialImage, expectation, token)
                : missingHighResponse
                    ? CpuWindowRtlScenario.BuildWithMissingHighResponse(plan, initialImage, expectation, token)
                    : CpuWindowRtlScenario.Build(plan, initialImage, expectation, holdPendingWrite, token);
            string planHash = ExternalSimulationDigests.PlanSha256(scenario);
            string clockHash = ExternalSimulationDigests.ClockSha256(scenario);
            Require(request.Scenario is { } supplied && supplied.Clocked &&
                supplied.ClockContractText == ExternalSimulationDigests.CpuWindowClockContract &&
                SameScenario(supplied, scenario, token) &&
                request.TestPlanDigest == planHash && request.TimingContractDigest == clockHash &&
                request.RequestedWaveformFormats is { Count: 0 }, "Scenario or timing differs.");
            Require(request.TopModule == "cw_cpu_window" &&
                ExternalSimulationDigests.IsSha256(request.SourceSha256) &&
                ExternalSimulationDigests.IsSha256(request.RtlSetDigest) &&
                observation.Status == ExternalSimulationStatus.Matched && observation.ExitCode == 0 &&
                !observation.Truncated && observation.DiagnosticCode == "CWEXT03-VECTORS-MATCHED" &&
                observation.FailureReason is null && observation.WaveformSha256 is null &&
                observation.CoverageSha256 is null && observation.SourceSha256 == request.SourceSha256 &&
                observation.RtlSha256 == request.RtlSetDigest && observation.VectorSha256 == planHash &&
                observation.ClockSha256 == clockHash && ExternalSimulationDigests.IsSha256(observation.BytecodeSha256),
                "Observation pins or status differ.");
            Require(observation.CocotbDriverSha256 == ExternalSimulationDigests.Text(CocotbScenarioDriver.ForCpuWindow(scenario)),
                "Driver digest differs.");
            Require(observation.HarnessSha256 == ExternalSimulationDigests.Text(Harness(request.TopModule, scenario)),
                "Harness digest differs.");
            string directory = observation.ArtifactDirectory ?? "";
            Require(IsCanonicalLinuxPath(request.WorkingDirectory) && IsCanonicalLinuxPath(directory),
                "Invalid Linux run directory.");
            int slash = directory.LastIndexOf('/');
            string parent = slash == 0 ? "/" : directory[..slash];
            string leaf = directory[(slash + 1)..];
            Require(parent == request.WorkingDirectory && leaf.StartsWith("cw-ext03-", StringComparison.Ordinal) &&
                leaf.Length == 41 && Guid.TryParseExact(leaf[9..], "N", out Guid runId) &&
                runId.ToString("N") == leaf[9..], "Run directory is not the exact direct child.");
            string rtl = directory + "/candidate.sv";
            string tb = directory + "/cw_ext03_tb.sv";
            string binary = directory + "/simulation.vvp";
            string[][] argv = [["-V"], ["-V"], ["-g2012", "-s", "cw_ext03_tb", "-o", binary, rtl, tb], ["-n", binary]];
            string[] stages = ["iverilog-version", "vvp-version", "iverilog-compile", "vvp-execute"];
            ExternalSimulationToolPin?[] pins = [request.Iverilog, request.Vvp, request.Iverilog, request.Vvp];
            Require(observation.Steps is { Count: 4 } && observation.Samples is not null &&
                observation.Samples.Count == scenario.Vectors.Count, "Incomplete trace.");
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                var step = observation.Steps[i];
                var pin = pins[i];
                string tool = i is 0 or 2 ? "iverilog" : "vvp";
                Require(step is not null && pin is not null && pin.ToolId == tool &&
                    ExternalSimulationDigests.IsSha256(pin.BinarySha256) &&
                    ExternalSimulationDigests.IsSha256(pin.VersionTranscriptSha256) &&
                    !string.IsNullOrWhiteSpace(pin.ExactVersion) &&
                    step.Stage == stages[i] && step.ToolId == tool && step.BinarySha256 == pin.BinarySha256 &&
                    step.ExactVersion == pin.ExactVersion && step.VersionTranscriptSha256 == pin.VersionTranscriptSha256 &&
                    step.WorkingDirectory == directory && step.Arguments is not null && step.Arguments.SequenceEqual(argv[i]) &&
                    step.ArgumentsSha256 == ExternalSimulationDigests.Text(JsonSerializer.Serialize(argv[i])) &&
                    step.ExitCode == 0 && !step.Truncated && ExternalSimulationDigests.IsSha256(step.InvocationSha256) &&
                    step.StandardOutput is not null && step.StandardError is not null &&
                    step.StandardOutput.Length <= (i == 3 ? 2_097_152 : 262_144) && step.StandardError.Length <= 262_144 &&
                    step.StdoutSha256 == ExternalSimulationDigests.Text(step.StandardOutput) &&
                    step.StderrSha256 == ExternalSimulationDigests.Text(step.StandardError), "Invalid tool transcript.");
                if (i < 2)
                    Require(pin.VersionTranscriptSha256 == ExternalSimulationDigests.Text(step.StandardOutput + "\n" + step.StandardError) &&
                        (step.StandardOutput + "\n" + step.StandardError).Contains(pin.ExactVersion, StringComparison.Ordinal),
                        "Version transcript differs.");
                if (i == 2) Require(step.StandardOutput.Length == 0 && step.StandardError.Length == 0, "Compiler diagnostics.");
                if (i == 3) Require(step.StandardError.Length == 0 && step.StandardOutput.Length <= 2_097_152 &&
                    observation.TestReportSha256 == step.StdoutSha256, "Runtime diagnostics or report differs.");
            }
            Require(observation.Steps.Select(step => step.InvocationSha256)
                .Distinct(StringComparer.Ordinal).Count() == observation.Steps.Count,
                "Repeated tool invocation in the CPU RTL capture.");
            string transcript = JsonSerializer.Serialize(observation.Steps.Select(s => new
            {
                s.Stage, s.ToolId, s.BinarySha256, s.ExactVersion,
                s.VersionTranscriptSha256, s.ArgumentsSha256, s.WorkingDirectory,
                s.StdoutSha256, s.StderrSha256, s.ExitCode, s.Truncated, s.InvocationSha256
            }));
            Require(observation.ToolInvocationSha256 == ExternalSimulationDigests.Text(transcript), "Transcript digest differs.");

            string[] lines = observation.Steps[3].StandardOutput.Split('\n');
            if (lines.Length > 0 && lines[^1] == "") lines = lines[..^1];
            Require(lines.Length == scenario.Vectors.Count, "Unexpected trace row count.");
            var outputs = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
                .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
            int width = outputs.Sum(p => p.Width);
            var states = new Dictionary<string, ulong>[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                Match m = Row.Match(lines[i].TrimEnd('\r'));
                Require(m.Success && m.Groups[1].Value == i.ToString(CultureInfo.InvariantCulture), "Malformed trace row.");
                string hex = m.Groups[2].Value.ToLowerInvariant();
                Require(hex.Length == (width + 3) / 4, "Invalid aggregate width.");
                BigInteger packed = BigInteger.Parse("0" + hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                Require((packed >> width).IsZero, "Aggregate exceeds width.");
                string expected = ExternalSimulationDigests.PackOutputs(scenario.Ports, scenario.Vectors[i].ExpectedOutputs);
                var sample = observation.Samples[i];
                Require(sample is not null && sample.Index == i && sample.ActualHex == hex &&
                    sample.ExpectedHex == expected && hex == expected, "Trace differs from independent vector.");
                var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
                for (int j = outputs.Length - 1; j >= 0; j--)
                {
                    var p = outputs[j];
                    values.Add(p.Name, (ulong)(packed & ((BigInteger.One << p.Width) - 1)));
                    packed >>= p.Width;
                }
                states[i] = values;
            }
            if (missingHighResponse)
            {
                ValidateMissingHighResponse(plan, initialImage, scenario, states, token);
                return ImmutableArray<CpuWindowFrame>.Empty;
            }
            return Reconstruct(plan, initialImage, scenario, states, holdPendingWrite, boundaryHolds, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (VerificationRefusal) { throw; }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or
            NullReferenceException or KeyNotFoundException or OverflowException or FormatException or IndexOutOfRangeException)
        { throw new VerificationRefusal("HWV1044", "Invalid CPU window RTL trace: " + ex.Message); }
    }

    private static ImmutableArray<CpuWindowFrame> Reconstruct(CpuWindowPlan plan, ReadOnlyMemory<byte> initial,
        ExternalSimulationScenario scenario, Dictionary<string, ulong>[] states, bool holdPendingWrite,
        bool boundaryHolds, CancellationToken token)
    {
        byte[] image = initial.ToArray();
        var dispatch = plan.CertifyDispatch(token);
        var memory = plan.Schedules[0]!.Problem.MemoryPorts.Single();
        int pcLatency = plan.Schedules[0]!.Problem.Operations.Single(op => op.Id == "step.next-pc").ResultLatencyCycles
            ?? throw new VerificationRefusal("HWV1043", "Missing PC result latency.");
        int addressLatency = plan.Schedules[0]!.Problem.Operations.Single(op => op.Id == "sta.form-address").ResultLatencyCycles
            ?? throw new VerificationRefusal("HWV1043", "Missing address result latency.");
        var frames = ImmutableArray.CreateBuilder<CpuWindowFrame>(plan.Frames.Length);
        bool earlyOperandAddress = plan.UsesEarlyOperandAddress();
        int row = 4; // The disabled hold follows the enabled start edge.
        Require(scenario.Vectors[0].Inputs["reset"] == "1" && scenario.Vectors[2].Inputs["start"] == "1" &&
            scenario.Vectors[4].Inputs["enable"] == "0" && states[2].SequenceEqual(states[4]), "Reset/start/hold differs.");
        for (int i = 0; i < plan.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var frame = plan.Frames[i];
            string initialSha = ExternalSimulationDigests.Sha256(image);
            bool sta = frame.Write is not null;
            bool cma = frame.IsCma();
            var schedule = plan.Schedules[i];
            // Arithmetic may share a cycle with a bus operation, so index only bus slots.
            var busSlots = schedule?.Certificate.Assignments.Where(a => a.OperationId is "step.fetch-opcode" or
                "sta.read-low" or "sta.read-high" or "sta.write-accumulator").ToDictionary(a => a.StartCycle, a => a.OperationId);
            int retire = sta ? schedule!.RetirementCycle : cma
                ? CpuWindowSchedule.CmaRetirementCycle(plan.Schedules[0]!, plan.CmaComplement ??
                    throw new VerificationRefusal("HWV1043", "Missing CMA complement profile."))
                : CpuWindowSchedule.NopRetirementCycle(plan.Schedules[0]!);
            int pcCapture = retire - 1;
            bool overlap = sta && schedule!.IsNextPcOverlapped();
            bool storeAccepted = false;
            int addressIssue = sta
                ? schedule!.Certificate.Assignments.Single(a => a.OperationId == "sta.form-address").StartCycle : -1;
            int? addressCapture = sta ? checked(addressIssue + addressLatency - 1) : null;
            int? operandLowCapture = sta && plan.OperandAddress?.ResultLatencyCycles == 2
                ? checked(schedule!.Certificate.Assignments.Single(a => a.OperationId == "sta.read-low").StartCycle - 1)
                : null;
            int? discardedOperandCompletion = !sta && earlyOperandAddress ? memory.ReadLatencyCycles + 1 : null;
            int? operandHighCapture = sta && plan.OperandAddress?.ResultLatencyCycles == 2
                ? checked(schedule!.Certificate.Assignments.Single(a => a.OperationId == "sta.read-high").StartCycle - 1)
                : null;
            var reads = ImmutableArray.CreateBuilder<StaOracleRead>();
            StaOracleWrite? write = null;
            var responses = new Dictionary<int, byte>();
            for (int c = 0; c <= retire; c++)
            {
                token.ThrowIfCancellationRequested();
                var prior = states[row];
                string? op = sta ? (busSlots!.TryGetValue(c, out var value) ? value : null) :
                    c == 0 ? "step.fetch-opcode" : null;
                bool request = op is not null, store = op == "sta.write-accumulator";
                Require(prior["phase"] == (ulong)c + 1 && prior["pc"] == frame.ProgramCounter &&
                    prior["ordinal"] == (ulong)i && prior["fault"] == 0 &&
                    prior["request"] == (request ? 1UL : 0UL) && prior["write"] == (store ? 1UL : 0UL), "Bus control differs.");
                if (plan.CmaComplement is not null)
                    Require(prior["accumulator"] == frame.Accumulator,
                        "Architectural accumulator changed before instruction retirement.");
                if (cma && c == retire)
                    Require(prior["next_accumulator"] == frame.NextAccumulator,
                        "CMA temporary result differs at its retirement edge.");
                if (sta && c >= addressIssue)
                {
                    ulong expectedAddress = c <= addressCapture!.Value
                        ? unchecked((ushort)(frame.ProgramCounter + 2)) : frame.Write!.Address;
                    Require(prior["address"] == expectedAddress, "STA address changed outside its capture cycle.");
                }
                if (request)
                {
                    ushort address = checked((ushort)prior["address"]);
                    if (store)
                    {
                        byte data = checked((byte)prior["write_data"]);
                        Require(write is null && frame.Write == new StaOracleWrite(address, data), "Unexpected write.");
                        write = new(address, data);
                    }
                    else
                    {
                        byte data = image[address];
                        Require(reads.Count < frame.Reads.Length && frame.Reads[reads.Count] == new StaOracleRead(address, data) &&
                            responses.TryAdd(checked(c + memory.ReadLatencyCycles), data), "Unexpected read.");
                        reads.Add(new(address, data));
                    }
                }
                bool valid = responses.Remove(c, out byte response);
                if ((store && i == 0 && holdPendingWrite) ||
                    (boundaryHolds && (store || valid || c == retire || cma && c == pcCapture ||
                        pcLatency == 2 && c == pcCapture || addressLatency == 2 && c == addressCapture ||
                        c == operandLowCapture || c == operandHighCapture || c == discardedOperandCompletion)))
                {
                    int holdLow = row + 1;
                    int holdHigh = row + 2;
                    Require(holdHigh < states.Length &&
                        scenario.Vectors[holdLow].Inputs["clk"] == "0" &&
                        scenario.Vectors[holdHigh].Inputs["clk"] == "1" &&
                        scenario.Vectors[holdLow].Inputs["reset"] == "0" &&
                        scenario.Vectors[holdHigh].Inputs["reset"] == "0" &&
                        scenario.Vectors[holdLow].Inputs["enable"] == "0" &&
                        scenario.Vectors[holdHigh].Inputs["enable"] == "0" &&
                        scenario.Vectors[holdLow].Inputs["start"] == "0" &&
                        scenario.Vectors[holdHigh].Inputs["start"] == "0" &&
                        scenario.Vectors[holdLow].Inputs["response_valid"] == (valid ? "1" : "0") &&
                        scenario.Vectors[holdHigh].Inputs["response_valid"] == (valid ? "1" : "0") &&
                        scenario.Vectors[holdLow].Inputs["read_data"] == (valid ? response : (byte)0).ToString("x2") &&
                        scenario.Vectors[holdHigh].Inputs["read_data"] == (valid ? response : (byte)0).ToString("x2") &&
                        states[holdLow].SequenceEqual(prior) && states[holdHigh].SequenceEqual(prior),
                        "Boundary hold changed pending CPU or bus state.");
                    row += 2;
                }
                if (overlap && c == pcCapture)
                    Require(store && !storeAccepted, "Overlapped PC capture lacks the pending store.");
                if (overlap && c == retire)
                    Require(storeAccepted && prior["next_pc"] == frame.NextPc,
                        "Overlapped retirement lacks an accepted store and captured PC.");
                int next = row + 2;
                Require(next < states.Length && scenario.Vectors[next].Inputs["clk"] == "1" &&
                    scenario.Vectors[next].Inputs["enable"] == "1" && scenario.Vectors[next].Inputs["reset"] == "0",
                    "Missing enabled rising edge.");
                var inputs = scenario.Vectors[next].Inputs;
                Require(inputs["response_valid"] == (valid ? "1" : "0") &&
                    inputs["read_data"] == (valid ? response : (byte)0).ToString("x2"), "Response timing differs.");
                if (c == discardedOperandCompletion)
                    Require(states[next]["request"] == 0 && states[next]["write"] == 0 &&
                        states[next]["address"] == prior["address"] && states[next]["retired"] == 0,
                        "Discarded operand address changed NOP bus state or retired early.");
                if (overlap && c == pcCapture)
                    Require(states[next]["pc"] == frame.ProgramCounter && states[next]["ordinal"] == (ulong)i &&
                        states[next]["retired"] == 0 && states[next]["next_pc"] == frame.NextPc,
                        "Overlapped PC capture committed architectural state early.");
                if (cma && c == pcCapture)
                    Require(states[next]["pc"] == frame.ProgramCounter && states[next]["ordinal"] == (ulong)i &&
                        states[next]["retired"] == 0 && states[next]["next_pc"] == frame.NextPc &&
                        states[next]["accumulator"] == frame.Accumulator &&
                        states[next]["next_accumulator"] == frame.NextAccumulator,
                        "CMA result capture changed architectural state or missed the temporary value.");
                if (store)
                {
                    image[write!.Address] = write.Value;
                    storeAccepted = true;
                }
                row = next;
            }
            var retired = states[row];
            string resultSha = ExternalSimulationDigests.Sha256(image);
            Require(retired["retired"] == 1 && retired["ordinal"] == (ulong)i + 1 &&
                retired["pc"] == frame.NextPc && retired["cycles"] == (ulong)frame.Cycles &&
                retired["opcode"] == (sta ? 0x32UL : cma ? 0x2FUL : 0UL) && retired["fault"] == 0 &&
                reads.Count == frame.Reads.Length && write == frame.Write && responses.Count == 0 &&
                initialSha == frame.InitialImageSha256 && resultSha == frame.ResultImageSha256, "Retirement differs.");
            if (plan.CmaComplement is not null)
                Require(retired["accumulator"] == (frame.NextAccumulator ?? frame.Accumulator),
                    "Architectural accumulator differs after retirement.");
            frames.Add(frame with { ProgramCounter = checked((ushort)frame.ProgramCounter), NextPc = checked((ushort)retired["pc"]),
                Cycles = checked((int)retired["cycles"]), Reads = reads.ToImmutable(), Write = write,
                NextAccumulator = cma ? checked((byte)retired["accumulator"]) : null,
                InitialImageSha256 = initialSha, ResultImageSha256 = resultSha });
            for (int gap = 0; gap < dispatch.Gaps[i]; gap++)
            {
                row += 2;
                Require(row < states.Length && states[row]["ordinal"] == (ulong)i + 1 &&
                    states[row]["pc"] == frame.NextPc && states[row]["retired"] == 0 &&
                    states[row]["fault"] == 0 &&
                    (plan.CmaComplement is null ||
                        states[row]["accumulator"] == retired["accumulator"] &&
                        states[row]["next_accumulator"] == retired["next_accumulator"]),
                    "Dispatch gap changed architectural or temporary accumulator state.");
            }
        }
        Require(row + 2 == states.Length - 1 && states[^1]["retired"] == 0 &&
            states[^1]["request"] == 0 && states[^1]["fault"] == 0, "Unexpected trailing edge.");
        Require(CpuWindowPlan.ExpectationDigest(plan.AttemptId, frames.ToImmutable()) ==
            CpuWindowPlan.ExpectationDigest(plan.AttemptId, plan.Frames), "Retirement digest differs.");
        return frames.ToImmutable();
    }

    private static void ValidateMissingHighResponse(CpuWindowPlan plan, ReadOnlyMemory<byte> initial,
        ExternalSimulationScenario scenario, Dictionary<string, ulong>[] states, CancellationToken token)
    {
        Require(plan.Frames.Length >= 2 && plan.Frames[0].Write is not null &&
            !plan.Frames[0].Reads.IsDefault && plan.Frames[0].Reads.Length == 3 &&
            initial.Length == 65_536 && scenario.Vectors.Count >= 10,
            "Missing-high-response diagnostic requires a bounded STA window and retry suffix.");
        CpuWindowFrame frame = plan.Frames[0];
        var schedule = plan.Schedules[0] ?? throw new VerificationRefusal("HWV1044", "Missing STA calendar.");
        int highIssue = schedule.Certificate.Assignments.Single(a => a.OperationId == "sta.read-high").StartCycle;
        int latency = schedule.Problem.MemoryPorts.Single().ReadLatencyCycles;
        int responseCycle = checked(highIssue + latency);
        int suffix = states.Length - 6;
        Require(suffix == checked(5 + 2 * responseCycle) && scenario.Vectors.Count == states.Length,
            "Missing-high-response trace has an invalid suffix length.");

        bool Input(int row, string name, string expected) => scenario.Vectors[row].Inputs.TryGetValue(name, out string? value) && value == expected;
        bool Stable(Dictionary<string, ulong> expected, Dictionary<string, ulong> actual) =>
            expected.Count == actual.Count && expected.All(pair => actual.TryGetValue(pair.Key, out ulong value) && value == pair.Value);
        byte highByte = frame.Reads[2].Value;
        bool pendingHighRead = false;
        for (int row = 4; row < suffix; row++)
        {
            token.ThrowIfCancellationRequested();
            var state = states[row];
            Require(state["write"] == 0 && state["retired"] == 0,
                "Diagnostic prefix accepted a write or retirement before the missing response.");
            if (state["phase"] == (ulong)highIssue + 1 && state["request"] == 1 && state["write"] == 0 &&
                state["address"] == frame.Reads[2].Address && state["pc"] == frame.ProgramCounter &&
                state["ordinal"] == 0 && state["fault"] == 0)
                pendingHighRead = true;
        }
        var before = states[suffix];
        Require(pendingHighRead && before["phase"] == (ulong)(highIssue + latency + 1) &&
            before["pc"] == frame.ProgramCounter && before["ordinal"] == 0 && before["fault"] == 0 &&
            before["request"] == (latency == 0 ? 1UL : 0UL) && before["write"] == 0 && before["retired"] == 0 &&
            (latency != 0 || before["address"] == frame.Reads[2].Address),
            "The trace did not reach the pending high-byte response boundary.");

        for (int row = suffix; row < suffix + 2; row++)
        {
            Require(Input(row, "reset", "0") && Input(row, "enable", "0") && Input(row, "start", "0") &&
                Input(row, "response_valid", "0") && Input(row, "read_data", highByte.ToString("x2")) &&
                Stable(before, states[row]), "Disabled missing-response hold changed state or bus inputs.");
        }
        Require(Input(suffix, "clk", "0") && Input(suffix + 1, "clk", "1") &&
            Input(suffix + 2, "clk", "0") && Input(suffix + 3, "clk", "1") &&
            Input(suffix + 2, "reset", "0") && Input(suffix + 3, "reset", "0") &&
            Input(suffix + 2, "enable", "1") && Input(suffix + 3, "enable", "1") &&
            Input(suffix + 2, "start", "0") && Input(suffix + 3, "start", "0") &&
            Input(suffix + 2, "response_valid", "0") && Input(suffix + 3, "response_valid", "0") &&
            Input(suffix + 2, "read_data", highByte.ToString("x2")) &&
            Input(suffix + 3, "read_data", highByte.ToString("x2")),
            "Missing-response fault edge has the wrong enabled retry inputs.");
        var fault = states[suffix + 3];
        var expectedFault = new Dictionary<string, ulong>(before, StringComparer.Ordinal)
        {
            ["phase"] = 0, ["request"] = 0, ["write"] = 0, ["retired"] = 0, ["fault"] = 1
        };
        Require(Stable(expectedFault, fault), "Missing high response did not fault without accepting a write or retirement.");
        Require(Input(suffix + 4, "clk", "0") && Input(suffix + 5, "clk", "1") &&
            Input(suffix + 4, "reset", "0") && Input(suffix + 5, "reset", "0") &&
            Input(suffix + 4, "enable", "1") && Input(suffix + 5, "enable", "1") &&
            Input(suffix + 4, "start", "1") && Input(suffix + 5, "start", "1") &&
            Input(suffix + 4, "response_valid", "1") && Input(suffix + 5, "response_valid", "1") &&
            Input(suffix + 4, "read_data", highByte.ToString("x2")) &&
            Input(suffix + 5, "read_data", highByte.ToString("x2")) &&
            Stable(fault, states[suffix + 4]) && Stable(fault, states[suffix + 5]),
            "Fault was not sticky across the enabled retry.");
    }

    private static bool IsCanonicalLinuxPath(string? path)
    {
        if (path is not { Length: > 0 and <= 4096 } || path[0] != '/' ||
            path.Contains('\\') || path.Any(character => char.IsControl(character)) ||
            path.Length > 1 && path[^1] == '/')
            return false;
        if (path == "/") return true;
        string[] segments = path[1..].Split('/');
        return segments.All(segment => segment.Length > 0 && segment is not ("." or ".."));
    }

    private static bool SameScenario(ExternalSimulationScenario supplied, ExternalSimulationScenario expected,
        CancellationToken token)
    {
        if (supplied.Ports is null || supplied.Vectors is null ||
            supplied.Ports.Count != expected.Ports.Count || supplied.Vectors.Count != expected.Vectors.Count ||
            !supplied.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)
                .SequenceEqual(expected.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))) return false;
        static bool SameMap(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string> b) =>
            a is not null && a.Count == b.Count && b.All(pair => a.TryGetValue(pair.Key, out var value) && value == pair.Value);
        for (int i = 0; i < expected.Vectors.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var a = supplied.Vectors[i];
            var b = expected.Vectors[i];
            if (a is null || !SameMap(a.Inputs, b.Inputs) || !SameMap(a.ExpectedOutputs, b.ExpectedOutputs)) return false;
        }
        return true;
    }

    private static string Harness(string top, ExternalSimulationScenario scenario)
    {
        var ports = scenario.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        string output = "{" + string.Join(",", ports.Where(p => p.Direction == ExternalSimulationDirection.Output).Select(p => p.Name)) + "}";
        var sb = new System.Text.StringBuilder("`timescale 1ns/1ps\nmodule cw_ext03_tb;\n");
        foreach (var p in ports)
            sb.Append(p.Direction == ExternalSimulationDirection.Input ? "reg " : "wire ")
                .Append('[').Append(p.Width - 1).Append(":0] ").Append(p.Name).Append(";\n");
        sb.Append(top).Append(" dut (").Append(string.Join(", ", ports.Select(p => "." + p.Name + "(" + p.Name + ")")))
            .Append(");\ninitial begin\n");
        for (int i = 0; i < scenario.Vectors.Count; i++)
        {
            foreach (var p in ports.Where(p => p.Direction == ExternalSimulationDirection.Input).OrderBy(p => p.Name == "clk" ? 1 : 0))
                sb.Append(' ').Append(p.Name).Append(" = ").Append(p.Width).Append("'h")
                    .Append(scenario.Vectors[i].Inputs[p.Name]).Append(";\n");
            sb.Append(" #1; $display(\"CWEXT03|").Append(i).Append("|%h\", ").Append(output).Append(");\n");
        }
        return sb.Append(" $finish_and_return(0);\nend\nendmodule\n").ToString();
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new VerificationRefusal("HWV1044", reason);
    }
}
