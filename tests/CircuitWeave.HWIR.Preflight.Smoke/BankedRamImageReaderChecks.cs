using System.Collections.Immutable;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

internal static class BankedRamImageReaderChecks
{
    private static readonly byte[] Header = Encoding.ASCII.GetBytes("CW-RAM-IMAGE-V1\n");

    internal static void Run()
    {
        byte[] image = new byte[BankedRamImageReaderV1.ImageSize];
        for (int bank = 0; bank < BankedRamImageReaderV1.BankCount; bank++)
            image.AsSpan(bank * BankedRamImageReaderV1.BankSize, BankedRamImageReaderV1.BankSize)
                .Fill((byte)bank);

        byte[] input = [.. Header, .. image];
        ImmutableArray<ImmutableArray<byte>> banks = BankedRamImageReaderV1.Read(input, CancellationToken.None);
        Check(banks.Length == 16, "image returns exactly 16 banks");
        for (int bank = 0; bank < banks.Length; bank++)
        {
            Check(banks[bank].Length == 4096, $"bank {bank} has exactly 4096 bytes");
            Check(banks[bank][0] == bank && banks[bank][4095] == bank,
                $"bank {bank} preserves address order and contents");
        }

        input[^1] = 0xFF;
        Check(banks[^1][^1] == 15, "returned banks do not alias the caller's mutable input");
        Refuses(new byte[0], "empty image");
        Refuses(Header, "header only");
        Refuses([.. Header, .. new byte[4095]], "one-byte-short image");
        Refuses([.. Header, .. new byte[65535]], "short image");
        Refuses([.. Header, .. new byte[65537]], "long image");
        Refuses([.. Header, .. new byte[8192]], "non-exact image length");

        byte[] wrongHeader = [.. Header, .. new byte[BankedRamImageReaderV1.ImageSize]];
        wrongHeader[0] ^= 0x20;
        Refuses(wrongHeader, "wrong image header");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            BankedRamImageReaderV1.Read(input, cancelled.Token);
            throw new InvalidOperationException("pre-cancelled read should throw OperationCanceledException");
        }
        catch (OperationCanceledException) { }

        CheckProfileReader(image);

        Console.WriteLine("FG-AUD-33 banked image reader PASS (source-linked reader checks)");
    }

    private static void CheckProfileReader(byte[] image)
    {
        string[] ids = ["ram0", "clk", "rd_addr", "rd_en", "wr_addr", "wr_data", "wr_en"];
        byte[] valid = Profile(ids, 1, image);
        BankedRamProfileV1 profile = BankedRamProfileReaderV1.Read(valid, CancellationToken.None);
        Check(profile.Id == ids[0] && profile.Clock == ids[1] && profile.WriteEnable == ids[6],
            "profile preserves ordered signal identifiers");
        Check(profile.Collision == HwReadDuringWrite.NewData, "profile preserves collision mode");
        Check(profile.Banks.Length == 16 && profile.Banks[15][4095] == 15,
            "profile includes the complete ordered image");

        string[] duplicateIds = ["same", "same", "rd_addr", "rd_en", "wr_addr", "wr_data", "wr_en"];
        RefusesProfile(Profile(duplicateIds, 1, image), "duplicate profile identifier");
        RefusesProfile(Profile(ids, 3, image), "unknown collision mode");
        RefusesProfile(Profile(ids, 0, image)[..^1], "truncated image payload");
        int profileHeaderLength = Encoding.ASCII.GetByteCount("CW-BANKED-RAM-V1\n");
        RefusesProfile(Profile(ids, 0, image)[..(profileHeaderLength + 2)], "missing profile fields");
        byte[] wrongHeader = Profile(ids, 0, image);
        wrongHeader[0] ^= 0x20;
        RefusesProfile(wrongHeader, "wrong profile header");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            BankedRamProfileReaderV1.Read(valid, cancelled.Token);
            throw new InvalidOperationException("pre-cancelled profile read should throw OperationCanceledException");
        }
        catch (OperationCanceledException) { }
    }

    private static byte[] Profile(string[] ids, byte collision, byte[] image)
    {
        using var stream = new MemoryStream();
        stream.Write(Encoding.ASCII.GetBytes("CW-BANKED-RAM-V1\n"));
        foreach (string id in ids)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(id);
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes);
        }
        stream.WriteByte(collision);
        stream.Write(Header);
        stream.Write(image);
        return stream.ToArray();
    }

    private static void RefusesProfile(byte[] input, string description)
    {
        try
        {
            _ = BankedRamProfileReaderV1.Read(input, CancellationToken.None);
            throw new InvalidOperationException($"Profile reader accepted {description}");
        }
        catch (InvalidDataException) { }
    }

    private static void Refuses(byte[] input, string description)
    {
        try
        {
            _ = BankedRamImageReaderV1.Read(input, CancellationToken.None);
            throw new InvalidOperationException($"Reader accepted {description}");
        }
        catch (InvalidDataException) { }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
