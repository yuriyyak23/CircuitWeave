using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Verification.Scheduling;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Orchestration;

/// <summary>Unpublished elastic stage and its content-addressed checkpoint.</summary>
public sealed record ElasticStageResult(ElasticPipelineCandidate Candidate, CompilerStageGraph Stages,
    string CheckpointSha256)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal ElasticTransferAuthorization? TransferAuthorization { get; init; }

    /// <summary>Replay an independently captured transfer trace against this exact retained wrapper.</summary>
    public ElasticTransferReplayResult ReplayRetainedTransfers(ElasticTransferInputs input,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ElasticTransferAuthorization authorization = TransferAuthorization ??
            throw new InvalidDataException("Elastic result was not issued from a retained checkpoint.");
        if (!ReferenceEquals(Candidate, authorization.Candidate) ||
            !ReferenceEquals(Stages, authorization.Stages) ||
            !StringComparer.Ordinal.Equals(CheckpointSha256, authorization.CheckpointSha256) ||
            !ReferenceEquals(Candidate.HandshakePlan, authorization.Plan))
            throw new InvalidDataException("Elastic result no longer matches its retained checkpoint authorization.");
        return ElasticTransferReplay.Replay(authorization.Plan, input, authorization.OriginalInvocation, token);
    }
}

internal sealed class ElasticTransferAuthorization(ElasticPipelineCandidate candidate, CompilerStageGraph stages,
    string checkpointSha256, ElasticHandshakePlan plan, Guid originalInvocation)
{
    internal ElasticPipelineCandidate Candidate { get; } = candidate;
    internal CompilerStageGraph Stages { get; } = stages;
    internal string CheckpointSha256 { get; } = checkpointSha256;
    internal ElasticHandshakePlan Plan { get; } = plan;
    internal Guid OriginalInvocation { get; } = originalInvocation;
}

public sealed partial class HardwareCompiler
{
    /// <summary>Retain the exact wrapper and its parent stage graph in the compiler store.</summary>
    public async Task<ElasticStageResult> RetainElasticAsync(
        CompilationResult<HardwareVariantResult> compilation, string wrapperModule, int outputStages,
        CompilerStageStore store, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ValidateElasticParent(compilation, store, token);
        ElasticPipelineCandidate candidate = await clocked.LowerElasticAsync(compilation, request, snapshot, wrapperModule, token, outputStages)
            .ConfigureAwait(false);
        ElasticHandshakePlan plan = candidate.HandshakePlan ?? throw new InvalidDataException("Missing elastic plan.");
        CompilerStageGraph graph = compilation.Profile.Stages;
        graph.Validate();
        if (graph.Keys[^1].Step != CompilerStep.Rtl) throw new InvalidDataException("Missing RTL parent.");
        byte[] sidecar = plan.EncodeCheckpoint();
        byte[] wrapper = Encoding.UTF8.GetBytes(candidate.WrapperSystemVerilog);
        CompilerStageGraph next = graph.Add(CompilerStep.Elastic, new { plan.ArchitectureSha256, candidate.WrapperSha256 },
            CompilerStep.Rtl);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new ElasticCheckpoint(
            "circuitweave.elastic-checkpoint/v1", wrapperModule, outputStages, plan.ArchitectureSha256,
            compilation.Profile.CheckpointSha256!, sidecar, wrapper));
        string address = store.Retain(next, payload, token);
        return Authorize(candidate, next, address, compilation.Invocation);
    }

    private sealed record ElasticCheckpoint(string Schema, string WrapperModule, int OutputStages,
        string ArchitectureSha256, string CoreCheckpointSha256, byte[] Sidecar, byte[] Wrapper);

    private void ValidateElasticParent(CompilationResult<HardwareVariantResult> compilation,
        CompilerStageStore store, CancellationToken token)
    {
        compilation.RequireStageStop(CompilerStep.Rtl, request, snapshot, true);
        HardwareVariantResult parent = compilation.Profile;
        (CompilerStageGraph? graph, byte[]? bytes) = store.Open(parent.CheckpointSha256!, token);
        if (!HardwareVariantCompiler.SameGraph(graph, parent.Stages))
            throw new InvalidDataException("Elastic RTL parent graph differs from the issued compilation.");
        HardwareVariantCompiler.Checkpoint payload = HardwareVariantCompiler.ReadCheckpoint(graph, bytes);
        if (payload.Semantic is null || payload.Architecture is null ||
            !payload.Hwir.AsSpan().SequenceEqual(parent.Candidate!.CopyHwir()) ||
            !payload.Rtl.AsSpan().SequenceEqual(parent.Candidate.CopyRtl()))
            throw new InvalidDataException("Elastic RTL parent is incomplete or differs from the issued artifacts.");
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Open an owned checkpoint and reproduce the wrapper from the current issued RTL.
    /// The caller supplies the current invocation's candidate and an independently pinned address.</summary>
    public async Task<ElasticStageResult> OpenElasticAsync(
        CompilationResult<HardwareVariantResult> compilation, CompilerStageStore store, string checkpointSha256,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ValidateElasticParent(compilation, store, token);
        (CompilerStageGraph? graph, byte[]? bytes) = store.Open(checkpointSha256, token);
        graph.Validate();
        if (graph.Keys[^1].Step != CompilerStep.Elastic || graph.Keys.Length != compilation.Profile.Stages.Keys.Length + 1)
            throw new InvalidDataException("Expected an elastic checkpoint with an exact RTL parent.");
        for (int i = 0; i < compilation.Profile.Stages.Keys.Length; i++)
        {
            CompilerStageKey a = graph.Keys[i];
            CompilerStageKey b = compilation.Profile.Stages.Keys[i];
            if (a.Step != b.Step || a.Digest != b.Digest || !a.Dependencies.SequenceEqual(b.Dependencies))
                throw new InvalidDataException("Elastic checkpoint parent differs from the issued compilation.");
        }
        ElasticCheckpoint saved = DecodeElastic(bytes);
        if (saved.CoreCheckpointSha256 != compilation.Profile.CheckpointSha256)
            throw new InvalidDataException("Elastic RTL parent address mismatch.");
        return await ReplayAsync(compilation, graph, saved, checkpointSha256, token).ConfigureAwait(false);
    }

    /// <summary>Recover the fixed core from an exact elastic address without source extraction.
    /// The caller must compile against the returned RTL checkpoint and call OpenElasticAsync
    /// to verify the wrapper against the newly issued result.</summary>
    public async Task<(HardwareSemanticGraph Graph, string CheckpointSha256)> ResumeElasticParentAsync(
        ImmutableArray<ScheduleRootSource> roots, CompilerStageStore store, string address,
        string wrapperModule, int outputStages, ScheduleCertificate? approved, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        (CompilerStageGraph? graph, byte[]? bytes) = store.Open(address, token);
        graph.Validate();
        if (graph.Keys[^1].Step != CompilerStep.Elastic)
            throw new InvalidDataException("Expected an elastic checkpoint.");
        ElasticCheckpoint saved = DecodeElastic(bytes);
        if (saved.WrapperModule != wrapperModule || saved.OutputStages != outputStages)
            throw new InvalidDataException("Elastic checkpoint topology differs from the requested topology.");
        HardwareSemanticGraph parent = await AnalyzeAsync(roots, store, saved.CoreCheckpointSha256, token).ConfigureAwait(false);
        if (parent.Resume is not { } entry || entry.Stages.Keys[^1].Step != CompilerStep.Rtl ||
            !HardwareVariantCompiler.SameGraph(new(graph.Keys.RemoveAt(graph.Keys.Length - 1)), entry.Stages) ||
            entry.Payload.Architecture is null || entry.Payload.Hwir is not { Length: > 0 } hwir ||
            entry.Payload.Rtl is not { Length: > 0 } rtl ||
            entry.Payload.Certificate is not { } certificate ||
            approved is not null && (approved.ProblemDigest != certificate.ProblemDigest ||
                approved.Assignments.IsDefaultOrEmpty || !approved.Assignments.SequenceEqual(certificate.Assignments)))
            throw new InvalidDataException("Elastic replay requires the exact retained RTL parent and schedule.");
        ValidateElasticSidecar(graph, saved, Sha(hwir), Sha(rtl));
        token.ThrowIfCancellationRequested();
        return (parent, saved.CoreCheckpointSha256);
    }

    private static ElasticCheckpoint DecodeElastic(byte[] bytes)
    {
        ElasticCheckpoint saved = JsonSerializer.Deserialize<ElasticCheckpoint>(bytes, new JsonSerializerOptions
        {
            AllowDuplicateProperties = false, RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true, MaxDepth = 4,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Missing elastic checkpoint.");
        if (saved.Schema != "circuitweave.elastic-checkpoint/v1" || saved.OutputStages is < 0 or > 16 ||
            !HardwareBuildSession.IsSha256(saved.CoreCheckpointSha256) ||
            !HardwareBuildSession.IsSha256(saved.ArchitectureSha256) ||
            saved.Sidecar.Length is < 1 or > 4194304 || saved.Wrapper.Length == 0 ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(saved)))
            throw new InvalidDataException("Invalid elastic checkpoint.");
        return saved;
    }

    private async Task<ElasticStageResult> ReplayAsync(CompilationResult<HardwareVariantResult> compilation,
        CompilerStageGraph graph, ElasticCheckpoint saved, string checkpointSha256, CancellationToken token)
    {
        ClockedCandidate parent = compilation.Profile.Candidate ?? throw new InvalidDataException("Missing elastic RTL parent.");
        Guid original = ValidateElasticSidecar(graph, saved, parent.HwirSha256,
            parent.RtlSha256 ?? throw new InvalidDataException("Missing elastic parent RTL digest."));
        token.ThrowIfCancellationRequested();
        ElasticPipelineCandidate candidate = await clocked.LowerElasticAsync(compilation, request, snapshot, saved.WrapperModule, token, saved.OutputStages)
            .ConfigureAwait(false);
        ElasticHandshakePlan plan = candidate.HandshakePlan ?? throw new InvalidDataException("Missing elastic plan.");
        if (saved.ArchitectureSha256 != plan.ArchitectureSha256 ||
            !saved.Wrapper.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(candidate.WrapperSystemVerilog)))
            throw new InvalidDataException("Elastic checkpoint differs from the re-emitted architecture.");
        // A new invocation has a different sidecar. Compare the canonical bytes
        // using the original invocation after re-emitting the wrapper.
        byte[] canonical = plan.EncodeCheckpointForInvocation(original);
        if (!canonical.AsSpan().SequenceEqual(saved.Sidecar))
            throw new InvalidDataException("Noncanonical elastic sidecar.");
        token.ThrowIfCancellationRequested();
        return Authorize(candidate, graph, checkpointSha256, original);
    }

    private static ElasticStageResult Authorize(ElasticPipelineCandidate candidate, CompilerStageGraph graph,
        string checkpointSha256, Guid originalInvocation)
    {
        ElasticHandshakePlan plan = candidate.HandshakePlan ??
            throw new InvalidDataException("Missing elastic plan.");
        if (originalInvocation == Guid.Empty)
            throw new InvalidDataException("Elastic checkpoint has no valid original invocation.");
        return new ElasticStageResult(candidate, graph, checkpointSha256)
        {
            TransferAuthorization = new(candidate, graph, checkpointSha256, plan, originalInvocation)
        };
    }

    private Guid ValidateElasticSidecar(CompilerStageGraph graph, ElasticCheckpoint saved, string hwir, string rtl)
    {
        string wrapperSha256 = Sha(saved.Wrapper);
        using JsonDocument doc = JsonDocument.Parse(saved.Sidecar,
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 16 });
        JsonElement root = doc.RootElement;
        if (root.GetProperty("schema").GetString() != "circuitweave.fixed-pipeline-elastic/v1" ||
            root.GetProperty("architectureSha256").GetString() != saved.ArchitectureSha256 ||
            root.GetProperty("requestSha256").GetString() != request ||
            root.GetProperty("snapshotSha256").GetString() != snapshot ||
            root.GetProperty("coreHwirSha256").GetString() != hwir ||
            root.GetProperty("coreRtlSha256").GetString() != rtl ||
            root.GetProperty("wrapperSha256").GetString() != wrapperSha256 ||
            root.GetProperty("wrapperModule").GetString() != saved.WrapperModule ||
            root.GetProperty("outputStages").GetInt32() != saved.OutputStages ||
            !Guid.TryParseExact(root.GetProperty("invocation").GetString(), "D", out Guid original) || original == Guid.Empty)
            throw new InvalidDataException("Elastic sidecar differs from the retained RTL parent or wrapper.");
        CompilerStageGraph expected = new CompilerStageGraph(graph.Keys.RemoveAt(graph.Keys.Length - 1))
            .Add(CompilerStep.Elastic, new { saved.ArchitectureSha256, WrapperSha256 = wrapperSha256 }, CompilerStep.Rtl);
        if (expected.Keys[^1].Digest != graph.Keys[^1].Digest)
            throw new InvalidDataException("Elastic stage key differs from checkpoint contents.");
        return original;
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
