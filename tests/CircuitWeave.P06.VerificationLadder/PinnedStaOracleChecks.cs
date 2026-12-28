using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Verification.IndependentLadder;

internal static class PinnedStaOracleChecks
{
    internal static void Run()
    {
        byte[] image = new byte[65_536];
        image[0x0100] = 0x32;
        image[0x0101] = 0x10;
        image[0x0102] = 0x20;
        byte[] pinBytes = [0x43, 0x57, 0x42, 0x49, 0x52, 0x01];
        string pinSha = Sha(pinBytes);
        string imageSha = Sha(image);

        PinnedStaOracleResult expected = PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes,
            pinSha, image, imageSha, 0x0100, 0x5A);
        Check(expected.InitialImageSha256 == "a9c979ded871cddf30d17dc39a0408638b32ca52a0782945d46521f80fc079f3",
            "input image matches the pinned SEM1 vector digest");
        Check(expected.ResultImageSha256 == "abcd26ef4937ec5eb5ae0196ba42412e55e2be844a5c90e91c3b1d4d7ef28636",
            "output image matches the pinned SEM1 vector digest");
        Check(expected.Reads.SequenceEqual([
                new StaOracleRead(0x0100, 0x32),
                new StaOracleRead(0x0101, 0x10),
                new StaOracleRead(0x0102, 0x20)]) &&
              expected.Write == new StaOracleWrite(0x2010, 0x5A) &&
              expected.NextPc == 0x0103 && expected.Cycles == 13,
            "oracle returns ordered STA effects, PC=0103 and 13 T-states");

        var observed = new PinnedStaObservation(expected.AttemptId, expected.CanonicalBirSha256,
            expected.InitialImageSha256, expected.ProgramCounter, expected.Accumulator, expected.Reads,
            [expected.Write], expected.NextPc, expected.Cycles, expected.ResultImageSha256);
        PinnedStaObservationComparer.RequireMatch(expected, observed);
        Refuses(() => PinnedStaObservationComparer.RequireMatch(expected,
            observed with { Reads = [expected.Reads[1], expected.Reads[0], expected.Reads[2]] }), "HWV1021");
        Refuses(() => PinnedStaObservationComparer.RequireMatch(expected,
            observed with { Writes = [expected.Write, expected.Write] }), "HWV1021");
        Refuses(() => PinnedStaObservationComparer.RequireMatch(expected,
            observed with { AttemptId = Guid.NewGuid() }), "HWV1021");
        Refuses(() => PinnedStaObservationComparer.RequireMatch(expected with { Reads = default }, observed), "HWV1021");

        Refuses(() => PinnedStaOracle.Evaluate(Guid.Empty, pinBytes, pinSha, image, imageSha, 0x0100, 0x5A), "HWV1020");
        Refuses(() => PinnedStaOracle.Evaluate(Guid.NewGuid(), ReadOnlyMemory<byte>.Empty, pinSha,
            image, imageSha, 0x0100, 0x5A), "HWV1020");
        Refuses(() => PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes, pinSha, new byte[65_535], imageSha,
            0x0100, 0x5A), "HWV1020");
        Refuses(() => PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes, new string('0', 64), image,
            imageSha, 0x0100, 0x5A), "HWV1020");
        Refuses(() => PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes, pinSha, image,
            new string('0', 64), 0x0100, 0x5A), "HWV1020");
        byte[] wrongOpcode = (byte[])image.Clone();
        wrongOpcode[0x0100] = 0x00;
        Refuses(() => PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes, pinSha, wrongOpcode,
            Sha(wrongOpcode), 0x0100, 0x5A), "HWV1020");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            _ = PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes, pinSha, image, imageSha,
                0x0100, 0x5A, cancelled.Token);
            throw new InvalidOperationException("pre-cancelled oracle evaluation should throw");
        }
        catch (OperationCanceledException) { }

        byte[] wrapped = new byte[65_536];
        wrapped[0xFFFE] = 0x32;
        wrapped[0xFFFF] = 0x34;
        wrapped[0x0000] = 0x12;
        PinnedStaOracleResult wrapResult = PinnedStaOracle.Evaluate(Guid.NewGuid(), pinBytes, pinSha,
            wrapped, Sha(wrapped), 0xFFFE, 0xA5);
        Check(wrapResult.Reads.SequenceEqual([
                new StaOracleRead(0xFFFE, 0x32), new StaOracleRead(0xFFFF, 0x34), new StaOracleRead(0x0000, 0x12)]) &&
              wrapResult.Write == new StaOracleWrite(0x1234, 0xA5) && wrapResult.NextPc == 1,
            "16-bit operand and next-PC wraparound is preserved");

        Console.WriteLine("FG-AUD-STA-ORACLE pinned architectural vector/refusal checks PASS (synthetic BIR pin only)");
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Refuses(Action action, string code)
    {
        try
        {
            action();
            throw new InvalidOperationException($"Expected refusal {code}");
        }
        catch (VerificationRefusal refusal) when (refusal.Code == code) { }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
