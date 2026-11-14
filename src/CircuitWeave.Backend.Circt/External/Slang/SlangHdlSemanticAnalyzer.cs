// SPDX-License-Identifier: MIT
using System.Text.Json;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Backend.Circt.External.Slang;

/// <summary>
/// Pinned slang CLI: full elaboration of ordered sources, including macro/generate,
/// with JSON diagnostics only. Not a SystemVerilog import or a verification oracle.
/// </summary>
public sealed class SlangHdlSemanticAnalyzer(
    IHardwareToolBridge bridge, HdlToolPin tool, bool explicitlyApproved)
    : IExternalHdlSemanticAnalyzer
{
    private const int OutputLimit = 262_144;

    public async Task<HdlAnalysisObservation> AnalyzeAsync(
        HdlAnalysisInput input, CancellationToken cancellationToken)
    {
        HdlToolProtocol.RequireApproval(explicitlyApproved);
        HdlSourceSnapshot snapshot = HdlSourceSnapshot.Capture(input);
        cancellationToken.ThrowIfCancellationRequested();
        await HdlToolProtocol.VersionAsync(bridge, tool, snapshot.Root, cancellationToken)
            .ConfigureAwait(false);
        snapshot.AssertUnchanged();

        // All supported flags come from upstream sv-lang command-line reference.
        // --diag-json - writes a JSON array of diagnostics to stdout, not an AST.
        List<string> argv = new List<string>
        {
            "--quiet", "--std", "1800-2017", "--single-unit", "--disable-local-includes",
            "--max-include-depth", "16", "--max-hierarchy-depth", "32",
            "--max-generate-steps", "10000", "--error-limit", "64",
            "--diag-abs-paths", "--diag-column-unit", "byte",
            "--diag-json", "-", "--top", snapshot.Input.TopModule
        };
        foreach (string root in snapshot.Input.IncludeRoots)
        {
            argv.Add("-I");
            argv.Add(snapshot.Absolute(root));
        }
        foreach (KeyValuePair<string, string> define in snapshot.Input.Defines.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            argv.Add("-D");
            argv.Add(define.Key + "=" + define.Value);
        }
        foreach (string path in snapshot.Input.SourceFiles)
            argv.Add(snapshot.Absolute(path));
        ToolInvocationResult result = await HdlToolProtocol.InvokeAsync(bridge, tool, argv, snapshot.Root,
            OutputLimit, cancellationToken).ConfigureAwait(false);
        snapshot.AssertUnchanged();

        IReadOnlyList<HdlAnalysisDiagnostic> diagnostics = ParseDiagnostics(snapshot, result.StandardOutput);
        bool hasError = diagnostics.Any(d => d.Severity is "error" or "fatal");
        if (result.ExitCode != 0 && !hasError || result.ExitCode == 0 && hasError)
            throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL",
                "Slang exit status and machine-readable diagnostics disagree.");
        return new HdlAnalysisObservation(diagnostics, null, result.Audit?.InputSha256)
        {
            Completed = result.ExitCode == 0,
            ExitCode = result.ExitCode,
            SourceSetDigest = snapshot.Input.SourceSetDigest,
            ExecutableSha256 = result.ExecutableSha256
        };
    }

    /// <summary>Strict slang JsonDiagnosticClient array protocol (not shader-slang).</summary>
    public static IReadOnlyList<HdlAnalysisDiagnostic> ParseDiagnostics(
        HdlSourceSnapshot snapshot, string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > OutputLimit)
            throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Missing or oversized slang JSON.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 24, AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            if (doc.RootElement.ValueKind != JsonValueKind.Array ||
                doc.RootElement.GetArrayLength() > 128)
                throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Expected bounded JSON diagnostics array.");
            List<HdlAnalysisDiagnostic> diagnostics = new List<HdlAnalysisDiagnostic>();
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("severity", out JsonElement severityElement) ||
                    !item.TryGetProperty("message", out JsonElement messageElement) ||
                    !item.TryGetProperty("code", out JsonElement codeElement))
                    throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Missing slang diagnostic fields.");
                string? severity = severityElement.GetString();
                string? code = codeElement.GetString();
                string? message = messageElement.GetString();
                if (severity is not ("error" or "warning" or "fatal" or "note") ||
                    string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(message) ||
                    code.Length > 96 || message.Length > 4096)
                    throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Unsupported diagnostic field.");
                string? location = null;
                if (item.TryGetProperty("location", out JsonElement locElement))
                {
                    if (locElement.ValueKind != JsonValueKind.String)
                        throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Invalid location type.");
                    location = locElement.GetString();
                }
                (string? file, int? line, int? col) = HdlToolProtocol.Location(snapshot, location);
                diagnostics.Add(new HdlAnalysisDiagnostic(code, severity, message, file, line, col)
                {
                    SourceSha256 = file is null ? null : snapshot.HashOf(file)
                });
            }
            return diagnostics;
        }
        catch (JsonException)
        {
            throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Malformed slang diagnostics JSON.");
        }
        catch (InvalidOperationException ex) when (ex is not HdlAnalysisRefusalException)
        {
            throw HdlSourceSnapshot.Refuse("CW-HDL-PROTOCOL", "Wrong slang diagnostics JSON type.");
        }
    }
}
