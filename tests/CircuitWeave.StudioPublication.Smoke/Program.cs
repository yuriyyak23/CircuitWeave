using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("Studio publication smoke: " + message);
}
static string Sha(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static async Task Refuse(Func<Task> action, string reason)
{
    try { await action(); }
    catch (StudioVisualizationException) { return; }
    throw new InvalidOperationException("Expected publication refusal: " + reason);
}
static void RefuseSync(Action action, string reason)
{
    try { action(); }
    catch (StudioVisualizationException) { return; }
    throw new InvalidOperationException("Expected refusal: " + reason);
}

HwDesign design = StudioDemoDesign.Create();
byte[] irBytes = new StudioHwirPreviewSerializer().Serialize(design);
HwValidatedDesign validated = new HwValidatedDesign(design, Sha(irBytes), []);
HwTargetDescription target = new HwTargetDescription("portable", "generic", "circt-cli");
string rtlText = "module synthetic_scalar_add(input logic [31:0] a, b, output logic [31:0] result); assign result = a + b; endmodule\n";
RtlSourceFile rtl = new RtlSourceFile("source/scalar.sv", rtlText, Sha(Encoding.UTF8.GetBytes(rtlText)));
HardwareBackendResult backend = new HardwareBackendResult(true, [rtl], [], "candidate-only");
string vcdText = "$scope module synthetic $end\n$var wire 1 ! clk $end\n$upscope $end\n$enddefinitions $end\n#0\n0!\n";
byte[] vcd = Encoding.UTF8.GetBytes(vcdText);
StudioSupplementArtifact trace = StudioTraceExportCodec.Retire("retire-golden", "golden-retire.jsonl", "golden",
    [new RetireTraceEvent(0, 0, 0, 5, "scalar", "r1=5", "", ""),
     new RetireTraceEvent(1, 0, 4, 6, "scalar", "r2=6", "", "")]);
StudioSupplementArtifact extra = new StudioSupplementArtifact("wave-rtl", StudioArtifactKind.VcdWaveform,
    "simulation.vcd", vcd, Sha(vcd));
byte[] policyResultBytes = Encoding.UTF8.GetBytes("{\"schemaVersion\":\"circuitweave.csharp-hls-run-policy/v1\",\"runId\":\"bound-run\",\"requestedMode\":\"Prototype\",\"effectiveMode\":\"Prototype\",\"snapshotSha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"producerId\":\"bound-producer\",\"semanticProfile\":\"scalar-static-root-v1\",\"disposition\":\"CandidateOnly\",\"checks\":[],\"stageResults\":[]}");
StudioSupplementArtifact policyResultArtifact = new("csharp-hls-run-policy", StudioArtifactKind.CandidateRunProvenance,
    "csharp-hls-run-policy.v1.json", policyResultBytes, Sha(policyResultBytes));
StudioCompilerPublicationRequest request = new StudioCompilerPublicationRequest(
    "hybridcpu-demo", "HybridCPU synthetic", "build_001", validated, target,
    [new CompilationStageRecord(CompilationStage.HardwareIrValidation,
        CompilationStageStatus.Completed, "synthetic test-owned design; no independent admission")],
    backend, [extra, trace, policyResultArtifact]);

string root = Path.Combine(Path.GetTempPath(), "cw-studio-publish-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    StudioSnapshotPublisher publisher = new StudioSnapshotPublisher();
    StudioPublicationReceipt result1 = await publisher.PublishAsync(request, root);
    Check(!result1.ReusedSnapshot, "first snapshot materialized");
    byte[] samePointer = await File.ReadAllBytesAsync(result1.StableManifestPath);
    using (JsonDocument proposedDocument = JsonDocument.Parse(samePointer))
    {
        StudioProjectManifest proposed = JsonSerializer.Deserialize<StudioProjectManifest>(samePointer,
            StudioVisualizationJson.Options) ?? throw new InvalidDataException("Published manifest fixture is missing.");
        MethodInfo reconcile = typeof(StudioSnapshotPublisher).GetMethod("ConfirmPointerAfterMoveErrorAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        bool uncertain = false;
        try
        {
            await (Task<bool>)reconcile.Invoke(null, [root, result1.StableManifestPath, samePointer,
                proposed, samePointer, Sha(samePointer), new IOException("synthetic move error"), null])!;
        }
        catch (CompilerPublicationUnconfirmedException) { uncertain = true; }
        Check(uncertain, "identical pre-existing pointer remains CommitUnknown without original proposal identity");
    }
    Check(result1.Status == StudioPublicationStatus.CandidateOnly, "never promote verified");
    Check(result1.StableManifestPath == Path.Combine(root, "studio.project.json"),
        "stable Studio watcher path");
    Check(File.Exists(Path.Combine(result1.SnapshotDirectory, "hwir-preview.json")),
        "HWIR committed to immutable snapshot");
    Check(File.Exists(Path.Combine(result1.SnapshotDirectory, "studio-build-state.json")),
        "recorded compiler stage status");
    Check(File.Exists(Path.Combine(result1.SnapshotDirectory, "studio.project.json")),
        "snapshot self-contained project manifest");

    using JsonDocument manifest = JsonDocument.Parse(await File.ReadAllBytesAsync(result1.StableManifestPath));
    Check(manifest.RootElement.GetProperty("schemaVersion").GetString() == "cwstudio.project/v1",
        "Studio v1 exact manifest contract");
    Check(manifest.RootElement.GetProperty("defaultGraphArtifactId").GetString() == "hwir",
        "Studio importer default HWIR id");
    JsonElement[] artifacts = manifest.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
    Check(artifacts.Any(x => x.GetProperty("kind").GetString() == "systemVerilog"),
        "real backend bytes represented as candidate SystemVerilog");
    Check(artifacts.Any(x => x.GetProperty("kind").GetString() == "vcdWaveform"),
        "VCD published as trace artifact");
    Check(artifacts.Any(x => x.GetProperty("kind").GetString() == "retireTrace"),
        "Golden retire events marked as unqualified");
    JsonElement policyArtifact = artifacts.Single(x => x.GetProperty("id").GetString() == "csharp-hls-run-policy");
    string policyRelativePath = policyArtifact.GetProperty("relativePath").GetString()!;
    byte[] publishedPolicyResult = await File.ReadAllBytesAsync(Path.Combine(root,
        policyRelativePath.Replace('/', Path.DirectorySeparatorChar)));
    Check(policyArtifact.GetProperty("kind").GetString() == "candidateRunProvenance" &&
        Sha(publishedPolicyResult) == policyArtifact.GetProperty("sha256").GetString() &&
        publishedPolicyResult.SequenceEqual(policyResultBytes),
        "policy result bytes are indexed and hash-bound in the atomically selected immutable snapshot");
    foreach (JsonElement item in artifacts)
    {
        string relative = item.GetProperty("relativePath").GetString()!;
        Check(relative.StartsWith("snapshots/", StringComparison.Ordinal),
            "all referenced artifacts are immutable paths");
        byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(root,
            relative.Replace('/', Path.DirectorySeparatorChar)));
        Check(Sha(bytes) == item.GetProperty("sha256").GetString(),
            "all published SHA-256 match actual content");
        Check(bytes.LongLength == item.GetProperty("byteLength").GetInt64(),
            "Studio byteLength accurate");
    }
    using JsonDocument state = JsonDocument.Parse(await File.ReadAllBytesAsync(
        Path.Combine(result1.SnapshotDirectory, "studio-build-state.json")));
    Check(state.RootElement.GetProperty("status").GetString() == "candidateOnly",
        "state not fabricated PASS");
    Check(state.RootElement.GetProperty("stages")[0].GetProperty("status").GetString()
        == "completed", "original compiler stage status recorded");

    StudioPublicationReceipt result2 = await publisher.PublishAsync(request, root);
    Check(result2.ReusedSnapshot && result2.SnapshotDigest == result1.SnapshotDigest,
        "identical input reuses content-addressed snapshot");
    Check(result2.ManifestSha256 == result1.ManifestSha256,
        "deterministic stable manifest bytes");

    StudioCompilerPublicationRequest changed = request with
    {
        BuildId = "build_002",
        ExpectedManifestSha256 = result1.ManifestSha256
    };
    StudioPublicationReceipt result3 = await publisher.PublishAsync(changed, root);
    Check(!result3.ReusedSnapshot && result3.SnapshotDigest != result1.SnapshotDigest,
        "new build is a new snapshot");
    Check(Directory.Exists(result1.SnapshotDirectory), "old snapshot never overwritten");
    Check(File.Exists(result3.StableManifestPath), "stable manifest remains readable");
    byte[] latest = await File.ReadAllBytesAsync(result3.StableManifestPath);
    Check(Sha(latest) == result3.ManifestSha256, "latest manifest atomically selected");

    string snapshotParent = Path.GetDirectoryName(result3.SnapshotDirectory)!;
    int snapshotsBeforeConflict = Directory.GetDirectories(snapshotParent).Length;
    try
    {
        await publisher.PublishAsync(changed with { BuildId = "stale-cas-attempt" }, root);
        throw new InvalidOperationException("Stale manifest CAS was accepted.");
    }
    catch (StudioVisualizationException ex) when (ex.Message.Contains("CWSP1307", StringComparison.Ordinal)) { }
    Check((await File.ReadAllBytesAsync(result3.StableManifestPath)).SequenceEqual(latest) &&
          Directory.GetDirectories(snapshotParent).Length == snapshotsBeforeConflict,
        "stale manifest CAS preserves the selected pointer and creates no snapshot");
    if (args is ["--publication-cas"])
    {
        Console.WriteLine("R2 publication manifest CAS PASS");
        return;
    }
    changed = changed with { ExpectedManifestSha256 = null };

    RtlSourceFile tamperedRtl = rtl with { Sha256 = new string('0', 64) };
    await Refuse(() => publisher.PublishAsync(changed with
    {
        Backend = backend with { Files = [tamperedRtl] }
    }, root), "tampered RTL checksum");
    Check((await File.ReadAllBytesAsync(result3.StableManifestPath)).SequenceEqual(latest),
        "failed publish cannot alter committed pointer");

    await Refuse(() => publisher.PublishAsync(changed with
    {
        Supplements = [extra with { FileName = "../escape.vcd" }]
    }, root), "supplement path traversal");
    await Refuse(() => publisher.PublishAsync(changed with
    {
        Supplements = [extra with { Sha256 = new string('a', 64) }]
    }, root), "supplement checksum mismatch");
    await Refuse(() => publisher.PublishAsync(changed with
    {
        Backend = backend with { Accepted = false }
    }, root), "rejected backend partial result");
    await Refuse(() => publisher.PublishAsync(changed with
    {
        ValidatedDesign = validated with { CanonicalDigest = "nothash" }
    }, root), "missing canonical HWIR identity");
    await Refuse(() => publisher.PublishAsync(changed with { ProjectId = "../other" }, root),
        "invalid project id");
    Check((await File.ReadAllBytesAsync(result3.StableManifestPath)).SequenceEqual(latest),
        "invalid inputs never change active project");
    await Refuse(() => publisher.PublishAsync(changed with { ProjectId = "otherProject" },
        root), "workspace cannot be claimed by another project");

    // A content-addressed directory must not be silently repaired or overwritten.
    string tamperedFile = Path.Combine(result1.SnapshotDirectory, "graph.dot");
    await File.AppendAllTextAsync(tamperedFile, "CORRUPTED");
    await Refuse(() => publisher.PublishAsync(request, root),
        "existing immutable snapshot corruption");
    Check((await File.ReadAllBytesAsync(result3.StableManifestPath)).SequenceEqual(latest),
        "corrupt previous snapshot cannot activate a bad manifest");

    StudioRtlMappingCandidate validMapping = new StudioRtlMappingCandidate(
        "hwir:scalar_demo:sum", "/hybridcpu/scalar",
        "synthetic_scalar_add", "result", new string('a', 64),
        new string('b', 64), new string('c', 64),
        new string('d', 64), new string('e', 64), 0, 31);
    StudioRtlMappingCandidateSet mappings = StudioMappingCandidates.Create("build_001", [validMapping]);
    Check(mappings.Disposition == "unqualified" &&
        !new UnqualifiedStudioMappingVerifier().IsIndependentlyAttested(
            mappings, "fabricated-evidence.json"), "mapping never self-attests");
    RefuseSync(() => StudioMappingCandidates.Create("build_001",
        [validMapping, validMapping]), "duplicate mapping source/instance");
    RefuseSync(() => StudioMappingCandidates.Create("build_001",
        [validMapping with { InstancePath = "../escaped" }]), "mapping instance path traversal");
    RefuseSync(() => StudioTraceExportCodec.Retire("bad", "bad.jsonl", "golden",
        [new RetireTraceEvent(2, 0, 0, 5, "", "", "", ""),
         new RetireTraceEvent(1, 0, 0, 5, "", "", "", "")]),
        "unordered retire trace");
    Check(Encoding.UTF8.GetString(trace.Bytes).Contains("candidateUnqualified",
        StringComparison.Ordinal), "Golden trace is never marked as proof");

    HwToolchainIdentity toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0",
        "hwp-scalar-v1", "circt-cli");
    HardwareCompilationRequest compileRequest = new HardwareCompilationRequest(
        new HardwareBindingEntry(), null,
        new HardwareSourceRequest([], [], [], [], toolchain),
        new HwSourceClosure("", [], []), target,
        new HardwareBackendOptions("circt-cli", "/not/executed", "generic",
            new Dictionary<string, string>()), root);
    HardwareCompilationResult denied = new HardwareCompilationResult(false,
        [new CompilationStageRecord(CompilationStage.SourceAdmission,
            CompilationStageStatus.Refused, "No admitted source")],
        [], null, null);
    StudioCompilationPublicationService service = new StudioCompilationPublicationService(new FakeCompiler(denied), publisher);
    StudioCompilationPublicationResult blocked = await service.CompileAndPublishAsync(
        compileRequest, "hybridcpu-demo", "Demo", "blocked", root);
    Check(blocked.Publication is null &&
        blocked.PublicationRefusal?.StartsWith("CWSP0101", StringComparison.Ordinal) == true,
        "compilation refusing before HWIR cannot produce a Studio manifest");
    Check((await File.ReadAllBytesAsync(result3.StableManifestPath)).SequenceEqual(latest),
        "denied compiler does not modify last good snapshot");

    HardwareCompilationResult partial = denied with { ValidatedDesign = validated };
    StudioCompilationPublicationService service2 = new StudioCompilationPublicationService(new FakeCompiler(partial), publisher);
    StudioCompilationPublicationResult partialOutput = await service2.CompileAndPublishAsync(
        compileRequest, "hybridcpu-demo", "Demo", "partial", root);
    Check(partialOutput.Publication is null &&
        partialOutput.PublicationRefusal?.StartsWith("CWSP0101", StringComparison.Ordinal) == true,
        "a refused CompileAsync result with claimed HWIR cannot enter the candidate lifecycle");
    Check((await File.ReadAllBytesAsync(result3.StableManifestPath)).SequenceEqual(latest),
        "refused accepted-path compilation preserves the last project pointer");

    // The total snapshot cap is 128 MiB; each supplemental payload remains capped at 32 MiB.
    string budgetRoot = Path.Combine(root, "over-total-budget");
    Directory.CreateDirectory(budgetRoot);
    byte[] boundedChunk = new byte[26 * 1024 * 1024];
    Array.Fill(boundedChunk, (byte)'x');
    StudioSupplementArtifact[] oversizedSet = Enumerable.Range(0, 5).Select(i =>
        new StudioSupplementArtifact("budget-" + i, StudioArtifactKind.CandidateRunProvenance,
            "budget-" + i + ".json", boundedChunk, Sha(boundedChunk))).ToArray();
    StudioCompilerPublicationRequest overBudget = request with { Supplements = oversizedSet };
    await Refuse(() => publisher.PublishAsync(overBudget, budgetRoot),
        "aggregate snapshot above the bounded 128 MiB budget");
    Check(!File.Exists(Path.Combine(budgetRoot, "studio.project.json")),
        "over-budget candidate cannot publish a stable manifest");
    string perFileRoot = Path.Combine(root, "over-file-budget");
    Directory.CreateDirectory(perFileRoot);
    byte[] oversizedFile = new byte[33 * 1024 * 1024];
    StudioCompilerPublicationRequest overFile = request with
    {
        Supplements = [new StudioSupplementArtifact("too-large", StudioArtifactKind.CandidateRunProvenance,
            "too-large.json", oversizedFile, Sha(oversizedFile))]
    };
    await Refuse(() => publisher.PublishAsync(overFile, perFileRoot),
        "individual artifact above the unchanged 32 MiB cap");
}
finally
{
    Directory.Delete(root, recursive: true);
}
Console.WriteLine("Studio publication/trace/provenance smoke PASS; hardware equivalence NOT RUN.");

internal sealed class FakeCompiler(HardwareCompilationResult result) : IHardwareCompilationCoordinator
{
    public Task<HardwareCompilationResult> CompileAsync(HardwareCompilationRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(result);
}
