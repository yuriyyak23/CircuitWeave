// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Verification.External.Mcy;

/// <summary>
/// UTF-8 snapshots from a separately authorized and audited MCY run.
/// No native execution, file system access, or assertion of independent proof is performed here.
/// </summary>
public sealed record McyCampaignCapture
{
    public required string RtlSetDigest { get; init; }
    public required string TestSuiteDigest { get; init; }
    public required string MutationPolicyDigest { get; init; }
    public required string McySourceRevision { get; init; }
    public required string McyExecutableSha256 { get; init; }
    public required string YosysExecutableSha256 { get; init; }
    public required int Seed { get; init; }
    public required int ExpectedMutationCount { get; init; }
    /// <summary>Verbatim MCY database/mutations.txt.</summary>
    public required string MutationsText { get; init; }
    /// <summary>Verbatim unfiltered stdout of mcy list --details.</summary>
    public required string ListDetailsText { get; init; }
    /// <summary>From trusted capture process bookkeeping; not inferred from exit status alone.</summary>
    public required bool RunFinished { get; init; }
    public required int ExitCode { get; init; }
    public required int PendingTasks { get; init; }
    public required bool OutputTruncated { get; init; }
}

public interface IMcyCampaignCaptureSource
{
    /// <summary>Null = not run. Source must be explicitly trusted and non-executing at import time.</summary>
    Task<McyCampaignCapture?> ReadAsync(ExternalMutationRequest request, CancellationToken cancellationToken);
}

public sealed class McyCoverageAdapter(IMcyCampaignCaptureSource source) : IExternalMutationCoverageProvider
{
    private readonly IMcyCampaignCaptureSource _source =
        source ?? throw new ArgumentNullException(nameof(source));

    public async Task<ExternalMutationObservation> ExecuteAsync(
        ExternalMutationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        McyCampaignCapture? capture;
        try
        {
            capture = await _source.ReadAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return McyReportImporter.Refuse("Capture I/O failure");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return capture is null ? McyReportImporter.NotRun() : McyReportImporter.Import(request, capture);
    }
}

/// <summary>Bounded MCY list --details parser, tied to a byte-exact generated mutation ledger.</summary>
public static class McyReportImporter
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private const int MaxTextBytes = 1_048_576;
    private const int MaxMutations = 4096;

    public static ExternalMutationObservation NotRun() =>
        new(0, 0, 0, null)
        {
            RunState = ExternalMutationRunState.NotRun,
            FailureReason = "No captured MCY campaign"
        };

    public static ExternalMutationObservation Refuse(string reason) =>
        new(0, 0, 0, null)
        {
            RunState = ExternalMutationRunState.Blocked,
            FailureReason = reason
        };

    public static ExternalMutationObservation Import(
        ExternalMutationRequest request, McyCampaignCapture capture)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(capture);
        try
        {
            // Bound raw UTF-8 *before* allocating the mutation-list SHA-256 input.
            _ = Lines(capture.MutationsText);
            _ = Lines(capture.ListDetailsText);
            MatchDigest(request.RtlSetDigest, capture.RtlSetDigest, "RTL set");
            MatchDigest(request.TestSuiteDigest, capture.TestSuiteDigest, "test suite");
            MatchDigest(request.MutationPolicyDigest, capture.MutationPolicyDigest, "policy");
            MatchDigest(request.McyExecutableSha256, capture.McyExecutableSha256, "MCY executable");
            MatchDigest(request.YosysExecutableSha256, capture.YosysExecutableSha256, "Yosys executable");
            MatchDigest(request.MutationSetDigest, Sha256(capture.MutationsText), "mutation ledger");
            MatchDigest(request.McyListDetailsDigest, Sha256(capture.ListDetailsText),
                "MCY list --details");
            if (!IsRevision(request.McySourceRevision) ||
                request.McySourceRevision != capture.McySourceRevision)
                throw new FormatException("MCY source revision mismatch");
            if (request.Seed is null || request.Seed < 0 || request.Seed != capture.Seed)
                throw new FormatException("seed mismatch");
            if (!IsName(request.SimulationTestName) || !IsName(request.EquivalenceTestName) ||
                request.SimulationTestName == request.EquivalenceTestName)
                throw new FormatException("test names must be distinct and explicit");
            if (!capture.RunFinished || capture.ExitCode != 0 || capture.PendingTasks != 0 ||
                capture.OutputTruncated)
                throw new FormatException("campaign incomplete, failed or truncated");
            if (capture.ExpectedMutationCount is < 1 or > MaxMutations)
                throw new FormatException("invalid mutation count");

            string[] rawCommands = Lines(capture.MutationsText);
            if (rawCommands.Length != capture.ExpectedMutationCount)
                throw new FormatException("mutation count/ledger mismatch");
            foreach (string command in rawCommands)
            {
                if (!command.StartsWith("mutate ", StringComparison.Ordinal) ||
                    command.Length > 4096 || command.Any(char.IsControl))
                    throw new FormatException("invalid mutation command");
            }

            List<ExternalMutationLedgerEntry> entries = ParseDetails(
                capture.ListDetailsText, rawCommands, request.SimulationTestName,
                request.EquivalenceTestName);
            int killed = Count(entries, ExternalMutationDisposition.Killed);
            int survived = Count(entries, ExternalMutationDisposition.Survived);
            int inconclusive = Count(entries, ExternalMutationDisposition.Inconclusive);
            int untested = Count(entries, ExternalMutationDisposition.Untested);
            int invalid = Count(entries, ExternalMutationDisposition.Invalid);
            int equivalent = Count(entries, ExternalMutationDisposition.Equivalent);
            if (inconclusive != 0 || untested != 0 || killed + survived == 0)
                throw new FormatException("inconclusive, untested or empty eligible mutation set");
            return new ExternalMutationObservation(entries.Count, killed, inconclusive,
                Sha256(capture.MutationsText))
            {
                RunState = ExternalMutationRunState.Complete,
                SurvivedMutations = survived,
                UntestedMutations = untested,
                InvalidMutations = invalid,
                EquivalentMutations = equivalent,
                ReportedNonEquivalentMutations = entries.Count(e => e.ReportedNonEquivalent),
                SensitivityPercent = 100m * killed / (killed + survived),
                RawReportDigest = Sha256(capture.ListDetailsText),
                RequestIdentityDigest = RequestIdentity(request),
                RawMutationLedgerText = capture.MutationsText,
                RawListDetailsText = capture.ListDetailsText,
                RawLedger = Array.AsReadOnly(entries.ToArray())
            };
        }
        catch (FormatException error)
        {
            return Refuse(error.Message);
        }
        catch (ArgumentException)
        {
            return Refuse("Malformed report input");
        }
    }

    public static string Sha256(string text) =>
        Convert.ToHexString(SHA256.HashData(StrictUtf8.GetBytes(text))).ToLowerInvariant();

    /// <summary>Canonical consistency binding, NOT a signature or assertion of provenance.</summary>
    internal static string RequestIdentity(ExternalMutationRequest request) =>
        Sha256(string.Join("\n", new string?[]
        {
            "cw.mcy/request/v1",
            request.RtlSetDigest,
            request.TestSuiteDigest,
            request.MutationPolicyDigest,
            request.McySourceRevision,
            request.McyExecutableSha256,
            request.YosysExecutableSha256,
            request.Seed?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            request.MutationSetDigest,
            request.McyListDetailsDigest,
            request.SimulationTestName,
            request.EquivalenceTestName
        }));

    private static int Count(IEnumerable<ExternalMutationLedgerEntry> entries,
        ExternalMutationDisposition disposition) => entries.Count(e => e.Disposition == disposition);

    private static void MatchDigest(string? expected, string actual, string name)
    {
        if (!IsDigest(expected) || !IsDigest(actual) || expected != actual)
            throw new FormatException(name + " digest mismatch");
    }

    private static bool IsDigest(string? digest) =>
        digest is { Length: 64 } &&
        digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsRevision(string? revision) =>
        revision is { Length: 40 } &&
        revision.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsName(string? name) =>
        name is { Length: > 0 and <= 64 } &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static string[] Lines(string text)
    {
        if (text is null || StrictUtf8.GetByteCount(text) > MaxTextBytes ||
            text.Contains('\r') || text.Contains('\0'))
            throw new FormatException("invalid, oversized or non-canonical UTF-8 input");
        string[] lines = text.Split('\n');
        return lines.Length != 0 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    private static readonly HashSet<string> KnownTags = new(StringComparer.Ordinal)
    {
        "COVERED", "UNCOVERED", "NOCHANGE", "EQGAP",
        "INVALID", "NON_EQUIVALENT", "INCONCLUSIVE", "no-tags"
    };

    private static List<ExternalMutationLedgerEntry> ParseDetails(
        string text, string[] commands, string sim, string eq)
    {
        string[] lines = Lines(text);
        List<ExternalMutationLedgerEntry> result = new List<ExternalMutationLedgerEntry>();
        int i = 0;
        while (i < lines.Length)
        {
            if (lines[i].Length == 0) { i++; continue; }
            string header = lines[i++];
            if (header.Length > 1024 || header.StartsWith(' '))
                throw new FormatException("malformed mutation header");
            int colon = header.IndexOf(':');
            if (colon < 1 || !int.TryParse(header[..colon], out int id) ||
                id != result.Count + 1 || id > commands.Length ||
                header[..colon] != id.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw new FormatException("missing, duplicate or reordered mutation ID");
            if (i >= lines.Length || lines[i++] != " " + commands[id - 1])
                throw new FormatException("mutation command mismatch");
            string[] tokens = header[(colon + 1)..]
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> tags = new HashSet<string>(StringComparer.Ordinal);
            bool pending = false;
            foreach (string token in tokens)
            {
                if (token.StartsWith('(') || token.StartsWith('['))
                {
                    if (token.Length < 3 || !((token[0] == '(' && token.EndsWith(')')) ||
                        (token[0] == '[' && token.EndsWith(']'))))
                        throw new FormatException("malformed pending test");
                    pending = true;
                }
                else if (!KnownTags.Contains(token) || !tags.Add(token))
                    throw new FormatException("unknown or duplicate classification");
            }
            List<string> rawResults = new List<string>();
            Dictionary<string, string> testResults = new Dictionary<string, string>(StringComparer.Ordinal);
            while (i < lines.Length && lines[i].StartsWith(' '))
            {
                string line = lines[i++];
                const string prefix = " result from \"";
                if (!line.StartsWith(prefix, StringComparison.Ordinal))
                    throw new FormatException("malformed test result");
                int end = line.IndexOf("\": ", prefix.Length, StringComparison.Ordinal);
                if (end <= prefix.Length)
                    throw new FormatException("malformed test result name");
                string name = line.Substring(prefix.Length, end - prefix.Length);
                string value = line[(end + 3)..];
                if (!IsName(name) || (name != sim && name != eq) ||
                    value.Length is < 1 or > 64 ||
                    value.Any(char.IsWhiteSpace) || !testResults.TryAdd(name, value))
                    throw new FormatException("unknown, duplicate or malformed test result");
                rawResults.Add(line.TrimStart());
            }
            ExternalMutationDisposition state = Classify(tags, testResults, sim, eq, pending);
            result.Add(new ExternalMutationLedgerEntry(
                id, commands[id - 1], state, tags.Contains("NON_EQUIVALENT"),
                Array.AsReadOnly(rawResults.ToArray()))
            {
                RawTags = Array.AsReadOnly(tokens)
            });
        }
        if (result.Count != commands.Length)
            throw new FormatException("missing mutation entries");
        return result;
    }

    private static ExternalMutationDisposition Classify(
        HashSet<string> tags, Dictionary<string, string> results, string sim, string eq, bool pending)
    {
        if (tags.Contains("no-tags") && tags.Count != 1)
            throw new FormatException("conflicting no-tags tag");
        if (pending || tags.Count == 0 || tags.Contains("no-tags"))
            return ExternalMutationDisposition.Untested;
        int classes = new[] { "COVERED", "UNCOVERED", "NOCHANGE",
            "EQGAP", "INVALID", "INCONCLUSIVE" }.Count(tags.Contains);
        if (classes != 1)
            throw new FormatException("contradictory classification");
        if (tags.Contains("INVALID"))
        {
            if (tags.Contains("NON_EQUIVALENT"))
                throw new FormatException("invalid/non-equivalent contradiction");
            return ExternalMutationDisposition.Invalid;
        }
        if (tags.Contains("INCONCLUSIVE"))
            return ExternalMutationDisposition.Inconclusive;
        if (!results.TryGetValue(sim, out string? simResult) ||
            !results.TryGetValue(eq, out string? eqResult))
            return ExternalMutationDisposition.Inconclusive;
        if (tags.Contains("EQGAP"))
            return simResult == "FAIL" && eqResult == "PASS"
                ? ExternalMutationDisposition.Inconclusive
                : throw new FormatException("EQGAP status contradiction");
        if (tags.Contains("NOCHANGE"))
        {
            if (tags.Contains("NON_EQUIVALENT") || simResult != "PASS" || eqResult != "PASS")
                throw new FormatException("NOCHANGE result contradiction");
            return ExternalMutationDisposition.Equivalent;
        }
        if (!tags.Contains("NON_EQUIVALENT") || eqResult != "FAIL")
            return ExternalMutationDisposition.Inconclusive;
        if (tags.Contains("COVERED") && simResult == "FAIL")
            return ExternalMutationDisposition.Killed;
        if (tags.Contains("UNCOVERED") && simResult == "PASS")
            return ExternalMutationDisposition.Survived;
        throw new FormatException("tag/result contradiction");
    }
}

/// <summary>Comparison is valid only for identical generated mutants and native-tool pins.</summary>
public sealed record McySensitivityComparison(
    ExternalMutationRunState State, decimal? BaselinePercent, decimal? WeakenedPercent,
    decimal? DeltaPercentagePoints, string Reason);

public static class McySensitivityComparer
{
    public static McySensitivityComparison Compare(
        ExternalMutationRequest baselinePins, ExternalMutationObservation baseline,
        ExternalMutationRequest weakenedPins, ExternalMutationObservation weakened)
    {
        ArgumentNullException.ThrowIfNull(baselinePins);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(weakenedPins);
        ArgumentNullException.ThrowIfNull(weakened);
        if (!IsConsistent(baselinePins, baseline) || !IsConsistent(weakenedPins, weakened))
            return Blocked("report/request identity, score or ledger counters are inconsistent");
        if (baselinePins.RtlSetDigest != weakenedPins.RtlSetDigest ||
            baselinePins.MutationPolicyDigest != weakenedPins.MutationPolicyDigest ||
            baselinePins.McySourceRevision != weakenedPins.McySourceRevision ||
            baselinePins.McyExecutableSha256 != weakenedPins.McyExecutableSha256 ||
            baselinePins.YosysExecutableSha256 != weakenedPins.YosysExecutableSha256 ||
            baselinePins.Seed != weakenedPins.Seed ||
            baselinePins.MutationSetDigest != weakenedPins.MutationSetDigest ||
            baselinePins.SimulationTestName != weakenedPins.SimulationTestName ||
            baselinePins.EquivalenceTestName != weakenedPins.EquivalenceTestName ||
            baseline.MutationLedgerDigest != weakened.MutationLedgerDigest ||
            baseline.ReportedNonEquivalentMutations != weakened.ReportedNonEquivalentMutations ||
            baseline.InvalidMutations != weakened.InvalidMutations ||
            baseline.EquivalentMutations != weakened.EquivalentMutations ||
            baselinePins.TestSuiteDigest == weakenedPins.TestSuiteDigest)
            return Blocked("incomparable RTL, policy, seed, tools, ledger or equivalence classification");
        if (!SameEligibleIdentities(baseline.RawLedger, weakened.RawLedger))
            return Blocked("per-mutation validity or equivalence changed");
        return new McySensitivityComparison(ExternalMutationRunState.Complete,
            baseline.SensitivityPercent, weakened.SensitivityPercent,
            weakened.SensitivityPercent - baseline.SensitivityPercent,
            "Advisory mutation sensitivity; not a functional correctness proof");
    }

    private static bool IsConsistent(
        ExternalMutationRequest request, ExternalMutationObservation report)
    {
        if (report.RunState != ExternalMutationRunState.Complete ||
            report.RawLedger is null || report.RawLedger.Count is < 1 or > 4096 ||
            report.MutationLedgerDigest != request.MutationSetDigest ||
            report.RawReportDigest != request.McyListDetailsDigest ||
            report.RequestIdentityDigest != McyReportImporter.RequestIdentity(request))
            return false;

        int killed = 0, survived = 0, equivalent = 0, invalid = 0;
        for (int i = 0; i < report.RawLedger.Count; i++)
        {
            ExternalMutationLedgerEntry? item = report.RawLedger[i];
            if (item is null || item.Id != i + 1 || string.IsNullOrWhiteSpace(item.RawCommand))
                return false;
            switch (item.Disposition)
            {
                case ExternalMutationDisposition.Killed: killed++; break;
                case ExternalMutationDisposition.Survived: survived++; break;
                case ExternalMutationDisposition.Equivalent: equivalent++; break;
                case ExternalMutationDisposition.Invalid: invalid++; break;
                default: return false;
            }
            if (item.ReportedNonEquivalent !=
                (item.Disposition is ExternalMutationDisposition.Killed or ExternalMutationDisposition.Survived))
                return false;
        }
        if (killed + survived == 0 ||
            report.TotalMutations != report.RawLedger.Count ||
            report.DetectedMutations != killed ||
            report.SurvivedMutations != survived ||
            report.InvalidMutations != invalid ||
            report.EquivalentMutations != equivalent ||
            report.InconclusiveMutations != 0 ||
            report.UntestedMutations != 0 ||
            report.ReportedNonEquivalentMutations != killed + survived ||
            report.SensitivityPercent != 100m * killed / (killed + survived) ||
            report.RawMutationLedgerText is null || report.RawListDetailsText is null)
            return false;

        // Re-derive classification from exact captured bytes with expected trusted pins.
        // The synthetic terminal facts here validate STRUCTURE ONLY, not a real tool run.
        ExternalMutationObservation replay = McyReportImporter.Import(request, new McyCampaignCapture
        {
            RtlSetDigest = request.RtlSetDigest,
            TestSuiteDigest = request.TestSuiteDigest,
            MutationPolicyDigest = request.MutationPolicyDigest,
            McySourceRevision = request.McySourceRevision ?? "",
            McyExecutableSha256 = request.McyExecutableSha256 ?? "",
            YosysExecutableSha256 = request.YosysExecutableSha256 ?? "",
            Seed = request.Seed ?? -1,
            ExpectedMutationCount = report.TotalMutations,
            MutationsText = report.RawMutationLedgerText,
            ListDetailsText = report.RawListDetailsText,
            RunFinished = true,
            ExitCode = 0,
            PendingTasks = 0,
            OutputTruncated = false
        });
        if (replay.RunState != ExternalMutationRunState.Complete ||
            replay.RawLedger.Count != report.RawLedger.Count ||
            replay.RequestIdentityDigest != report.RequestIdentityDigest ||
            replay.RawReportDigest != report.RawReportDigest)
            return false;
        for (int i = 0; i < report.RawLedger.Count; i++)
        {
            ExternalMutationLedgerEntry actual = report.RawLedger[i];
            ExternalMutationLedgerEntry expected = replay.RawLedger[i];
            if (actual.Id != expected.Id || actual.RawCommand != expected.RawCommand ||
                actual.Disposition != expected.Disposition ||
                actual.ReportedNonEquivalent != expected.ReportedNonEquivalent ||
                actual.RawTags is null || actual.RawResults is null ||
                !actual.RawTags.SequenceEqual(expected.RawTags) ||
                !actual.RawResults.SequenceEqual(expected.RawResults))
                return false;
        }
        return true;
    }

    private static bool SameEligibleIdentities(
        IReadOnlyList<ExternalMutationLedgerEntry> baseline,
        IReadOnlyList<ExternalMutationLedgerEntry> weakened)
    {
        if (baseline.Count != weakened.Count) return false;
        for (int i = 0; i < baseline.Count; i++)
        {
            ExternalMutationLedgerEntry a = baseline[i];
            ExternalMutationLedgerEntry b = weakened[i];
            if (a.Id != b.Id || a.RawCommand != b.RawCommand ||
                a.ReportedNonEquivalent != b.ReportedNonEquivalent ||
                Group(a.Disposition) != Group(b.Disposition))
                return false;
        }
        return true;
    }

    private static int Group(ExternalMutationDisposition disposition) => disposition switch
    {
        ExternalMutationDisposition.Killed or ExternalMutationDisposition.Survived => 1,
        ExternalMutationDisposition.Invalid => 2,
        ExternalMutationDisposition.Equivalent => 3,
        _ => 0
    };

    private static McySensitivityComparison Blocked(string reason) =>
        new(ExternalMutationRunState.Blocked, null, null, null, reason);
}
