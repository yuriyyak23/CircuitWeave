using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.Scheduling;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Candidate retirement and schedule produced from one executed BIR boundary.</summary>
public sealed record ScheduledStepCandidate(Guid AttemptId, StepRetirement Retirement, StepStaScheduleV1 Schedule);

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Evaluate the normal STA path and certify its serial memory schedule.</summary>
    public ScheduledStepCandidate EvaluateStepScheduleCandidate(Guid attemptId,
        HardwareBindingSource stepSource, HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stepSource);
        ArgumentNullException.ThrowIfNull(processOpSource);
        ArgumentNullException.ThrowIfNull(staSource);
        token.ThrowIfCancellationRequested();
        if (attemptId == Guid.Empty || memory.Length != 65_536 ||
            interruptEnabled && interruptPending || isHalted || interruptEnableDelay != 0)
            throw new InvalidDataException("A correlated attempt and a normal Step snapshot are required.");

        byte[] image = memory.ToArray();
        var owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
            node.Compilation.AssemblyName == stepSource.Assembly && node.PinnedTrees.ContainsKey(stepSource.Path));
        if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("Step requires one compilable pinned owner.");

        var resolver = new RoslynHardwareSymbolResolver();
        ExactRoslynMethodResolution Resolve(HardwareBindingSource source)
        {
            if (source.Repository != stepSource.Repository || source.Commit != stepSource.Commit ||
                source.Assembly != stepSource.Assembly || !owner.PinnedTrees.ContainsKey(source.Path))
                throw new InvalidDataException("Step, ProcessOp and STA must share one pinned compilation and revision.");
            return resolver.ResolveWithEvidence(owner.Compilation, source);
        }

        var step = Resolve(stepSource);
        var process = Resolve(processOpSource).Method;
        var sta = Resolve(staSource).Method;
        StepSourceBinding.Bind(owner.Compilation, step.Method, process, sta, token);
        var pins = inputs.SourcePins();
        var field = process.Parameters[0].Type.GetMembers("_bytes").OfType<IFieldSymbol>().Single();
        string fieldPath = field.DeclaringSyntaxReferences.Single().SyntaxTree.FilePath.Replace('\\', '/');
        if (field.GetDocumentationCommentId() is not { } fieldId || !pins.TryGetValue(fieldPath, out var fieldPin))
            throw new InvalidDataException("Memory backing requires a pinned field declaration.");

        var boundary = BuildPinnedProcessOp(owner.Compilation, process, sta, pins, image, token);
        var effects = ProjectStepMemoryBir(boundary, $"{fieldId}@{fieldPin.ToLowerInvariant()}", programCounter, image);
        var execution = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
        if (execution.Cycles != StepStaScheduleV1.ExpectedRetirementCycle)
            throw new InvalidDataException("The executed BIR must retire the STA instruction.");

        byte[] bir = MemoryBoundaryCheckpointCodec.Encode(boundary, token);
        Span<byte> attemptInputs = stackalloc byte[19];
        attemptId.TryWriteBytes(attemptInputs[..16]);
        BinaryPrimitives.WriteUInt16LittleEndian(attemptInputs[16..18], programCounter);
        attemptInputs[18] = accumulator;
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData("cw.step-schedule-attempt/v1"u8);
        digest.AppendData(attemptInputs);
        digest.AppendData(Convert.FromHexString(step.SourceDigest));
        digest.AppendData(bir);
        var intent = new ScheduleBirIntent(step.Method.GetDocumentationCommentId()!, step.SymbolDigest,
            Convert.ToHexStringLower(SHA256.HashData(bir)), Convert.ToHexStringLower(digest.GetHashAndReset()));
        var schedule = StepStaScheduleV1.CreateSerial(intent, memoryTiming, issueIntervalCycles, maximumWaitCycles,
            clockDomain, periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units);
        token.ThrowIfCancellationRequested();
        return new(attemptId, new(execution.NextPc, execution.Cycles, execution.NextMemory, execution.Reads,
            execution.Write, effects), schedule);
    }
}
