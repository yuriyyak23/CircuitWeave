using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.Contracts;

static void Check(bool passed, string message)
{
    if (!passed) throw new InvalidOperationException("CW-INT-05 integration: " + message);
}

// Not a fake IHardwareCompilationCoordinator or an all-PASS service:
// the actual production composition must always create the P08 concrete coordinator.
byte[] runtimeCorelib = File.ReadAllBytes(typeof(object).Assembly.Location);
using var host = ProductionCompilerComposition.Create(
    new PinnedGoldenRoslynInputs("test-only-unqualified-source"u8.ToArray(), runtimeCorelib));
Check(host.Coordinator.GetType() == typeof(HardwareCompilationCoordinator),
    "production root must resolve the existing concrete coordinator");
Check(host.SessionFactory.GetType() == typeof(HardwareBuildSessionFactory),
    "production root must use the owned session factory");

var malformed = new HardwareCompilationRequest(
    null!, null, null!, null!, null!, null!, "", null, null);
var candidate = await host.Coordinator.ResearchCandidateAsync(malformed);
Check(candidate.Status == HardwareCandidateStatus.Refused && candidate.CandidateRtl is null &&
    candidate.Diagnostics.Any(d => d.Code == OrchestrationDiagnosticCodes.BindingDenied) &&
    candidate.Stages[(int)CompilationStage.BindingAuthorization].Status == CompilationStageStatus.Refused &&
    candidate.Stages.Skip(1).All(s => s.Status == CompilationStageStatus.NotRun),
    "missing independent source must not become a candidate");
var accepted = await host.Coordinator.CompileAsync(malformed);
Check(!accepted.Accepted && accepted.CandidateRtl is null &&
    accepted.Verification is null &&
    accepted.Diagnostics.Any(d => d.Code == OrchestrationDiagnosticCodes.BindingDenied),
    "malformed input cannot become accepted, independently of the requested profile");

using var canceled = new CancellationTokenSource();
canceled.Cancel();
bool cancelled = false;
try { await host.Coordinator.ResearchCandidateAsync(malformed, canceled.Token); }
catch (OperationCanceledException) { cancelled = true; }
Check(cancelled, "cancellation must not produce a synthetic passed result");

Check(await CircuitWeave.Cli.Program.Main(["pipeline", "candidate"]) == 2,
    "CLI pipeline opt-in malformed command must be refused");
Check(await CircuitWeave.Cli.Program.Main(["pipeline", "accepted"]) == 2,
    "CLI accepted opt-in malformed command must be refused");
Check(await CircuitWeave.Cli.Program.Main(["bridge", "audit-csc-response"]) == 2,
    "Csc response preflight requires all external tool and input pins");
Console.WriteLine("CW-INT-05 real DI + cancellation/refusal: Passed; native/verifier: NotRun");

string ownedParent = Path.Combine(Path.GetTempPath(), "cw-int05-inspect-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(ownedParent);
try
{
    const string pin1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    const string pin2 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    const string pin3 = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
    var toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0",
        "hwp-scalar-v1", "circt");
    var session = new HardwareBuildSessionFactory().Create(ownedParent, toolchain,
        pin1, pin2, pin3);
    var stages = Enum.GetValues<CompilationStage>()
        .Select(stage => new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
            "No production compile or independent evidence executed.")).ToArray();
    var receipt = HardwareBuildReceiptCodec.Publish(session, "candidate", stages, false);
    string currentToolchainFile = Path.Combine(ownedParent, "current-toolchain.json");
    File.WriteAllBytes(currentToolchainFile,
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(toolchain));
    byte[] before = File.ReadAllBytes(receipt.Path);

    var inspectArgs = new[]
    {
        "pipeline", "inspect",
        "--session", session.WorkspaceRoot,
        "--session-sha256", session.OwnedReceiptSha256!,
        "--stage-sha256", receipt.ReceiptSha256,
        "--source-sha256", pin1,
        "--lock-sha256", pin2,
        "--target-sha256", pin3,
        "--toolchain-file", currentToolchainFile
    };
    TextWriter original = Console.Out;
    using var captured = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int exit;
    try
    {
        Console.SetOut(captured);
        exit = await CircuitWeave.Cli.Program.Main(inspectArgs);
    }
    finally
    {
        Console.SetOut(original);
    }
    Check(exit == 2 &&
        captured.ToString().Contains("\"status\":\"RequiresExecution\"", StringComparison.Ordinal) &&
        captured.ToString().Contains("\"reusableForExecution\":false", StringComparison.Ordinal) &&
        File.ReadAllBytes(receipt.Path).AsSpan().SequenceEqual(before),
        "read-only CLI inspection must not imply a cache hit or mutate stage receipts");

    inspectArgs[9] = pin2; // Mutate --source-sha256 only.
    captured.GetStringBuilder().Clear();
    try
    {
        Console.SetOut(captured);
        exit = await CircuitWeave.Cli.Program.Main(inspectArgs);
    }
    finally
    {
        Console.SetOut(original);
    }
    Check(exit == 2 &&
        captured.ToString().Contains("\"status\":\"InputsInvalidated\"", StringComparison.Ordinal) &&
        captured.ToString().Contains("sourceInputs", StringComparison.Ordinal),
        "CLI inspection must report changed source pin, never a validated replay");
    Console.WriteLine("CW-INT-05 pinned CLI inspection: observation/invalidated; no native tools run");
}
finally
{
    Directory.Delete(ownedParent, recursive: true); // Test-owned temp sandbox only.
}
