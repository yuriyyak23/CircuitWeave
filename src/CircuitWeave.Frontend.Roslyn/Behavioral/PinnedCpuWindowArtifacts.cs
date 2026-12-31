using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    private (RoslynProjectCompilationNode Owner, Dictionary<string, StepMemorySourceFilePin> Files)
        ResolveCpuWindowOwner(HardwareBindingSource step, HardwareBindingSource processOp,
            HardwareBindingSource sta, HardwareBindingSource? nop, CancellationToken token,
            HardwareBindingSource? cma = null)
    {
        static VerificationRefusal Refuse(string reason) => new("FG01-CPU-WINDOW-ARTIFACTS", reason);
        var bindings = new List<HardwareBindingSource> { step, processOp, sta };
        if (nop is not null) bindings.Add(nop);
        if (cma is not null) bindings.Add(cma);
        if (bindings.Any(binding => binding is null || string.IsNullOrWhiteSpace(binding.Path) ||
                binding.Assembly != step.Assembly ||
                binding.Repository != step.Repository || binding.Commit != step.Commit))
            throw Refuse("All instruction bindings must identify one repository revision and assembly.");

        var owners = inputs.CompileSourceNodes(token).Where(node =>
            node.Compilation.AssemblyName == step.Assembly &&
            node.PinnedTrees.ContainsKey(step.Path.Replace('\\', '/')))
            .Take(2).ToArray();
        if (owners.Length != 1)
            throw Refuse("The requested source bindings do not have one exact frozen compilation owner.");
        var owner = owners[0];
        var files = inputs.SourceFilePins().ToDictionary(file => file.Path.Replace('\\', '/'), StringComparer.Ordinal);
        if (bindings.Any(binding => !files.TryGetValue(binding.Path.Replace('\\', '/'), out var file) ||
                !owner.PinnedTrees.TryGetValue(binding.Path.Replace('\\', '/'), out var treeSha) ||
                !string.Equals(file.Sha256, treeSha, StringComparison.OrdinalIgnoreCase)))
            throw Refuse("A source binding is not pinned to exact captured file bytes in the owner compilation.");
        return (owner, files);
    }

    /// <summary>Derives a bounded artifact set by replaying caller-pinned expectations through one captured source compilation.</summary>
    public ImmutableArray<CpuWindowArtifact> DerivePinnedCpuWindowArtifacts(Guid attemptId,
        HardwareBindingSource step, HardwareBindingSource processOp, HardwareBindingSource sta,
        HardwareBindingSource? nop, ReadOnlyMemory<byte> initialImage,
        ImmutableArray<CpuWindowFrame> expectations, string expectedTraceSha256,
        CancellationToken token = default, HardwareBindingSource? cma = null,
        HwToolchainIdentity? toolchain = null)
    {
        token.ThrowIfCancellationRequested();
        static VerificationRefusal Refuse(string reason) => new("FG01-CPU-WINDOW-ARTIFACTS", reason);
        static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

        if (attemptId == Guid.Empty || step is null || processOp is null || sta is null ||
            initialImage.Length != 65_536 || expectations.IsDefault || expectations.Length is < 2 or > 64)
            throw Refuse("The artifact derivation needs one attempt, exact bindings, 64 KiB and 2 through 64 frames.");

        try
        {
            if (!string.Equals(CpuWindowPlan.ExpectationDigest(attemptId, expectations),
                    expectedTraceSha256, StringComparison.Ordinal))
                throw Refuse("The ordered retirement expectations differ from their external digest.");

            var (owner, files) = ResolveCpuWindowOwner(step, processOp, sta, nop, token, cma);
            var stepFile = files[step.Path.Replace('\\', '/')];
            var processFile = files[processOp.Path.Replace('\\', '/')];
            var resolver = new RoslynHardwareSymbolResolver();
            StepSourceBinding.Bind(owner.Compilation,
                resolver.ResolveWithEvidence(owner.Compilation, step).Method,
                resolver.ResolveWithEvidence(owner.Compilation, processOp).Method,
                resolver.ResolveWithEvidence(owner.Compilation, sta).Method, token);
            var stepMethod = resolver.ResolveWithEvidence(owner.Compilation, step);
            var processMethod = resolver.ResolveWithEvidence(owner.Compilation, processOp);
            var cmaMethod = cma is null ? null : resolver.ResolveWithEvidence(owner.Compilation, cma);
            var cmaEvidence = cmaMethod is null ? null : CmaSourceBinding.Bind(owner.Compilation,
                stepMethod.Method, processMethod.Method, cmaMethod.Method, inputs.SourcePins(), token);
            string? cmaBackingSymbol = cmaEvidence is null ? null :
                cmaEvidence.BackingRegionId[(cmaEvidence.BackingRegionId.LastIndexOf('/') + 1)..];
            string? cmaBinding = null;
            if (cmaMethod is not null)
            {
                if (toolchain is null)
                    throw Refuse("CMA artifact derivation requires the selected toolchain identity.");
                using var cmaHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                cmaHash.AppendData("cw.cpu-cma/binding/v1"u8);
                foreach (string pin in new[] { inputs.ComputeInputsDigest(toolchain), stepMethod.SymbolDigest,
                             processMethod.SymbolDigest, cmaMethod.SymbolDigest })
                    cmaHash.AppendData(Convert.FromHexString(pin));
                cmaBinding = Convert.ToHexStringLower(cmaHash.GetHashAndReset());
            }

            if (stepFile.Bytes.Length is < 1 or > 16 * 1024 * 1024)
                throw Refuse("The pinned Step source exceeds the CPU artifact budget.");
            byte[] source = stepFile.Bytes.ToArray();
            string sourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(source);
            long totalBytes = initialImage.Length + source.Length;

            byte[] image = initialImage.ToArray();
            ushort pc = expectations[0].ProgramCounter;
            byte accumulator = expectations[0].Accumulator;
            var artifacts = ImmutableArray.CreateBuilder<CpuWindowArtifact>(expectations.Length);
            for (int ordinal = 0; ordinal < expectations.Length; ordinal++)
            {
                token.ThrowIfCancellationRequested();
                CpuWindowFrame frame = expectations[ordinal];
                string imageSha = Hash(image);
                if (frame.AttemptId != attemptId || frame.Ordinal != ordinal || frame.ProgramCounter != pc ||
                    frame.Accumulator != accumulator || !string.Equals(frame.InitialImageSha256, imageSha, StringComparison.Ordinal) ||
                    !string.Equals(frame.SourceSha256, stepFile.Sha256, StringComparison.Ordinal))
                    throw Refuse($"Frame {ordinal} does not continue the captured source, PC, accumulator and image lineage.");

                byte opcode = image[pc];
                if (ordinal == 0 && opcode != 0x32)
                    throw Refuse("The first frame must be a normal STA entry for the independent SEM vector.");
                if (opcode == 0x32)
                {
                    if (frame.Write is null || frame.EffectMapSha256 is not { Length: 64 })
                        throw Refuse($"STA frame {ordinal} is missing its write or effect-map pin.");
                    var result = AdmitStepStage(attemptId, step, processOp, sta, pc, accumulator, image,
                        out var stage, token);
                    if (!result.Accepted || stage is null)
                        throw Refuse($"STA source admission refused frame {ordinal}: {result.RefusalCode} {result.RefusalReason}");
                    var admitted = stage.Artifacts;
                    string checkpointSha = Hash(admitted.MemoryBoundaryCheckpointBytes.AsSpan());
                    string sourceSha = Hash(admitted.SourceBytes.AsSpan());
                    string mapSha = Hash(admitted.EffectMapBytes.AsSpan());
                    if (admitted.InputImageSha256 != imageSha || !admitted.SourceBytes.AsSpan().SequenceEqual(source) ||
                        cmaBackingSymbol is not null && stage.Projection.BackingRegionId !=
                            stage.Identity.MemoryId + "/" + cmaBackingSymbol)
                        throw Refuse($"STA source or image differs from frame {ordinal}.");

                    totalBytes += admitted.MemoryBoundaryCheckpointBytes.Length + (long)admitted.EffectMapBytes.Length;
                    if (totalBytes > 36L * 1024 * 1024 ||
                        admitted.MemoryBoundaryCheckpointBytes.Length is < 1 or > 16 * 1024 * 1024 ||
                        admitted.EffectMapBytes.Length is < 1 or > 64 * 1024)
                        throw Refuse("Derived STA artifacts exceed the aggregate or per-artifact byte bound.");
                    byte[] map = admitted.EffectMapBytes.ToArray();
                    var readerPins = new StepMemorySemanticReaderPins(stage.Mapping.BirSha256, stage.ImageSha256,
                        mapSha, sourceSha, sourceText, map, Math.Max(65_536, source.Length), source, checkpointSha);
                    var expected = frame.AsSta();
                    var observed = new PinnedStaObservation(attemptId, checkpointSha, imageSha, pc, accumulator,
                        stage.Retirement.Reads.Select(read => new StaOracleRead(read.Address, read.Value)).ToImmutableArray(),
                        [new StaOracleWrite(stage.Retirement.Write.Address, stage.Retirement.Write.Value)],
                        stage.Retirement.NextPc, stage.Retirement.Cycles, Hash(stage.Retirement.NextMemory.AsSpan()))
                    { SourceSha256 = sourceSha, EffectMapSha256 = mapSha };
                    PinnedStaObservationComparer.RequireMatch(expected, observed, token);
                    PinnedStaObservationComparer.RequirePinnedMatch(attemptId, admitted.MemoryBoundaryCheckpointBytes.ToArray(),
                        checkpointSha, image, imageSha, pc, accumulator, source, sourceSha, map, mapSha, observed, token);
                    if (ordinal == 0) ClockedStaReplay.RequireSemVector(expected, imageSha);

                    artifacts.Add(new CpuWindowArtifact(admitted.MemoryBoundaryCheckpointBytes, readerPins));
                    image = stage.Retirement.NextMemory.ToArray();
                    pc = stage.Retirement.NextPc;
                }
                else if (opcode == 0x00)
                {
                    if (nop is null || ordinal == 0 || frame.Write is not null || frame.Reads.Length != 1 ||
                        frame.Reads[0].Address != pc || frame.Reads[0].Value != 0 || frame.Cycles != 4 ||
                        frame.NextPc != unchecked((ushort)(pc + 1)) || frame.ResultImageSha256 != imageSha)
                        throw Refuse($"NOP frame {ordinal} does not preserve memory or match the fetch-only architectural result.");
                    var nopFile = files[nop.Path.Replace('\\', '/')];
                    var request = new NopStepReaderRequestV1(attemptId, pc, accumulator,
                        ImmutableArray.CreateRange(image), stepFile.Sha256, frame.CanonicalBirSha256, imageSha)
                    {
                        StepSource = step, ProcessOpSource = processOp, NopSource = nop,
                        StepSourceFile = stepFile, ProcessOpSourceFile = processFile, NopSourceFile = nopFile,
                        SourceBytes = stepFile.Bytes
                    };
                    NopStepReaderResultV1 read = ReadNopStepV1(request, out var nopOwner, token, deriveCanonicalBytes: true);
                    if (!ReferenceEquals(nopOwner, owner.Compilation) || read.FetchOnlyBir is not { } proof ||
                        proof.CanonicalSha256 != frame.CanonicalBirSha256 ||
                        proof.AttemptId != attemptId || proof.InputProgramCounter != pc || proof.Opcode != 0 ||
                        proof.OpcodeFetchCount != 1 || proof.MemoryWriteCount != 0 || proof.ProgramCounterDelta != 1 ||
                        proof.Cycles != 4 ||
                        proof.StepSymbol.Length == 0 || proof.ProcessOpSymbol.Length == 0 || proof.NopSymbol.Length == 0)
                        throw Refuse(read.Refusal?.Reason ?? $"NOP source reader did not prove frame {ordinal} on the frozen compilation.");
                    totalBytes = checked(totalBytes + proof.CanonicalBytes.Length);
                    if (totalBytes > 36L * 1024 * 1024 || proof.CanonicalBytes.Length > 16 * 1024 * 1024)
                        throw Refuse("Derived NOP artifacts exceed the aggregate or per-artifact byte bound.");
                    artifacts.Add(new CpuWindowArtifact(proof.CanonicalBytes, null));
                    pc = unchecked((ushort)(proof.InputProgramCounter + proof.ProgramCounterDelta));
                }
                else if (opcode == 0x2F)
                {
                    if (cma is null || cmaMethod is null || cmaEvidence is null || cmaBinding is null ||
                        frame.Write is not null || frame.Reads.Length != 1 || frame.Reads[0].Address != pc ||
                        frame.Reads[0].Value != 0x2F || frame.EffectMapSha256 is not null ||
                        frame.Cycles != 4 || frame.NextPc != unchecked((ushort)(pc + 1)) ||
                        frame.NextAccumulator != unchecked((byte)~accumulator) || frame.ResultImageSha256 != imageSha)
                        throw Refuse($"CMA frame {ordinal} is missing the opt-in source binding or does not match the architectural result.");
                    var evaluated = CmaStepBir.Evaluate(cmaEvidence, stepMethod.Method.GetDocumentationCommentId()!,
                        cmaBinding, pc, accumulator, image, token);
                    if (Hash(evaluated.CanonicalBir) != frame.CanonicalBirSha256 || evaluated.NextPc != frame.NextPc ||
                        evaluated.NextAccumulator != frame.NextAccumulator || evaluated.Cycles != frame.Cycles)
                        throw Refuse($"CMA BIR or result differs at frame {ordinal}.");
                    totalBytes = checked(totalBytes + evaluated.CanonicalBir.Length);
                    if (totalBytes > 36L * 1024 * 1024 || evaluated.CanonicalBir.Length > 16 * 1024 * 1024)
                        throw Refuse("Derived CMA artifacts exceed the aggregate or per-artifact byte bound.");
                    artifacts.Add(new CpuWindowArtifact(ImmutableArray.CreateRange(evaluated.CanonicalBir), null));
                    pc = evaluated.NextPc;
                    accumulator = evaluated.NextAccumulator;
                }
                else
                    throw Refuse($"Unsupported instruction 0x{opcode:X2} at frame {ordinal}.");
            }
            return artifacts.MoveToImmutable();
        }
        catch (OperationCanceledException) { throw; }
        catch (VerificationRefusal) { throw; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or
            InvalidOperationException or OverflowException or KeyNotFoundException or RoslynHardwareResolutionException)
        {
            throw Refuse("Pinned CPU-window artifact derivation was refused: " + exception.Message);
        }
    }
}
