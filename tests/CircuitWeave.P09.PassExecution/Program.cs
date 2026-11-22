using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.PassExecution;

static void Check(bool predicate, string reason)
{
    if (!predicate) throw new InvalidOperationException("P09 smoke assertion failed: " + reason);
}
static string Hex(char digit) => new(digit, 64);
static string Digest(string value) => Convert.ToHexString(
    System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(value)))
    .ToLowerInvariant();
static HwModule Module(string id, params string[] children) =>
    new(id, id, [], [], children.Select((child, n) =>
        new HwInstanceNode("inst-" + n, child,
            new Dictionary<string, string>(), new Dictionary<string, string>())).ToArray());

static HwDesign Design(params HwModule[] modules) =>
    new("hwir/v0.1", "top", modules,
        new HwToolchainIdentity("11.0.100-rc.2", "15.0", "fixture",
            "fixture-backend"), []);

static HwModule Tagged(HwModule module, string key, string value)
{
    var tags = new SortedDictionary<string, string>(StringComparer.Ordinal);
    if (module.ArchitecturalTags is not null)
        foreach (var pair in module.ArchitecturalTags)
            tags.Add(pair.Key, pair.Value);
    tags[key] = value;
    return module with { ArchitecturalTags = tags };
}
static string Tag(HwModule module, string key) =>
    module.ArchitecturalTags is not null &&
    module.ArchitecturalTags.TryGetValue(key, out var value) ? value : "";

static ExecutableHardwareModulePass MakePass(
    string id, HardwarePassDependencyMode mode, HardwareModulePassEffects effects,
    Func<HardwareModulePassContext, CancellationToken, Task<HwModule>> worker,
    string version = "v1", char options = '1')
{
    return new ExecutableHardwareModulePass(
        new HardwarePassDefinition(id, mode,
            ReadsChildResults: effects.HasFlag(HardwareModulePassEffects.ReadChildren),
            MutatesSharedState: effects.HasFlag(HardwareModulePassEffects.MutateSharedState)),
        version, Hex(options), effects, worker);
}
static ExecutableHardwareModulePass[] Pipeline() =>
[
    MakePass("stamp", HardwarePassDependencyMode.FullyParallel,
        HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
        async (ctx, ct) =>
        {
            await Task.Delay((ctx.ModuleId.Length * 3) % 9, ct);
            return Tagged(ctx.Module, "stamp", "fixed-v1");
        }),
    MakePass("bottom", HardwarePassDependencyMode.BottomUp,
        HardwareModulePassEffects.ReadModule |
        HardwareModulePassEffects.ReadChildren |
        HardwareModulePassEffects.WriteModule,
        async (ctx, ct) =>
        {
            await Task.Delay((ctx.ModuleId.Length * 5) % 7, ct);
            Check(ctx.Children.All(c => Tag(c.Value, "bottom") != ""),
                "bottom-up reads only completed child results");
            var childList = string.Join(",", ctx.Children.Keys.Order(StringComparer.Ordinal));
            return Tagged(ctx.Module, "bottom", childList.Length == 0 ? "leaf" : childList);
        }),
    MakePass("serial", HardwarePassDependencyMode.Serial,
        HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
        (ctx, _) => Task.FromResult(Tagged(ctx.Module, "serial", "finished")))
];
static string Bytes(HwDesign design, IQualifiedHardwareModuleCanonicalCodec codec) =>
    Convert.ToHexString(Encoding.UTF8.GetBytes(string.Join("\n",
        design.Modules.Select(m => Convert.ToHexString(codec.Serialize(m))))));

static async Task RefusesAsync(Func<Task> act, string code, string label)
{
    try { await act(); }
    catch (HardwarePassExecutionException ex) when (ex.Code == code)
    {
        Console.WriteLine("PASS negative: " + label + " => " + ex.Code);
        return;
    }
    throw new InvalidOperationException("Expected " + code + " for " + label);
}
static HardwarePassCacheConfiguration CacheConfig(
    IHardwarePassContentCache cache, IQualifiedHardwareModuleCanonicalCodec codec,
    char tool = 'a', char target = 'b') =>
    new(cache, codec, Hex(tool), Hex(target));

var design = Design(
    Module("top", "left", "right", "left"),
    Module("left", "leaf"),
    Module("right"),
    Module("leaf"));
var executor = new DeterministicHardwarePassExecutor();
var codec = new FixtureOnlyModuleCodec();

var serial = await executor.RunAsync(design, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 1));
var baseline = Bytes(serial.CandidateDesign, codec);
Check(serial.Records.Count == 12, "one record per module per pass");
Check(string.Join(",", serial.CandidateDesign.Modules.Select(m => m.Id)) ==
    "leaf,left,right,top", "sorted output");
Check(serial.CandidateDesign.Modules.Single(m => m.Id == "top")
    .ArchitecturalTags?["bottom"] == "left,right",
    "bottom-up child result and shared module definition");

var replays = 0;
foreach (var workers in new[] { 1, 2, 4 })
    for (var round = 0; round < 16; round++)
    {
        var run = await executor.RunAsync(design, Pipeline(),
            new HardwarePassRunOptions(MaxConcurrency: workers));
        Check(Bytes(run.CandidateDesign, codec) == baseline,
            "byte-exact serial/parallel HWIR fixture replay workers=" + workers);
        Check(run.Records.Select(r => r.ModuleId).Count() == 12, "stable output records");
        replays++;
    }
Console.WriteLine("PASS positive: " + replays +
    " serial/2/4 concurrency deterministic fixture replays (NOT equivalence).");
foreach (var workerLimit in new[] { 1, 2, 4 })
{
    var active = 0;
    var peak = 0;
    var gate = new object();
    var probe = MakePass("concurrency-probe",
        HardwarePassDependencyMode.FullyParallel,
        HardwareModulePassEffects.ReadModule,
        async (ctx, ct) =>
        {
            var count = Interlocked.Increment(ref active);
            lock (gate) peak = Math.Max(peak, count);
            await Task.Delay(15, ct);
            Interlocked.Decrement(ref active);
            return ctx.Module;
        });
    await executor.RunAsync(design, [probe],
        new HardwarePassRunOptions(MaxConcurrency: workerLimit,
            ReplayPurePasses: true));
    Check(peak >= 1 && peak <= workerLimit && active == 0,
        "observed concurrent workers never exceed configured limit");
}
Console.WriteLine("PASS positive: worker in-flight concurrency stays within 1/2/4 limits.");

var memory = new BoundedHardwarePassMemoryCache(maxEntries: 128);
var cacheConfig = CacheConfig(memory, codec);
var first = await executor.RunAsync(design, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 4), cacheConfig);
Check(first.Records.All(r => !r.CacheHit), "cold cache");
var warm = await executor.RunAsync(design, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 2), cacheConfig);
Check(warm.Records.All(r => r.CacheHit), "all explicit-key cache hits");
Check(Bytes(warm.CandidateDesign, codec) == baseline, "byte-exact cached output");
Check(memory.Count == 12, "one entry per pass and module");
var changedSource = design with
{
    Modules = design.Modules.Select(m => m.Id == "leaf" ?
        Tagged(m, "source", "revised") : m).ToArray()
};
var changedInput = await executor.RunAsync(changedSource, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 2), cacheConfig);
Check(changedInput.Records.Single(r => r.PassId == "stamp" &&
    r.ModuleId == "leaf").CacheHit == false,
    "changed input module canonical digest invalidates its own cache entry");
Check(!changedInput.Records.Single(r => r.PassId == "bottom" &&
    r.ModuleId == "left").CacheHit &&
    changedInput.Records.Single(r => r.PassId == "bottom" &&
    r.ModuleId == "top").CacheHit,
    "changed leaf forces direct parent evaluation, but unchanged left output preserves top cache");

var transitive = MakePass("transitive", HardwarePassDependencyMode.BottomUp,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.ReadChildren |
    HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(Tagged(ctx.Module, "transitive",
        Tag(ctx.Module, "source") + "|" + string.Join(";",
            ctx.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + Tag(pair.Value, "transitive"))))));
var transitiveCache = CacheConfig(new BoundedHardwarePassMemoryCache(), codec);
var transitiveCold = await executor.RunAsync(design, [transitive],
    new HardwarePassRunOptions(MaxConcurrency: 2), transitiveCache);
Check(transitiveCold.Records.All(r => !r.CacheHit), "transitive pass cold cache");
var transitiveChanged = await executor.RunAsync(changedSource, [transitive],
    new HardwarePassRunOptions(MaxConcurrency: 2), transitiveCache);
Check(new[] { "leaf", "left", "top" }.All(id =>
    !transitiveChanged.Records.Single(r => r.ModuleId == id).CacheHit),
    "real changed child output invalidates parent and grandparent");
Check(transitiveChanged.Records.Single(r => r.ModuleId == "right").CacheHit,
    "unaffected sibling remains cached");
Check(Tag(transitiveChanged.CandidateDesign.Modules.Single(m => m.Id == "top"),
    "transitive").Contains("revised", StringComparison.Ordinal),
    "transitive output is derived from changed leaf content");
Console.WriteLine("PASS cache: changed leaf, unchanged intermediate and transitive invalidation.");
var priorEvidence = design with
{
    Evidence = [new HwEvidenceReference("old", Hex('0'), HwProofLevel.SyntaxOnly,
        Hex('0'), Hex('0'), Hex('0'), Hex('0'))]
};
var afterPass = await executor.RunAsync(priorEvidence, Pipeline());
Check(afterPass.CandidateDesign.Evidence.Count == 0,
    "pass output does not inherit stale input evidence");

var toolChanged = await executor.RunAsync(design, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 2),
    CacheConfig(memory, codec, tool: 'd'));
Check(toolChanged.Records.All(r => !r.CacheHit),
    "toolchain pin invalidates all cache entries");
var targetChanged = await executor.RunAsync(design, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 2),
    CacheConfig(memory, codec, target: 'e'));
Check(targetChanged.Records.All(r => !r.CacheHit),
    "target pin invalidates all cache entries");
var modifiedPass = Pipeline();
modifiedPass[0] = modifiedPass[0] with { Version = "v2" };
var passVersionChanged = await executor.RunAsync(design, modifiedPass,
    new HardwarePassRunOptions(MaxConcurrency: 2), cacheConfig);
Check(passVersionChanged.Records.Take(4).All(r => !r.CacheHit),
    "pass-version cache invalidation");
var modifiedOptions = Pipeline();
modifiedOptions[0] = modifiedOptions[0] with { OptionsSha256 = Hex('f') };
var optionsChanged = await executor.RunAsync(design, modifiedOptions,
    new HardwarePassRunOptions(MaxConcurrency: 2), cacheConfig);
Check(optionsChanged.Records.Take(4).All(r => !r.CacheHit),
    "pass-options cache invalidation");
Console.WriteLine("PASS positive/negative: cache hits and tool/target/pass/options invalidation.");

var readOnly = MakePass("impure", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule,
    (ctx, _) => Task.FromResult(Tagged(ctx.Module, "illicit", "yes")));
await RefusesAsync(() => executor.RunAsync(design, [readOnly]),
    "P09E004", "invalid claimed purity/write effects");

var mutateOwnInput = MakePass("tamper-input", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) =>
    {
        if (ctx.Module.Instances.Count > 0)
            ((HwInstanceNode[])ctx.Module.Instances)[0] =
                new HwInstanceNode("corrupt", "other", new Dictionary<string, string>(),
                    new Dictionary<string, string>());
        return Task.FromResult(ctx.Module);
    });
await RefusesAsync(() => executor.RunAsync(design, [mutateOwnInput]),
    "P09E004", "worker mutated an owned read-only module input");

var mutateChildCopy = MakePass("tamper-child", HardwarePassDependencyMode.BottomUp,
    HardwareModulePassEffects.ReadModule |
    HardwareModulePassEffects.ReadChildren |
    HardwareModulePassEffects.WriteModule,
    (ctx, _) =>
    {
        foreach (var child in ctx.Children.Values)
        {
            if (child.Instances.Count > 0)
            {
                ((HwInstanceNode[])child.Instances)[0] =
                    new HwInstanceNode("corrupt", "unknown",
                        new Dictionary<string, string>(), new Dictionary<string, string>());
                break;
            }
        }
        return Task.FromResult(ctx.Module);
    });
await RefusesAsync(() => executor.RunAsync(design, [mutateChildCopy]),
    "P09E004", "worker mutated a read-only child result copy");

// P03 added ClockDomains to HwModule after the initial P09 implementation.
// Clone must detach the array and Snapshot must observe metadata mutations.
var clockedTop = Module("top") with
{
    ClockDomains = [new HwClockDomain("clk", HwClockEdge.Rising, null)]
};
var clockedDesign = Design(clockedTop);
var clockMutation = MakePass("mutate-clock-input", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) =>
    {
        ((HwClockDomain[])ctx.Module.ClockDomains!)[0] =
            new HwClockDomain("clk", HwClockEdge.Falling, null);
        return Task.FromResult(ctx.Module);
    });
await RefusesAsync(() => executor.RunAsync(clockedDesign, [clockMutation]),
    "P09E004", "clock domain copy mutation detected");
Check(clockedTop.ClockDomains![0].Edge == HwClockEdge.Rising,
    "worker must not mutate caller-owned clock domains");
await RefusesAsync(() => new DeterministicHardwarePassExecutor(
        new ClockMutatingPlanner()).RunAsync(clockedDesign,
        [MakePass("clock-plan", HardwarePassDependencyMode.Serial,
            HardwareModulePassEffects.ReadModule,
            (ctx, _) => Task.FromResult(ctx.Module))]),
    "P09E002", "injected planner cannot change clocks while preserving waves");
Check(clockedTop.ClockDomains![0].Edge == HwClockEdge.Rising,
    "malicious planner must not mutate caller's clock metadata");
var preservedClock = await executor.RunAsync(clockedDesign,
    [MakePass("keep-clock", HardwarePassDependencyMode.Serial,
        HardwareModulePassEffects.ReadModule,
        (ctx, _) => Task.FromResult(ctx.Module))]);
Check(preservedClock.CandidateDesign.Modules[0].ClockDomains![0].Edge ==
    HwClockEdge.Rising, "clock domains retained in candidate result");
((HwClockDomain[])preservedClock.CandidateDesign.Modules[0].ClockDomains!)[0] =
    new HwClockDomain("clk", HwClockEdge.Falling, null);
Check(clockedTop.ClockDomains![0].Edge == HwClockEdge.Rising,
    "returned clock domain array must not alias input");

var clockReplayCounter = 0;
var inconsistentClockPass = MakePass("flaky-clock", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(ctx.Module with
    {
        ClockDomains = [new HwClockDomain("clk",
            Interlocked.Increment(ref clockReplayCounter) % 2 == 1 ?
                HwClockEdge.Rising : HwClockEdge.Falling, null)]
    }));
await RefusesAsync(() => executor.RunAsync(clockedDesign, [inconsistentClockPass]),
    "P09E005", "replay mismatch observes clock domain differences");

var changedId = MakePass("foreign-id", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(ctx.Module with { Id = "foreign" }));
await RefusesAsync(() => executor.RunAsync(design, [changedId]),
    "P09E010", "foreign module ID");

var duplicateNodes = MakePass("duplicate-nodes", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(ctx.Module with
    {
        Nodes =
        [
            new HwConstantNode("duplicate", new HwBitVectorType(1), "0"),
            new HwConstantNode("duplicate", new HwBitVectorType(1), "1")
        ]
    }));
await RefusesAsync(() => executor.RunAsync(design, [duplicateNodes]),
    "P09E010", "duplicate result IDs");

var changedHierarchy = MakePass("hierarchy", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(ctx.Module with { Instances = [] }));
await RefusesAsync(() => executor.RunAsync(design, [changedHierarchy]),
    "P09E010", "module-local hierarchy change");

await RefusesAsync(() => executor.RunAsync(
    Design(Module("top", "left"), Module("left", "top")), Pipeline()),
    "P09E002", "dependency cycle");
await RefusesAsync(() => executor.RunAsync(
    Design(Module("top"), Module("top")), Pipeline()),
    "P09E002", "duplicate module ID");
await RefusesAsync(() => executor.RunAsync(
    Design(Module("top") with { Nodes = null! }), Pipeline()),
    "P09E002", "malformed null module collection");
await RefusesAsync(() => executor.RunAsync(
    Design(Module("top", "child") with
    {
        Instances =
        [
            new HwInstanceNode("broken", "child", null!,
                new Dictionary<string, string>())
        ]
    }, Module("child")), Pipeline()),
    "P09E002", "malformed instance connection map");
await RefusesAsync(() => new DeterministicHardwarePassExecutor(
        new SkippingPlanner()).RunAsync(design, Pipeline()),
    "P09E002", "custom planner must not silently omit a wave");

var externallyWritableModules = new[] { Module("top") };
var externallyWritableDesign = Design(externallyWritableModules);
var freezeWorker = MakePass("freeze", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule,
    (ctx, _) =>
    {
        externallyWritableModules[0] = Module("unexpected");
        return Task.FromResult(ctx.Module);
    });
var frozenRun = await executor.RunAsync(externallyWritableDesign, [freezeWorker]);
Check(frozenRun.CandidateDesign.Modules[0].Id == "top",
    "caller-owned module array edits cannot modify planned result");


var incorrectChildMode = MakePass("children", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.ReadChildren,
    (ctx, _) => Task.FromResult(ctx.Module));
await RefusesAsync(() => executor.RunAsync(design, [incorrectChildMode]),
    "P09E003", "child read outside bottom-up");
var unsafeShared = MakePass("shared", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule |
    HardwareModulePassEffects.MutateSharedState,
    (ctx, _) => Task.FromResult(ctx.Module));
await RefusesAsync(() => executor.RunAsync(design, [unsafeShared]),
    "P09E003", "shared mutation in parallel wave");

var noReplayConcurrent = MakePass("no-replay-parallel",
    HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule,
    (ctx, _) => Task.FromResult(ctx.Module));
await RefusesAsync(() => executor.RunAsync(design, [noReplayConcurrent],
    new HardwarePassRunOptions(MaxConcurrency: 4, ReplayPurePasses: false)),
    "P09E003", "parallel pass cannot disable replay");
await RefusesAsync(() => executor.RunAsync(design,
    [MakePass("no-replay-cache", HardwarePassDependencyMode.Serial,
        HardwareModulePassEffects.ReadModule,
        (ctx, _) => Task.FromResult(ctx.Module))],
    new HardwarePassRunOptions(ReplayPurePasses: false),
    CacheConfig(new BoundedHardwarePassMemoryCache(), codec)),
    "P09E007", "uncertified no-replay cache denied");

var observedSerialMutations = 0;
var serialShared = MakePass("shared-serial", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule |
    HardwareModulePassEffects.MutateSharedState,
    (ctx, _) =>
    {
        Interlocked.Increment(ref observedSerialMutations);
        return Task.FromResult(ctx.Module);
    });
var serialSharedRun = await executor.RunAsync(design, [serialShared],
    new HardwarePassRunOptions(MaxConcurrency: 4, ReplayPurePasses: false));
Check(observedSerialMutations == 4 && serialSharedRun.Records.Count == 4,
    "explicit serial mutation executes once per module without replay");
await RefusesAsync(() => executor.RunAsync(design, [serialShared],
    new HardwarePassRunOptions(MaxConcurrency: 1, ReplayPurePasses: false),
    CacheConfig(new BoundedHardwarePassMemoryCache(), codec)),
    "P09E007", "shared-state pass cannot use module-local cache");

var state = 0;
var nondeterministic = MakePass("flaky", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(
        Tagged(ctx.Module, "flaky", Interlocked.Increment(ref state).ToString())));
await RefusesAsync(() => executor.RunAsync(design, [nondeterministic]),
    "P09E005", "non-deterministic pass replay");

var failCache = new BoundedHardwarePassMemoryCache();
var failPass = MakePass("failure", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    async (ctx, ct) =>
    {
        if (ctx.ModuleId == "right")
            throw new InvalidOperationException("Injected worker failure");
        await Task.Delay(5, ct);
        return Tagged(ctx.Module, "partial", "unsafe");
    });
await RefusesAsync(() => executor.RunAsync(design, [failPass],
    new HardwarePassRunOptions(MaxConcurrency: 4),
    CacheConfig(failCache, codec)), "P09E006", "partial failed wave");
Check(failCache.Count == 0, "no partial cache publication on failed wave");

var peerFault = MakePass("fault-and-peers", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    async (ctx, ct) =>
    {
        if (ctx.ModuleId == "right")
            throw new InvalidOperationException("deterministic injected fault");
        await Task.Delay(300, ct);
        return ctx.Module;
    });
try
{
    await executor.RunAsync(design, [peerFault],
        new HardwarePassRunOptions(MaxConcurrency: 4));
    throw new InvalidOperationException("Expected peer failure.");
}
catch (HardwarePassExecutionException ex) when (
    ex.Code == "P09E006" &&
    ex.Message.Contains("'right'", StringComparison.Ordinal))
{
    Console.WriteLine("PASS negative: original fault chosen over canceled lexical peers.");
}

await RefusesAsync(() => executor.RunAsync(design, Pipeline(),
    cache: CacheConfig(new BoundedHardwarePassMemoryCache(),
        new UnqualifiedModuleCodec())),
    "P09E007", "unqualified canonical cache adapter");

await RefusesAsync(() => executor.RunAsync(clockedDesign,
    [MakePass("clock-cache-refuse", HardwarePassDependencyMode.Serial,
        HardwareModulePassEffects.ReadModule, (ctx, _) => Task.FromResult(ctx.Module))],
    cache: CacheConfig(new BoundedHardwarePassMemoryCache(), codec)),
    "P09E007", "fixture canonicalizer refuses P03 clock domains");

await RefusesAsync(() => executor.RunAsync(design, Pipeline(),
    cache: CacheConfig(new BoundedHardwarePassMemoryCache(),
        new UnstableFixtureModuleCodec())),
    "P09E007", "unstable canonicalization replay");

var mutableCodecDesign = Design(Module("top", "leaf"), Module("leaf"));
await RefusesAsync(() => executor.RunAsync(mutableCodecDesign, Pipeline(),
    cache: CacheConfig(new BoundedHardwarePassMemoryCache(),
        new MutatingFixtureModuleCodec())),
    "P09E007", "canonicalizer must not mutate its input clone");
Check(mutableCodecDesign.Modules.Single(m => m.Id == "top").Instances[0].Id ==
    "inst-0", "codec mutation must not leak into caller HWIR");


await RefusesAsync(() => executor.RunAsync(design, Pipeline(),
    cache: CacheConfig(new CorruptingCache(memory), codec)),
    "P09E008", "cache output digest mutation");

await RefusesAsync(() => executor.RunAsync(design, Pipeline(),
    new HardwarePassRunOptions(MaxConcurrency: 65)),
    "P09E001", "unbounded concurrency request");

// CW-INT-07 tests use a named synthetic validator only to exercise the
// per-wave revalidation boundary. This is not independent semantic proof.
const string exactOptions = "{\"mode\":\"fixture-safe\"}";
var journalPasses = Pipeline().Select(p => p with
{
    ExactOptions = exactOptions,
    OptionsSha256 = Digest(exactOptions),
    ProfileId = "cw-int07/managed-fixture/v1"
}).ToArray();
var serialJournal = await executor.RunAsync(design, journalPasses,
    new HardwarePassRunOptions(MaxConcurrency: 1)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    });
var parallelJournal = await executor.RunAsync(design, journalPasses,
    new HardwarePassRunOptions(MaxConcurrency: 4)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    });
Check(serialJournal.Journal is not null && parallelJournal.Journal is not null &&
    serialJournal.Journal.Sha256 == parallelJournal.Journal.Sha256 &&
    serialJournal.Journal.PostDesignCanonicalDigest ==
        parallelJournal.Journal.PostDesignCanonicalDigest,
    "canonical journal must be identical for serial and parallel workers");
var journalPlan = new DeterministicHardwarePassPlanner().Build(design,
    journalPasses.Select(pass => pass.Definition).ToArray());
var declaredPasses = journalPasses.ToDictionary(pass => pass.Definition.Id, StringComparer.Ordinal);
var expectedJournalSchedule = journalPlan.Waves.SelectMany((wave, ordinal) =>
    wave.ModuleIds.Order(StringComparer.Ordinal).Select(moduleId =>
        (wave.PassId, wave.Wave, ModuleId: moduleId, PlanOrdinal: ordinal)));
Check(serialJournal.Journal!.Entries.Count == 12 &&
    serialJournal.Journal.Entries.Select(r => (r.PassId, r.Wave, r.ModuleId, r.PlanOrdinal))
        .SequenceEqual(expectedJournalSchedule) &&
    serialJournal.Journal.Entries.All(r =>
        r.PassVersion == declaredPasses[r.PassId].Version &&
        r.Mode == declaredPasses[r.PassId].Definition.Mode &&
        r.Effects == declaredPasses[r.PassId].Effects &&
        r.ProfileId == "cw-int07/managed-fixture/v1" &&
        r.ExactOptions == exactOptions && r.OptionsSha256 == Digest(exactOptions) &&
        r.OriginalCanonicalDigest is { Length: 64 } &&
        r.PostCanonicalDigest is { Length: 64 } &&
        r.ChildCanonicalDigests is not null && !r.CacheHit),
    "journal must bind exact profile/options, order, effects and per-module digests");
Check(serialJournal.Journal.Entries.Where(r => r.PassId == "bottom" &&
    r.ModuleId == "top").Single().ChildCanonicalDigests!.Count == 2,
    "journal must bind actual child module projections");

// Versioned journal transport must reproduce v1 bytes exactly, without
// accepting modified metadata as a certificate of hardware equivalence.
byte[] frozenJournalBytes = HardwarePassJournalCodec.Serialize(serialJournal.Journal);
var decodedJournal = HardwarePassJournalCodec.Deserialize(frozenJournalBytes);
Check(decodedJournal.Sha256 == serialJournal.Journal.Sha256 &&
    HardwarePassJournalCodec.Serialize(decodedJournal)
        .AsSpan().SequenceEqual(frozenJournalBytes),
    "strict v1 journal read/write must round-trip byte-identically");
string legacyV1Body = JsonSerializer.Serialize(new
{
    schemaVersion = "cw-int/pass-journal/v1",
    originalDesignCanonicalDigest = serialJournal.Journal.OriginalDesignCanonicalDigest,
    postDesignCanonicalDigest = serialJournal.Journal.PostDesignCanonicalDigest,
    entries = serialJournal.Records
});
Check(Encoding.UTF8.GetBytes(legacyV1Body).SequenceEqual(frozenJournalBytes) &&
    Digest(legacyV1Body) == decodedJournal.Sha256,
    "codec must preserve the preexisting P09 journal v1 wire bytes and SHA");
HardwarePassJournalCodec.RequireCandidate(decodedJournal, serialJournal.CandidateDesign);
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Deserialize([.. frozenJournalBytes, (byte)' '])),
    "P09E012", "noncanonical trailing whitespace");
byte[] changedJournalBytes = frozenJournalBytes.ToArray();
changedJournalBytes[^2] ^= 1;
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Deserialize(changedJournalBytes)),
    "P09E012", "modified journal bytes without a new identity");
var duplicateRoot = Encoding.UTF8.GetString(frozenJournalBytes).Replace(
    "\"schemaVersion\":", "\"schemaVersion\":\"cw-int/pass-journal/v1\",\"schemaVersion\":",
    StringComparison.Ordinal);
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Deserialize(Encoding.UTF8.GetBytes(duplicateRoot))),
    "P09E012", "duplicate schema key");
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Serialize(serialJournal.Journal with
        { PostDesignCanonicalDigest = Hex('b') })),
    "P09E012", "unsealed changed post digest");
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Seal(serialJournal.Journal.OriginalDesignCanonicalDigest,
        serialJournal.Journal.PostDesignCanonicalDigest,
        serialJournal.Journal.Entries.Select((entry, index) => index == 0 ?
            entry with { OptionsSha256 = Hex('e') } : entry).ToArray())),
    "P09E012", "stale exact-options digest");
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Seal(serialJournal.Journal.OriginalDesignCanonicalDigest,
        serialJournal.Journal.PostDesignCanonicalDigest,
        serialJournal.Journal.Entries.Select((entry, index) => index == 0 ?
            entry with { ExactOptions = "\uD800" } : entry).ToArray())),
    "P09E012", "invalid unpaired UTF-16 surrogate in exact options");
await RefusesAsync(() => Task.FromResult(
    HardwarePassJournalCodec.Seal(serialJournal.Journal.OriginalDesignCanonicalDigest,
        serialJournal.Journal.PostDesignCanonicalDigest,
        serialJournal.Journal.Entries.Reverse().ToArray())),
    "P09E012", "untrusted pass wave order");
await RefusesAsync(() => Task.Run(() =>
    HardwarePassJournalCodec.RequireCandidate(decodedJournal,
        serialJournal.CandidateDesign with
        { Modules = serialJournal.CandidateDesign.Modules.Select(m => m.Id == "leaf" ?
            Tagged(m, "post", "changed") : m).ToArray() })),
    "P09E012", "journal is stale after canonical output mutation");
Console.WriteLine("CW-INT-07 strict journal codec fixture: round-trip and refusal mutations.");

var journalCacheStore = new BoundedHardwarePassMemoryCache();
var journalCache = CacheConfig(journalCacheStore, codec);
var coldJournal = await executor.RunAsync(design, journalPasses,
    new HardwarePassRunOptions(MaxConcurrency: 2)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    }, journalCache);
var warmJournal = await executor.RunAsync(design, journalPasses,
    new HardwarePassRunOptions(MaxConcurrency: 4)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    }, journalCache);
Check(coldJournal.Records.All(r => !r.CacheHit) &&
    warmJournal.Journal is not null &&
    warmJournal.Journal.Entries.All(r => r.CacheHit),
    "journal cache-hit metadata must distinguish cold and warm runs");
var changedProfile = journalPasses.ToArray();
changedProfile[0] = changedProfile[0] with { ProfileId = "cw-int07/changed-profile/v2" };
var isolatedProfile = await executor.RunAsync(design, changedProfile,
    new HardwarePassRunOptions(MaxConcurrency: 2)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    }, journalCache);
Check(isolatedProfile.Records.Where(r => r.PassId == "stamp").All(r => !r.CacheHit),
    "profile mutation invalidates every P09 module-local cache key");
var changedExactOptions = journalPasses.ToArray();
changedExactOptions[0] = changedExactOptions[0] with
{
    ExactOptions = "{\"mode\":\"changed-script\"}"
};
await RefusesAsync(() => executor.RunAsync(design, changedExactOptions,
    new HardwarePassRunOptions(MaxConcurrency: 2)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    }, journalCache), "P09E012", "stale exact-options SHA cannot enter the canonical journal");
var isolatedOptions = await executor.RunAsync(design, changedExactOptions,
    new HardwarePassRunOptions(MaxConcurrency: 2), journalCache);
Check(isolatedOptions.Records.Where(r => r.PassId == "stamp").All(r => !r.CacheHit),
    "unqualified cache keys bind exact options bytes even when the caller reuses a SHA");

var rejectTag = MakePass("reject-semantics", HardwarePassDependencyMode.FullyParallel,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => Task.FromResult(Tagged(ctx.Module, "reject", "yes")));
var waveCache = new BoundedHardwarePassMemoryCache();
await RefusesAsync(() => executor.RunAsync(design, [journalPasses[0], rejectTag],
    new HardwarePassRunOptions(MaxConcurrency: 4)
    {
        CaptureCanonicalJournal = true,
        SemanticValidator = new JournalFixtureValidator()
    }, CacheConfig(waveCache, codec)), "P09E011",
    "a failed semantic wave refuses all intermediate output");
Check(waveCache.Count == 0 &&
    design.Modules.All(m => Tag(m, "stamp") == "" && Tag(m, "reject") == ""),
    "failed second wave must not publish first wave cache or mutate original design");

var secondWaveFault = MakePass("second-wave-fault", HardwarePassDependencyMode.Serial,
    HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
    (ctx, _) => ctx.ModuleId == "right" ?
        throw new InvalidOperationException("fault after first wave") :
        Task.FromResult(ctx.Module));
var failureCache = new BoundedHardwarePassMemoryCache();
await RefusesAsync(() => executor.RunAsync(design,
    [journalPasses[0], secondWaveFault],
    new HardwarePassRunOptions(MaxConcurrency: 3),
    CacheConfig(failureCache, codec)),
    "P09E006", "later-wave failure rolls back all pending cache writes");
Check(failureCache.Count == 0, "no earlier successful wave cache entries survive failure");

await RefusesAsync(() => executor.RunAsync(design, journalPasses,
    new HardwarePassRunOptions { CaptureCanonicalJournal = true }),
    "P09E011", "canonical journal must require semantic validator");

Console.WriteLine("CW-INT-07 P09 journal fixture checks: serial/parallel, cache, semantic refusal and rollback.");
Console.WriteLine("P09 module-pass executor ALL SMOKE PASS; fixture checks do not prove RTL equivalence.");

sealed class JournalFixtureValidator : IHardwareIrValidator
{
    public HwValidationResult Validate(HwDesign design,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (design.Modules.Any(m => m.ArchitecturalTags is not null &&
            m.ArchitecturalTags.ContainsKey("reject")))
            return new HwValidationResult(false, null,
                [new HwDiagnostic("CWINT07FIXTURE", HwDiagnosticSeverity.Error,
                    "Synthetic semantic mutation refused.")]);
        var digest = new CanonicalHwirSerializer().ComputeSha256(design);
        return new HwValidationResult(true,
            new HwValidatedDesign(design, digest, []), []);
    }
}
sealed class FixtureOnlyModuleCodec : IQualifiedHardwareModuleCanonicalCodec
{
    public string SchemaId => "P09-test-fixture-no-nodes/v1";
    public string QualificationSha256 => new('c', 64);
    public byte[] Serialize(HwModule module)
    {
        if (module.Ports.Count != 0 || module.Nodes.Count != 0 ||
            module.Contract is not null || module.Origin is not null ||
            module.ClockDomains is not null)
            throw new InvalidOperationException("Fixture codec must refuse general HWIR.");
        var tags = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (module.ArchitecturalTags is not null)
            foreach (var pair in module.ArchitecturalTags)
                tags.Add(pair.Key, pair.Value);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            module.Id, module.Name,
            Instances = module.Instances.OrderBy(i => i.Id, StringComparer.Ordinal)
                .Select(i => new
                {
                    i.Id, i.ModuleReference, i.IpBindingId,
                    Ports = i.PortConnections.OrderBy(k => k.Key, StringComparer.Ordinal).ToArray(),
                    Params = i.Parameters.OrderBy(k => k.Key, StringComparer.Ordinal).ToArray()
                }).ToArray(),
            Tags = tags
        });
    }
}
sealed class SkippingPlanner : IHardwarePassPlanner
{
    public HardwarePassPlan Build(HwDesign design,
        IReadOnlyList<HardwarePassDefinition> passes)
    {
        var valid = new DeterministicHardwarePassPlanner().Build(design, passes);
        return valid with { Waves = valid.Waves.Skip(1).ToArray() };
    }
}
sealed class ClockMutatingPlanner : IHardwarePassPlanner
{
    public HardwarePassPlan Build(HwDesign design,
        IReadOnlyList<HardwarePassDefinition> passes)
    {
        var plan = new DeterministicHardwarePassPlanner().Build(design, passes);
        var clock = design.Modules.Single(m => m.Id == "top");
        ((HwClockDomain[])clock.ClockDomains!)[0] =
            new HwClockDomain("clk", HwClockEdge.Falling, null);
        return plan; // Same wave IDs, malicious module mutation.
    }
}
sealed class UnstableFixtureModuleCodec : IQualifiedHardwareModuleCanonicalCodec
{
    private readonly FixtureOnlyModuleCodec _stable = new();
    private int _counter;
    public string SchemaId => _stable.SchemaId;
    public string QualificationSha256 => _stable.QualificationSha256;
    public byte[] Serialize(HwModule module)
    {
        var bytes = _stable.Serialize(module);
        return [.. bytes, (byte)Interlocked.Increment(ref _counter)];
    }
}
sealed class MutatingFixtureModuleCodec : IQualifiedHardwareModuleCanonicalCodec
{
    private readonly FixtureOnlyModuleCodec _stable = new();
    public string SchemaId => _stable.SchemaId;
    public string QualificationSha256 => _stable.QualificationSha256;
    public byte[] Serialize(HwModule module)
    {
        if (module.Instances is HwInstanceNode[] items && items.Length > 0)
            items[0] = items[0] with { Id = "mutated-input" };
        return _stable.Serialize(module);
    }
}
sealed class UnqualifiedModuleCodec : IQualifiedHardwareModuleCanonicalCodec
{
    public string SchemaId => "unqualified";
    public string QualificationSha256 => "";
    public byte[] Serialize(HwModule module) => [];
}
sealed class CorruptingCache(IHardwarePassContentCache inner) : IHardwarePassContentCache
{
    public bool TryGet(string key, out HardwarePassCacheEntry? entry)
    {
        if (inner.TryGet(key, out entry) && entry is not null)
        {
            entry = entry with { OutputSha256 = new string('f', 64) };
            return true;
        }
        return false;
    }
    public void Put(string key, HardwarePassCacheEntry entry) => inner.Put(key, entry);
}
