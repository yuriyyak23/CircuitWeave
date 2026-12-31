using System.Collections.Immutable;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    /// <summary>Compile the admitted normal Step to an external byte bus and observe its issued HWIR.</summary>
    public static async Task<(CompilationResult<ClockedCompilationOutcome> Compilation,
        ScheduledStepCandidate Scheduled, PinnedStaObservation Observation,
        AdmittedStepAttemptResult Attempt)> CompileAdmittedStepBusAsync(
        BoundedRoslynHardwareFrontend frontend, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HwToolchainIdentity toolchain,
        string requestSha256, string snapshotSha256, Guid attemptId,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBir, ReadOnlyMemory<byte> source,
        ReadOnlyMemory<byte> effectMap, StepMemorySemanticReaderPins pins, PinnedStaOracleResult expectation,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (expectation is null || expectation.AttemptId != attemptId || attemptId == Guid.Empty ||
            expectation.SourceSha256 is null || expectation.EffectMapSha256 is null)
            throw new VerificationRefusal("FG-STA-BUS-PINS", "The bus expectation requires the admitted attempt and source pins.");

        var validation = frontend.ExtractPinnedStepBus(attemptId, step, processOp, sta,
            expectation.ProgramCounter, expectation.Accumulator, memory, canonicalBir, source, effectMap, pins,
            memoryTiming, issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds,
            memoryDelayPicoseconds, address, nextPc, units, toolchain, out var scheduled, out var attempt, token);
        if (!validation.Accepted || scheduled is null || attempt?.Artifacts is not { } artifacts)
            throw new VerificationRefusal("FG-STA-BUS-ADMISSION", validation.Diagnostics.FirstOrDefault()?.Message ??
                "Missing admitted Step or resource calendar.");

        var admission = AdmittedStepOracleBridge.Compare(attemptId, attempt, token);
        if (!admission.Matched)
            throw new VerificationRefusal(admission.RefusalCode ?? "FG-STA-BUS-ORACLE",
                admission.RefusalReason ?? "Step and the artifact-bound STA oracle differ.");
        var match = AdmittedStepOracleBridge.Compare(expectation, attempt, token);
        if (!match.Matched)
            throw new VerificationRefusal(match.RefusalCode ?? "FG-STA-BUS-EXPECTED",
                match.RefusalReason ?? "Step differs from the independent architectural expectation.");

        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(requestSha256, snapshotSha256, frontend, work,
            new ClockedRegisterSystemVerilogEmitter().Emit);
        var result = await compiler.CompileAsync(new ClockedCompilationRequest(validation, EmitCandidateRtl: true),
            token).ConfigureAwait(false);
        if (result.Profile.Candidate?.RtlSha256 is null || result.HwirSha256 is null)
            throw new VerificationRefusal("FG-STA-BUS-RTL", result.Diagnostics.FirstOrDefault()?.Message ??
                "Step bus candidate HWIR and RTL are required.");
        try
        {
            var graph = result.OpenStateEvaluator(result.Invocation, requestSha256, snapshotSha256, result.HwirSha256, token);
            var observation = StepBusReplay.Observe(graph, expectation, artifacts.InputImageBytes.ToArray(), scheduled.Schedule, token);
            return (result, scheduled, observation, attempt);
        }
        catch (InvalidDataException ex)
        {
            throw new VerificationRefusal("FG-STA-BUS-HWIR", ex.Message);
        }
    }

    /// <summary>Join the lowered Step and both packed CPU implementations under the same reader admission.</summary>
    public static async Task<(CompilationResult<ClockedCompilationOutcome> Step,
        CompilationResult<ClockedCompilationOutcome> Combined, CompilationResult<ClockedCompilationOutcome> Shared,
        ScheduledStepCandidate Scheduled, PinnedStaObservation StepTrace, ClockedStaReplayResult CombinedTrace,
        ClockedStaReplayResult SharedTrace)> CompareWholeCpuStaAsync(
        BoundedRoslynHardwareFrontend frontend, CSharpHlsPackedTransitionV1 transition,
        HardwareBindingSource step, HardwareBindingSource processOp, HardwareBindingSource sta,
        HwToolchainIdentity toolchain, string requestSha256, string snapshotSha256, Guid attemptId,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBir, ReadOnlyMemory<byte> source,
        ReadOnlyMemory<byte> effectMap, StepMemorySemanticReaderPins pins, PinnedStaOracleResult expectation,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, ClockedStaReplayInputs inputs,
        string stepHwirSha256, string sharedHwirSha256, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (inputs is null || expectation is null || step is null || attemptId == Guid.Empty ||
            inputs.AttemptId != attemptId || expectation.AttemptId != attemptId ||
            expectation.Accumulator != (byte)(inputs.Registers >> 56) ||
            stepHwirSha256 is not { Length: 64 } || !stepHwirSha256.All(char.IsAsciiHexDigitLower) ||
            stepHwirSha256 == inputs.HwirSha256 ||
            stepHwirSha256 == sharedHwirSha256)
            throw new VerificationRefusal("FG-STA-JOIN", "One architectural snapshot and three distinct HWIR pins are required.");

        var bus = await CompileAdmittedStepBusAsync(frontend, step, processOp, sta, toolchain,
            requestSha256, snapshotSha256, attemptId, memory, canonicalBir, source, effectMap, pins, expectation,
            memoryTiming, issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds,
            memoryDelayPicoseconds, address, nextPc, units, token).ConfigureAwait(false);
        if (bus.Compilation.HwirSha256 != stepHwirSha256)
            throw new VerificationRefusal("FG-STA-BUS-PIN", "Lowered Step HWIR differs from the external expectation.");
        var pair = await CompareAdmittedPackedPairAsync(frontend, transition, toolchain, step.Repository,
            step.Commit, requestSha256, snapshotSha256, bus.Attempt, inputs, sharedHwirSha256, token).ConfigureAwait(false);

        // The external-bus schedule and packed Tick have different edge calendars.
        // Compare only accepted architectural effects across those two boundaries.
        PinnedStaObservationComparer.RequireMatch(expectation, pair.CombinedTrace.Observation, token);
        PinnedStaObservationComparer.RequireMatch(expectation, pair.SharedTrace.Observation, token);
        return (bus.Compilation, pair.Combined, pair.Shared, bus.Scheduled, bus.Observation,
            pair.CombinedTrace, pair.SharedTrace);
    }
}
