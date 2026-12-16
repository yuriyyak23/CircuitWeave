using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed record MemoryBirCheckpointResult(HwValidationResult Validation, CompilerStageGraph Stages,
    string? CheckpointSha256);

public sealed class PersistentHardwareMemoryStages(IPersistentHardwareMemoryFrontend frontend,
    IManagedWorkScheduler work)
{
    public Task<MemoryBirCheckpointResult> CompileAsync(HardwareMemoryBirRequest request,
        string snapshotSha256, string requestSha256, CompilerStageStore store, string? resumeSha256,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        static bool Digest(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        if (!Digest(snapshotSha256) || !Digest(requestSha256) || !Digest(request.Source.SymbolDigest!) ||
            !Digest(request.Source.SourceDigest!) || request.AdditionalImages.Count > 3 ||
            request.InitialBytes.Length is < 2 or > 4096 ||
            request.AdditionalImages.Any(row => row.Key < 0 || row.Value.Length is < 2 or > 4096) ||
            request.AdditionalImages.Count != 0 && request.MemoryAliasing != HardwareMemoryAliasing.Disjoint)
            throw new InvalidDataException("Expected independently pinned bounded memory inputs.");
        request = request with
        {
            Source = request.Source with { ParameterTypes = [.. request.Source.ParameterTypes] },
            InitialBytes = request.InitialBytes.ToArray(),
            AdditionalImages = request.AdditionalImages.OrderBy(row => row.Key)
                .ToImmutableSortedDictionary(row => row.Key, row => (ReadOnlyMemory<byte>)row.Value.ToArray())
        };
        var frozen = request;
        var semantic = new CompilerStageGraph([]).Add(CompilerStep.Semantic, new
        {
            Contract = "circuitweave.memory-bir-checkpoint/v1", snapshotSha256, requestSha256, frozen
        });
        CompilerStageGraph Graph(byte[] payload) => semantic.Add(CompilerStep.Bir,
            new { Profile = "bounded-ram-or-transaction-fsm/v1", Sha256 = Convert.ToHexStringLower(SHA256.HashData(payload)) },
            CompilerStep.Semantic);

        return work.RunCpuBoundAsync(ct =>
        {
            if (resumeSha256 is not null)
            {
                var retained = store.Open(resumeSha256, ct);
                var current = Graph(retained.Payload);
                if (retained.Graph.Keys.Length != current.Keys.Length ||
                    retained.Graph.Keys.Zip(current.Keys).Any(pair =>
                        pair.First.Step != pair.Second.Step || pair.First.Digest != pair.Second.Digest ||
                        !pair.First.Dependencies.SequenceEqual(pair.Second.Dependencies)))
                    throw new InvalidDataException("Memory BIR checkpoint differs from the admitted inputs or BIR identity.");
                var reopened = frontend.MaterializeMemoryBir(frozen, retained.Payload, ct);
                return new MemoryBirCheckpointResult(reopened, current, resumeSha256);
            }

            var extracted = frontend.ExtractMemoryBir(frozen, ct);
            if (!extracted.Validation.Accepted)
                return new MemoryBirCheckpointResult(extracted.Validation, semantic, null);
            var bir = extracted.Bir ?? throw new InvalidDataException("Memory frontend omitted typed BIR.");
            // A checkpoint is published only if the replay backend reproduces the admitted design.
            // This also keeps old and newly supported RAM profiles from saving an unusable entry.
            var replay = frontend.MaterializeMemoryBir(frozen, bir, ct);
            if (!replay.Accepted || replay.Validated is not { } restored ||
                extracted.Validation.Validated?.CanonicalDigest != restored.CanonicalDigest)
                throw new InvalidDataException("Memory BIR did not reproduce the admitted canonical HWIR.");
            var graph = Graph(bir);
            return new MemoryBirCheckpointResult(extracted.Validation, graph, store.Retain(graph, bir, ct));
        }, token);
    }
}