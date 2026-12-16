using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Orchestration;

/// <summary>Only the admission path constructs this handle. Physical plans never mutate the projections.</summary>
public sealed class HardwareSemanticGraph
{
    internal HardwareSemanticGraph(string inputs, ImmutableArray<string> roots, ImmutableArray<BehavioralScheduleProjectionResult> sources)
    {
        InputsId = inputs;
        Roots = roots;
        Sources = sources;
        SemanticId = CompilerStageGraph.Hash("semantic", sources.Select((s, i) =>
            new { Root = roots[i], s.Projection!.SymbolDigest, s.Projection.TypedBodyDigest }));
        BirId = CompilerStageGraph.Hash("bir", new { SemanticId, Bodies = sources.Select(s => s.Projection!.BehavioralDigest) });
    }

    // Keep only the last composed problem. A graph never owns solver evidence or
    // publication state. Alternating variants still share the expensive Roslyn projection.
    private readonly object _gate = new();
    private (string Key, PreparedHardwareSchedule Problem)? _prepared;

    internal async Task<PreparedHardwareSchedule> PrepareAsync(HardwareSchedulingStages stages,
        HardwareScheduleRequest constraints, CompilerStageKey bir, CancellationToken token)
    {
        // The legacy joint-result certificate also binds the specific request envelope.
        // Forwarding policy changes physical storage only. Both variants can share
        // this exact composition but each certificate must still be checked.
        string key = CompilerStageGraph.Hash("composition", new { bir.Digest, Constraints = constraints });
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            if (_prepared is { } hit && hit.Key == key) return hit.Problem;
        }
        var prepared = await stages.PrepareAsync(this, constraints, token).ConfigureAwait(false);
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            _prepared = (key, prepared);
        }
        return prepared;
    }

    public string InputsId { get; }
    public string SemanticId { get; }
    public string BirId { get; }
    public ImmutableArray<string> Roots { get; }
    internal ImmutableArray<BehavioralScheduleProjectionResult> Sources { get; }
}

public enum CompilerStep { Semantic, Bir, Architecture, Schedule, Hwir, Rtl, Publication }

public sealed record CompilerStageKey(CompilerStep Step, string Digest, ImmutableArray<string> Dependencies);

public sealed record CompilerStageGraph(ImmutableArray<CompilerStageKey> Keys)
{
    internal static string Hash(string domain, object value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value })));

    internal CompilerStageGraph Add(CompilerStep step, object inputs, params CompilerStep[] parents)
    {
        var dependencies = parents.Select(p => Keys.Single(k => k.Step == p).Digest).ToImmutableArray();
        var key = Hash(step.ToString(), new { Dependencies = dependencies, Inputs = inputs });
        return new(Keys.Add(new(step, key, dependencies)));
    }

    public CompilerStageGraph ForPublication(string requestSha256, string evidenceSha256,
        string publicationPolicy, string inventorySha256) =>
        Add(CompilerStep.Publication, new { requestSha256, evidenceSha256, publicationPolicy, inventorySha256 },
            Keys.Any(k => k.Step == CompilerStep.Rtl) ? [CompilerStep.Hwir, CompilerStep.Rtl] : [CompilerStep.Hwir]);

    public ImmutableArray<CompilerStep> InvalidatedBy(CompilerStageGraph next) =>
        [.. Keys.Concat(next.Keys).Where(key => !next.Keys.Any(n => n.Digest == key.Digest) ||
            !Keys.Any(old => old.Digest == key.Digest)).Select(k => k.Step).Distinct()];
}
