using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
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
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Follow the fetched control flow on the evolving byte image. Normal, no interrupt, one receiver.</summary>
    public HwValidationResult ExtractPinnedCpuWindow(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? admitted, CancellationToken token = default)
        => LowerCpuWindow(attemptId, step, processOp, sta, nop, initialImage, expectations, expectedTraceSha256,
            artifacts, target, toolchain, out admitted, false, out _, out _, token);

    /// <summary>Bind once, then reserve two lanes or restrict the same physical supply to lane zero.</summary>
    public HwValidationResult ExtractPinnedCpuWindowPair(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? dedicated, out HwValidationResult? sharedDesign, out CpuWindowPlan? shared,
        CancellationToken token = default)
        => LowerCpuWindow(attemptId, step, processOp, sta, nop, initialImage, expectations, expectedTraceSha256,
            artifacts, target, toolchain, out dedicated, true, out sharedDesign, out shared, token);

    private HwValidationResult LowerCpuWindow(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, HwToolchainIdentity toolchain,
        out CpuWindowPlan? admitted, bool requirePair, out HwValidationResult? sharedDesign,
        out CpuWindowPlan? shared, CancellationToken token)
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
            if (CpuWindowPlan.ExpectationDigest(attemptId, expectations) != expectedTraceSha256)
                return Refuse("The expected retirement stream differs from the external trace pin.");
            var owners = inputs.CompileSourceNodes(token).Where(n => n.Compilation.AssemblyName == step.Assembly &&
                n.PinnedTrees.ContainsKey(step.Path)).Take(2).ToArray();
            if (owners is not [var owner])
                return Refuse("The dispatcher needs one exact source compilation.");
            var files = inputs.SourceFilePins().ToDictionary(file => file.Path, StringComparer.Ordinal);
            if (!ReferenceEquals(inputs.CompileSourceNodes(token).Single(node =>
                    node.Compilation.AssemblyName == step.Assembly && node.PinnedTrees.ContainsKey(step.Path)).Compilation,
                    owner.Compilation))
                return Refuse("The CPU window must retain one pinned compilation.");
            var symbols = new RoslynHardwareSymbolResolver();
            var stepMethod = symbols.ResolveWithEvidence(owner.Compilation, step);
            var processMethod = symbols.ResolveWithEvidence(owner.Compilation, processOp);
            var staMethod = symbols.ResolveWithEvidence(owner.Compilation, sta);
            StepSourceBinding.Bind(owner.Compilation, stepMethod.Method, processMethod.Method, staMethod.Method, token);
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
            lineage.AppendData("cw.cpu-window/v1"u8);
            lineage.AppendData(Convert.FromHexString(expectedTraceSha256));
            lineage.AppendData(Convert.FromHexString(stepMethod.SymbolDigest));
            lineage.AppendData(Convert.FromHexString(processMethod.SymbolDigest));
            lineage.AppendData(Convert.FromHexString(staMethod.SymbolDigest));
            foreach (var file in files.Values.OrderBy(f => f.Path, StringComparer.Ordinal))
            {
                lineage.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(file.Path)));
                lineage.AppendData(Convert.FromHexString(file.Sha256));
            }

            // The input to each fetch is the last committed version. A write advances the
            // version even for identical data and even when it aliases code just fetched.
            int version = 0;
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
                lineage.AppendData([(byte)ordinal, (byte)version, opcode]);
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
                            first is not null && (first.Projection.BackingRegionId != stage.Projection.BackingRegionId ||
                                first.Identity.CpuId != stage.Identity.CpuId ||
                                first.Identity.RegistersId != stage.Identity.RegistersId ||
                                first.Identity.MemoryId != stage.Identity.MemoryId ||
                                first.Identity.ProgramCounterStorageId != stage.Identity.ProgramCounterStorageId ||
                                first.Identity.AccumulatorStorageId != stage.Identity.AccumulatorStorageId))
                            return Refuse("A continuation substitutes the bound Step, receiver, backing or checkpoint.");

                        var scheduled = EvaluateStepScheduleCandidate(stage, attemptId, pc, accumulator, frame.InitialImageSha256,
                            target.Memory, target.IssueIntervalCycles, target.MaximumWaitCycles, target.ClockDomain,
                            target.PeriodPicoseconds, target.MemoryDelayPicoseconds, target.Address, target.NextPc, target.Units, token);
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
                        lineage.AppendData(Convert.FromHexString(scheduled.Schedule.Certificate.ProblemDigest));
                        image = stage.Retirement.NextMemory.ToArray();
                        pc = stage.Retirement.NextPc;
                        version++;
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
                        var method = symbols.ResolveWithEvidence(owner.Compilation, nop);
                        lineage.AppendData(Convert.FromHexString(method.SymbolDigest));
                        pc = unchecked((ushort)(pc + proof.ProgramCounterDelta));
                        if (frame.NextPc != pc)
                            return Refuse("The pinned NOP commit disagrees with the source-bound PC increment.");
                        admittedReads.Add([opcode]);
                        schedules.Add(null);
                        break;
                    }
                    default:
                        return Refuse($"FG03-DISPATCH: unsupported fetch at ordinal {ordinal}.");
                }
            }

            if (first is null || entry is null)
                return Refuse("The window requires a pinned STA entry.");
            string binding = Convert.ToHexStringLower(lineage.GetHashAndReset());
            var program = new CpuWindowPlan(attemptId, binding, expectations, schedules.MoveToImmutable())
            { OperandAddress = target.OperandAddress };
            var origin = new HwSourceOrigin(step.Repository, step.Commit, step.Path.Replace('\\', '/'),
                step.Assembly, step.Type, step.Member, first.StepSymbolDigest, HwSourceRole.Primary);
            var design = AdmittedStepHwirMaterializer.MaterializeBus(first, entry, toolchain, origin, token, program, admittedReads);
            var validation = new FailClosedHardwareIrValidator().Validate(design, token);
            if (!validation.Accepted || validation.Validated is null) return validation;
            if (requirePair)
            {
                var alternate = program.ReserveSingleAdder(token);
                var second = AdmittedStepHwirMaterializer.MaterializeBus(first,
                    entry with { Schedule = alternate.Schedules[0]! }, toolchain, origin, token, alternate, admittedReads);
                var checkedDesign = new FailClosedHardwareIrValidator().Validate(second, token);
                if (!checkedDesign.Accepted || checkedDesign.Validated is null) return checkedDesign;
                CpuWindowTopology.RequireDistinct(validation.Validated, checkedDesign.Validated, token, program.OperandAddress is not null);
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
