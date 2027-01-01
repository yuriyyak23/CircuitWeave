using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.External;

namespace CircuitWeave.Cli;

/// <summary>Replay native and CIRCT observations on the same independent vectors for each RAM allocation.</summary>
internal static class GuardedRamCirctParityCommand
{
    internal sealed record Prepared(GuardedRamRtlInspectCommand.HostProfile Host,
        IReadOnlyDictionary<string, ExternalSimulationRequest> Requests, string ObservationScope = "return-valid",
        string? ProbeTimingSha256 = null, GuardedRamRtlInspectCommand.Prepared? NativeProbe = null);

    internal static Prepared PrepareProbe(IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        bool hasTimingPath = options.TryGetValue("--probe-timing", out string? timingPath);
        bool hasTimingPin = options.TryGetValue("--probe-timing-sha256", out string? timingPin);
        if (hasTimingPath != hasTimingPin)
            throw new InvalidDataException("The probe timing path and SHA-256 must be supplied together.");
        if (hasTimingPath)
            GuardedRamProbeTiming.Require(options["--plan"], options["--plan-sha256"], timingPath!, timingPin!, token);

        var probe = GuardedRamCirctProbeCommand.Prepare(options, token);
        var receipt = GuardedRamCirctProbeExport.Inspect(options, probe, token).Receipt;
        var native = probe.Native;
        var requests = new Dictionary<string, ExternalSimulationRequest>(StringComparer.Ordinal)
        {
            ["shared"] = native.Shared.Request,
            ["separate"] = native.Separate.Request,
            ["shared-circt"] = PrepareSide(native.Shared.Request, probe.Shared, receipt.Shared),
            ["separate-circt"] = PrepareSide(native.Separate.Request, probe.Separate, receipt.Separate)
        };
        if (requests.Values.Select(r => r.WorkingDirectory).Distinct(StringComparer.Ordinal).Count() != requests.Count)
            throw new InvalidDataException("Expected four distinct guarded RAM simulation workspaces.");
        if (options.TryGetValue("--probe-vcd", out string? vcd))
        {
            if (vcd != "true") throw new InvalidDataException("Expected --probe-vcd true.");
            foreach (string name in requests.Keys.ToArray())
                requests[name] = requests[name] with { RequestedWaveformFormats = ["vcd"] };
        }
        return new(native.Host, requests, native.ObservationScope, timingPin, native);

        static ExternalSimulationRequest PrepareSide(ExternalSimulationRequest request,
            GuardedRamCirctProbeCommand.Side candidate, GuardedRamCirctProbeExport.Side exported)
        {
            var scenario = request.Scenario ?? throw new InvalidDataException("Missing native probe scenario.");
            var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(exported.Top, scenario);
            if (request.RtlSetDigest != candidate.NativeProbeRtlSha256 ||
                request.TestPlanDigest != candidate.PlanSha256 || request.TimingContractDigest != candidate.ClockSha256 ||
                artifacts.HarnessSha256 != candidate.HarnessSha256 || artifacts.DriverSha256 != candidate.DriverSha256)
                throw new InvalidDataException("Write probe SV differs from the native scenario or CIRCT harness pins.");
            return CirctRequest(request, exported.Top, exported.SystemVerilogSha256);
        }
    }

    private static ExternalSimulationRequest CirctRequest(ExternalSimulationRequest native, string top, string rtlSha256)
    {
        string directory = native.WorkingDirectory + "-circt";
        if (!ClockedParityObservation.CanonicalLinuxPath(
            directory + "/cw-ext03-00000000000000000000000000000000/cw_ext03_driver.py"))
            throw new InvalidDataException("CIRCT run path exceeds the Linux path budget.");
        return native with
        {
            TopModule = top,
            RtlSetDigest = rtlSha256,
            SourcePath = directory + "/vectors.json",
            RtlPath = directory + "/candidate.sv",
            WorkingDirectory = directory
        };
    }

    internal static Prepared Prepare(string planPath, string planPin, string vectorsPath, string vectorsPin,
        string hostPath, string hostPin, string reportPath, string reportPin, string pairPath, string pairPin,
        string bundlePath, string bundlePin, CancellationToken token)
    {
        byte[] Read(string path, string pin, int limit) => CpuWindowInspectCommand.ReadPinnedJson(path, pin, limit, token);
        var pair = GuardedRamRtlInspectCommand.Prepare(planPath, planPin, vectorsPath, vectorsPin, hostPath, hostPin, token);
        if (pair.WriteProbe)
            throw new InvalidDataException("CIRCT parity uses the guarded return-valid plan.");

        var report = GuardedRamCirctInspectCommand.OpenReport(
            Read(reportPath, reportPin, GuardedRamRtlInspectCommand.MaximumPlanBytes),
            Read(pairPath, pairPin, 32 * 1024), pairPin, vectorsPin, token);
        var bundle = JsonSerializer.Deserialize<JsonElement>(
            Read(bundlePath, bundlePin, GuardedRamRtlInspectCommand.MaximumPlanBytes), ClockedParityCommand.Strict);
        GuardedRamCirctInspectCommand.ValidateSvBundle(bundle, report, reportPin, pairPin, vectorsPin, token);

        var plan = JsonSerializer.Deserialize<JsonElement>(
            Read(planPath, planPin, GuardedRamRtlInspectCommand.MaximumPlanBytes), ClockedParityCommand.Strict);
        if (plan.GetProperty("pinsSha256").GetString() != pairPin ||
            plan.GetProperty("requestSha256").GetString() != report.RequestSha256 ||
            plan.GetProperty("snapshotSha256").GetString() != report.SnapshotSha256 ||
            plan.GetProperty("birCheckpointSha256").GetString() != report.BirCheckpointSha256 ||
            plan.GetProperty("birSha256").GetString() != report.BirSha256)
            throw new InvalidDataException("Native plan and CIRCT bundle refer to different inputs.");

        var requests = new Dictionary<string, ExternalSimulationRequest>(StringComparer.Ordinal)
        {
            ["shared"] = pair.Shared.Request,
            ["separate"] = pair.Separate.Request
        };
        void AddCirct(string name, GuardedRamCirctInspectCommand.Side inspected)
        {
            var native = requests[name];
            var pins = plan.GetProperty(name).GetProperty("pins");
            var exported = bundle.GetProperty(name);
            var abi = inspected.Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
                p.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output));
            if (!native.Scenario!.Ports.SequenceEqual(abi) || native.RtlSetDigest != inspected.Rtl || native.TopModule != exported.GetProperty("moduleName").GetString() ||
                pins.GetProperty("hwirSha256").GetString() != inspected.Hwir ||
                pins.GetProperty("architectureCheckpointSha256").GetString() != inspected.Architecture ||
                pins.GetProperty("hwirCheckpointSha256").GetString() != inspected.HwirCheckpoint)
                throw new InvalidDataException("Native simulation plan differs from the audited physical side.");
            requests.Add(name + "-circt", CirctRequest(native, native.TopModule, exported.GetProperty("systemVerilogSha256").GetString()!));
        }
        AddCirct("shared", report.Shared);
        AddCirct("separate", report.Separate);
        return new(pair.Host, requests);
    }

    internal static Dictionary<string, int> ValidateCaptures(Prepared prepared,
        IReadOnlyDictionary<string, ExternalSimulationObservation> captures, CancellationToken token)
    {
        var audits = new HashSet<string>(StringComparer.Ordinal);
        var runs = new HashSet<string>(StringComparer.Ordinal);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, request) in prepared.Requests)
        {
            token.ThrowIfCancellationRequested();
            var observation = captures[name];
            result.Add(name, ClockedParityObservation.ReplaySingle(request, observation,
                prepared.Host.IverilogPath, prepared.Host.VvpPath));
            if (!runs.Add(observation.ToolInvocationSha256!) || observation.Steps.Any(s => !audits.Add(s.InvocationSha256)))
                throw new InvalidDataException("Simulator invocation is reused across observations.");
        }
        return result;
    }

    internal static int Run(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            bool inspect = args[1] is "inspect-guarded-ram-circt-parity" or "inspect-guarded-ram-circt-probe-parity";
            bool probe = args[1] is "prepare-guarded-ram-circt-probe-parity" or "inspect-guarded-ram-circt-probe-parity";
            string[] files = ["--plan", "--vectors", "--host-profile", "--report", "--pair-pins", "--sv-export"];
            if (probe) files = [.. files, "--probe", "--request"];
            if (probe && (args.Contains("--probe-timing", StringComparer.Ordinal) ||
                args.Contains("--probe-timing-sha256", StringComparer.Ordinal))) files = [.. files, "--probe-timing"];
            bool inspectBank = probe && inspect && (args.Contains("--bank-observation", StringComparer.Ordinal) ||
                args.Contains("--bank-observation-sha256", StringComparer.Ordinal));
            if (inspectBank) files = [.. files, "--bank-observation"];
            string[] sides = ["shared", "separate", "shared-circt", "separate-circt"];
            bool inspectWaveforms = probe && inspect && (args.Contains("--bank-waveform-map", StringComparer.Ordinal) ||
                args.Contains("--bank-waveform-map-sha256", StringComparer.Ordinal));
            if (inspectWaveforms) files = [.. files, "--bank-waveform-map", .. sides.Select(side => "--" + side + "-vcd")];
            if (inspect) files = [.. files, .. sides.Select(side => "--" + side + "-capture")];
            string[] switches = probe ? ["--clocked-firtool", "--workspace"] : [];
            if (probe && args.Where((_, i) => i >= 2 && i % 2 == 0).Contains("--probe-vcd", StringComparer.Ordinal))
                switches = [.. switches, "--probe-vcd"];
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false, files, switches);
            if (inspectWaveforms && (!options.TryGetValue("--probe-vcd", out var vcd) || vcd != "true"))
                throw new InvalidDataException("Bank waveform inspection requires --probe-vcd true.");
            var prepared = probe ? PrepareProbe(options, token) :
                Prepare(options["--plan"], options["--plan-sha256"], options["--vectors"], options["--vectors-sha256"],
                options["--host-profile"], options["--host-profile-sha256"], options["--report"], options["--report-sha256"],
                options["--pair-pins"], options["--pair-pins-sha256"], options["--sv-export"], options["--sv-export-sha256"], token);
            object response;
            if (inspect)
            {
                var captures = new Dictionary<string, ExternalSimulationObservation>(StringComparer.Ordinal);
                var capturePins = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string side in sides)
                {
                    string key = "--" + side + "-capture";
                    capturePins.Add(side, options[key + "-sha256"]);
                    var bytes = CpuWindowInspectCommand.ReadPinnedJson(options[key], capturePins[side],
                        GuardedRamRtlInspectCommand.MaximumCaptureBytes, token);
                    captures.Add(side, JsonSerializer.Deserialize<ExternalSimulationObservation>(bytes, ClockedParityCommand.Strict)
                        ?? throw new InvalidDataException("Missing simulator observation."));
                }
                var matched = ValidateCaptures(prepared, captures, token);
                response = new
                {
                    schema = probe ? "circuitweave.ram-guarded-circt-probe-parity-inspection/v1" :
                        "circuitweave.ram-guarded-circt-parity-inspection/v1", status = "CandidateOnly",
                    planSha256 = options["--plan-sha256"], svExportSha256 = options["--sv-export-sha256"],
                    hostProfileSha256 = options["--host-profile-sha256"], capturePins,
                    matchedEdges = matched, prepared.ObservationScope, observation = "Matched",
                    publication = "NotRun", qualification = "NotRun"
                };
                if (prepared.NativeProbe is { StateProbe: true } stateProbe)
                {
                    var state = prepared.Requests.ToDictionary(p => p.Key,
                        p => GuardedRamCapturedState.Describe(stateProbe, p.Value, captures[p.Key], token),
                        StringComparer.Ordinal);
                    var enriched = JsonSerializer.SerializeToNode(response, JsonSerializerOptions.Web)!.AsObject();
                    enriched["schema"] = stateProbe.IntentProbe ? "circuitweave.ram-guarded-circt-probe-parity-inspection/v3"
                        : "circuitweave.ram-guarded-circt-probe-parity-inspection/v2";
                    enriched["capturedBankState"] = JsonSerializer.SerializeToNode(state, JsonSerializerOptions.Web);
                    response = enriched;
                }
                if (inspectBank)
                {
                    string pin = options["--bank-observation-sha256"];
                    var matchedBankEdges = GuardedRamBankObservation.Verify(options["--bank-observation"], pin,
                        options["--plan-sha256"], prepared.NativeProbe!, prepared.Requests, captures, capturePins, token);
                    var enriched = JsonSerializer.SerializeToNode(response, JsonSerializerOptions.Web)!.AsObject();
                    enriched["bankObservationSha256"] = pin;
                    enriched["bankObservation"] = "Matched";
                    enriched["matchedBankEdges"] = JsonSerializer.SerializeToNode(matchedBankEdges);
                    response = enriched;
                }
                if (inspectWaveforms)
                {
                    var matchedEdges = GuardedRamBankVcd.Verify(options, prepared.NativeProbe!, prepared.Requests,
                        captures, token);
                    var enriched = JsonSerializer.SerializeToNode(response, JsonSerializerOptions.Web)!.AsObject();
                    enriched["bankWaveformMapSha256"] = options["--bank-waveform-map-sha256"];
                    enriched["bankWaveformObservation"] = "Matched";
                    enriched["matchedBankWaveformEdges"] = JsonSerializer.SerializeToNode(matchedEdges);
                    response = enriched;
                }
            }
            else
                response = new
                {
                    schema = probe ? "circuitweave.ram-guarded-circt-probe-parity-preparation/v1" :
                        "circuitweave.ram-guarded-circt-parity-preparation/v1", status = "CandidateOnly",
                    planSha256 = options["--plan-sha256"], svExportSha256 = options["--sv-export-sha256"],
                    hostProfileSha256 = options["--host-profile-sha256"], requests = prepared.Requests,
                    prepared.ObservationScope, observation = "NotRun"
                };

            if (prepared.ProbeTimingSha256 is { } timingPin)
            {
                var enriched = JsonSerializer.SerializeToNode(response, JsonSerializerOptions.Web)!.AsObject();
                enriched["probeTimingSha256"] = timingPin;
                enriched["timingScope"] = "retained-allocation-bir";
                response = enriched;
            }
            using var buffer = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumPlanBytes, token);
            JsonSerializer.Serialize(buffer, response, JsonSerializerOptions.Web);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length)));
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
            FormatException or OverflowException or CircuitWeave.Backend.Circt.CirctScalarCandidateException)
        {
            Console.Error.WriteLine("FG14-GUARDED-CIRCT-PARITY: " + ex.Message);
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
