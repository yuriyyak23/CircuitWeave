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
}
