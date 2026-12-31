using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Raw bounded RTL observation. The independent ladder retains qualification authority.</summary>
public sealed record CpuWindowRtlVariantObservation(ExternalSimulationStatus Status, string DiagnosticCode,
    string? Reason, ExternalSimulationObservation? ToolObservation, ImmutableArray<CpuWindowFrame> Retirements);

public sealed record CpuWindowRtlPairObservation(CpuWindowCheckpointHandle Checkpoint,
    CpuWindowRtlVariantObservation Dedicated, CpuWindowRtlVariantObservation Shared)
{
    public bool BothMatched => Dedicated.Status == ExternalSimulationStatus.Matched &&
        Shared.Status == ExternalSimulationStatus.Matched;
}

public sealed partial class CSharpHlsCompileService
{
    /// <summary>Observe both retained controllers through the approved external simulation transport.</summary>
    public static Task<CpuWindowRtlPairObservation> CompareRetainedCpuWindowRtlAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        IExternalSimulationProvider provider, ExternalSimulationRequest dedicatedRequest,
        ExternalSimulationRequest sharedRequest, CancellationToken token = default) =>
        CompareRetainedCpuWindowRtlCoreAsync(store, manifestSha256, expected, provider,
            dedicatedRequest, sharedRequest, stageRetainedInputs: false, token);

    /// <summary>Observe exact retained source and RTL through the host's approved ToolBridge.
    /// The caller supplies both independently approved scenario hashes, tool pins and writable Linux workspaces.
    /// SourcePath and RtlPath must be empty; these files are created from the reopened checkpoint.
    /// </summary>
    public static Task<CpuWindowRtlPairObservation> CompareRetainedCpuWindowRtlFromCheckpointAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        IHardwareToolBridge approvedBridge, ExternalSimulationRequest dedicatedRequest,
        ExternalSimulationRequest sharedRequest, TimeSpan? commandTimeout = null,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        ArgumentNullException.ThrowIfNull(dedicatedRequest);
        ArgumentNullException.ThrowIfNull(sharedRequest);
        token.ThrowIfCancellationRequested();
        TimeSpan timeout = commandTimeout ?? TimeSpan.FromSeconds(20);
        if (timeout < TimeSpan.FromMilliseconds(100) || timeout > TimeSpan.FromMinutes(5) ||
            dedicatedRequest.Iverilog is not { ToolId: "iverilog" } iverilog ||
            dedicatedRequest.Vvp is not { ToolId: "vvp" } vvp ||
            !ExternalSimulationDigests.IsSha256(iverilog.BinarySha256) ||
            !ExternalSimulationDigests.IsSha256(vvp.BinarySha256))
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-TOOL", "Expected finite approved tool budget and both executable pins.");
        var binaryPins = ImmutableDictionary<string, string>.Empty
            .Add("iverilog", iverilog.BinarySha256).Add("vvp", vvp.BinarySha256);
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(approvedBridge, binaryPins), timeout);
        return CompareRetainedCpuWindowRtlCoreAsync(store, manifestSha256, expected, provider,
            dedicatedRequest, sharedRequest, stageRetainedInputs: true, token);
    }

    private static async Task<CpuWindowRtlPairObservation> CompareRetainedCpuWindowRtlCoreAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        IExternalSimulationProvider provider, ExternalSimulationRequest dedicatedRequest,
        ExternalSimulationRequest sharedRequest, bool stageRetainedInputs, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(dedicatedRequest);
        ArgumentNullException.ThrowIfNull(sharedRequest);
        token.ThrowIfCancellationRequested();
        var checkpoint = OpenScheduledCpuWindowCheckpoint(store, manifestSha256, expected, token);
        byte[] image = checkpoint.InitialImage.ToArray();
        string source = Convert.ToHexStringLower(SHA256.HashData(checkpoint.StepSource.AsSpan()));
        (ExternalSimulationScenario Scenario, bool HoldWrite) SelectScenario(CpuWindowPlan plan, string expectedPlan)
        {
            var baseline = CpuWindowRtlScenario.Build(plan, image, expected.ExpectationSha256, token);
            if (ExternalSimulationDigests.PlanSha256(baseline) == expectedPlan)
                return (baseline, false);
            var withHold = CpuWindowRtlScenario.Build(plan, image, expected.ExpectationSha256, true, token);
            if (ExternalSimulationDigests.PlanSha256(withHold) != expectedPlan)
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "No supported CPU scenario matches the independent plan pin.");
            return (withHold, true);
        }

        var firstScenario = SelectScenario(checkpoint.Dedicated.Plan, dedicatedRequest.TestPlanDigest);
        var secondScenario = SelectScenario(checkpoint.Shared.Plan, sharedRequest.TestPlanDigest);
        if (firstScenario.HoldWrite != secondScenario.HoldWrite)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PAIR", "CPU variants require the same pending-write hold policy.");

        ExternalSimulationRequest Prepare(ExternalSimulationRequest request, ExternalSimulationScenario scenario,
            CpuWindowVariantPins side)
        {
            // The approved request supplies digests independently. Never replace
            // an absent or different plan pin with a digest obtained from the graph.
            if (request.SourceSha256 != source || request.RtlSetDigest != side.RtlSha256 ||
                request.TopModule != "cw_cpu_window" ||
                request.TestPlanDigest != ExternalSimulationDigests.PlanSha256(scenario) ||
                request.TimingContractDigest != ExternalSimulationDigests.ClockSha256(scenario) ||
                request.RequestedWaveformFormats is not { Count: 0 } ||
                request.Iverilog is not { ToolId: "iverilog" } iverilog ||
                request.Vvp is not { ToolId: "vvp" } vvp ||
                !ExternalSimulationDigests.IsSha256(iverilog.BinarySha256) ||
                !ExternalSimulationDigests.IsSha256(vvp.BinarySha256) ||
                !ExternalSimulationDigests.IsSha256(iverilog.VersionTranscriptSha256) ||
                !ExternalSimulationDigests.IsSha256(vvp.VersionTranscriptSha256) ||
                string.IsNullOrWhiteSpace(iverilog.ExactVersion) || string.IsNullOrWhiteSpace(vvp.ExactVersion) ||
                request.Scenario is { } supplied &&
                (ExternalSimulationDigests.PlanSha256(supplied) != request.TestPlanDigest ||
                    ExternalSimulationDigests.ClockSha256(supplied) != request.TimingContractDigest))
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS",
                    "Expected separately approved CPU scenario, clock, source, RTL and tool pins.");
            return request with
            {
                Scenario = scenario,
                RequestedWaveformFormats = ImmutableArray<string>.Empty
            };
        }

        // Check both requests before invoking either external tool. A/B must use
        // the same approved tool binaries/version and distinct retained RTL files.
        var first = Prepare(dedicatedRequest, firstScenario.Scenario, expected.Dedicated);
        var second = Prepare(sharedRequest, secondScenario.Scenario, expected.Shared);
        if (first.Iverilog != second.Iverilog || first.Vvp != second.Vvp)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PAIR", "CPU variants require the same approved simulator.");
        if (stageRetainedInputs)
        {
            CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
            (first, second) = CpuWindowRtlInputStage.Stage(checkpoint, first, second, token);
            CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        }
        if (first.RtlPath == second.RtlPath)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PAIR", "CPU variants require the same approved simulator and distinct RTL files.");

        async Task<CpuWindowRtlVariantObservation> Observe(CpuWindowPlan plan, ExternalSimulationRequest request)
        {
            token.ThrowIfCancellationRequested();
            CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
            ExternalSimulationObservation? raw = null;
            try
            {
                raw = await provider.SimulateAsync(request, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (raw is null)
                    return new(ExternalSimulationStatus.Blocked, "FG-CPU-WINDOW-RTL-OUTPUT",
                        "The simulator supplied no observation.", null, []);
                if (raw.Status != ExternalSimulationStatus.Matched)
                    return new(raw.Status == ExternalSimulationStatus.Mismatched
                            ? ExternalSimulationStatus.Mismatched : ExternalSimulationStatus.Blocked,
                        raw.DiagnosticCode, raw.FailureReason, raw, []);
                var retirements = CpuWindowRtlTraceReader.Read(plan, image, request, raw, firstScenario.HoldWrite, token);
                if (CpuWindowPlan.ExpectationDigest(expected.AttemptId, retirements) != expected.ExpectationSha256)
                    throw new VerificationRefusal("FG-CPU-WINDOW-RTL-TRACE", "The actual retirement stream differs from the independent expectation.");
                return new(ExternalSimulationStatus.Matched, "FG-CPU-WINDOW-RTL-OBSERVED",
                    null, raw, retirements);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (VerificationRefusal refusal)
            {
                return new(ExternalSimulationStatus.Blocked, refusal.Code, refusal.Message, raw, []);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or
                InvalidOperationException or NotSupportedException or TimeoutException)
            {
                return new(ExternalSimulationStatus.Blocked, "FG-CPU-WINDOW-RTL-TRANSPORT", ex.Message, raw, []);
            }
        }

        var a = await Observe(checkpoint.Dedicated.Plan, first).ConfigureAwait(false);
        var b = await Observe(checkpoint.Shared.Plan, second).ConfigureAwait(false);
        CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        return new(checkpoint.Handle, a, b);
    }
}
