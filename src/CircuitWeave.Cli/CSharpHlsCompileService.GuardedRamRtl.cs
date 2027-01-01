using System.Text.Json;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    /// <summary>
    /// Execute both approved RAM plans on Linux. The host stages immutable
    /// vectors.json and candidate.sv for each side before calling this method.
    /// Returned observation bytes can be independently pinned for cold inspection.
    /// </summary>
    public static async Task<(byte[] SharedCapture, byte[] SeparateCapture)> CaptureGuardedRamRtlAsync(
        string planPath, string planSha256, string vectorsPath, string vectorsSha256,
        string hostProfilePath, string hostProfileSha256, IHardwareToolBridge approvedBridge,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("FG14-GUARDED-RTL: Execution requires the approved Linux host.");

        var pair = GuardedRamRtlInspectCommand.Prepare(planPath, planSha256, vectorsPath, vectorsSha256,
            hostProfilePath, hostProfileSha256, token);
        var sharedRequest = pair.Shared.Request;
        var separateRequest = pair.Separate.Request;
        foreach (var request in new[] { sharedRequest, separateRequest })
        {
            // Validate both staged sides before starting either simulator.
            _ = CpuWindowInspectCommand.ReadPinnedJson(request.SourcePath, request.SourceSha256,
                GuardedRamTrace.MaximumBytes, token);
            _ = CpuWindowInspectCommand.ReadPinnedJson(request.RtlPath, request.RtlSetDigest,
                GuardedRamRtlInspectCommand.MaximumRtlBytes, token);
        }

        var pins = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["iverilog"] = pair.Host.Iverilog.BinarySha256,
            ["vvp"] = pair.Host.Vvp.BinarySha256
        };
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(approvedBridge, pins));
        var shared = await provider.SimulateAsync(sharedRequest, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // Reject failed or mismatched first observations before invoking the second run.
        _ = ClockedParityObservation.ReplaySingle(sharedRequest, shared, pair.Host.IverilogPath, pair.Host.VvpPath);
        var separate = await provider.SimulateAsync(separateRequest, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        _ = GuardedRamRtlInspectCommand.ValidateCaptures(pair, shared, separate, token);
        return (Encode(shared), Encode(separate));

        byte[] Encode(ExternalSimulationObservation observation)
        {
            token.ThrowIfCancellationRequested();
            using var stream = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumCaptureBytes, token);
            JsonSerializer.Serialize(stream, observation, JsonSerializerOptions.Web);
            return stream.ToArray();
        }
    }
}
