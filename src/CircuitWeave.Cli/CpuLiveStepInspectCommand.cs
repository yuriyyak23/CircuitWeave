using CircuitWeave.Verification.IndependentLadder;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Reopens a pinned live Step observation against the original request and capture.</summary>
internal static class CpuLiveStepInspectCommand
{
    internal sealed record HostProfile(string Schema, Guid AttemptId, string RequestSha256, string CpuInputSha256,
        string SnapshotSha256, string ExpectationSha256, string Profile, string HwirSha256, string NativeRtlSha256,
        string PlanSha256, string ClockSha256, string WorkingDirectory, string IverilogPath,
        ExternalSimulationToolPin Iverilog, string VvpPath, ExternalSimulationToolPin Vvp);

    private const int MaximumHostBytes = 8 * 1024;
    private const int MaximumCaptureBytes = 16 * 1024 * 1024;
    private const int MaximumExpectedBytes = 8 * 1024 * 1024;
    // At most 8191 samples, each with 23 input/output port values and their property names.
    private const int MaximumExpectedTokens = 8191 * 64 + 4096;
    private const string CaptureSchema = "circuitweave.live-cpu-step-rtl-capture/v1";

    private sealed record Receipt(string Schema, string HostProfileSha256, ExternalSimulationObservation Observation);
    private sealed record Expectations(string Schema, Guid AttemptId, string RequestSha256, string CpuInputSha256,
        string SnapshotSha256, string ExpectationSha256, string Profile, string HwirSha256, string NativeRtlSha256,
        string PlanSha256, string ClockSha256, string Top, string Sampling, JsonElement Scenario);
    internal sealed record Prepared(HostProfile Host, LiveCpuStepBusArtifacts Plan, ExternalSimulationRequest Simulation);

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 32
    };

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
            bool withExpected = args.Where((_, i) => i >= 2 && i % 2 == 0)
                .Any(key => key is "--expected" or "--expected-sha256");
            bool withMemory = args.Where((_, i) => i >= 2 && i % 2 == 0)
                .Any(key => key is "--memory-observation" or "--memory-observation-sha256");
            if (withMemory && !withExpected)
                throw new InvalidDataException("Independent memory observations require independent controller expectations.");
            string[] files = ["--request", "--cpu-input", "--host-profile", "--rtl-capture"];
            if (withExpected) files = [.. files, "--expected"];
            if (withMemory) files = [.. files, "--memory-observation"];
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false, files, []);
            string requestPin = options["--request-sha256"];
            string inputPin = options["--cpu-input-sha256"];
            string hostPin = options["--host-profile-sha256"];
            string capturePin = options["--rtl-capture-sha256"];
            var receipt = Decode<Receipt>(CpuWindowInspectCommand.ReadPinnedJson(
                options["--rtl-capture"], capturePin, MaximumCaptureBytes, token), token);
            if (receipt.Schema != CaptureSchema || receipt.HostProfileSha256 != hostPin || receipt.Observation is null)
                throw new InvalidDataException("Host approval or capture identity differs.");

            var (host, plan, simulation) = Prepare(options["--request"], requestPin,
                options["--cpu-input"], inputPin, options["--host-profile"], hostPin, token);
            string? expectedPin = options.GetValueOrDefault("--expected-sha256");
            if (expectedPin is not null)
            {
                var expected = Decode<Expectations>(CpuWindowInspectCommand.ReadPinnedJson(
                    options["--expected"], expectedPin, MaximumExpectedBytes, token), token, MaximumExpectedTokens);
                var scenario = JsonSerializer.SerializeToElement(plan.Scenario, Strict);
                if (expected.Schema != "circuitweave.live-cpu-step-native-expectations/v1" ||
                    expected.AttemptId != host.AttemptId || expected.RequestSha256 != requestPin ||
                    expected.CpuInputSha256 != inputPin || expected.SnapshotSha256 != host.SnapshotSha256 ||
                    expected.ExpectationSha256 != host.ExpectationSha256 || expected.Profile != host.Profile ||
                    expected.HwirSha256 != plan.HwirSha256 || expected.NativeRtlSha256 != plan.NativeRtlSha256 ||
                    expected.PlanSha256 != plan.PlanSha256 || expected.ClockSha256 != plan.ClockSha256 ||
                    expected.Top != plan.ModuleName || expected.Sampling != "post-rising" ||
                    !JsonElement.DeepEquals(expected.Scenario, scenario))
                    throw new InvalidDataException("Independent native expectations differ from the reconstructed Step scenario.");
            }
            int edges = ClockedParityObservation.ReplaySingle(simulation, receipt.Observation, host.IverilogPath, host.VvpPath);
            token.ThrowIfCancellationRequested();
            if (edges != plan.EdgeCount || plan.SampleCount != 2 * edges - 1)
                throw new InvalidDataException("Replayed edge count differs from the approved plan.");
            var result = new
            {
                schema = "circuitweave.live-cpu-step-rtl-inspection/v1",
                status = "CandidateOnly", operation = "inspect-cpu-step-rtl", host.AttemptId, host.Profile,
                requestSha256 = requestPin, cpuInputSha256 = inputPin, hostProfileSha256 = hostPin,
                rtlCaptureSha256 = capturePin, host.SnapshotSha256, host.ExpectationSha256,
                host.HwirSha256, host.NativeRtlSha256, host.PlanSha256, host.ClockSha256,
                sourceSha256 = simulation.SourceSha256, invocationSha256 = receipt.Observation.ToolInvocationSha256,
                edgeCount = edges, plan.SampleCount, observation = "Matched", publication = "NotRun", qualification = "NotRun"
            };
            if (expectedPin is null)
                Console.WriteLine(JsonSerializer.Serialize(result, JsonSerializerOptions.Web));
            else
            {
                var verified = JsonSerializer.SerializeToNode(result, JsonSerializerOptions.Web)!.AsObject();
                verified["schema"] = "circuitweave.live-cpu-step-rtl-inspection/v2";
                verified["expectedSha256"] = expectedPin;
                verified["independentObservation"] = "Matched";
                if (withMemory)
                {
                    var input = CpuWindowRetainCommand.DecodeCpuInput(CpuWindowInspectCommand.ReadPinnedJson(
                        options["--cpu-input"], inputPin, CpuWindowRetainCommand.MaximumCpuInputBytes, token));
                    var memory = LiveCpuStepMemoryObservation.Check(host, plan, input, hostPin, capturePin,
                        expectedPin, options["--memory-observation"], options["--memory-observation-sha256"], token);
                    verified["schema"] = "circuitweave.live-cpu-step-rtl-inspection/v3";
                    verified["memoryObservation"] = JsonSerializer.SerializeToNode(memory, JsonSerializerOptions.Web);
                }
                Console.WriteLine(verified.ToJsonString(JsonSerializerOptions.Web));
            }
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
            FormatException or OverflowException or Verification.IndependentLadder.VerificationRefusal)
        {
            Console.Error.WriteLine("T29-LIVE-STEP-RTL: " + ex.Message);
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    internal static Prepared Prepare(string requestPath, string requestPin, string cpuInputPath, string cpuInputPin,
        string hostProfilePath, string hostPin, CancellationToken token)
    {
        byte[] Read(string path, string pin, int limit) =>
            CpuWindowInspectCommand.ReadPinnedJson(path, pin, limit, token);
        var host = Decode<HostProfile>(Read(hostProfilePath, hostPin, MaximumHostBytes), token);
        ValidateHost(host, requestPin, cpuInputPin);
        var (plan, sourceSha256) = PreparePlan(Read(requestPath, requestPin, CSharpHlsRequestReaderV2.MaxRequestBytes),
            requestPin, Read(cpuInputPath, cpuInputPin, CpuWindowRetainCommand.MaximumCpuInputBytes), host, token);
        return new(host, plan, new ExternalSimulationRequest(plan.NativeRtlSha256, plan.PlanSha256,
            plan.ModuleName, plan.ClockSha256, [])
        {
            SourcePath = host.WorkingDirectory + "/step.cs",
            SourceSha256 = sourceSha256,
            RtlPath = host.WorkingDirectory + "/candidate.sv",
            WorkingDirectory = host.WorkingDirectory,
            Scenario = plan.Scenario,
            Iverilog = host.Iverilog,
            Vvp = host.Vvp
        });
    }

    internal static byte[] Encode(ExternalSimulationObservation observation, string hostPin, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ExternalSimulationDigests.IsSha256(hostPin)) throw new InvalidDataException("Invalid host pin.");
        using var stream = new BoundedCaptureStream(MaximumCaptureBytes, token);
        JsonSerializer.Serialize(stream, new Receipt(CaptureSchema, hostPin, observation), Strict);
        byte[] bytes = stream.ToArray();
        _ = Decode<Receipt>(bytes, token);
        return bytes;
    }

    private static T Decode<T>(byte[] bytes, CancellationToken token, int maximumTokens = 160_000)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = Strict.MaxDepth });
        int tokens = 0;
        while (reader.Read())
        {
            if (++tokens > maximumTokens)
                throw new InvalidDataException("JSON exceeds the token budget.");
            if ((tokens & 1023) == 0) token.ThrowIfCancellationRequested();
        }
        token.ThrowIfCancellationRequested();
        return JsonSerializer.Deserialize<T>(bytes, Strict) ?? throw new InvalidDataException("Missing JSON object.");
    }

    private static void ValidateHost(HostProfile host, string requestPin, string inputPin)
    {
        if (host.Schema != "circuitweave.live-cpu-step-host/v1" || host.AttemptId == Guid.Empty ||
            host.RequestSha256 != requestPin || host.CpuInputSha256 != inputPin ||
            !LiveCpuStepReplay.SupportsBusProfile(host.Profile) ||
            !ExternalSimulationDigests.IsSha256(host.SnapshotSha256) ||
            !ExternalSimulationDigests.IsSha256(host.ExpectationSha256) ||
            !ExternalSimulationDigests.IsSha256(host.HwirSha256) ||
            !ExternalSimulationDigests.IsSha256(host.NativeRtlSha256) ||
            !ExternalSimulationDigests.IsSha256(host.PlanSha256) ||
            !ExternalSimulationDigests.IsSha256(host.ClockSha256) ||
            !ClockedParityObservation.CanonicalLinuxPath(host.WorkingDirectory) || host.WorkingDirectory == "/" ||
            !ClockedParityObservation.CanonicalLinuxPath(host.IverilogPath) || host.IverilogPath == "/" ||
            !ClockedParityObservation.CanonicalLinuxPath(host.VvpPath) || host.VvpPath == "/" ||
            host.IverilogPath == host.VvpPath || host.Iverilog is not { ToolId: "iverilog" } ||
            host.Vvp is not { ToolId: "vvp" } || !ValidTool(host.Iverilog) || !ValidTool(host.Vvp))
            throw new InvalidDataException("Host approval or input identity differs.");
    }

    private static (LiveCpuStepBusArtifacts Plan, string SourceSha256) PreparePlan(byte[] requestBytes,
        string requestPin, byte[] inputBytes, HostProfile host, CancellationToken token)
    {
        var input = CpuWindowRetainCommand.DecodeCpuInput(inputBytes);
        if (input.AttemptId != host.AttemptId || input.SnapshotSha256 != host.SnapshotSha256 ||
            input.ExpectationSha256 != host.ExpectationSha256)
            throw new InvalidDataException("CPU capture belongs to a different attempt or expectation.");
        var prepared = CSharpHlsCompileService.PrepareCapturedLiveCpuStep(requestBytes, requestPin, input, host.Profile, token);
        var plan = prepared.BusPlan ?? throw new InvalidDataException("Missing live Step bus plan.");
        if (plan.HwirSha256 != host.HwirSha256 || plan.NativeRtlSha256 != host.NativeRtlSha256 ||
            plan.PlanSha256 != host.PlanSha256 || plan.ClockSha256 != host.ClockSha256)
            throw new InvalidDataException("Reconstructed bus plan differs from the approved host profile.");
        return (plan, prepared.Frames[0].SourceSha256);
    }

    private static bool ValidTool(ExternalSimulationToolPin pin) =>
        ExternalSimulationDigests.IsSha256(pin.BinarySha256) &&
        ExternalSimulationDigests.IsSha256(pin.VersionTranscriptSha256) &&
        pin.ExactVersion is { Length: >= 4 and <= 128 } && !pin.ExactVersion.Any(char.IsControl);
}
