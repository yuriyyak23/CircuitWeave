using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization.Publishing;
using Policy = CircuitWeave.Cli.CSharpHlsRunPolicyReaderV1;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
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
            bool v3 = options.GetValueOrDefault("--run-policy-format") == "refusal-v3";
            if (v3 && !options.ContainsKey("--run-policy-session-sha256"))
                return PolicyRefusal(mode, "SessionPinRequired", "Refusal v3 requires an independent session pin.");
            StringComparer paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            if (!Path.IsPathFullyQualified(input) || !Path.IsPathFullyQualified(path) ||
                !paths.Equals(Path.GetFullPath(path), path) ||
                !paths.Equals(Path.GetFullPath(input), input) ||
                paths.Equals(path, input) ||
                !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null)
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Expected an absolute session and a new JSON result.");
            foreach (string? file in new[] { input, path })
                for (DirectoryInfo? parent = Directory.GetParent(file); parent is not null; parent = parent.Parent)
                    if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        return PolicyRefusal(mode, "InvalidPolicyRequest", "Unsafe policy directory.");
            if (!File.Exists(input) || File.GetAttributes(input).HasFlag(FileAttributes.ReparsePoint))
                return PolicyRefusal(mode, "InvalidPolicyRequest", "Missing or linked policy session.");
            byte[] bytes = await ReadRequestAsync(input, _token, 64 * 1024).ConfigureAwait(false);
            string? sessionPin = options.GetValueOrDefault("--run-policy-session-sha256");
            if (sessionPin is not null && !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(bytes), Convert.FromHexString(sessionPin)))
                return PolicyRefusal(mode, "SessionPinMismatch", "Session bytes differ from the host pin.");
            if (!Policy.TryReadSession(bytes, mode, out Policy.Session? session, out _) || session is null ||
                !Policy.MatchesRequest(session, request, snapshot, Policy.ProducerIdForPins(image, source), profile))
                return PolicyRefusal(mode, "SessionMismatch", "Session differs from the admitted request or producer.");
            List<Policy.PolicyEvidence> evidence = new List<Policy.PolicyEvidence>
            {
                new("request-sha256", Policy.DiagnosticReason.Integrity, Policy.CheckOutcome.Passed)
            };
            if (v3)
            {
                evidence.Add(new("typed-semantics", Policy.DiagnosticReason.Semantic, Policy.CheckOutcome.NotRun));
                evidence.Add(new("process-isolation", Policy.DiagnosticReason.Isolation, Policy.CheckOutcome.NotRun));
                evidence.Add(new("independent-provenance", Policy.DiagnosticReason.Provenance, Policy.CheckOutcome.NotRun));
            }
            Policy.PolicyDecision decision = Policy.Evaluate(Enum.Parse<Policy.ValidationMode>(mode), session, evidence);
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
            string reason = decision.RefusalReason ??
                throw new InvalidDataException("A refused policy must identify missing evidence.");
            byte[] result = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.csharp-hls-policy-refusal/v1",
                status = "Refused", code = "CWHLS2010", requestedMode = mode, effectiveMode = (string?)null,
                reasonCode = reason, runId = session.RunId, requestSha256 = request, snapshotSha256 = snapshot,
                producerId = session.ProducerId, semanticProfile = profile, policySha256 = decision.PolicySha256,
                checks = decision.Checks.Select(c => new { id = c.Id, reason = c.Reason.ToString(), outcome = c.Outcome.ToString() }),
                publication = "NotRun", verification = "NotRun"
            });
            if (v3)
            {
                // A refusal is a result, but never a publication or an execution receipt.
                byte[] refusalResult = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-policy-result/v1",
                    attemptSha256 = attemptDigest, policySha256 = decision.PolicySha256,
                    status = "Refused", code = "CWHLS2010", reasonCode = reason,
                    requestedMode = mode, effectiveMode = (string?)null,
                    publication = "NotRun", verification = "NotRun", manifestSha256 = (string?)null
                });
                result = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.csharp-hls-policy-refusal/v3",
                    status = "Refused", code = "CWHLS2010", requestedMode = mode, effectiveMode = (string?)null,
                    runId = session.RunId, sessionSha256 = sessionPin!.ToLowerInvariant(), attempt,
                    attemptSha256 = attemptDigest, requestSha256 = request, snapshotSha256 = snapshot,
                    producerId = session.ProducerId, semanticProfile = profile, policySha256 = decision.PolicySha256,
                    resultSha256 = Sha(refusalResult), canonicalResultBase64 = refusalResult,
                    independentReceipts = Array.Empty<string>(),
                    canonicalDecisionBase64 = Convert.ToBase64String(decision.CanonicalDecision),
                    decision = "Refused", reasonCode = reason,
                    checks = decision.Checks.Select(c => new { id = c.Id, reason = c.Reason.ToString(), outcome = c.Outcome.ToString() }),
                    stageResults = new[] { "Semantic", "Bir", "Architecture", "Schedule", "Hwir", "Rtl" }
                        .Select(id => new { id, outcome = "NotRun" }),
                    missingAuthorities = mode switch
                    {
                        "Prototype" => new[] { "ExecutionIsolationReceiptUnavailable" },
                        "Engineering" => new[] { "ExecutionIsolationReceiptUnavailable", "SessionLockUnavailable" },
                        _ => new[] { "ExecutionIsolationReceiptUnavailable", "SessionLockUnavailable", "IndependentQualificationEvidenceUnavailable" }
                    },
                    selection, publication = "NotRun", verification = "NotRun",
                    publicationSha256 = (string?)null, manifestSha256 = (string?)null, receiptSha256 = (string?)null
                });
            }
            else if (sessionPin is not null)
            {
                using JsonDocument refusal = JsonDocument.Parse(result);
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
            using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite,
                PublicationFileIdentity.WriterShare);
            FileStream? witness = null;
            bool owned = true;
            try
            {
                await stream.WriteAsync(result, _token).ConfigureAwait(false);
                stream.Flush(true);
                witness = PublicationFileIdentity.RetainForMove(stream);
                PublicationFileIdentity.RequireProposal(witness, temporary, result, _token);
                try { File.Move(temporary, path, overwrite: false); }
                catch (IOException) when (witness is not null)
                {
                    // Only the original file at the destination can confirm a lost acknowledgement.
                }
                PublicationFileIdentity.RequireProposal(witness, path, result, _token);
                owned = false;
            }
            finally
            {
                try { if (owned) PublicationFileIdentity.TryRemoveProposal(stream, witness, temporary); }
                finally { witness?.Dispose(); }
            }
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
