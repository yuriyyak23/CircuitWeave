// SPDX-License-Identifier: GPL-3.0-only
// Offline EQY-shaped report regressions. No test here runs an EDA binary.
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Eqy;

internal static class Program
{
    private static int _checks;
    private static readonly EqyApprovedPins Pins = new(
        "SYNTHETIC EQY test version", new string('a', 64),
        "SYNTHETIC Yosys test version", new string('b', 64));
    private static readonly EqyPort[] Ports =
        [new("a", 1, false), new("b", 1, false), new("y", 1, true)];

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".sv"));

    private static EqyRtlSnapshot Snapshot(string reference = "reference",
        string candidate = "equivalent", IEnumerable<EqyPort>? gatePorts = null,
        string? clock = null, string? reset = null) =>
        new(Fixture(reference), Fixture(candidate), "top", Ports, gatePorts ?? Ports,
            clock, clock, reset, reset);

    private static ExternalRtlEquivalenceRequest Request(EqyRtlSnapshot s) =>
        new(EqyIdentity.Sha256(s.ReferenceRtl), EqyIdentity.Sha256(s.CandidateRtl),
            EqyIdentity.Sha256(EqyRtlEquivalenceProvider.GenerateConfiguration(s.Top)),
            EqyRtlEquivalenceProvider.NoAssumptionsSha256);

    private static Dictionary<string, string> Report(string status,
        bool outputMatched = true, bool witness = false)
    {
        const string ports = "top .\ntop a w=0:0 P=I\ntop b w=0:0 P=I\ntop y w=0:0 P=O\n";
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["gold.ids"] = ports,
            ["gate_recoded.ids"] = ports,
            ["matched.ids"] = outputMatched ? "top a a\ntop b b\ntop y y\n" :
                "top a a\ntop b b\n",
            // Real upstream syntax: module, partition name, attributes, colon, output bits.
            ["partition.list"] = "top top.y : y[0]\n",
            ["summary_targets.list"] = "strategies/top.y/simple/status\n",
            ["strategies/top.y/simple/status"] = status + "\n",
            ["logfile.txt"] = "SYNTHETIC REPORT; NOT EQY EXECUTION\n"
        };
        if (status == "PASS") files["PASS"] = "";
        if (status == "FAIL") files["FAIL"] = "";
        if (witness)
            files["strategies/top.y/simple/trace.vcd"] =
                "$timescale 1ns $end\n$scope module top $end\n" +
                "$var wire 1 ! a $end\n$upscope $end\n$enddefinitions $end\n#0\n0!\n";
        return files;
    }

    private sealed class CaptureRunner(Func<EqyExecutionJob, EqyExecutionCapture> create)
        : IIsolatedEqyRunner
    {
        public int Calls { get; private set; }
        public Task<EqyExecutionCapture> ExecuteAsync(EqyExecutionJob job, CancellationToken token)
        {
            Calls++;
            token.ThrowIfCancellationRequested();
            return Task.FromResult(create(job));
        }
    }

    private static CaptureRunner Capture(string status = "PASS", bool outputMatched = true,
        bool witness = false, int exitCode = 0, bool timedOut = false,
        bool truncated = false, Action<Dictionary<string, string>>? change = null)
    {
        var files = Report(status, outputMatched, witness);
        change?.Invoke(files);
        return new CaptureRunner(job => new EqyExecutionCapture(job.JobDigest, exitCode,
            Pins.EqyVersion, Pins.EqySha256, Pins.YosysVersion, Pins.YosysSha256,
            timedOut, truncated, files));
    }

    private static Task<ExternalRtlEquivalenceObservation> Run(EqyRtlSnapshot snapshot,
        IIsolatedEqyRunner? runner, ExternalRtlEquivalenceRequest? request = null,
        EqyApprovedPins? pins = null) =>
        new EqyRtlEquivalenceProvider(snapshot, pins ?? Pins, runner)
            .CompareAsync(request ?? Request(snapshot), CancellationToken.None);

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("EXT06 FAILED: " + description);
        _checks++;
        Console.WriteLine("PASS OFFLINE " + description);
    }

    private static async Task Expect(EqyRtlSnapshot s, CaptureRunner runner,
        string raw, string? diagnostic = null)
    {
        var result = await Run(s, runner);
        Check(result.RawVerdict == raw && result.DiagnosticCode == diagnostic &&
            !result.Qualified && runner.Calls == 1,
            "report-" + raw + "-" + (diagnostic ?? "no-diagnostic"));
    }

    public static async Task<int> Main(string[] args)
    {
        if (args.Contains("--real", StringComparer.Ordinal))
        {
            Console.Error.WriteLine("BLOCKED 42: no independently reviewed isolated runner, native toolchain/SBOM and pins.");
            return 42;
        }
        if (args.Any(a => a != "--unit"))
        {
            Console.Error.WriteLine("Usage: --unit (offline), --real (explicit refusal)");
            return 64;
        }

        var s = Snapshot();
        var firstRunner = Capture();
        var first = await Run(s, firstRunner);
        Check(first.RawVerdict == "EQUIVALENT" && !first.Qualified &&
            first.DiagnosticCode is null && first.UnmatchedPoints.Count == 0 &&
            first.Partitions.Count == 1 && first.Partitions[0].Partition == "top.y" &&
            first.Partitions[0].StrategyStatus == "PASS" && firstRunner.Calls == 1,
            "upstream-partition-list-fields-and-raw-pass");
        Check(first.ReferenceRtlDigest == Request(s).ReferenceRtlDigest &&
            first.MatchConfigurationDigest == Request(s).MatchConfigurationDigest &&
            first.RunArtifactDigest is { Length: 64 } &&
            first.JobDigest is { Length: 64 } &&
            first.EqyExecutableSha256 == Pins.EqySha256 &&
            first.YosysExecutableSha256 == Pins.YosysSha256,
            "every-identity-present-raw-only");

        var inequivalent = await Run(Snapshot(candidate: "swapped"),
            Capture("FAIL", witness: true, exitCode: 2));
        Check(inequivalent.RawVerdict == "INEQUIVALENT" &&
            inequivalent.CounterexampleDigest is { Length: 64 } &&
            inequivalent.Partitions.Single().StrategyStatus == "FAIL" &&
            !inequivalent.Qualified, "real-EQY-path-shape-synthetic-failure-with-witness");
        await Expect(s, Capture("FAIL", exitCode: 2), "INCONCLUSIVE", "CW-EQY-MISSING-WITNESS");
        await Expect(s, Capture("UNKNOWN", exitCode: 2), "INCONCLUSIVE", "CW-EQY-INCONCLUSIVE");
        await Expect(s, Capture("ERROR", exitCode: 1), "INCONCLUSIVE", "CW-EQY-INCONCLUSIVE");
        await Expect(s, Capture(exitCode: 2), "INCONCLUSIVE", "CW-EQY-INCONCLUSIVE");
        await Expect(s, Capture("FAIL", witness: true, exitCode: 1),
            "INCONCLUSIVE", "CW-EQY-INCONCLUSIVE");
        await Expect(s, Capture(change: f => f["FAIL"] = ""),
            "INCONCLUSIVE", "CW-EQY-INCONCLUSIVE");
        await Expect(s, Capture(timedOut: true), "REFUSED", "CW-EQY-TIMEOUT");
        await Expect(s, Capture(truncated: true), "REFUSED", "CW-EQY-TRUNCATED");

        var unmatched = await Run(s, Capture(outputMatched: false));
        Check(unmatched.RawVerdict == "INCONCLUSIVE" &&
            unmatched.DiagnosticCode == "CW-EQY-UNMATCHED" &&
            unmatched.UnmatchedPoints.SequenceEqual(["y"]),
            "missing-output-match-refused");
        var inputUnmatched = await Run(s, Capture(change: f =>
            f["matched.ids"] = "top b b\ntop y y\n"));
        Check(inputUnmatched.RawVerdict == "INCONCLUSIVE" &&
            inputUnmatched.UnmatchedPoints.SequenceEqual(["a"]) &&
            inputUnmatched.DiagnosticCode == "CW-EQY-UNMATCHED",
            "missing-input-match-refused");

        await Expect(s, Capture(change: f =>
            f["partition.list"] = "top top.y : unrelated\n"),
            "INCONCLUSIVE", "CW-EQY-PARTITIONS");
        await Expect(s, Capture(change: f =>
            f["partition.list"] = "top top.y memory : y\n"),
            "INCONCLUSIVE", "CW-EQY-UNSUPPORTED-PARTITION");
        await Expect(s, Capture(change: f =>
            f["partition.list"] = "top top.y xbits : y\n"),
            "INCONCLUSIVE", "CW-EQY-UNSUPPORTED-PARTITION");
        await Expect(s, Capture(change: f =>
        {
            f["partition.list"] = "top top.y : y\ntop top.extra : x\n";
        }), "INCONCLUSIVE", "CW-EQY-STRATEGIES");
        await Expect(s, Capture(change: f =>
            f["partition.list"] = "top.y anything else\n"),
            "INCONCLUSIVE", "CW-EQY-PARTITIONS");
        await Expect(s, Capture(change: f => f.Remove("summary_targets.list")),
            "INCONCLUSIVE", "CW-EQY-INCOMPLETE");
        await Expect(s, Capture(change: f =>
            f["summary_targets.list"] += "strategies/top.y/simple/status\n"),
            "INCONCLUSIVE", "CW-EQY-STRATEGIES");
        await Expect(s, Capture(change: f =>
            f["summary_targets.list"] = "strategies/top.y/other/status\n"),
            "INCONCLUSIVE", "CW-EQY-STRATEGIES");
        await Expect(s, Capture(change: f => f["strategies/top.y/other/status"] = "PASS\n"),
            "INCONCLUSIVE", "CW-EQY-STRATEGIES");
        await Expect(s, Capture(change: f => f["strategies/top.y/simple/status"] = "PASS (cached)\n"),
            "REFUSED", "CW-EQY-MALFORMED-STATUS");
        await Expect(s, Capture(change: f => f["strategies/top.y/simple/status"] = "SUCCESS\n"),
            "REFUSED", "CW-EQY-MALFORMED-STATUS");
        await Expect(s, Capture(change: f => f.Remove("strategies/top.y/simple/status")),
            "INCONCLUSIVE", "CW-EQY-STRATEGIES");

        await Expect(s, Capture(change: f =>
            f["gold.ids"] += "top hidden_clock w=0:0 P=I\n"),
            "INCONCLUSIVE", "CW-EQY-PORTS");
        await Expect(s, Capture(change: f =>
            f["gate_recoded.ids"] = f["gate_recoded.ids"].Replace(
                "top y w=0:0 P=O", "top y w=1:0 P=O", StringComparison.Ordinal)),
            "INCONCLUSIVE", "CW-EQY-PORTS");
        await Expect(s, Capture(change: f =>
            f["gate_recoded.ids"] = f["gate_recoded.ids"].Replace(
                "top y w=0:0 P=O", "top y w=0:0 P=I", StringComparison.Ordinal)),
            "INCONCLUSIVE", "CW-EQY-PORTS");
        await Expect(s, Capture(change: f => f.Remove("gate_recoded.ids")),
            "INCONCLUSIVE", "CW-EQY-INCOMPLETE");
        await Expect(s, Capture(change: f =>
            f["matched.ids"] = "top a a\ntop b b\ntop y invalid\n"),
            "INCONCLUSIVE", "CW-EQY-UNMATCHED");
        await Expect(s, Capture(change: f =>
            f["matched.ids"] = "malformed tokens\n"),
            "INCONCLUSIVE", "CW-EQY-MATCH-FORMAT");
        await Expect(s, Capture(change: f =>
            f["matched.ids"] = "top a a\ntop b b\ntop y y\ntop y z\n"),
            "INCONCLUSIVE", "CW-EQY-MATCH-FORMAT");
        await Expect(s, Capture(change: f =>
            f["gold.ids"] += "child .\n"),
            "INCONCLUSIVE", "CW-EQY-PORTS");
        await Expect(s, Capture(change: f => f["../escape"] = "not an EQY output"),
            "REFUSED", "CW-EQY-ARTIFACTS");
        await Expect(s, Capture(change: f => f["a:stream"] = "invalid"),
            "REFUSED", "CW-EQY-ARTIFACTS");
        await Expect(s, Capture(change: f => f["logfile.txt"] = "\uD800"),
            "REFUSED", "CW-EQY-ARTIFACTS");

        // A two-bit output with only one bit represented as a primary output
        // must not yield raw EQUIVALENT even if the summary file says PASS.
        var widePorts = new EqyPort[] { new("a", 1, false), new("y", 2, true) };
        var wide = new EqyRtlSnapshot(Fixture("reference"), Fixture("equivalent"),
            "top", widePorts, widePorts);
        var wideCapture = Capture(change: f =>
        {
            var ids = "top .\ntop a w=0:0 P=I\n" +
                "top y[0] w=0:0 P=O\ntop y[1] w=0:0 P=O\n";
            f["gold.ids"] = ids;
            f["gate_recoded.ids"] = ids;
            f["matched.ids"] = "top a a\ntop y[0] y[0]\ntop y[1] y[1]\n";
            f["partition.list"] = "top top.y : y[0]\n";
        });
        var wideResult = await Run(wide, wideCapture);
        Check(wideResult.RawVerdict == "INCONCLUSIVE" &&
            wideResult.DiagnosticCode == "CW-EQY-PARTITIONS",
            "partial-vector-output-coverage-inconclusive");

        var clocked = Capture();
        Check((await Run(Snapshot(candidate: "clock_reset", clock: "clk"),
            clocked)).DiagnosticCode == "CW-EQY-SCOPE" && clocked.Calls == 0,
            "clocked-rtl-metadata-rejected");
        Check((await Run(Snapshot(candidate: "clock_reset", reset: "rst"),
            Capture())).DiagnosticCode == "CW-EQY-SCOPE", "reset-metadata-rejected");
        var width = Capture();
        Check((await Run(Snapshot(candidate: "width_mismatch",
            gatePorts: [new("a", 1, false), new("b", 1, false), new("y", 2, true)]),
            width)).DiagnosticCode == "CW-EQY-SCOPE" && width.Calls == 0,
            "mismatched-declared-bus-width-rejected");
        Check((await Run(Snapshot(candidate: "no_match",
            gatePorts: [new("a", 1, false), new("b", 1, false), new("z", 1, true)]),
            Capture())).DiagnosticCode == "CW-EQY-SCOPE", "unmatchable-port-rejected");

        var request = Request(s);
        var staleRunner = Capture();
        Check((await Run(s, staleRunner, request with
            { ReferenceRtlDigest = new string('0', 64) })).DiagnosticCode ==
            "CW-EQY-IDENTITY" && staleRunner.Calls == 0,
            "stale-reference-sha-never-dispatched");
        Check((await Run(Snapshot(reference: "swapped"), Capture(), request)).DiagnosticCode ==
            "CW-EQY-IDENTITY", "reference-source-bytes-changed-never-reused");
        Check((await Run(s, Capture(), request with
            { MatchConfigurationDigest = new string('0', 64) })).DiagnosticCode ==
            "CW-EQY-IDENTITY", "mismatched-config-digest-refused");
        Check((await Run(s, Capture(), request with
            { AssumptionsDigest = new string('0', 64) })).DiagnosticCode ==
            "CW-EQY-IDENTITY", "unsupported-assumptions-refused");
        Check((await Run(s, null)).DiagnosticCode == "CW-EQY-NO-RUNNER",
            "native-runner-unavailable-refused");
        Check((await Run(s, Capture(), pins: Pins with
            { EqySha256 = "wrong" })).DiagnosticCode == "CW-EQY-NO-RUNNER",
            "bad-tool-pin-refused");
        Check((await Run(s, Capture(), pins: Pins with
            { EqyVersion = "v1\nattacker" })).DiagnosticCode == "CW-EQY-NO-RUNNER",
            "version-field-injection-refused");

        var badJob = new CaptureRunner(job => new EqyExecutionCapture(
            new string('f', 64), 0, Pins.EqyVersion, Pins.EqySha256,
            Pins.YosysVersion, Pins.YosysSha256, false, false, Report("PASS")));
        Check((await Run(s, badJob)).DiagnosticCode == "CW-EQY-TOOL-PIN",
            "cross-job-report-reuse-refused");
        var badPin = new CaptureRunner(job => new EqyExecutionCapture(
            job.JobDigest, 0, Pins.EqyVersion, new string('c', 64),
            Pins.YosysVersion, Pins.YosysSha256, false, false, Report("PASS")));
        Check((await Run(s, badPin)).DiagnosticCode == "CW-EQY-TOOL-PIN",
            "captured-executable-digest-mismatch-refused");

        var changed = await Run(s, Capture(change: f => f["logfile.txt"] += "mutated"));
        Check(changed.RunArtifactDigest != first.RunArtifactDigest,
            "mutated-report-changes-ledger-sha");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var noLaunch = Capture();
        var cancel = await new EqyRtlEquivalenceProvider(s, Pins, noLaunch)
            .CompareAsync(request, cancelled.Token);
        Check(cancel.DiagnosticCode == "CW-EQY-CANCEL" && noLaunch.Calls == 0,
            "pre-cancel-does-not-call-runner");

        Console.WriteLine("EXT06 OFFLINE PASS=" + _checks +
            "; all inputs/outputs are synthetic captures, no EQY/Yosys invoked.");
        return 0;
    }
}
