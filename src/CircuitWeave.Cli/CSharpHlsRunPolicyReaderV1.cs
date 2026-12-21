using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static class CSharpHlsRunPolicyReaderV1
{
    internal enum ValidationMode { Prototype, Engineering, Qualification }
    internal enum PolicyRefusal
    {
        InvalidRequestedMode,
        InvalidSessionEnvelope,
        SessionModeMismatch,
        InvalidResultEnvelope,
        ResultSessionMismatch,
        EffectiveModeMismatch,
        AdmissionPromotion
    }

    internal enum DiagnosticReason
    {
        RequiredInput,
        Semantic,
        Integrity,
        Schema,
        Isolation,
        Provenance,
        Qualification
    }

    internal enum CheckOutcome { Passed, Warning, Refused, NotRun }
    internal enum StageOutcome { NotRun, Passed, Refused, Failed, Cancelled, Timeout }
    private const string Schema = "circuitweave.csharp-hls-run-policy/v1";
    private const int MaximumBytes = 64 * 1024;
    private const int MaximumStringLength = 256;
    private const int MaximumRows = 128;
    private static readonly HashSet<string> Modes = ["Prototype", "Engineering", "Qualification"];
    private static readonly HashSet<string> Reasons =
        ["RequiredInput", "Semantic", "Integrity", "Schema", "Isolation", "Provenance", "Qualification"];
    private static readonly HashSet<string> CheckOutcomes = ["Passed", "Warning", "Refused", "NotRun"];
    private static readonly HashSet<string> StageOutcomes = ["NotRun", "Passed", "Refused", "Failed", "Cancelled", "Timeout"];

    internal static string RunIdForRequest(string requestSha256)
    {
        if (!Sha256(requestSha256)) throw new ArgumentException("Request SHA-256 is required.", nameof(requestSha256));
        return "csharp-hls-produce-v1-" + requestSha256;
    }

    internal static string ProducerIdForPins(string producerImageSha256, string producerSourceSnapshotSha256)
    {
        if (!Sha256(producerImageSha256) || !Sha256(producerSourceSnapshotSha256))
            throw new ArgumentException("Producer image and source snapshot SHA-256 pins are required.");
        return "csharp-hls-produce-v1:" + producerImageSha256 + ":" + producerSourceSnapshotSha256;
    }

    internal static bool MatchesRequest(Session session, string requestSha256, string snapshotSha256,
        string producerId, string semanticProfile) =>
        session.RunId == RunIdForRequest(requestSha256) &&
        session.SnapshotSha256 == snapshotSha256 &&
        session.ProducerId == producerId &&
        session.SemanticProfile == semanticProfile;

    internal sealed record Session(string RunId, string RequestedMode, string SnapshotSha256,
        string ProducerId, string SemanticProfile);

    internal sealed record Result(Session Session, string EffectiveMode, string Disposition,
        IReadOnlyList<(string Id, DiagnosticReason Reason, CheckOutcome Outcome)> Checks,
        IReadOnlyList<(string Id, StageOutcome Outcome)> Stages);

    internal sealed record Resolution(ValidationMode RequestedMode, ValidationMode EffectiveMode,
        Session Session, Result Result);

    // Evidence is supplied by the stage that performed the check. A missing check
    // is never interpreted as a successful check.
    internal sealed record PolicyEvidence(string Id, DiagnosticReason Reason, CheckOutcome Outcome);
    internal sealed class PolicyDecision(ValidationMode requestedMode, Session session, bool candidatePermitted,
        PolicyEvidence[] checks, byte[] canonical)
    {
        private readonly byte[] canonicalDecision = canonical;
        internal ValidationMode RequestedMode { get; } = requestedMode;
        internal ValidationMode? EffectiveMode { get; } = candidatePermitted ? requestedMode : null;
        internal Session Session { get; } = session;
        internal string RunId => Session.RunId;
        internal string SnapshotSha256 => Session.SnapshotSha256;
        internal string PolicySha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(canonical));
        internal bool CandidatePermitted { get; } = candidatePermitted;
        internal IReadOnlyList<PolicyEvidence> Checks { get; } = Array.AsReadOnly(checks);
        internal ReadOnlySpan<byte> CanonicalDecision => canonicalDecision;
        // Only stage evidence participates here. A syntactically valid
        // diagnostic envelope is never an execution or publication grant.
        internal string? RefusalReason => CandidatePermitted ? null :
            Missing("independent-qualification") ? "IndependentQualificationEvidenceUnavailable" :
            Missing("engineering-session-lock") ? "SessionLockUnavailable" :
            Missing("isolation") ? "ExecutionIsolationReceiptUnavailable" :
            Missing("independent-provenance") ? "IndependentProvenanceEvidenceUnavailable" :
            "RequiredEvidenceUnavailable";

        private bool Missing(string id) =>
            Checks.Any(check => check.Id == id && check.Outcome != CheckOutcome.Passed);
    }

    private static DiagnosticReason? ExpectedReason(string id) => id switch
    {
        "compile-inputs" => DiagnosticReason.RequiredInput,
        "byte-identity" or "request-sha256" => DiagnosticReason.Integrity,
        "isolation" or "process-isolation" => DiagnosticReason.Isolation,
        "typed-semantics" or "root-ownership" or "hwir-legality" => DiagnosticReason.Semantic,
        "engineering-session-lock" or "independent-provenance" => DiagnosticReason.Provenance,
        "independent-qualification" or "qualification" => DiagnosticReason.Qualification,
        _ => null
    };

    internal static PolicyDecision Evaluate(ValidationMode mode, Session session,
        IReadOnlyList<PolicyEvidence> evidence)
    {
        if (!Enum.IsDefined(mode) || session.RequestedMode != mode.ToString() ||
            !Sha256(session.SnapshotSha256) || string.IsNullOrWhiteSpace(session.RunId) ||
            string.IsNullOrWhiteSpace(session.ProducerId) || string.IsNullOrWhiteSpace(session.SemanticProfile))
            throw new InvalidDataException("Invalid policy session.");
        string[] required = ["compile-inputs", "byte-identity", "isolation", "root-ownership", "hwir-legality"];
        if (mode != ValidationMode.Prototype) required = [.. required, "engineering-session-lock"];
        if (mode == ValidationMode.Qualification) required = [.. required, "independent-qualification"];
        if (evidence.Count > MaximumRows || evidence.Any(x => x is null ||
                string.IsNullOrWhiteSpace(x.Id) || x.Id.Length > MaximumStringLength ||
                !Enum.IsDefined(x.Reason) || !Enum.IsDefined(x.Outcome)) ||
            evidence.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != evidence.Count)
            throw new InvalidDataException("Invalid policy evidence.");
        Dictionary<string, PolicyEvidence> supplied = evidence.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (string id in required)
            supplied.TryAdd(id, new(id, ExpectedReason(id) ??
                throw new InvalidDataException("Unregistered mandatory check."), CheckOutcome.NotRun));
        if (supplied.Count > MaximumRows) throw new InvalidDataException("Too many policy checks.");
        PolicyEvidence[] ordered = supplied.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        // Check the identity and reason of every supplied observation before it
        // contributes to a decision, including optional observations.
        if (ordered.Any(x => x.Reason != ExpectedReason(x.Id)))
            throw new InvalidDataException("Policy evidence reason differs from the registered check.");
        bool permitted = required.All(id => ordered.Any(x => x.Id == id &&
                x.Reason == ExpectedReason(id) && x.Outcome == CheckOutcome.Passed)) &&
            ordered.All(x => x.Outcome == CheckOutcome.Passed ||
                mode == ValidationMode.Prototype && x.Outcome == CheckOutcome.Warning &&
                x.Reason is DiagnosticReason.Provenance or DiagnosticReason.Qualification);
        // Canonical JSON array order and fixed property order define this local digest.
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-policy-decision/v1",
            mode = mode.ToString(),
            session.RunId,
            session.SnapshotSha256,
            session.ProducerId,
            session.SemanticProfile,
            required = required.Order(StringComparer.Ordinal).ToArray(),
            checks = ordered.Select(x => new { x.Id, reason = x.Reason.ToString(), outcome = x.Outcome.ToString() }).ToArray()
        });
        return new(mode, session, permitted, ordered, canonical);
    }

    /// <summary>
    /// Resolves the versioned policy pair against an explicit caller request. This is a
    /// reader-only boundary: it does not select a mode for legacy commands or activate a host route.
    /// </summary>
    public static bool TryResolve(ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes,
        ValidationMode requestedMode, out Resolution? resolution, out PolicyRefusal? refusal)
    {
        resolution = null;
        refusal = null;
        if (!Enum.IsDefined(requestedMode))
            return Refuse(PolicyRefusal.InvalidRequestedMode, out refusal);

        string mode = requestedMode.ToString();
        if (!TryReadSession(sessionBytes, mode, out Session? session, out string? sessionError))
        {
            PolicyRefusal reason = sessionError == "invalid session or mode mismatch"
                ? (HasRequestedMode(sessionBytes, out string? suppliedMode) && suppliedMode != mode
                    ? PolicyRefusal.SessionModeMismatch
                    : PolicyRefusal.InvalidSessionEnvelope)
                : PolicyRefusal.InvalidSessionEnvelope;
            return Refuse(reason, out refusal);
        }

        if (!TryReadResult(resultBytes, session!, out Result? result, out string? resultError))
        {
            PolicyRefusal reason = ResultRefusal(resultBytes, session!, resultError);
            return Refuse(reason, out refusal);
        }

        if (!Enum.TryParse(result!.EffectiveMode, ignoreCase: false, out ValidationMode effective) ||
            !Enum.IsDefined(effective))
            return Refuse(PolicyRefusal.EffectiveModeMismatch, out refusal);
        resolution = new(requestedMode, effective, session!, result!);
        return true;
    }

    /// <summary>Resolves policy and binds the pair to the exact request, frozen snapshot, producer and semantic profile.</summary>
    public static bool TryResolveBound(ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes,
        ValidationMode requestedMode, string requestSha256, string snapshotSha256,
        string producerId, string semanticProfile, out Resolution? resolution, out PolicyRefusal? refusal)
    {
        resolution = null;
        refusal = null;
        if (!Sha256(requestSha256) || !Sha256(snapshotSha256) ||
            !TryResolve(sessionBytes, resultBytes, requestedMode, out resolution, out refusal))
        {
            resolution = null;
            refusal ??= PolicyRefusal.InvalidSessionEnvelope;
            return false;
        }
        if (!MatchesRequest(resolution!.Session, requestSha256, snapshotSha256, producerId, semanticProfile))
        {
            resolution = null;
            refusal = PolicyRefusal.ResultSessionMismatch;
            return false;
        }
        // Binding diagnostics cannot establish execution or authorize publication.
        // Missing mandatory checks and failed stages remain visible to the caller.
        if (resolution.Result.Checks.All(check => ExpectedReason(check.Id) == check.Reason))
            return true;
        resolution = null;
        refusal = PolicyRefusal.InvalidResultEnvelope;
        return false;
    }

    private static PolicyRefusal ResultRefusal(ReadOnlySpan<byte> bytes, Session expected, string? error)
    {
        if (error == "invalid result, session mismatch, or attempted admission")
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(bytes.ToArray());
                JsonElement root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object && !HasDuplicate(root))
                {
                    if (root.TryGetProperty("effectiveMode", out JsonElement effective) &&
                        effective.ValueKind == JsonValueKind.String && effective.GetString() != expected.RequestedMode)
                        return PolicyRefusal.EffectiveModeMismatch;
                    if (root.TryGetProperty("disposition", out JsonElement disposition) &&
                        disposition.ValueKind == JsonValueKind.String && disposition.GetString() != "CandidateOnly")
                        return PolicyRefusal.AdmissionPromotion;
                    if (DifferentString(root, "runId", expected.RunId) ||
                        DifferentString(root, "requestedMode", expected.RequestedMode) ||
                        DifferentString(root, "snapshotSha256", expected.SnapshotSha256) ||
                        DifferentString(root, "producerId", expected.ProducerId) ||
                        DifferentString(root, "semanticProfile", expected.SemanticProfile))
                        return PolicyRefusal.ResultSessionMismatch;
                }
            }
            catch (JsonException) { }
        }
        return PolicyRefusal.InvalidResultEnvelope;
    }

    private static bool DifferentString(JsonElement value, string name, string expected) =>
        value.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.String &&
        property.GetString() != expected;

    private static bool HasRequestedMode(ReadOnlySpan<byte> bytes, out string? mode)
    {
        mode = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.ToArray());
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("requestedMode", out JsonElement value) &&
                value.ValueKind == JsonValueKind.String)
            {
                mode = value.GetString();
                return true;
            }
        }
        catch (JsonException) { }
        return false;
    }

    private static bool Refuse(PolicyRefusal reason, out PolicyRefusal? refusal)
    {
        refusal = reason;
        return false;
    }

    public static bool TryReadSession(ReadOnlySpan<byte> bytes, string callerMode,
        out Session? session, out string? error)
    {
        session = null;
        error = null;
        if (!Modes.Contains(callerMode)) return Refuse("unknown caller mode", out error);
        if (!TryParse(bytes, out JsonDocument? document, out error)) return false;
        using (document!)
        {
            JsonElement root = document!.RootElement;
            if (!Exact(root, "schemaVersion", "runId", "requestedMode", "snapshotSha256", "producerId", "semanticProfile") ||
                !String(root, "schemaVersion", out string schema) || schema != Schema ||
                !String(root, "requestedMode", out string mode) || !Modes.Contains(mode) || mode != callerMode ||
                !String(root, "snapshotSha256", out string digest) || !Sha256(digest) ||
                !String(root, "runId", out string run) || !String(root, "producerId", out string producer) ||
                !String(root, "semanticProfile", out string profile))
                return Refuse("invalid session or mode mismatch", out error);
            session = new(run, mode, digest, producer, profile);
            return true;
        }
    }

    public static bool TryReadResult(ReadOnlySpan<byte> bytes, Session expected,
        out Result? result, out string? error)
    {
        result = null;
        error = null;
        if (!TryParse(bytes, out JsonDocument? document, out error)) return false;
        using (document!)
        {
            JsonElement root = document!.RootElement;
            if (!Exact(root, "schemaVersion", "runId", "requestedMode", "effectiveMode", "snapshotSha256",
                    "producerId", "semanticProfile", "disposition", "checks", "stageResults") ||
                !String(root, "schemaVersion", out string schema) || schema != Schema ||
                !String(root, "runId", out string run) || !String(root, "requestedMode", out string requested) ||
                !String(root, "effectiveMode", out string effective) || !String(root, "snapshotSha256", out string digest) ||
                !String(root, "producerId", out string producer) || !String(root, "semanticProfile", out string profile) ||
                !String(root, "disposition", out string disposition) || disposition != "CandidateOnly" ||
                !Modes.Contains(requested) || !Sha256(digest) || effective != expected.RequestedMode ||
                new Session(run, requested, digest, producer, profile) != expected ||
                !Checks(root.GetProperty("checks"), effective, out IReadOnlyList<(string Id, DiagnosticReason Reason, CheckOutcome Outcome)>? checks) ||
                !Stages(root.GetProperty("stageResults"), out IReadOnlyList<(string Id, StageOutcome Outcome)>? stages))
                return Refuse("invalid result, session mismatch, or attempted admission", out error);
            result = new(expected, effective, disposition, checks, stages);
            return true;
        }
    }

    /// <summary>Creates a closed v1 result envelope and validates it against its session before publication.</summary>
    public static byte[] CreateResultBytes(Session session, IReadOnlyList<(string Id, DiagnosticReason Reason, CheckOutcome Outcome)> checks,
        IReadOnlyList<(string Id, StageOutcome Outcome)> stages)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(stages);
        if (checks.Count > MaximumRows || stages.Count > MaximumRows ||
            stages.Any(stage => stage.Id is not { Length: > 0 and <= MaximumStringLength }) ||
            checks.Any(check => ExpectedReason(check.Id) != check.Reason))
            throw new InvalidDataException("Invalid check registration or result size.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = Schema,
            runId = session.RunId,
            requestedMode = session.RequestedMode,
            effectiveMode = session.RequestedMode,
            snapshotSha256 = session.SnapshotSha256,
            producerId = session.ProducerId,
            semanticProfile = session.SemanticProfile,
            disposition = "CandidateOnly",
            checks = checks.Select(x => new { id = x.Id, reason = x.Reason.ToString(), outcome = x.Outcome.ToString() }).ToArray(),
            stageResults = stages.Select(x => new { id = x.Id, outcome = x.Outcome.ToString() }).ToArray()
        });
        if (!TryReadResult(bytes, session, out _, out _))
            throw new InvalidDataException("Generated run-policy result does not satisfy its closed v1 contract.");
        return bytes;
    }

    private static bool TryParse(ReadOnlySpan<byte> bytes, out JsonDocument? document, out string? error)
    {
        document = null;
        error = null;
        if (bytes.Length is 0 or > MaximumBytes) return Refuse("payload size is invalid", out error);
        try { document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow }); }
        catch (JsonException) { return Refuse("malformed JSON", out error); }
        if (HasDuplicate(document.RootElement)) { document.Dispose(); document = null; return Refuse("duplicate JSON member", out error); }
        return true;
    }

    private static bool HasDuplicate(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject()) if (!names.Add(property.Name) || HasDuplicate(property.Value)) return true;
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) if (HasDuplicate(item)) return true;
        return false;
    }

    private static bool Exact(JsonElement value, params string[] names) => value.ValueKind == JsonValueKind.Object &&
        value.EnumerateObject().Count() == names.Length && names.All(name => value.TryGetProperty(name, out _));

    private static bool String(JsonElement value, string name, out string text)
    {
        text = string.Empty;
        if (!value.TryGetProperty(name, out JsonElement property) || property.ValueKind != JsonValueKind.String) return false;
        text = property.GetString()!;
        return text.Length > 0 && text.Length <= MaximumStringLength && text.Trim() == text;
    }

    private static bool Sha256(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool Checks(JsonElement value, string mode, out IReadOnlyList<(string Id, DiagnosticReason Reason, CheckOutcome Outcome)> checks)
    {
        checks = [];
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumRows) return false;
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        List<(string, DiagnosticReason, CheckOutcome)> rows = new List<(string, DiagnosticReason, CheckOutcome)>();
        foreach (JsonElement row in value.EnumerateArray())
        {
            if (!Exact(row, "id", "reason", "outcome") || !String(row, "id", out string id) || !ids.Add(id) ||
                !String(row, "reason", out string reason) || !Reasons.Contains(reason) || !Enum.TryParse(reason, ignoreCase: false, out DiagnosticReason typedReason) || !Enum.IsDefined(typedReason) ||
                !String(row, "outcome", out string outcome) || !CheckOutcomes.Contains(outcome) || !Enum.TryParse(outcome, ignoreCase: false, out CheckOutcome typedOutcome) || !Enum.IsDefined(typedOutcome) ||
                outcome == "Warning" && (!new[] { "Provenance", "Qualification" }.Contains(reason) || mode == "Qualification")) return false;
            rows.Add((id, typedReason, typedOutcome));
        }
        checks = rows;
        return true;
    }

    private static bool Stages(JsonElement value, out IReadOnlyList<(string Id, StageOutcome Outcome)> stages)
    {
        stages = [];
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumRows) return false;
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        List<(string, StageOutcome)> rows = new List<(string, StageOutcome)>();
        foreach (JsonElement row in value.EnumerateArray())
        {
            if (!Exact(row, "id", "outcome") || !String(row, "id", out string id) || !ids.Add(id) ||
                !String(row, "outcome", out string outcome) || !StageOutcomes.Contains(outcome) || !Enum.TryParse(outcome, ignoreCase: false, out StageOutcome typedOutcome) || !Enum.IsDefined(typedOutcome)) return false;
            rows.Add((id, typedOutcome));
        }
        stages = rows;
        return true;
    }

    private static bool Refuse(string message, out string? error) { error = message; return false; }
}
