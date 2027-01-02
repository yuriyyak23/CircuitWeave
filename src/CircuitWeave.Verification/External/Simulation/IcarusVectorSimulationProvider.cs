// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Verification.External.Simulation;

/// <summary>
/// One-file flat bitvector Icarus fallback, through an explicitly injected trusted ToolBridge
/// transport. No PATH resolution, process spawn, Python runner, or evidence signing here.
/// </summary>
public sealed class IcarusVectorSimulationProvider : IExternalSimulationProvider
{
    private static readonly Regex Identifier =
        new(@"\A[A-Za-z_][A-Za-z_0-9]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex OutputLine =
        new(@"\ACWEXT03\|([0-9]+)\|([0-9a-fA-FxXzZ]+)\z", RegexOptions.CultureInvariant);
    private readonly IExternalSimulationTransport _transport;
    private readonly TimeSpan _timeout;

    /// <summary>Time budget pinned by the audited clocked execution profile.</summary>
    public static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(20);
    /// <summary>Per-stream character limit for large VVP observations.</summary>
    public const int RuntimeOutputLimit = 2_097_152;
    /// <summary>Default per-stream character limit.</summary>
    public const int StandardOutputLimit = 262_144;

    /// <summary>Recompute the exact inert artifacts produced for a validated clocked pair.</summary>
    public static (string HarnessSha256, string DriverSha256) ClockedPairArtifactDigests(
        string moduleName, ExternalSimulationScenario scenario) => ClockedPairArtifactDigests(moduleName, scenario, false);

    public static (string HarnessSha256, string DriverSha256) ClockedPairArtifactDigests(
        string moduleName, ExternalSimulationScenario scenario, bool vcd)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        if (scenario.ClockedPair is null)
            throw new InvalidDataException("CWEXT03-PLAN: Missing clocked pair contract.");
        try
        {
            ValidateScenario(scenario, moduleName, vcd ? ["vcd"] : []);
        }
        catch (SimulationRefusal refusal)
        {
            throw new InvalidDataException(refusal.Code + ": " + refusal.Message, refusal);
        }
        string harness = BuildHarness(moduleName, scenario, vcd);
        if (Encoding.UTF8.GetByteCount(harness) > 16_777_216)
            throw new InvalidDataException("CWEXT03-HARNESS-SIZE: Harness exceeds profile budget.");
        return (ExternalSimulationDigests.Text(harness), ExternalSimulationDigests.Text(CocotbScenarioDriver.Source));
    }
    public IcarusVectorSimulationProvider(IExternalSimulationTransport transport,
        TimeSpan? commandTimeout = null)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _timeout = commandTimeout ?? DefaultCommandTimeout;
    }

    /// <summary>Validate a staged request before starting either side of a paired run.</summary>
    public void ValidatePreparedRequest(ExternalSimulationRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Validate(request, _timeout);
            var scenario = request.Scenario!;
            bool large = IsCpu(scenario) || scenario.ClockedPair is not null;
            RequirePlanBudget(ExternalSimulationDigests.Plan(scenario), large);
            RequireHarnessBudget(BuildHarness(request.TopModule, scenario, request.RequestedWaveformFormats.Count != 0), large);
            token.ThrowIfCancellationRequested();
            _ = HashPinnedFile(request.SourcePath, request.SourceSha256, large);
            _ = HashPinnedFile(request.RtlPath, request.RtlSetDigest, large);
            token.ThrowIfCancellationRequested();
        }
        catch (SimulationRefusal refusal)
        {
            throw new InvalidDataException(refusal.Code + ": " + refusal.Message, refusal);
        }
    }

    private static int PlanByteLimit(bool large) => large ? 33_554_432 : 4_194_304;

    private static void RequirePlanBudget(string canonicalPlan, bool large)
    {
        if (Encoding.UTF8.GetByteCount(canonicalPlan) > PlanByteLimit(large))
            throw new SimulationRefusal("CWEXT03-PLAN-SIZE", "Canonical reference vector fixture exceeds the profile budget.");
    }

    private static void RequireHarnessBudget(string harness, bool large)
    {
        if (Encoding.UTF8.GetByteCount(harness) > (large ? 16_777_216 : 4_194_304))
            throw new SimulationRefusal("CWEXT03-HARNESS-SIZE", "Harness exceeds profile budget.");
    }

    public async Task<ExternalSimulationObservation> SimulateAsync(
        ExternalSimulationRequest request, CancellationToken cancellationToken)
    {
        List<ExternalSimulationStepObservation> steps = new List<ExternalSimulationStepObservation>();
        List<ExternalSimulationSample> samples = new List<ExternalSimulationSample>();
        string sourceHash = "", rtlHash = "", planHash = "", clockHash = "";
        string tbHash = "", driverHash = "", bytecodeHash = "";
        string? runDirectory = null;
        string? waveformHash = null, reportHash = null;
        int? lastExit = null;
        bool truncated = false;

        ExternalSimulationObservation Finish(ExternalSimulationStatus status, string diagnostic,
            string? reason = null)
        {
            string transcript = JsonSerializer.Serialize(steps.Select(s => new {
                s.Stage, s.ToolId, s.BinarySha256, s.ExactVersion,
                s.VersionTranscriptSha256, s.ArgumentsSha256, s.WorkingDirectory,
                s.StdoutSha256, s.StderrSha256, s.ExitCode, s.Truncated, s.InvocationSha256
            }));
            return new ExternalSimulationObservation(lastExit, truncated, waveformHash,
                reportHash, null, steps.Count == 0 ? null : ExternalSimulationDigests.Text(transcript))
            {
                Status = status, DiagnosticCode = diagnostic, FailureReason = reason,
                SourceSha256 = sourceHash, RtlSha256 = rtlHash, VectorSha256 = planHash,
                ClockSha256 = clockHash, HarnessSha256 = tbHash,
                CocotbDriverSha256 = driverHash, ArtifactDirectory = runDirectory,
                BytecodeSha256 =
                    bytecodeHash.Length == 0 ? null : bytecodeHash,
                Steps = Array.AsReadOnly(steps.ToArray()),
                Samples = Array.AsReadOnly(samples.ToArray())
            };
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Validate(request, _timeout);
            // Deep-snapshot caller-owned collections before the first await; revalidate
            // the frozen exact plan to prevent racing changes to expected vectors.
            request = Freeze(request);
            Validate(request, _timeout);
            ExternalSimulationScenario scenario = request.Scenario!;
            bool cpu = IsCpu(scenario);
            bool large = cpu || scenario.ClockedPair is not null;
            string canonicalPlan = ExternalSimulationDigests.Plan(scenario);
            planHash = ExternalSimulationDigests.Text(canonicalPlan);
            RequirePlanBudget(canonicalPlan, large);
            clockHash = ExternalSimulationDigests.ClockSha256(scenario);

            // Bounded, strict hash check before writing any tool input.
            sourceHash = HashPinnedFile(request.SourcePath, request.SourceSha256, large);
            rtlHash = HashPinnedFile(request.RtlPath, request.RtlSetDigest, large);

            // The workspace is supplied only after explicit user/host approval.
            runDirectory = Path.Combine(request.WorkingDirectory,
                "cw-ext03-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(runDirectory);
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(runDirectory, UnixFileMode.UserRead |
                    UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string rtlCopy = Path.Combine(runDirectory, "candidate.sv");
            File.Copy(request.RtlPath, rtlCopy, overwrite: false);
            if (HashPinnedFile(rtlCopy, rtlHash, large) != rtlHash)
                throw new SimulationRefusal("CWEXT03-STALE", "RTL copy changed.");
            string tb = Path.Combine(runDirectory, "cw_ext03_tb.sv");
            string harness = BuildHarness(request.TopModule, scenario,
                request.RequestedWaveformFormats.Count != 0);
            RequireHarnessBudget(harness, large);
            File.WriteAllText(tb, harness, new UTF8Encoding(false));
            tbHash = ExternalSimulationDigests.Text(harness);

            // Inert cocotb v2 driver and exact vector fixture are generated for a separately
            // qualified cocotb run. This adapter never executes nested Python or make.
            string driver = Path.Combine(runDirectory, "cw_ext03_driver.py");
            string driverText = cpu ? CocotbScenarioDriver.ForCpuWindow(scenario) : CocotbScenarioDriver.Source;
            File.WriteAllText(driver, driverText, new UTF8Encoding(false));
            driverHash = ExternalSimulationDigests.Text(driverText);
            string planFile = Path.Combine(runDirectory, "cw_ext03_plan.json");
            File.WriteAllText(planFile, canonicalPlan, new UTF8Encoding(false));
            if (HashGeneratedFile(planFile, PlanByteLimit(large)) != planHash)
                throw new SimulationRefusal("CWEXT03-STALE",
                    "Reference vector fixture changed while writing.");

            async Task<ExternalSimulationToolResult> Run(
                string stage, ExternalSimulationToolPin pin, params string[] arguments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Freeze argv before invoking externally supplied transport. The reported
                // digest and transcript must describe the exact submitted command.
                ReadOnlyCollection<string> immutableArgs = Array.AsReadOnly(arguments.ToArray());
                ExternalSimulationToolCommand command = new ExternalSimulationToolCommand(pin.ToolId, immutableArgs,
                    runDirectory, _timeout) { MaxCapturedCharacters = large && stage == "vvp-execute" ? RuntimeOutputLimit : StandardOutputLimit };
                string argsSha = ExternalSimulationDigests.Text(
                    JsonSerializer.Serialize(immutableArgs));
                ExternalSimulationToolResult? result = await _transport.ExecuteAsync(command, cancellationToken)
                    .ConfigureAwait(false);
                if (result is null)
                    throw new SimulationRefusal("CWEXT03-TRANSPORT", "Null tool transport result.");
                lastExit = result.ExitCode;
                truncated |= result.Truncated;
                if (result.StandardOutput is null || result.StandardError is null ||
                    result.StandardOutput.Length > command.MaxCapturedCharacters || result.StandardError.Length > command.MaxCapturedCharacters)
                {
                    truncated = true;
                    throw new SimulationRefusal("CWEXT03-OUTPUT", "Output missing or unbounded.");
                }
                steps.Add(new ExternalSimulationStepObservation(stage, pin.ToolId,
                    result.ExecutableSha256, pin.ExactVersion, pin.VersionTranscriptSha256,
                    argsSha, immutableArgs, runDirectory,
                    ExternalSimulationDigests.Text(result.StandardOutput),
                    ExternalSimulationDigests.Text(result.StandardError),
                    result.StandardOutput, result.StandardError, result.ExitCode,
                    result.Truncated, result.InvocationSha256));
                if (result.Truncated)
                    throw new SimulationRefusal("CWEXT03-TRUNCATED", stage + " output truncated.");
                if (!string.Equals(pin.ToolId, result.ToolId, StringComparison.Ordinal) ||
                    !string.Equals(pin.BinarySha256, result.ExecutableSha256,
                        StringComparison.Ordinal) ||
                    !ExternalSimulationDigests.IsSha256(result.InvocationSha256))
                    throw new SimulationRefusal("CWEXT03-TOOL-PIN",
                        stage + " tool identity, digest or invocation audit mismatch.");
                if (result.ExitCode != 0)
                    throw new SimulationRefusal("CWEXT03-TOOL-EXIT",
                        stage + " returned nonzero exit " + result.ExitCode);
                // These two qualified invocations have exactly specified output
                // protocols. Compiler warnings or runtime stderr are not proof.
                if (stage == "iverilog-compile" &&
                    (result.StandardOutput.Length != 0 || result.StandardError.Length != 0))
                    throw new SimulationRefusal("CWEXT03-COMPILE-DIAGNOSTIC",
                        "Unexpected compiler output/warnings; result is unqualified.");
                if (stage == "vvp-execute" && result.StandardError.Length != 0)
                    throw new SimulationRefusal("CWEXT03-RUNTIME-DIAGNOSTIC",
                        "Runtime stderr is nonempty; result is unqualified.");
                return result;
            }

            ExternalSimulationToolResult verI = await Run("iverilog-version", request.Iverilog!, "-V");
            if (TranscriptHash(verI) != request.Iverilog!.VersionTranscriptSha256 ||
                !(verI.StandardOutput + "\n" + verI.StandardError)
                    .Contains(request.Iverilog.ExactVersion, StringComparison.Ordinal))
                throw new SimulationRefusal("CWEXT03-VERSION", "Icarus compiler version transcript mismatch.");
            ExternalSimulationToolResult verV = await Run("vvp-version", request.Vvp!, "-V");
            if (TranscriptHash(verV) != request.Vvp!.VersionTranscriptSha256 ||
                !(verV.StandardOutput + "\n" + verV.StandardError)
                    .Contains(request.Vvp.ExactVersion, StringComparison.Ordinal))
                throw new SimulationRefusal("CWEXT03-VERSION", "VVP runtime version transcript mismatch.");

            string output = Path.Combine(runDirectory, "simulation.vvp");
            await Run("iverilog-compile", request.Iverilog!, "-g2012", "-s",
                "cw_ext03_tb", "-o", output, rtlCopy, tb);
            bytecodeHash = HashGeneratedFile(output, large ? 67_108_864 : 4_194_304);
            // Reject any stale/tampered source or harness after compiler execution.
            RequireUnchanged(request, sourceHash, rtlHash, rtlCopy, tb, tbHash,
                driver, driverHash, planFile, planHash, large);

            ExternalSimulationToolResult execution = await Run("vvp-execute", request.Vvp!, "-n", output);
            reportHash = ExternalSimulationDigests.Text(execution.StandardOutput);
            if (HashGeneratedFile(output, large ? 67_108_864 : 4_194_304) != bytecodeHash)
                throw new SimulationRefusal("CWEXT03-STALE", "Runtime bytecode changed.");
            RequireUnchanged(request, sourceHash, rtlHash, rtlCopy, tb, tbHash,
                driver, driverHash, planFile, planHash, large);

            if (request.RequestedWaveformFormats.Count != 0)
            {
                string waveform = Path.Combine(runDirectory, "trace.vcd");
                waveformHash = HashGeneratedFile(waveform, 4_194_304);
                ValidateWaveform(waveform, scenario);
            }
            IReadOnlyList<ExternalSimulationSample> vectorResults = ParseTrace(execution.StandardOutput, scenario,
                request.RequestedWaveformFormats.Count != 0);
            samples.AddRange(vectorResults);
            cancellationToken.ThrowIfCancellationRequested();
            bool mismatch = samples.Any(s => !string.Equals(
                s.ActualHex, s.ExpectedHex, StringComparison.Ordinal));
            return mismatch
                ? Finish(ExternalSimulationStatus.Mismatched, "CWEXT03-MISMATCH",
                    "One or more observed RTL samples differ from independent expected vectors.")
                : Finish(ExternalSimulationStatus.Matched, "CWEXT03-VECTORS-MATCHED");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Finish(ExternalSimulationStatus.Blocked, "CWEXT03-CANCELLED",
                "Caller cancelled tool execution.");
        }
        catch (TimeoutException)
        {
            return Finish(ExternalSimulationStatus.Blocked, "CWEXT03-TIMEOUT",
                "External tool deadline expired.");
        }
        catch (SimulationRefusal error)
        {
            return Finish(ExternalSimulationStatus.Blocked, error.Code, error.Message);
        }
        catch (OperationCanceledException)
        {
            // Transport-side cancellation or a deadline distinct from caller cancellation
            // must never escape as an ambiguous task cancellation or a successful run.
            return Finish(ExternalSimulationStatus.Blocked, "CWEXT03-TRANSPORT-CANCEL",
                "Simulator transport cancelled without caller cancellation.");
        }
        catch (Exception error)
        {
            // Malformed caller-owned graphs and unexpected transport exceptions are
            // unqualified failures too. Never expose raw workspace paths in the report.
            return Finish(ExternalSimulationStatus.Blocked, "CWEXT03-UNEXPECTED",
                "Unqualified simulation failure: " + error.GetType().Name);
        }
    }

    private static ExternalSimulationRequest Freeze(ExternalSimulationRequest request)
    {
        ExternalSimulationScenario scenario = request.Scenario!;
        return request with
        {
            RequestedWaveformFormats = request.RequestedWaveformFormats.ToArray(),
            Scenario = new ExternalSimulationScenario(
                scenario.Ports.Select(p => p with { }).ToArray(),
                scenario.Vectors.Select(v => new ExternalSimulationVector(
                    new Dictionary<string, string>(v.Inputs, StringComparer.Ordinal),
                    new Dictionary<string, string>(v.ExpectedOutputs, StringComparer.Ordinal)))
                    .ToArray(),
                scenario.Clocked, scenario.ClockContractText)
            { ClockedPair = scenario.ClockedPair is { } pair ? pair with { } : null }
        };
    }

    private static void Validate(ExternalSimulationRequest r, TimeSpan timeout)
    {
        if (r is null)
            throw new SimulationRefusal("CWEXT03-REQUEST", "Null simulation request.");
        if (!OperatingSystem.IsLinux() || timeout <= TimeSpan.Zero ||
            timeout > TimeSpan.FromMinutes(5))
            throw new SimulationRefusal("CWEXT03-HOST", "Approved Linux and finite timeout required.");
        if (r is null || r.Scenario is null || r.RequestedWaveformFormats is null)
            throw new SimulationRefusal("CWEXT03-REQUEST", "Incomplete simulation request.");
        CheckPath(r.SourcePath, file: true);
        CheckPath(r.RtlPath, file: true);
        CheckPath(r.WorkingDirectory, file: false);
        if (r.SourcePath == r.RtlPath)
            throw new SimulationRefusal("CWEXT03-REQUEST", "Oracle source and RTL must differ.");
        if (!ExternalSimulationDigests.IsSha256(r.SourceSha256) ||
            !ExternalSimulationDigests.IsSha256(r.RtlSetDigest) ||
            !ExternalSimulationDigests.IsSha256(r.TestPlanDigest) ||
            !ExternalSimulationDigests.IsSha256(r.TimingContractDigest))
            throw new SimulationRefusal("CWEXT03-REQUEST", "Missing digest.");
        foreach ((ExternalSimulationToolPin? pin, string? id) in new[] {(r.Iverilog, "iverilog"), (r.Vvp, "vvp")})
        {
            if (pin is null || pin.ToolId != id ||
                !ExternalSimulationDigests.IsSha256(pin.BinarySha256) ||
                !ExternalSimulationDigests.IsSha256(pin.VersionTranscriptSha256) ||
                string.IsNullOrWhiteSpace(pin.ExactVersion) ||
                pin.ExactVersion.Length is < 4 or > 128 ||
                pin.ExactVersion.Contains('\n') || pin.ExactVersion.Contains('\r') ||
                pin.ExactVersion.Contains('\0'))
                throw new SimulationRefusal("CWEXT03-TOOL-PIN", "Explicit binary and version pins required.");
        }
        ValidateScenario(r.Scenario, r.TopModule, r.RequestedWaveformFormats);
        if (r.TestPlanDigest != ExternalSimulationDigests.PlanSha256(r.Scenario) ||
            r.TimingContractDigest != ExternalSimulationDigests.ClockSha256(r.Scenario))
            throw new SimulationRefusal("CWEXT03-PLAN", "Plan or clock contract hash mismatch.");
    }

    private static void ValidateScenario(ExternalSimulationScenario scenario, string topModule,
        IReadOnlyList<string> waveforms)
    {
        bool cpu = IsCpu(scenario);
        ExternalClockedPairContract? pair = scenario.ClockedPair;
        bool paired = pair is not null;
        if (scenario.Vectors is null || scenario.Ports is null ||
            (paired ? scenario.Vectors.Count is < 9 or > 8191 || scenario.Vectors.Count % 2 == 0 :
                cpu ? scenario.Vectors.Count is < 2 or > 32768 : scenario.Vectors.Count is < 1 or > 4096) ||
            (cpu ? scenario.Ports.Count != ExternalSimulationDigests.CpuWindowPorts.Count &&
                   scenario.Ports.Count != ExternalSimulationDigests.CpuWindowMixedPorts.Count
                 : paired ? scenario.Ports.Count is < 4 or > 64 : scenario.Ports.Count is < 2 or > 16) ||
            topModule is null || topModule.Length > 128 ||
            !Identifier.IsMatch(topModule))
            throw new SimulationRefusal("CWEXT03-REQUEST", "Unsupported scenario.");
        if (((cpu || paired) && !scenario.Clocked) ||
            ((cpu || pair?.PreEdgeHandshake == true) && waveforms.Count != 0) ||
            waveforms.Count > 1 ||
            (waveforms.Count == 1 &&
             waveforms[0] != "vcd"))
            throw new SimulationRefusal("CWEXT03-WAVEFORM", "Only no waveform or vcd is supported.");
        if (paired && (cpu || string.IsNullOrEmpty(pair!.ClockPort) || pair.ClockPort.Length > 64 || !Identifier.IsMatch(pair.ClockPort) ||
                string.IsNullOrEmpty(pair.ResetPort) || pair.ResetPort.Length > 64 ||
                pair.ResetPort == pair.ClockPort || !Identifier.IsMatch(pair.ResetPort) ||
                pair.PreEdgeHandshake && topModule == "cw_ext03_tb" ||
                scenario.ClockContractText != ExternalSimulationDigests.ClockedPairContractText(pair)))
            throw new SimulationRefusal("CWEXT03-PLAN", "Unsupported paired clock contract.");
        if (!cpu && !paired && scenario.ClockContractText != (scenario.Clocked
                ? "posedge-clk;active-high-synchronous-reset;sample=1ns"
                : "none;sample=1ns"))
            throw new SimulationRefusal("CWEXT03-PLAN", "Plan or clock contract hash mismatch.");
        IReadOnlyList<ExternalSimulationPort> ports = scenario.Ports;
        bool MatchesCpuPorts(IReadOnlyList<ExternalSimulationPort> expected) =>
            ports.OrderBy(p => p.Name, StringComparer.Ordinal)
                .SequenceEqual(expected.OrderBy(p => p.Name, StringComparer.Ordinal));
        if (ports.Any(p => p is null || p.Name is null ||
                p.Name.Length > 64 || !Identifier.IsMatch(p.Name) ||
                p.Width is < 1 or > 64 || !Enum.IsDefined(p.Direction)) ||
            ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ports.Count ||
            (cpu ? !MatchesCpuPorts(ExternalSimulationDigests.CpuWindowPorts) &&
                !MatchesCpuPorts(ExternalSimulationDigests.CpuWindowMixedPorts) :
                paired ? ports.Count(p => p.Direction == ExternalSimulationDirection.Output) is < 1 or > 17 ||
                    ports.Where(p => p.Direction == ExternalSimulationDirection.Output).Sum(p => p.Width) > 256 :
                ports.Count(p => p.Direction == ExternalSimulationDirection.Output) != 1) ||
            ports.All(p => p.Direction != ExternalSimulationDirection.Input) ||
                ports.Any(p => p.Name == "cw_ext03_tb" || scenario.ClockedPair?.PreEdgeHandshake == true && p.Name == "dut"))
            throw new SimulationRefusal("CWEXT03-PORTS",
                "Expected unique flat 1..64-bit ports matching the selected simulation profile.");
        Dictionary<string, int> inputs = ports.Where(p => p.Direction == ExternalSimulationDirection.Input)
            .ToDictionary(p => p.Name, p => p.Width, StringComparer.Ordinal);
        Dictionary<string, int> outputs = ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
            .ToDictionary(p => p.Name, p => p.Width, StringComparer.Ordinal);
        if (scenario.Clocked &&
            (!inputs.TryGetValue(pair?.ClockPort ?? "clk", out int clk) || clk != 1 ||
             !inputs.TryGetValue(pair?.ResetPort ?? (cpu ? "reset" : "rst"), out int rst) || rst != 1 ||
             scenario.Vectors.Count < 3))
            throw new SimulationRefusal("CWEXT03-CLOCK", "Clock/reset trace is incomplete.");
        foreach (ExternalSimulationVector? v in scenario.Vectors)
        {
            if (v is null || v.Inputs is null || v.ExpectedOutputs is null ||
                !v.Inputs.Keys.ToHashSet(StringComparer.Ordinal)
                    .SetEquals(inputs.Keys) ||
                !v.ExpectedOutputs.Keys.ToHashSet(StringComparer.Ordinal)
                    .SetEquals(outputs.Keys) ||
                v.Inputs.Any(x => !ValidHex(x.Value, inputs[x.Key])) ||
                v.ExpectedOutputs.Any(x => !ValidHex(x.Value, outputs[x.Key])))
                throw new SimulationRefusal("CWEXT03-VECTOR", "Invalid vector port coverage or hex encoding.");
        }
        if (scenario.Clocked)
        {
            string resetName = pair?.ResetPort ?? (cpu ? "reset" : "rst");
            if (paired)
            {
                var vectors = scenario.Vectors;
                string clockName = pair!.ClockPort;
                if (vectors[0].Inputs[clockName] != "1" || vectors[0].Inputs[resetName] != "1")
                    throw new SimulationRefusal("CWEXT03-CLOCK", "Paired trace must begin with a reset rising edge.");
                for (int i = 1; i < vectors.Count; i += 2)
                {
                    var low = vectors[i];
                    var high = vectors[i + 1];
                    var previous = vectors[i - 1];
                    if (low.Inputs[clockName] != "0" || high.Inputs[clockName] != "1" ||
                        !pair.PreEdgeHandshake && low.ExpectedOutputs.Any(p => previous.ExpectedOutputs[p.Key] != p.Value) ||
                        low.Inputs.Any(p => p.Key != clockName && high.Inputs[p.Key] != p.Value))
                        throw new SimulationRefusal("CWEXT03-CLOCK",
                            "Paired trace requires stable setup and alternating rising edges; legacy pairs also hold the low sample.");
                }
                return;
            }
            if (cpu && (scenario.Vectors[0].Inputs["clk"] != "1" || scenario.Vectors[0].Inputs[resetName] != "1"))
                throw new SimulationRefusal("CWEXT03-CLOCK", "CPU window must begin with a reset rising edge.");
            string priorClock = "0";
            bool resetEdge = false, normalEdgeAfterReset = false;
            foreach (ExternalSimulationVector vector in scenario.Vectors)
            {
                string currentClock = vector.Inputs["clk"];
                if (priorClock == "0" && currentClock == "1")
                {
                    if (vector.Inputs[resetName] == "1") resetEdge = true;
                    else if (resetEdge) normalEdgeAfterReset = true;
                }
                priorClock = currentClock;
            }
            if (!resetEdge || !normalEdgeAfterReset)
                throw new SimulationRefusal("CWEXT03-CLOCK",
                    "Clocked vectors must exercise a reset rising edge followed by a non-reset rising edge.");
        }
    }

    private static bool ValidAggregateHex(string value, int bits)
    {
        if (value.Length != (bits + 3) / 4 || value.Any(c => !((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))))
            return false;
        BigInteger number = BigInteger.Parse("0" + value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return (number >> bits).IsZero;
    }

    private static bool IsCpu(ExternalSimulationScenario scenario) =>
        string.Equals(scenario.ClockContractText, ExternalSimulationDigests.CpuWindowClockContract, StringComparison.Ordinal);

    private static bool ValidHex(string? value, int bits)
    {
        if (value is null || value.Length != (bits + 3) / 4 ||
            value.Any(ch => !((ch >= '0' && ch <= '9') ||
                              (ch >= 'a' && ch <= 'f')))) return false;
        return ulong.TryParse(value, NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out ulong u) && (bits == 64 || (u >> bits) == 0);
    }

    private static void CheckPath(string path, bool file)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            Path.GetFullPath(path) != path || !OperatingSystem.IsLinux())
            throw new SimulationRefusal("CWEXT03-PATH", "Canonical absolute Linux path required.");
        if (file ? !File.Exists(path) : !Directory.Exists(path))
            throw new SimulationRefusal("CWEXT03-PATH", "Pinned file/workspace does not exist.");
        // Refuse symlinked ancestors as well as the final component. A trusted
        // caller must supply a preapproved, canonical filesystem path.
        for (string? component = path; component is not null;
             component = Path.GetDirectoryName(component))
        {
            if ((File.GetAttributes(component) & FileAttributes.ReparsePoint) != 0)
                throw new SimulationRefusal("CWEXT03-PATH",
                    "Symlink in source/RTL/workspace path refused.");
        }
    }

    private static string HashPinnedFile(string path, string expected, bool large)
    {
        string actual = HashGeneratedFile(path, large ? 8_388_608 : 1_048_576);
        if (actual != expected)
            throw new SimulationRefusal("CWEXT03-STALE", "Pinned file has changed: " + Path.GetFileName(path));
        return actual;
    }

    private static string HashGeneratedFile(string path, int maxBytes)
    {
        FileInfo info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            info.Length is <= 0 || info.Length > maxBytes)
            throw new SimulationRefusal("CWEXT03-ARTIFACT", "Missing, symlink or oversized artifact.");
        return ExternalSimulationDigests.Sha256(File.ReadAllBytes(path));
    }

    private static void RequireUnchanged(ExternalSimulationRequest r, string sourceHash,
        string rtlHash, string rtlCopy, string tb, string tbHash, string driver,
        string driverHash, string planFile, string planHash, bool large)
    {
        HashPinnedFile(r.SourcePath, sourceHash, large);
        HashPinnedFile(r.RtlPath, rtlHash, large);
        HashPinnedFile(rtlCopy, rtlHash, large);
        if (HashGeneratedFile(tb, large ? 16_777_216 : 1_048_576) != tbHash)
            throw new SimulationRefusal("CWEXT03-STALE", "Harness changed.");
        HashPinnedFile(driver, driverHash, false);
        if (HashGeneratedFile(planFile, large ? 33_554_432 : 4_194_304) != planHash)
            throw new SimulationRefusal("CWEXT03-STALE",
                "Canonical independent vector plan changed during simulation.");
    }

    private static string TranscriptHash(ExternalSimulationToolResult result) =>
        ExternalSimulationDigests.Text(result.StandardOutput + "\n" + result.StandardError);

    private static string BuildHarness(string top, ExternalSimulationScenario scenario, bool vcd)
    {
        bool handshake = scenario.ClockedPair?.PreEdgeHandshake == true;
        string Id(string name) => handshake ? "\\" + name + " " : name;
        ExternalSimulationPort[] ports = scenario.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        ExternalSimulationPort[] outputs = ports.Where(p => p.Direction == ExternalSimulationDirection.Output).ToArray();
        string output = outputs.Length == 1 ? Id(outputs[0].Name) : "{" + string.Join(",", outputs.Select(p => Id(p.Name))) + "}";
        StringBuilder sb = new StringBuilder("`timescale 1ns/1ps\nmodule cw_ext03_tb;\n");
        foreach (ExternalSimulationPort? port in ports)
            sb.Append(port.Direction == ExternalSimulationDirection.Input ? "reg " : "wire ")
                .Append('[').Append(port.Width - 1).Append(":0] ").Append(Id(port.Name))
                .Append(";\n");
        sb.Append(Id(top)).Append(" dut (");
        sb.Append(string.Join(", ", ports.Select(p => "." + Id(p.Name) + "(" + Id(p.Name) + ")")));
        sb.Append(");\ninitial begin\n");
        if (vcd) sb.Append(" $dumpfile(\"trace.vcd\"); $dumpvars(0, cw_ext03_tb);\n");
        for (int i = 0; i < scenario.Vectors.Count; i++)
        {
            foreach (ExternalSimulationPort? port in ports.Where(p => p.Direction == ExternalSimulationDirection.Input)
                .OrderBy(p => scenario.Clocked && p.Name == (scenario.ClockedPair?.ClockPort ?? "clk") ? 1 : 0))
                sb.Append(' ').Append(Id(port.Name)).Append(" = ").Append(port.Width)
                    .Append("'h").Append(scenario.Vectors[i].Inputs[port.Name]).Append(";\n");
            sb.Append(" #1; $display(\"CWEXT03|").Append(i)
                .Append("|%h\", ").Append(output).Append(");\n");
        }
        // Icarus 12 emits a `$finish called at ...` informational line to stdout,
        // which is outside the strict sample protocol. The return variant keeps
        // the exit code explicit while leaving stdout reserved for framed samples.
        sb.Append(" $finish_and_return(0);\nend\nendmodule\n");
        return sb.ToString();
    }

    private static IReadOnlyList<ExternalSimulationSample> ParseTrace(
        string stdout, ExternalSimulationScenario scenario, bool requestedVcd)
    {
        var outputs = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        int width = outputs.Sum(p => p.Width);
        // Icarus prints one fixed informational line when $dumpfile is enabled.
        // Reject every other extraneous stdout line, even when values would match.
        string[] lines = stdout.Split('\n');
        if (lines.Length > 0 && lines[^1] == "")
            lines = lines[..^1];
        if (requestedVcd && lines.Length > 0 &&
            lines[0].TrimEnd('\r') == "VCD info: dumpfile trace.vcd opened for output.")
            lines = lines[1..];
        if (lines.Length != scenario.Vectors.Count)
            throw new SimulationRefusal("CWEXT03-TRACE", "Incomplete, extra or malformed trace lines.");
        List<ExternalSimulationSample> samples = new List<ExternalSimulationSample>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            Match match = OutputLine.Match(lines[i].TrimEnd('\r'));
            if (!match.Success || match.Groups[1].Value != i.ToString(CultureInfo.InvariantCulture))
                throw new SimulationRefusal("CWEXT03-TRACE", "Missing/duplicate/out-of-order trace sample.");
            string actual = match.Groups[2].Value.ToLowerInvariant();
            if (!ValidAggregateHex(actual, width))
                throw new SimulationRefusal("CWEXT03-UNKNOWN",
                    "X/Z, overwide or malformed RTL output is not comparable.");
            string expected = ExternalSimulationDigests.PackOutputs(scenario.Ports, scenario.Vectors[i].ExpectedOutputs);
            samples.Add(new ExternalSimulationSample(i, actual, expected));
        }
        return samples;
    }

    /// <summary>
    /// Bounded VCD structural preflight only, NOT a cycle/value equivalence checker.
    /// The independent comparison uses the strictly framed stdout samples.
    /// </summary>
    private static void ValidateWaveform(string path, ExternalSimulationScenario scenario)
    {
        HashGeneratedFile(path, 4_194_304);
        string data = File.ReadAllText(path);
        int end = data.IndexOf("$enddefinitions $end", StringComparison.Ordinal);
        string variables = end < 0 ? "" : data[..end];
        bool hasTimescale = Regex.IsMatch(variables,
            @"\$timescale\s+[0-9]+\s*(?:s|ms|us|ns|ps|fs)\s+\$end",
            RegexOptions.CultureInvariant);
        bool hasScope = variables.Contains("$scope module cw_ext03_tb $end",
            StringComparison.Ordinal);
        if (end < 0 || !hasTimescale || !hasScope || end + "$enddefinitions $end".Length >= data.Length)
            throw new SimulationRefusal("CWEXT03-WAVEFORM",
                "VCD declarations missing output, timescale or completed header.");
        string body = data[(end + "$enddefinitions $end".Length)..];
        MatchCollection timestampLines = Regex.Matches(body, @"(?m)^#([0-9]+)\r?$",
            RegexOptions.CultureInvariant);
        if (timestampLines.Count == 0 || timestampLines[0].Groups[1].Value != "0" ||
            !body.Contains("$dumpvars", StringComparison.Ordinal))
            throw new SimulationRefusal("CWEXT03-WAVEFORM",
                "VCD is missing initial time or signal dump.");
        ulong previous = 0;
        foreach (Match stamp in timestampLines)
        {
            if (!ulong.TryParse(stamp.Groups[1].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out ulong current) || current < previous)
                throw new SimulationRefusal("CWEXT03-WAVEFORM",
                    "VCD timestamps overflow or go backwards.");
            previous = current;
        }
        var topVariables = new Dictionary<string, (int Width, string Symbol)>(StringComparer.Ordinal);
        var scopes = new Stack<string>();
        foreach (string line in variables.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("$scope ", StringComparison.Ordinal))
            {
                string[] scope = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (scope.Length != 4 || scope[^1] != "$end")
                    throw new SimulationRefusal("CWEXT03-WAVEFORM", "Malformed VCD scope.");
                scopes.Push(scope[2]);
            }
            else if (trimmed == "$upscope $end")
            {
                if (!scopes.TryPop(out _))
                    throw new SimulationRefusal("CWEXT03-WAVEFORM", "Unbalanced VCD scope.");
            }
            else if (scopes.Count == 1 && scopes.Peek() == "cw_ext03_tb" &&
                trimmed.StartsWith("$var ", StringComparison.Ordinal))
            {
                string[] declaration = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (declaration.Length is not (6 or 7) || declaration[^1] != "$end" ||
                    !int.TryParse(declaration[2], NumberStyles.None, CultureInfo.InvariantCulture, out int width) ||
                    !topVariables.TryAdd(declaration[4], (width, declaration[3])))
                    throw new SimulationRefusal("CWEXT03-WAVEFORM", "Malformed or duplicate VCD declaration.");
            }
        }
        if (scopes.Count != 0)
            throw new SimulationRefusal("CWEXT03-WAVEFORM", "Unbalanced VCD scope.");
        foreach (var output in scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output))
        {
            if (!topVariables.TryGetValue(output.Name, out var signal) || signal.Width != output.Width)
                throw new SimulationRefusal("CWEXT03-WAVEFORM", "VCD top-level output declaration differs.");
            string symbol = Regex.Escape(signal.Symbol);
            if (!Regex.IsMatch(body,
                @"(?m)^(?:[01xXzZ]" + symbol +
                @"|[bB][01xXzZ]+\s+" + symbol + @")\r?$",
                RegexOptions.CultureInvariant))
                throw new SimulationRefusal("CWEXT03-WAVEFORM", "VCD output has no recorded value.");
        }
    }

    private sealed class SimulationRefusal(string code, string message) : Exception(message)
    {
        public string Code { get; } = code;
    }
}
