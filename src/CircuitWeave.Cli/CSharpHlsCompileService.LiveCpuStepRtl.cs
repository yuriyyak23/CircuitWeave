using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Host execution of the independently pinned live Step EXT03 plan.</summary>
public sealed partial class CSharpHlsCompileService
{
    /// <summary>
    /// Execute on the approved isolated Linux bridge. The host stages the exact
    /// Step source and native SV in its approved directory and pins the returned
    /// capture bytes for cold inspection.
    /// </summary>
    public static async Task<byte[]> CaptureLiveCpuStepRtlAsync(string requestPath, string requestSha256,
        string cpuInputPath, string cpuInputSha256, string hostProfilePath, string hostProfileSha256,
        IHardwareToolBridge approvedBridge, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("T29-LIVE-STEP-RTL: Execution requires the approved Linux host.");

        var prepared = CpuLiveStepInspectCommand.Prepare(requestPath, requestSha256, cpuInputPath, cpuInputSha256,
            hostProfilePath, hostProfileSha256, token);
        var host = prepared.Host;
        var binaryPins = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["iverilog"] = host.Iverilog.BinarySha256,
            ["vvp"] = host.Vvp.BinarySha256
        };
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(approvedBridge, binaryPins));
        var observation = await provider.SimulateAsync(prepared.Simulation, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (observation.Status == ExternalSimulationStatus.Blocked)
            throw new InvalidDataException("T29-LIVE-STEP-RTL: " + observation.DiagnosticCode);
        int edges = ClockedParityObservation.ReplaySingle(prepared.Simulation, observation, host.IverilogPath, host.VvpPath);
        if (edges != prepared.Plan.EdgeCount)
            throw new InvalidDataException("T29-LIVE-STEP-RTL: Observed edge count differs from the approved plan.");
        return CpuLiveStepInspectCommand.Encode(observation, hostProfileSha256, token);
    }
}
