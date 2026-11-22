using System.Security.Cryptography;
using System.Text;
using CircuitWeave.ToolBridge;
using CircuitWeave.ToolBridge.External;

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("EXT01 FAIL " + label);
    Console.WriteLine("PASS " + label);
}
static async Task<T> Denies<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T error) { return error; }
    throw new InvalidOperationException("Expected refusal: " + typeof(T).Name);
}
static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

if (!OperatingSystem.IsLinux())
    throw new InvalidOperationException("EXT01 Linux-only tests; other host is BLOCKED, not PASS.");

var temp = Path.Combine(Path.GetTempPath(), "cw-ext01-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
var file = Path.Combine(temp, "unit.sv");
var bytes = Encoding.UTF8.GetBytes("module unit; endmodule\n");
await File.WriteAllBytesAsync(file, bytes);
// A real root-owned system tool hash is used for prelaunch pin validation.
var pin = new PinnedTool("fixture", "/usr/bin/printf",
    Sha(await File.ReadAllBytesAsync("/usr/bin/printf")));
var capabilityInputs = new List<string> { "sv" };
var advertised = new ExternalToolCapability("fixture-provider", "lint", "v1",
    capabilityInputs, new List<string> { "diagnostic-json" }, "linux");
var actionArgs = new List<string> { "--input", "@input:source" };
var budget = new ExternalActionBudget(TimeSpan.FromSeconds(2), 1500, 32L * 1024 * 1024, 4096);
ExternalToolProfile MakeProfile(PinnedTool currentPin, ExternalActionBudget? currentBudget = null,
    string exactVersion = "unqualified-fixture-v1") => new(
    "fixture-provider", currentPin, exactVersion, "linux",
    "https://www.gnu.org/software/coreutils/", "LicenseRef-UNQUALIFIED-TEST",
    "fixture-NOTICE-UNVERIFIED", new string('b', 64),
    "fixture-SBOM-UNVERIFIED", new string('c', 64),
    [advertised], [new ExternalActionDefinition("lint-unit", "lint",
        "sv", "diagnostic-json", actionArgs, currentBudget ?? budget)]);
var profile = MakeProfile(pin);
var profile2 = MakeProfile(pin);
Check(profile.Digest == profile2.Digest && profile.Digest.Length == 64,
    "stable immutable profile digest");
capabilityInputs.Add("malicious");
actionArgs.Add("--injected");
Check(profile.Capabilities[0].InputFormats.Count == 1 &&
    profile.Actions[0].Argv.Length == 2 &&
    profile.Digest == profile2.Digest, "defensive-copy caller collections");

var fake = new NeverExecuteBridge();
var view = new ExternalToolCapabilityView(fake, [pin], [profile]);
Check(view.DescribeCapabilities().Count == 1 &&
    view.DescribeCapabilities()[0].CapabilityId == "lint",
    "capability projection matches approved pin");
var pinDrift = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalToolCapabilityView(fake,
        [pin with { Sha256 = new string('d', 64) }], [profile])));
Check(pinDrift.Code == "CW-EXT01-PIN", "changed registration pin rejected");
var planner = new ExternalToolActionPlanner(fake);
var identity = new ExternalInputIdentity("source", "unit.sv", "sv", bytes.Length, Sha(bytes));
var inputs = new[] { identity };
var plan = await planner.PlanAsync(profile, "lint-unit", temp, inputs,
    new Dictionary<string, string> { ["LANG"] = "C", ["TZ"] = "UTC" });
var replay = await planner.PlanAsync(profile2, "lint-unit", temp, inputs,
    new Dictionary<string, string> { ["TZ"] = "UTC", ["LANG"] = "C" });
Check(plan.ActionDigest == replay.ActionDigest &&
    plan.ExpectedRunnerInvocationDigest == replay.ExpectedRunnerInvocationDigest &&
    plan.Invocation.Arguments.SequenceEqual(replay.Invocation.Arguments) &&
    plan.ActionDigest.Length == 64, "deterministic action and runner replay");
Check(plan.Invocation.Arguments[1] == file && plan.Invocation.ToolId == "fixture" &&
    plan.Invocation.Timeout == budget.WallTime && plan.Invocation.MaxCapturedCharacters == 4096,
    "exact argv binding and time/output budget");
Check(plan.ActionDigest != (await planner.PlanAsync(
    MakeProfile(pin, budget with { MaxResidentBytes = budget.MaxResidentBytes + 1 }),
    "lint-unit", temp, inputs)).ActionDigest, "resource budget changes digest");
Check(profile.Digest != MakeProfile(pin, exactVersion: "unqualified-fixture-v2").Digest,
    "version changes profile digest");
Check(profile.Digest != MakeProfile(pin with { Sha256 = new string('d', 64) }).Digest,
    "binary hash changes profile digest");

Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "unknown", temp, inputs))).Code ==
    "CW-EXT01-CAP", "unknown action/capability rejected");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp, inputs,
        new Dictionary<string, string> { ["PATH"] = "/usr/bin" }))).Code ==
    "CW-EXT01-ENV", "PATH environment rejected");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp, inputs,
        new Dictionary<string, string> { ["LD_PRELOAD"] = "evil.so" }))).Code ==
    "CW-EXT01-ENV", "loader environment rejected");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { RelativePath = "../escape.sv" }]))).Code ==
    "CW-EXT01-INPUT", "path traversal refused");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { RelativePath = "script.sh" }]))).Code ==
    "CW-EXT01-INPUT", "workspace script input refused");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { Sha256 = new string('e', 64) }]))).Code ==
    "CW-EXT01-DRIFT", "input sha mutation refused");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity, identity with { Role = "extra" }]))).Code ==
    "CW-EXT01-INPUT", "closure must bind all sources");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { Format = "python" }]))).Code ==
    "CW-EXT01-INPUT", "unknown input format denied");

var symlink = Path.Combine(temp, "link.sv");
File.CreateSymbolicLink(symlink, file);
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { RelativePath = "link.sv" }]))).Code ==
    "CW-EXT01-PATH", "symlink input denied");

// CW-INT-14 openat2: nested relative inputs must be read via a workspace fd.
// A symlink in an intermediate component must not be traversed, even when
// it points to a matching byte sequence outside the owned workspace.
var nestedDirectory = Path.Combine(temp, "nested");
Directory.CreateDirectory(nestedDirectory);
var nestedFile = Path.Combine(nestedDirectory, "input.sv");
await File.WriteAllBytesAsync(nestedFile, bytes);
var nestedIdentity = identity with { RelativePath = "nested/input.sv" };
var nestedPlan = await planner.PlanAsync(profile, "lint-unit", temp, [nestedIdentity]);
Check(nestedPlan.Invocation.Arguments[1] == nestedFile,
    "nested regular source admitted with exact canonical argv");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(nestedPlan, nestedPlan.ActionDigest))).Code ==
    "CW-EXT01-ISOLATION", "descriptor-anchored nested source still cannot launch EDA");

var externalNested = Path.Combine(Path.GetTempPath(),
    "cw-ext01-external-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(externalNested);
await File.WriteAllBytesAsync(Path.Combine(externalNested, "input.sv"), bytes);
var oldNestedDirectory = Path.Combine(temp, "nested-old");
Directory.Move(nestedDirectory, oldNestedDirectory);
Directory.CreateSymbolicLink(nestedDirectory, externalNested);
try
{
    Check((await Denies<ExternalToolRefusal>(async () =>
        await planner.PlanAsync(profile, "lint-unit", temp, [nestedIdentity]))).Code ==
        "CW-EXT01-PATH", "openat2 denies intermediate symlink to matching external bytes");
    Check((await Denies<ExternalToolRefusal>(async () =>
        await planner.ExecuteApprovedAsync(nestedPlan, nestedPlan.ActionDigest))).Code ==
        "CW-EXT01-PATH", "approval preflight denies post-plan intermediate symlink");
}
finally
{
    Directory.Delete(nestedDirectory);
    Directory.Move(oldNestedDirectory, nestedDirectory);
    Directory.Delete(externalNested, recursive: true);
}
Check(fake.Invocations == 0, "openat2 input checks never invoke native tools");


var invalidBudget = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    MakeProfile(pin, budget with { WallTime = TimeSpan.Zero })));
Check(invalidBudget.Code == "CW-EXT01-BUDGET", "invalid timeout budget refused");
var cancelled = await Denies<OperationCanceledException>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp, inputs,
        cancellationToken: new CancellationToken(true)));
Check(cancelled.CancellationToken.IsCancellationRequested, "plan cancellation propagated");
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(plan, new string('0', 64)))).Code ==
    "CW-EXT01-APPROVAL", "approval digest mutation rejected");
// CW-INT-14: approval is not a license to skip re-reading actual bytes.
// Every test below asserts refusal; no native EDA process is invoked.
var golden = Path.Combine(Path.GetTempPath(), "cw-int14-golden-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(golden);
var goldenFile = Path.Combine(golden, "Golden.cs");
var goldenBytes = Encoding.UTF8.GetBytes("public static class Golden { public const int Value = 42; }\\n");
await File.WriteAllBytesAsync(goldenFile, goldenBytes);
var goldenBefore = Sha(await File.ReadAllBytesAsync(goldenFile));

var mutatedBytes = (byte[])bytes.Clone();
mutatedBytes[0] ^= 1; // Same file size: exercise SHA drift, not a size refusal.
await File.WriteAllBytesAsync(file, mutatedBytes);
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(plan, plan.ActionDigest))).Code ==
    "CW-EXT01-DRIFT", "post-plan source byte mutation denied before tool launch");
await File.WriteAllBytesAsync(file, bytes);

var original = Path.Combine(temp, "original.sv");
File.Move(file, original);
File.CreateSymbolicLink(file, original);
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(plan, plan.ActionDigest))).Code ==
    "CW-EXT01-PATH", "post-plan symlink swap denied before tool launch");
File.Delete(file);
File.Move(original, file);

var swapped = temp + "-moved";
Directory.Move(temp, swapped);
Directory.CreateSymbolicLink(temp, swapped);
try
{
    Check((await Denies<ExternalToolRefusal>(async () =>
        await planner.ExecuteApprovedAsync(plan, plan.ActionDigest))).Code ==
        "CW-EXT01-PATH", "post-plan workspace symlink swap denied");
}
finally
{
    Directory.Delete(temp);
    Directory.Move(swapped, temp);
}

var stalePinPlan = await planner.PlanAsync(
    MakeProfile(pin with { Sha256 = new string('e', 64) }),
    "lint-unit", temp, inputs);
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(stalePinPlan, stalePinPlan.ActionDigest))).Code ==
    "CW-EXT01-PIN", "post-plan wrong binary pin denied before execution");

var writableExecutable = Path.Combine(temp, "local-tool");
await File.WriteAllBytesAsync(writableExecutable, Encoding.UTF8.GetBytes("not executable"));
var untrustedPin = new PinnedTool("fixture", writableExecutable,
    Sha(await File.ReadAllBytesAsync(writableExecutable)));
var untrustedPlan = await planner.PlanAsync(MakeProfile(untrustedPin),
    "lint-unit", temp, inputs);
Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(untrustedPlan, untrustedPlan.ActionDigest))).Code ==
    "CW-EXT01-PIN", "user-controlled binary rejected even with matching SHA");

Check((await Denies<ExternalToolRefusal>(async () =>
    await planner.ExecuteApprovedAsync(plan, plan.ActionDigest))).Code ==
    "CW-EXT01-ISOLATION", "valid rehashed approval still blocked without OS containment");
Check(Sha(await File.ReadAllBytesAsync(goldenFile)) == goldenBefore,
    "Golden fixture bytes unchanged across approval and mutation refusals");
Directory.Delete(golden, recursive: true);
await Denies<OperationCanceledException>(async () =>
    await planner.ExecuteApprovedAsync(plan, plan.ActionDigest,
        new CancellationToken(true)));
Check(fake.Invocations == 0, "no executable invoked, even on cancel/timeout");

ToolInvocationResult BuildResult(int exit, bool truncated, string code, string inputSha)
{
    const string stdout = "fixture-output";
    var outputSha = Sha(Encoding.UTF8.GetBytes(stdout));
    var emptySha = Sha([]);
    var audit = new ToolAuditRecord(pin.Id, pin.Sha256, inputSha, outputSha,
        emptySha, exit, code, truncated, 17);
    return new ToolInvocationResult(pin.Id, pin.Sha256, exit, stdout, "",
        TimeSpan.FromMilliseconds(17), truncated) { Audit = audit };
}
var raw = ExternalToolActionPlanner.Observe(plan,
    BuildResult(0, false, ToolBridgeDiagnosticCodes.Success, plan.ExpectedRunnerInvocationDigest));
Check(raw.ExitCode == 0 && !raw.OutputTruncated && raw.Artifacts.Count == 0,
    "accepted synthetic process observation is raw, never proof");
foreach (var (exit, truncated, code) in new[]
{
    (1, false, ToolBridgeDiagnosticCodes.NonzeroExit),
    (0, true, ToolBridgeDiagnosticCodes.OutputLimit)
})
{
    Check((await Denies<ExternalToolRefusal>(() => Task.Run(() =>
        ExternalToolActionPlanner.Observe(plan, BuildResult(exit, truncated, code,
            plan.ExpectedRunnerInvocationDigest))))).Code == "CW-EXT01-OUTCOME",
        "nonzero-or-truncated-observation-refused");
}
Check((await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    ExternalToolActionPlanner.Observe(plan, BuildResult(0, false,
        ToolBridgeDiagnosticCodes.Success, new string('f', 64)))))).Code ==
    "CW-EXT01-OUTCOME", "runner input audit pin/path drift rejected");

// Post-merge audit regressions: preflight may read only regular files and must
// never block on FIFOs, special devices or an unbounded iterator.
var missingError = await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { RelativePath = "missing.sv" }]));
Check(missingError.Code == "CW-EXT01-INPUT", "missing-file-typed-refusal");

var directoryInput = Path.Combine(temp, "directory.sv");
Directory.CreateDirectory(directoryInput);
var directoryError = await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { RelativePath = "directory.sv" }]));
Check(directoryError.Code == "CW-EXT01-INPUT", "directory-is-not-a-regular-input");

var fifoPath = Path.Combine(temp, "stalled.sv");
Check(NativeFixture.Mkfifo(fifoPath, 0x180u) == 0, "create-untrusted-fifo-without-shell");
var fifoError = await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp,
        [identity with { RelativePath = "stalled.sv", SizeBytes = 0, Sha256 = Sha([]) }]));
Check(fifoError.Code == "CW-EXT01-INPUT", "fifo-refused-without-blocking-on-open");

var malformedPath = await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp + "\0", inputs));
Check(malformedPath.Code == "CW-EXT01-PATH", "malformed-working-path-typed-refusal");
var noncanonicalPath = await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp + "/..", inputs));
Check(noncanonicalPath.Code == "CW-EXT01-PATH", "noncanonical-working-path-typed-refusal");

static IEnumerable<ExternalInputIdentity> NeverEndingInputs(ExternalInputIdentity value)
{
    while (true) yield return value;
}
var boundedInputError = await Denies<ExternalToolRefusal>(async () =>
    await planner.PlanAsync(profile, "lint-unit", temp, NeverEndingInputs(identity)));
Check(boundedInputError.Code == "CW-EXT01-INPUT", "infinite-input-enumerator-bounded");

static IEnumerable<string> NeverEndingArgs()
{
    while (true) yield return "--literal";
}
var boundedArgError = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalActionDefinition("lint-unit", "lint", "sv", "diagnostic-json",
        NeverEndingArgs(), budget)));
Check(boundedArgError.Code == "CW-EXT01-PROFILE", "infinite-argv-enumerator-bounded");

var interpreterError = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    MakeProfile(pin with { ExecutablePath = "/usr/bin/python3.11" })));
Check(interpreterError.Code == "CW-EXT01-PROFILE", "versioned-python-interpreter-denied");
var embeddedArgError = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalActionDefinition("lint-unit", "lint", "sv", "diagnostic-json",
        ["--input=@input:source"], budget)));
Check(embeddedArgError.Code == "CW-EXT01-PROFILE", "embedded-placeholder-denied");
var commandModeError = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalActionDefinition("lint-unit", "lint", "sv", "diagnostic-json",
        ["-c", "@input:source"], budget)));
Check(commandModeError.Code == "CW-EXT01-SCRIPT", "script-command-mode-denied");
var excessiveCapabilities = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalToolProfile("fixture-provider", pin, "unqualified-fixture-v1", "linux",
        "https://www.gnu.org/software/coreutils/", "LicenseRef-UNQUALIFIED-TEST",
        "fixture-NOTICE-UNVERIFIED", new string('b', 64),
        "fixture-SBOM-UNVERIFIED", new string('c', 64),
        Enumerable.Repeat(advertised, int.MaxValue), profile.Actions)));
Check(excessiveCapabilities.Code == "CW-EXT01-PROFILE", "infinite-capability-enumerator-bounded");

var excessiveActions = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalToolProfile("fixture-provider", pin, "unqualified-fixture-v1", "linux",
        "https://www.gnu.org/software/coreutils/", "LicenseRef-UNQUALIFIED-TEST",
        "fixture-NOTICE-UNVERIFIED", new string('b', 64),
        "fixture-SBOM-UNVERIFIED", new string('c', 64),
        [advertised], Enumerable.Repeat(profile.Actions[0], int.MaxValue))));
Check(excessiveActions.Code == "CW-EXT01-PROFILE", "infinite-action-enumerator-bounded");

var excessiveViewPins = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalToolCapabilityView(fake, Enumerable.Repeat(pin, int.MaxValue), [profile])));
Check(excessiveViewPins.Code == "CW-EXT01-PROFILE", "infinite-registered-pin-enumerator-bounded");

var invalidPinPath = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    MakeProfile(pin with { ExecutablePath = "/tmp/bad\0path" })));
Check(invalidPinPath.Code == "CW-EXT01-PROFILE", "invalid-binary-path-typed-refusal");

var longNotice = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalToolProfile("fixture-provider", pin, "unqualified-fixture-v1", "linux",
        "https://www.gnu.org/software/coreutils/", "LicenseRef-UNQUALIFIED-TEST",
        new string('x', 2049), new string('b', 64),
        "fixture-SBOM-UNVERIFIED", new string('c', 64), [advertised], profile.Actions)));
Check(longNotice.Code == "CW-EXT01-PROFILE", "oversized-license-reference-refused");

var excessiveCpu = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    MakeProfile(pin, budget with { MaxCpuMilliseconds = long.MaxValue })));
Check(excessiveCpu.Code == "CW-EXT01-BUDGET", "effectively-unbounded-cpu-denied");
var excessiveMemory = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    MakeProfile(pin, budget with { MaxResidentBytes = long.MaxValue })));
Check(excessiveMemory.Code == "CW-EXT01-BUDGET", "effectively-unbounded-rss-denied");
var equalsScript = await Denies<ExternalToolRefusal>(() => Task.Run(() =>
    new ExternalActionDefinition("lint-unit", "lint", "sv", "diagnostic-json",
        ["--command=arbitrary"], budget)));
Check(equalsScript.Code == "CW-EXT01-SCRIPT", "script-mode-equals-flag-denied");

Check(fake.Invocations == 0, "all-postmerge-preflight-regressions-never-launch");

Console.WriteLine("EXT01 PLANNER TESTS PASS (CW-INT-14 PRELAUNCH NEGATIVE TESTS ONLY; NATIVE ISOLATION NOT RUN)");
try { Directory.Delete(temp, recursive: true); } catch (IOException) { }

sealed class NeverExecuteBridge : IHardwareToolBridge
{
    public int Invocations { get; private set; }
    public Task<ToolInvocationResult> InvokeAsync(ToolInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        Invocations++;
        throw new InvalidOperationException("EXT01 must not call an unqualified executable.");
    }
}

internal static class NativeFixture
{
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "mkfifo",
        SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Ansi)]
    public static extern int Mkfifo(string pathname, uint mode);
}
