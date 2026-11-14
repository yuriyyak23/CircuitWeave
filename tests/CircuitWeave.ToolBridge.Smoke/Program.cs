using System.Security.Cryptography;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("Tool bridge smoke: " + message);
}
static async Task ExpectAsync<TException>(Func<Task> execute) where TException : Exception
{
    try { await execute(); }
    catch (Exception error) when (error is TException) { return; }
    throw new InvalidOperationException("Expected exception: " + typeof(TException).Name);
}

using BoundedManagedWorkScheduler scheduler = new BoundedManagedWorkScheduler(maxConcurrency: 2);
Check(await scheduler.RunCpuBoundAsync(ct => { ct.ThrowIfCancellationRequested(); return 42; }) == 42,
    "CPU-bound managed stage");
using (CancellationTokenSource canceled = new CancellationTokenSource())
{
    canceled.Cancel();
    await ExpectAsync<OperationCanceledException>(async () =>
        await scheduler.RunCpuBoundAsync(_ => 1, canceled.Token));
}

if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
{
    string executable = File.Exists("/usr/bin/printf") ? "/usr/bin/printf" : "/bin/echo";
    await using FileStream stream = File.OpenRead(executable);
    string digest = Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();

    PinnedProcessToolBridge bridge = new PinnedProcessToolBridge([new PinnedTool("smoke-print", executable, digest)]);
    string workingDirectory = Path.GetFullPath(".");
    string input = "hello; $(not-a-shell)";
    string[] toolArgs = executable.EndsWith("printf", StringComparison.Ordinal)
        ? new[] { "%s", input }
        : new[] { input };
    ToolInvocationResult result = await bridge.InvokeAsync(new ToolInvocation(
        "smoke-print", toolArgs, workingDirectory, TimeSpan.FromSeconds(10)));
    Check(result.Succeeded && result.StandardOutput.Contains(input, StringComparison.Ordinal),
        "no-shell argument integrity, output capture, SHA-256 pin");

    ToolInvocationResult shortOutput = await bridge.InvokeAsync(new ToolInvocation(
        "smoke-print", toolArgs, workingDirectory, TimeSpan.FromSeconds(10), MaxCapturedCharacters: 2));
    Check(shortOutput.OutputTruncated && !shortOutput.Succeeded, "bounded output must not succeed");

    LegacyExternalToolRunnerAdapter adapter = new LegacyExternalToolRunnerAdapter(bridge);
    ToolExecutionResult adapted = await adapter.RunAsync("smoke-print", toolArgs, workingDirectory);
    Check(adapted.ExitCode == 0 && adapted.ToolDigest == digest, "legacy v0.2 adapter");

    PinnedProcessToolBridge mismatched = new PinnedProcessToolBridge(
        [new PinnedTool("smoke-print", executable, new string('0', 64))]);
    await ExpectAsync<ToolPinMismatchException>(async () =>
        await mismatched.InvokeAsync(new ToolInvocation(
            "smoke-print", toolArgs, workingDirectory, TimeSpan.FromSeconds(10))));
    await ExpectAsync<UnregisteredToolException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation(
            "not-registered", toolArgs, workingDirectory, TimeSpan.FromSeconds(10))));

    using CancellationTokenSource canceledTool = new CancellationTokenSource();
    canceledTool.Cancel();
    await ExpectAsync<OperationCanceledException>(async () =>
        await bridge.InvokeAsync(new ToolInvocation(
            "smoke-print", toolArgs, workingDirectory, TimeSpan.FromSeconds(10)), canceledTool.Token));
}
else
{
    Console.WriteLine("Skipping POSIX tool smoke (not hosted on POSIX).");
}

HardwareBindingEntry proposed = new HardwareBindingEntry { BindingId = "test.proposed", Status = HwBindingStatus.Proposed };
HardwareCompilationRequest req = new HardwareCompilationRequest(
    proposed,
    null,
    new HardwareSourceRequest([], [], [], [],
        new HwToolchainIdentity("11", "15", "hwp-scalar-v1", "circt")),
    new HwSourceClosure("test", [], []),
    new HwTargetDescription("portable", "generic", "circt"),
    new HardwareBackendOptions("circt-cli", "", "generic", new Dictionary<string, string>()),
    Path.GetFullPath("."));

HardwareCompilationCoordinator coordinator = new HardwareCompilationCoordinator(
    new HardwareBindingResolver(),
    new RoslynHardwareFrontend(),
    new FailClosedHardwareIrValidator(),
    new CirctCliBackend(),
    new HardwareVerificationLadder(),
    new HardwareBindingEvidenceGate(),
    scheduler);
HardwareCompilationResult outcome = await coordinator.CompileAsync(req);
Check(!outcome.Accepted &&
    outcome.Stages[0].Stage == CompilationStage.BindingAuthorization &&
    outcome.Stages[0].Status == CompilationStageStatus.Refused &&
    outcome.Stages.Skip(1).All(stage => stage.Status == CompilationStageStatus.NotRun) &&
    outcome.ValidatedDesign is null && outcome.CandidateRtl is null,
    "unverified binding cannot start an accepted hardware compile");

Console.WriteLine("Tool bridge + orchestration smoke PASS (not RTL qualification).");
