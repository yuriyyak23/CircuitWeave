using CircuitWeave.Contracts;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Orchestration;

/// <summary>Only the admission path constructs this handle. Physical plans never mutate the projections.</summary>
public sealed class HardwareSemanticGraph
{
    internal HardwareSemanticGraph(string inputs, HwToolchainIdentity toolchain, ImmutableArray<ScheduleRootSource> bindings,
        ImmutableArray<BehavioralScheduleProjectionResult> sources)
    {
        InputsId = inputs;
        Toolchain = toolchain;
        RootBindings = bindings;
        Roots = [.. bindings.Select(r => r.Binding.BindingId)];
        SemanticContract = bindings[0].Binding.Hardware.SemanticId;
        ImplementationId = CompilerStageGraph.Hash("implementations", bindings.Select(r =>
            new { r.Binding.BindingId, r.Binding.Implementation, r.Binding.Policy.Target }));
        Sources = sources;
        SemanticId = CompilerStageGraph.Hash("semantic", sources.Select((s, i) =>
            new
            {
                Root = Roots[i], s.Projection!.SymbolDigest, s.Projection.TypedBodyDigest,
                bindings[i].Binding.Hardware.SemanticId, bindings[i].Binding.Hardware.ResultWidth,
                bindings[i].Binding.Hardware.Overflow, bindings[i].Binding.Hardware.Signedness,
                bindings[i].Binding.Policy.LanguageProfile
            }));
        BirId = CompilerStageGraph.Hash("bir", new { SemanticId, Bodies = sources.Select(s => s.Projection!.BehavioralDigest) });
    }

    // Keep only the last composed problem. A graph never owns solver evidence or
    // publication state. Alternating variants still share the expensive Roslyn projection.
    private readonly object _gate = new();
    private (string Key, PreparedHardwareSchedule Problem)? _prepared;
    private readonly Dictionary<string, ClockedCandidate> _materialized = new(StringComparer.Ordinal);
    private const int MaxMaterializedBytes = 16 * 1024 * 1024;

    internal ClockedCandidate? FindMaterialization(string key)
    {
        lock (_gate) return _materialized.GetValueOrDefault(key);
    }

    internal void RememberMaterialization(string key, ClockedCandidate candidate, CancellationToken token)
    {
        if (candidate.HwirLength > MaxMaterializedBytes) return;
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            if (_materialized.TryGetValue(key, out var existing))
            {
                if (existing.HwirSha256 != candidate.HwirSha256)
                    throw new InvalidDataException("Inconsistent materialization for the same architecture and schedule.");
                return;
            }
            while (_materialized.Count >= 4 ||
                _materialized.Values.Sum(item => item.HwirLength) > MaxMaterializedBytes - candidate.HwirLength)
                _materialized.Remove(_materialized.Keys.Min(StringComparer.Ordinal)!);
            _materialized.Add(key, candidate.WithoutRtl());
        }
    }

    // A single batch is bounded to 64 variants. Only the keys are held
    // strongly, so preflight cannot retain an entire batch of large designs.
    internal sealed class BatchCompositions
    {
        private readonly Dictionary<(string Bir, HardwareScheduleRequest Constraints), string> keys = new();
        internal readonly Dictionary<string, WeakReference<PreparedHardwareSchedule>> Plans = new(StringComparer.Ordinal);

        internal string Key(CompilerStageKey bir, HardwareScheduleRequest constraints)
        {
            lock (keys)
            {
                if (!keys.TryGetValue((bir.Digest, constraints), out var key))
                {
                    key = CompositionKey(bir, constraints);
                    keys.Add((bir.Digest, constraints), key);
                }
                return key;
            }
        }
    }

    private static string CompositionKey(CompilerStageKey bir, HardwareScheduleRequest constraints) =>
        CompilerStageGraph.Hash("composition", new { bir.Digest, Constraints = constraints });

    internal async Task<PreparedHardwareSchedule> PrepareAsync(HardwareSchedulingStages stages,
        HardwareScheduleRequest constraints, CompilerStageKey bir, CancellationToken token,
        BatchCompositions? compositions = null)
    {
        // The legacy joint-result certificate also binds the specific request envelope.
        // Forwarding policy changes physical storage only. Both variants can share
        // this exact composition but each certificate must still be checked.
        token.ThrowIfCancellationRequested();
        string key = compositions?.Key(bir, constraints) ?? CompositionKey(bir, constraints);
        var batch = compositions?.Plans;
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            if (batch is not null && batch.TryGetValue(key, out var previous) &&
                previous.TryGetTarget(out var existing)) return existing;
            if (_prepared is { } hit && hit.Key == key)
            {
                if (batch is not null) batch[key] = new(hit.Problem);
                return hit.Problem;
            }
        }
        var prepared = await stages.PrepareAsync(this, constraints, token).ConfigureAwait(false);
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            _prepared = (key, prepared);
            if (batch is not null) batch[key] = new(prepared);
        }
        return prepared;
    }

    internal ImmutableArray<ScheduleRootSource> RootBindings { get; }
    internal (object StoreIdentity, string Digest, CompilerStageGraph Stages, HardwareVariantCompiler.Checkpoint Payload)? Resume { get; set; }
    internal string ImplementationId { get; }
    internal string SemanticContract { get; }
    public string InputsId { get; }
    public HwToolchainIdentity Toolchain { get; }
    public string SemanticId { get; }
    public string BirId { get; }
    public ImmutableArray<string> Roots { get; }
    internal ImmutableArray<BehavioralScheduleProjectionResult> Sources { get; }
}

public enum CompilerStep { Semantic, Bir, Architecture, Schedule, Hwir, Rtl, Publication, Elastic }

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
        string publicationPolicy, string inventorySha256)
    {
        Validate();
        if (Keys[^1].Step is not (CompilerStep.Hwir or CompilerStep.Rtl) ||
            !Digest(requestSha256) || !Digest(evidenceSha256) || !Digest(inventorySha256) ||
            string.IsNullOrWhiteSpace(publicationPolicy))
            throw new InvalidDataException("Publication requires a terminal HWIR or RTL graph, policy and canonical SHA-256 pins.");
        return Add(CompilerStep.Publication, new { requestSha256, evidenceSha256, publicationPolicy, inventorySha256 },
            Keys[^1].Step == CompilerStep.Rtl ? [CompilerStep.Hwir, CompilerStep.Rtl] : [CompilerStep.Hwir]);
    }

    internal void Validate()
    {
        if (Keys.IsDefaultOrEmpty || Keys.Length > Enum.GetValues<CompilerStep>().Length)
            throw new InvalidDataException("Invalid compiler stage graph size.");
        var seen = new Dictionary<CompilerStep, string>();
        var digests = new HashSet<string>(StringComparer.Ordinal);
        int prior = -1;
        foreach (var key in Keys)
        {
            if (key is null || !Enum.IsDefined(key.Step) || (int)key.Step <= prior ||
                !Digest(key.Digest) || !digests.Add(key.Digest) || key.Dependencies.IsDefault)
                throw new InvalidDataException("Invalid compiler stage key.");
            CompilerStep[] parents = key.Step switch
            {
                CompilerStep.Semantic => [],
                CompilerStep.Bir => [CompilerStep.Semantic],
                CompilerStep.Architecture or CompilerStep.Schedule => [CompilerStep.Bir],
                CompilerStep.Hwir when seen.ContainsKey(CompilerStep.Schedule) => [CompilerStep.Architecture, CompilerStep.Schedule],
                CompilerStep.Hwir => [CompilerStep.Architecture],
                CompilerStep.Rtl => [CompilerStep.Hwir],
                CompilerStep.Elastic when seen.ContainsKey(CompilerStep.Schedule) && !seen.ContainsKey(CompilerStep.Publication) => [CompilerStep.Rtl],
                CompilerStep.Publication when seen.ContainsKey(CompilerStep.Rtl) => [CompilerStep.Hwir, CompilerStep.Rtl],
                CompilerStep.Publication => [CompilerStep.Hwir],
                _ => throw new InvalidDataException("Unknown compiler stage.")
            };
            if (parents.Any(parent => !seen.ContainsKey(parent)) ||
                !key.Dependencies.SequenceEqual(parents.Select(parent => seen[parent]), StringComparer.Ordinal))
                throw new InvalidDataException("Invalid compiler stage dependencies.");
            seen.Add(key.Step, key.Digest);
            prior = (int)key.Step;
        }
    }

    internal static bool Digest(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    public ImmutableArray<CompilerStep> InvalidatedBy(CompilerStageGraph next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Validate();
        next.Validate();
        // A stage is reusable only when its full key and dependency chain match.
        // Report invalidation in pipeline order so callers can drop downstream state.
        var old = Keys.ToDictionary(key => key.Step);
        var current = next.Keys.ToDictionary(key => key.Step);
        var invalidated = ImmutableArray.CreateBuilder<CompilerStep>();
        // Architecture and schedule are siblings. Only invalidate actual descendants.
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (CompilerStep step in Enum.GetValues<CompilerStep>())
        {
            bool had = old.TryGetValue(step, out var previous);
            bool has = current.TryGetValue(step, out var replacement);
            if (had != has || (had && (previous!.Digest != replacement!.Digest ||
                !previous.Dependencies.SequenceEqual(replacement.Dependencies) ||
                previous.Dependencies.Any(changed.Contains))))
            {
                invalidated.Add(step);
                if (had) changed.Add(previous!.Digest);
                if (has) changed.Add(replacement!.Digest);
            }
        }
        return invalidated.ToImmutable();
    }
}
