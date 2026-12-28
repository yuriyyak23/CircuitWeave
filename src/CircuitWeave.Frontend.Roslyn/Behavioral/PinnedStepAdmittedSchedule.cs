using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    internal ScheduledStepCandidate EvaluateAdmittedStepSchedule(
        Guid attemptId, HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (memoryTiming is null || address is null || nextPc is null || units.IsDefault)
            throw new InvalidDataException("Explicit memory timing and functional unit profiles are required.");
        if (attemptId == Guid.Empty || interruptEnabled && interruptPending || isHalted ||
            interruptEnableDelay != 0 || memory.Length != 65_536)
            throw new InvalidDataException("A correlated attempt, normal Step snapshot and 65536-byte image are required.");

        byte[] image = memory.ToArray();
        string imageSha256 = Convert.ToHexStringLower(SHA256.HashData(image));
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, image, out var stage, token);
        if (!admission.Accepted || stage is null)
            throw new InvalidDataException($"{admission.RefusalCode ?? "FG04-ADMISSION-STAGE"}: {admission.RefusalReason ?? "Step admission was refused."}");

        return EvaluateStepScheduleCandidate(stage, attemptId, programCounter, accumulator, imageSha256,
            memoryTiming, issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds,
            memoryDelayPicoseconds, address, nextPc, units, token);
    }

    internal ScheduledStepCandidate EvaluateAdmittedStepSchedule(
        Guid attemptId, HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        ReadOnlyMemory<byte> canonicalBirBytes, ReadOnlyMemory<byte> sourceBytes,
        ReadOnlyMemory<byte> effectMapBytes, StepMemorySemanticReaderPins pins,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (memoryTiming is null || address is null || nextPc is null || units.IsDefault)
            throw new InvalidDataException("Explicit memory timing and functional unit profiles are required.");
        if (attemptId == Guid.Empty || interruptEnabled && interruptPending || isHalted || interruptEnableDelay != 0 || memory.Length != 65_536)
            throw new InvalidDataException("A normal Step snapshot and a 65536-byte image are required.");

        byte[] image = memory.ToArray();
        string imageSha256 = Convert.ToHexStringLower(SHA256.HashData(image));
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource, programCounter,
            accumulator, image, canonicalBirBytes, sourceBytes, effectMapBytes, pins, out var stage, token);
        if (!admission.Accepted || stage is null)
            throw new InvalidDataException($"{admission.RefusalCode ?? "FG04-ADMISSION-STAGE"}: {admission.RefusalReason ?? "Step admission was refused."}");

        return EvaluateStepScheduleCandidate(stage, attemptId, programCounter, accumulator, imageSha256,
            memoryTiming, issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds,
            memoryDelayPicoseconds, address, nextPc, units, token);
    }
}
