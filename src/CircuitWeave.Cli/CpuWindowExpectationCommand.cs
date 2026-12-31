using System.Text.Json;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    internal static int PrepareExpectations(string[] args)
    {
        var options = PinnedFileOptions(args, false, "--runtime-state", "--step-trace", "--artifact-pins");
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
            var (initial, trace) = ReadRuntimeFiles(options, token);
            byte[] bytes = ReadPinnedJson(options["--artifact-pins"], options["--artifact-pins-sha256"], 16 * 1024, token);
            var pins = JsonSerializer.Deserialize<CpuWindowArtifactExpectations>(bytes, RuntimePinOptions) ??
                throw new InvalidDataException("Expected a complete ordered list of independent artifact pins.");
            var prepared = CpuWindowRuntimeEvidence.Prepare(initial, options["--runtime-state-sha256"], trace, pins, token);
            string json = JsonSerializer.Serialize(new
            {
                schemaVersion = "cw.cpu-window-expectations/v1",
                status = "CandidateOnly",
                pins.AttemptId, pins.RequestSha256, pins.SnapshotSha256, pins.StepSourceSha256,
                runtimeStateSha256 = options["--runtime-state-sha256"],
                stepTraceSha256 = options["--step-trace-sha256"],
                artifactPinsSha256 = options["--artifact-pins-sha256"],
                prepared.Frames, prepared.ExpectationSha256, prepared.TotalArchitecturalCycles,
                ownerApproval = "Pending", liveCapture = "NotRun", qualification = "NotRun"
            });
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
