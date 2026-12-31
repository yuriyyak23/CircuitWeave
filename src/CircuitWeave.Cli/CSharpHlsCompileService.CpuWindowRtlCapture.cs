using System.Collections.Immutable;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Exact transfer bytes for the raw paired observation and its local replay result.</summary>
public sealed record CpuWindowRtlCaptureExport(CpuWindowRtlPairObservation Result,
    ImmutableArray<byte> CaptureJson, string CaptureSha256);

public sealed partial class CSharpHlsCompileService
{
    /// <summary>
    /// Run both retained candidates through the approved host bridge and prepare the pinned
    /// capture consumed by inspect-cpu-rtl. The returned bytes are ready for Host custody.
    /// </summary>
    public static async Task<CpuWindowRtlCaptureExport> CaptureRetainedCpuWindowRtlAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        IHardwareToolBridge approvedBridge, ExternalSimulationRequest dedicatedRequest,
        ExternalSimulationRequest sharedRequest, TimeSpan? commandTimeout = null,
        CancellationToken token = default)
    {
        var result = await CompareRetainedCpuWindowRtlFromCheckpointAsync(store, manifestSha256, expected,
            approvedBridge, dedicatedRequest, sharedRequest, commandTimeout, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();

        CpuWindowRtlCapturedVariant Capture(CpuWindowVariantPins side, ExternalSimulationRequest request,
            CpuWindowRtlVariantObservation variant)
        {
            if (variant.ToolObservation is not { } raw ||
                raw.Status == ExternalSimulationStatus.Matched && variant.Status != ExternalSimulationStatus.Matched)
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", variant.Reason ??
                    "Both variants require a complete raw observation that can be transferred.");
            return new(side.Invocation, request with
            {
                Scenario = null,
                SourcePath = "",
                RtlPath = "",
                RequestedWaveformFormats = ImmutableArray<string>.Empty
            }, FreezeCapturedObservation(raw));
        }

        CpuWindowCheckpointHandle checkpoint = result.Checkpoint;
        var capture = new CpuWindowRtlCapture(checkpoint.Pins.AttemptId, checkpoint.ManifestSha256,
            Capture(checkpoint.Pins.Dedicated, dedicatedRequest, result.Dedicated),
            Capture(checkpoint.Pins.Shared, sharedRequest, result.Shared));
        if (capture.Dedicated.Observation.ArtifactDirectory is { } run &&
            run == capture.Shared.Observation.ArtifactDirectory)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", "Dedicated and shared traces require distinct run directories.");

        CpuWindowCheckpointStore.Recheck(store, checkpoint.ManifestSha256, token);
        byte[] bytes = CpuWindowRtlCaptureCodec.Encode(capture, token);
        string digest = ExternalSimulationDigests.Sha256(bytes);
        var export = new CpuWindowRtlCaptureExport(result, ImmutableArray.CreateRange(bytes), digest);
        CpuWindowCheckpointStore.Recheck(store, checkpoint.ManifestSha256, token);
        token.ThrowIfCancellationRequested();
        return export;
    }
}

