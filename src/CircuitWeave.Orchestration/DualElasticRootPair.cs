using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Orchestration;

/// <summary>Two independently issued single-root RTL candidates sharing a registered output slot.</summary>
public sealed class DualElasticRootPair
{
    public sealed record Worker(string RootId, ElasticPipelineCandidate Candidate, ImmutableArray<byte> CoreRtl);
    public Worker First { get; }
    public Worker Second { get; }
    public DualElasticCandidate Top { get; }

    private DualElasticRootPair(Worker first, Worker second, DualElasticCandidate top)
        => (First, Second, Top) = (first, second, top);

    public static async Task<DualElasticRootPair> CreateAsync(
        HardwareCompiler firstCompiler, CompilationResult<HardwareVariantResult> first, int firstStages,
        HardwareCompiler secondCompiler, CompilationResult<HardwareVariantResult> second, int secondStages,
        string topModule, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(firstCompiler);
        ArgumentNullException.ThrowIfNull(secondCompiler);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        token.ThrowIfCancellationRequested();
        if (first.Profile.Roots.IsDefault || second.Profile.Roots.IsDefault ||
            first.Profile.Roots is not [{ RootId: { Length: > 0 } a }] ||
            second.Profile.Roots is not [{ RootId: { Length: > 0 } b }] ||
            a == b || first.Invocation == second.Invocation ||
            firstStages is < 0 or > 16 || secondStages is < 0 or > 16 ||
            string.IsNullOrWhiteSpace(topModule) || topModule.Length > 120)
            throw new InvalidDataException("FG-DUAL-ELASTIC: Expected distinct single roots and bounded output stages.");

        async Task<Worker> Issue(HardwareCompiler compiler, CompilationResult<HardwareVariantResult> compilation,
            int stages, string name, string root)
        {
            var candidate = await (stages == 0 ? compiler.LowerElasticAsync(compilation, name, token) :
                compiler.LowerBufferedElasticAsync(compilation, name, stages, token)).ConfigureAwait(false);
            var bytes = compilation.Profile.Candidate?.CopyRtl();
            if (bytes is not { Length: > 0 } || candidate.HandshakePlan is null ||
                Convert.ToHexStringLower(SHA256.HashData(bytes)) != candidate.CoreRtlSha256)
                throw new InvalidDataException("FG-DUAL-ELASTIC: Worker core bytes differ from the issued plan.");
            return new(root, candidate, ImmutableArray.CreateRange(bytes));
        }

        var left = await Issue(firstCompiler, first, firstStages, topModule + "_worker0", a).ConfigureAwait(false);
        var right = await Issue(secondCompiler, second, secondStages, topModule + "_worker1", b).ConfigureAwait(false);
        return new(left, right, DualElasticWorkers.Wrap(left.Candidate, right.Candidate, topModule, token));
    }

    public DualElasticReplayResult Replay(ImmutableArray<DualElasticWorkerExpectations> workers,
        ImmutableArray<DualElasticEdge> edges, CancellationToken token = default) =>
        DualElasticTransferReplay.Replay(First.Candidate.HandshakePlan!, Second.Candidate.HandshakePlan!,
            workers, edges, token);

    public DualElasticReplayResult Replay(ImmutableArray<DualElasticWorkerExpectations> workers,
        ImmutableArray<DualElasticEdge> edges, Action<int, DualElasticPostEdge> observePostEdge,
        CancellationToken token) =>
        DualElasticTransferReplay.Replay(First.Candidate.HandshakePlan!, Second.Candidate.HandshakePlan!,
            workers, edges, observePostEdge, token);
}
