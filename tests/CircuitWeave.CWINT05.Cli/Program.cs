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
Console.WriteLine("CW-INT-05 real DI + cancellation/refusal: Passed; native/verifier: NotRun");
