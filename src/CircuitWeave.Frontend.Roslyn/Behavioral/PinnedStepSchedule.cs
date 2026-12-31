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
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token = default,
        StepMemorySemanticReaderPins? semanticPins = null,
        ProcessOpReaderSuccess? readerSuccess = null,
        SemanticBirAdmissionResult? semanticAdmission = null)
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
        if (semanticPins is null)
            throw new InvalidDataException("An independently pinned semantic memory reader result is required before scheduling.");
        if (semanticAdmission is not null)
        {
            if (!semanticAdmission.Accepted || semanticAdmission.ReaderSuccess is null ||
                semanticAdmission.Projection is null)
                throw new InvalidDataException(semanticAdmission.RefusalReason ??
                    "The semantic admission result was refused before scheduling.");
            if (!semanticAdmission.Projection.Effects.SequenceEqual(effects.Effects) ||
                semanticAdmission.Projection.ImageSha256 != effects.ImageSha256 ||
                semanticAdmission.Projection.ProgramCounter != effects.ProgramCounter)
                throw new InvalidDataException("The semantic admission projection differs from the scheduled BIR projection.");
            if (readerSuccess is not null &&
                (readerSuccess.BoundaryIdentity != semanticAdmission.ReaderSuccess.BoundaryIdentity ||
                 readerSuccess.CanonicalBirSha256 != semanticAdmission.ReaderSuccess.CanonicalBirSha256 ||
                 readerSuccess.FrozenImageSha256 != semanticAdmission.ReaderSuccess.FrozenImageSha256 ||
                 readerSuccess.Opcode != semanticAdmission.ReaderSuccess.Opcode ||
                 readerSuccess.FetchValueId != semanticAdmission.ReaderSuccess.FetchValueId ||
                 readerSuccess.OpcodeConstantValueId != semanticAdmission.ReaderSuccess.OpcodeConstantValueId ||
                 readerSuccess.InputMemoryVersion != semanticAdmission.ReaderSuccess.InputMemoryVersion ||
                 readerSuccess.OutputMemoryVersion != semanticAdmission.ReaderSuccess.OutputMemoryVersion ||
                 readerSuccess.NextPc != semanticAdmission.ReaderSuccess.NextPc ||
                 readerSuccess.Cycles != semanticAdmission.ReaderSuccess.Cycles ||
                 !readerSuccess.NextMemory.SequenceEqual(semanticAdmission.ReaderSuccess.NextMemory) ||
                 !readerSuccess.Reads.SequenceEqual(semanticAdmission.ReaderSuccess.Reads) ||
                 readerSuccess.Write != semanticAdmission.ReaderSuccess.Write ||
                 !readerSuccess.Effects.SequenceEqual(semanticAdmission.ReaderSuccess.Effects)))
                throw new InvalidDataException("The supplied reader success differs from the semantic admission result.");
            readerSuccess = semanticAdmission.ReaderSuccess;
        }
        if (readerSuccess is null || string.IsNullOrEmpty(readerSuccess.CanonicalBirSha256))
            throw new InvalidDataException("An approved canonical BIR digest is required before scheduling.");
        if (string.IsNullOrEmpty(readerSuccess.BoundaryIdentity) ||
            readerSuccess.Effects.Length != 4 ||
            readerSuccess.Effects[0].Kind != "fetch" ||
            readerSuccess.Effects[1].Kind != "read-low" ||
            readerSuccess.Effects[2].Kind != "read-high" ||
            readerSuccess.Effects[3].Kind != "write-accumulator" ||
            readerSuccess.Effects[0].InputVersion != "mem_v0" ||
            readerSuccess.Effects[1].InputVersion != "mem_v0" ||
            readerSuccess.Effects[2].InputVersion != "mem_v0" ||
            readerSuccess.Effects[3].InputVersion != "mem_v0" ||
            readerSuccess.Effects[3].OutputVersion != "mem_v1" ||
            readerSuccess.Effects[0].OutputVersion is not null ||
            readerSuccess.Effects[1].OutputVersion is not null ||
            readerSuccess.Effects[2].OutputVersion is not null ||
            !string.Equals(readerSuccess.FrozenImageSha256, effects.ImageSha256, StringComparison.Ordinal))
            throw new InvalidDataException("The ProcessOp boundary identity envelope differs from the scheduled BIR boundary.");
        if (string.IsNullOrEmpty(semanticPins.CanonicalBirSha256) ||
            !string.Equals(readerSuccess.CanonicalBirSha256, semanticPins.CanonicalBirSha256, StringComparison.Ordinal))
            throw new InvalidDataException("The ProcessOp canonical BIR digest differs from the pinned canonical BIR digest.");
        if (!string.Equals(semanticPins.SourceSha256, step.SourceDigest, StringComparison.Ordinal))
            throw new InvalidDataException("The semantic source digest differs from the pinned Step source digest.");
        StepMemorySemanticReaderResult semanticResult =
            ReadSemanticStepMemory(readerSuccess, boundary, effects, semanticPins, token);
        if (!semanticResult.Accepted || semanticResult.Projection is null)
            throw new InvalidDataException(semanticResult.RefusalReason ?? "The semantic memory reader refused the BIR boundary.");
        if (!semanticResult.Projection.Effects.SequenceEqual(effects.Effects) ||
            semanticResult.Projection.ImageSha256 != effects.ImageSha256 ||
            semanticResult.Projection.ProgramCounter != effects.ProgramCounter)
            throw new InvalidDataException("The semantic reader result differs from the scheduled BIR projection.");
        Cpu8080P0ReaderAddressMapping readerMapping =
            CreateReaderAddressMapping(boundary, semanticResult.Projection, mapping, token);
        if (readerMapping.Effects.Length != 4 ||
            readerMapping.Effects[1].DataValueId != mapping.Mapping.LowRead ||
            readerMapping.Effects[2].DataValueId != mapping.Mapping.HighRead ||
            readerMapping.Effects[3].IndexValueId != mapping.Mapping.Truncation)
            throw new InvalidDataException("The reader address mapping differs from the scheduled BIR mapping.");
        var execution = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
        if (execution.Cycles != StepStaScheduleV1.ExpectedRetirementCycle)
            throw new InvalidDataException("The executed BIR must retire the STA instruction.");

        var retirement = new StepRetirement(execution.NextPc, execution.Cycles, execution.NextMemory,
            execution.Reads, execution.Write, effects);
        return CreateScheduledStep(attemptId, programCounter, accumulator, image, boundary, mapping, retirement,
            step.Method.GetDocumentationCommentId()!, step.SymbolDigest, step.SourceDigest, memoryTiming,
            issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds, memoryDelayPicoseconds,
            address, nextPc, units, token);
    }

    internal ScheduledStepCandidate EvaluateStepScheduleCandidate(AdmittedStepStage stage,
        Guid expectedAttemptId, ushort expectedProgramCounter, byte expectedAccumulator, string expectedImageSha256,
        ScheduleMemoryPortConstraint memoryTiming, int issueIntervalCycles, int maximumWaitCycles,
        string clockDomain, long periodPicoseconds, long memoryDelayPicoseconds,
        ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token = default, bool overlapNextPc = false)
    {
        ArgumentNullException.ThrowIfNull(stage);
        token.ThrowIfCancellationRequested();
        if (expectedAttemptId == Guid.Empty || stage.AttemptId != expectedAttemptId ||
            stage.ProgramCounter != expectedProgramCounter || stage.Accumulator != expectedAccumulator ||
            string.IsNullOrEmpty(expectedImageSha256) ||
            !string.Equals(stage.ImageSha256, expectedImageSha256, StringComparison.Ordinal) ||
            stage.Artifacts.InputImageSha256 != expectedImageSha256 ||
            stage.Projection.ProgramCounter != expectedProgramCounter ||
            stage.Projection.Effects.IsDefault || stage.Projection.Effects.Length != 4 ||
            !stage.Projection.Effects.Select(effect => effect.OperationId).SequenceEqual(
                ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"]) ||
            stage.Projection.Effects[0].DataValueId != "step.opcode" ||
            stage.Projection.Effects[1].DataValueId != stage.Mapping.Mapping.LowRead ||
            stage.Projection.Effects[2].DataValueId != stage.Mapping.Mapping.HighRead ||
            stage.Projection.Effects[3].IndexValueId != stage.Mapping.Mapping.Truncation ||
            stage.Retirement.MemoryEffects.ImageSha256 != expectedImageSha256 ||
            stage.Retirement.MemoryEffects.Effects.IsDefault ||
            !stage.Retirement.MemoryEffects.Effects.SequenceEqual(stage.Projection.Effects))
            throw new InvalidDataException("The admitted stage differs from the expected attempt inputs.");
        byte[] checkpoint = MemoryBoundaryCheckpointCodec.Encode(stage.Boundary, token);
        string admittedBoundarySha = Convert.ToHexStringLower(SHA256.HashData(checkpoint));
        if (!checkpoint.AsSpan().SequenceEqual(stage.Artifacts.MemoryBoundaryCheckpointBytes.AsSpan()) ||
            !string.Equals(admittedBoundarySha, stage.CanonicalBirSha256, StringComparison.Ordinal))
            throw new InvalidDataException("The admitted canonical BIR differs from the boundary used for scheduling.");
        return CreateScheduledStep(stage.AttemptId, stage.ProgramCounter, stage.Accumulator,
            stage.Artifacts.InputImageBytes.AsSpan(), stage.Boundary, stage.Mapping, stage.Retirement,
            stage.StepExactSymbol, stage.StepSymbolDigest,
            stage.StepSourceDigest, memoryTiming, issueIntervalCycles, maximumWaitCycles, clockDomain,
            periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units, token, overlapNextPc);
    }

    private static ScheduledStepCandidate CreateScheduledStep(Guid attemptId, ushort programCounter, byte accumulator,
        ReadOnlySpan<byte> image, BehavioralFunctionBoundary boundary, Cpu8080P0SharedAddressMapping mapping,
        StepRetirement retirement,
        string exactSymbol, string symbolDigest, string sourceDigest, ScheduleMemoryPortConstraint memoryTiming,
        int issueIntervalCycles, int maximumWaitCycles, string clockDomain, long periodPicoseconds,
        long memoryDelayPicoseconds, ScheduleOperationProfile address, ScheduleOperationProfile nextPc,
        ImmutableArray<ScheduleResourceCapacity> units, CancellationToken token, bool overlapNextPc = false)
    {
        if (memoryTiming is null || address is null || nextPc is null || units.IsDefaultOrEmpty ||
            units.Any(row => row is null))
            throw new InvalidDataException("STA scheduling requires memory timing and explicit address/next-PC FU capacities.");
        // Recheck the frozen pre-store image for both admission routes. A store
        // may alias any of the three fetches, including across PC wraparound.
        if (image.Length != 65_536 || boundary.MemoryTargets is not [var bank] ||
            bank.ElementCount != image.Length || bank.InitialElements.IsDefault ||
            bank.InitialElements.Length != image.Length)
            throw new InvalidDataException("STA retirement requires the complete BIR byte image.");
        for (int i = 0; i < image.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            if (bank.InitialElements[i] != image[i])
                throw new InvalidDataException("The STA BIR differs from the frozen input image.");
        }
        if (retirement.MemoryEffects.ProgramCounter != programCounter ||
            retirement.MemoryEffects.ImageSha256 != Convert.ToHexStringLower(SHA256.HashData(image)))
            throw new InvalidDataException("STA retirement differs from its pinned PC or BIR image.");
        if (ValidateStaRetirement(retirement, programCounter, accumulator, image, token) is { } refusal)
            throw new InvalidDataException(refusal);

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
        digest.AppendData(Convert.FromHexString(sourceDigest));
        digest.AppendData(bir);
        digest.AppendData(SHA256.HashData(mappingBytes));
        var intent = new ScheduleBirIntent(exactSymbol, symbolDigest, birSha,
            Convert.ToHexStringLower(digest.GetHashAndReset()));
        static void RequireCapacity(ScheduleOperationProfile profile,
            ImmutableArray<ScheduleResourceCapacity> capacities, string operation)
        {
            if (string.IsNullOrWhiteSpace(profile.RequiredResourceId) ||
                capacities.Count(row => row is not null && row.Id == profile.RequiredResourceId) != 1)
                throw new InvalidDataException($"Operation '{operation}' requires exactly one approved resource row.");
            var row = capacities.Single(row => row is not null && row.Id == profile.RequiredResourceId);
            if (row.Capacity <= 0 || row.IssueIntervalCycles is < 1 or > 32)
                throw new InvalidDataException($"Operation '{operation}' has an invalid resource capacity row.");
        }
        RequireCapacity(address, units, address.Id);
        RequireCapacity(nextPc, units, nextPc.Id);
        var schedule = overlapNextPc
            ? StepStaScheduleV1.CreateOverlapped(intent, memoryTiming, issueIntervalCycles, maximumWaitCycles,
                clockDomain, periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units)
            : StepStaScheduleV1.CreateSerial(intent, memoryTiming, issueIntervalCycles, maximumWaitCycles,
                clockDomain, periodPicoseconds, memoryDelayPicoseconds, address, nextPc, units);
        ScheduleCertificateCheck calendarCheck = schedule.CheckTargetCalendar(intent, memoryTiming,
            issueIntervalCycles, maximumWaitCycles, clockDomain, periodPicoseconds, memoryDelayPicoseconds,
            address, nextPc, units);
        if (!calendarCheck.Feasible)
            throw new InvalidDataException(calendarCheck.Refusal ?? "The serial memory calendar was refused.");
        token.ThrowIfCancellationRequested();
        return new(attemptId, retirement, schedule);
    }
}
