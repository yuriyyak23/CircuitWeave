using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Visualization.Publishing.External;
using CircuitWeave.Visualization.Publishing.External.ArtifactProjection;

bool exportFormalBundle = args.Length == 2 && args[0] == "--export-formal-bundle";
if (args.Length != 0 && !exportFormalBundle)
    throw new ArgumentException("Usage: EXT14.Publication [--export-formal-bundle <new-empty-directory>]");

static string Sha(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string Hash(char c) => new(c, 64);
static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);
static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("EXT14: " + description);
}
static void Refuses(Action action, string code)
{
    try { action(); }
    catch (StudioVisualizationException ex)
    {
        Check(ex.Message.StartsWith(code, StringComparison.Ordinal),
            "expected " + code + ", received " + ex.Message);
        return;
    }
    throw new InvalidOperationException("EXT14 expected synchronous refusal: " + code);
}
static async Task RefusesAsync(Func<Task> action, string code)
{
    try { await action(); }
    catch (StudioVisualizationException ex)
    {
        Check(ex.Message.StartsWith(code, StringComparison.Ordinal),
            "expected " + code + ", received " + ex.Message);
        return;
    }
    throw new InvalidOperationException("EXT14 expected asynchronous refusal: " + code);
}

var design = StudioDemoDesign.Create();
var validated = new HwValidatedDesign(design,
    new CanonicalHwirSerializer().ComputeSha256(design), []);
Check(validated.CanonicalDigest != Sha(new StudioHwirPreviewSerializer().Serialize(design)),
    "canonical HWIR digest is not a SHA of Studio's unqualified preview");
var source = Hash('a');
var locked = Hash('b');
var target = new HwTargetDescription("portable", "generic", "circt-cli",
    ToolchainDigest: Hash('e'));
var targetDigest = Sha(Utf8(
    "CircuitWeave/StudioTargetIdentity/v2\nportable\ngeneric\ncirct-cli\n\n" +
    target.ToolchainDigest + "\n"));
var rtlSource = "module synthetic_scalar_add(input logic [31:0] a, b, output logic [31:0] result); assign result = a + b; endmodule\n";
var rtl = new RtlSourceFile("emitted/top.sv", rtlSource, Sha(Utf8(rtlSource)));
var backend = new HardwareBackendResult(true, [rtl], [], "synthetic only; candidate");
var stages = new[]
{
    new CompilationStageRecord(CompilationStage.HardwareIrValidation,
        CompilationStageStatus.Completed, "synthetic fixture; no independent verification")
};
var tool = new ExternalNativeToolPin("fixture", "0.0-test",
    Sha(Utf8("fixture native pin bytes, not an installed EDA executable")),
    "Apache-2.0", "noNativeRedistribution");
var raw = new List<ExternalRawPublicationArtifact>();
void Add(string role, string path, byte[] bytes, string? scope = null)
{
    raw.Add(new ExternalRawPublicationArtifact(
        new ExternalToolPublicationItem(role, path, Sha(bytes), "fixture-v1", scope),
        bytes.LongLength, bytes, tool));
}
Add("yosys-json", "yosys/design.json", Utf8("{\"creator\":\"synthetic fixture\",\"modules\":{}}\n"));
Add("vcd", "simulation/trace.vcd", Utf8(
    "$scope module top $end\n$var wire 1 ! clk $end\n$upscope $end\n" +
    "$enddefinitions $end\n#0\n0!\n#1\n1!\n"));
Add("fst", "simulation/trace.fst", [0x66, 0x73, 0x74, 0x00, 0x01]);
Add("sby-report", "formal/sby.txt", Utf8("status: PASS (raw fixture, untrusted)\n"), "scope_sby");
Add("eqy-report", "formal/eqy.json", Utf8("{\"status\":\"PASS\"}\n"), "rtl_to_rtl_only");
Add("mcy-report", "formal/mcy.log", Utf8("coverage: unqualified\n"), "mutations_only");
Add("csr-map", "csr/registers.json", Utf8("{\"registers\":[]}\n"));
Add("ip-map", "ip/components.json", Utf8("{\"ip\":[]}\n"));
var batch = new ExternalPublicationBatch(
    "ext14project", "build001", source, locked, validated.CanonicalDigest,
    targetDigest, target.ToolchainDigest!,
    [new ExternalRtlPublicationPin(rtl.Path, rtl.Sha256)], raw,
    new ExternalIndependentAttestationLink("IndependentGate",
        "evidence/receipt.json", Hash('8')));
var request = new StudioCompilerPublicationRequest(
    batch.ProjectId, "EXT14 synthetic fixture", batch.BuildId, validated,
    target, stages, backend, SourceDigest: source, BindingsLockDigest: locked);

var metadataOnly = new ExternalToolPublicationProjection().Describe(validated.CanonicalDigest,
    raw.Select(x => x.Identity).Reverse().ToArray());
Check(metadataOnly.Count == raw.Count &&
    metadataOnly.Select(x => x.Role).SequenceEqual(metadataOnly.Select(x => x.Role)
        .OrderBy(x => x, StringComparer.Ordinal)), "stable metadata inventory");

var originalRaw = raw[0].Bytes.ToArray();
var originalUnindexed = raw[3].Bytes.ToArray();
var publisher = ExternalToolPublicationProjection.CreatePublisher(batch);
raw[0].Bytes[0] ^= 0xff; // Caller cannot mutate frozen approved content.
raw[3].Bytes[0] ^= 0xff; // Even unindexed formal raw bytes must be detached.
var root = Path.Combine(Path.GetTempPath(), "cw-ext14-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var first = await publisher.PublishAsync(request, root);
    Check(first.Status == StudioPublicationStatus.CandidateOnly &&
        !first.ReusedSnapshot, "first candidate snapshot, no trust promotion");
    using (var manifest = JsonDocument.Parse(
        await File.ReadAllBytesAsync(first.StableManifestPath)))
    {
        Check(manifest.RootElement.GetProperty("schemaVersion").GetString() ==
            StudioVisualizationSchemas.Project, "Studio schema v1 unchanged");
        Check(manifest.RootElement.GetProperty("defaultGraphArtifactId").GetString() ==
            "hwir", "consumer HWIR default unchanged");
        var artifacts = manifest.RootElement.GetProperty("artifacts")
            .EnumerateArray().ToArray();
        Check(artifacts.Any(a => a.GetProperty("kind").GetString() == "yosysNetlist") &&
            artifacts.Any(a => a.GetProperty("kind").GetString() == "vcdWaveform") &&
            artifacts.Any(a => a.GetProperty("kind").GetString() == "fstWaveform"),
            "recognized Studio raw kinds included");
        Check(!artifacts.Any(a => a.GetProperty("kind").GetString() == "verificationReport"),
            "no tool report masquerades as an independent attestation");
        Check(artifacts.Count(a => a.GetProperty("id").GetString()!
            .StartsWith("ext14-", StringComparison.Ordinal)) == 3,
            "only three v1-recognized raw roles are indexed");
        foreach (var artifact in artifacts)
        {
            var path = artifact.GetProperty("relativePath").GetString()!;
            Check(path.StartsWith("snapshots/" + first.SnapshotDigest + "/",
                StringComparison.Ordinal), "content-addressed Studio path");
            var bytes = await File.ReadAllBytesAsync(Path.Combine(root,
                path.Replace('/', Path.DirectorySeparatorChar)));
            Check(Sha(bytes) == artifact.GetProperty("sha256").GetString() &&
                bytes.LongLength == artifact.GetProperty("byteLength").GetInt64(),
                "real SHA-256 and size from emitted file");
        }
    }
    var sidecarPath = Path.Combine(first.SnapshotDirectory, "ext14-artifact-projection.json");
    using (var index = JsonDocument.Parse(await File.ReadAllBytesAsync(sidecarPath)))
    {
        var data = index.RootElement;
        Check(data.GetProperty("schemaVersion").GetString() == "cwstudio.external-projection/v1" &&
            data.GetProperty("disposition").GetString() == "candidateUnqualified" &&
            data.GetProperty("evidenceAuthority").GetString() == "none",
            "external report never carries proof authority");
        Check(data.GetProperty("sourceDigest").GetString() == source &&
            data.GetProperty("bindingsLockDigest").GetString() == locked &&
            data.GetProperty("hwirDigest").GetString() == validated.CanonicalDigest &&
            data.GetProperty("targetDigest").GetString() == targetDigest &&
            data.GetProperty("toolchainDigest").GetString() == target.ToolchainDigest,
            "source/lock/HWIR/target/toolchain graph pinned");
        Check(data.GetProperty("rtl")[0].GetProperty("sha256").GetString() == rtl.Sha256,
            "exact RTL input hash linked");
        Check(data.GetProperty("independentAttestation").GetProperty("verifiedByPublisher")
            .GetBoolean() == false, "attestation link cannot self-verify");
        var entries = data.GetProperty("artifacts").EnumerateArray().ToArray();
        Check(entries.Length == 8, "all eight raw roles preserved");
        Check(entries.Single(a => a.GetProperty("role").GetString() == "yosys-json")
            .GetProperty("sha256").GetString() == Sha(originalRaw),
            "caller mutation could not affect already-frozen bytes");
        foreach (var entry in entries)
        {
            var file = Path.Combine(first.SnapshotDirectory,
                entry.GetProperty("snapshotFile").GetString()!);
            var bytes = await File.ReadAllBytesAsync(file);
            Check(bytes.LongLength == entry.GetProperty("byteLength").GetInt64() &&
                Sha(bytes) == entry.GetProperty("sha256").GetString(),
                "unindexed raw sidecar also has immutable real bytes/digests");
            Check(entry.GetProperty("disposition").GetString() == "candidateUnqualified" &&
                entry.GetProperty("tool").GetProperty("executableSha256").GetString() ==
                tool.ExecutableSha256, "tool binary declared pin, never runtime verified");
        }
        Check(!entries.Single(a => a.GetProperty("role").GetString() == "eqy-report")
            .GetProperty("indexedInStudioV1").GetBoolean(),
            "EQY's PASS field stays uninterpreted raw data");
        var formal = entries.Single(a => a.GetProperty("role").GetString() == "sby-report");
        Check(formal.GetProperty("sha256").GetString() == Sha(originalUnindexed) &&
            (await File.ReadAllBytesAsync(Path.Combine(first.SnapshotDirectory,
                formal.GetProperty("snapshotFile").GetString()!)))
                .SequenceEqual(originalUnindexed),
            "unindexed report remains the original approved bytes after caller mutation");
    }
    using (var graph = JsonDocument.Parse(await File.ReadAllBytesAsync(
        Path.Combine(first.SnapshotDirectory, "graph.json"))))
        Check(graph.RootElement.GetProperty("trust").GetString() == "structuralOnly",
            "graph is not promoted by external status");

    var second = await publisher.PublishAsync(request with
    {
        ExpectedManifestSha256 = first.ManifestSha256
    }, root);
    Check(second.ReusedSnapshot && second.SnapshotDigest == first.SnapshotDigest &&
        second.ManifestSha256 == first.ManifestSha256,
        "roundtrip deterministic content-addressed bundle");
    var stable = await File.ReadAllBytesAsync(first.StableManifestPath);

    // The existing publisher detached the caller's mutated buffers, but a NEW
    // publisher must refuse those bytes. Restore this shared fixture before
    // testing unrelated canonical-HWIR claims through a newly created publisher.
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(batch), "EXT1403");
    raw[0].Bytes[0] ^= 0xff;
    raw[3].Bytes[0] ^= 0xff;
    Check(raw[0].Bytes.SequenceEqual(originalRaw) &&
        raw[3].Bytes.SequenceEqual(originalUnindexed), "raw fixture restored exactly");

    async Task BadRequest(StudioCompilerPublicationRequest bad, string code)
    {
        await RefusesAsync(() => publisher.PublishAsync(bad, root), code);
        Check((await File.ReadAllBytesAsync(first.StableManifestPath)).SequenceEqual(stable),
            "refused mutation must not move stable Studio pointer");
    }
    // EXT14 must cover the entire immutable artifact list. The general P13
    // publisher may accept extra supplements and lexical mapping proposals;
    // the EXT14 opt-in wrapper must not silently admit either without a pin.
    var extraneous = Utf8("unapproved supplemental bytes");
    await BadRequest(request with
    {
        Supplements =
        [
            new StudioSupplementArtifact("unlisted-extra", StudioArtifactKind.Mlir,
                "extra.mlir", extraneous, Sha(extraneous))
        ]
    }, "EXT1408");
    await BadRequest(request with
    {
        MappingCandidates = new StudioRtlMappingCandidateSet(
            StudioPublishingSchemas.MappingCandidate, batch.BuildId, "unqualified", [])
    }, "EXT1408");

    // A raw tool snapshot requires actual HWIR validation, not a mere
    // 'source admitted', blocked, or refused stage status.
    await BadRequest(request with
    {
        Stages =
        [
            new CompilationStageRecord(CompilationStage.SourceAdmission,
                CompilationStageStatus.Completed, "HWIR validation not run")
        ]
    }, "EXT1409");
    await BadRequest(request with
    {
        Stages =
        [
            stages[0],
            new CompilationStageRecord(CompilationStage.RtlEmission,
                CompilationStageStatus.NotRun, "RTL stage not run")
        ]
    }, "EXT1409");

    await BadRequest(request with
    {
        Stages =
        [
            stages[0],
            new CompilationStageRecord(CompilationStage.EvidencePromotion,
                CompilationStageStatus.Completed, "fabricated verified proof")
        ]
    }, "CWSP1302");

    // The original test supplied a hash of Studio's preview, not normative
    // canonical HWIR. Matching a fabricated claim on BOTH sides must fail.
    var previewDigest = Sha(new StudioHwirPreviewSerializer().Serialize(design));
    var forgedBatch = batch with { HwirDigest = previewDigest };
    var forgedRequest = request with
    {
        ValidatedDesign = validated with { CanonicalDigest = previewDigest }
    };
    await RefusesAsync(() =>
        ExternalToolPublicationProjection.CreatePublisher(forgedBatch)
            .PublishAsync(forgedRequest, root), "EXT1410");
    Check((await File.ReadAllBytesAsync(first.StableManifestPath)).SequenceEqual(stable),
        "forged matching HWIR claim cannot move stable manifest");

    // Changing canonical design bytes while retaining the previously accepted
    // digest is also rejected before entering the existing publisher.
    await BadRequest(request with
    {
        ValidatedDesign = validated with
        {
            Design = design with
            {
                Toolchain = design.Toolchain with { BackendId = "changed" }
            }
        }
    }, "EXT1410");

    await BadRequest(request with { SourceDigest = Hash('0') }, "EXT1405");
    await BadRequest(request with { BindingsLockDigest = Hash('0') }, "EXT1405");
    await BadRequest(request with
    {
        ValidatedDesign = validated with { CanonicalDigest = Hash('0') }
    }, "EXT1405");
    await BadRequest(request with { Target = target with { Technology = "changed" } }, "EXT1405");
    await BadRequest(request with { Backend = backend with
    {
        Files = [rtl with { Path = "changed/top.sv" }]
    } }, "EXT1405");
    await BadRequest(request with { Backend = backend with
    {
        Files = [rtl with { Sha256 = Hash('0') }]
    } }, "EXT1405");
    await BadRequest(request with { Backend = backend with
    {
        Files = [rtl with { Content = rtlSource + "//modified but SHA unchanged" }]
    } }, "RTL bytes");

    ExternalPublicationBatch Changed(int index, Func<ExternalRawPublicationArtifact,
        ExternalRawPublicationArtifact> mutate)
    {
        var changed = batch.Artifacts.Select(x => x with { Bytes = x.Bytes.ToArray() }).ToArray();
        changed[index] = mutate(changed[index]);
        return batch with { Artifacts = changed };
    }
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Identity = x.Identity with { RelativePath = "../escape.json" } })),
        "EXT1402");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Identity = x.Identity with { RelativePath = "C:/unsafe.json" } })),
        "EXT1402");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Identity = x.Identity with { Sha256 = Hash('0') } })), "EXT1403");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { ByteLength = x.ByteLength + 1 })), "EXT1403");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(3, x =>
    {
        var mutated = x.Bytes.ToArray();
        mutated[0] ^= 0xff;
        return x with { Bytes = mutated };
    })), "EXT1403");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Disposition = "verified" })), "EXT1407");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Verified = true })), "EXT1407");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Tool = x.Tool with { ExecutableSha256 = Hash('Z') } })), "EXT1403");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Tool = x.Tool with { DistributionPolicy = "unknown" } })), "EXT1404");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Identity = x.Identity with { Role = "verification-proof" } })), "EXT1402");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(Changed(0, x =>
        x with { Identity = x.Identity with { RelativePath = "trace/invalid.bin" } })),
        "EXT1402");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(batch with
    {
        Artifacts = [batch.Artifacts[0], batch.Artifacts[0]]
    }), "EXT1402");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(batch with
    {
        IndependentAttestation = new ExternalIndependentAttestationLink(
            "IndependentGate", batch.Artifacts[0].Identity.RelativePath, Hash('8'))
    }), "EXT1406");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(batch with
    {
        IndependentAttestation = new ExternalIndependentAttestationLink(
            "IndependentGate", rtl.Path, Hash('8'))
    }), "EXT1406");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(batch with
    {
        Rtl = [new ExternalRtlPublicationPin("../bad.sv", rtl.Sha256)]
    }), "EXT1402");
    Refuses(() => new ExternalToolPublicationProjection().Describe(
        Hash('X'), raw.Select(x => x.Identity).ToArray()), "EXT1403");

    // Strict optional formal path: report's declared tool/scope and every linked
    // byte are pinned. The result remains candidate provenance only.
    var formalBytes = Utf8("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_sby\",\"status\":\"PASS\"}");
    var strictRaw = raw.Select(x => x with { Bytes = x.Bytes.ToArray() }).ToArray();
    int sbyIndex = Array.FindIndex(strictRaw, x => x.Identity.Role == "sby-report");
    strictRaw[sbyIndex] = strictRaw[sbyIndex] with
    {
        Identity = strictRaw[sbyIndex].Identity with { Sha256 = Sha(formalBytes) },
        Bytes = formalBytes,
        ByteLength = formalBytes.LongLength,
        Tool = tool with { ToolId = "sby" }
    };
    var formalCandidate = new ExternalFormalRunCandidate("cwstudio.formal-run-candidate/v1",
        batch.ProjectId, batch.BuildId, "sby", tool.Version, tool.ExecutableSha256,
        "scope_sby", "bmc", "smtbmc", "synthetic_scalar_add", Hash('1'),
        ["p_add"], [], null, "PASS", 0, source, locked, validated.CanonicalDigest,
        targetDigest, target.ToolchainDigest!, [new("rtl-000", rtl.Sha256)],
        [new("rtl-000", rtl.Sha256)], "ext14-005", Sha(formalBytes), formalBytes.LongLength,
        [], "candidateUnqualified");
    var strictBatch = batch with { Artifacts = strictRaw, FormalRuns = [formalCandidate] };
    var strictPublisher = ExternalToolPublicationProjection.CreatePublisher(strictBatch);
    var formalRoot = exportFormalBundle
        ? Path.GetFullPath(args[1])
        : Path.Combine(Path.GetTempPath(), "cw-ext14-formal-" + Guid.NewGuid().ToString("N"));
    if (Directory.Exists(formalRoot) && Directory.EnumerateFileSystemEntries(formalRoot).Any())
        throw new InvalidOperationException("EXT14 export directory must be new or empty.");
    Directory.CreateDirectory(formalRoot);
    try
    {
        var formalPublication = await strictPublisher.PublishAsync(request, formalRoot);
        Check(formalPublication.Status == StudioPublicationStatus.CandidateOnly &&
            !formalPublication.ReusedSnapshot,
            "formal receipt publishes only in a fresh candidate snapshot");
        using var formalManifest = JsonDocument.Parse(
            await File.ReadAllBytesAsync(formalPublication.StableManifestPath));
        var formalArtifacts = formalManifest.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
        var receiptArtifact = formalArtifacts.Single(item =>
            item.GetProperty("id").GetString() == "ext14-formal-sby-scope_sby");
        var reportArtifact = formalArtifacts.Single(item =>
            item.GetProperty("id").GetString() == "ext14-005");
        Check(receiptArtifact.GetProperty("kind").GetString() == "candidateRunProvenance" &&
            reportArtifact.GetProperty("kind").GetString() == "verificationReport" &&
            reportArtifact.GetProperty("mediaType").GetString() == "application/json" &&
            reportArtifact.GetProperty("relativePath").GetString()!.EndsWith("sby-report.json", StringComparison.Ordinal),
            "formal receipt and only its linked raw report get their data-only manifest kinds");
        string receiptPath = Path.Combine(formalRoot, receiptArtifact.GetProperty("relativePath").GetString()!
            .Replace('/', Path.DirectorySeparatorChar));
        string reportPath = Path.Combine(formalRoot, reportArtifact.GetProperty("relativePath").GetString()!
            .Replace('/', Path.DirectorySeparatorChar));
        byte[] publishedReceipt = await File.ReadAllBytesAsync(receiptPath);
        byte[] publishedReport = await File.ReadAllBytesAsync(reportPath);
        using var publishedReceiptJson = JsonDocument.Parse(publishedReceipt);
        Check(Sha(publishedReceipt) == receiptArtifact.GetProperty("sha256").GetString() &&
            Sha(publishedReport) == reportArtifact.GetProperty("sha256").GetString() &&
            publishedReceiptJson.RootElement.GetProperty("schemaVersion").GetString() == "cwstudio.formal-run-candidate/v1" &&
            !publishedReceiptJson.RootElement.TryGetProperty("mutationSuiteSha256", out _) &&
            publishedReceiptJson.RootElement.GetProperty("reportArtifactId").GetString() == "ext14-005" &&
            publishedReceiptJson.RootElement.GetProperty("reportSha256").GetString() == Sha(formalBytes),
            "serialized SBY receipt omits the null MCY-only field and binds the emitted raw report bytes");
        Check(formalPublication.Status == StudioPublicationStatus.CandidateOnly,
            "formal producer publication cannot raise snapshot trust");
    }
    finally
    {
        if (!exportFormalBundle && Directory.Exists(formalRoot))
            Directory.Delete(formalRoot, recursive: true);
    }
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(strictBatch with
    {
        FormalRuns = [formalCandidate with { ProofScopeId = "other_scope" }]
    }), "EXT1411");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(strictBatch with
    {
        FormalRuns = [formalCandidate, formalCandidate]
    }), "EXT1411");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(strictBatch with
    {
        FormalRuns = [formalCandidate with { ToolId = "mcy", MutationSuiteSha256 = null }]
    }), "EXT1411");
    Refuses(() => ExternalToolPublicationProjection.CreatePublisher(strictBatch with
    {
        FormalRuns = [formalCandidate with { ReportSha256 = Hash('0') }]
    }), "EXT1411");

    // Existing real StudioCompilationPublicationService is the orchestration seam.
    // The fake compiler supplies only a synthetic fixture, NEVER independent proof.
    var toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0",
        "fixture", "circt-cli");
    var compilerRequest = new HardwareCompilationRequest(
        new HardwareBindingEntry(),
        new HardwareBindingsLock("fixture", locked, Hash('c'), Hash('d'), targetDigest, []),
        new HardwareSourceRequest([], [], [], [], toolchain, source),
        new HwSourceClosure("", [], []), target,
        new HardwareBackendOptions("circt-cli", "/not/executed", "generic",
            new Dictionary<string, string>()), root);
    var fakeCompilation = new HardwareCompilationResult(false, stages, [], backend,
        null, validated);
    var service = ExternalToolPublicationProjection.CreateCompilationService(
        new FakeCompiler(fakeCompilation), batch);
    var integrationRoot = Path.Combine(root, "service");
    Directory.CreateDirectory(integrationRoot);
    var result = await service.CompileAndPublishAsync(compilerRequest, batch.ProjectId,
        "EXT14 synthetic fixture", batch.BuildId, integrationRoot);
    Check(result.Publication is { Status: StudioPublicationStatus.CandidateOnly } &&
        result.PublicationRefusal is null &&
        File.Exists(Path.Combine(result.Publication.SnapshotDirectory,
            "ext14-artifact-projection.json")),
        "actual StudioCompilationPublicationService publishes the same raw closure");
    var deniedCompiler = new FakeCompiler(fakeCompilation with { ValidatedDesign = null });
    var deniedService = ExternalToolPublicationProjection.CreateCompilationService(
        deniedCompiler, batch);
    var denied = await deniedService.CompileAndPublishAsync(compilerRequest,
        batch.ProjectId, "no HWIR", batch.BuildId, integrationRoot);
    Check(denied.Publication is null &&
        denied.PublicationRefusal?.StartsWith("CWSP0101", StringComparison.Ordinal) == true,
        "compiler refusal cannot publish a candidate bundle");
}
finally
{
    Directory.Delete(root, recursive: true);
}

Console.WriteLine("EXT14 candidate canonical-HWIR roundtrip, closed digests/artifacts, stale/verified denials and service seam PASS when run; no EDA or equivalence proof.");

internal sealed class FakeCompiler(HardwareCompilationResult result) : IHardwareCompilationCoordinator
{
    public Task<HardwareCompilationResult> CompileAsync(HardwareCompilationRequest request,
        CancellationToken cancellationToken = default) => Task.FromResult(result);
}
