using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private sealed record DualCapturePlan(string Schema, string Status, Guid Invocation,
        string ExportSha256, string TraceSha256, string ExpectationsSha256, string VectorsSha256,
        string RtlSha256, byte[] RtlBase64, string TopModule, string PlanSha256, string ClockSha256,
        string HarnessSha256, string DriverSha256, string ClockContractText,
        ExternalClockedPairContract ClockedPair, ExternalSimulationPort[] Ports, int VectorCount,
        int RisingEdges, int PreEdgeSamples, int ResetWarmupSamples, string Publication, string Qualification);

    /// <summary>Execute the pinned candidate plan using an explicitly approved isolated Linux bridge.</summary>
    public static async Task<byte[]> CaptureDualElasticRtlAsync(string planPath, string planSha256,
        string vectorsPath, string vectorsSha256, string hostProfilePath, string hostProfileSha256,
        IHardwareToolBridge approvedBridge, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("FG08/09-EXT03: An approved Linux host is required.");
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("FG08/09-EXT03: " + reason);
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        byte[] Read(string path, string pin, int limit) => CpuWindowInspectCommand.ReadPinnedJson(path, pin, limit, token);
        byte[] planBytes = Read(planPath, planSha256, CSharpHlsProducerReceiptContractV1.MaximumBytes - 2);
        byte[] vectorBytes = Read(vectorsPath, vectorsSha256, 8 * 1024 * 1024);
        var host = DecodeDualExt03<DualHost>(Read(hostProfilePath, hostProfileSha256, 16 * 1024), token);
        var plan = DecodeDualExt03<DualCapturePlan>(planBytes, token);
        var vectors = DecodeDualExt03<DualVectors>(vectorBytes, token);
        Require(plan.Schema == "cw.dual-elastic-ext03-plan/v1" && plan.Status == "CandidateOnly" &&
            plan.Publication == "NotRun" && plan.Qualification == "NotRun" && plan.Invocation != Guid.Empty &&
            new[] { plan.ExportSha256, plan.TraceSha256, plan.ExpectationsSha256, plan.VectorsSha256,
                plan.RtlSha256, plan.PlanSha256, plan.ClockSha256, plan.HarnessSha256, plan.DriverSha256 }
                .All(ExternalSimulationDigests.IsSha256) &&
            plan.VectorsSha256 == vectorsSha256 && vectors.Schema == "cw.dual-elastic-vectors/v1" &&
            vectors.TraceSha256 == plan.TraceSha256 && plan.RtlBase64 is { Length: > 0 and <= 8388608 } &&
            Hash(plan.RtlBase64) == plan.RtlSha256 && plan.ClockedPair is { PreEdgeHandshake: true } &&
            plan.Ports is { Length: >= 4 and <= 64 } && !vectors.Vectors.IsDefault &&
            plan.VectorCount == vectors.Vectors.Length && plan.RisingEdges is >= 5 and <= 4096 &&
            plan.VectorCount == 2 * plan.RisingEdges - 1 && plan.PreEdgeSamples == plan.RisingEdges - 1 &&
            plan.ResetWarmupSamples == 1, "Prepared plan identity or bounds differ.");

        var scenario = new ExternalSimulationScenario(plan.Ports, vectors.Vectors, true, plan.ClockContractText)
        { ClockedPair = plan.ClockedPair };
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(plan.TopModule, scenario);
        RequireDualExt03Boundary(scenario, token);
        Require(plan.ClockContractText == ExternalSimulationDigests.ClockedPairContractText(plan.ClockedPair) &&
            ExternalSimulationDigests.PlanSha256(scenario) == plan.PlanSha256 &&
            ExternalSimulationDigests.ClockSha256(scenario) == plan.ClockSha256 &&
            artifacts.HarnessSha256 == plan.HarnessSha256 && artifacts.DriverSha256 == plan.DriverSha256 &&
            System.Text.Encoding.UTF8.GetByteCount(ExternalSimulationDigests.Plan(scenario)) <= 32 * 1024 * 1024,
            "Prepared plan, clock or harness differs.");
        var request = BindDualExt03Host(host, plan.TopModule, scenario, plan.RtlSha256, vectorsSha256);
        token.ThrowIfCancellationRequested();
        HardwareBuildSessionFactory.RequireCanonicalDirectory(host.WorkingDirectory);
        Require(Directory.Exists(host.WorkingDirectory), "Approved working directory does not exist.");
        // Host custody supplies these exact files. The provider rehashes them again
        // before and after tool execution; this API never mutates the staged inputs.
        byte[] stagedVectors = Read(request.SourcePath, vectorsSha256, 8 * 1024 * 1024);
        byte[] stagedRtl = Read(request.RtlPath, plan.RtlSha256, 8 * 1024 * 1024);
        Require(stagedVectors.AsSpan().SequenceEqual(vectorBytes) && stagedRtl.AsSpan().SequenceEqual(plan.RtlBase64),
            "Host staged bytes differ from the prepared inputs.");
        var pins = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["iverilog"] = host.Iverilog.BinarySha256,
            ["vvp"] = host.Vvp.BinarySha256
        };
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(approvedBridge, pins));
        var observation = await provider.SimulateAsync(request, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        int edges = ClockedParityObservation.ReplaySingle(request, observation, host.IverilogPath, host.VvpPath);
        Require(edges == plan.RisingEdges, "Observed edge count differs from the prepared plan.");
        byte[] result = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(observation, DualExt03Json);
        Require(result.Length <= 32 * 1024 * 1024, "Capture exceeds its byte budget.");
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static void RequireDualExt03Boundary(ExternalSimulationScenario scenario, CancellationToken token)
    {
        static void Require(bool ok, int edge, string reason)
        {
            if (!ok) throw new InvalidDataException($"FG-08/09-EXT03: Host boundary at edge {edge}: {reason}");
        }

        var clockedPair = scenario.ClockedPair!;
        string reset = clockedPair.ResetPort;
        string[] inputValid = ["w0_in_valid", "w1_in_valid"];
        string[] inputReady = ["w0_in_ready", "w1_in_ready"];
        var workerInputs = Enumerable.Range(0, 2).Select(worker => scenario.Ports
            .Where(port => port.Direction == ExternalSimulationDirection.Input &&
                port.Name != clockedPair.ClockPort && port.Name != reset &&
                port.Name.StartsWith($"w{worker}_", StringComparison.Ordinal))
            .Select(port => port.Name).ToArray()).ToArray();
        var slot = scenario.Ports.Where(port => port.Direction == ExternalSimulationDirection.Output &&
            port.Name != "out_valid" && !inputReady.Contains(port.Name, StringComparer.Ordinal)).ToArray();
        bool BitPort(string name, ExternalSimulationDirection direction) => scenario.Ports.Any(port =>
            port.Name == name && port.Width == 1 && port.Direction == direction);
        Require(inputValid.All(name => BitPort(name, ExternalSimulationDirection.Input)) &&
            inputReady.All(name => BitPort(name, ExternalSimulationDirection.Output)) &&
            BitPort("out_ready", ExternalSimulationDirection.Input) &&
            BitPort("out_valid", ExternalSimulationDirection.Output) &&
            BitPort("out_worker", ExternalSimulationDirection.Output), 0, "Missing dual ready/valid or tag ports.");

        int[] outstanding = new int[2];
        bool[] stalled = new bool[2];
        ExternalSimulationVector previousPre = scenario.Vectors[0];
        ExternalSimulationVector previousPost = previousPre;
        for (int edge = 0; edge <= scenario.Vectors.Count / 2; edge++)
        {
            token.ThrowIfCancellationRequested();
            var pre = scenario.Vectors[edge == 0 ? 0 : 2 * edge - 1];
            var post = scenario.Vectors[2 * edge];
            bool resetting = pre.Inputs[reset] == "1";
            Require(edge != 0 || resetting, edge, "Expected reset on the warmup edge.");
            Require(slot.All(port => pre.ExpectedOutputs[port.Name] == previousPost.ExpectedOutputs[port.Name]),
                edge, "Shared tag or data changed before the rising edge.");
            if (resetting)
            {
                Require(inputReady.All(name => pre.ExpectedOutputs[name] == "0" && post.ExpectedOutputs[name] == "0") &&
                    pre.ExpectedOutputs["out_valid"] == "0" && post.ExpectedOutputs["out_valid"] == "0" &&
                    slot.All(port => post.ExpectedOutputs[port.Name].All(bit => bit == '0')),
                    edge, "Reset must mask ready/valid and clear the shared slot after the edge.");
                Array.Clear(outstanding);
                Array.Clear(stalled);
            }
            else
            {
                bool valid = pre.ExpectedOutputs["out_valid"] == "1";
                bool ready = pre.Inputs["out_ready"] == "1";
                bool postValid = post.ExpectedOutputs["out_valid"] == "1";
                Require(pre.ExpectedOutputs["out_valid"] == previousPost.ExpectedOutputs["out_valid"],
                    edge, "Shared valid changed before the rising edge.");
                if (valid && ready)
                {
                    int worker = pre.ExpectedOutputs["out_worker"] == "1" ? 1 : 0;
                    Require(outstanding[worker] > 0, edge, "Worker retired without a prior accepted input.");
                    outstanding[worker]--;
                }
                if (valid && !ready) Require(postValid, edge, "Shared valid was lost while stalled.");
                if (valid && !ready || !postValid)
                    Require(slot.All(port => post.ExpectedOutputs[port.Name] == pre.ExpectedOutputs[port.Name]),
                        edge, "Shared slot changed without permission to replace it.");

                // The slot loads a pre-edge worker tail. Inputs accepted on this
                // edge have not reached that tail, even with no output buffers.
                if (postValid)
                {
                    int worker = post.ExpectedOutputs["out_worker"] == "1" ? 1 : 0;
                    Require(outstanding[worker] > 0, edge,
                        $"Shared slot names worker {worker} without a previously accepted, unretired input.");
                }

                for (int worker = 0; worker < 2; worker++)
                {
                    if (stalled[worker])
                        Require(workerInputs[worker].All(name => pre.Inputs[name] == previousPre.Inputs[name]),
                            edge, $"Worker {worker} changed a stalled input.");
                    bool offered = pre.Inputs[inputValid[worker]] == "1";
                    bool accepted = pre.ExpectedOutputs[inputReady[worker]] == "1";
                    stalled[worker] = offered && !accepted;
                    if (offered && accepted) outstanding[worker]++;
                }
            }
            previousPre = pre;
            previousPost = post;
        }
        Require(outstanding.All(count => count == 0) && stalled.All(held => !held), scenario.Vectors.Count / 2,
            "The two worker inputs and outstanding transfers must drain.");
    }
}
