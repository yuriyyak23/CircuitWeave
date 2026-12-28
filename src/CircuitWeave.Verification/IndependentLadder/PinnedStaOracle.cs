using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Verification.IndependentLadder;

public sealed record StaOracleRead(ushort Address, byte Value);
public sealed record StaOracleWrite(ushort Address, byte Value);

/// <summary>Architectural STA expectation bound to the supplied attempt and artifacts.</summary>
public sealed record PinnedStaOracleResult(
    Guid AttemptId, string CanonicalBirSha256, string InitialImageSha256,
    ushort ProgramCounter, byte Accumulator, ImmutableArray<StaOracleRead> Reads,
    StaOracleWrite Write, ushort NextPc, int Cycles, string ResultImageSha256);

/// <summary>Evaluates one 8080 STA instruction independently of the BIR executor.</summary>
public static class PinnedStaOracle
{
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
