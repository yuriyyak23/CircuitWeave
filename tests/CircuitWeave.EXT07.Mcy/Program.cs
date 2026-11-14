// SPDX-License-Identifier: GPL-3.0-only
// Synthetic MCY-format fixtures and a hand-auditable 2-input AND truth table.
// This executable does NOT run MCY/Yosys or qualify RTL.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Mcy;

internal static class Program
{
    private const string Rtl = "module gate2(input wire a, b, output wire y);\n" +
        "  assign y = a & b;\nendmodule\n";
    private const string Mutations = "mutate -mode none\n" +
        "mutate -mode cnot0 -module gate2 -cell and -port Y -portbit 0\n" +
        "mutate -mode cnot1 -module gate2 -cell and -port Y -portbit 0\n" +
        "mutate -mode cnot2 -module gate2 -cell and -port Y -portbit 0\n" +
        "mutate -mode invalid -module gate2\n";
    private static readonly string[] Commands =
        Mutations.TrimEnd('\n').Split('\n');
    private static int _checks;

    private static async Task Main()
    {
        var baseline = Pins("all 4 input vectors");
        var weaker = Pins("only 00 and 11");
        var baselineReport = Fixture(baseline, weak: false);
        var weakerReport = Fixture(weaker, weak: true);
        baseline = baseline with
        {
            McyListDetailsDigest = McyReportImporter.Sha256(baselineReport.ListDetailsText)
        };
        weaker = weaker with
        {
            McyListDetailsDigest = McyReportImporter.Sha256(weakerReport.ListDetailsText)
        };
        var full = McyReportImporter.Import(baseline, baselineReport);
        var weak = McyReportImporter.Import(weaker, weakerReport);

        Blocked(McyReportImporter.Import(baseline with
        {
            McyListDetailsDigest = null
        }, baselineReport), "missing expected report SHA-256");
        Blocked(McyReportImporter.Import(baseline with
        {
            McyListDetailsDigest = McyReportImporter.Sha256("different captured report")
        }, baselineReport), "incorrect expected report SHA-256");
        Check(full.RunState == ExternalMutationRunState.Complete, "baseline import");
        Check(weak.RunState == ExternalMutationRunState.Complete, "weakened import");
        Check(full.TotalMutations == 5 && full.DetectedMutations == 3 &&
              full.SurvivedMutations == 0 && full.EquivalentMutations == 1 &&
              full.InvalidMutations == 1 && full.ReportedNonEquivalentMutations == 3,
              "baseline normalization and explicit excluded categories");
        Check(full.SensitivityPercent == 100m && weak.DetectedMutations == 2 &&
              weak.SurvivedMutations == 1 && weak.SensitivityPercent is > 66m and < 67m,
              "truth-table sensitivity decreases under weakened test vectors");
        Check(full.RawLedger.Count == 5 &&
              full.RawLedger[1].RawCommand == Commands[1] &&
              full.RawLedger[1].RawResults.Contains("result from \"eq\": FAIL") &&
              full.RawLedger[1].RawTags.SequenceEqual(new[] { "COVERED", "NON_EQUIVALENT" }),
              "raw mutation command, tags and per-test outcomes preserved");
        Check(full.MutationLedgerDigest == weak.MutationLedgerDigest &&
              full.MutationLedgerDigest == McyReportImporter.Sha256(Mutations),
              "baseline and weak comparison reuses byte-exact mutation ledger");
        var comparison = McySensitivityComparer.Compare(baseline, full, weaker, weak);
        Check(comparison.State == ExternalMutationRunState.Complete &&
              comparison.DeltaPercentagePoints is < -33m and > -34m,
              "comparison is negative and explicitly scoped");

        var deterministic = McyReportImporter.Import(baseline, Fixture(baseline, weak: false));
        Check(deterministic.SensitivityPercent == full.SensitivityPercent &&
              deterministic.RawReportDigest == full.RawReportDigest &&
              deterministic.MutationLedgerDigest == full.MutationLedgerDigest,
              "same pinned synthetic capture produces stable digest and score");
        var changedMutation = baselineReport with
        {
            MutationsText = Mutations.Replace("-mode cnot1", "-mode cnot3",
                StringComparison.Ordinal)
        };
        Blocked(McyReportImporter.Import(baseline, changedMutation),
            "regeneration mismatch is not silently accepted");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "2: COVERED", "2: COVEREX", StringComparison.Ordinal)
        }), "unknown/corrupt report tag");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "3: COVERED", "2: COVERED", StringComparison.Ordinal)
        }), "duplicated mutation ID");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                " mutate -mode cnot2", " mutate -mode cnot9", StringComparison.Ordinal)
        }), "mutant command/report mismatch");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "2: COVERED NON_EQUIVALENT", "2: no-tags", StringComparison.Ordinal)
        }), "missing classification / incomplete campaign");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "2: COVERED NON_EQUIVALENT", "2: INCONCLUSIVE", StringComparison.Ordinal)
        }), "inconclusive campaign");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "2: COVERED NON_EQUIVALENT", "2: UNCOVERED NON_EQUIVALENT",
                StringComparison.Ordinal)
        }), "tag disagrees with raw test result");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "2: COVERED NON_EQUIVALENT", "2: INVALID NON_EQUIVALENT",
                StringComparison.Ordinal)
        }), "invalid/non-equivalent conflict");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                "2: COVERED NON_EQUIVALENT", "2: COVERED", StringComparison.Ordinal)
        }), "missing non-equivalence qualification");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            RunFinished = false
        }), "unfinished campaign");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            PendingTasks = 1
        }), "queued tasks");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ExitCode = 1
        }), "failed tool invocation");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            OutputTruncated = true
        }), "truncated output");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            McyExecutableSha256 = McyReportImporter.Sha256("different executable")
        }), "unmatched MCY executable");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            TestSuiteDigest = McyReportImporter.Sha256("unmatched suite")
        }), "stale suite digest");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText[..50]
        }), "cut-off report");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = new string('A', 1_048_577)
        }), "unbounded report");
        Check(McySensitivityComparer.Compare(baseline, full, weaker,
              McyReportImporter.NotRun()).State == ExternalMutationRunState.Blocked,
              "comparison refuses incomplete result");

        string swapped = weakerReport.ListDetailsText
            .Replace("1: NOCHANGE", "1: INVALID", StringComparison.Ordinal)
            .Replace("5: INVALID\n mutate -mode invalid -module gate2\n",
                "5: NOCHANGE\n mutate -mode invalid -module gate2\n" +
                " result from \"sim\": PASS\n result from \"eq\": PASS\n",
                StringComparison.Ordinal);
        var swappedPins = weaker with
        {
            McyListDetailsDigest = McyReportImporter.Sha256(swapped)
        };
        var swappedReport = McyReportImporter.Import(swappedPins, weakerReport with
        {
            ListDetailsText = swapped
        });
        Check(swappedReport.RunState == ExternalMutationRunState.Complete &&
              McySensitivityComparer.Compare(baseline, full, swappedPins, swappedReport).State ==
              ExternalMutationRunState.Blocked,
              "per-ID validity/equivalence swap is not comparable");
        Blocked(McyReportImporter.Import(baseline, baselineReport with
        {
            ListDetailsText = "\uD800"
        }), "invalid Unicode input blocked by strict encoder");

        // Both tag and test-result changed coherently: old importer accepted a fabricated score.
        // The expected digest must come from a separate trusted capture authority.
        string consistentForgery = baselineReport.ListDetailsText.Replace(
            "2: COVERED NON_EQUIVALENT\n " + Commands[1] + "\n result from \"sim\": FAIL",
            "2: UNCOVERED NON_EQUIVALENT\n " + Commands[1] + "\n result from \"sim\": PASS",
            StringComparison.Ordinal);
        Check(consistentForgery != baselineReport.ListDetailsText, "forgery fixture really changed");
        Check(McySensitivityComparer.Compare(baseline,
            full with { RawListDetailsText = consistentForgery }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "raw report transcript must match pin");
        Blocked(McyReportImporter.Import(baseline, baselineReport with
        {
            ListDetailsText = consistentForgery
        }), "coherent report-score forgery against pinned digest");
        Blocked(McyReportImporter.Import(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText + "\n"
        }), "structurally harmless appended newline still changes raw report digest");
        Check(McySensitivityComparer.Compare(baseline, weak, weaker, full).State ==
              ExternalMutationRunState.Blocked,
              "observation/request cross-wiring rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { DetectedMutations = 0 }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "forged killed counter rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { TotalMutations = 1 }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "forged total mutation count rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { ReportedNonEquivalentMutations = 2 }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "forged non-equivalent count rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { RawLedger = new[] { full.RawLedger[0] } }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "truncated observation ledger rejected");
        // A coordinated forgery of ledger disposition AND recalculated counters used to pass
        // simple score/count consistency checks. Replay must compare to pinned raw report.
        var forgedLedger = full.RawLedger.ToArray();
        forgedLedger[1] = forgedLedger[1] with
        {
            Disposition = ExternalMutationDisposition.Survived
        };
        var coordinatedForgery = full with
        {
            RawLedger = Array.AsReadOnly(forgedLedger),
            DetectedMutations = 2,
            SurvivedMutations = 1,
            SensitivityPercent = 100m * 2 / 3
        };
        Check(McySensitivityComparer.Compare(baseline, coordinatedForgery, weaker, weak).State ==
              ExternalMutationRunState.Blocked,
              "coordinated forged ledger and recomputed score rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { RawMutationLedgerText = Mutations + "\n" }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "raw mutation transcript must match pin");

        Check(McySensitivityComparer.Compare(baseline,
            full with { SensitivityPercent = 99m }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "forged percentage rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { RawReportDigest = weak.RawReportDigest }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "forged imported report hash rejected");
        Check(McySensitivityComparer.Compare(baseline,
            full with { RequestIdentityDigest = weak.RequestIdentityDigest }, weaker, weak).State ==
            ExternalMutationRunState.Blocked, "swapped observation provenance rejected");
        Blocked(ImportWithNewReportPin(baseline, baselineReport with
        {
            ListDetailsText = baselineReport.ListDetailsText.Replace(
                " result from \"eq\": FAIL",
                " result from \"eq\": FAIL\n result from \"extra\": FAIL",
                StringComparison.Ordinal)
        }), "unknown extra test not in pinned two-test MCY policy");

        var adapter = new McyCoverageAdapter(new StubSource(baselineReport));
        var observed = await adapter.ExecuteAsync(baseline, CancellationToken.None);
        Check(observed.RunState == ExternalMutationRunState.Complete,
            "interface adapter reads pre-authorized capture");
        var missing = await new McyCoverageAdapter(new StubSource(null))
            .ExecuteAsync(baseline, CancellationToken.None);
        Check(missing.RunState == ExternalMutationRunState.NotRun &&
              missing.SensitivityPercent is null, "no capture = explicit NotRun");
        var io = await new McyCoverageAdapter(new StubSource(null, throws: true))
            .ExecuteAsync(baseline, CancellationToken.None);
        Blocked(io, "capture read error");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            await adapter.ExecuteAsync(baseline, cancellation.Token);
            throw new InvalidOperationException("cancellation was ignored");
        }
        catch (OperationCanceledException)
        {
            _checks++;
        }

        Console.WriteLine($"PASS: {_checks} EXT07 offline assertions; synthetic baseline 100%, weakened {weak.SensitivityPercent:F2}%; no MCY/RTL proof");
    }

    // Re-pinning is ONLY for testing parser semantics; NEVER do this for live report integrity.
    private static ExternalMutationObservation ImportWithNewReportPin(
        ExternalMutationRequest oldPins, McyCampaignCapture capture) =>
        McyReportImporter.Import(oldPins with
        {
            McyListDetailsDigest = McyReportImporter.Sha256(capture.ListDetailsText)
        }, capture);

    private static ExternalMutationRequest Pins(string suite) =>
        new(McyReportImporter.Sha256(Rtl), McyReportImporter.Sha256(suite),
            McyReportImporter.Sha256("policy: sim FAIL => COVERED, eq FAIL => NON_EQUIVALENT"))
        {
            McySourceRevision = new string('a', 40), // test-only dummy; NOT an upstream version
            McyExecutableSha256 = McyReportImporter.Sha256("test-only mcy"),
            YosysExecutableSha256 = McyReportImporter.Sha256("test-only yosys"),
            MutationSetDigest = McyReportImporter.Sha256(Mutations),
            Seed = 1729
        };

    private static McyCampaignCapture Fixture(ExternalMutationRequest request, bool weak)
    {
        string[] outcomes = Enumerable.Range(1, Commands.Length)
            .Select(id => MutationOutcome(id, weak)).ToArray();
        var report = new System.Text.StringBuilder();
        for (int id = 1; id <= Commands.Length; id++)
        {
            string outcome = outcomes[id - 1];
            string tags = id switch
            {
                1 => "NOCHANGE",
                5 => "INVALID",
                _ => outcome == "FAIL" ? "COVERED NON_EQUIVALENT" :
                    "UNCOVERED NON_EQUIVALENT"
            };
            report.Append(id).Append(": ").Append(tags).Append('\n');
            report.Append(' ').Append(Commands[id - 1]).Append('\n');
            if (id == 5) continue;
            report.Append(" result from \"sim\": ").Append(outcome).Append('\n');
            report.Append(" result from \"eq\": ").Append(id == 1 ? "PASS" : "FAIL").Append('\n');
        }
        return new McyCampaignCapture
        {
            RtlSetDigest = request.RtlSetDigest,
            TestSuiteDigest = request.TestSuiteDigest,
            MutationPolicyDigest = request.MutationPolicyDigest,
            McySourceRevision = request.McySourceRevision!,
            McyExecutableSha256 = request.McyExecutableSha256!,
            YosysExecutableSha256 = request.YosysExecutableSha256!,
            Seed = request.Seed!.Value,
            ExpectedMutationCount = Commands.Length,
            MutationsText = Mutations,
            ListDetailsText = report.ToString(),
            RunFinished = true,
            ExitCode = 0,
            PendingTasks = 0,
            OutputTruncated = false
        };
    }

    private static string MutationOutcome(int id, bool weak)
    {
        if (id == 1) return "PASS";
        if (id == 5) return "INVALID";
        var vectors = weak ? new[] { (false, false), (true, true) }
                           : new[] { (false, false), (false, true),
                                     (true, false), (true, true) };
        bool survives = vectors.All(v =>
        {
            bool expected = v.Item1 && v.Item2;
            bool got = id switch
            {
                2 => v.Item1 || v.Item2,
                3 => v.Item1 ^ v.Item2,
                4 => false,
                _ => throw new InvalidOperationException()
            };
            return expected == got;
        });
        return survives ? "PASS" : "FAIL";
    }

    private static void Blocked(ExternalMutationObservation observation, string caseName)
    {
        Check(observation.RunState == ExternalMutationRunState.Blocked &&
              observation.SensitivityPercent is null, caseName);
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + label);
        _checks++;
    }

    private sealed class StubSource(McyCampaignCapture? capture, bool throws = false)
        : IMcyCampaignCaptureSource
    {
        public Task<McyCampaignCapture?> ReadAsync(
            ExternalMutationRequest request, CancellationToken cancellationToken)
        {
            if (throws) throw new IOException("synthetic capture I/O failure");
            return Task.FromResult(capture);
        }
    }
}
