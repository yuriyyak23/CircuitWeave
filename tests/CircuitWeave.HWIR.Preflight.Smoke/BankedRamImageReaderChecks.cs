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
        byte[] encodedProfile = BankedRamProfileReaderV1.Encode(profile, CancellationToken.None);
        Check(encodedProfile.AsSpan().SequenceEqual(valid),
            "profile canonical encode/read round-trip is byte stable");
        BankedRamProfileV1 decodedProfile = BankedRamProfileReaderV1.Read(encodedProfile, CancellationToken.None);
        Check(decodedProfile.Id == profile.Id && decodedProfile.Clock == profile.Clock &&
              decodedProfile.Collision == profile.Collision && decodedProfile.Banks.Length == profile.Banks.Length &&
              decodedProfile.Banks.Zip(profile.Banks).All(pair => pair.First.SequenceEqual(pair.Second)),
            "profile encode then read preserves IDs, collision policy and every bank");
        CheckPortValidator(profile);
        CheckNodeCodec(profile);
        RefusesProfileEncode(profile with { Banks = ImmutableArray<ImmutableArray<byte>>.Empty },
            "invalid bank geometry");
        RefusesProfileEncode(profile with { Id = "bad-id" }, "invalid identifier");
        RefusesProfileEncode(profile with { Id = "always" }, "reserved identifier");
        RefusesProfileEncode(profile with { Id = "module" }, "reserved module identifier on encode");

        string[] duplicateIds = ["same", "same", "rd_addr", "rd_en", "wr_addr", "wr_data", "wr_en"];
        RefusesProfile(Profile(duplicateIds, 1, image), "duplicate profile identifier");
        string[] moduleId = ["module", "clk", "rd_addr", "rd_en", "wr_addr", "wr_data", "wr_en"];
        RefusesProfile(Profile(moduleId, 1, image), "reserved module identifier");
        string[] alwaysId = ["ram0", "always", "rd_addr", "rd_en", "wr_addr", "wr_data", "wr_en"];
        RefusesProfile(Profile(alwaysId, 1, image), "reserved always identifier");
        string[] classId = ["ram0", "class", "rd_addr", "rd_en", "wr_addr", "wr_data", "wr_en"];
        RefusesProfile(Profile(classId, 1, image), "reserved class identifier");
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

        using var encodeCancelled = new CancellationTokenSource();
        encodeCancelled.Cancel();
        try
        {
            _ = BankedRamProfileReaderV1.Encode(profile, encodeCancelled.Token);
            throw new InvalidOperationException("pre-cancelled profile encode should throw OperationCanceledException");
        }
        catch (OperationCanceledException) { }
    }

    private static void CheckNodeCodec(BankedRamProfileV1 profile)
    {
        var contract = new HwMemoryContract(65_536, 8, 1, 1, 1, profile.Collision, "core_clk", false);
        var node = new HwBankedRam1R1WNode(profile.Id, contract, profile.Clock, profile.ReadAddress,
            profile.ReadEnable, profile.WriteAddress, profile.WriteData, profile.WriteEnable, profile.Banks);
        byte[] payload = BankedRamNodeCodecV2.Encode(node, CancellationToken.None);
        HwBankedRam1R1WNode decoded = BankedRamNodeCodecV2.Decode(payload, contract, null, CancellationToken.None);
        Check(decoded.Id == node.Id && decoded.Contract == node.Contract && decoded.Clock == node.Clock &&
              decoded.ReadAddress == node.ReadAddress && decoded.WriteData == node.WriteData &&
              decoded.InitialBanks.Length == node.InitialBanks.Length &&
              decoded.InitialBanks.Zip(node.InitialBanks).All(pair => pair.First.SequenceEqual(pair.Second)),
            "banked node payload round-trip preserves profile and all bank bytes");
        RefusesNodeDecode([.. payload, 0x00], contract, "trailing noncanonical payload byte");
        RefusesNodeDecode(new byte[BankedRamNodeCodecV2.MaximumPayloadBytes + 1], contract,
            "payload over codec bound");
        RefusesNodeDecode(payload, contract with { ReadDuringWrite = HwReadDuringWrite.OldData },
            "contract collision mismatch");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            _ = BankedRamNodeCodecV2.Encode(node, cancelled.Token);
            throw new InvalidOperationException("pre-cancelled node encode should throw OperationCanceledException");
        }
        catch (OperationCanceledException) { }
        try
        {
            _ = BankedRamNodeCodecV2.Decode(payload, contract, null, cancelled.Token);
            throw new InvalidOperationException("pre-cancelled node decode should throw OperationCanceledException");
        }
        catch (OperationCanceledException) { }
    }

    private static void RefusesNodeDecode(byte[] payload, HwMemoryContract contract, string description)
    {
        try
        {
            _ = BankedRamNodeCodecV2.Decode(payload, contract, null, CancellationToken.None);
            throw new InvalidOperationException($"Node codec accepted {description}");
        }
        catch (InvalidDataException) { }
    }

    private static void CheckPortValidator(BankedRamProfileV1 profile)
    {
        const string clockDomain = "core_clk";
        const string output = "read_data";
        HwPortContract[] ports =
        [
            new(profile.Clock, HwPortDirection.Input, new HwBitVectorType(1), HwSignalKind.Clock, clockDomain),
            new(profile.ReadAddress, HwPortDirection.Input, new HwBitVectorType(16), ClockDomain: clockDomain),
            new(profile.ReadEnable, HwPortDirection.Input, new HwBitVectorType(1), ClockDomain: clockDomain),
            new(profile.WriteAddress, HwPortDirection.Input, new HwBitVectorType(16), ClockDomain: clockDomain),
            new(profile.WriteData, HwPortDirection.Input, new HwBitVectorType(8), ClockDomain: clockDomain),
            new(profile.WriteEnable, HwPortDirection.Input, new HwBitVectorType(1), ClockDomain: clockDomain),
            new(output, HwPortDirection.Output, new HwBitVectorType(8), ClockDomain: clockDomain)
        ];
        BankedRamPortValidatorV1.Validate(profile, output, clockDomain, ports, CancellationToken.None);
        RefusesPorts(profile, output, clockDomain, [.. ports[..6], ports[6] with { Type = new HwBitVectorType(16) }],
            "wrong output width");
        RefusesPorts(profile, output, clockDomain, [.. ports[..6], ports[6] with { Direction = HwPortDirection.Input }],
            "wrong output direction");
        RefusesPorts(profile, output, clockDomain, [.. ports[..6], ports[6] with { ClockDomain = "other" }],
            "wrong output clock domain");
        RefusesPorts(profile, output, clockDomain, [ports[0] with { Kind = HwSignalKind.Data }, .. ports[1..]],
            "wrong clock signal kind");
        RefusesPorts(profile, output, clockDomain, [.. ports[..6], ports[6] with { Name = profile.ReadEnable }],
            "duplicate port identifier");
        RefusesPorts(profile, output, clockDomain, ports[..6], "missing port");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            BankedRamPortValidatorV1.Validate(profile, output, clockDomain, ports, cancelled.Token);
            throw new InvalidOperationException("pre-cancelled port validation should throw OperationCanceledException");
        }
        catch (OperationCanceledException) { }
    }

    private static void RefusesPorts(BankedRamProfileV1 profile, string output, string clockDomain,
        IReadOnlyList<HwPortContract> ports, string description)
    {
        try
        {
            BankedRamPortValidatorV1.Validate(profile, output, clockDomain, ports, CancellationToken.None);
            throw new InvalidOperationException($"Port validator accepted {description}");
        }
        catch (InvalidDataException) { }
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

    private static void RefusesProfileEncode(BankedRamProfileV1 profile, string description)
    {
        try
        {
            _ = BankedRamProfileReaderV1.Encode(profile, CancellationToken.None);
            throw new InvalidOperationException($"Profile encoder accepted {description}");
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
