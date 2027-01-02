using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Bind the paired wrapper plan to independently pinned Host observations.</summary>
internal static class ElasticCoreCirctCapture
{
    private const int PlanLimit = CSharpHlsProducerReceiptContractV1.MaximumBytes - 2;
    private const int CaptureLimit = 32 * 1024 * 1024;
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 32
    };

    private sealed record Host(string Schema, string PlanSha256, string ExpectationsSha256,
        string NativeRtlSha256, string CirctRtlSha256, string Workspace, string IverilogPath,
        ExternalSimulationToolPin Iverilog, string VvpPath, ExternalSimulationToolPin Vvp);

    private sealed record ScenarioContract(ExternalSimulationPort[] Ports, bool Clocked,
        string ClockContractText, ExternalClockedPairContract ClockedPair);

    internal sealed record Prepared(ExternalSimulationRequest Native, ExternalSimulationRequest Circt,
        string IverilogPath, string VvpPath, byte[] NativeRtl, byte[] CirctRtl, byte[] Expectations);

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("FG14-ELASTIC-CIRCT-CAPTURE: " + reason);
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static Prepared Prepare(IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        byte[] Read(string name, int limit) => CpuWindowInspectCommand.ReadPinnedJson(
            options[name], options[name + "-sha256"], limit, token);
        string planPin = options["--elastic-core-pair-plan-sha256"];
        string expectationPin = options["--elastic-core-pair-expectations-sha256"];
        byte[] planBytes = Read("--elastic-core-pair-plan", PlanLimit);
        byte[] expectations = Read("--elastic-core-pair-expectations", ElasticCoreCirctScenario.MaximumExpectationBytes);
        using var document = JsonDocument.Parse(planBytes, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        var plan = document.RootElement;
        var host = JsonSerializer.Deserialize<Host>(Read("--elastic-core-pair-host", 16 * 1024), Strict)
            ?? throw new InvalidDataException("Missing elastic Host profile.");
        string? schema = plan.GetProperty("schema").GetString();
        bool compact = schema == "circuitweave.elastic-core-circt-ext03-plan/v2";
        Require((compact || schema == "circuitweave.elastic-core-circt-ext03-plan/v1") &&
            plan.GetProperty("status").GetString() == "CandidateOnly" &&
            plan.GetProperty("rtlSimulation").GetString() == "NotRun" &&
            plan.GetProperty("publication").GetString() == "NotRun" &&
            plan.GetProperty("expectationsSha256").GetString() == expectationPin &&
            host.Schema == "circuitweave.elastic-core-circt-host/v1" && host.PlanSha256 == planPin &&
            host.ExpectationsSha256 == expectationPin, "Plan or Host identity differs.");

        static bool PathOk(string path) => path != "/" && ClockedParityObservation.CanonicalLinuxPath(path);
        static bool ToolOk(ExternalSimulationToolPin pin, string id) => pin is not null && pin.ToolId == id &&
            ExternalSimulationDigests.IsSha256(pin.BinarySha256) &&
            ExternalSimulationDigests.IsSha256(pin.VersionTranscriptSha256) &&
            pin.ExactVersion is { Length: >= 4 and <= 128 } && !pin.ExactVersion.Any(char.IsControl);
        Require(PathOk(host.Workspace) && PathOk(host.IverilogPath) && PathOk(host.VvpPath) &&
            host.IverilogPath != host.VvpPath && ToolOk(host.Iverilog, "iverilog") && ToolOk(host.Vvp, "vvp"),
            "Invalid Host paths or tools.");

        var expected = ElasticCoreCirctScenario.DecodeExpectations(expectations, token);
        var vectors = expected.Vectors;
        var transferInputs = expected.TransferInputs;
        Guid invocation = plan.GetProperty("originalInvocation").GetGuid();
        Require(invocation != Guid.Empty && plan.GetProperty("currentInvocation").GetGuid() != Guid.Empty &&
            expected.Schema == "circuitweave.elastic-core-pair-expectations/v1" &&
            expected.ReportSha256 == plan.GetProperty("reportSha256").GetString() &&
            expected.SvReceiptSha256 == plan.GetProperty("svReceiptSha256").GetString() &&
            transferInputs is not null && transferInputs.Invocation == invocation &&
            transferInputs.WrapperSha256 == plan.GetProperty("native").GetProperty("wrapperSha256").GetString() &&
            !transferInputs.Trace.IsDefault && transferInputs.Trace.Length is >= 5 and <= 4096 &&
            !vectors.IsDefault && vectors.Length == 2 * transferInputs.Trace.Length - 1,
            "Independent expectations differ.");
        ExternalSimulationScenario scenario;
        if (compact)
        {
            Require(!plan.TryGetProperty("scenario", out _) &&
                plan.GetProperty("vectorCount").GetInt32() == vectors.Length, "Invalid compact scenario count or mixed schema.");
            var contract = plan.GetProperty("scenarioContract").Deserialize<ScenarioContract>(Strict)
                ?? throw new InvalidDataException("Missing compact scenario contract.");
            scenario = new(contract.Ports, vectors, contract.Clocked, contract.ClockContractText)
            { ClockedPair = contract.ClockedPair };
        }
        else
        {
            Require(!plan.TryGetProperty("scenarioContract", out _) && !plan.TryGetProperty("vectorCount", out _),
                "Mixed elastic scenario schemas.");
            scenario = plan.GetProperty("scenario").Deserialize<ExternalSimulationScenario>(Strict)
                ?? throw new InvalidDataException("Missing elastic scenario.");
        }
        var wrapperPorts = plan.GetProperty("ports").Deserialize<HwPortContract[]>(Strict)
            ?? throw new InvalidDataException("Missing elastic wrapper ports.");
        Require(wrapperPorts is { Length: >= 4 and <= 64 } &&
            wrapperPorts.All(port => port is { Direction: HwPortDirection.Input or HwPortDirection.Output, Type: not null }) &&
            scenario.Ports.SequenceEqual(wrapperPorts.Select(port => new ExternalSimulationPort(port.Name, port.Type.Width,
                port.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input :
                    ExternalSimulationDirection.Output))) &&
            scenario.ClockedPair is { PreEdgeHandshake: true } pair &&
            wrapperPorts.Where(port => port.Kind == HwSignalKind.Clock).ToArray() is [var clock] &&
            clock.Name == pair.ClockPort &&
            wrapperPorts.Where(port => port.Kind == HwSignalKind.Reset).ToArray() is [var reset] &&
            reset.Name == pair.ResetPort &&
            scenario.Vectors.Count is >= 9 and <= 8191 && scenario.Vectors.Count % 2 == 1,
            "Scenario differs from the issued wrapper ports, clock, reset or 5–4096 rising edges.");
        int outputStages = plan.GetProperty("outputStages").GetInt32();
        int latency = plan.GetProperty("unstalledEdges").GetInt32();
        Require(outputStages is >= 0 and <= 16 && latency > outputStages && latency <= outputStages + 64 &&
            plan.GetProperty("maximumInflight").GetInt32() == latency, "Invalid elastic core or output depth.");
        ElasticTransferReplayWithPostEdges replay;
        try
        {
            replay = ElasticTransferReplay.ReplayDeclaredOccupancy(wrapperPorts, latency - outputStages,
                outputStages, transferInputs!, invocation,
                plan.GetProperty("native").GetProperty("wrapperSha256").GetString()!, token);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("FG14-ELASTIC-CIRCT-CAPTURE: " + ex.Message, ex);
        }
        Require(replay.Transfers.Retired > 0 && plan.GetProperty("transfers")
            .Deserialize<ElasticTransferReplayResult>(Strict) == replay.Transfers,
            "Declared transfer totals differ from the independent replay.");
        ElasticCoreCirctScenario.CheckTransferVectors(expected, wrapperPorts, scenario.ClockedPair!, token, replay);

        string top = plan.GetProperty("top").GetString()!;
        string planSha = ExternalSimulationDigests.PlanSha256(scenario);
        string clockSha = ExternalSimulationDigests.ClockSha256(scenario);
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(top, scenario);
        Require(plan.GetProperty("planSha256").GetString() == planSha &&
            plan.GetProperty("clockSha256").GetString() == clockSha &&
            plan.GetProperty("harnessSha256").GetString() == artifacts.HarnessSha256 &&
            plan.GetProperty("driverSha256").GetString() == artifacts.DriverSha256, "Scenario pins differ.");
        if (!compact)
        {
            Require(scenario.Vectors.Count == vectors.Length, "Inline and independent vector counts differ.");
            using var rawExpectations = JsonDocument.Parse(expectations,
                new JsonDocumentOptions { MaxDepth = Strict.MaxDepth, AllowDuplicateProperties = false });
            Require(rawExpectations.RootElement.TryGetProperty("vectors", out var rawVectors) &&
                JsonElement.DeepEquals(rawVectors, plan.GetProperty("scenario").GetProperty("vectors")),
                "Inline and independent vectors differ.");
        }

        (ExternalSimulationRequest Request, byte[] Rtl, string CorePin, string WrapperPin) Bind(string name, string pin)
        {
            var side = plan.GetProperty(name);
            byte[] rtl = side.GetProperty("rtlBytes").GetBytesFromBase64();
            Require(rtl.Length is > 0 and <= 8 * 1024 * 1024 && Sha(rtl) == pin &&
                side.GetProperty("rtlSha256").GetString() == pin, "Combined RTL differs.");
            string directory = host.Workspace + "/" + name;
            Require(PathOk(directory + "/cw-ext03-00000000000000000000000000000000/cw_ext03_driver.py"),
                "Host path exceeds the Linux path budget.");
            var request = new ExternalSimulationRequest(pin, planSha, top, clockSha, [])
            {
                SourcePath = directory + "/expectations.json", SourceSha256 = expectationPin,
                RtlPath = directory + "/candidate.sv", WorkingDirectory = directory,
                Scenario = scenario, Iverilog = host.Iverilog, Vvp = host.Vvp
            };
            return (request, rtl, side.GetProperty("coreRtlSha256").GetString()!,
                side.GetProperty("wrapperSha256").GetString()!);
        }
        var native = Bind("native", host.NativeRtlSha256);
        var circt = Bind("circt", host.CirctRtlSha256);
        Require(native.Request.RtlSetDigest != circt.Request.RtlSetDigest, "Combined RTL identities must differ.");
        ElasticCoreCirctPair.RequireMatchedWrappers(native.Rtl, native.CorePin, native.WrapperPin,
            circt.Rtl, circt.CorePin, circt.WrapperPin, top, wrapperPorts);
        return new(native.Request, circt.Request, host.IverilogPath, host.VvpPath, native.Rtl, circt.Rtl, expectations);
    }

    private static (int Native, int Circt) Replay(Prepared prepared, ExternalSimulationObservation native,
        ExternalSimulationObservation circt)
    {
        int n = ClockedParityObservation.ReplaySingle(prepared.Native, native, prepared.IverilogPath, prepared.VvpPath);
        int c = ClockedParityObservation.ReplaySingle(prepared.Circt, circt, prepared.IverilogPath, prepared.VvpPath);
        Require(n == c && native.ArtifactDirectory != circt.ArtifactDirectory &&
            native.ToolInvocationSha256 != circt.ToolInvocationSha256 &&
            native.Steps.Concat(circt.Steps).Select(s => s.InvocationSha256).Distinct(StringComparer.Ordinal).Count() == 8,
            "Simulator runs or invocation identities are reused.");
        return (n, c);
    }

    internal static string Inspect(string regeneratedPlan, IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        byte[] Read(string name, int limit) => CpuWindowInspectCommand.ReadPinnedJson(
            options[name], options[name + "-sha256"], limit, token);
        var original = JsonNode.Parse(Read("--elastic-core-pair-plan", PlanLimit), documentOptions:
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false })!.AsObject();
        var current = JsonNode.Parse(regeneratedPlan, documentOptions:
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false })!.AsObject();
        Guid a = original["currentInvocation"]!.GetValue<Guid>();
        Guid b = current["currentInvocation"]!.GetValue<Guid>();
        Require(a != Guid.Empty && b != Guid.Empty, "Missing compilation invocation.");
        original["currentInvocation"] = JsonValue.Create(b);
        Require(JsonNode.DeepEquals(original, current), "Pair plan differs from the regenerated compilation.");
        var prepared = Prepare(options, token);
        ExternalSimulationObservation Capture(string key) =>
            JsonSerializer.Deserialize<ExternalSimulationObservation>(Read(key, CaptureLimit), ClockedParityCommand.Strict)
            ?? throw new InvalidDataException("Missing elastic capture.");
        var matched = Replay(prepared, Capture("--elastic-core-native-capture"), Capture("--elastic-core-circt-capture"));
        token.ThrowIfCancellationRequested();
        return JsonSerializer.Serialize(new
        {
            schema = "circuitweave.elastic-core-circt-inspection/v1", status = "CandidateOnly",
            planSha256 = options["--elastic-core-pair-plan-sha256"],
            expectationsSha256 = options["--elastic-core-pair-expectations-sha256"],
            hostProfileSha256 = options["--elastic-core-pair-host-sha256"],
            nativeCaptureSha256 = options["--elastic-core-native-capture-sha256"],
            circtCaptureSha256 = options["--elastic-core-circt-capture-sha256"],
            nativeEdges = matched.Native, circtEdges = matched.Circt, observation = "Matched",
            publication = "NotRun", qualification = "NotRun"
        }, JsonSerializerOptions.Web);
    }

    internal static async Task<Dictionary<string, byte[]>> CaptureAsync(IReadOnlyDictionary<string, string> options,
        IHardwareToolBridge bridge, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        Require(OperatingSystem.IsLinux(), "Approved Linux Host required.");
        var prepared = Prepare(options, token);
        foreach (var (request, rtl) in new[] { (prepared.Native, prepared.NativeRtl), (prepared.Circt, prepared.CirctRtl) })
        {
            Require(CpuWindowInspectCommand.ReadPinnedJson(request.SourcePath, request.SourceSha256,
                ElasticCoreCirctScenario.MaximumExpectationBytes, token).AsSpan().SequenceEqual(prepared.Expectations) &&
                CpuWindowInspectCommand.ReadPinnedJson(request.RtlPath, request.RtlSetDigest,
                    8 * 1024 * 1024, token).AsSpan().SequenceEqual(rtl), "Staged Host bytes differ.");
        }
        var pins = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["iverilog"] = prepared.Native.Iverilog!.BinarySha256,
            ["vvp"] = prepared.Native.Vvp!.BinarySha256
        };
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(bridge, pins));
        var native = await provider.SimulateAsync(prepared.Native, token).ConfigureAwait(false);
        var circt = await provider.SimulateAsync(prepared.Circt, token).ConfigureAwait(false);
        _ = Replay(prepared, native, circt);
        byte[] Encode(ExternalSimulationObservation observation)
        {
            using var buffer = new BoundedCaptureStream(CaptureLimit, token);
            JsonSerializer.Serialize(buffer, observation, ClockedParityCommand.Strict);
            return buffer.ToArray();
        }
        token.ThrowIfCancellationRequested();
        return new(StringComparer.Ordinal) { ["native"] = Encode(native), ["circt"] = Encode(circt) };
    }
}

public sealed partial class CSharpHlsCompileService
{
    public static Task<Dictionary<string, byte[]>> CaptureElasticCoreCirctPairAsync(
        string planPath, string planSha256, string expectationsPath, string expectationsSha256,
        string hostProfilePath, string hostProfileSha256, IHardwareToolBridge approvedBridge,
        CancellationToken token = default)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["--elastic-core-pair-plan"] = planPath, ["--elastic-core-pair-plan-sha256"] = planSha256,
            ["--elastic-core-pair-expectations"] = expectationsPath,
            ["--elastic-core-pair-expectations-sha256"] = expectationsSha256,
            ["--elastic-core-pair-host"] = hostProfilePath, ["--elastic-core-pair-host-sha256"] = hostProfileSha256
        };
        return ElasticCoreCirctCapture.CaptureAsync(options, approvedBridge, token);
    }
}
