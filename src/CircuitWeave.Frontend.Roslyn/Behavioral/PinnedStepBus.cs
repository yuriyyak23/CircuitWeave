using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Lower the admitted Step and its serial calendar to a registered external byte bus.</summary>
    public HwValidationResult ExtractPinnedStepBus(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> memory, ReadOnlyMemory<byte> canonicalBir, ReadOnlyMemory<byte> source,
        ReadOnlyMemory<byte> effectMap, StepMemorySemanticReaderPins pins,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, HwToolchainIdentity toolchain,
        out ScheduledStepCandidate? candidate, out AdmittedStepAttemptResult? attempt,
        CancellationToken token = default)
    {
        candidate = null;
        attempt = null;
        token.ThrowIfCancellationRequested();
        static HwValidationResult Refuse(string reason) =>
            new(false, null, [new("HWI0381", HwDiagnosticSeverity.Error, reason)]);

        if (memory.Length != 65_536 || pins is null || toolchain is null || step is null ||
            processOp is null || sta is null || memoryTiming is null || address is null || nextPc is null ||
            string.IsNullOrEmpty(step.Assembly))
            return Refuse("Step requires a normal snapshot, exact source and explicit memory and FU profiles.");
        try
        {
            byte[] frozen = memory.ToArray();
            string imageSha = Convert.ToHexStringLower(SHA256.HashData(frozen));
            var admission = AdmitStepStage(attemptId, step, processOp, sta, programCounter, accumulator,
                frozen, canonicalBir, source, effectMap, pins, out var stage, token);
            if (!admission.Accepted || stage is null)
                return Refuse($"{admission.RefusalCode}: {admission.RefusalReason}");

            var scheduled = EvaluateStepScheduleCandidate(stage, attemptId, programCounter, accumulator,
                imageSha, memoryTiming, issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds,
                memoryDelayPicoseconds, address, nextPc, units, token);
            var origin = new HwSourceOrigin(step.Repository, step.Commit, step.Path.Replace('\\', '/'),
                step.Assembly, step.Type, step.Member, stage.StepSymbolDigest, HwSourceRole.Primary);
            var design = AdmittedStepHwirMaterializer.MaterializeBus(stage, scheduled, toolchain, origin, token);
            var validation = new FailClosedHardwareIrValidator().Validate(design, token);
            if (!validation.Accepted || validation.Validated is null)
                return validation;
            candidate = scheduled;
            attempt = new(attemptId, stage.Retirement, stage.BoundaryCheckpointSha256,
                stage.SourceSha256, stage.ImageSha256, null, null)
            {
                Artifacts = stage.Artifacts, InputProgramCounter = stage.ProgramCounter,
                InputAccumulator = stage.Accumulator
            };
            return validation;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or
            InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            return Refuse(ex.Message);
        }
    }
}
