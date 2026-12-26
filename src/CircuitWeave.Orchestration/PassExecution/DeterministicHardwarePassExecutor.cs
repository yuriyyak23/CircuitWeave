using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration.PassExecution;

/// <summary>Declared effects are admission claims, not a proof of semantic equivalence.</summary>
[Flags]
public enum HardwareModulePassEffects
{
    None = 0,
    ReadModule = 1,
    ReadChildren = 2,
    WriteModule = 4,
    MutateSharedState = 8
}

public sealed record HardwareModulePassContext(
    string ModuleId, HwModule Module, IReadOnlyDictionary<string, HwModule> Children);

/// <summary>Only a module-local transformation is returned; no accepted RTL is produced.</summary>
public sealed record ExecutableHardwareModulePass(
    HardwarePassDefinition Definition,
    string Version,
    string OptionsSha256,
    HardwareModulePassEffects Effects,
    Func<HardwareModulePassContext, CancellationToken, Task<HwModule>> ExecuteAsync)
{
    // Explicit authoring metadata for CW-INT-07. A digest without its exact
    // options bytes is not sufficient for coordinator admission.
    public string? ExactOptions { get; init; }
    public string ProfileId { get; init; } = "p09/unqualified";
}

public sealed record HardwarePassRunOptions(
    int MaxConcurrency = 1,
    bool ReplayPurePasses = true,
    TimeSpan? WorkerTimeout = null)
{
    // Only the integrating Core Coordinator enables this per-wave semantic
    // validation and canonical journal. Old P09 research callers are unchanged.
    public bool CaptureCanonicalJournal { get; init; }
    public IHardwareIrValidator? SemanticValidator { get; init; }
}

public sealed record HardwareModulePassExecutionRecord(
    string PassId, int Wave, string ModuleId, bool CacheHit)
{
    public int PlanOrdinal { get; init; }
    public HardwarePassDependencyMode Mode { get; init; }
    public HardwareModulePassEffects Effects { get; init; }
    public string? PassVersion { get; init; }
    public string? ProfileId { get; init; }
    public string? ExactOptions { get; init; }
    public string? OptionsSha256 { get; init; }
    // Canonical single-module design projections include module, schema and
    // toolchain; they are identities, NEVER functional equivalence receipts.
    public string? OriginalCanonicalDigest { get; init; }
    public string? PostCanonicalDigest { get; init; }
    public IReadOnlyDictionary<string, string>? ChildCanonicalDigests { get; init; }
}

public sealed record HardwarePassExecutionJournal(
    string SchemaVersion, string OriginalDesignCanonicalDigest,
    string PostDesignCanonicalDigest,
    IReadOnlyList<HardwareModulePassExecutionRecord> Entries, string Sha256);

public sealed record HardwarePassRunResult(
    HwDesign CandidateDesign, IReadOnlyList<HardwareModulePassExecutionRecord> Records)
{
    public HardwarePassExecutionJournal? Journal { get; init; }
}

public sealed class HardwarePassExecutionException : InvalidOperationException
{
    public string Code { get; }

    public HardwarePassExecutionException(string code, string message)
        : base(code + ": " + message) => Code = code;
}

/// <summary>
/// Fail-closed, module-owned pass execution. Pass ordering and wave boundaries
/// come from the existing deterministic planner. No hardware equivalence is inferred.
/// </summary>
public sealed class DeterministicHardwarePassExecutor
{
    private readonly IHardwarePassPlanner _planner;

    public DeterministicHardwarePassExecutor(IHardwarePassPlanner? planner = null) =>
        _planner = planner ?? new DeterministicHardwarePassPlanner();

    public async Task<HardwarePassRunResult> RunAsync(
        HwDesign input,
        IReadOnlyList<ExecutableHardwareModulePass> passes,
        HardwarePassRunOptions? options = null,
        HardwarePassCacheConfiguration? cache = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(passes);
        options ??= new HardwarePassRunOptions();

        if (options.MaxConcurrency is < 1 or > 64 ||
            options.WorkerTimeout is { } duration &&
            (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(1)))
            throw Refuse("P09E001", "Concurrency must be 1..64 and worker timeout must be positive and at most one hour.");
        if (options.CaptureCanonicalJournal && options.SemanticValidator is null)
            throw Refuse("P09E011", "Canonical journal requires the Core-owned semantic HWIR validator.");

        // Freeze the descriptor sequence before any planning or worker scheduling.
        ExecutableHardwareModulePass[] runPasses = passes.ToArray();
        foreach (ExecutableHardwareModulePass? pass in runPasses)
            CheckDeclaration(pass, options);
        if (cache is not null)
        {
            if (!options.ReplayPurePasses)
                throw Refuse("P09E007",
                    "Cache admission requires replay auditing of pure passes.");
            PassContentCache.ValidateConfiguration(cache);
            if (runPasses.Any(p => p.Effects.HasFlag(HardwareModulePassEffects.MutateSharedState)))
                throw Refuse("P09E007",
                    "Shared-state mutating passes cannot use the module-local content cache.");
        }

        // The planner assumes non-null node and instance collections. Refuse
        // malformed HWIR before worker execution with a stable P09 diagnostic.
        if (input.Modules is null || input.Modules.Any(m =>
            m is null || m.Ports is null || m.Nodes is null || m.Instances is null ||
            m.Ports.Any(p => p is null) || m.Nodes.Any(n => n is null) ||
            m.Instances.Any(i => i is null || i.PortConnections is null ||
                i.Parameters is null) ||
            m.Nodes.OfType<HwInstanceNode>().Any(i =>
                i.PortConnections is null || i.Parameters is null)))
            throw Refuse("P09E002", "HWIR module and port/node/instance collections must be complete.");

        // Caller-owned HWIR collections may be backed by writable arrays.
        // Pass execution, planning and caching must work from one frozen copy.
        HwModule[] frozenModules = input.Modules.Select(Clone).ToArray();
        HwDesign frozenInput = input with
        {
            Modules = Array.AsReadOnly(frozenModules),
            Evidence = []
        };

        CanonicalHwirSerializer? canonicalizer = options.CaptureCanonicalJournal
            ? new CanonicalHwirSerializer() : null;
        string? originalDesignDigest = null;
        if (canonicalizer is not null)
        {
            try { originalDesignDigest = canonicalizer.ComputeSha256(frozenInput); }
            catch (HwCanonicalException)
            {
                throw Refuse("P09E011", "Input failed canonical HWIR serialization.");
            }
        }

        HardwarePassPlan plan;
        try
        {
            HardwarePassDefinition[] definitions = runPasses.Select(p => p.Definition).ToArray();
            string[] beforePlanning = frozenModules.Select(Snapshot).ToArray();
            HardwarePassPlan reference = new DeterministicHardwarePassPlanner().Build(frozenInput, definitions);
            // Execute only the independently built plan. An injected planner may
            // retain writable collections after returning its comparison result.
            HardwarePassPlan supplied = _planner is DeterministicHardwarePassPlanner ? reference :
                _planner.Build(frozenInput, definitions);
            if (!EquivalentPlan(reference, supplied))
                throw Refuse("P09E002",
                    "Injected pass planner does not match canonical module waves.");
            plan = new HardwarePassPlan(Array.AsReadOnly(reference.Waves.Select(w =>
                new HardwarePassWave(w.PassId, w.Wave, Array.AsReadOnly(w.ModuleIds.ToArray())))
                .ToArray()), Array.AsReadOnly(reference.ModuleIds.ToArray()));
            if (frozenModules.Where((module, index) =>
                    Snapshot(module) != beforePlanning[index]).Any())
                throw Refuse("P09E002",
                    "Pass planner mutated the frozen HWIR input.");
        }
        catch (HardwarePassPlanException ex)
        {
            throw Refuse("P09E002", "Invalid module hierarchy or pass plan: " + ex.Message);
        }
        catch (Exception ex) when (ex is not HardwarePassExecutionException &&
            ex is not OperationCanceledException)
        {
            throw Refuse("P09E002", "Pass planner refused malformed input (" +
                ex.GetType().Name + ").");
        }

        Dictionary<string, HwModule> current = frozenModules.ToDictionary(m => m.Id, Clone, StringComparer.Ordinal);
        List<HardwareModulePassExecutionRecord> records = new List<HardwareModulePassExecutionRecord>();
        List<(string Key, HardwarePassCacheEntry Entry)> deferredCache = [];
        int planOrdinal = 0;
        Dictionary<string, ExecutableHardwareModulePass> knownPasses = runPasses.ToDictionary(p => p.Definition.Id, StringComparer.Ordinal);

        foreach (HardwarePassWave wave in plan.Waves)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ExecutableHardwareModulePass pass = knownPasses[wave.PassId];
            Dictionary<string, HwModule> staged = new Dictionary<string, HwModule>(StringComparer.Ordinal);
            List<HardwareModulePassExecutionRecord> stagedRecords = new List<HardwareModulePassExecutionRecord>();
            List<(string Key, HardwarePassCacheEntry Entry)> stagedCache = new List<(string Key, HardwarePassCacheEntry Entry)>();

            // Fixed-size batches bound the number of in-flight workers, including
            // when a worker faults. Nothing from a failed wave is committed.
            foreach (string[] batch in wave.ModuleIds.Chunk(options.MaxConcurrency))
            {
                using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Task<WorkerOutcome>[] workers = batch.Select(id => Task.Run(async () =>
                {
                    try
                    {
                        ModuleOutcome value = await ExecuteOneAsync(frozenInput, current, pass, id,
                            options, cache, stop.Token).ConfigureAwait(false);
                        return new WorkerOutcome(id, value, null);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return new WorkerOutcome(id, null,
                            Refuse("P09E009", "Execution canceled."));
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested)
                    {
                        // A peer already failed. Do not misclassify its
                        // cancellation as another independent worker failure.
                        return new WorkerOutcome(id, null,
                            Refuse("P09E009", "Canceled after a peer-worker failure."));
                    }
                    catch (Exception ex)
                    {
                        stop.Cancel();
                        HardwarePassExecutionException error = ex as HardwarePassExecutionException ??
                            Refuse("P09E006", "Worker '" + id + "' failed (" +
                                ex.GetType().Name + ").");
                        return new WorkerOutcome(id, null, error);
                    }
                }, cancellationToken)).ToArray();

                WorkerOutcome[] outcomes;
                try { outcomes = await Task.WhenAll(workers).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw;
                }
                cancellationToken.ThrowIfCancellationRequested();

                // Prefer an actual worker fault to cooperative cancellations.
                // Lexical choice makes diagnostics independent of completion order.
                WorkerOutcome? failure = outcomes.Where(o => o.Error is not null &&
                        o.Error.Code != "P09E009")
                    .OrderBy(o => o.ModuleId, StringComparer.Ordinal).FirstOrDefault()
                    ?? outcomes.Where(o => o.Error is not null)
                        .OrderBy(o => o.ModuleId, StringComparer.Ordinal).FirstOrDefault();
                if (failure is not null)
                    throw failure.Error!;

                foreach (WorkerOutcome? outcome in outcomes.OrderBy(o => o.ModuleId, StringComparer.Ordinal))
                {
                    staged.Add(outcome.ModuleId, outcome.Value!.Module);
                    if (outcome.Value.CacheKey is not null && outcome.Value.CacheEntry is not null)
                        stagedCache.Add((outcome.Value.CacheKey, outcome.Value.CacheEntry));
                    stagedRecords.Add(new HardwareModulePassExecutionRecord(
                        pass.Definition.Id, wave.Wave, outcome.ModuleId,
                        outcome.Value.CacheHit));
                }
            }

            // Stage the entire wave in private storage. A semantic refusal or
            // cancellation publishes neither modules nor this wave's cache.
            Dictionary<string, HwModule> next = new(current, StringComparer.Ordinal);
            foreach (string id in staged.Keys.OrderBy(k => k, StringComparer.Ordinal))
                next[id] = staged[id];
            if (canonicalizer is not null)
            {
                HwDesign proposed = DesignFromModules(frozenInput, next);
                try
                {
                    string expected = canonicalizer.ComputeSha256(proposed);
                    HwValidationResult? checkedResult = options.SemanticValidator!.Validate(
                        proposed, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (checkedResult is null || !checkedResult.Accepted ||
                        checkedResult.Validated is null ||
                        checkedResult.Diagnostics is null ||
                        checkedResult.Diagnostics.Any(d => d.Severity == HwDiagnosticSeverity.Error) ||
                        checkedResult.Validated.CanonicalDigest != expected ||
                        canonicalizer.ComputeSha256(checkedResult.Validated.Design) != expected ||
                        canonicalizer.ComputeSha256(proposed) != expected)
                        throw Refuse("P09E011", "Semantic HWIR revalidation refused a completed pass wave.");
                }
                catch (HwCanonicalException)
                {
                    throw Refuse("P09E011", "Pass wave produced noncanonical HWIR.");
                }

                stagedRecords = stagedRecords.Select(record =>
                {
                    HwModule before = current[record.ModuleId];
                    SortedDictionary<string, string> children = new(StringComparer.Ordinal);
                    if (pass.Effects.HasFlag(HardwareModulePassEffects.ReadChildren))
                        foreach (string child in before.Instances.Concat(
                            before.Nodes.OfType<HwInstanceNode>())
                            .Select(i => i.ModuleReference).Distinct(StringComparer.Ordinal)
                            .OrderBy(id => id, StringComparer.Ordinal))
                            if (current.TryGetValue(child, out HwModule? module))
                                children.Add(child, ProjectionDigest(canonicalizer, frozenInput, module));
                    return record with
                    {
                        PlanOrdinal = planOrdinal,
                        Mode = pass.Definition.Mode,
                        Effects = pass.Effects,
                        PassVersion = pass.Version,
                        ProfileId = pass.ProfileId,
                        ExactOptions = pass.ExactOptions,
                        OptionsSha256 = pass.OptionsSha256,
                        OriginalCanonicalDigest = ProjectionDigest(canonicalizer, frozenInput, before),
                        PostCanonicalDigest = ProjectionDigest(canonicalizer, frozenInput, staged[record.ModuleId]),
                        ChildCanonicalDigests = new ReadOnlyDictionary<string, string>(children)
                    };
                }).ToList();
            }
            cancellationToken.ThrowIfCancellationRequested();
            string[] expectedIds = wave.ModuleIds.ToArray();
            if (stagedRecords.Count != expectedIds.Length ||
                !stagedRecords.Select(r => r.ModuleId).Order(StringComparer.Ordinal)
                    .SequenceEqual(expectedIds.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
                stagedRecords.Any(r => r.PassId != wave.PassId || r.Wave != wave.Wave ||
                    r.PlanOrdinal != planOrdinal || r.Mode != pass.Definition.Mode ||
                    r.Effects != pass.Effects || r.PassVersion != pass.Version ||
                    r.ProfileId != pass.ProfileId || r.ExactOptions != pass.ExactOptions ||
                    r.OptionsSha256 != pass.OptionsSha256))
            {
                if (canonicalizer is not null)
                    throw Refuse("P09E012", "Completed journal wave differs from the canonical pass plan.");
            }
            current = next;
            deferredCache.AddRange(stagedCache);
            records.AddRange(stagedRecords.OrderBy(r => r.ModuleId, StringComparer.Ordinal));
            planOrdinal++;
        }

        cancellationToken.ThrowIfCancellationRequested();
        HwModule[] modules = current.Values.OrderBy(m => m.Id, StringComparer.Ordinal)
            .Select(Clone).ToArray();
        // Pass transformations invalidate any input HWIR evidence provenance.
        HwDesign candidate = frozenInput with { Modules = Array.AsReadOnly(modules), Evidence = [] };
        HardwarePassExecutionJournal? journal = null;
        if (canonicalizer is not null)
        {
            try
            {
                int position = 0;
                for (int ordinal = 0; ordinal < plan.Waves.Count; ordinal++)
                {
                    HardwarePassWave wave = plan.Waves[ordinal];
                    foreach (string moduleId in wave.ModuleIds)
                    {
                        if (position >= records.Count || records[position] is not { } entry ||
                            entry.PlanOrdinal != ordinal || entry.PassId != wave.PassId ||
                            entry.Wave != wave.Wave || entry.ModuleId != moduleId)
                            throw Refuse("P09E012", "Journal does not match the complete canonical pass plan.");
                        position++;
                    }
                }
                if (position != records.Count)
                    throw Refuse("P09E012", "Journal contains unexpected pass records.");
                string post = canonicalizer.ComputeSha256(candidate);
                journal = HardwarePassJournalCodec.Seal(originalDesignDigest!, post,
                    records.ToArray());
                HardwarePassJournalCodec.RequireCandidate(journal, candidate);
            }
            catch (HwCanonicalException)
            {
                throw Refuse("P09E011", "Final candidate failed canonical HWIR hashing.");
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        // Do not persist cache entries from earlier waves if a later wave failed.
        // Qualified stores still own their atomic Put contract.
        if (cache is not null)
            foreach ((string Key, HardwarePassCacheEntry Entry) item in deferredCache
                .OrderBy(x => x.Key, StringComparer.Ordinal))
                cache.Store.Put(item.Key, item.Entry);
        return new HardwarePassRunResult(candidate, records.AsReadOnly())
        {
            Journal = journal
        };
    }

    private static HwDesign DesignFromModules(HwDesign template,
        IReadOnlyDictionary<string, HwModule> modules) => template with
    {
        Modules = Array.AsReadOnly(modules.Values.OrderBy(m => m.Id, StringComparer.Ordinal)
            .Select(Clone).ToArray()),
        Evidence = []
    };

    private static string ProjectionDigest(CanonicalHwirSerializer canonicalizer,
        HwDesign template, HwModule module)
    {
        try
        {
            return canonicalizer.ComputeSha256(template with
            {
                TopModule = module.Id,
                Modules = [Clone(module)],
                Evidence = []
            });
        }
        catch (HwCanonicalException)
        {
            throw Refuse("P09E011", "Module failed canonical projection hashing.");
        }
    }

    private static bool EquivalentPlan(HardwarePassPlan expected, HardwarePassPlan? actual)
    {
        if (actual?.Waves is null || actual.ModuleIds is null ||
            actual.ModuleIds.Count != expected.ModuleIds.Count ||
            actual.Waves.Count != expected.Waves.Count ||
            !actual.ModuleIds.SequenceEqual(expected.ModuleIds, StringComparer.Ordinal))
            return false;
        for (int index = 0; index < expected.Waves.Count; index++)
        {
            HardwarePassWave left = expected.Waves[index];
            HardwarePassWave? right = actual.Waves[index];
            if (right is null || right.ModuleIds is null ||
                right.PassId != left.PassId || right.Wave != left.Wave ||
                !right.ModuleIds.SequenceEqual(left.ModuleIds, StringComparer.Ordinal))
                return false;
        }
        return true;
    }

    private static void CheckDeclaration(ExecutableHardwareModulePass? pass,
        HardwarePassRunOptions options)
    {
        if (pass is null || pass.Definition is null || pass.ExecuteAsync is null ||
            string.IsNullOrWhiteSpace(pass.Version) ||
            !PassContentCache.IsSha256(pass.OptionsSha256))
            throw Refuse("P09E003", "Pass, version, options SHA-256 and worker are required.");

        HardwareModulePassEffects effects = pass.Effects;
        const HardwareModulePassEffects known =
            HardwareModulePassEffects.ReadModule |
            HardwareModulePassEffects.ReadChildren |
            HardwareModulePassEffects.WriteModule |
            HardwareModulePassEffects.MutateSharedState;
        if ((effects & ~known) != 0 || !effects.HasFlag(HardwareModulePassEffects.ReadModule) ||
            pass.Definition.ReadsChildResults !=
                effects.HasFlag(HardwareModulePassEffects.ReadChildren) ||
            pass.Definition.MutatesSharedState !=
                effects.HasFlag(HardwareModulePassEffects.MutateSharedState) ||
            !pass.Definition.Deterministic)
            throw Refuse("P09E003", "Pass effects disagree with deterministic planner declarations.");

        if (!options.ReplayPurePasses &&
            pass.Definition.Mode != HardwarePassDependencyMode.Serial)
            throw Refuse("P09E003",
                "Disabling deterministic replay is only allowed for explicitly serial waves.");
        if (effects.HasFlag(HardwareModulePassEffects.ReadChildren) &&
            pass.Definition.Mode != HardwarePassDependencyMode.BottomUp)
            throw Refuse("P09E003", "Reading child results requires bottom-up waves.");
        if (effects.HasFlag(HardwareModulePassEffects.MutateSharedState) &&
            (pass.Definition.Mode != HardwarePassDependencyMode.Serial ||
             options.ReplayPurePasses))
            throw Refuse("P09E003",
                "Shared mutation requires serial mode and an explicit no-replay run.");
    }

    private static async Task<ModuleOutcome> ExecuteOneAsync(
        HwDesign design, IReadOnlyDictionary<string, HwModule> current,
        ExecutableHardwareModulePass pass, string id,
        HardwarePassRunOptions options, HardwarePassCacheConfiguration? cache,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        HwModule original = current[id];
        Dictionary<string, HwModule> children = pass.Effects.HasFlag(HardwareModulePassEffects.ReadChildren)
            ? original.Instances.Concat(original.Nodes.OfType<HwInstanceNode>())
                .Select(i => i.ModuleReference)
                .Where(current.ContainsKey).Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToDictionary(x => x, x => current[x], StringComparer.Ordinal)
            : new Dictionary<string, HwModule>(StringComparer.Ordinal);

        string? key = null;
        string? inputDigest = null;
        if (cache is not null)
        {
            (key, inputDigest) = PassContentCache.ComputeKey(
                design, original, children, pass, cache);
            if (cache.Store.TryGet(key, out HardwarePassCacheEntry? entry))
            {
                if (entry is null || entry.Module is null ||
                    entry.InputSha256 != inputDigest ||
                    entry.Module.Id != id ||
                    PassContentCache.ModuleDigest(cache.Codec, entry.Module) !=
                        entry.OutputSha256)
                    throw Refuse("P09E008", "Cache entry failed integrity checks for module '" + id + "'.");
                ValidateOutput(original, entry.Module, pass.Effects);
                return new ModuleOutcome(Clone(entry.Module), true);
            }
        }

        HwModule first = await InvokeAsync(original, children, pass, options, token)
            .ConfigureAwait(false);
        if (options.ReplayPurePasses)
        {
            HwModule replay = await InvokeAsync(original, children, pass, options, token)
                .ConfigureAwait(false);
            if (!StringComparer.Ordinal.Equals(Snapshot(first), Snapshot(replay)))
                throw Refuse("P09E005", "Non-deterministic replay for pass '" +
                    pass.Definition.Id + "' on module '" + id + "'.");
        }
        if (cache is not null)
        {
            string outputDigest = PassContentCache.ModuleDigest(cache.Codec, first);
            return new ModuleOutcome(Clone(first), false, key,
                new HardwarePassCacheEntry(inputDigest!, outputDigest, Clone(first)));
        }
        return new ModuleOutcome(Clone(first), false);
    }

    private static async Task<HwModule> InvokeAsync(
        HwModule original, IReadOnlyDictionary<string, HwModule> children,
        ExecutableHardwareModulePass pass, HardwarePassRunOptions options,
        CancellationToken token)
    {
        HwModule owned = Clone(original);
        ReadOnlyDictionary<string, HwModule> readableChildren = new ReadOnlyDictionary<string, HwModule>(
            children.ToDictionary(k => k.Key, v => Clone(v.Value), StringComparer.Ordinal));
        HardwareModulePassContext context = new HardwareModulePassContext(original.Id, owned, readableChildren);
        string before = Snapshot(owned);
        Dictionary<string, string> beforeChildren = readableChildren.ToDictionary(k => k.Key,
            v => Snapshot(v.Value), StringComparer.Ordinal);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (options.WorkerTimeout is { } limit)
            timeout.CancelAfter(limit);

        HwModule? result;
        try
        {
            Task<HwModule> task = pass.ExecuteAsync(context, timeout.Token) ??
                throw Refuse("P09E006", "Pass returned no task.");
            result = options.WorkerTimeout is { } budget
                ? await task.WaitAsync(budget, token).ConfigureAwait(false)
                : await task.WaitAsync(token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            timeout.Cancel();
            throw Refuse("P09E009", "Worker timeout (cooperative cancellation requested).");
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested &&
            !token.IsCancellationRequested)
        {
            throw Refuse("P09E009", "Worker timeout (cooperative cancellation requested).");
        }
        if (result is null)
            throw Refuse("P09E006", "Pass returned no module.");
        if (Snapshot(owned) != before ||
            readableChildren.Any(pair => Snapshot(pair.Value) != beforeChildren[pair.Key]))
            throw Refuse("P09E004", "Worker mutated its read-only module or child inputs.");

        ValidateOutput(original, result, pass.Effects);
        return Clone(result);
    }

    private static void ValidateOutput(HwModule input, HwModule result,
        HardwareModulePassEffects effects)
    {
        if (!StringComparer.Ordinal.Equals(input.Id, result.Id) ||
            string.IsNullOrWhiteSpace(result.Name) || result.Ports is null ||
            result.Nodes is null || result.Instances is null ||
            result.Ports.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name)) ||
            result.Nodes.Any(n => n is null || string.IsNullOrWhiteSpace(n.Id)) ||
            result.Instances.Any(i => i is null || string.IsNullOrWhiteSpace(i.Id)))
            throw Refuse("P09E010", "Module ID, name or required collections are invalid.");

        // The planner allows an instance mirrored in Nodes and Instances.
        string[] nonInstanceIds = result.Ports.Select(p => p.Name)
            .Concat(result.Nodes.Where(n => n is not HwInstanceNode).Select(n => n.Id))
            .Concat(result.Instances.Select(i => i.Id)).ToArray();
        if (nonInstanceIds.Distinct(StringComparer.Ordinal).Count() != nonInstanceIds.Length)
            throw Refuse("P09E010", "Duplicate port/node/instance identity.");

        static string Hierarchy(HwModule m) => string.Join("|",
            m.Instances.Concat(m.Nodes.OfType<HwInstanceNode>())
                .GroupBy(i => i.Id, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.Key + ":" + string.Join(",", g.Select(i =>
                    i.ModuleReference + "/" + i.IpBindingId + "/" +
                    JsonSerializer.Serialize(i.Parameters)).Distinct(StringComparer.Ordinal))));
        if (Hierarchy(input) != Hierarchy(result))
            throw Refuse("P09E010", "A module-local pass changed the module dependency graph.");
        if (!effects.HasFlag(HardwareModulePassEffects.WriteModule) &&
            Snapshot(input) != Snapshot(result))
            throw Refuse("P09E004", "A read-only pass returned a modified module.");
    }

    // These snapshots are for local mutation/replay checks only: NOT canonical HWIR,
    // a trusted cache key, admission, equivalence or an evidence digest.
    internal static string Snapshot(HwModule m) => JsonSerializer.Serialize(new
    {
        m.Id, m.Name, m.Ports, m.Instances, m.Contract, m.Origin,
        m.ArchitecturalTags, m.ClockDomains,
        Nodes = m.Nodes.Select(n => JsonSerializer.Serialize(n, n.GetType())).ToArray()
    });

    internal static HwModule Clone(HwModule m) => m with
    {
        Ports = m.Ports.ToArray(),
        Nodes = m.Nodes.Select(CloneNode).ToArray(),
        Instances = m.Instances.Select(i => (HwInstanceNode)CloneNode(i)).ToArray(),
        Contract = m.Contract is null ? null :
            m.Contract with { Ports = m.Contract.Ports.ToArray() },
        ArchitecturalTags = m.ArchitecturalTags is null ? null :
            CopyMap(m.ArchitecturalTags),
        ClockDomains = m.ClockDomains?.ToArray()
    };

    private static HwNode CloneNode(HwNode n) => n switch
    {
        HwOperationNode op => op with { Operands = op.Operands.ToArray() },
        HwInstanceNode inst => inst with
        {
            PortConnections = CopyMap(inst.PortConnections),
            Parameters = CopyMap(inst.Parameters)
        },
        _ => n with { }
    };

    private static IReadOnlyDictionary<string, string> CopyMap(
        IReadOnlyDictionary<string, string> source)
    {
        SortedDictionary<string, string> sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in source)
            sorted.Add(pair.Key, pair.Value);
        return new ReadOnlyDictionary<string, string>(sorted);
    }

    private static HardwarePassExecutionException Refuse(string code, string message) =>
        new(code, message);

    private sealed record ModuleOutcome(HwModule Module, bool CacheHit,
        string? CacheKey = null, HardwarePassCacheEntry? CacheEntry = null);
    private sealed record WorkerOutcome(string ModuleId, ModuleOutcome? Value,
        HardwarePassExecutionException? Error);
}
