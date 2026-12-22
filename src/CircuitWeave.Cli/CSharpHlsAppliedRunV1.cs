using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using Policy = CircuitWeave.Cli.CSharpHlsRunPolicyReaderV1;

namespace CircuitWeave.Cli;

/// <summary>Pre-publication policy binding. The commit receipt binds these bytes to the manifest.</summary>
internal static class CSharpHlsAppliedRunV1
{
    internal const string Format = "applied-run/v1";
    internal const string Schema = "circuitweave.csharp-hls-applied-run/v1";
    private const int MaximumBytes = 65_536;

    internal sealed record Pins(string RequestSha256, string SnapshotSha256, string SessionSha256,
        string IsolationReceiptSha256, string CompilationSha256, string InventorySha256, string DesignSetSha256,
        string? SessionLockSha256, string? IndependentDecisionSha256);

    internal sealed record ClaimPins(Pins Execution, string AppliedRunSha256, string RunId,
        string ProducerId, string SemanticProfile, Policy.ValidationMode Mode, string PolicySha256, string ResultSha256);

    internal sealed record Proposal(Guid Invocation, Guid Attempt, string ManifestSha256);
    internal sealed record CommittedPins(Proposal Publication, ClaimPins Pins);

    // In-memory parent transaction only. The authority callback must obtain its facts
    // independently of the producer's PreparedEvidence and keep the launch lease live.
    internal interface IInvocationLease
    {
        ClaimPins? ReadLivePins(Proposal publication, CancellationToken token);
    }

    internal sealed class ParentInvocationLease(Guid invocation,
        Func<Proposal, CancellationToken, ClaimPins?> readAuthority) : IInvocationLease, IDisposable
    {
        private readonly object readGate = new();
        private readonly object stateGate = new();
        private Proposal? proposal;
        private ClaimPins? pins;
        private volatile bool disposed;

        public ClaimPins? ReadLivePins(Proposal publication, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (disposed) return null;
            while (!Monitor.TryEnter(readGate, 50))
            {
                token.ThrowIfCancellationRequested();
                if (disposed) return null;
            }
            try
            {
                token.ThrowIfCancellationRequested();
                lock (stateGate)
                {
                    if (disposed || invocation == Guid.Empty || publication.Invocation != invocation ||
                        publication.Attempt == Guid.Empty || !Hash(publication.ManifestSha256) ||
                        proposal is not null && proposal != publication)
                        return null;
                }

                // Revocation must not wait for the external authority read.
                ClaimPins? current = readAuthority(publication, token);
                lock (stateGate)
                {
                    token.ThrowIfCancellationRequested();
                    if (disposed || current is null || proposal is not null && proposal != publication ||
                        pins is not null && pins != current)
                        return null;

                    proposal = publication;
                    pins = current;
                    return current;
                }
            }
            finally { Monitor.Exit(readGate); }
        }

        public void Dispose()
        {
            lock (stateGate)
            {
                disposed = true;
                proposal = null;
                pins = null;
            }
        }
    }

    internal sealed record PreparedEvidence(Guid Invocation, Policy.PolicyDecision Decision, Policy.Session Session,
        ReadOnlyMemory<byte> SessionBytes, ReadOnlyMemory<byte> ResultBytes, Pins Pins, ParentInvocationLease Lease);

    // Prepare all three documents before giving the existing publisher a single request.
    // The caller must independently verify invocation authority, inventory and lease at commit.
    internal static StudioCompilerPublicationRequest PreparePublication(
        StudioCompilerPublicationRequest publication, Policy.PolicyDecision decision, Policy.Session expected,
        ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes, Pins pins, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (sessionBytes.Length is < 1 or > MaximumBytes || resultBytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Policy evidence exceeds the wire budget.");

        byte[] session = sessionBytes.ToArray(), result = resultBytes.ToArray();
        byte[] envelope = Encode(decision, expected, session, result, pins);
        StudioSupplementArtifact[] documents = [
            Document("csharp-hls-run-policy-session", session),
            Document("csharp-hls-run-policy-result", result),
            Document("csharp-hls-applied-run", envelope)
        ];
        StudioSupplementArtifact[] existing = publication.Supplements?.ToArray() ?? [];
        foreach (var document in documents)
            if (existing.Any(item => string.Equals(item.Id, document.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.FileName, document.FileName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Applied policy document already exists in the publication.");

        token.ThrowIfCancellationRequested();
        return publication with { Supplements = [.. existing, .. documents] };
    }

    private static StudioSupplementArtifact Document(string id, byte[] bytes) =>
        new(id, StudioArtifactKind.CandidateRunProvenance, id + ".json", bytes, Digest(bytes));
    // The host checks receipt authority and applicability before reaching this boundary.
    internal static byte[] Encode(Policy.PolicyDecision decision, Policy.Session expected,
        ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes, Pins pins)
    {
        if (sessionBytes.Length is < 1 or > MaximumBytes || resultBytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Policy evidence exceeds the wire budget.");
        byte[] ownedSession = sessionBytes.ToArray(), ownedResult = resultBytes.ToArray();
        if (decision is not { CandidatePermitted: true, EffectiveMode: { } mode } ||
            decision.RequestedMode != mode || decision.Session != expected ||
            !Hash(pins.RequestSha256) || !Hash(pins.SnapshotSha256) || !Hash(pins.SessionSha256) ||
            !Hash(pins.IsolationReceiptSha256) || !Hash(pins.CompilationSha256) ||
            !Hash(pins.InventorySha256) || !Hash(pins.DesignSetSha256) ||
            !AuthorityPin(pins.SessionLockSha256, mode != Policy.ValidationMode.Prototype) ||
            !AuthorityPin(pins.IndependentDecisionSha256, mode == Policy.ValidationMode.Qualification) ||
            decision.CanonicalDecision.Length is < 1 or > MaximumBytes ||
            Digest(ownedSession) != pins.SessionSha256 || Digest(decision.CanonicalDecision) != decision.PolicySha256 ||
            !Policy.TryResolveBound(ownedSession, ownedResult, mode, pins.RequestSha256, pins.SnapshotSha256,
                expected.ProducerId, expected.SemanticProfile, out Policy.Resolution? resolution, out _) ||
            resolution is null || resolution.Session != expected || resolution.EffectiveMode != mode ||
            !resolution.Result.Checks.SequenceEqual(decision.Checks.Select(x => (x.Id, x.Reason, x.Outcome))) ||
            !resolution.Result.Stages.Any(stage => stage is ("Hwir", Policy.StageOutcome.Passed)) ||
            resolution.Result.Stages.Any(stage => stage.Outcome is not (Policy.StageOutcome.Passed or Policy.StageOutcome.NotRun)))
            throw new InvalidDataException("Policy evidence does not bind to the prepared execution.");

        string effectiveMode = mode.ToString();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = Schema,
            runId = expected.RunId,
            producerId = expected.ProducerId,
            semanticProfile = expected.SemanticProfile,
            requestedMode = effectiveMode,
            effectiveMode,
            requestSha256 = pins.RequestSha256,
            snapshotSha256 = pins.SnapshotSha256,
            sessionSha256 = pins.SessionSha256,
            policySha256 = decision.PolicySha256,
            isolationReceiptSha256 = pins.IsolationReceiptSha256,
            resultSha256 = Digest(ownedResult),
            compilationSha256 = pins.CompilationSha256,
            inventorySha256 = pins.InventorySha256,
            designSetSha256 = pins.DesignSetSha256,
            sessionLockSha256 = pins.SessionLockSha256,
            independentDecisionSha256 = pins.IndependentDecisionSha256
        });
        if (bytes.Length > MaximumBytes)
            throw new InvalidDataException("Applied policy exceeds the wire budget.");
        return bytes;
    }

    private static bool AuthorityPin(string? digest, bool required) => digest is null ? !required : Hash(digest);
    private static bool Hash(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
