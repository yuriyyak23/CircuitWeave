using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration.PassExecution;
using CircuitWeave.Orchestration.PassExecution.External;
using CircuitWeave.ToolBridge;

static void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException("EXT16 assertion: " + reason);
}
static string Sha(string input) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
static string Hex(char c) => new(c, 64);
static HwDesign Design(params HwModule[] modules) =>
    new("hwir/v0.1", "top", modules,
        new HwToolchainIdentity("11.0.100-rc.2", "15.0", "fixture", "fixture"), []);
static ExternalOptimizerPin Pin(ExternalOptimizerKind kind, string version) =>
    new(kind, "trusted_" + kind.ToString().ToLowerInvariant(), "fixture.v1",
        Hex('a'), Sha(version), Hex('b'));
static string SourceText(ExternalOptimizerKind kind) => kind switch
{
    ExternalOptimizerKind.Circt => "module {\n}\n",
    ExternalOptimizerKind.Yosys => "module top(output wire y); assign y = 1'b1; endmodule\n",
    ExternalOptimizerKind.Abc => ".model top\n.outputs y\n.names y\n1\n.end\n",
    _ => throw new InvalidOperationException()
};
static ExternalOptimizationSource Source(HwDesign design, string text) =>
    new("top", "top", text, Sha(text),
        new CanonicalHwirSerializer().ComputeSha256(design));
static async Task Expect(string code, string label, Func<Task<ExternalOptimizationRun>> action)
{
    try { await action(); }
    catch (HardwarePassExecutionException ex) when (ex.Code == code)
    {
        Console.WriteLine("PASS negative " + label + " => " + code);
        return;
    }
    throw new InvalidOperationException("Expected " + code + " on " + label);
}

var design = Design(new HwModule("top", "top", [], [], []));
var canonical = new CanonicalHwirSerializer().ComputeSha256(design);
var directories = new List<string>();
string Empty()
{
    var path = Path.Combine(Path.GetTempPath(), "cw-ext16-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    File.SetUnixFileMode(path, UnixFileMode.UserRead |
        UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    directories.Add(path);
    return path;
}
async Task<ExternalOptimizationRun> Run(
    TestToolBridge tool, ExternalOptimizerPin pin,
    ExternalOptimizationSource? source = null, IExternalNetlistRefutationOracle? oracle = null,
    IExternalOptimizationCandidateCache? cache = null,
    IExternalOptimizationSourceGate? gate = null,
    string? workspace = null, HwDesign? hw = null)
{
    var current = hw ?? design;
    return await new ExternalOptimizationCandidateExecutor(
        tool, gate ?? new FixtureSourceGate(), oracle, cache).RunAsync(
        current, [source ?? Source(current, SourceText(pin.Kind))], pin,
        workspace ?? Empty(), TimeSpan.FromSeconds(5));
}

try
{
    foreach (var kind in Enum.GetValues<ExternalOptimizerKind>())
    {
        var version = kind + " pinned fixture\n";
        var pin = Pin(kind, version);
        var tool = new TestToolBridge(pin, version, "copy");
        var first = await Run(tool, pin);
        Check(first.PassRun.Records.Count == 1, "one P09 record");
        Check(first.PassRun.Records[0].PassId == "ext16-" +
            kind.ToString().ToLowerInvariant(), "planner/executor pass ID");
        Check(new CanonicalHwirSerializer().ComputeSha256(first.PassRun.CandidateDesign) ==
            canonical, "HWIR remained canonical byte-identical");
        Check(first.PassRun.CandidateDesign.Evidence.Count == 0,
            "P09 clears evidence, does not promote an EDA observation");
        var c = first.Candidates.Single();
        Check(c.Assessment == ExternalOptimizationAssessment.ByteIdentical &&
            c.OutputSha256 == c.InputSha256 && !c.CacheHit, "identity observation only");
        Check(c.ToolExitCode == 0 && c.ToolAuditSha256 is { Length: 64 },
            "redacted ToolBridge invocation fingerprint preserved, not used as proof");
        Check(tool.Optimizations == 2 && tool.VersionProbes == 1,
            "version pin checked and both P09 replays executed");
        var second = await Run(new TestToolBridge(pin, version, "copy"), pin);
        Check(second.Candidates.Single().CacheKey == c.CacheKey &&
            second.Candidates.Single().OutputSha256 == c.OutputSha256,
            "identical input pins produce stable keys and candidate digests");
        Console.WriteLine("PASS positive: " + kind + " deterministic profile with fake bridge only.");
    }

    // Integration fixture: two independent module-local inputs occupy the
    // same P09 wave. A failed module must not publish partial candidate cache.
    var multiVersion = "multi yosys fixture\n";
    var multiPin = Pin(ExternalOptimizerKind.Yosys, multiVersion);
    var multiDesign = Design(
        new HwModule("top", "top", [], [], []),
        new HwModule("leaf", "leaf", [], [], []));
    var multiDigest = new CanonicalHwirSerializer().ComputeSha256(multiDesign);
    var leafSourceText = "module leaf(output wire y); assign y = 1'b1; endmodule\n";
    var multiSources = new ExternalOptimizationSource[]
    {
        new("top", "top", SourceText(ExternalOptimizerKind.Yosys),
            Sha(SourceText(ExternalOptimizerKind.Yosys)), multiDigest),
        new("leaf", "leaf", leafSourceText, Sha(leafSourceText), multiDigest)
    };
    var multiTool = new TestToolBridge(multiPin, multiVersion, "copy");
    var multiRun = await new ExternalOptimizationCandidateExecutor(
        multiTool, new MultiModuleFixtureGate()).RunAsync(
            multiDesign, multiSources, multiPin, Empty(), TimeSpan.FromSeconds(5));
    Check(multiRun.PassRun.Records.Select(r => r.ModuleId).SequenceEqual(
        ["leaf", "top"]) &&
        multiRun.Candidates.Select(c => c.ModuleId).SequenceEqual(["leaf", "top"]) &&
        multiRun.Candidates.All(c => c.Assessment == ExternalOptimizationAssessment.ByteIdentical) &&
        multiTool.Optimizations == 4 &&
        new CanonicalHwirSerializer().ComputeSha256(multiRun.PassRun.CandidateDesign) ==
            multiDigest,
        "two independent module-local candidates commit in lexical P09 order");
    var noPartialCache = new BoundedExternalOptimizationCandidateCache();
    await Expect("EXT16E005", "two-module wave refuses a late broken module", async () =>
        await new ExternalOptimizationCandidateExecutor(
            new TestToolBridge(multiPin, multiVersion, "missing-top"),
            new MultiModuleFixtureGate(), cache: noPartialCache).RunAsync(
                multiDesign, multiSources, multiPin, Empty(), TimeSpan.FromSeconds(5)));
    Check(noPartialCache.Count == 0 && noPartialCache.TotalUtf8Bytes == 0,
        "failed P09 wave cannot publish a partial candidate cache");

    var yosysVersion = "yosys fixture\n";
    var baselinePin = Pin(ExternalOptimizerKind.Yosys, yosysVersion);
    var baseline = new TestToolBridge(baselinePin, yosysVersion, "copy");
    var store = new BoundedExternalOptimizationCandidateCache(4);
    var cold = await Run(baseline, baselinePin, cache: store);
    Check(!cold.Candidates.Single().CacheHit, "cold candidate cache");
    var warm = new TestToolBridge(baselinePin, yosysVersion, "copy");
    var hot = await Run(warm, baselinePin, cache: store);
    Check(hot.Candidates.Single().CacheHit && warm.Optimizations == 0 &&
        warm.VersionProbes == 1, "warm cache still probes tool version");
    Check(hot.Candidates.Single().OutputText == SourceText(ExternalOptimizerKind.Yosys),
        "candidate cache retained exact content");

    // The original cache counted only records, permitting 100,000 x 8 MiB
    // of output. Test byte-bounded deterministic lexical eviction explicitly.
    var byteCache = new BoundedExternalOptimizationCandidateCache(
        maxEntries: 4, maxTotalUtf8Bytes: 90);
    var firstBytes = new string('x', 60);
    var secondBytes = new string('y', 60);
    var firstEntry = cold.Candidates.Single() with
    {
        CacheKey = Hex('1'), OutputText = firstBytes,
        OutputSha256 = Sha(firstBytes), Assessment = ExternalOptimizationAssessment.Unproven
    };
    byteCache.Put(firstEntry.CacheKey, firstEntry);
    var secondEntry = firstEntry with
    {
        CacheKey = Hex('2'), OutputText = secondBytes, OutputSha256 = Sha(secondBytes)
    };
    byteCache.Put(secondEntry.CacheKey, secondEntry);
    Check(byteCache.Count == 1 && byteCache.TotalUtf8Bytes == 60 &&
        !byteCache.TryGet(firstEntry.CacheKey, out _) &&
        byteCache.TryGet(secondEntry.CacheKey, out _),
        "bounded byte cache evicts lexically and never exceeds byte budget");
    try
    {
        byteCache.Put(Hex('3'), firstEntry with
        {
            CacheKey = Hex('3'), OutputText = new string('z', 91)
        });
        throw new InvalidOperationException("Expected EXT16E006 for oversized cache record.");
    }
    catch (HardwarePassExecutionException ex) when (ex.Code == "EXT16E006")
    {
        Check(byteCache.Count == 1 && byteCache.TotalUtf8Bytes == 60,
            "oversized cache attempt did not alter existing entries");
    }

    var retargeted = baselinePin with { ExecutableSha256 = Hex('c') };
    var retargetedTool = new TestToolBridge(retargeted, yosysVersion, "copy");
    var pinChanged = await Run(retargetedTool, retargeted, cache: store);
    Check(!pinChanged.Candidates.Single().CacheHit && retargetedTool.Optimizations == 2 &&
        pinChanged.Candidates.Single().CacheKey != cold.Candidates.Single().CacheKey,
        "changing executable digest invalidates candidate cache");
    var revisionChanged = baselinePin with { Revision = "fixture.v2" };
    var revisionTool = new TestToolBridge(revisionChanged, yosysVersion, "copy");
    Check(!(await Run(revisionTool, revisionChanged, cache: store))
        .Candidates.Single().CacheHit, "changing revision invalidates cache");
    var targetChanged = baselinePin with { TargetSha256 = Hex('d') };
    Check(!(await Run(new TestToolBridge(targetChanged, yosysVersion, "copy"),
        targetChanged, cache: store)).Candidates.Single().CacheHit,
        "changing target invalidates cache");
    var newText = SourceText(ExternalOptimizerKind.Yosys) + "// changed\n";
    Check(!(await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"),
        baselinePin, source: Source(design, newText), cache: store))
        .Candidates.Single().CacheHit, "changing input netlist invalidates cache");
    Console.WriteLine("PASS positive: external candidate cache pin/target/input invalidation.");

    await Expect("EXT16E004", "version probe wrote unexpected files", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "version-spill"),
            baselinePin));
    await Expect("EXT16E004", "version probe opened workspace permissions", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "version-chmod"),
            baselinePin));
    await Expect("EXT16E003", "wrong executable SHA", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"),
            baselinePin with { ExecutableSha256 = Hex('e') }));
    await Expect("EXT16E003", "wrong version output SHA", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion + "changed", "copy"), baselinePin));
    await Expect("EXT16E002", "changed source digest", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            source: Source(design, newText) with { Sha256 = Sha("old") }));
    await Expect("EXT16E002", "source gate refusal", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            gate: new FixtureSourceGate(false)));
    await Expect("EXT16E002", "unqualified top injection", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            source: Source(design, SourceText(ExternalOptimizerKind.Yosys)) with
            { Top = "top; shell" }));
    var childDesign = Design(new HwModule("top", "top", [], [], [
        new HwInstanceNode("child", "top", new Dictionary<string, string>(),
            new Dictionary<string, string>())
    ]));
    await Expect("EXT16E002", "module-local hierarchy refusal", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            hw: childDesign));
    await Expect("EXT16E005", "success exit but output absent", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "missing"), baselinePin));
    await Expect("EXT16E005", "accepted source file mutated", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "input-mutate"), baselinePin));
    await Expect("EXT16E005", "generated Yosys script mutated", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "script-mutate"), baselinePin));
    await Expect("EXT16E005", "nonzero tool exit", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "nonzero"), baselinePin));
    await Expect("EXT16E005", "invalid UTF-8 output", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "invalid-utf8"), baselinePin));
    await Expect("EXT16E005", "output exceeds byte budget", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "oversized"), baselinePin));
    await Expect("EXT16E008", "nondeterministic tool output", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "nondeterministic"), baselinePin));
    var changed = await Run(new TestToolBridge(baselinePin, yosysVersion, "mutate"),
        baselinePin);
    Check(changed.Candidates.Single().Assessment == ExternalOptimizationAssessment.Unproven &&
        changed.Candidates.Single().OutputSha256 !=
        changed.Candidates.Single().InputSha256, "changed netlist remains candidate");
    await Expect("EXT16E007", "independent fixture negative oracle", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "mutate"),
            baselinePin, oracle: new RejectChangedFixtureOracle()));
    var mutatedStore = new BoundedExternalOptimizationCandidateCache(4);
    await Run(new TestToolBridge(baselinePin, yosysVersion, "mutate"),
        baselinePin, cache: mutatedStore);
    await Expect("EXT16E007", "cached mutation independently refuted", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            oracle: new RejectChangedFixtureOracle(), cache: mutatedStore));
    await Expect("EXT16E006", "forged byte-identity cache assessment", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            cache: new ForgedAssessmentFixtureCache(cold.Candidates.Single())));
    await Expect("EXT16E002", "source gate mutation of its detached input", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"), baselinePin,
            gate: new MutatingFixtureGate()));
    Check(new CanonicalHwirSerializer().ComputeSha256(design) == canonical,
        "malicious gate did not mutate caller-owned HWIR");

    // Adversarial caller edits the original module array during an awaited version
    // probe. P09 must run on the canonical snapshot taken BEFORE that await.
    var callerModules = new[] { new HwModule("top", "top", [], [], []) };
    var mutableDesign = Design(callerModules);
    var beforeCallerMutation = new CanonicalHwirSerializer().ComputeSha256(mutableDesign);
    var raceTool = new TestToolBridge(baselinePin, yosysVersion, "copy",
        onVersion: () => callerModules[0] = callerModules[0] with
        {
            Name = "changed_while_awaiting"
        });
    var raced = await Run(raceTool, baselinePin, hw: mutableDesign);
    Check(new CanonicalHwirSerializer().ComputeSha256(mutableDesign) != beforeCallerMutation &&
        new CanonicalHwirSerializer().ComputeSha256(raced.PassRun.CandidateDesign) ==
        beforeCallerMutation && raced.Candidates.Single().DesignSha256 == beforeCallerMutation,
        "tool-side asynchronous mutation cannot swap the accepted HWIR snapshot");
    await Expect("EXT16E006", "corrupt cache entry", async () =>
        await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"),
            baselinePin, cache: new CorruptFixtureCache(cold.Candidates.Single())));
    await Expect("EXT16E001", "nonempty workspace", async () =>
    {
        var path = Empty();
        await File.WriteAllTextAsync(Path.Combine(path, "stale"), "bad");
        return await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"),
            baselinePin, workspace: path);
    });
    await Expect("EXT16E001", "world-readable workspace", async () =>
    {
        var path = Empty();
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite |
            UnixFileMode.UserExecute | UnixFileMode.GroupRead |
            UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        return await Run(new TestToolBridge(baselinePin, yosysVersion, "copy"),
            baselinePin, workspace: path);
    });
    Console.WriteLine("PASS: EXT16 fake-process candidate-only positive/negative/mutation suite.");
    Console.WriteLine("NOT RUN: real CIRCT/Yosys/ABC and independent netlist equivalence.");
}
finally
{
    foreach (var path in directories)
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
}

sealed class MultiModuleFixtureGate : IExternalOptimizationSourceGate
{
    public string QualificationSha256 => new('3', 64);
    public bool Authorize(HwDesign design, HwModule module, ExternalOptimizationSource source) =>
        design.Modules.Count == 2 && source.Top == module.Name &&
        source.ModuleId == module.Id;
}

sealed class FixtureSourceGate(bool allow = true) : IExternalOptimizationSourceGate
{
    public string QualificationSha256 => new('3', 64);
    public bool Authorize(HwDesign design, HwModule module, ExternalOptimizationSource source) =>
        allow && module.Id == "top" && source.Top == "top" &&
        design.Modules.Count == 1 && source.ModuleId == module.Id;
}

sealed class MutatingFixtureGate : IExternalOptimizationSourceGate
{
    public string QualificationSha256 => new('3', 64);
    public bool Authorize(HwDesign design, HwModule module, ExternalOptimizationSource source)
    {
        ((HwModule[])design.Modules)[0] = module with { Name = "mutation" };
        return true;
    }
}

sealed class ForgedAssessmentFixtureCache(ExternalOptimizationCandidate template) :
    IExternalOptimizationCandidateCache
{
    public bool TryGet(string key, out ExternalOptimizationCandidate? candidate)
    {
        candidate = template with
        {
            CacheKey = key,
            Assessment = ExternalOptimizationAssessment.Unproven
        };
        return true;
    }
    public void Put(string key, ExternalOptimizationCandidate candidate) =>
        throw new InvalidOperationException("Fixture cache should not be written.");
}

sealed class RejectChangedFixtureOracle : IExternalNetlistRefutationOracle
{
    public Task<bool> RefutesAsync(string reference, string candidate,
        CancellationToken cancellationToken) =>
        Task.FromResult(reference != candidate);
}

sealed class CorruptFixtureCache(ExternalOptimizationCandidate template) :
    IExternalOptimizationCandidateCache
{
    public bool TryGet(string key, out ExternalOptimizationCandidate? candidate)
    {
        candidate = template with { CacheKey = key, OutputText = "corrupted" };
        return true;
    }
    public void Put(string key, ExternalOptimizationCandidate candidate) =>
        throw new InvalidOperationException("Fixture cache should not be written.");
}

sealed class TestToolBridge(ExternalOptimizerPin pin, string version,
    string behavior, Action? onVersion = null)
    : IHardwareToolBridge
{
    private static void Ensure(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
    public int Optimizations { get; private set; }
    public int VersionProbes { get; private set; }

    public async Task<ToolInvocationResult> InvokeAsync(
        ToolInvocation invocation, CancellationToken cancellationToken = default)
    {
        Ensure(invocation.Environment is not null &&
            invocation.Environment.TryGetValue("LANG", out var lang) && lang == "C" &&
            invocation.Environment.TryGetValue("LC_ALL", out var locale) && locale == "C" &&
            invocation.Environment.TryGetValue("TZ", out var zone) && zone == "UTC" &&
            invocation.Environment.TryGetValue("SOURCE_DATE_EPOCH", out var epoch) && epoch == "0",
            "only fixed deterministic EDA environment is passed");
        var args = invocation.Arguments;
        var isVersion = pin.Kind switch
        {
            ExternalOptimizerKind.Circt => args.SequenceEqual(["--version"]),
            ExternalOptimizerKind.Yosys => args.SequenceEqual(["-V"]),
            ExternalOptimizerKind.Abc => args.SequenceEqual(["-c", "version"]),
            _ => false
        };
        if (isVersion)
        {
            VersionProbes++;
            onVersion?.Invoke();
            if (behavior == "version-spill")
                await File.WriteAllTextAsync(
                    Path.Combine(invocation.WorkingDirectory, "unexpected"),
                    "side effect", cancellationToken);
            if (behavior == "version-chmod")
                File.SetUnixFileMode(invocation.WorkingDirectory,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite |
                    UnixFileMode.UserExecute | UnixFileMode.OtherRead);
            return Result(version);
        }
        Ensure(File.GetUnixFileMode(invocation.WorkingDirectory) ==
            (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute),
            "candidate materialization directory is private 0700");
        Optimizations++;
        var extension = pin.Kind switch
        {
            ExternalOptimizerKind.Circt => "mlir",
            ExternalOptimizerKind.Yosys => "v",
            ExternalOptimizerKind.Abc => "blif",
            _ => throw new InvalidOperationException()
        };
        var input = Path.Combine(invocation.WorkingDirectory, "input." + extension);
        var candidate = Path.Combine(invocation.WorkingDirectory, "candidate." + extension);
        var original = await File.ReadAllTextAsync(input, cancellationToken);
        if (pin.Kind == ExternalOptimizerKind.Yosys)
        {
            Ensure(args.SequenceEqual(["-Q", "-T", "-s", "optimize.ys"]),
                "fixed yosys CLI flags");
            var script = await File.ReadAllTextAsync(
                Path.Combine(invocation.WorkingDirectory, "optimize.ys"), cancellationToken);
            var expectedTop = original.Contains("module leaf(", StringComparison.Ordinal)
                ? "leaf" : "top";
            Ensure(script.Contains("hierarchy -check -top " + expectedTop + "\n",
                StringComparison.Ordinal) &&
                script.Contains("write_verilog -noattr candidate.v\n", StringComparison.Ordinal),
                "fixed Yosys script and top");
        }
        if (pin.Kind == ExternalOptimizerKind.Circt)
            Ensure(args.SequenceEqual(["input.mlir", "--canonicalize", "--cse",
                "-o", "candidate.mlir"]), "fixed CIRCT pipeline");
        if (pin.Kind == ExternalOptimizerKind.Abc)
            Ensure(args.SequenceEqual(["-c", "read_blif input.blif; strash; dc2; write_blif candidate.blif"]),
                "fixed ABC profile");
        if (behavior == "input-mutate")
            await File.AppendAllTextAsync(input, "//tampered", cancellationToken);
        if (behavior == "script-mutate" && pin.Kind == ExternalOptimizerKind.Yosys)
            await File.AppendAllTextAsync(
                Path.Combine(invocation.WorkingDirectory, "optimize.ys"),
                "# tampered", cancellationToken);
        if (behavior == "nonzero") return Result("", 17);
        if (behavior == "invalid-utf8")
        {
            await File.WriteAllBytesAsync(candidate, new byte[] { 0xff }, cancellationToken);
            return Result("");
        }
        if (behavior == "oversized")
        {
            await File.WriteAllBytesAsync(candidate, new byte[8 * 1024 * 1024 + 1],
                cancellationToken);
            return Result("");
        }
        if (behavior != "missing" &&
            !(behavior == "missing-top" &&
              original.Contains("module top(", StringComparison.Ordinal)))
        {
            var output = behavior switch
            {
                "mutate" => original.Replace("1'b1", "1'b0", StringComparison.Ordinal) + "\n",
                "nondeterministic" => original + Optimizations,
                _ => original
            };
            await File.WriteAllTextAsync(candidate, output, cancellationToken);
        }
        return Result("");
    }

    private ToolInvocationResult Result(string stdout, int exitCode = 0) =>
        new(pin.ToolId, pin.ExecutableSha256, exitCode, stdout, "", TimeSpan.Zero, false)
        {
            Audit = new ToolAuditRecord(pin.ToolId, pin.ExecutableSha256,
                new string('1', 64),
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stdout)))
                    .ToLowerInvariant(),
                new string('2', 64), exitCode,
                exitCode == 0 ? ToolBridgeDiagnosticCodes.Success :
                    ToolBridgeDiagnosticCodes.NonzeroExit,
                false, 0)
        };
}
