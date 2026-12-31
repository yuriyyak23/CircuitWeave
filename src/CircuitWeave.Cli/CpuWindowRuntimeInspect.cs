using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    private static readonly JsonSerializerOptions RuntimePinOptions = new(PinOptions)
    {
        MaxDepth = 16,
        RespectNullableAnnotations = true
    };

    internal static int RunRuntime(string[] args)
    {
        var options = CaptureOptions(args, "--runtime-state", "--step-trace");
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            var pins = ReadPins(options["--pins"], options["--pins-sha256"], token);
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var store = new CompilerStageStore(root);
            string address = options["--manifest-sha256"];
            var snapshot = CSharpHlsCompileService.OpenScheduledCpuWindowCheckpoint(store, address, pins, out _, token);
            byte[] stateBytes = ReadPinnedJson(options["--runtime-state"], options["--runtime-state-sha256"], 256 * 1024, token);
            byte[] traceBytes = ReadPinnedJson(options["--step-trace"], options["--step-trace-sha256"], 256 * 1024, token);
            var initial = JsonSerializer.Deserialize<CpuWindowRuntimeStateInput>(stateBytes, RuntimePinOptions) ??
                throw new InvalidDataException("Expected CPU runtime state input.");
            var trace = JsonSerializer.Deserialize<CpuWindowRuntimeTraceInput>(traceBytes, RuntimePinOptions) ??
                throw new InvalidDataException("Expected independent CPU step trace.");
            token.ThrowIfCancellationRequested();
            int totalCycles = CpuWindowRuntimeEvidence.Compare(snapshot.Handle.Pins.AttemptId,
                snapshot.Handle.Pins.RequestSha256, snapshot.Handle.Pins.SnapshotSha256,
                snapshot.InitialImage, snapshot.Observations, initial, options["--runtime-state-sha256"], trace, token);
            string json = JsonSerializer.Serialize(new
            {
                schemaVersion = "cw.cpu-window-runtime-inspection/v1",
                scope = "CandidateOnly", manifestSha256 = address, attemptId = pins.AttemptId,
                runtimeStateSha256 = options["--runtime-state-sha256"], stepTraceSha256 = options["--step-trace-sha256"],
                totalArchitecturalCycles = totalCycles, retirementCount = snapshot.Observations.Length,
                sourceTraceMatch = true, liveCapture = "NotRun", qualification = "NotRun"
            });
            CpuWindowCheckpointStore.Recheck(store, address, token);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(json);
            return 0;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }
    }
}
