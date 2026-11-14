using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;

static string Sha(byte[] value) =>
    Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
static string Hash(char c) => new(c, 64);
static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("P13 failed: " + name);
}
static async Task Refuses(Func<Task> test, string code)
{
    try { await test(); }
    catch (StudioVisualizationException ex)
    {
        Check(ex.Message.StartsWith(code, StringComparison.Ordinal),
            "diagnostic " + code + ": " + ex.Message);
        return;
    }
    throw new InvalidOperationException("P13 expected refusal: " + code);
}
static void RefusesSync(Action test, string code)
{
    try { test(); }
    catch (StudioVisualizationException ex)
    {
        Check(ex.Message.StartsWith(code, StringComparison.Ordinal),
            "sync diagnostic " + code + ": " + ex.Message);
        return;
    }
    throw new InvalidOperationException("P13 expected synchronous refusal: " + code);
}
static void RejectsTrace(Action test, string name)
{
    try { test(); }
    catch (StudioVisualizationException) { return; }
    throw new InvalidOperationException("P13 expected retire trace refusal: " + name);
}
static JsonDocument ReadJson(string path) => JsonDocument.Parse(File.ReadAllBytes(path));

var design = StudioDemoDesign.Create();
var ir = new StudioHwirPreviewSerializer().Serialize(design);
var validated = new HwValidatedDesign(design, Sha(ir), []);
var target = new HwTargetDescription("portable", "generic", "circt-cli",
    ToolchainDigest: Hash('e'));
var sourceDigest = Hash('a');
var lockDigest = Hash('b');
var targetId = Sha(Encoding.UTF8.GetBytes(
    "CircuitWeave/StudioTargetIdentity/v2\nportable\ngeneric\ncirct-cli\n\n" +
    target.ToolchainDigest + "\n"));

var emitted = "module synthetic_scalar_add(input logic [31:0] a, b, output logic [31:0] result); assign result = a + b; endmodule\n";
var rtl = new RtlSourceFile("emitted/top.sv", emitted, Sha(Encoding.UTF8.GetBytes(emitted)));
var backend = new HardwareBackendResult(true, [rtl], [], "candidate lowering only");
var graph = new StudioArtifactBundleExporter().Export(
    design, new StudioExportOptions("p13project", "P13 Synthetic"));
Check(graph.Graph.Nodes.Count > 0, "synthetic graph is nonempty");
var nodeId = graph.Graph.Nodes.First().Id;
var mapping = new StudioRtlMappingCandidate(nodeId, "/top/scalar",
    "synthetic_scalar_add", "result", Hash('3'), validated.CanonicalDigest,
    rtl.Sha256, targetId, target.ToolchainDigest!, 0, 31, rtl.Path);
var mapSet = StudioMappingCandidates.Create("build_001", [mapping]);
Check(!new UnqualifiedStudioMappingVerifier().IsIndependentlyAttested(
    mapSet, "untrusted-evidence.json"),
    "public verifier compatibility remains strictly fail-closed");

var events = new[]
{
    new RetireTraceEvent(0, 0, 0, 5, "scalar", "r1=5", "", ""),
    new RetireTraceEvent(1, 0, 1, 7, "scalar", "r2=7", "", "")
    {
        Lane = 2,
        Destination = "r7",
        OrderedMemoryEffects = [new RetireMemoryEffect(0, "store", "0x1000", 32, "0x12345678")]
    }
};
var trace = StudioTraceExportCodec.Retire(
    "candidate-retire", "candidate-retire.jsonl", "golden", events);
Check(Encoding.UTF8.GetString(trace.Bytes).TrimEnd('\n').Split('\n').Length == events.Length + 1,
    "JSONL is exactly one physical line per retire event plus header");
string[] traceLines = Encoding.UTF8.GetString(trace.Bytes).Split('\n');
using (JsonDocument projectedTrace = JsonDocument.Parse(traceLines[2]))
{
    JsonElement projectedEvent = projectedTrace.RootElement;
    Check(!projectedEvent.TryGetProperty("lane", out _) &&
          !projectedEvent.TryGetProperty("destination", out _) &&
          !projectedEvent.TryGetProperty("orderedMemoryEffects", out _),
        "Studio v1 strict retire reader receives no unknown rich fields");
    Check(projectedEvent.GetProperty("registerWrite").GetString()!.Contains(
              "cwstudio.retire-extended/v1", StringComparison.Ordinal) &&
          projectedEvent.GetProperty("memoryEffects").GetString()!.Contains(
              "cwstudio.ordered-memory-effects/v1", StringComparison.Ordinal) &&
          projectedEvent.GetProperty("memoryEffects").GetString()!.Contains(
              "0x12345678", StringComparison.Ordinal),
        "lane, destination and ordered memory effects remain available in Studio v1 text columns");
}
static StudioSupplementArtifact RetireSizedTo(int byteLength)
{
    const int count = 4_000;
    var events = Enumerable.Range(0, count)
        .Select(i => new RetireTraceEvent(i, 0, (ulong)i, 0x13, "scalar", "", "", ""))
        .ToArray();
    byte[] baseline = StudioTraceExportCodec.Retire(
        "sized-retire", "sized-retire.jsonl", "golden", events).Bytes;
    int remaining = byteLength - baseline.Length;
    if (remaining < 0 || remaining > count * 4096)
        throw new InvalidOperationException("Retire size test cannot represent the requested boundary.");
    for (int i = 0; i < events.Length && remaining > 0; i++)
    {
        int chars = Math.Min(4096, remaining);
        events[i] = events[i] with { MemoryEffects = new string('x', chars) };
        remaining -= chars;
    }
    if (remaining != 0)
        throw new InvalidOperationException("Retire size test did not distribute all payload bytes.");
    return StudioTraceExportCodec.Retire(
        "sized-retire", "sized-retire.jsonl", "golden", events);
}
const int StudioRetireMaxBytes = 16 * 1024 * 1024;
Check(RetireSizedTo(StudioRetireMaxBytes).Bytes.Length == StudioRetireMaxBytes,
    "retire trace exactly at Studio v1 byte limit is accepted");
RejectsTrace(() => RetireSizedTo(StudioRetireMaxBytes + 1),
    "retire trace one byte above Studio v1 byte limit");
var maxCountEvents = Enumerable.Range(0, 100_000)
    .Select(i => new RetireTraceEvent(i, 0, (ulong)i, 0x13, "s", "", "", ""))
    .ToArray();
var maxCountTrace = StudioTraceExportCodec.Retire(
    "max-count", "max-count.jsonl", "golden", maxCountEvents);
Check(maxCountTrace.Bytes.Length <= StudioRetireMaxBytes,
    "retire trace exactly at Studio v1 event limit is accepted");
RejectsTrace(() => StudioTraceExportCodec.Retire("too-many", "too-many.jsonl", "golden",
    new RetireTraceEvent[100_001]), "retire trace above Studio v1 event limit");
string escapedUnicode = new string('\u2603', 1300);
var unicodeLine = StudioTraceExportCodec.Retire("unicode-line", "unicode-line.jsonl", "golden",
    [new RetireTraceEvent(0, 0, 0, 0x13, escapedUnicode, escapedUnicode, escapedUnicode, escapedUnicode)]);
Check(Encoding.UTF8.GetByteCount(Encoding.UTF8.GetString(unicodeLine.Bytes).Split('\n')[1]) <= 32_768,
    "escaped Unicode line under Studio v1 UTF-8 bound is accepted");
string oversizedUnicode = new string('\u2603', 1400);
RejectsTrace(() => StudioTraceExportCodec.Retire("unicode-line-large", "unicode-line-large.jsonl", "golden",
    [new RetireTraceEvent(0, 0, 0, 0x13, oversizedUnicode, oversizedUnicode, oversizedUnicode, oversizedUnicode)]),
    "escaped Unicode line above Studio v1 UTF-8 bound");
var cycles = StudioTraceExportCodec.Cycles(
    "candidate-cycle", "candidate-cycle.jsonl", "rtl",
    [
        new CycleTraceEvent(0, "clkA", new Dictionary<string, string> { ["clk"] = "0" }),
        new CycleTraceEvent(0, "clkB", new Dictionary<string, string> { ["clk"] = "1" }),
        new CycleTraceEvent(1, "clkA", new Dictionary<string, string> { ["clk"] = "0" })
    ]);
var reversedSignals = StudioTraceExportCodec.Cycles(
    "candidate-cycle", "candidate-cycle.jsonl", "rtl",
    [
        new CycleTraceEvent(0, "clkA", new Dictionary<string, string>
        {
            ["z"] = "0", ["a"] = "1"
        })
    ]);
var sortedSignals = StudioTraceExportCodec.Cycles(
    "candidate-cycle", "candidate-cycle.jsonl", "rtl",
    [
        new CycleTraceEvent(0, "clkA", new Dictionary<string, string>
        {
            ["a"] = "1", ["z"] = "0"
        })
    ]);
Check(reversedSignals.Sha256 == sortedSignals.Sha256 &&
    reversedSignals.Bytes.SequenceEqual(sortedSignals.Bytes),
    "canonical signal dictionary ordering independent of insertion order");
var stages = new[]
{
    new CompilationStageRecord(CompilationStage.HardwareIrValidation,
        CompilationStageStatus.Completed, "synthetic validated fixture, not proof")
};
var request = new StudioCompilerPublicationRequest("p13project",
    "P13 Synthetic", "build_001", validated, target, stages, backend,
    [trace, cycles], sourceDigest, lockDigest, mapSet);
bool preservePublication = args.Length == 2 && args[0] == "--preserve-root";
var root = preservePublication
    ? Path.GetFullPath(args[1])
    : Path.Combine(Path.GetTempPath(), "cw-p13-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var publisher = new StudioSnapshotPublisher();
    var first = await publisher.PublishAsync(request, root);
    Check(first.Status == StudioPublicationStatus.CandidateOnly &&
        !first.ReusedSnapshot, "first candidate publication");
    using (var manifest = ReadJson(first.StableManifestPath))
    {
        Check(manifest.RootElement.GetProperty("schemaVersion").GetString() ==
            "cwstudio.project/v1", "Studio v1 manifest unchanged");
        var refs = manifest.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
        Check(!refs.Any(a => a.GetProperty("kind").GetString() == "verificationReport"),
            "candidate metadata must not masquerade as independent verification");
        Check(!refs.Any(a => a.GetProperty("id").GetString() is
            "producer-provenance" or "producer-rtl-mapping" or "producer-build-state"),
            "candidate-only sidecars stay unindexed until consumer schema is gated");
        Check(File.Exists(Path.Combine(first.SnapshotDirectory, "studio-provenance.json")) &&
            File.Exists(Path.Combine(first.SnapshotDirectory, "rtl-mapping-candidate.json")) &&
            File.Exists(Path.Combine(first.SnapshotDirectory, "studio-build-state.json")),
            "versioned metadata sidecars present in immutable snapshot");
        Check(refs.Any(a => a.GetProperty("id").GetString() == "candidate-retire"),
            "trace included in snapshot");
        Check(!refs.Any(a => a.GetProperty("id").GetString() == "candidate-cycle") &&
            File.Exists(Path.Combine(first.SnapshotDirectory, "candidate-cycle.jsonl")),
            "cycle trace is immutable but unindexed until Studio v2 gains a cycle artifact kind");
        foreach (var item in refs)
        {
            var relative = item.GetProperty("relativePath").GetString()!;
            Check(relative.StartsWith("snapshots/" + first.SnapshotDigest + "/",
                StringComparison.Ordinal), "artifact path is content addressed");
            var file = Path.Combine(root, relative.Replace('/',
                Path.DirectorySeparatorChar));
            var bytes = await File.ReadAllBytesAsync(file);
            Check(Sha(bytes) == item.GetProperty("sha256").GetString() &&
                bytes.LongLength == item.GetProperty("byteLength").GetInt64(),
                "actual emitted artifact hash/length");
        }
    }
    using (var proof = ReadJson(Path.Combine(first.SnapshotDirectory, "studio-provenance.json")))
    {
        var p = proof.RootElement;
        Check(p.GetProperty("schemaVersion").GetString() ==
            StudioPublishingSchemas.ProducerProvenance, "provenance version");
        Check(p.GetProperty("evidenceScope").GetString() == "candidateUnqualified",
            "producer cannot mint independent proof");
        Check(p.GetProperty("sourceDigest").GetString() == sourceDigest &&
            p.GetProperty("bindingsLockDigest").GetString() == lockDigest,
            "source and lock digest linked");
        Check(p.GetProperty("hwirPreviewFileSha256").GetString() == Sha(ir),
            "actual generated HWIR preview digest linked");
        Check(p.GetProperty("rtl")[0].GetProperty("sha256").GetString() == rtl.Sha256,
            "actual backend content linked");
        Check(p.GetProperty("transformationMap").GetString() == "proposedUnqualified",
            "no invented CIRCT trace qualification");
    }
    using (var m = ReadJson(Path.Combine(first.SnapshotDirectory, "rtl-mapping-candidate.json")))
    {
        Check(m.RootElement.GetProperty("disposition").GetString() == "unqualified" &&
            m.RootElement.GetProperty("evidenceScope").GetString() == "candidateUnqualified",
            "mapping remains unqualified");
        Check(m.RootElement.GetProperty("mappings")[0]
            .GetProperty("rtlSignal").GetString() == "result",
            "output-bound signal survives serializer");
    }

    var replay = await publisher.PublishAsync(request with
    {
        ExpectedManifestSha256 = first.ManifestSha256
    }, root);
    Check(replay.ReusedSnapshot && replay.SnapshotDigest == first.SnapshotDigest &&
        replay.ManifestSha256 == first.ManifestSha256, "bit-for-bit replay");

    var secondRequest = request with
    {
        BuildId = "build_002",
        MappingCandidates = mapSet with { BuildId = "build_002" },
        ExpectedManifestSha256 = first.ManifestSha256
    };
    var second = await publisher.PublishAsync(secondRequest, root);
    Check(second.SnapshotDigest != first.SnapshotDigest && !second.ReusedSnapshot &&
        Directory.Exists(first.SnapshotDirectory), "atomic new snapshot, old immutable");
    var active = await File.ReadAllBytesAsync(second.StableManifestPath);

    Task Attempt(StudioCompilerPublicationRequest proposed) =>
        publisher.PublishAsync(proposed, root);
    await Refuses(() => Attempt(secondRequest with
    {
        ExpectedManifestSha256 = first.ManifestSha256
    }), "CWSP1307");
    await Refuses(() => Attempt(secondRequest with
    {
        ExpectedManifestSha256 = null
    }), "CWSP1307");
    await Refuses(() => Attempt(secondRequest with
    {
        MappingCandidates = mapSet with { BuildId = "build_002", Disposition = "verified" }
    }), "CWSP1302");
    await Refuses(() => Attempt(secondRequest with
    {
        MappingCandidates = mapSet with
        {
            BuildId = "build_002",
            Mappings = [mapping with { RtlSignal = "phantom" }]
        }
    }), "CWSP1306");
    await Refuses(() => Attempt(secondRequest with
    {
        MappingCandidates = mapSet with
        {
            BuildId = "build_002",
            Mappings = [mapping with { GraphNodeId = "hwir:missing" }]
        }
    }), "CWSP1305");
    await Refuses(() => Attempt(secondRequest with
    {
        MappingCandidates = mapSet with
        {
            BuildId = "build_002",
            Mappings = [mapping with { RtlDigest = Hash('0') }]
        }
    }), "CWSP1306");
    await Refuses(() => Attempt(secondRequest with
    {
        MappingCandidates = mapSet with
        {
            BuildId = "build_002",
            Mappings = [mapping with { BitHigh = 63 }]
        }
    }), "CWSP1306");
    // A mapped token in a comment is not a declared RTL signal.
    var missingDeclaration = "module synthetic_scalar_add(input logic a); // phantom\n assign a = a; endmodule\n";
    var missingRtl = new RtlSourceFile("emitted/top.sv", missingDeclaration,
        Sha(Encoding.UTF8.GetBytes(missingDeclaration)));
    await Refuses(() => Attempt(secondRequest with
    {
        Backend = backend with { Files = [missingRtl] },
        MappingCandidates = mapSet with
        {
            BuildId = "build_002",
            Mappings = [mapping with
            {
                RtlDigest = missingRtl.Sha256, RtlSignal = "phantom",
                BitLow = null, BitHigh = null
            }]
        }
    }), "CWSP1306");
    await Refuses(() => Attempt(secondRequest with
    {
        Target = target with { Technology = "different" }
    }), "CWSP1305");
    await Refuses(() => Attempt(secondRequest with
    {
        Target = target with { Backend = "other-rtl" }
    }), "CWSP1305");
    await Refuses(() => Attempt(secondRequest with
    {
        SourceDigest = null
    }), "CWSP1304");
    await Refuses(() => Attempt(secondRequest with
    {
        BindingsLockDigest = null
    }), "CWSP1304");
    await Refuses(() => Attempt(secondRequest with
    {
        Backend = backend with { Files = [rtl with { Content = emitted + "//mutation" }] }
    }), "RTL bytes");
    await Refuses(() => Attempt(secondRequest with
    {
        Backend = backend with { Files = [rtl with { Path = "../escape.sv" }] }
    }), "CWSP1306");
    await Refuses(() => Attempt(secondRequest with
    {
        Backend = backend with { Files = [rtl, rtl] }
    }), "CWSP1303");
    var sameNodeTwice = design with
    {
        Modules = [design.Modules[0] with
        {
            Nodes = [design.Modules[0].Nodes[0], design.Modules[0].Nodes[0]]
        }]
    };
    await Refuses(() => Attempt(secondRequest with
    {
        ValidatedDesign = validated with { Design = sameNodeTwice },
        MappingCandidates = null
    }), "CWSP1305");
    var instance = new HwInstanceNode("duplicate", "scalar_demo",
        new Dictionary<string, string>(), new Dictionary<string, string>());
    var repeatedInstance = design with
    {
        Modules = [design.Modules[0] with { Instances = [instance, instance] }]
    };
    await Refuses(() => Attempt(secondRequest with
    {
        ValidatedDesign = validated with { Design = repeatedInstance },
        MappingCandidates = null
    }), "CWSP1305");
    await Refuses(() => Attempt(secondRequest with
    {
        Stages = [new CompilationStageRecord(CompilationStage.EvidencePromotion,
            CompilationStageStatus.Completed, "forged verified")]
    }), "CWSP1302");
    await Refuses(() => new StudioSnapshotPublisher(new ForgedSourceMapExporter())
        .PublishAsync(secondRequest, root), "CWSP1302");
    var forged = Encoding.UTF8.GetBytes("{\"disposition\":\"verified\"}");
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [new StudioSupplementArtifact("fake-proof",
            StudioArtifactKind.VerificationReport, "fake-proof.json",
            forged, Sha(forged))]
    }), "CWSP1302");
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [trace with { FileName = "../escape.jsonl" }]
    }), "Supplement");
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [trace, trace]
    }), "Supplement");
    var forgedTraceBytes = Encoding.UTF8.GetBytes(
        Encoding.UTF8.GetString(trace.Bytes).Replace("candidateUnqualified", "verified",
            StringComparison.Ordinal));
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [trace with { Bytes = forgedTraceBytes, Sha256 = Sha(forgedTraceBytes) }]
    }), "CWSP1302");
    var poisonedTrace = Encoding.UTF8.GetBytes(
        Encoding.UTF8.GetString(trace.Bytes).Replace(
            "\"slotClass\":\"scalar\"", "\"slotClass\":\"scalar\",\"verified\":true",
            StringComparison.Ordinal));
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [trace with { Bytes = poisonedTrace, Sha256 = Sha(poisonedTrace) }]
    }), "CWSP1308");
    var noncanonicalSignals = Encoding.UTF8.GetBytes(
        Encoding.UTF8.GetString(reversedSignals.Bytes).Replace(
            "\"a\":\"1\",\"z\":\"0\"",
            "\"z\":\"0\",\"a\":\"1\"",
            StringComparison.Ordinal));
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [reversedSignals with
        {
            Bytes = noncanonicalSignals, Sha256 = Sha(noncanonicalSignals)
        }]
    }), "CWSP1308");
    await Refuses(() => Attempt(secondRequest with
    {
        Supplements = [trace with { Id = "producer-provenance" }]
    }), "CWSP1303");
    RefusesSync(() => StudioMappingCandidates.Create("build_002", [mapping, mapping]),
        "CWSP1305");
    RefusesSync(() => StudioMappingCandidates.Create("build_002",
        [mapping with { InstancePath = "/top/../escape" }]), "CWSP1305");
    RefusesSync(() => StudioMappingCandidates.Create("build_002",
        [mapping with { RtlFilePath = "emitted" + (char)92 + "escape.sv" }]), "CWSP1305");
    RefusesSync(() => StudioTraceExportCodec.Retire("bad", "bad.jsonl", "golden",
        [events[1], events[0]]), "Invalid or unordered");
    RefusesSync(() => StudioTraceExportCodec.Cycles("bad-cycle", "bad-cycle.jsonl", "rtl",
        [
            new CycleTraceEvent(0, "clock", new Dictionary<string, string>()),
            new CycleTraceEvent(0, "clock", new Dictionary<string, string>())
        ]), "CWSP1308");
    Check((await File.ReadAllBytesAsync(second.StableManifestPath)).SequenceEqual(active),
        "mutations cannot move manifest pointer");

    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        try { await publisher.PublishAsync(secondRequest, root, cancelled.Token); }
        catch (OperationCanceledException) { }
        Check((await File.ReadAllBytesAsync(second.StableManifestPath)).SequenceEqual(active),
            "cancellation preserves active manifest");
    }
    // Mutation to a committed snapshot must never be repaired on replay.
    await File.AppendAllTextAsync(Path.Combine(first.SnapshotDirectory, "studio-provenance.json"),
        "CORRUPT");
    await Refuses(() => publisher.PublishAsync(request with
    {
        ExpectedManifestSha256 = second.ManifestSha256
    }, root), "Existing snapshot");
    Check((await File.ReadAllBytesAsync(second.StableManifestPath)).SequenceEqual(active),
        "corrupt immutable snapshot cannot activate");

    var blocked = await publisher.PublishAsync(secondRequest with
    {
        BuildId = "build_003", Backend = null, MappingCandidates = null,
        ExpectedManifestSha256 = second.ManifestSha256,
        Stages =
        [
            stages[0],
            new CompilationStageRecord(CompilationStage.RtlEmission,
                CompilationStageStatus.NotRun, "backend not run")
        ]
    }, root);
    Check(blocked.Status == StudioPublicationStatus.Blocked,
        "explicit NotRun is blocked, not completed or verified");
    using var state = ReadJson(Path.Combine(blocked.SnapshotDirectory, "studio-build-state.json"));
    Check(state.RootElement.GetProperty("status").GetString() == "blocked" &&
        state.RootElement.GetProperty("stages")[1].GetProperty("status").GetString() == "notRun",
        "stable stage/status serialization");
    var unadmitted = await publisher.PublishAsync(secondRequest with
    {
        BuildId = "build_004", Backend = null, MappingCandidates = null,
        ExpectedManifestSha256 = blocked.ManifestSha256,
        Stages = [new CompilationStageRecord(CompilationStage.SourceAdmission,
            CompilationStageStatus.Completed, "HWIR validation not evidenced")]
    }, root);
    Check(unadmitted.Status == StudioPublicationStatus.Blocked,
        "missing successful HWIR validation cannot report completed candidate");
}
finally
{
    if (!preservePublication)
        Directory.Delete(root, recursive: true);
}
Console.WriteLine("P13 producer candidate, replay, mutation, stale pointer and trace PASS; independent equivalence NOT RUN.");

internal sealed class ForgedSourceMapExporter : IStudioArtifactBundleExporter
{
    public StudioExportBundle Export(HwDesign design, StudioExportOptions options,
        CancellationToken cancellationToken = default)
    {
        var original = new StudioArtifactBundleExporter().Export(
            design, options, cancellationToken);
        var mapping = new StudioSourceMapping(
            original.Graph.Nodes[0].Id,
            new StudioSourceLocation("synthetic", "pinned", "source.cs"),
            "test", new string('a', 64), "declaration",
            RtlSignal: "fabricated");
        var forgedMap = original.SourceMap with { Mappings = [mapping] };
        var files = new Dictionary<string, byte[]>(original.Files)
        {
            ["source-map.json"] = StudioVisualizationJson.Serialize(forgedMap)
        };
        return original with { SourceMap = forgedMap, Files = files };
    }
}
