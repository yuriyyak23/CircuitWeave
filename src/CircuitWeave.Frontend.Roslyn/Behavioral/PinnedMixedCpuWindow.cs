using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.IndependentLadder;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One derived normal CPU transition and its canonical semantic artifacts.</summary>
public sealed record CpuMixedBirFrame(int Ordinal, ushort ProgramCounter, byte Accumulator,
    ushort NextPc, byte NextAccumulator, int Cycles, ImmutableArray<StaOracleRead> Reads,
    StaOracleWrite? Write, string InitialImageSha256, string ResultImageSha256,
    string CanonicalBirSha256, ImmutableArray<byte> CanonicalBir, ImmutableArray<byte> EffectMap);

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Derive a bounded mixed window from one captured compilation and evolving state.</summary>
    public ImmutableArray<CpuMixedBirFrame> EvaluatePinnedMixedCpuWindow(Guid attemptId, HardwareBindingSource step,
        HardwareBindingSource process, HardwareBindingSource sta, HardwareBindingSource? nop,
        HardwareBindingSource cma, HwToolchainIdentity toolchain, ushort pc, byte a,
        ReadOnlyMemory<byte> image, int count, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static InvalidDataException Refuse(string reason) => new("FG03-MIXED-CPU: " + reason);
        if (attemptId == Guid.Empty || image.Length != 65536 || count is < 2 or > 64 || cma is null || toolchain is null)
            throw Refuse("Expected a bounded image, instruction count and source bindings.");
        var (owner, files) = ResolveCpuWindowOwner(step, process, sta, nop, token);
        if (cma.Repository != step.Repository || cma.Commit != step.Commit || cma.Assembly != step.Assembly ||
            !owner.PinnedTrees.TryGetValue(cma.Path.Replace('\\', '/'), out var cmaTreePin) ||
            !files.TryGetValue(cma.Path.Replace('\\', '/'), out var cmaFile) ||
            !string.Equals(cmaFile.Sha256, cmaTreePin, StringComparison.OrdinalIgnoreCase))
            throw Refuse("CMA must belong to the same pinned compilation.");
        if (owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
            throw Refuse("The captured compilation is not valid.");
        var resolver = new RoslynHardwareSymbolResolver();
        var s = resolver.ResolveWithEvidence(owner.Compilation, step);
        var p = resolver.ResolveWithEvidence(owner.Compilation, process);
        var c = resolver.ResolveWithEvidence(owner.Compilation, cma);
        var evidence = CmaSourceBinding.Bind(owner.Compilation, s.Method, p.Method, c.Method, owner.PinnedTrees, token);
        string backingSymbol = evidence.BackingRegionId[(evidence.BackingRegionId.LastIndexOf('/') + 1)..];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("cw.cpu-cma/binding/v1"u8);
        foreach (string pin in new[] { inputs.ComputeInputsDigest(toolchain), s.SymbolDigest, p.SymbolDigest, c.SymbolDigest })
            hash.AppendData(Convert.FromHexString(pin));
        string binding = Convert.ToHexStringLower(hash.GetHashAndReset());
        string sourceSha = files[step.Path.Replace('\\', '/')].Sha256;
        string processPath = process.Path.Replace('\\', '/');
        byte[] current = image.ToArray();
        AdmittedStepStage? firstSta = null;
        var result = ImmutableArray.CreateBuilder<CpuMixedBirFrame>(count);
        long bytes = 0;
        for (int ordinal = 0; ordinal < count; ordinal++)
        {
            token.ThrowIfCancellationRequested();
            string before = Hash(current);
            ushort nextPc;
            byte nextA = a;
            int cycles;
            ImmutableArray<StaOracleRead> reads;
            StaOracleWrite? write = null;
            ImmutableArray<byte> bir, map = [];
            switch (current[pc])
            {
                case 0x32:
                {
                    var admission = AdmitStepStage(attemptId, step, process, sta, pc, a, current, out var stage, token);
                    if (!admission.Accepted || stage is null || stage.AttemptId != attemptId ||
                        stage.StepSymbolDigest != s.SymbolDigest || stage.SourceSha256 != sourceSha || stage.ImageSha256 != before ||
                        stage.Projection.BackingRegionId != stage.Identity.MemoryId + "/" + backingSymbol ||
                        firstSta is not null && (firstSta.Identity.CpuId != stage.Identity.CpuId ||
                            firstSta.Identity.RegistersId != stage.Identity.RegistersId ||
                            firstSta.Identity.MemoryId != stage.Identity.MemoryId ||
                            firstSta.Identity.ProgramCounterStorageId != stage.Identity.ProgramCounterStorageId ||
                            firstSta.Identity.AccumulatorStorageId != stage.Identity.AccumulatorStorageId))
                        throw Refuse("STA source admission failed.");
                    firstSta ??= stage;
                    bir = stage.Artifacts.MemoryBoundaryCheckpointBytes;
                    map = stage.Artifacts.EffectMapBytes;
                    nextPc = stage.Retirement.NextPc;
                    cycles = stage.Retirement.Cycles;
                    reads = stage.Retirement.Reads.Select(r => new StaOracleRead(r.Address, r.Value)).ToImmutableArray();
                    write = new(stage.Retirement.Write.Address, stage.Retirement.Write.Value);
                    current = stage.Retirement.NextMemory.ToArray();
                    break;
                }
                case 0x2F:
                {
                    var evaluated = CmaStepBir.Evaluate(evidence, s.Method.GetDocumentationCommentId()!, binding, pc, a, current, token);
                    bir = ImmutableArray.CreateRange(evaluated.CanonicalBir);
                    nextPc = evaluated.NextPc;
                    nextA = evaluated.NextAccumulator;
                    cycles = evaluated.Cycles;
                    reads = [new(pc, 0x2F)];
                    break;
                }
                case 0:
                {
                    if (nop is null) throw Refuse("NOP binding is required.");
                    var n = resolver.ResolveWithEvidence(owner.Compilation, nop);
                    string canonical = $"circuitweave.fetch-only-bir/v1\nopcode=0\nfetch=1\nwrite=0\npc_delta=1\ncycles=4\nstep={s.Method.GetDocumentationCommentId()}\nprocess={p.Method.GetDocumentationCommentId()}\nnop={n.Method.GetDocumentationCommentId()}\nsource={sourceSha.ToLowerInvariant()}\n";
                    var request = new NopStepReaderRequestV1(attemptId, pc, a, ImmutableArray.CreateRange(current),
                        sourceSha, Hash(Encoding.UTF8.GetBytes(canonical)), before)
                    {
                        StepSource = step, ProcessOpSource = process, NopSource = nop,
                        StepSourceFile = files[step.Path.Replace('\\', '/')], ProcessOpSourceFile = files[processPath],
                        NopSourceFile = files[nop.Path.Replace('\\', '/')], SourceBytes = files[step.Path.Replace('\\', '/')].Bytes
                    };
                    var read = ReadNopStepV1(request, out var compilation, token, deriveCanonicalBytes: true);
                    if (!ReferenceEquals(compilation, owner.Compilation) || read.FetchOnlyBir is not { } proof)
                        throw Refuse(read.Refusal?.Reason ?? "NOP source admission failed.");
                    bir = proof.CanonicalBytes;
                    nextPc = unchecked((ushort)(pc + proof.ProgramCounterDelta));
                    cycles = proof.Cycles;
                    reads = [new(pc, 0)];
                    break;
                }
                default: throw Refuse($"Unsupported opcode at frame {ordinal}.");
            }
            bytes = checked(bytes + bir.Length + map.Length);
            if (bytes > 36L * 1024 * 1024) throw Refuse("Semantic artifacts exceed the bounded budget.");
            result.Add(new(ordinal, pc, a, nextPc, nextA, cycles, reads, write, before, Hash(current), Hash(bir.AsSpan()), bir, map));
            pc = nextPc;
            a = nextA;
        }
        return result.MoveToImmutable();
    }
}
