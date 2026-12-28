using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Verification.IndependentLadder;

public sealed record StaOracleRead(ushort Address, byte Value);
public sealed record StaOracleWrite(ushort Address, byte Value);

/// <summary>Architectural STA expectation bound to the supplied attempt and artifacts.</summary>
public sealed record PinnedStaOracleResult(
    Guid AttemptId, string CanonicalBirSha256, string InitialImageSha256,
    ushort ProgramCounter, byte Accumulator, ImmutableArray<StaOracleRead> Reads,
    StaOracleWrite Write, ushort NextPc, int Cycles, string ResultImageSha256)
{
    public string? SourceSha256 { get; init; }
    public string? EffectMapSha256 { get; init; }
}

/// <summary>Observed STA effects and their attempt-bound artifact identities.</summary>
public sealed record PinnedStaObservation(
    Guid AttemptId, string CanonicalBirSha256, string InitialImageSha256,
    ushort ProgramCounter, byte Accumulator, ImmutableArray<StaOracleRead> Reads,
    ImmutableArray<StaOracleWrite> Writes, ushort NextPc, int Cycles, string ResultImageSha256)
{
    public string? SourceSha256 { get; init; }
    public string? EffectMapSha256 { get; init; }
}

/// <summary>Compares a future observation with an independently calculated STA expectation.</summary>
public static class PinnedStaObservationComparer
{
    /// <summary>Recomputes the expectation from pinned artifacts before comparing a caller-supplied observation.</summary>
    public static void RequirePinnedMatch(Guid attemptId,
        ReadOnlyMemory<byte> canonicalBir, string canonicalBirSha256,
        ReadOnlyMemory<byte> initialMemory, string initialImageSha256,
        ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> source, string sourceSha256,
        ReadOnlyMemory<byte> effectMap, string effectMapSha256,
        PinnedStaObservation observed, CancellationToken cancellationToken = default)
    {
        var expected = PinnedStaOracle.Evaluate(attemptId, canonicalBir, canonicalBirSha256,
            initialMemory, initialImageSha256, programCounter, accumulator,
            source, sourceSha256, effectMap, effectMapSha256, cancellationToken);
        RequireMatch(expected, observed, cancellationToken);
    }

    public static void RequireMatch(PinnedStaOracleResult expected, PinnedStaObservation observed,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (expected is null || observed is null || expected.AttemptId == Guid.Empty ||
            !IsDigest(expected.CanonicalBirSha256) || !IsDigest(expected.InitialImageSha256) ||
            !IsDigest(expected.ResultImageSha256) || !IsDigest(observed.CanonicalBirSha256) ||
            !IsDigest(observed.InitialImageSha256) || !IsDigest(observed.ResultImageSha256) ||
            (expected.SourceSha256 is null) != (expected.EffectMapSha256 is null) ||
            (observed.SourceSha256 is null) != (observed.EffectMapSha256 is null) ||
            (expected.SourceSha256 is not null && !IsDigest(expected.SourceSha256)) ||
            (expected.EffectMapSha256 is not null && !IsDigest(expected.EffectMapSha256)) ||
            (observed.SourceSha256 is not null && !IsDigest(observed.SourceSha256)) ||
            (observed.EffectMapSha256 is not null && !IsDigest(observed.EffectMapSha256)) ||
            expected.Reads.IsDefault || expected.Reads.Length != 3 || expected.Reads.Any(read => read is null) ||
            expected.Write is null || observed.Reads.IsDefault || observed.Reads.Length != 3 ||
            observed.Reads.Any(read => read is null) || observed.Writes.IsDefault ||
            observed.Writes.Length != 1 || observed.Writes[0] is null)
            throw new VerificationRefusal("HWV1021", "STA observation or expectation is malformed.");

        if (expected.Reads[0].Address != expected.ProgramCounter || expected.Reads[0].Value != 0x32 ||
            expected.Reads[1].Address != unchecked((ushort)(expected.ProgramCounter + 1)) ||
            expected.Reads[2].Address != unchecked((ushort)(expected.ProgramCounter + 2)) ||
            expected.Write.Address != (ushort)(expected.Reads[1].Value | (expected.Reads[2].Value << 8)) ||
            expected.Write.Value != expected.Accumulator ||
            expected.NextPc != unchecked((ushort)(expected.ProgramCounter + 3)) || expected.Cycles != 13 ||
            observed.AttemptId != expected.AttemptId || observed.CanonicalBirSha256 != expected.CanonicalBirSha256 ||
            observed.SourceSha256 != expected.SourceSha256 || observed.EffectMapSha256 != expected.EffectMapSha256 ||
            observed.InitialImageSha256 != expected.InitialImageSha256 || observed.ProgramCounter != expected.ProgramCounter ||
            observed.Accumulator != expected.Accumulator || !observed.Reads.SequenceEqual(expected.Reads) ||
            observed.Writes[0] != expected.Write || observed.NextPc != expected.NextPc ||
            observed.Cycles != expected.Cycles || observed.ResultImageSha256 != expected.ResultImageSha256)
            throw new VerificationRefusal("HWV1021", "STA observation differs from the pinned expectation.");

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static bool IsDigest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/// <summary>Evaluates one 8080 STA instruction independently of the BIR executor.</summary>
public static class PinnedStaOracle
{
    public static PinnedStaOracleResult Evaluate(Guid attemptId,
        ReadOnlyMemory<byte> canonicalBir, string canonicalBirSha256,
        ReadOnlyMemory<byte> initialMemory, string initialImageSha256,
        ushort programCounter, byte accumulator,
        ReadOnlyMemory<byte> source, string sourceSha256,
        ReadOnlyMemory<byte> effectMap, string effectMapSha256,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.IsEmpty || effectMap.IsEmpty)
            throw new VerificationRefusal("HWV1020", "STA source or effect map is empty.");
        byte[] sourceBytes = source.ToArray();
        byte[] mapBytes = effectMap.ToArray();
        string sourceHash = Convert.ToHexStringLower(SHA256.HashData(sourceBytes));
        string mapHash = Convert.ToHexStringLower(SHA256.HashData(mapBytes));
        if (!string.Equals(sourceHash, sourceSha256, StringComparison.Ordinal) ||
            !string.Equals(mapHash, effectMapSha256, StringComparison.Ordinal))
            throw new VerificationRefusal("HWV1020", "STA source or effect-map digest mismatch.");
        var result = Evaluate(attemptId, canonicalBir, canonicalBirSha256, initialMemory,
            initialImageSha256, programCounter, accumulator, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result with { SourceSha256 = sourceHash, EffectMapSha256 = mapHash };
    }

    public static PinnedStaOracleResult Evaluate(Guid attemptId,
        ReadOnlyMemory<byte> canonicalBir, string canonicalBirSha256,
        ReadOnlyMemory<byte> initialMemory, string initialImageSha256,
        ushort programCounter, byte accumulator, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (attemptId == Guid.Empty || canonicalBir.IsEmpty || initialMemory.Length != 65_536)
            throw new VerificationRefusal("HWV1020", "STA attempt or artifact length is invalid.");

        // Freeze caller-owned buffers before checking their pins and evaluating the instruction.
        byte[] bir = canonicalBir.ToArray();
        byte[] memory = initialMemory.ToArray();
        string birSha = Convert.ToHexStringLower(SHA256.HashData(bir));
        string imageSha = Convert.ToHexStringLower(SHA256.HashData(memory));
        if (!string.Equals(birSha, canonicalBirSha256, StringComparison.Ordinal) ||
            !string.Equals(imageSha, initialImageSha256, StringComparison.Ordinal))
            throw new VerificationRefusal("HWV1020", "STA artifact digest mismatch.");

        ushort lowAddress = unchecked((ushort)(programCounter + 1));
        ushort highAddress = unchecked((ushort)(programCounter + 2));
        byte opcode = memory[programCounter];
        if (opcode != 0x32)
            throw new VerificationRefusal("HWV1020", "The selected opcode is not STA.");
        byte low = memory[lowAddress];
        byte high = memory[highAddress];
        ushort target = (ushort)(low | (high << 8));
        var reads = ImmutableArray.Create(new StaOracleRead(programCounter, opcode),
            new StaOracleRead(lowAddress, low), new StaOracleRead(highAddress, high));
        memory[target] = accumulator;
        string resultSha = Convert.ToHexStringLower(SHA256.HashData(memory));
        cancellationToken.ThrowIfCancellationRequested();
        return new(attemptId, birSha, imageSha, programCounter, accumulator, reads,
            new StaOracleWrite(target, accumulator), unchecked((ushort)(programCounter + 3)), 13, resultSha);
    }
}
