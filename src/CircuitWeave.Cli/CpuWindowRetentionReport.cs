using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    private sealed record RetentionReport(string schemaVersion, string status,
        RetentionRuntimeEvidence runtimeEvidence, RetentionCandidate candidate);

    private sealed record RetentionCandidate(string schemaVersion, string status,
        string ManifestSha256, CpuWindowCheckpointPins Pins);

    private sealed record RetentionRuntimeEvidence(Guid attemptId, string requestSha256,
        string snapshotSha256, string cpuInputSha256, string runtimeStateSha256, string stepTraceSha256,
        string expectationSha256, int retirementCount, int totalArchitecturalCycles, bool expectedFramesMatch,
        string liveCapture, string qualification);

    private static void CheckRetentionReport(IReadOnlyDictionary<string, string> options,
        CpuWindowCheckpointSnapshot snapshot, int totalCycles, CancellationToken token)
    {
        static void Require(bool condition)
        {
            if (!condition)
                throw new VerificationRefusal("FG-CPU-WINDOW-RETENTION-REPORT",
                    "Retention report does not match the reopened checkpoint and runtime evidence.");
        }

        try
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = ReadPinnedJson(options["--retention-report"], options["--retention-report-sha256"],
                16 * 1024, token);
            var report = JsonSerializer.Deserialize<RetentionReport>(bytes, RuntimePinOptions);
            Require(report is { schemaVersion: "cw.cpu-window-retention/v2", status: "CandidateOnly",
                runtimeEvidence: not null, candidate: not null });
            var candidate = report!.candidate;
            var evidence = report.runtimeEvidence;
            var pins = snapshot.Handle.Pins;
            Require(candidate is { schemaVersion: "cw.cpu-window-retention/v1", status: "CandidateOnly" } &&
                candidate.ManifestSha256 == snapshot.Handle.ManifestSha256 && candidate.Pins == pins &&
                evidence is { expectedFramesMatch: true, liveCapture: "NotRun", qualification: "NotRun" } &&
                evidence.attemptId == pins.AttemptId && evidence.requestSha256 == pins.RequestSha256 &&
                evidence.snapshotSha256 == pins.SnapshotSha256 && evidence.expectationSha256 == pins.ExpectationSha256 &&
                evidence.runtimeStateSha256 == options["--runtime-state-sha256"] &&
                evidence.stepTraceSha256 == options["--step-trace-sha256"] &&
                ExternalSimulationDigests.IsSha256(evidence.cpuInputSha256) &&
                !snapshot.Observations.IsDefault && !snapshot.SharedObservations.IsDefault &&
                evidence.retirementCount == snapshot.Observations.Length &&
                evidence.retirementCount == snapshot.SharedObservations.Length &&
                evidence.totalArchitecturalCycles == totalCycles);
            if (options.TryGetValue("--cpu-input", out var inputPath))
            {
                string inputPin = options["--cpu-input-sha256"];
                Require(inputPin == evidence.cpuInputSha256);
                var input = CpuWindowRetainCommand.DecodeCpuInput(ReadPinnedJson(inputPath, inputPin,
                    CpuWindowRetainCommand.MaximumCpuInputBytes, token));
                Require(input.AttemptId == pins.AttemptId && input.SnapshotSha256 == pins.SnapshotSha256 &&
                    input.ExpectationSha256 == pins.ExpectationSha256 &&
                    input.InitialImage is { Length: 65_536 } &&
                    snapshot.InitialImage.AsSpan().SequenceEqual(input.InitialImage) &&
                    input.DedicatedHwirSha256 == pins.Dedicated.HwirSha256 &&
                    input.SharedHwirSha256 == pins.Shared.HwirSha256 &&
                    CpuWindowPlan.ExpectationDigest(input.AttemptId, input.Frames) == pins.ExpectationSha256);
            }
            token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) { throw; }
        catch (VerificationRefusal) { throw; }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or
            UnauthorizedAccessException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            throw new VerificationRefusal("FG-CPU-WINDOW-RETENTION-REPORT", "Invalid retention report: " + ex.Message);
        }
    }
}
