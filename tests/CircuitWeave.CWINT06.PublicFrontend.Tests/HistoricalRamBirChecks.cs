using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;

internal static class HistoricalRamBirChecks
{
    public static void Run()
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static void Check(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("SEM2 historical replay: " + detail);
        }
        string dir = Path.Combine(AppContext.BaseDirectory, "fixtures", "sem2-df4edbc");
        byte[] source = File.ReadAllBytes(Path.Combine(dir, "MemoryFixture.cs.txt"));
        byte[] bir = File.ReadAllBytes(Path.Combine(dir, "memory-bir.json"));
        byte[] metadata = File.ReadAllBytes(typeof(object).Assembly.Location);
        Check(Hash(source) == "493f527fc175bb15c7fccd9dc89df2cabfd62310dc569f93290fdf4a1e771ac6" &&
            Hash(metadata) == "7a814fec49febc8ab284bfebc59c4cc4bd0cdda9786099012937b86944a99d44" &&
            Hash(bir) == "7b7763a096485e80248cde1c060e1c67746102c1bb1899015fd17d11887f1d5f", "source/metadata/BIR pins");
        using var envelope = JsonDocument.Parse(bir);
        var root = envelope.RootElement;
        byte[] boundary = root.GetProperty("Boundary").GetBytesFromBase64();
        using var typed = JsonDocument.Parse(boundary);
        Check(root.GetProperty("Schema").GetString() == "circuitweave.memory-materialization-input/v2" &&
            typed.RootElement.GetProperty("schemaVersion").GetInt32() == 3 &&
            Hash(boundary) == "7043eb46ed5b398a57374b7980408861d1924c6c6bc287fa8c62db6045e6e0a1", "typed boundary pin");
        var inputs = new PinnedRoslynCandidateInputs("MemoryFixture.cs", "MemoryFixture",
            [("MemoryFixture.cs", source, Hash(source))], [("refs/core.dll", metadata, Hash(metadata))]);
        var binding = inputs.DescribeSource("historical-fixture", "0123456789abcdef0123456789abcdef01234567",
            "MemoryFixture", "Step", ["byte[]", "byte[]", "System.Byte"], "System.Byte");
        var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data",
            new byte[] { 1, 2, 3, 4 }, new Dictionary<int, ReadOnlyMemory<byte>> { [1] = new byte[] { 4, 3, 2, 1 } },
            HardwareMemoryAliasing.Disjoint, new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"));
        IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
        Check(frontend.GetMemoryBirSha256(request, bir, default) == Hash(boundary), "opened boundary identity");
        var replay = frontend.MaterializeMemoryBir(request, bir, default);
        Check(replay.Accepted && replay.Validated?.CanonicalDigest ==
            "43c53ae54aeda67f2a916f8bb3d43499bcca20895998c3ef162609708b5e343e", "historical canonical HWIR");
        try
        {
            frontend.MaterializeMemoryBir(request with { SemanticSnapshotSha256 = new string('0', 64) }, bir, default);
            throw new InvalidOperationException("Unbound historical checkpoint accepted as snapshot-bound.");
        }
        catch (InvalidDataException) { }
        Console.WriteLine("SEM2 historical df4edbc typed v3 boundary replay PASS");
    }
}
