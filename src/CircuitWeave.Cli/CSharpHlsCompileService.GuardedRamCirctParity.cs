using System.Text.Json;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    /// <summary>Capture four approved guarded RAM implementations against the pinned return/valid oracle.</summary>
    public static async Task<Dictionary<string, byte[]>> CaptureGuardedRamCirctParityAsync(
        string planPath, string planSha256, string vectorsPath, string vectorsSha256,
        string hostProfilePath, string hostProfileSha256, string reportPath, string reportSha256,
        string pairPinsPath, string pairPinsSha256, string svExportPath, string svExportSha256,
        IHardwareToolBridge approvedBridge, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        token.ThrowIfCancellationRequested();
        var prepared = GuardedRamCirctParityCommand.Prepare(planPath, planSha256, vectorsPath, vectorsSha256,
            hostProfilePath, hostProfileSha256, reportPath, reportSha256, pairPinsPath, pairPinsSha256,
            svExportPath, svExportSha256, token);
        return await CaptureGuardedRamPreparedParityAsync(prepared, approvedBridge, token).ConfigureAwait(false);
    }

    /// <summary>Capture four approved guarded RAM implementations with registered write observations.</summary>
    public static Task<Dictionary<string, byte[]>> CaptureGuardedRamCirctProbeParityAsync(
        string planPath, string planSha256, string vectorsPath, string vectorsSha256,
        string hostProfilePath, string hostProfileSha256, string reportPath, string reportSha256,
        string pairPinsPath, string pairPinsSha256, string svExportPath, string svExportSha256,
        string probePath, string probeSha256, string requestPath, string requestSha256,
        string firtoolPath, string firtoolWorkspace, IHardwareToolBridge approvedBridge,
        CancellationToken token = default) =>
        CaptureGuardedRamCirctProbeParityAsync(planPath, planSha256, vectorsPath, vectorsSha256,
            hostProfilePath, hostProfileSha256, reportPath, reportSha256, pairPinsPath, pairPinsSha256,
            svExportPath, svExportSha256, probePath, probeSha256, requestPath, requestSha256,
            firtoolPath, firtoolWorkspace, approvedBridge, null, null, token);

    /// <summary>Capture the probe with an independently pinned physical timing receipt.</summary>
    public static Task<Dictionary<string, byte[]>> CaptureGuardedRamCirctProbeParityAsync(
        string planPath, string planSha256, string vectorsPath, string vectorsSha256,
        string hostProfilePath, string hostProfileSha256, string reportPath, string reportSha256,
        string pairPinsPath, string pairPinsSha256, string svExportPath, string svExportSha256,
        string probePath, string probeSha256, string requestPath, string requestSha256,
        string firtoolPath, string firtoolWorkspace, IHardwareToolBridge approvedBridge,
        string? probeTimingPath, string? probeTimingSha256, CancellationToken token = default)
        => CaptureGuardedRamCirctProbeParityAsync(planPath, planSha256, vectorsPath, vectorsSha256,
            hostProfilePath, hostProfileSha256, reportPath, reportSha256, pairPinsPath, pairPinsSha256,
            svExportPath, svExportSha256, probePath, probeSha256, requestPath, requestSha256,
            firtoolPath, firtoolWorkspace, approvedBridge, probeTimingPath, probeTimingSha256, false, token);

    /// <summary>Optionally retains the pinned raw VCD for each side under keys ending in .vcd.</summary>
    public static async Task<Dictionary<string, byte[]>> CaptureGuardedRamCirctProbeParityAsync(
        string planPath, string planSha256, string vectorsPath, string vectorsSha256,
        string hostProfilePath, string hostProfileSha256, string reportPath, string reportSha256,
        string pairPinsPath, string pairPinsSha256, string svExportPath, string svExportSha256,
        string probePath, string probeSha256, string requestPath, string requestSha256,
        string firtoolPath, string firtoolWorkspace, IHardwareToolBridge approvedBridge,
        string? probeTimingPath, string? probeTimingSha256, bool captureVcd, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        token.ThrowIfCancellationRequested();
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["--plan"] = planPath, ["--plan-sha256"] = planSha256,
            ["--vectors"] = vectorsPath, ["--vectors-sha256"] = vectorsSha256,
            ["--host-profile"] = hostProfilePath, ["--host-profile-sha256"] = hostProfileSha256,
            ["--report"] = reportPath, ["--report-sha256"] = reportSha256,
            ["--pair-pins"] = pairPinsPath, ["--pair-pins-sha256"] = pairPinsSha256,
            ["--sv-export"] = svExportPath, ["--sv-export-sha256"] = svExportSha256,
            ["--probe"] = probePath, ["--probe-sha256"] = probeSha256,
            ["--request"] = requestPath, ["--request-sha256"] = requestSha256,
            ["--clocked-firtool"] = firtoolPath, ["--workspace"] = firtoolWorkspace
        };
        if ((probeTimingPath is null) != (probeTimingSha256 is null))
            throw new InvalidDataException("The probe timing path and SHA-256 must be supplied together.");
        if (probeTimingPath is not null)
        {
            options["--probe-timing"] = probeTimingPath;
            options["--probe-timing-sha256"] = probeTimingSha256!;
        }
        if (captureVcd) options["--probe-vcd"] = "true";
        var prepared = GuardedRamCirctParityCommand.PrepareProbe(options, token);
        return await CaptureGuardedRamPreparedParityAsync(prepared, approvedBridge, token).ConfigureAwait(false);
    }

    private static async Task<Dictionary<string, byte[]>> CaptureGuardedRamPreparedParityAsync(
        GuardedRamCirctParityCommand.Prepared prepared, IHardwareToolBridge approvedBridge, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var host = prepared.Host;
        ClockedParityReceipt.RequireTool(host.Iverilog, "iverilog");
        ClockedParityReceipt.RequireTool(host.Vvp, "vvp");
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("FG14-RAM-CIRCT: Approved Linux host required.");

        string[] names = ["shared", "separate", "shared-circt", "separate-circt"];
        // Check all four pre-staged inputs before invoking any external tool. The provider
        // repeats its pinned-file checks around execution.
        foreach (string name in names)
        {
            var request = prepared.Requests[name];
            _ = CpuWindowInspectCommand.ReadPinnedJson(request.SourcePath, request.SourceSha256, 8 * 1024 * 1024, token);
            _ = CpuWindowInspectCommand.ReadPinnedJson(request.RtlPath, request.RtlSetDigest, 8 * 1024 * 1024, token);
        }

        var pins = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["iverilog"] = host.Iverilog.BinarySha256,
            ["vvp"] = host.Vvp.BinarySha256
        };
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(approvedBridge, pins));
        var captures = new Dictionary<string, ExternalSimulationObservation>(StringComparer.Ordinal);
        foreach (string name in names)
        {
            token.ThrowIfCancellationRequested();
            var request = prepared.Requests[name];
            var capture = await provider.SimulateAsync(request, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            _ = ClockedParityObservation.ReplaySingle(request, capture, host.IverilogPath, host.VvpPath);
            captures.Add(name, capture);
        }
        _ = GuardedRamCirctParityCommand.ValidateCaptures(prepared, captures, token);
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string name in names)
        {
            using var buffer = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumCaptureBytes, token);
            JsonSerializer.Serialize(buffer, captures[name], ClockedParityCommand.Strict);
            result.Add(name, buffer.ToArray());
            if (prepared.Requests[name].RequestedWaveformFormats is ["vcd"])
            {
                var capture = captures[name];
                result.Add(name + ".vcd", CpuWindowInspectCommand.ReadPinnedJson(
                    capture.ArtifactDirectory! + "/trace.vcd", capture.WaveformSha256!, 4 * 1024 * 1024, token));
            }
        }
        token.ThrowIfCancellationRequested();
        return result;
    }
}
