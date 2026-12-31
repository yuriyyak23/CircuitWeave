using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One externally captured semantic artifact. Stores need their independent projection and reader pins.</summary>
public sealed record CpuWindowArtifact(ImmutableArray<byte> CanonicalBir, StepMemorySemanticReaderPins? StorePins);

public sealed record CpuWindowTarget(ScheduleMemoryPortConstraint Memory, int IssueIntervalCycles,
    int MaximumWaitCycles, string ClockDomain, long PeriodPicoseconds, long MemoryDelayPicoseconds,
    ScheduleOperationProfile Address, ScheduleOperationProfile NextPc, ImmutableArray<ScheduleResourceCapacity> Units)
{
    public ScheduleOperationProfile? OperandAddress { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool OverlapNextPc { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ScheduleOperationProfile? CmaComplement { get; init; }
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Follow the fetched control flow on the evolving byte image. Normal, no interrupt, one receiver.</summary>
    public HwValidationResult ExtractPinnedCpuWindow(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? admitted, CancellationToken token = default, HardwareBindingSource? cma = null)
        => LowerCpuWindow(attemptId, step, processOp, sta, nop, initialImage, expectations, expectedTraceSha256,
            artifacts, target, toolchain, out admitted, false, out _, out _, token, cma);

    /// <summary>Bind once, then reserve two lanes or restrict the same physical supply to lane zero.</summary>
    public HwValidationResult ExtractPinnedCpuWindowPair(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? dedicated, out HwValidationResult? sharedDesign, out CpuWindowPlan? shared,
        CancellationToken token = default, HardwareBindingSource? cma = null)
        => LowerCpuWindow(attemptId, step, processOp, sta, nop, initialImage, expectations, expectedTraceSha256,
            artifacts, target, toolchain, out dedicated, true, out sharedDesign, out shared, token, cma);

    /// <summary>Admit both source branches and lower explicitly started steps against a live byte bus.</summary>
    public HwValidationResult ExtractLiveCpuStep(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? witness, CancellationToken token = default)
        => LowerCpuWindow(attemptId, step, processOp, sta, nop, initialImage, expectations, expectedTraceSha256,
            artifacts, target, toolchain, out witness, false, out _, out _, token, null, liveStep: true);

    private HwValidationResult LowerCpuWindow(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? admitted, bool requirePair, out HwValidationResult? sharedDesign,
        out CpuWindowPlan? shared, CancellationToken token, HardwareBindingSource? cma, bool liveStep = false)
    {
        token.ThrowIfCancellationRequested();
        admitted = null;
        sharedDesign = null;
        shared = null;
        static HwValidationResult Refuse(string reason) =>
            new(false, null, [new("HWI0382", HwDiagnosticSeverity.Error, reason)]);

        if (step is null || processOp is null || sta is null || string.IsNullOrWhiteSpace(step.Assembly) ||
            initialImage.Length != 65_536 || artifacts.IsDefault || expectations.IsDefault ||
            artifacts.Length != expectations.Length || target is null || toolchain is null ||
            target.Memory is null || target.Address is null || target.NextPc is null || target.Units.IsDefaultOrEmpty)
            return Refuse("Missing bindings, bounded initial memory, pinned frames or CPU target.");
        try
        {
            bool hasCma = expectations.Any(frame => frame?.IsCma() == true);
            if (liveStep && (hasCma || target.OperandAddress is not null || target.OverlapNextPc ||
                !expectations.Any(frame => frame is { Write: null })))
                return Refuse("FG03-LIVE-STEP: expected an admitted STA/NOP pair of branches and a serial, non-speculative target.");
            if (hasCma != (target.CmaComplement is not null))
                return Refuse("The CMA target profile must exactly match the explicitly pinned CMA frames.");
            if (CpuWindowPlan.ExpectationDigest(attemptId, expectations) != expectedTraceSha256)
                return Refuse("The expected retirement stream differs from the external trace pin.");
            var (owner, files) = ResolveCpuWindowOwner(step, processOp, sta, nop, token, cma);
            var symbols = new RoslynHardwareSymbolResolver();
            var stepMethod = symbols.ResolveWithEvidence(owner.Compilation, step);
            var processMethod = symbols.ResolveWithEvidence(owner.Compilation, processOp);
            var staMethod = symbols.ResolveWithEvidence(owner.Compilation, sta);
            StepSourceBinding.Bind(owner.Compilation, stepMethod.Method, processMethod.Method, staMethod.Method, token);
            var cmaMethod = cma is null ? null : symbols.ResolveWithEvidence(owner.Compilation, cma);
            var cmaEvidence = cmaMethod is null ? null : CmaSourceBinding.Bind(owner.Compilation,
                stepMethod.Method, processMethod.Method, cmaMethod.Method, inputs.SourcePins(), token);
            string? cmaBackingSymbol = cmaEvidence is null ? null :
                cmaEvidence.BackingRegionId[(cmaEvidence.BackingRegionId.LastIndexOf('/') + 1)..];
            string? cmaBinding = null;
            if (cmaMethod is not null)
            {
                using var cmaHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                cmaHash.AppendData("cw.cpu-cma/binding/v1"u8);
                foreach (string pin in new[] { inputs.ComputeInputsDigest(toolchain), stepMethod.SymbolDigest,
                             processMethod.SymbolDigest, cmaMethod.SymbolDigest })
                    cmaHash.AppendData(Convert.FromHexString(pin));
                cmaBinding = Convert.ToHexStringLower(cmaHash.GetHashAndReset());
            }
            var stepFile = files[step.Path.Replace('\\', '/')];
            var processFile = files[processOp.Path.Replace('\\', '/')];
            byte[] image = initialImage.ToArray();
            var schedules = ImmutableArray.CreateBuilder<StepStaScheduleV1?>(expectations.Length);
            var admittedReads = new List<IReadOnlyList<byte>>(expectations.Length);
            AdmittedStepStage? first = null;
            ScheduledStepCandidate? entry = null;
            ushort pc = expectations[0].ProgramCounter;
            byte accumulator = expectations[0].Accumulator;
            using var lineage = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            // Bind the compilation and the exact reachable methods once. The BIR
            // stage owns the ordered trace, and physical plans own all calendars.
            lineage.AppendData("cw.cpu-window/binding/v2"u8);
            lineage.AppendData(Convert.FromHexString(inputs.ComputeInputsDigest(toolchain)));
            lineage.AppendData(Convert.FromHexString(stepMethod.SymbolDigest));
            lineage.AppendData(Convert.FromHexString(processMethod.SymbolDigest));
            lineage.AppendData(Convert.FromHexString(staMethod.SymbolDigest));
            string? nopDigest = null;

            // The input to each fetch is the last committed version. A write advances the
            // version even for identical data and even when it aliases code just fetched.
            for (int ordinal = 0; ordinal < expectations.Length; ordinal++)
            {
                token.ThrowIfCancellationRequested();
                CpuWindowFrame frame = expectations[ordinal];
                var artifact = artifacts[ordinal];
                if (artifact is null || artifact.CanonicalBir.IsDefaultOrEmpty ||
                    artifact.CanonicalBir.Length > 16 * 1024 * 1024 ||
                    frame.ProgramCounter != pc || frame.Accumulator != accumulator ||
                    frame.InitialImageSha256 != Convert.ToHexStringLower(SHA256.HashData(image)) ||
                    frame.SourceSha256 != stepFile.Sha256 ||
                    frame.CanonicalBirSha256 != Convert.ToHexStringLower(SHA256.HashData(artifact.CanonicalBir.AsSpan())))
                    return Refuse($"Retirement {ordinal} differs from the reader's PC, image, source or canonical bytes.");

                byte opcode = image[pc];
                if (frame.Reads[0].Value != opcode)
                    return Refuse($"Read-after-write fetch differs at retirement {ordinal}.");
                switch (opcode)
                {
                    case 0x32:
                    {
                        if (artifact.StorePins is not { } pins || frame.Write is null ||
                            pins.EffectMapSha256 != frame.EffectMapSha256)
                            return Refuse($"Missing STA reader pins at retirement {ordinal}.");
                        var result = AdmitStepStage(attemptId, step, processOp, sta, pc, accumulator, image,
                            artifact.CanonicalBir.ToArray(), pins.SourceBytes, pins.EffectMapBytes, pins, out var stage, token);
                        if (!result.Accepted || stage is null)
                            return Refuse($"{result.RefusalCode} at retirement {ordinal}: {result.RefusalReason}");
                        if (stage.StepSymbolDigest != stepMethod.SymbolDigest ||
                            stage.StepExactSymbol != stepMethod.Method.GetDocumentationCommentId() ||
                            stage.BoundaryCheckpointSha256 != frame.CanonicalBirSha256 ||
                            stage.SourceSha256 != frame.SourceSha256 || stage.Projection.BackingRegionId is null ||
                            cmaBackingSymbol is not null && stage.Projection.BackingRegionId !=
                                stage.Identity.MemoryId + "/" + cmaBackingSymbol ||
                            first is not null && (first.Projection.BackingRegionId != stage.Projection.BackingRegionId ||
                                first.Identity.CpuId != stage.Identity.CpuId ||
                                first.Identity.RegistersId != stage.Identity.RegistersId ||
                                first.Identity.MemoryId != stage.Identity.MemoryId ||
                                first.Identity.ProgramCounterStorageId != stage.Identity.ProgramCounterStorageId ||
                                first.Identity.AccumulatorStorageId != stage.Identity.AccumulatorStorageId))
                            return Refuse("A continuation substitutes the bound Step, receiver, backing or checkpoint.");

                        var scheduled = EvaluateStepScheduleCandidate(stage, attemptId, pc, accumulator, frame.InitialImageSha256,
                            target.Memory, target.IssueIntervalCycles, target.MaximumWaitCycles, target.ClockDomain,
                            target.PeriodPicoseconds, target.MemoryDelayPicoseconds, target.Address, target.NextPc, target.Units, token,
                            overlapNextPc: target.OverlapNextPc);
                        var observed = new PinnedStaObservation(attemptId, stage.CanonicalBirSha256, stage.ImageSha256,
                            pc, accumulator, stage.Retirement.Reads.Select(r => new StaOracleRead(r.Address, r.Value)).ToImmutableArray(),
                            [new(stage.Retirement.Write.Address, stage.Retirement.Write.Value)],
                            stage.Retirement.NextPc, stage.Retirement.Cycles,
                            Convert.ToHexStringLower(SHA256.HashData(stage.Retirement.NextMemory.AsSpan())))
                        { SourceSha256 = stage.SourceSha256, EffectMapSha256 = stage.Artifacts.EffectMapSha256 };
                        var expected = frame.AsSta();
                        PinnedStaObservationComparer.RequirePinnedMatch(attemptId,
                            stage.Artifacts.MemoryBoundaryCheckpointBytes.ToArray(), stage.BoundaryCheckpointSha256,
                            image, stage.ImageSha256, pc, accumulator, stage.Artifacts.SourceBytes.ToArray(),
                            stage.SourceSha256, stage.Artifacts.EffectMapBytes.ToArray(), stage.Artifacts.EffectMapSha256,
                            observed, token);
                        PinnedStaObservationComparer.RequireMatch(expected, observed, token);
                        if (ordinal == 0) ClockedStaReplay.RequireSemVector(expected, stage.ImageSha256);
                        first ??= stage;
                        entry ??= scheduled;
                        schedules.Add(scheduled.Schedule);
                        admittedReads.Add(stage.Retirement.Reads.Select(read => read.Value).ToArray());
                        image = stage.Retirement.NextMemory.ToArray();
                        pc = stage.Retirement.NextPc;
                        break;
                    }
                    case 0x00:
                    {
                        if (nop is null || artifact.StorePins is not null || frame.Write is not null || first is null)
                            return Refuse("NOP needs a separate body binding and an unmodified shared memory version.");
                        var request = new NopStepReaderRequestV1(attemptId, pc, accumulator,
                            ImmutableArray.CreateRange(image), frame.SourceSha256, frame.CanonicalBirSha256, frame.InitialImageSha256)
                        {
                            StepSource = step, ProcessOpSource = processOp, NopSource = nop,
                            StepSourceFile = stepFile, ProcessOpSourceFile = processFile,
                            NopSourceFile = files[nop.Path.Replace('\\', '/')],
                            SourceBytes = stepFile.Bytes, CanonicalBirBytes = artifact.CanonicalBir
                        };
                        var read = ReadNopStepV1(request, out var compilation, token);
                        if (!ReferenceEquals(compilation, owner.Compilation) || read.FetchOnlyBir is not { } proof ||
                            proof.StepSymbol != first.StepExactSymbol || proof.ProcessOpSymbol != processMethod.Method.GetDocumentationCommentId() ||
                            proof.InputProgramCounter != pc || proof.Opcode != opcode || proof.OpcodeFetchCount != 1 ||
                            proof.MemoryWriteCount != 0 || proof.ProgramCounterDelta != 1 || proof.Cycles != frame.Cycles ||
                            proof.CanonicalSha256 != frame.CanonicalBirSha256 || proof.NopSymbol.Length == 0)
                            return Refuse(read.Refusal?.Reason ?? "The normal NOP body and dispatch were not proven on the Step owner.");
                        // No exported reader capability authorizes this transition. The private
                        // semantic call above rechecked the actual receiver, PC field and return.
                        nopDigest ??= symbols.ResolveWithEvidence(owner.Compilation, nop).SymbolDigest;
                        pc = unchecked((ushort)(pc + proof.ProgramCounterDelta));
                        if (frame.NextPc != pc)
                            return Refuse("The pinned NOP commit disagrees with the source-bound PC increment.");
                        admittedReads.Add([opcode]);
                        schedules.Add(null);
                        break;
                    }
                    case 0x2F:
                    {
                        if (cma is null || cmaMethod is null || cmaEvidence is null || cmaBinding is null ||
                            artifact.StorePins is not null || frame.Write is not null || frame.Reads.Length != 1 ||
                            frame.Reads[0] != new StaOracleRead(pc, 0x2F) || frame.EffectMapSha256 is not null ||
                            frame.Cycles != 4 || frame.NextPc != unchecked((ushort)(pc + 1)) ||
                            frame.NextAccumulator != unchecked((byte)~accumulator) ||
                            frame.ResultImageSha256 != frame.InitialImageSha256)
                            return Refuse("CMA frame does not match the opt-in source binding, fetch, or exact architectural result.");
                        var evaluated = CmaStepBir.Evaluate(cmaEvidence, stepMethod.Method.GetDocumentationCommentId()!,
                            cmaBinding, pc, accumulator, image, token);
                        if (frame.CanonicalBirSha256 != Convert.ToHexStringLower(SHA256.HashData(evaluated.CanonicalBir)) ||
                            evaluated.NextPc != frame.NextPc || evaluated.NextAccumulator != frame.NextAccumulator ||
                            evaluated.Cycles != frame.Cycles)
                            return Refuse("CMA typed BIR bytes or result differ from the pinned frame.");
                        admittedReads.Add([opcode]);
                        schedules.Add(null);
                        pc = evaluated.NextPc;
                        accumulator = evaluated.NextAccumulator;
                        break;
                    }
                    default:
                        return Refuse($"FG03-DISPATCH: unsupported fetch at ordinal {ordinal}.");
                }
            }

            if (first is null || entry is null)
                return Refuse("The window requires a pinned STA entry.");
            if (nopDigest is not null) lineage.AppendData(Convert.FromHexString(nopDigest));
            if (expectations.Any(frame => frame.IsCma()))
            {
                if (cma is null || cmaMethod is null || cmaEvidence is null || cmaBinding is null)
                    return Refuse("CMA frame requires an opt-in pinned source binding.");
                lineage.AppendData(Convert.FromHexString(cmaBinding));
            }
            string binding = Convert.ToHexStringLower(lineage.GetHashAndReset());
            var program = new CpuWindowPlan(attemptId, binding, expectations, schedules.MoveToImmutable())
            {
                OperandAddress = target.OperandAddress,
                CmaComplement = expectations.Any(frame => frame.IsCma()) ? target.CmaComplement : null
            };
            var origin = new HwSourceOrigin(step.Repository, step.Commit, step.Path.Replace('\\', '/'),
                step.Assembly, step.Type, step.Member, first.StepSymbolDigest, HwSourceRole.Primary);
            var design = AdmittedStepHwirMaterializer.MaterializeBus(first, entry, toolchain, origin, token, program,
                liveStep ? null : admittedReads, liveStep);
            var validation = new FailClosedHardwareIrValidator().Validate(design, token);
            if (!validation.Accepted || validation.Validated is null) return validation;
            if (requirePair)
            {
                var alternate = program.ReserveSingleAdder(token);
                var second = AdmittedStepHwirMaterializer.MaterializeBus(first,
                    entry with { Schedule = alternate.Schedules[0]! }, toolchain, origin, token, alternate, admittedReads);
                var checkedDesign = new FailClosedHardwareIrValidator().Validate(second, token);
                if (!checkedDesign.Accepted || checkedDesign.Validated is null) return checkedDesign;
                int Slot(string id) => program.Schedules[0]!.Certificate.Assignments.Single(a => a.OperationId == id).StartCycle;
                CpuWindowTopology.RequireDistinct(validation.Validated, checkedDesign.Validated, token,
                    program.OperandAddress is not null, target.Address.ResultLatencyCycles == 2 ? Slot("sta.form-address") : null,
                    program.OperandAddress?.ResultLatencyCycles == 2 ? (Slot("sta.read-low") - 2, Slot("sta.read-high") - 2) : null,
                    program.UsesEarlyOperandAddress(), program.Schedules[0]!.IsNextPcOverlapped(),
                    program.CmaComplement is { } complement
                        ? CpuWindowSchedule.CmaRetirementCycle(program.Schedules[0]!, complement) : null);
                shared = alternate;
                sharedDesign = checkedDesign;
            }
            admitted = program;
            return validation;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or
            InvalidOperationException or OverflowException or KeyNotFoundException or
            VerificationRefusal or RoslynHardwareResolutionException)
        {
            return Refuse(ex.Message);
        }
    }
}
