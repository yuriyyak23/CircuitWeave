using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Outcome of attempting to compare an admitted step with the STA oracle.</summary>
public sealed record AdmittedStepOracleBridgeResult(Guid AttemptId, bool Matched,
    string? RefusalCode, string? RefusalReason);

/// <summary>Fail-closed boundary for an admitted step and its oracle inputs.</summary>
public static class AdmittedStepOracleBridge
{
    /// <summary>Compares an attempt against an independently supplied attempt identity.</summary>
    public static AdmittedStepOracleBridgeResult Compare(Guid expectedAttemptId,
        AdmittedStepAttemptResult? attempt, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (expectedAttemptId == Guid.Empty || attempt is null || attempt.AttemptId != expectedAttemptId)
            return new(expectedAttemptId, false, "FG-STA-ATTEMPT", "The expected and supplied attempt identities are absent or differ.");
        return Compare(attempt, cancellationToken);
    }

    public static AdmittedStepOracleBridgeResult Compare(AdmittedStepAttemptResult? attempt,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (attempt is null)
            return new(Guid.Empty, false, "FG-STA-ATTEMPT", "The admitted attempt is absent.");
        if (attempt.RefusalCode is not null || attempt.RefusalReason is not null)
            return new(attempt.AttemptId, false, attempt.RefusalCode ?? "FG-STA-ADMISSION",
                attempt.RefusalReason ?? "The step admission was refused.");
        if (attempt.AttemptId == Guid.Empty || attempt.Retirement is null || attempt.Artifacts is null ||
            attempt.BoundaryCheckpointSha256 != attempt.Artifacts.MemoryBoundaryCheckpointSha256 ||
            attempt.SourceSha256 != attempt.Artifacts.SourceSha256 ||
            attempt.ImageSha256 != attempt.Artifacts.InputImageSha256)
            return new(attempt.AttemptId, false, "FG-STA-INPUT", "The admitted result or its artifact pins are missing or inconsistent.");

        var artifacts = attempt.Artifacts;
        var retirement = attempt.Retirement;
        if (attempt.InputProgramCounter is not ushort pc || attempt.InputAccumulator is not byte accumulator ||
            retirement.MemoryEffects is null || retirement.MemoryEffects.ProgramCounter != pc ||
            retirement.MemoryEffects.ImageSha256 != artifacts.InputImageSha256 ||
            retirement.Reads.IsDefault || retirement.NextMemory.IsDefault || retirement.NextMemory.Length != 65_536 ||
            artifacts.InputImageBytes.IsDefault || artifacts.InputImageBytes.Length != 65_536 ||
            !Matches(artifacts.MemoryBoundaryCheckpointBytes, artifacts.MemoryBoundaryCheckpointSha256) ||
            !Matches(artifacts.SourceBytes, artifacts.SourceSha256) ||
            !Matches(artifacts.EffectMapBytes, artifacts.EffectMapSha256) ||
            !Matches(artifacts.InputImageBytes, artifacts.InputImageSha256))
            return new(attempt.AttemptId, false, "FG-STA-INPUT", "The admitted inputs or artifact digests are invalid.");

        cancellationToken.ThrowIfCancellationRequested();
        var observed = new PinnedStaObservation(attempt.AttemptId, artifacts.MemoryBoundaryCheckpointSha256,
            artifacts.InputImageSha256, pc, accumulator,
            retirement.Reads.Select(read => new StaOracleRead(read.Address, read.Value)).ToImmutableArray(),
            ImmutableArray.Create(new StaOracleWrite(retirement.Write.Address, retirement.Write.Value)),
            retirement.NextPc, retirement.Cycles, Convert.ToHexStringLower(SHA256.HashData(retirement.NextMemory.AsSpan())))
        { SourceSha256 = artifacts.SourceSha256, EffectMapSha256 = artifacts.EffectMapSha256 };
        try
        {
            PinnedStaObservationComparer.RequirePinnedMatch(attempt.AttemptId,
                artifacts.MemoryBoundaryCheckpointBytes.ToArray(), artifacts.MemoryBoundaryCheckpointSha256,
                artifacts.InputImageBytes.ToArray(), artifacts.InputImageSha256, pc, accumulator,
                artifacts.SourceBytes.ToArray(), artifacts.SourceSha256,
                artifacts.EffectMapBytes.ToArray(), artifacts.EffectMapSha256, observed, cancellationToken);
            return new(attempt.AttemptId, true, null, null);
        }
        catch (VerificationRefusal refusal)
        {
            return new(attempt.AttemptId, false, refusal.Code, refusal.Message);
        }
    }

    private static bool Matches(ImmutableArray<byte> bytes, string? digest) =>
        !bytes.IsDefaultOrEmpty && digest is not null &&
        string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan())), digest, StringComparison.Ordinal);
}
