using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    /// <summary>Local candidate comparison. Both lowerings consume the same bound packed method.</summary>
    public static async Task<(CompilationResult<ClockedCompilationOutcome> Combined,
        CompilationResult<ClockedCompilationOutcome> Shared, ClockedStaReplayResult CombinedTrace,
        ClockedStaReplayResult SharedTrace)> ComparePackedStaPairAsync(
        BoundedRoslynHardwareFrontend frontend, CSharpHlsPackedTransitionV1 transition,
        HwToolchainIdentity toolchain, string repository, string commit,
        string requestSha256, string snapshotSha256, Guid attemptId,
        HardwareBindingSource step, HardwareBindingSource processOp, HardwareBindingSource sta,
        ushort programCounter, ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBir,
        ReadOnlyMemory<byte> source, ReadOnlyMemory<byte> effectMap, StepMemorySemanticReaderPins pins,
        ClockedStaReplayInputs inputs, string sharedHwirSha256, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (inputs is null || pins is null || inputs.AttemptId == Guid.Empty || attemptId != inputs.AttemptId)
            throw new VerificationRefusal("FG-STA-PAIR", "One explicit attempt and reader pins are required.");

        var attempt = frontend.EvaluateAdmittedStepAttempt(attemptId, step, processOp, sta,
            programCounter, (byte)(inputs.Registers >> 56), memory, false, false, false, 0,
            canonicalBir, source, effectMap, pins, token);
        return await CompareAdmittedPackedPairAsync(frontend, transition, toolchain, repository, commit,
            requestSha256, snapshotSha256, attempt, inputs, sharedHwirSha256, token).ConfigureAwait(false);
    }

    private static async Task<(CompilationResult<ClockedCompilationOutcome> Combined,
        CompilationResult<ClockedCompilationOutcome> Shared, ClockedStaReplayResult CombinedTrace,
        ClockedStaReplayResult SharedTrace)> CompareAdmittedPackedPairAsync(
        BoundedRoslynHardwareFrontend frontend, CSharpHlsPackedTransitionV1 transition,
        HwToolchainIdentity toolchain, string repository, string commit, string requestSha256,
        string snapshotSha256, AdmittedStepAttemptResult attempt, ClockedStaReplayInputs inputs,
        string sharedHwirSha256, CancellationToken token)
    {
        if (transition?.RegisterControls is null || transition.Selection is null || transition.ReturnPort is not null ||
            string.IsNullOrEmpty(sharedHwirSha256) || transition.Selection.SourceSha256 != inputs.TickSourceSha256 ||
            inputs.HwirSha256 == sharedHwirSha256 || inputs.AttemptId == Guid.Empty ||
            attempt.AttemptId != inputs.AttemptId)
            throw new VerificationRefusal("FG-STA-PAIR", "Distinct packed candidates and one admitted attempt are required.");
        var admission = AdmittedStepOracleBridge.Compare(inputs.AttemptId, attempt, token);
        if (!admission.Matched)
            throw new VerificationRefusal(admission.RefusalCode ?? "FG-STA-ADMISSION",
                admission.RefusalReason ?? "Step and pinned STA expectation differ.");

        var clock = new HwSequentialClockIntent(transition.ModuleName, transition.ClockPort, HwClockEdge.Rising,
            new(transition.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, transition.ResetBits ?? string.Empty),
            transition.EnablePort, null);
        var combined = frontend.ExtractPackedClockedPair(transition.Selection, transition.OutputPorts,
            transition.SemanticId, clock, toolchain, repository, commit, transition.RegisterControls,
            out _, out var shared, token);
        if (!combined.Accepted || shared is not { Accepted: true })
            throw new VerificationRefusal("FG-STA-LOWERING", combined.Diagnostics.FirstOrDefault()?.Message ??
                "Both packed variants must be admitted together.");

        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(requestSha256, snapshotSha256, frontend, work,
            new ClockedRegisterSystemVerilogEmitter().Emit);
        async Task<(CompilationResult<ClockedCompilationOutcome> Compilation, ClockedStaReplayResult Trace)>
            CompileAndObserve(HwValidationResult validation, ClockedStaReplayInputs replayInputs)
        {
            var result = await compiler.CompileAsync(new ClockedCompilationRequest(validation, EmitCandidateRtl: true),
                token).ConfigureAwait(false);
            if (result.Profile.Candidate?.RtlSha256 is null)
                throw new VerificationRefusal("FG-STA-RTL", "Packed variant did not produce candidate RTL.");
            CircuitWeave.Verification.ClockedStateEvaluator evaluator;
            try
            {
                evaluator = result.OpenStateEvaluator(result.Invocation, requestSha256, snapshotSha256,
                    replayInputs.HwirSha256, token);
            }
            catch (InvalidDataException ex)
            {
                throw new VerificationRefusal("FG-STA-CANDIDATE", ex.Message);
            }
            var (comparison, trace) = AdmittedStepOracleBridge.CompareClocked(attempt, evaluator, replayInputs, token);
            if (!comparison.Matched || trace is null)
                throw new VerificationRefusal(comparison.RefusalCode ?? "FG-STA-PAIR",
                    comparison.RefusalReason ?? "Missing clocked observation.");
            return (result, trace);
        }

        var a = await CompileAndObserve(combined, inputs).ConfigureAwait(false);
        var b = await CompileAndObserve(shared, inputs with { HwirSha256 = sharedHwirSha256 }).ConfigureAwait(false);
        if (a.Trace.EnabledEdges != b.Trace.EnabledEdges || !a.Trace.Bus.SequenceEqual(b.Trace.Bus) ||
            a.Trace.FinalState.Any(p => !b.Trace.FinalState.TryGetValue(p.Key, out ulong value) || value != p.Value))
            throw new VerificationRefusal("FG-STA-DIVERGENCE", "Packed variants differ in bus timing or retired state.");
        return (a.Compilation, b.Compilation, a.Trace, b.Trace);
    }
}
