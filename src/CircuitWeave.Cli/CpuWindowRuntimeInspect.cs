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

    private static (CpuWindowRuntimeStateInput Initial, CpuWindowRuntimeTraceInput Trace)
        ReadRuntimeFiles(IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        const int fileLimit = 256 * 1024;
        var stateBytes = ReadPinnedJson(options["--runtime-state"], options["--runtime-state-sha256"], fileLimit, token);
        var traceBytes = ReadPinnedJson(options["--step-trace"], options["--step-trace-sha256"], fileLimit, token);
        var initial = JsonSerializer.Deserialize<CpuWindowRuntimeStateInput>(stateBytes, RuntimePinOptions) ??
            throw new InvalidDataException("Expected CPU runtime state input.");
        var trace = JsonSerializer.Deserialize<CpuWindowRuntimeTraceInput>(traceBytes, RuntimePinOptions) ??
            throw new InvalidDataException("Expected independent CPU step trace.");
        token.ThrowIfCancellationRequested();
        return (initial, trace);
    }

    internal static object CheckCaptureEvidence(CpuWindowCapturedInput input, IReadOnlyDictionary<string, string> options,
        CancellationToken token)
    {
        if (input.InitialImage is not { Length: 65_536 } || input.Step is null ||
            CpuWindowPlan.ExpectationDigest(input.AttemptId, input.Frames) != input.ExpectationSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-CAPTURE", "Expected a pinned CPU image, Step and ordered frames.");
        var (initial, trace) = ReadRuntimeFiles(options, token);
        // SourceSha256 covers raw Step file bytes. The semantic binding digest
        // belongs to the compiler snapshot and is checked by BindCpuWindowCapture.
        if (trace.StepSourceSha256 != input.Frames[0].SourceSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-SOURCE", "Step source differs from the external trace.");
        int cycles = CpuWindowRuntimeEvidence.Compare(input.AttemptId, options["--request-sha256"], input.SnapshotSha256,
            System.Collections.Immutable.ImmutableArray.CreateRange(input.InitialImage), input.Frames,
            initial, options["--runtime-state-sha256"], trace, token);
        return new
        {
            attemptId = input.AttemptId, requestSha256 = options["--request-sha256"],
            snapshotSha256 = input.SnapshotSha256, cpuInputSha256 = options["--cpu-input-sha256"],
            runtimeStateSha256 = options["--runtime-state-sha256"], stepTraceSha256 = options["--step-trace-sha256"],
            expectationSha256 = input.ExpectationSha256, retirementCount = input.Frames.Length,
            totalArchitecturalCycles = cycles, expectedFramesMatch = true,
            liveCapture = "NotRun", qualification = "NotRun"
        };
    }

    internal static async Task<int> RunRuntimeAsync(string[] args)
    {
        var optionNames = args.Where((_, i) => i >= 2 && i % 2 == 0).ToArray();
        bool includeRtl = optionNames.Any(name => name is "--rtl-capture" or "--rtl-capture-sha256");
        bool requireRetentionReport = optionNames.Any(name => name is "--retention-report" or "--retention-report-sha256");
        List<string> files = ["--runtime-state", "--step-trace"];
        if (includeRtl) files.Add("--rtl-capture");
        if (requireRetentionReport) files.Add("--retention-report");
        var options = CaptureOptions(args, files.ToArray());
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
            var (initial, trace) = ReadRuntimeFiles(options, token);
            token.ThrowIfCancellationRequested();
            int Compare(System.Collections.Immutable.ImmutableArray<CpuWindowFrame> frames) =>
                CpuWindowRuntimeEvidence.Compare(pins.AttemptId, pins.RequestSha256, pins.SnapshotSha256,
                    snapshot.InitialImage, frames, initial, options["--runtime-state-sha256"], trace, token);
            int totalCycles = Compare(snapshot.Observations);
            if (Compare(snapshot.SharedObservations) != totalCycles)
                throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-HWIR",
                    "The dedicated and shared HWIR must match the same source retirements and cycle total.");
            if (requireRetentionReport)
                CheckRetentionReport(options, snapshot, totalCycles, token);
            object? rtlObservations = null;
            if (includeRtl)
            {
                string capturePin = options["--rtl-capture-sha256"];
                var bytes = ReadPinnedJson(options["--rtl-capture"], capturePin, CpuWindowRtlCaptureCodec.MaximumBytes, token);
                var capture = CpuWindowRtlCaptureCodec.Decode(bytes, token);
                var pair = await CSharpHlsCompileService.InspectRetainedCpuWindowRtlAsync(
                    store, address, pins, capture, token).ConfigureAwait(false);
                if (!pair.BothMatched || pair.Checkpoint != snapshot.Handle ||
                    Compare(pair.Dedicated.Retirements) != totalCycles || Compare(pair.Shared.Retirements) != totalCycles)
                    throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-RTL",
                        "A matching normal retirement trace from both RTL variants is required.");
                rtlObservations = new
                {
                    captureSha256 = capturePin,
                    dedicatedInvocationSha256 = pair.Dedicated.ToolObservation!.ToolInvocationSha256,
                    sharedInvocationSha256 = pair.Shared.ToolObservation!.ToolInvocationSha256,
                    dedicatedRtlSha256 = pins.Dedicated.RtlSha256,
                    sharedRtlSha256 = pins.Shared.RtlSha256,
                    bothRetirementStreamsMatch = true
                };
            }
            var report = new
            {
                schemaVersion = "cw.cpu-window-runtime-inspection/v1",
                scope = "CandidateOnly", manifestSha256 = address, attemptId = pins.AttemptId,
                runtimeStateSha256 = options["--runtime-state-sha256"], stepTraceSha256 = options["--step-trace-sha256"],
                totalArchitecturalCycles = totalCycles, retirementCount = snapshot.Observations.Length,
                sourceTraceMatch = true, liveCapture = "NotRun", qualification = "NotRun"
            };
            string json;
            if (requireRetentionReport)
                json = JsonSerializer.Serialize(new
                {
                    schemaVersion = "cw.cpu-window-runtime-inspection/v3",
                    scope = "CandidateOnly", runtime = report, rtlObservations,
                    retentionReportSha256 = options["--retention-report-sha256"],
                    retentionEvidenceMatch = true, qualification = "NotRun", physicalPpa = "NotRun"
                });
            else if (includeRtl)
                json = JsonSerializer.Serialize(new
                {
                    schemaVersion = "cw.cpu-window-runtime-inspection/v2",
                    scope = "CandidateOnly", runtime = report, rtlObservations,
                    qualification = "NotRun", physicalPpa = "NotRun"
                });
            else
                json = JsonSerializer.Serialize(report);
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
