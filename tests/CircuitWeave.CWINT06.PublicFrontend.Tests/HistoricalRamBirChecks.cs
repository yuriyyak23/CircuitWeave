using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Collections.Immutable;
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
        RamImageLineageChecks.Run(frontend, request);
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
        try
        {
            frontend.MaterializeMemoryBir(request with
            {
                Source = request.Source with { SymbolDigest = new string('0', 64) }
            }, bir, default);
            throw new InvalidOperationException("Historical checkpoint accepted a substituted source symbol identity.");
        }
        catch (InvalidDataException) { }
        byte[] damagedBir = bir.ToArray();
        damagedBir[damagedBir.Length / 2] ^= 1;
        try
        {
            frontend.MaterializeMemoryBir(request, damagedBir, default);
            throw new InvalidOperationException("Historical checkpoint accepted modified retained bytes.");
        }
        catch (InvalidDataException) { }
        CheckSpanRefusals(frontend, request, bir);
        CheckBoundSnapshot(frontend, request);
        RunVersion2(metadata);
        Console.WriteLine("SEM2 historical df4edbc typed v3 boundary replay PASS");
    }

    private static void CheckBoundSnapshot(IPersistentHardwareMemoryFrontend frontend, HardwareMemoryBirRequest request)
    {
        // Synthetic source fixture, issued through the actual frontend.
        var bound = request with { SemanticSnapshotSha256 = new string('a', 64), RequireFrontendInputPin = true };
        var extracted = frontend.ExtractMemoryBir(bound, default);
        byte[] bytes = extracted.Bir ?? throw new InvalidOperationException("Bound synthetic BIR extraction failed.");
        var result = frontend.MaterializeMemoryBir(bound, bytes, default);
        if (!result.Accepted) throw new InvalidOperationException("Bound synthetic replay failed.");
        string birPin = extracted.BirSha256 ?? throw new InvalidOperationException("Missing BIR pin.");
        if (frontend.GetMemoryBirSha256(bound, bytes, default) != birPin)
            throw new InvalidOperationException("Bound BIR identity changed.");
        if (frontend.OpenTransaction(bound, bytes, birPin) is null)
            throw new InvalidOperationException("Bound cyclic transaction did not open.");

        // A non-JSON nested boundary makes the refusal order observable.
        var damaged = JsonNode.Parse(bytes)!.AsObject();
        damaged["Input"]!["Boundary"] = Convert.ToBase64String([0xFF, 0x00]);
        try
        {
            frontend.OpenTransaction(bound, JsonSerializer.SerializeToUtf8Bytes(damaged), birPin);
            throw new InvalidOperationException("Substituted nested BIR accepted.");
        }
        catch (InvalidDataException error) when (error.Message == "Replay requires the pinned semantic BIR.") { }

        static void Refuses(IPersistentHardwareMemoryFrontend frontend, HardwareMemoryBirRequest request, byte[] payload)
        {
            try { frontend.MaterializeMemoryBir(request, payload, default); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Bound synthetic replay accepted substituted inputs.");
        }
        Refuses(frontend, bound with { SemanticSnapshotSha256 = new string('b', 64) }, bytes);
        Refuses(frontend, bound with { RequireFrontendInputPin = false }, bytes);
        foreach (string field in new[] { "Schema", "SemanticSnapshotSha256", "FrontendInputsSha256" })
        foreach (JsonNode? value in new JsonNode?[] { null, JsonValue.Create(42), new JsonArray(), new JsonObject() })
        {
            var malformed = JsonNode.Parse(bytes)!.AsObject();
            malformed[field] = value?.DeepClone();
            Refuses(frontend, bound, JsonSerializer.SerializeToUtf8Bytes(malformed));
        }
        var envelope = JsonNode.Parse(bytes)!.AsObject();
        envelope["FrontendInputsSha256"] = new string('0', 64);
        Refuses(frontend, bound, JsonSerializer.SerializeToUtf8Bytes(envelope));
        envelope = JsonNode.Parse(bytes)!.AsObject();
        var input = envelope["Input"]!.AsObject();
        var boundary = JsonNode.Parse(Convert.FromBase64String(input["Boundary"]!.GetValue<string>()))!.AsObject();
        boundary["exactSymbol"] = "foreign-symbol";
        input["Boundary"] = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(boundary));
        try
        {
            frontend.MaterializeMemoryBir(bound, JsonSerializer.SerializeToUtf8Bytes(envelope), default);
            throw new InvalidOperationException("Foreign canonical boundary accepted.");
        }
        catch (InvalidDataException error) when (error.Message == "Memory checkpoint differs from its pinned source projection.") { }

        envelope = JsonNode.Parse(bytes)!.AsObject();
        envelope["Input"]!["OrderedInputPorts"]![0] = "foreign_port";
        try
        {
            frontend.MaterializeMemoryBir(bound, JsonSerializer.SerializeToUtf8Bytes(envelope), default);
            throw new InvalidOperationException("Foreign checkpoint interface accepted.");
        }
        catch (InvalidDataException error) when (error.Message == "Memory checkpoint interface differs from its pinned source projection.") { }
    }

    private static void CheckSpanRefusals(IPersistentHardwareMemoryFrontend frontend,
        HardwareMemoryBirRequest request, byte[] pinnedFixture)
    {
        static byte[] Mutate(byte[] source, Action<JsonObject> mutate)
        {
            JsonObject envelope = JsonNode.Parse(source)!.AsObject();
            byte[] boundaryBytes = Convert.FromBase64String(envelope["Boundary"]!.GetValue<string>());
            JsonObject boundary = JsonNode.Parse(boundaryBytes)!.AsObject();
            JsonArray operations = boundary["memoryOperations"]!.AsArray();
            JsonObject origin = operations[0]!["origin"]!.AsObject();
            mutate(origin);
            envelope["Boundary"] = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(boundary));
            return JsonSerializer.SerializeToUtf8Bytes(envelope);
        }

        static void Refuses(IPersistentHardwareMemoryFrontend frontend, HardwareMemoryBirRequest request,
            byte[] payload, string detail)
        {
            try
            {
                frontend.MaterializeMemoryBir(request, payload, default);
                throw new InvalidOperationException("SEM2 synthetic source span: accepted " + detail + ".");
            }
            catch (InvalidDataException) { }
        }

        Refuses(frontend, request, Mutate(pinnedFixture,
            origin => origin["sourceSha256"] = new string('0', 64)), "a mismatched source tree SHA");
        Refuses(frontend, request, Mutate(pinnedFixture,
            origin => origin["path"] = "MissingTree.cs"), "an origin in a missing pinned tree");
        Refuses(frontend, request, Mutate(pinnedFixture,
            origin => origin["start"] = int.MaxValue), "an out-of-range source span");
    }

    private static void RunVersion2(byte[] metadata)
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static void Check(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("SEM2 historical v2: " + detail);
        }
        string dir = Path.Combine(AppContext.BaseDirectory, "fixtures", "sem2-2304b5c");
        byte[] source = File.ReadAllBytes(Path.Combine(dir, "MemoryFixture.cs.txt"));
        byte[] bir = File.ReadAllBytes(Path.Combine(dir, "memory-bir.json"));
        Check(Hash(source) == "18d5a41f060f4c6d9b0639376ff12df02e031358d606bdbe4ca72e17d60d720a" &&
            Hash(metadata) == "7a814fec49febc8ab284bfebc59c4cc4bd0cdda9786099012937b86944a99d44" &&
            Hash(bir) == "cdafbb05b7cc6aa7bb84fae1d3e9091134994edbb12ad5dd5a4b45822c0f9c87", "source/metadata/BIR pins");
        using var envelope = JsonDocument.Parse(bir);
        byte[] boundary = envelope.RootElement.GetProperty("Boundary").GetBytesFromBase64();
        using var typed = JsonDocument.Parse(boundary);
        Check(typed.RootElement.GetProperty("schemaVersion").GetInt32() == 2 &&
            Hash(boundary) == "f1848674190d55251a6b04a16690798e7909a537c82a48134a6cf7f6b61e5507", "typed boundary pin");
        var inputs = new PinnedRoslynCandidateInputs("MemoryFixture.cs", "MemoryFixture",
            [("MemoryFixture.cs", source, Hash(source))], [("refs/core.dll", metadata, Hash(metadata))]);
        var binding = inputs.DescribeSource("historical-fixture", "0123456789abcdef0123456789abcdef01234567",
            "MemoryFixture", "Step", ["MemoryFixture.Counter", "byte[]", "byte[]", "System.Byte"], "System.Byte");
        var request = new HardwareMemoryBirRequest(binding, "ram", "ram-step", "clk", "read_data",
            new byte[] { 1, 2, 3, 4 }, new Dictionary<int, ReadOnlyMemory<byte>> { [2] = new byte[] { 4, 3, 2, 1 } },
            HardwareMemoryAliasing.Disjoint, new("11.0.101", "15.0", HwClockedProfiles.BoundedRam1R1W, "fixture", "1.0"))
        { Receivers = [new RamReceiverImage(0, "counter", ImmutableSortedDictionary<string, int>.Empty.Add("Value", 7))] };
        IPersistentHardwareMemoryFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
        Check(frontend.GetMemoryBirSha256(request, bir, default) == Hash(boundary), "opened boundary identity");
        var replay = frontend.MaterializeMemoryBir(request, bir, default);
        Check(replay.Accepted && replay.Validated?.CanonicalDigest ==
            "2ad2d5e3ce6765bdc0752b999f7244665a44fc681085b6c5d76d83f1221507ee", "historical canonical HWIR");
        try
        {
            frontend.MaterializeMemoryBir(request with { SemanticSnapshotSha256 = new string('0', 64) }, bir, default);
            throw new InvalidOperationException("Unbound v2 checkpoint accepted as snapshot-bound.");
        }
        catch (InvalidDataException) { }
        try
        {
            frontend.MaterializeMemoryBir(request with
            {
                Source = request.Source with { SymbolDigest = new string('0', 64) }
            }, bir, default);
            throw new InvalidOperationException("Historical v2 checkpoint accepted a substituted source symbol identity.");
        }
        catch (InvalidDataException) { }
        byte[] damagedBir = bir.ToArray();
        damagedBir[damagedBir.Length / 2] ^= 1;
        try
        {
            frontend.MaterializeMemoryBir(request, damagedBir, default);
            throw new InvalidOperationException("Historical v2 checkpoint accepted modified retained bytes.");
        }
        catch (InvalidDataException) { }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            frontend.MaterializeMemoryBir(request, bir, cancelled.Token);
            throw new InvalidOperationException("Cancelled historical v2 replay succeeded.");
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        Console.WriteLine("SEM2 historical 2304b5c typed v2 boundary replay PASS");
    }
}
