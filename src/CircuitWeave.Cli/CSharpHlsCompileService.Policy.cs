using System.Text.Json;
using CircuitWeave.Orchestration;
using Policy = CircuitWeave.Cli.CSharpHlsRunPolicyReaderV1;

namespace CircuitWeave.Cli;

internal sealed partial class CSharpHlsCompileService
{
    private static CSharpHlsCompileResponse PolicyRefusal(string? mode, string reasonCode, string message) =>
        new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
        {
            status = "Refused", code = "CWHLS2010", requestedMode = mode, effectiveMode = (string?)null,
            reasonCode, publication = "NotRun", verification = "NotRun", message
        }), true);

    // Session v1 cannot attest an execution. Persist only a separate refusal document.
    private async Task<CSharpHlsCompileResponse> RefuseUnestablishedPolicyAsync(
        IReadOnlyDictionary<string, string> options, string request, string snapshot,
        string image, string source, string profile)
    {
        string mode = options["--validation-mode"];
        string path = options["--run-policy-result"];
        string input = options["--run-policy-session"];
        try
        {
            if (!Path.IsPathFullyQualified(input) || !Path.IsPathFullyQualified(path) ||
                Path.GetFullPath(path) != path || Path.GetFullPath(input) != input ||
                !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(path) || Directory.Exists(path))
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Expected an absolute session and a new JSON result.");
            foreach (var file in new[] { input, path })
                for (var parent = Directory.GetParent(file); parent is not null; parent = parent.Parent)
                    if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        return PolicyRefusal(mode, "InvalidPolicyRequest", "Unsafe policy directory.");
            if (File.GetAttributes(input).HasFlag(FileAttributes.ReparsePoint))
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Linked policy session.");
            byte[] bytes = await ReadRequestAsync(input, _token, 64 * 1024).ConfigureAwait(false);
            if (!Policy.TryReadSession(bytes, mode, out var session, out _) || session is null ||
                !Policy.MatchesRequest(session, request, snapshot, Policy.ProducerIdForPins(image, source), profile))
                return PolicyRefusal(mode, "SessionMismatch", "Session differs from the admitted request or producer.");
            var decision = Policy.Evaluate(Enum.Parse<Policy.ValidationMode>(mode), session, []);
            string reason = mode switch
            {
                "Prototype" => "ExecutionIsolationReceiptUnavailable",
                "Engineering" => "SessionLockUnavailable",
                _ => "IndependentQualificationEvidenceUnavailable"
            };
            byte[] result = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.csharp-hls-policy-refusal/v1",
                status = "Refused", code = "CWHLS2010", requestedMode = mode, effectiveMode = (string?)null,
                reasonCode = reason, runId = session.RunId, requestSha256 = request, snapshotSha256 = snapshot,
                producerId = session.ProducerId, semanticProfile = profile, policySha256 = decision.PolicySha256,
                checks = decision.Checks.Select(c => new { id = c.Id, reason = c.Reason.ToString(), outcome = c.Outcome.ToString() }),
                publication = "NotRun", verification = "NotRun"
            });
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool owned = false;
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    await stream.WriteAsync(result, _token).ConfigureAwait(false);
                    stream.Flush(true);
                }
                _token.ThrowIfCancellationRequested();
                File.Move(temporary, path, overwrite: false);
                owned = false;
            }
            finally { if (owned) File.Delete(temporary); }
            return new(CompilerOutcome.Refused, System.Text.Encoding.UTF8.GetString(result), true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or NotSupportedException)
        {
            return PolicyRefusal(mode, "PolicyIoRefused", "Could not bind the session or publish the refusal.");
        }
    }
}
