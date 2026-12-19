using System.Text;
using System.Text.Json;

namespace CircuitWeave.Orchestration;

/// <summary>Unpublished elastic stage and its content-addressed checkpoint.</summary>
public sealed record ElasticStageResult(ElasticPipelineCandidate Candidate, CompilerStageGraph Stages,
    string CheckpointSha256);

public sealed partial class HardwareCompiler
{
    /// <summary>Retain the exact wrapper and its parent stage graph in the compiler store.</summary>
    public async Task<ElasticStageResult> RetainElasticAsync(
        CompilationResult<HardwareVariantResult> compilation, string wrapperModule, int outputStages,
        CompilerStageStore store, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ValidateElasticParent(compilation, store, token);
        var candidate = await clocked.LowerElasticAsync(compilation, request, snapshot, wrapperModule, token, outputStages)
            .ConfigureAwait(false);
        var plan = candidate.HandshakePlan ?? throw new InvalidDataException("Missing elastic plan.");
        var graph = compilation.Profile.Stages;
        graph.Validate();
        if (graph.Keys[^1].Step != CompilerStep.Rtl) throw new InvalidDataException("Missing RTL parent.");
        var sidecar = plan.EncodeCheckpoint();
        var wrapper = Encoding.UTF8.GetBytes(candidate.WrapperSystemVerilog);
        var next = graph.Add(CompilerStep.Elastic, new { plan.ArchitectureSha256, candidate.WrapperSha256 },
            CompilerStep.Rtl);
        var payload = JsonSerializer.SerializeToUtf8Bytes(new ElasticCheckpoint(
            "circuitweave.elastic-checkpoint/v1", wrapperModule, outputStages, plan.ArchitectureSha256,
            compilation.Profile.CheckpointSha256!, sidecar, wrapper));
        string address = store.Retain(next, payload, token);
        return new(candidate, next, address);
    }

    private sealed record ElasticCheckpoint(string Schema, string WrapperModule, int OutputStages,
        string ArchitectureSha256, string CoreCheckpointSha256, byte[] Sidecar, byte[] Wrapper);

    private void ValidateElasticParent(CompilationResult<HardwareVariantResult> compilation,
        CompilerStageStore store, CancellationToken token)
    {
        compilation.RequireStageStop(CompilerStep.Rtl, request, snapshot, true);
        var parent = compilation.Profile;
        var (graph, bytes) = store.Open(parent.CheckpointSha256!, token);
        if (!HardwareVariantCompiler.SameGraph(graph, parent.Stages))
            throw new InvalidDataException("Elastic RTL parent graph differs from the issued compilation.");
        var payload = HardwareVariantCompiler.ReadCheckpoint(graph, bytes);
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
        var (graph, bytes) = store.Open(checkpointSha256, token);
        graph.Validate();
        if (graph.Keys[^1].Step != CompilerStep.Elastic || graph.Keys.Length != compilation.Profile.Stages.Keys.Length + 1)
            throw new InvalidDataException("Expected an elastic checkpoint with an exact RTL parent.");
        for (int i = 0; i < compilation.Profile.Stages.Keys.Length; i++)
        {
            var a = graph.Keys[i];
            var b = compilation.Profile.Stages.Keys[i];
            if (a.Step != b.Step || a.Digest != b.Digest || !a.Dependencies.SequenceEqual(b.Dependencies))
                throw new InvalidDataException("Elastic checkpoint parent differs from the issued compilation.");
        }
        var saved = JsonSerializer.Deserialize<ElasticCheckpoint>(bytes, new JsonSerializerOptions
        {
            AllowDuplicateProperties = false, RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true, MaxDepth = 4,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Missing elastic checkpoint.");
        if (saved.Schema != "circuitweave.elastic-checkpoint/v1" || saved.OutputStages is < 0 or > 16 ||
            saved.CoreCheckpointSha256 != compilation.Profile.CheckpointSha256 ||
            saved.Sidecar.Length is < 1 or > 4194304 || saved.Wrapper.Length == 0 ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(saved)))
            throw new InvalidDataException("Invalid elastic checkpoint.");
        var candidate = await clocked.LowerElasticAsync(compilation, request, snapshot, saved.WrapperModule, token, saved.OutputStages)
            .ConfigureAwait(false);
        var plan = candidate.HandshakePlan ?? throw new InvalidDataException("Missing elastic plan.");
        // A new invocation has a different sidecar. Verify the stored sidecar against
        // its original invocation and compare stable architecture and emitted bytes.
        using var doc = JsonDocument.Parse(saved.Sidecar, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.GetProperty("schema").GetString() != "circuitweave.fixed-pipeline-elastic/v1" ||
            root.GetProperty("architectureSha256").GetString() != plan.ArchitectureSha256 ||
            root.GetProperty("requestSha256").GetString() != request ||
            root.GetProperty("snapshotSha256").GetString() != snapshot ||
            root.GetProperty("coreHwirSha256").GetString() != plan.HwirSha256 ||
            root.GetProperty("coreRtlSha256").GetString() != plan.RtlSha256 ||
            root.GetProperty("wrapperSha256").GetString() != candidate.WrapperSha256 ||
            saved.ArchitectureSha256 != plan.ArchitectureSha256 ||
            !saved.Wrapper.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(candidate.WrapperSystemVerilog)))
            throw new InvalidDataException("Elastic checkpoint differs from the re-emitted architecture.");
        var expected = new CompilerStageGraph(graph.Keys.RemoveAt(graph.Keys.Length - 1))
            .Add(CompilerStep.Elastic, new { plan.ArchitectureSha256, candidate.WrapperSha256 }, CompilerStep.Rtl);
        if (expected.Keys[^1].Digest != graph.Keys[^1].Digest)
            throw new InvalidDataException("Elastic stage key differs from checkpoint contents.");
        // Require canonical sidecar bytes, including every field, using its original invocation.
        var originalInvocation = root.GetProperty("invocation").GetString();
        if (!Guid.TryParseExact(originalInvocation, "D", out var original) || original == Guid.Empty)
            throw new InvalidDataException("Invalid elastic invocation.");
        var canonical = plan.EncodeCheckpointForInvocation(original);
        if (!canonical.AsSpan().SequenceEqual(saved.Sidecar))
            throw new InvalidDataException("Noncanonical elastic sidecar.");
        token.ThrowIfCancellationRequested();
        return new(candidate, graph, checkpointSha256);
    }
}