using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

internal static class ChannelPublicationChecks
{
    public static async Task Run(string root, HwTargetDescription target, IReadOnlyList<CompilationStageRecord> stages)
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("A3 publication: " + detail);
        }
        static void Refuses(Action action, string detail)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("A3 expected refusal: " + detail);
        }
        var bit = new HwBitVectorType(1);
        var word = new HwBitVectorType(8);
        var origin = new HwSourceOrigin("synthetic-fixture", new string('a', 40), "fixture.cs",
            "fixtures", "Channel", "Step", new string('b', 64), HwSourceRole.Primary);
        HwPortContract[] ports = [new("clk", HwPortDirection.Input, bit, HwSignalKind.Clock, "clk"),
            new("valid", HwPortDirection.Output, bit), new("ready", HwPortDirection.Input, bit),
            new("payload", HwPortDirection.Output, word)];
        var module = new HwModule("pipe", "pipe", ports, [new HwChannelNode("channel", word, "valid", "ready", "clk", origin)],
            [], new HwHardwareContract("fixture.pipe.v1", HwModuleKind.Clocked, ports, new HwTimingContract(1, 1)),
            origin, ClockDomains: [new HwClockDomain("clk", HwClockEdge.Rising, null)]);
        HwDesign design = new("hwir/v0.1", "pipe", [module],
            new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-sync-enable-v1", "candidate"), []);
        var codec = new CanonicalHwirSerializer();
        string domainPin = codec.ComputeSha256(design);
        var validated = new HwValidatedDesign(design, domainPin, []);
        byte[] wire = codec.Serialize(validated);
        var intent = new HwSequentialIntentV1(HwSequentialIntentPreflight.ContractVersion, domainPin, new string('c', 64),
            [new("pipe", "clk", HwClockEdge.Rising, null, null, null)], [],
            [new("pipe", "channel", "payload", "valid", "ready", true)]);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        options.Converters.Add(new JsonStringEnumConverter());
        byte[] source = JsonSerializer.SerializeToUtf8Bytes(intent, options);
        var supplement = new StudioSupplementArtifact("canonical-root", StudioArtifactKind.HardwareIr,
            "canonical-root.json", wire, Hash(wire));
        var plain = new StudioCompilerPublicationRequest("a3-fixture", "Synthetic channel", "plain",
            validated, target, stages, Supplements: [supplement])
        { IncludeStructuralGraph = true, StructuralGraphFormat = StudioVisualizationSchemas.GraphV2,
          StructuralGraphRootArtifactId = supplement.Id };
        var opted = plain with { BuildId = "opted" };
        opted = opted.WithPinnedChannelIntent(source, Hash(source));
        Check(opted.Supplements?.Count == 3 && plain.Supplements?.Count == 1, "immutable paired preparation");
        Refuses(() => plain.WithPinnedChannelIntent(source, new string('0', 64)), "source pin");
        Refuses(() => opted.WithPinnedChannelIntent(source, Hash(source)), "duplicate artifacts");
        Refuses(() => (plain with { IncludeStructuralGraph = false }).WithPinnedChannelIntent(source, Hash(source)), "opt-in");
        byte[] changed = wire.ToArray();
        changed[^1] ^= 1;
        Refuses(() => (plain with { Supplements = [supplement with { Bytes = changed, Sha256 = Hash(changed) }] })
            .WithPinnedChannelIntent(source, Hash(source)), "rehashed wrong canonical root");
        string dir = Path.Combine(root, "a3-publication");
        Directory.CreateDirectory(dir);
        var publisher = new StudioSnapshotPublisher();
        var first = await publisher.PublishAsync(plain, dir);
        byte[] previous = File.ReadAllBytes(first.StableManifestPath);
        using (var doc = JsonDocument.Parse(previous))
            Check(!doc.RootElement.GetProperty("artifacts").EnumerateArray().Any(a =>
                a.GetProperty("id").GetString() == "csharp-hls-channel-intent"), "ordinary export has no sidecar");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try
            {
                await publisher.PublishAsync(opted, dir, cancelled.Token);
                throw new Exception("A3 cancelled publication succeeded.");
            }
            catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        }
        Check(File.ReadAllBytes(first.StableManifestPath).SequenceEqual(previous), "cancel preserves pointer");
        var result = await publisher.PublishAsync(opted with { ExpectedManifestSha256 = first.ManifestSha256 }, dir);
        using (var doc = JsonDocument.Parse(File.ReadAllBytes(result.StableManifestPath)))
        {
            var artifacts = doc.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
            foreach (string id in new[] { "csharp-hls-sequential-intent", "csharp-hls-channel-intent" })
            {
                var entry = artifacts.Single(a => a.GetProperty("id").GetString() == id);
                byte[] stored = File.ReadAllBytes(Path.Combine(dir, entry.GetProperty("relativePath").GetString()!));
                Check(Hash(stored) == entry.GetProperty("sha256").GetString(), "indexed bytes match " + id);
                if (id == "csharp-hls-sequential-intent") Check(stored.SequenceEqual(source), "exact source retained");
                else
                {
                    using var sidecar = JsonDocument.Parse(stored);
                    Check(sidecar.RootElement.GetProperty("canonicalHwirSha256").GetString() == domainPin &&
                        sidecar.RootElement.GetProperty("sequentialIntentSha256").GetString() == Hash(source),
                        "sidecar binds independent source and domain HWIR");
                }
            }
        }
        Console.WriteLine("A3 opt-in paired publication and refusal PASS");
    }
}
