using CircuitWeave.Contracts;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Orchestration;

public enum CompositionOutcome { Reused, Prepared, Canceled, Failed }

public sealed record CompositionMeasurement(Guid BatchId, string BirSha256, string CompositionSha256,
    CompositionOutcome Outcome, bool SlotHit, bool SlotAvailable, bool InvokedPreparation, TimeSpan GateWait,
    TimeSpan PreparationElapsed)
{
    /// <summary>Single-variant operations have no batch identity.</summary>
    public bool IsBatch => BatchId != Guid.Empty;
}

/// <summary>Measured composition operations and the latest operation's identity.</summary>
public readonly record struct CompositionMetrics(long SlotHits, long SlotMisses, long SlotBypasses,
    long PlanHits, long PreparationCalls, long Canceled, long Failed, TimeSpan GateWait,
    TimeSpan PreparationElapsed, CompositionMeasurement? Latest);

internal sealed class CompositionMeasurements
{
    private readonly object gate = new();
    private CompositionMetrics totals;
    internal CompositionMetrics Read() { lock (gate) return totals; }
    private static TimeSpan AddDuration(TimeSpan a, TimeSpan b) =>
        TimeSpan.FromTicks(a.Ticks > long.MaxValue - b.Ticks ? long.MaxValue : a.Ticks + b.Ticks);
    internal void Record(CompositionMeasurement value)
    {
        lock (gate)
        {
            totals = new(totals.SlotHits + (value.SlotHit ? 1 : 0),
                totals.SlotMisses + (value.SlotAvailable && !value.SlotHit ? 1 : 0),
                totals.SlotBypasses + (value.IsBatch && !value.SlotAvailable ? 1 : 0),
                totals.PlanHits + (value.Outcome == CompositionOutcome.Reused ? 1 : 0),
                totals.PreparationCalls + (value.InvokedPreparation ? 1 : 0),
                totals.Canceled + (value.Outcome == CompositionOutcome.Canceled ? 1 : 0),
                totals.Failed + (value.Outcome == CompositionOutcome.Failed ? 1 : 0),
                AddDuration(totals.GateWait, value.GateWait), AddDuration(totals.PreparationElapsed, value.PreparationElapsed), value);
        }
    }
}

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
            if (_materialized.TryGetValue(key, out ClockedCandidate? existing))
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
    internal sealed class BatchCompositions(CompositionMeasurements measurements)
    {
        internal Guid Id { get; } = Guid.NewGuid();
        internal void Record(CompositionMeasurement value) => measurements.Record(value);
        private readonly Dictionary<(string Bir, HardwareScheduleRequest Constraints), string> keys = new();
        internal sealed class Slot
        {
            internal readonly SemaphoreSlim Gate = new(1, 1);
            internal WeakReference<PreparedHardwareSchedule>? Plan;
        }
        private readonly Dictionary<string, Slot> slots = new(StringComparer.Ordinal);

        internal Slot? FindSlot(string key, out bool hit)
        {
            lock (keys)
            {
                hit = slots.TryGetValue(key, out Slot? slot);
                if (hit) return slot;
                if (slots.Count >= 64) return null;
                return slots[key] = new Slot();
            }
        }

        internal string Key(CompilerStageKey bir, HardwareScheduleRequest constraints)
        {
            lock (keys)
            {
                if (!keys.TryGetValue((bir.Digest, constraints), out string? key))
                {
                    key = CompositionKey(bir, constraints);
                    if (keys.Count < 64) keys.Add((bir.Digest, constraints), key);
                }
                return key;
            }
        }
    }

    private static string CompositionKey(CompilerStageKey bir, HardwareScheduleRequest constraints) =>
        CompilerStageGraph.Hash("composition", new { bir.Digest, Constraints = constraints });

    internal async Task<PreparedHardwareSchedule> PrepareAsync(HardwareSchedulingStages stages,
        HardwareScheduleRequest constraints, CompilerStageKey bir, CancellationToken token,
        BatchCompositions? compositions = null, CompositionMeasurements? singleMeasurements = null)
    {
        // The legacy joint-result certificate also binds the specific request envelope.
        // Forwarding policy changes physical storage only. Both variants can share
        // this exact composition but each certificate must still be checked.
        string key = token.IsCancellationRequested ? CompositionKey(bir, constraints) :
            compositions?.Key(bir, constraints) ?? CompositionKey(bir, constraints);
        bool slotHit = false;
        BatchCompositions.Slot? slot = null;
        bool acquired = false, invoked = false;
        TimeSpan wait = default, elapsed = default;
        CompositionOutcome outcome = CompositionOutcome.Failed;
        try
        {
            token.ThrowIfCancellationRequested();
            slot = compositions?.FindSlot(key, out slotHit);
            if (slot is not null)
            {
                long start = Stopwatch.GetTimestamp();
                try
                {
                    await slot.Gate.WaitAsync(token).ConfigureAwait(false);
                    acquired = true;
                }
                finally { wait = Stopwatch.GetElapsedTime(start); }
            }
            token.ThrowIfCancellationRequested();
            if (slot?.Plan is { } previous && previous.TryGetTarget(out PreparedHardwareSchedule? existing))
            {
                outcome = CompositionOutcome.Reused;
                return existing;
            }
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                if (_prepared is { } hit && hit.Key == key)
                {
                    if (slot is not null) slot.Plan = new(hit.Problem);
                    outcome = CompositionOutcome.Reused;
                    return hit.Problem;
                }
            }
            invoked = true;
            bool measure = compositions is not null || singleMeasurements is not null;
            long prepareStart = measure ? Stopwatch.GetTimestamp() : 0;
            PreparedHardwareSchedule prepared;
            try { prepared = await stages.PrepareAsync(this, constraints, token).ConfigureAwait(false); }
            finally
            {
                if (measure) elapsed = Stopwatch.GetElapsedTime(prepareStart);
            }
            token.ThrowIfCancellationRequested();
            lock (_gate) _prepared = (key, prepared);
            if (slot is not null) slot.Plan = new(prepared);
            outcome = CompositionOutcome.Prepared;
            return prepared;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = CompositionOutcome.Canceled;
            throw;
        }
        finally
        {
            if (acquired) slot!.Gate.Release();
            compositions?.Record(new(compositions.Id, bir.Digest, key, outcome, slotHit, slot is not null, invoked, wait, elapsed));
            if (compositions is null)
                singleMeasurements?.Record(new(Guid.Empty, bir.Digest, key, outcome, slotHit, false, invoked, wait, elapsed));
        }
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

public enum CompilerStep { Semantic, Bir, Architecture, Schedule, Hwir, Rtl, Publication, Elastic, RuntimeEvidence }

public sealed record CompilerStageKey(CompilerStep Step, string Digest, ImmutableArray<string> Dependencies);

public sealed record CompilerStageGraph(ImmutableArray<CompilerStageKey> Keys)
{
    internal static string Hash(string domain, object value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value })));

    internal static string Hash(string domain, object value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using HashingOutput output = new(token);
        JsonSerializer.Serialize(output, new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value });
        token.ThrowIfCancellationRequested();
        return Convert.ToHexStringLower(output.GetHash());
    }

    private sealed class HashingOutput(CancellationToken token) : Stream
    {
        private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        internal byte[] GetHash() => hash.GetHashAndReset();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => token.ThrowIfCancellationRequested();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) hash.Dispose();
            base.Dispose(disposing);
        }
    }

    internal CompilerStageGraph Add(CompilerStep step, object inputs, params CompilerStep[] parents)
    {
        if (Keys.Any(key => key.Step == step)) throw new InvalidDataException("Duplicate compiler stage.");
        ImmutableArray<string> dependencies = parents.Select(p => Keys.Single(k => k.Step == p).Digest).ToImmutableArray();
        string key = Hash(step.ToString(), new { Dependencies = dependencies, Inputs = inputs });
        CompilerStageGraph graph = new CompilerStageGraph(Keys.Add(new(step, key, dependencies)));
        graph.Validate();
        return graph;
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
        Dictionary<CompilerStep, string> seen = new Dictionary<CompilerStep, string>();
        HashSet<string> digests = new HashSet<string>(StringComparer.Ordinal);
        int prior = -1;
        foreach (CompilerStageKey? key in Keys)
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
                CompilerStep.RuntimeEvidence when seen.Count == 6 && seen.ContainsKey(CompilerStep.Semantic) &&
                    seen.ContainsKey(CompilerStep.Bir) && seen.ContainsKey(CompilerStep.Architecture) &&
                    seen.ContainsKey(CompilerStep.Schedule) && seen.ContainsKey(CompilerStep.Hwir) &&
                    seen.ContainsKey(CompilerStep.Rtl) => [CompilerStep.Rtl],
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
        Dictionary<CompilerStep, CompilerStageKey> old = Keys.ToDictionary(key => key.Step);
        Dictionary<CompilerStep, CompilerStageKey> current = next.Keys.ToDictionary(key => key.Step);
        ImmutableArray<CompilerStep>.Builder invalidated = ImmutableArray.CreateBuilder<CompilerStep>();
        // Architecture and schedule are siblings. Only invalidate actual descendants.
        HashSet<string> changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (CompilerStep step in Enum.GetValues<CompilerStep>())
        {
            bool had = old.TryGetValue(step, out CompilerStageKey? previous);
            bool has = current.TryGetValue(step, out CompilerStageKey? replacement);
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
