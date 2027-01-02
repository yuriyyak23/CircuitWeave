using System.Globalization;
using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private delegate Task<CSharpHlsCompileResponse> DualRootContinuation(HardwareCompiler compiler,
        CompilationResult<HardwareVariantResult> result);

    private sealed record RootInput(string Request, string RequestSha256, string Schedule,
        string ScheduleSha256, string Workspace, int OutputStages);
    private sealed record Composition(string Schema, Guid Invocation, string TopModule,
        string ProducerImageSha256, string ProducerSourceSnapshotSha256, RootInput First, RootInput Second);

    internal static async Task<int> RunDualRootAsync(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }
        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            bool inspect = args[1] == "dual-root-inspect";
            string[] files = ["--composition"];
            if (inspect)
            {
                files = [.. files, "--dual-elastic-export", "--dual-elastic-expectations",
                    "--dual-elastic-trace", "--dual-elastic-vectors"];
                if (args.Contains("--dual-elastic-host", StringComparer.Ordinal))
                    files = [.. files, "--dual-elastic-host", "--dual-elastic-capture"];
            }
            string[] switches = inspect ? args.Where((_, i) => i >= 2 && i % 2 == 0)
                .Where(key => key is "--dual-elastic-require-coverage" or "--include-replay-summary")
                .Distinct(StringComparer.Ordinal).ToArray() : [];
            var options = CpuWindowInspectCommand.PinnedFileOptions(args, false, files,
                switches);
            if (options.TryGetValue("--dual-elastic-require-coverage", out var coverage) && !IsDualCoverageMode(coverage))
                throw new InvalidDataException($"FG-08/09-COVERAGE: Expected {DualCoverageModes}.");
            if (options.TryGetValue("--include-replay-summary", out var summary) &&
                (summary != "true" || !options.ContainsKey("--dual-elastic-host")))
                throw new InvalidDataException("FG-08/09-EXT03: Replay summary requires true and pinned Host and capture inputs.");
            var spec = DecodeDualExt03<Composition>(CpuWindowInspectCommand.ReadPinnedJson(
                options["--composition"], options["--composition-sha256"], 65536, token), token);
            options.Remove("--composition");
            string compositionPin = options["--composition-sha256"];
            options.Remove("--composition-sha256");
            static bool Valid(RootInput root) =>
                Path.IsPathFullyQualified(root.Request) && Path.IsPathFullyQualified(root.Schedule) &&
                Path.IsPathFullyQualified(root.Workspace) && root.OutputStages is >= 0 and <= 16 &&
                ExternalSimulationDigests.IsSha256(root.RequestSha256) &&
                ExternalSimulationDigests.IsSha256(root.ScheduleSha256);
            if (spec.TopModule.Length is < 1 or > 120 || spec.TopModule == "cw_ext03_tb" ||
                !(char.IsAsciiLetter(spec.TopModule[0]) || spec.TopModule[0] == '_') ||
                spec.TopModule.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                throw new InvalidDataException("Expected a non-reserved EXT03 top module identifier.");
            if (spec.Schema != "cw.dual-root-request/v1" || spec.Invocation == Guid.Empty ||
                !Valid(spec.First) || !Valid(spec.Second) ||
                !ExternalSimulationDigests.IsSha256(spec.ProducerImageSha256) ||
                !ExternalSimulationDigests.IsSha256(spec.ProducerSourceSnapshotSha256))
                throw new InvalidDataException("Invalid dual-root composition or pins.");

            // Freeze both pinned schedules before starting either compiler session.
            var modules = new HashSet<string>(StringComparer.Ordinal)
                { "cw_ext03_tb", spec.TopModule, spec.TopModule + "_worker0", spec.TopModule + "_worker1" };
            CSharpHlsCompileInput Input(RootInput root, int ordinal)
            {
                token.ThrowIfCancellationRequested();
                var schedule = ReadSchedule(new(StringComparer.Ordinal)
                {
                    ["--schedule"] = root.Schedule, ["--schedule-sha256"] = root.ScheduleSha256
                }, root.RequestSha256, out var artifact);
                if (schedule is null || artifact is null || !modules.Add(schedule.ModuleName))
                    throw new InvalidDataException($"Root {ordinal} requires a distinct non-reserved core module name.");
                return new(root.Request, root.RequestSha256,
                    root.Workspace, new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["--producer-image-sha256"] = spec.ProducerImageSha256,
                        ["--producer-source-snapshot-sha256"] = spec.ProducerSourceSnapshotSha256,
                        ["--result-format"] = "elastic-v1", ["--architecture"] = "fixed",
                        ["--stop-after"] = "rtl", ["--clocked-rtl"] = "CandidateOnly",
                        ["--schedule-sha256"] = root.ScheduleSha256,
                        ["--elastic-module"] = spec.TopModule + "_worker" + ordinal.ToString(CultureInfo.InvariantCulture),
                        ["--elastic-stages"] = root.OutputStages.ToString(CultureInfo.InvariantCulture)
                    }) { OwnedSchedule = artifact.Bytes };
            }

            var firstInput = Input(spec.First, 0);
            var secondInput = Input(spec.Second, 1);
            // Both compiler sessions remain alive until their issued RTL has been revalidated.
            bool composed = false;
            var result = await CompileCoreAsync(firstInput, null, null, token,
                (left, first) => CompileCoreAsync(secondInput, null, null, token, async (right, second) =>
                {
                    var pair = await DualElasticRootPair.CreateAsync(left, first, spec.First.OutputStages,
                        right, second, spec.Second.OutputStages, spec.TopModule, token).ConfigureAwait(false);
                    var report = inspect ? InspectDualRootExt03(pair, spec.Invocation, options, compositionPin, token) :
                        new CSharpHlsCompileResponse(CompilerOutcome.CandidateOnly,
                            Encoding.UTF8.GetString(ExportDualRootIdentity(pair, spec.Invocation, compositionPin, token)));
                    composed = true;
                    return report;
                })).ConfigureAwait(false);
            if (result.Outcome == CompilerOutcome.Cancelled) return 130;
            if (!composed || result.Outcome != CompilerOutcome.CandidateOnly || result.Payload is null)
                throw new InvalidDataException(result.Outcome == CompilerOutcome.CandidateOnly
                    ? "The request did not reach both fixed RTL stops." : result.Payload ?? "Compilation refused.");
            token.ThrowIfCancellationRequested();
            await Console.OpenStandardOutput().WriteAsync(Encoding.UTF8.GetBytes(result.Payload), token);
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 130; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            Console.Error.WriteLine("FG-DUAL-ELASTIC: " + ex.Message);
            return 2;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
