using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using CircuitWeave.ToolBridge;

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("P10 FAIL: " + name);
    Console.WriteLine("PASS " + name);
}

static async Task<T> RefusesAsync<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T error) { return error; }
    throw new InvalidOperationException("Expected " + typeof(T).Name);
}

static async Task<string> HashAsync(string file)
{
    await using var stream = File.OpenRead(file);
    return Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();
}

static async Task<PinnedTool> ToolAsync(string id, string executable) =>
    new(id, executable, await HashAsync(executable));

static bool IsChildAlive(int pid)
{
    var path = "/proc/" + pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/stat";
    if (!File.Exists(path)) return false;
    try
    {
        var stat = File.ReadAllText(path);
        var endName = stat.LastIndexOf(") ", StringComparison.Ordinal);
        return endName >= 0 && stat[endName + 2] is not ('Z' or 'X');
    }
    catch (FileNotFoundException) { return false; }
    catch (DirectoryNotFoundException) { return false; }
}

if (!OperatingSystem.IsLinux())
    throw new InvalidOperationException("P10 Linux trust policy requires a Linux CI runner.");

var workspace = Path.Combine(Path.GetTempPath(), "cw-p10-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(workspace);
Console.WriteLine("Runtime " + Environment.Version);
Console.WriteLine("OS " + System.Runtime.InteropServices.RuntimeInformation.OSDescription);

try
{
    var printf = await ToolAsync("printf", "/usr/bin/printf");
    var yes = await ToolAsync("yes", "/usr/bin/yes");
    var dash = await ToolAsync("dash", "/usr/bin/dash");
    var sleep = await ToolAsync("sleep", "/usr/bin/sleep");
    var falseTool = await ToolAsync("false", "/usr/bin/false");
    var observed = new ConcurrentQueue<ToolAuditRecord>();
    var options = new ToolBridgeSecurityOptions
    {
        MaxConcurrentProcesses = 2,
        ProtectedArtifactRoots = [Path.Combine(workspace, "protected")],
        AuditObserver = observed.Enqueue
    };
    var bridge = new PinnedProcessToolBridge([printf, yes, dash, sleep, falseTool], options);

    var injectable = "$(touch " + Path.Combine(workspace, "INJECTED") + "); secret-sentinel";
    var request = new ToolInvocation("printf", ["%s", injectable], workspace,
        TimeSpan.FromSeconds(10), Environment: new Dictionary<string, string>
        {
            ["TZ"] = "UTC",
            ["LANG"] = "C"
        });
    var first = await bridge.InvokeAsync(request);
    var second = await bridge.InvokeAsync(request);
    Check(first.Succeeded && first.StandardOutput == injectable &&
        !File.Exists(Path.Combine(workspace, "INJECTED")), "argument-list-no-shell-injection");
    Check(first.ExecutableSha256 == printf.Sha256 &&
        first.Audit is not null && second.Audit is not null &&
        first.Audit.InputSha256 == second.Audit.InputSha256 &&
        first.Audit.DeterministicDigest == second.Audit.DeterministicDigest &&
        first.Audit.StdoutSha256 == second.Audit.StdoutSha256,
        "replay-tool-input-output-digests");
    Check(observed.Count >= 2 &&
        observed.All(record => !record.ToString().Contains("secret-sentinel", StringComparison.Ordinal)) &&
        first.Audit.DiagnosticCode == ToolBridgeDiagnosticCodes.Success,
        "audit-only-digests-no-secret-text");

    // Same bytes/argv, but different resource contract must not reuse a cached
    // input digest as though the execution limits were identical.
    var smallerCapture = await bridge.InvokeAsync(request with { MaxCapturedCharacters = 1024 });
    var shorterTimeout = await bridge.InvokeAsync(request with { Timeout = TimeSpan.FromSeconds(9) });
    Check(smallerCapture.Succeeded && shorterTimeout.Succeeded &&
        smallerCapture.Audit?.InputSha256 != first.Audit.InputSha256 &&
        shorterTimeout.Audit?.InputSha256 != first.Audit.InputSha256 &&
        shorterTimeout.Audit?.InputSha256 != smallerCapture.Audit?.InputSha256,
        "resource-bounds-included-in-reproducible-input-digest");

    // Ubuntu ships multicall coreutils: /usr/bin/printf and /usr/bin/yes can
    // have identical executable SHA but change behavior based on argv[0].
    var alternatePrintf = new PinnedProcessToolBridge([
        new PinnedTool("multicall", printf.ExecutablePath, printf.Sha256)]);
    var alternateYes = new PinnedProcessToolBridge([
        new PinnedTool("multicall", yes.ExecutablePath, yes.Sha256)]);
    var multicallArguments = new ToolInvocation("multicall", ["--version"],
        workspace, TimeSpan.FromSeconds(5));
    var multicallA = await alternatePrintf.InvokeAsync(multicallArguments);
    var multicallB = await alternateYes.InvokeAsync(multicallArguments);
    Check(multicallA.Succeeded && multicallB.Succeeded &&
        multicallA.Audit?.InputSha256 != multicallB.Audit?.InputSha256,
        "executable-path-is-part-of-tool-invocation-identity");
    if (printf.Sha256 == yes.Sha256)
        Check(multicallA.StandardOutput != multicallB.StandardOutput,
            "same-binary-multicall-behavior-dependent-on-executable-path");

    var legacy = new LegacyExternalToolRunnerAdapter(bridge);
    var adapted = await legacy.RunAsync("printf", ["%s", "legacy"], workspace);
    Check(adapted.ExitCode == 0 && adapted.Stdout == "legacy" &&
        adapted.ToolDigest == printf.Sha256, "legacy-backend-contract-unchanged");

    var nonzero = await bridge.InvokeAsync(new ToolInvocation("false", [], workspace,
        TimeSpan.FromSeconds(10)));
    Check(nonzero.ExitCode != 0 && !nonzero.Succeeded &&
        nonzero.Audit?.DiagnosticCode == ToolBridgeDiagnosticCodes.NonzeroExit,
        "nonzero-exit-not-accepted");

    var cutoff = await bridge.InvokeAsync(new ToolInvocation("yes", [], workspace,
        TimeSpan.FromSeconds(10), 32));
    Check(cutoff.OutputTruncated && !cutoff.Succeeded &&
        cutoff.StandardOutput.Length <= 32 &&
        cutoff.Audit?.DiagnosticCode == ToolBridgeDiagnosticCodes.OutputLimit,
        "stdout-flood-aborted-and-bounded");
    var cutoffErr = await bridge.InvokeAsync(new ToolInvocation("dash",
        ["-c", "while :; do printf '1234567890abcdefghij' >&2; done"], workspace,
        TimeSpan.FromSeconds(10), 32));
    Check(cutoffErr.OutputTruncated && !cutoffErr.Succeeded &&
        cutoffErr.StandardError.Length <= 32, "stderr-flood-aborted-and-bounded");

    var badHashBridge = new PinnedProcessToolBridge(
        [printf with { Sha256 = new string('0', 64) }]);
    await RefusesAsync<ToolPinMismatchException>(async () =>
        await badHashBridge.InvokeAsync(new ToolInvocation("printf", ["%s", "hi"],
            workspace, TimeSpan.FromSeconds(5))));
    Check(true, "pin-hash-mismatch-refused");
    await RefusesAsync<UnregisteredToolException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("unknown", [], workspace,
            TimeSpan.FromSeconds(5))));
    Check(true, "unregistered-tool-refused");
    foreach (var badId in new[] { null, "", "../tool", "a/b", "invalid ID" })
    {
        var badIdError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
            await bridge.InvokeAsync(new ToolInvocation(badId!, [], workspace,
                TimeSpan.FromSeconds(5))));
        Check(badIdError.DiagnosticCode == ToolBridgeDiagnosticCodes.InvalidInvocation,
            "malformed-invocation-tool-id-refused");
    }
    var duplicate = await RefusesAsync<ToolBridgeRefusalException>(() => Task.Run(() =>
        new PinnedProcessToolBridge([printf, printf])));
    Check(duplicate.DiagnosticCode == ToolBridgeDiagnosticCodes.DuplicateId,
        "duplicate-tool-id-refused");

    var missing = new PinnedTool("missing", "/usr/bin/cw-p10-does-not-exist-" + Guid.NewGuid().ToString("N"), printf.Sha256);
    var missingBridge = new PinnedProcessToolBridge([missing]);
    var missingError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await missingBridge.InvokeAsync(new ToolInvocation("missing", [], workspace,
            TimeSpan.FromSeconds(5))));
    Check(missingError.DiagnosticCode == ToolBridgeDiagnosticCodes.MissingExecutable,
        "missing-executable-refused");
    var symlink = Path.Combine(workspace, "printf-link");
    File.CreateSymbolicLink(symlink, "/usr/bin/printf");
    var symlinkBridge = new PinnedProcessToolBridge(
        [new PinnedTool("linked", symlink, printf.Sha256)]);
    var symlinkError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await symlinkBridge.InvokeAsync(new ToolInvocation("linked", [], workspace,
            TimeSpan.FromSeconds(5))));
    Check(symlinkError.DiagnosticCode == ToolBridgeDiagnosticCodes.UntrustedExecutable,
        "symlink-executable-refused");

    var mutable = Path.Combine(workspace, "mutable-tool");
    File.Copy("/usr/bin/printf", mutable);
    var mutableBridge = new PinnedProcessToolBridge(
        [new PinnedTool("mutable", mutable, await HashAsync(mutable))]);
    var mutableError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await mutableBridge.InvokeAsync(new ToolInvocation("mutable", ["%s", "x"],
            workspace, TimeSpan.FromSeconds(5))));
    File.Delete(mutable);
    File.Copy("/usr/bin/false", mutable);
    var replacementError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await mutableBridge.InvokeAsync(new ToolInvocation("mutable", [], workspace,
            TimeSpan.FromSeconds(5))));
    Check(mutableError.DiagnosticCode == ToolBridgeDiagnosticCodes.UntrustedExecutable &&
        replacementError.DiagnosticCode == ToolBridgeDiagnosticCodes.UntrustedExecutable,
        "mutable-dir-and-path-replacement-refused-before-exec");

    // Evaluate trust policy without launching a privileged setuid binary.
    // Some distro/container runners omit all setuid binaries; report explicit SKIP.
    var privilegedCandidate = new[] { "/usr/bin/passwd", "/usr/bin/su", "/usr/bin/chsh" }
        .FirstOrDefault(path => File.Exists(path) &&
            (((int)File.GetUnixFileMode(path) & 0xC00) != 0));
    if (privilegedCandidate is null)
        Console.WriteLine("SKIP setuid-setgid-pin-refused (no setid executable on runner)");
    else
    {
        var policyType = typeof(PinnedProcessToolBridge).Assembly.GetType(
            "CircuitWeave.ToolBridge.LinuxTrustedExecutablePolicy", throwOnError: true)!;
        var method = policyType.GetMethod("RequireTrustedExecutable",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)!;
        var refused = false;
        try { method.Invoke(null, [privilegedCandidate]); }
        catch (System.Reflection.TargetInvocationException error)
            when (error.InnerException is ToolBridgeRefusalException
                { DiagnosticCode: ToolBridgeDiagnosticCodes.UntrustedExecutable })
        {
            refused = true;
        }
        Check(refused, "setuid-setgid-pin-refused-before-execution");
    }

    var envError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("printf", ["%s", "hi"], workspace,
            TimeSpan.FromSeconds(5), Environment: new Dictionary<string, string>
            {
                ["LD_PRELOAD"] = "/tmp/untrusted.so"
            })));
    Check(envError.DiagnosticCode == ToolBridgeDiagnosticCodes.EnvironmentDenied,
        "loader-environment-injection-refused");

    // A policy supplied by an upstream caller must not silently add loader/
    // locale/configure-time injection channels to the process environment.
    foreach (var name in new[] { "GLIBC_TUNABLES", "GCONV_PATH", "NLSPATH" })
    {
        var policyError = await RefusesAsync<ToolBridgeRefusalException>(() => Task.Run(() =>
            new PinnedProcessToolBridge([printf], new ToolBridgeSecurityOptions
            {
                AllowedEnvironmentKeys = [name]
            })));
        Check(policyError.DiagnosticCode == ToolBridgeDiagnosticCodes.EnvironmentDenied,
            "unsafe-custom-environment-key-denied-" + name);
    }
    foreach (var (badKey, badValue) in new[]
    {
        ("TZ", ":/tmp/hostile"),
        ("LANG", "../untrusted-locale"),
        ("SOURCE_DATE_EPOCH", "-1"),
        ("LC_ALL", "C.UTF-8/../../tmp")
    })
    {
        var badValueError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
            await bridge.InvokeAsync(new ToolInvocation("printf", ["%s", "env"],
                workspace, TimeSpan.FromSeconds(5), Environment:
                    new Dictionary<string, string> { [badKey] = badValue })));
        Check(badValueError.DiagnosticCode == ToolBridgeDiagnosticCodes.EnvironmentDenied,
            "unsafe-environment-value-denied-" + badKey);
    }

    var argError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("printf", ["invalid\0arg"], workspace,
            TimeSpan.FromSeconds(5))));
    Check(argError.DiagnosticCode == ToolBridgeDiagnosticCodes.InvalidInvocation,
        "nul-argument-refused");
    var protectedRoot = Path.Combine(workspace, "protected");
    Directory.CreateDirectory(protectedRoot);
    var protectedError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("printf", ["%s", "x"], protectedRoot,
            TimeSpan.FromSeconds(5))));
    var protectedArgError = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("printf",
            ["--output=" + Path.Combine(protectedRoot, "output.sv")],
            workspace, TimeSpan.FromSeconds(5))));
    Check(protectedError.DiagnosticCode == ToolBridgeDiagnosticCodes.ProtectedArtifact &&
        protectedArgError.DiagnosticCode == ToolBridgeDiagnosticCodes.ProtectedArtifact,
        "protected-artifact-root-and-absolute-output-arg-refused");

    var cwdLink = Path.Combine(workspace, "cwd-link");
    Directory.CreateSymbolicLink(cwdLink, workspace);
    var cwdRefusal = await RefusesAsync<ToolBridgeRefusalException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("printf", ["%s", "ok"], cwdLink,
            TimeSpan.FromSeconds(5))));
    Check(cwdRefusal.DiagnosticCode == ToolBridgeDiagnosticCodes.UntrustedExecutable,
        "working-directory-symlink-refused");

    var timeoutError = await RefusesAsync<TimeoutException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation("sleep", ["10"], workspace,
            TimeSpan.FromMilliseconds(200))));
    Check(timeoutError.Message.Contains(ToolBridgeDiagnosticCodes.TimedOut, StringComparison.Ordinal) &&
        observed.Any(a => a.DiagnosticCode == ToolBridgeDiagnosticCodes.TimedOut),
        "hanging-child-timeout-killed-and-audited");

    // This deliberately registers a trusted shell binary for a descendant-kill test.
    // PinnedProcessToolBridge itself never invokes an implicit shell.
    var childPidFile = Path.Combine(workspace, "child.pid");
    using (var cancellation = new CancellationTokenSource())
    {
        var running = bridge.InvokeAsync(new ToolInvocation("dash",
            ["-c", "/usr/bin/sleep 20 & echo $! > " + childPidFile + "; wait"],
            workspace, TimeSpan.FromSeconds(10)), cancellation.Token);
        var until = Stopwatch.StartNew();
        while (!File.Exists(childPidFile) && until.Elapsed < TimeSpan.FromSeconds(3))
            await Task.Delay(20);
        Check(File.Exists(childPidFile), "descendant-spawned-before-cancellation");
        int pid = int.Parse(File.ReadAllText(childPidFile).Trim(),
            System.Globalization.CultureInfo.InvariantCulture);
        cancellation.Cancel();
        await RefusesAsync<OperationCanceledException>(async () => await running);
        until.Restart();
        while (IsChildAlive(pid) && until.Elapsed < TimeSpan.FromSeconds(3))
            await Task.Delay(30);
        Check(!IsChildAlive(pid) &&
            observed.Any(a => a.DiagnosticCode == ToolBridgeDiagnosticCodes.Canceled),
            "external-cancellation-terminates-descendant");
    }

    var serialBridge = new PinnedProcessToolBridge([sleep],
        new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1 });
    var watch = Stopwatch.StartNew();
    await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
        serialBridge.InvokeAsync(new ToolInvocation("sleep", ["0.25"], workspace,
            TimeSpan.FromSeconds(10)))));
    watch.Stop();
    Check(watch.ElapsedMilliseconds >= 600,
        "per-instance-parallel-semaphore-enforces-limit");

    var runningLong = serialBridge.InvokeAsync(new ToolInvocation("sleep", ["1"],
        workspace, TimeSpan.FromSeconds(5)));
    await Task.Delay(120); // First process owns the only slot at this point.
    var slotTimeout = await RefusesAsync<TimeoutException>(async () =>
        await serialBridge.InvokeAsync(new ToolInvocation("sleep", ["0.1"],
            workspace, TimeSpan.FromMilliseconds(80))));
    await runningLong;
    Check(slotTimeout.Message.Contains(ToolBridgeDiagnosticCodes.TimedOut,
        StringComparison.Ordinal), "queued-process-deadline-refused");

    Console.WriteLine("P10 SECURITY SMOKE PASS: trusted host process controls only; NOT a sandbox or RTL proof.");
}
finally
{
    try { Directory.Delete(workspace, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
