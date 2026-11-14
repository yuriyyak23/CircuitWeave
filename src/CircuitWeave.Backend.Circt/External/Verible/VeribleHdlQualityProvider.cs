// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Backend.Circt.External.Verible;

/// <summary>
/// Per-file unpreprocessed style lint and stdout-only format proposals.
/// Verible is not a multi-file semantic oracle and has no authority to mutate RTL.
/// </summary>
public sealed class VeribleHdlQualityProvider(
    IHardwareToolBridge bridge, HdlToolPin lintTool, HdlToolPin? formatTool,
    bool explicitlyApproved) : IExternalHdlQualityProvider
{
    private const int OutputLimit = 262_144;
    private static readonly Regex DiagnosticLine = new(
        @"\A(?<path>.+):(?<line>[0-9]+):(?<column>[0-9]+): (?<message>.+)\z",
        RegexOptions.CultureInvariant);

    public async Task<HdlQualityObservation> InspectAsync(
        HdlQualityRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        HdlToolProtocol.RequireApproval(explicitlyApproved);
        if (request.PinnedInput is null || request.PinnedInput.SourceSetDigest != request.SourceSetDigest ||
            request.RulesetId is not ("none" or "default" or "all") ||
            request.RelativeSourcePaths is null ||
            request.RelativeSourcePaths.Count is < 1 or > 128 ||
            request.RelativeSourcePaths.Distinct(StringComparer.Ordinal).Count() !=
                request.RelativeSourcePaths.Count ||
            request.RequestFormattedOutput && formatTool is null)
            throw HdlSourceSnapshot.Refuse("CW-HDL-QUALITY", "Invalid quality context, ruleset or format pin.");
        string[] selected = request.RelativeSourcePaths.ToArray();
        HdlSourceSnapshot snapshot = HdlSourceSnapshot.Capture(request.PinnedInput);
        foreach (string? path in selected)
            if (!snapshot.Input.SourceFiles.Contains(path, StringComparer.Ordinal) ||
                !(path.EndsWith(".sv", StringComparison.Ordinal) ||
                  path.EndsWith(".v", StringComparison.Ordinal)))
                throw HdlSourceSnapshot.Refuse("CW-HDL-QUALITY", "Lint/format only pinned primary .sv/.v files.");

        await HdlToolProtocol.VersionAsync(bridge, lintTool, snapshot.Root, cancellationToken)
            .ConfigureAwait(false);
        snapshot.AssertUnchanged();
        List<HdlAnalysisDiagnostic> diagnostics = new List<HdlAnalysisDiagnostic>();
        List<string> lintDigests = new List<string>();
        bool lintHadFindings = false;
        foreach (string? path in selected)
        {
            // Verible works with individual unpreprocessed sources, not slang's elaborated design.
            string[] argv = new[]
            {
                "--ruleset=" + request.RulesetId, "--rules_config_search=false",
                "--autofix=no", "--check_syntax=true",
                "--lint_fatal=true", "--parse_fatal=true",
                "--show_diagnostic_context=false", snapshot.Absolute(path)
            };
            ToolInvocationResult result = await HdlToolProtocol.InvokeAsync(bridge, lintTool, argv,
                snapshot.Root, OutputLimit, cancellationToken).ConfigureAwait(false);
            snapshot.AssertUnchanged();
            IReadOnlyList<HdlAnalysisDiagnostic> parsed = ParseLintDiagnostics(snapshot,
                result.StandardError + (result.StandardOutput.Length > 0 ?
                    "\n" + result.StandardOutput : ""));
            diagnostics.AddRange(parsed);
            if (diagnostics.Count > 128 ||
                result.ExitCode != 0 && parsed.Count == 0 ||
                result.ExitCode == 0 && parsed.Count > 0)
                throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL",
                    "Verible exit status and diagnostic output disagree.");
            if (result.ExitCode != 0) lintHadFindings = true;
            if (result.Audit is not null) lintDigests.Add(result.Audit.InputSha256);
        }

        List<HdlFormatCandidate> candidates = new List<HdlFormatCandidate>();
        List<string> formatDigests = new List<string>();
        if (request.RequestFormattedOutput && !lintHadFindings)
        {
            HdlToolPin formatter = formatTool!;
            await HdlToolProtocol.VersionAsync(bridge, formatter, snapshot.Root, cancellationToken)
                .ConfigureAwait(false);
            snapshot.AssertUnchanged();
            foreach (string? path in selected)
            {
                // NEVER use --inplace, autofix, interactive patch modes or output_file.
                // Explicit false disables Verible formatter's error-masking default.
                ToolInvocationResult result = await HdlToolProtocol.InvokeAsync(bridge, formatter,
                    ["--failsafe_success=false", snapshot.Absolute(path)], snapshot.Root,
                    OutputLimit, cancellationToken).ConfigureAwait(false);
                snapshot.AssertUnchanged();
                if (result.ExitCode != 0 || result.StandardError.Length > 0 ||
                    result.StandardOutput.Length == 0)
                    throw HdlSourceSnapshot.Refuse("CW-HDL-FORMAT",
                        "Formatter failed or returned ambiguous/empty candidate.");
                string original = snapshot.HashOf(path);
                formatDigests.Add(result.Audit!.InputSha256);
                candidates.Add(new HdlFormatCandidate(path, original,
                    HdlSourceSnapshot.Sha256(result.StandardOutput), result.StandardOutput));
            }
        }
        string? candidateDigest = null;
        if (candidates.Count != 0)
        {
            StringBuilder evidence = new StringBuilder("cw-ext04-format-candidates/v2\n");
            evidence.Append(snapshot.Input.SourceSetDigest).Append('\n')
                .Append(formatTool!.ExecutableSha256).Append('\n');
            foreach (string digest in formatDigests) evidence.Append(digest).Append('\n');
            foreach (HdlFormatCandidate? c in candidates.OrderBy(c => c.RelativeSourcePath, StringComparer.Ordinal))
                evidence.Append(c.RelativeSourcePath).Append('\0')
                    .Append(c.OriginalSha256).Append('\0').Append(c.SuggestedSha256).Append('\n');
            candidateDigest = HdlSourceSnapshot.Sha256(evidence.ToString());
        }
        return new HdlQualityObservation(diagnostics,
            candidates.Select(c => "memory:" + c.RelativeSourcePath).ToArray(), candidateDigest)
        {
            Candidates = candidates,
            Completed = !lintHadFindings,
            SourceSetDigest = snapshot.Input.SourceSetDigest,
            LintInvocationDigest = lintDigests.Count == selected.Length ?
                HdlSourceSnapshot.Sha256(string.Join("\n", lintDigests)) : null,
            FormatInvocationDigest = formatDigests.Count != 0 && formatDigests.Count == selected.Length ?
                HdlSourceSnapshot.Sha256(string.Join("\n", formatDigests)) : null
        };
    }

    /// <summary>Official Verible line protocol FILE:LINE:COL: message [rule].</summary>
    public static IReadOnlyList<HdlAnalysisDiagnostic> ParseLintDiagnostics(
        HdlSourceSnapshot snapshot, string text)
    {
        if (text.Length > OutputLimit)
            throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Verible diagnostics oversized.");
        List<HdlAnalysisDiagnostic> list = new List<HdlAnalysisDiagnostic>();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            Match match = DiagnosticLine.Match(line);
            if (!match.Success || !int.TryParse(match.Groups["line"].Value, out int lineno) ||
                !int.TryParse(match.Groups["column"].Value, out int column) ||
                lineno <= 0 || column <= 0)
                throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Unrecognized Verible diagnostic.");
            string path = snapshot.NormalizeReportedFile(match.Groups["path"].Value);
            snapshot.RequireLocationInSource(path, lineno, column);
            string message = match.Groups["message"].Value;
            if (message.Length > 4096)
                throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Verible message too long.");
            bool syntax = message.StartsWith("syntax error", StringComparison.OrdinalIgnoreCase);
            int marker = message.LastIndexOf('[');
            string rule = marker >= 0 && message.EndsWith(']') ?
                message[(marker + 1)..^1] : "verible";
            if (rule.Length is < 1 or > 96)
                throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Invalid Verible rule identifier.");
            list.Add(new HdlAnalysisDiagnostic(rule, syntax ? "error" : "warning",
                message, path, lineno, column)
            {
                SourceSha256 = snapshot.HashOf(path)
            });
            if (list.Count > 128)
                throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Too many lint diagnostics.");
        }
        return list;
    }
}
