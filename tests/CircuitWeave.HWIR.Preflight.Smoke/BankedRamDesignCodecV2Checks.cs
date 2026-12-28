using System.Collections.Immutable;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

internal static class BankedRamDesignCodecV2Checks
{
    internal static void Run()
    {
        ValidateBoundedRamV2Reader();

        var memory = new HwMemoryContract(65_536, 8, 1, 1, 1,
            HwReadDuringWrite.NewData, "core_clk", false);
        ImmutableArray<ImmutableArray<byte>> banks = Enumerable.Range(0, 16)
            .Select(bank => Enumerable.Range(0, 4096)
                .Select(index => (byte)(bank * 17 + index)).ToImmutableArray())
            .ToImmutableArray();
        var ram = new HwBankedRam1R1WNode("ram0", memory, "clk", "rd_addr", "rd_en",
            "wr_addr", "wr_data", "wr_en", banks);
        HwPortContract[] ports =
        [
            new("clk", HwPortDirection.Input, new HwBitVectorType(1), HwSignalKind.Clock, "core_clk"),
            new("rd_addr", HwPortDirection.Input, new HwBitVectorType(16), ClockDomain: "core_clk"),
            new("rd_en", HwPortDirection.Input, new HwBitVectorType(1), ClockDomain: "core_clk"),
            new("wr_addr", HwPortDirection.Input, new HwBitVectorType(16), ClockDomain: "core_clk"),
            new("wr_data", HwPortDirection.Input, new HwBitVectorType(8), ClockDomain: "core_clk"),
            new("wr_en", HwPortDirection.Input, new HwBitVectorType(1), ClockDomain: "core_clk"),
            new("read_data", HwPortDirection.Output, new HwBitVectorType(8), ClockDomain: "core_clk")
        ];
        var hardware = new HwHardwareContract("banked-ram-v2", HwModuleKind.Memory, ports,
            new HwTimingContract(1, 1, "core_clk"), Memory: memory);
        var rom = new HwRomReadNode("rom0", "rom_addr", new HwBitVectorType(8), ["00"]);
        var top = new HwModule("top", "top", ports, [ram, rom], [], hardware,
            ArchitecturalTags: new Dictionary<string, string>(StringComparer.Ordinal) { ["memory"] = "banked" },
            ClockDomains: [new HwClockDomain("core_clk", HwClockEdge.Rising, null)]);
        var auxiliary = new HwModule("aux", "aux", [], [], []);
        var design = new HwDesign("hwir/v0.2", "top", [top, auxiliary],
            new HwToolchainIdentity("11.0.101", "15.0", "hwp-banked-v2", "circt"), []);

        byte[] encoded = BankedRamDesignCodecV2.Serialize(design, CancellationToken.None);
        HwDesign decoded = BankedRamDesignCodecV2.Deserialize(encoded, CancellationToken.None);
        byte[] recoded = BankedRamDesignCodecV2.Serialize(decoded, CancellationToken.None);
        Check(encoded.AsSpan().SequenceEqual(recoded), "v0.2 design canonical round-trip is byte stable");
        Check(BankedRamDesignCodecV2.Serialize(design with { Modules = [auxiliary, top] }, CancellationToken.None)
            .AsSpan().SequenceEqual(encoded), "module order is canonicalized");
        HwBankedRam1R1WNode decodedRam = decoded.Modules.Single(module => module.Id == "top")
            .Nodes.OfType<HwBankedRam1R1WNode>().Single();
        Check(decodedRam.Contract == memory && decodedRam.InitialBanks.Length == 16 &&
            decodedRam.InitialBanks.Zip(banks).All(pair => pair.First.SequenceEqual(pair.Second)),
            "full v0.2 reader preserves bank contract and all 16 ordered bank images");
        HwRomReadNode decodedRom = decoded.Modules.Single(module => module.Id == "top")
            .Nodes.OfType<HwRomReadNode>().Single();
        Check(decodedRom.Words.SequenceEqual(["00"]), "full v0.2 reader preserves bounded ROM words");

        string json = Encoding.UTF8.GetString(encoded);
        Refuses(() => BankedRamDesignCodecV2.Deserialize([], CancellationToken.None), "HWI0400",
            "empty payload");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(new byte[8 * 1024 * 1024 + 1], CancellationToken.None),
            "HWI0400", "payload over codec bound");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(
            json.Replace("canonical/v2", "canonical/v9", StringComparison.Ordinal)), CancellationToken.None),
            "HWI0401", "wrong codec domain");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(
            json.Replace("\"topModule\":\"top\"", "\"topModule\":\"top\",\"topModule\":\"top\"", StringComparison.Ordinal)), CancellationToken.None),
            "HWI0400", "duplicate top-level key");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(
            json.Replace("\"domain\":", "\"unknown\":true,\"domain\":", StringComparison.Ordinal)), CancellationToken.None),
            "HWI0400", "unknown top-level key");
        string nestedDuplicate = json.Replace("\"id\":\"aux\",\"name\":\"aux\"",
            "\"id\":\"aux\",\"id\":\"aux\",\"name\":\"aux\"", StringComparison.Ordinal);
        Check(nestedDuplicate != json, "nested duplicate-key mutation anchor exists");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(nestedDuplicate), CancellationToken.None),
            "HWI0400", "duplicate module key");
        string oversizedCollection = json.Replace("\"evidence\":[]",
            "\"evidence\":[" + string.Join(',', Enumerable.Repeat("null", 4097)) + "]", StringComparison.Ordinal);
        Check(oversizedCollection != json, "oversized collection mutation anchor exists");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(oversizedCollection), CancellationToken.None),
            "HWI0400", "collection over codec bound");
        string oversizedString = json.Replace("\"topModule\":\"top\"",
            "\"topModule\":\"" + new string('x', 131_073) + "\"", StringComparison.Ordinal);
        Check(oversizedString != json, "oversized string mutation anchor exists");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(oversizedString), CancellationToken.None),
            "HWI0400", "string over codec bound");
        string oversizedRomWords = json.Replace("\"words\":[\"00\"]",
            "\"words\":[" + string.Join(',', Enumerable.Repeat("\"00\"", 257)) + "]", StringComparison.Ordinal);
        Check(oversizedRomWords != json, "ROM words mutation anchor exists");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(oversizedRomWords), CancellationToken.None),
            "HWI0400", "ROM word count over codec bound");
        Refuses(() => BankedRamDesignCodecV2.Deserialize(Encoding.UTF8.GetBytes(
            json.Replace("{", "{ ", StringComparison.Ordinal)), CancellationToken.None),
            "HWI0403", "noncanonical whitespace");
        Refuses(() => BankedRamDesignCodecV2.Serialize(design with { SchemaVersion = "hwir/v0.1" },
            CancellationToken.None), "HWI0400", "v0.1 sent to v0.2 encoder");
        Refuses(() => BankedRamDesignCodecV2.Serialize(design with { Modules = [top, top with { Name = "duplicate" }] },
            CancellationToken.None), "HWI0405", "duplicate module identity");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        ThrowsCancellation(() => BankedRamDesignCodecV2.Serialize(design, cancelled.Token), "pre-cancelled encode");
        ThrowsCancellation(() => BankedRamDesignCodecV2.Deserialize(encoded, cancelled.Token), "pre-cancelled decode");
        byte[] largeRomPayload = Encoding.UTF8.GetBytes(oversizedRomWords);
        ThrowsCancellation(() => BankedRamDesignCodecV2.Deserialize(largeRomPayload, cancelled.Token),
            "pre-cancelled decode with bounded ROM payload");

        byte[] malformedUtf8 = [0x7b, 0x22, 0x78, 0x22, 0x3a, 0x22, 0xc3, 0x28, 0x22, 0x7d];
        string malformedUtf8Refusal;
        try
        {
            _ = BankedRamDesignCodecV2.Deserialize(malformedUtf8, CancellationToken.None);
            throw new InvalidOperationException("v0.2 design codec accepted malformed UTF-8.");
        }
        catch (HwCanonicalException error) when (error.Code == "HWI0400")
        { malformedUtf8Refusal = "HWI0400"; }
        catch (System.Text.Json.JsonException)
        { malformedUtf8Refusal = "JsonException"; }

        Console.WriteLine($"FG-AUD-33 full v0.2 design codec syntax round-trip/refusal checks PASS " +
            $"(malformed UTF-8 surfaced as {malformedUtf8Refusal}; not semantic validation)");
    }

    private static void ValidateBoundedRamV2Reader()
    {
        var memory = new HwMemoryContract(16, 8, 1, 1, 1,
            HwReadDuringWrite.NewData, "clk", false);
        var origin = new HwSourceOrigin("https://example.invalid/repo", new string('a', 40),
            "samples/BoundedRam.cs", "TestAssembly", "BoundedRam", "Run",
            new string('b', 64), HwSourceRole.Primary, 1, 1);
        HwPortContract[] ports =
        [
            new("clk", HwPortDirection.Input, new HwBitVectorType(1), HwSignalKind.Clock, "clk"),
            new("read_address", HwPortDirection.Input, new HwBitVectorType(4)),
            new("read_enable", HwPortDirection.Input, new HwBitVectorType(1)),
            new("write_address", HwPortDirection.Input, new HwBitVectorType(4)),
            new("write_data", HwPortDirection.Input, new HwBitVectorType(8)),
            new("write_enable", HwPortDirection.Input, new HwBitVectorType(1)),
            new("read_data", HwPortDirection.Output, new HwBitVectorType(8))
        ];
        var ram = new HwRam1R1WNode("ram", memory, "clk", "read_address", "read_enable",
            "write_address", "write_data", "write_enable",
            ImmutableArray.CreateRange(Enumerable.Range(0, memory.Depth).Select(i => (byte)i)), origin);
        var moduleContract = new HwHardwareContract("bounded-ram-reader-test-v1", HwModuleKind.Memory,
            ports, new HwTimingContract(1, 1, "clk"), Memory: memory);
        var module = new HwModule("top", "top", ports,
            [ram, new HwOutputDriveNode("drive", "read_data", "ram", origin)], [],
            moduleContract, origin, ClockDomains: [new HwClockDomain("clk", HwClockEdge.Rising, null)]);
        var design = new HwDesign("hwir/v0.2", "top", [module],
            new HwToolchainIdentity("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W,
                "circt"), []);

        byte[] payload = BankedRamDesignCodecV2.Serialize(design, CancellationToken.None);
        HwValidationResult accepted = BankedRamValidatedDesignReaderV2.Read(payload);
        Check(accepted.Accepted && accepted.Validated is not null &&
            accepted.Validated.Design.SchemaVersion == "hwir/v0.2" &&
            accepted.Validated.Design.Modules.Single().Nodes.OfType<HwRam1R1WNode>().Single()
                .InitialBytes.SequenceEqual(ram.InitialBytes) &&
            accepted.Validated.CanonicalDigest.Length == 64,
            "strict v0.2 reader admits a pinned bounded 1R1W RAM profile fixture: " +
            string.Join("; ", accepted.Diagnostics.Select(d => d.Code + " " + d.Message)));

        var unsupported = design with
        {
            Toolchain = design.Toolchain with { HardwareLanguageProfile = "hwp-banked-v2" }
        };
        HwValidationResult refused = BankedRamValidatedDesignReaderV2.Read(
            BankedRamDesignCodecV2.Serialize(unsupported, CancellationToken.None));
        Check(!refused.Accepted && refused.Validated is null && refused.Diagnostics.Count > 0,
            "strict v0.2 reader refuses a profile without bounded-RAM semantics");
        Console.WriteLine("FG-AUD-33 v0.2 bounded 1R1W semantic reader admission/refusal PASS " +
            "(synthetic local profile fixture; not banked-64KiB, runtime, or qualification)");
    }

    private static void Refuses(Action action, string code, string description)
    {
        try { action(); }
        catch (HwCanonicalException error) when (error.Code == code) { return; }
        throw new InvalidOperationException($"v0.2 design codec accepted {description}");
    }

    private static void ThrowsCancellation(Action action, string description)
    {
        try { action(); }
        catch (OperationCanceledException) { return; }
        throw new InvalidOperationException($"v0.2 design codec accepted {description}");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
