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
    public bool MissingHighResponseProbe { get; init; }

    public bool BothMatched => !MissingHighResponseProbe && BothVectorsMatched;
    public bool BothFaultResponsesVerified => MissingHighResponseProbe && BothVectorsMatched;

    private bool BothVectorsMatched => Dedicated.Status == ExternalSimulationStatus.Matched &&
        Shared.Status == ExternalSimulationStatus.Matched;
}

/// <summary>One externally captured variant's request pins and raw simulation observation.</summary>
public sealed record CpuWindowRtlCapturedVariant(Guid CompilerInvocation,
    ExternalSimulationRequest Request, ExternalSimulationObservation Observation);

/// <summary>Raw paired EXT03 capture joined to an independently pinned CPU checkpoint.</summary>
public sealed record CpuWindowRtlCapture(Guid AttemptId, string ManifestSha256,
    CpuWindowRtlCapturedVariant Dedicated, CpuWindowRtlCapturedVariant Shared);

public sealed partial class CSharpHlsCompileService
{
    private enum CpuRtlProfile { StartOnly, FirstWrite, AllBoundaries, MissingHighResponse }

    /// <summary>Observe both retained controllers through the approved external simulation transport.</summary>
    public static Task<CpuWindowRtlPairObservation> CompareRetainedCpuWindowRtlAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        IExternalSimulationProvider provider, ExternalSimulationRequest dedicatedRequest,
        ExternalSimulationRequest sharedRequest, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return CompareRetainedCpuWindowRtlCoreAsync(store, manifestSha256, expected, provider,
            dedicatedRequest, sharedRequest, stageRetainedInputs: false, capture: null, token);
    }

    /// <summary>Reopen an external Linux capture against the pinned checkpoint using the same trace reader.</summary>
    public static Task<CpuWindowRtlPairObservation> InspectRetainedCpuWindowRtlAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        CpuWindowRtlCapture capture, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(capture);
        token.ThrowIfCancellationRequested();
        if (capture.AttemptId != expected.AttemptId || capture.ManifestSha256 != manifestSha256 ||
            capture.Dedicated is not { Request: { Scenario: null }, Observation: { } a } ||
            capture.Shared is not { Request: { Scenario: null }, Observation: { } b } ||
            capture.Dedicated.CompilerInvocation != expected.Dedicated?.Invocation ||
            capture.Shared.CompilerInvocation != expected.Shared?.Invocation ||
            a.ArtifactDirectory is not null && a.ArtifactDirectory == b.ArtifactDirectory)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", "Expected both compiler invocations and distinct runs for this retained CPU attempt.");
        capture = capture with
        {
            Dedicated = capture.Dedicated with { Observation = FreezeCapturedObservation(a) },
            Shared = capture.Shared with { Observation = FreezeCapturedObservation(b) }
        };
        return CompareRetainedCpuWindowRtlCoreAsync(store, manifestSha256, expected, null,
            capture.Dedicated.Request, capture.Shared.Request, stageRetainedInputs: false, capture, token);
    }

    private static ExternalSimulationObservation FreezeCapturedObservation(ExternalSimulationObservation observation)
    {
        if (observation.Steps is not { Count: <= 4 } || observation.Samples is not { Count: <= 32768 })
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", "The captured RTL trace exceeds its row budget.");
        var steps = observation.Steps.Take(5).Select(step =>
        {
            if (step?.Arguments is not { Count: <= 8 })
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", "The captured tool arguments exceed the approved profile.");
            var args = step.Arguments.Take(9).ToImmutableArray();
            if (args.Length != step.Arguments.Count || args.Length > 8)
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", "The captured tool arguments changed during import.");
            return step with { Arguments = args };
        }).ToImmutableArray();
        var samples = observation.Samples.Take(32769).ToImmutableArray();
        if (steps.Length != observation.Steps.Count || steps.Length > 4 ||
            samples.Length != observation.Samples.Count || samples.Length > 32768)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-CAPTURE", "The captured RTL trace changed during import.");
        return observation with { Steps = steps, Samples = samples };
    }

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
            dedicatedRequest, sharedRequest, stageRetainedInputs: true, capture: null, token);
    }

    private static async Task<CpuWindowRtlPairObservation> CompareRetainedCpuWindowRtlCoreAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        IExternalSimulationProvider? provider, ExternalSimulationRequest dedicatedRequest,
        ExternalSimulationRequest sharedRequest, bool stageRetainedInputs, CpuWindowRtlCapture? capture, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(dedicatedRequest);
        ArgumentNullException.ThrowIfNull(sharedRequest);
        token.ThrowIfCancellationRequested();
        var checkpoint = OpenScheduledCpuWindowCheckpoint(store, manifestSha256, expected, token);
        byte[] image = checkpoint.InitialImage.ToArray();
        string source = Convert.ToHexStringLower(SHA256.HashData(checkpoint.StepSource.AsSpan()));
        (ExternalSimulationScenario Scenario, CpuRtlProfile Profile) SelectScenario(CpuWindowPlan plan, string expectedPlan)
        {
            if (!ExternalSimulationDigests.IsSha256(expectedPlan))
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "Missing independent scenario digest.");
            var missing = CpuWindowRtlScenario.BuildWithMissingHighResponse(plan, image, expected.ExpectationSha256, token);
            if (ExternalSimulationDigests.PlanSha256(missing) == expectedPlan)
                return (missing, CpuRtlProfile.MissingHighResponse);
            var baseline = CpuWindowRtlScenario.Build(plan, image, expected.ExpectationSha256, token);
            if (ExternalSimulationDigests.PlanSha256(baseline) == expectedPlan)
                return (baseline, CpuRtlProfile.StartOnly);
            var withHold = CpuWindowRtlScenario.Build(plan, image, expected.ExpectationSha256, true, token);
            if (ExternalSimulationDigests.PlanSha256(withHold) == expectedPlan)
                return (withHold, CpuRtlProfile.FirstWrite);
            var boundaries = CpuWindowRtlScenario.BuildWithBoundaryHolds(plan, image, expected.ExpectationSha256, token);
            if (ExternalSimulationDigests.PlanSha256(boundaries) != expectedPlan)
                throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PINS", "No supported CPU scenario matches the independent plan pin.");
            return (boundaries, CpuRtlProfile.AllBoundaries);
        }

        var firstScenario = SelectScenario(checkpoint.Dedicated.Plan, dedicatedRequest.TestPlanDigest);
        var secondScenario = SelectScenario(checkpoint.Shared.Plan, sharedRequest.TestPlanDigest);
        if (firstScenario.Profile != secondScenario.Profile)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PAIR", "CPU variants require the same pinned RTL scenario profile.");
        bool missingHighResponse = firstScenario.Profile == CpuRtlProfile.MissingHighResponse;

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
        if (capture is null && first.RtlPath == second.RtlPath)
            throw new VerificationRefusal("FG-CPU-WINDOW-RTL-PAIR", "CPU variants require the same approved simulator and distinct RTL files.");

        async Task<CpuWindowRtlVariantObservation> Observe(CpuWindowPlan plan, ExternalSimulationRequest request,
            ExternalSimulationObservation? captured)
        {
            token.ThrowIfCancellationRequested();
            CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
            ExternalSimulationObservation? raw = null;
            try
            {
                raw = captured ?? await provider!.SimulateAsync(request, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (raw is null)
                    return new(ExternalSimulationStatus.Blocked, "FG-CPU-WINDOW-RTL-OUTPUT",
                        "The simulator supplied no observation.", null, []);
                if (raw.Status != ExternalSimulationStatus.Matched)
                    return new(raw.Status == ExternalSimulationStatus.Mismatched
                            ? ExternalSimulationStatus.Mismatched : ExternalSimulationStatus.Blocked,
                        raw.DiagnosticCode, raw.FailureReason, raw, []);
                if (missingHighResponse)
                {
                    CpuWindowRtlTraceReader.ReadMissingHighResponse(plan, image, request, raw, token);
                    return new(ExternalSimulationStatus.Matched, "FG-CPU-WINDOW-RTL-FAULT-OBSERVED",
                        null, raw, []);
                }
                var retirements = firstScenario.Profile == CpuRtlProfile.AllBoundaries
                    ? CpuWindowRtlTraceReader.ReadWithBoundaryHolds(plan, image, request, raw, token)
                    : CpuWindowRtlTraceReader.Read(plan, image, request, raw,
                        firstScenario.Profile == CpuRtlProfile.FirstWrite, token);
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

        var a = await Observe(checkpoint.Dedicated.Plan, first, capture?.Dedicated.Observation).ConfigureAwait(false);
        var b = await Observe(checkpoint.Shared.Plan, second, capture?.Shared.Observation).ConfigureAwait(false);
        CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        return new(checkpoint.Handle, a, b) { MissingHighResponseProbe = missingHighResponse };
    }
}
