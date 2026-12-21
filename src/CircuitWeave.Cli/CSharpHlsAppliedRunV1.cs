using System.Security.Cryptography;
using System.Text.Json;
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
