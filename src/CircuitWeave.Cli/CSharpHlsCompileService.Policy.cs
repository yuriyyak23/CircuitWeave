using System.Security.Cryptography;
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
            _token.ThrowIfCancellationRequested();
            var paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            if (!Path.IsPathFullyQualified(input) || !Path.IsPathFullyQualified(path) ||
                !paths.Equals(Path.GetFullPath(path), path) ||
                !paths.Equals(Path.GetFullPath(input), input) ||
                paths.Equals(path, input) ||
                !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null)
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Expected an absolute session and a new JSON result.");
            foreach (var file in new[] { input, path })
                for (var parent = Directory.GetParent(file); parent is not null; parent = parent.Parent)
                    if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        return PolicyRefusal(mode, "InvalidPolicyRequest", "Unsafe policy directory.");
            if (!File.Exists(input) || File.GetAttributes(input).HasFlag(FileAttributes.ReparsePoint))
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Missing or linked policy session.");
            byte[] bytes = await ReadRequestAsync(input, _token, 64 * 1024).ConfigureAwait(false);
            string? sessionPin = options.GetValueOrDefault("--run-policy-session-sha256");
            if (sessionPin is not null && !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(bytes), Convert.FromHexString(sessionPin)))
                return PolicyRefusal(mode, "SessionPinMismatch", "Session bytes differ from the host pin.");
            if (!Policy.TryReadSession(bytes, mode, out var session, out _) || session is null ||
                !Policy.MatchesRequest(session, request, snapshot, Policy.ProducerIdForPins(image, source), profile))
                return PolicyRefusal(mode, "SessionMismatch", "Session differs from the admitted request or producer.");
            var decision = Policy.Evaluate(Enum.Parse<Policy.ValidationMode>(mode), session,
                [new("request-sha256", Policy.DiagnosticReason.Integrity, Policy.CheckOutcome.Passed)]);
            // A v1 runId names the request, not a unique launch. A pinned session opts
            // into an attempt-specific refusal only. No executor receipt is implied.
            Guid attempt = Guid.NewGuid();
            var selection = new
            {
                architecture = options.GetValueOrDefault("--architecture", "fixed"),
                unit = options.GetValueOrDefault("--architecture-unit"),
                temporalUnit = options.GetValueOrDefault("--temporal-unit"),
                operatorBudget = options.GetValueOrDefault("--ram-operator-budget"),
                maximumEdges = options.GetValueOrDefault("--ram-max-edges"),
                maximumII = options.GetValueOrDefault("--ram-max-ii"),
                resume = options.GetValueOrDefault("--resume-stage"),
                resumeSchedule = options.GetValueOrDefault("--resume-schedule"),
                forwarding = options.GetValueOrDefault("--compare-forwarding"),
                packedState = options.GetValueOrDefault("--packed-state-sha256"),
                prototypeProfile = options.GetValueOrDefault("--prototype-rtl-profile-sha256"),
                prototypeRun = options.GetValueOrDefault("--prototype-rtl-run-id"),
                schedule = options.GetValueOrDefault("--schedule-sha256"),
                format = options.GetValueOrDefault("--result-format"),
                terminal = options.GetValueOrDefault("--stop-after")
            };
            if (decision.CandidatePermitted || decision.EffectiveMode is not null ||
                decision.RequestedMode.ToString() != mode || decision.RunId != session.RunId ||
                decision.SnapshotSha256 != snapshot)
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Unexpected policy decision for an unestablished execution.");
            if (sessionPin is not null && (string.IsNullOrWhiteSpace(selection.architecture) ||
                JsonSerializer.SerializeToElement(selection).EnumerateObject().Any(field =>
                    field.Value.ValueKind == JsonValueKind.String && field.Value.GetString()!.Length > 32768)))
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Policy selection exceeds the host contract.");
            string? attemptDigest = sessionPin is null ? null :
                Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-policy-attempt/v1", attempt,
                    sessionSha256 = sessionPin.ToLowerInvariant(), policySha256 = decision.PolicySha256,
                    requestSha256 = request, snapshotSha256 = snapshot, selection
                })));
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
            if (sessionPin is not null)
            {
                using var refusal = JsonDocument.Parse(result);
                result = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-policy-refusal/v2", attempt,
                    sessionSha256 = sessionPin.ToLowerInvariant(), attemptSha256 = attemptDigest,
                    selection, refusal = refusal.RootElement
                });
            }
            if (result.Length > 64 * 1024)
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Policy refusal exceeds the wire budget.");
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
            _token.ThrowIfCancellationRequested();
            return PolicyRefusal(mode, "PolicyIoRefused", "Could not bind the session or publish the refusal.");
        }
    }
}
