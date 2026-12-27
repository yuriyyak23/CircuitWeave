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
        var mapping = MapSharedAddress(boundary, token);
        if (boundary.MemoryOperations is not [BehavioralMemoryReadOperation fetch, _, _, _] ||
            fetch.ResultValueId != "step.opcode" ||
            mapping.Mapping.LowRead != "read_lo" || mapping.Mapping.HighRead != "read_hi" ||
            mapping.Mapping.Truncation != "word_u16" ||
            boundary.StateCommits.Single().Write.Incoming.Single().Value != "sta.next")
            throw new InvalidDataException("Step BIR does not match the serial schedule operation mapping.");
        if (effects.Effects.Length != 4 ||
            effects.Effects[0].OperationId != "step.fetch-opcode" ||
            effects.Effects[1].OperationId != "sta.read-low" ||
            effects.Effects[2].OperationId != "sta.read-high" ||
            effects.Effects[3].OperationId != "sta.write-accumulator" ||
            effects.Effects[0].DataValueId != fetch.ResultValueId ||
            effects.Effects[1].DataValueId != mapping.Mapping.LowRead ||
            effects.Effects[2].DataValueId != mapping.Mapping.HighRead ||
            effects.Effects[3].IndexValueId != mapping.Mapping.Truncation ||
            effects.ProgramCounter != programCounter ||
            !string.Equals(effects.ImageSha256, Convert.ToHexStringLower(SHA256.HashData(image)), StringComparison.Ordinal))
            throw new InvalidDataException("Memory projection differs from the executed BIR mapping or input image.");
        var execution = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
        if (execution.Cycles != StepStaScheduleV1.ExpectedRetirementCycle)
            throw new InvalidDataException("The executed BIR must retire the STA instruction.");

        byte[] bir = MemoryBoundaryCheckpointCodec.Encode(boundary, token);
        string birSha = Convert.ToHexStringLower(SHA256.HashData(bir));
        if (!string.Equals(birSha, mapping.BirSha256, StringComparison.Ordinal))
            throw new InvalidDataException("Shared address mapping does not match the executed BIR.");
        byte[] mappingBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(mapping.Mapping);
        Span<byte> attemptInputs = stackalloc byte[19];
        attemptId.TryWriteBytes(attemptInputs[..16]);
        BinaryPrimitives.WriteUInt16LittleEndian(attemptInputs[16..18], programCounter);
        attemptInputs[18] = accumulator;
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData("cw.step-schedule-attempt/v2"u8);
        digest.AppendData(attemptInputs);
        digest.AppendData(Convert.FromHexString(step.SourceDigest));
        digest.AppendData(bir);
        digest.AppendData(SHA256.HashData(mappingBytes));
        var intent = new ScheduleBirIntent(step.Method.GetDocumentationCommentId()!, step.SymbolDigest,
            birSha, Convert.ToHexStringLower(digest.GetHashAndReset()));
        var schedule = StepStaScheduleV1.CreateSerial(intent, memoryTiming, issueIntervalCycles, maximumWaitCycles,
            clockDomain, periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units);
        ScheduleCertificateCheck calendarCheck = schedule.CheckMemoryCalendar(intent, memoryTiming,
            issueIntervalCycles, maximumWaitCycles, checked(memoryTiming.ReadLatencyCycles + 1));
        if (!calendarCheck.Feasible)
            throw new InvalidDataException(calendarCheck.Refusal ?? "The serial memory calendar was refused.");
        token.ThrowIfCancellationRequested();
        return new(attemptId, new(execution.NextPc, execution.Cycles, execution.NextMemory, execution.Reads,
            execution.Write, effects), schedule);
    }
}
