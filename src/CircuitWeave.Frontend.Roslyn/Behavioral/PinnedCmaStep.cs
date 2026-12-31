using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.IndependentLadder;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

public sealed record CpuCmaBirResult(string BindingSha256, string SourceSha256, string CanonicalBirSha256,
    ImmutableArray<byte> CanonicalBir, ushort NextPc, byte NextAccumulator, int Cycles);

public sealed partial class BoundedRoslynHardwareFrontend
{
    public CpuCmaBirResult EvaluatePinnedCmaStep(HardwareBindingSource step, HardwareBindingSource process,
        HardwareBindingSource cma, HwToolchainIdentity toolchain, ushort pc, byte a, ReadOnlyMemory<byte> image,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var (owner, _) = ResolveCpuWindowOwner(step, process, cma, null, token);
        if (owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new VerificationRefusal("FG03-CMA-COMPILATION", "Expected one compilable source owner.");
        var resolver = new RoslynHardwareSymbolResolver();
        var s = resolver.ResolveWithEvidence(owner.Compilation, step);
        var p = resolver.ResolveWithEvidence(owner.Compilation, process);
        var c = resolver.ResolveWithEvidence(owner.Compilation, cma);
        var evidence = CmaSourceBinding.Bind(owner.Compilation, s.Method, p.Method, c.Method, owner.PinnedTrees, token);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("cw.cpu-cma/binding/v1"u8);
        foreach (string pin in new[] { inputs.ComputeInputsDigest(toolchain), s.SymbolDigest, p.SymbolDigest, c.SymbolDigest })
            hash.AppendData(Convert.FromHexString(pin));
        string binding = Convert.ToHexStringLower(hash.GetHashAndReset());
        var result = CmaStepBir.Evaluate(evidence, s.Method.GetDocumentationCommentId()!, binding, pc, a, image, token);
        return new(binding, s.SourceDigest, Convert.ToHexStringLower(SHA256.HashData(result.CanonicalBir)),
            ImmutableArray.CreateRange(result.CanonicalBir), result.NextPc, result.NextAccumulator, result.Cycles);
    }
}
