using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Components;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.PassExecution;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;

static string Sha(byte[] value) =>
    Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
static string ShaText(string value) => Sha(Encoding.UTF8.GetBytes(value));
static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("CW-INT-09 FAIL: " + label);
}

var ctx = new HwBuildContext(new HwBuildCapabilities(false, false, false, 128));
var module = new ProbeComponent().Describe(ctx);
var toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105",
    "15", "hwp-scalar-v1", "circt-cli");
var origin = new HwSourceOrigin(
    "https://github.com/example/test-only", new string('a', 40),
    "src/Probe.cs", "Fixture", "ProbeComponent", "Describe",
    ShaText("declared-only-unqualified-symbol"), HwSourceRole.Primary);
var design = ctx.CreateCandidate(module, toolchain) with
{
    Modules = [module with { Origin = origin }]
};
var semantic = new ScalarCombinationalHardwareIrValidator().Validate(design);
Check(semantic.Accepted && semantic.Validated is not null,
    "normative scalar semantic validator provides canonical digest");
var validated = semantic.Validated!;
var codec = new CanonicalHwirSerializer();
string codecDigest = codec.ComputeSha256(validated.Design);
byte[] actualHwir = codec.Serialize(validated with { CanonicalDigest = codecDigest });
Check(codecDigest != validated.CanonicalDigest,
    "scalar semantic admission and domain-separated canonical wire identities differ");
const string sv = "module probe(input logic [7:0] lhs, rhs, output logic [7:0] result); assign result = lhs + rhs; endmodule\n";
var rtl = new RtlSourceFile("rtl/probe.sv", sv, ShaText(sv));
var backend = new HardwareBackendResult(true, [rtl], [],
    "fixture emission only: no CIRCT process executed");
var stages = Enum.GetValues<CompilationStage>()
    .Select(s => new CompilationStageRecord(s, s is
        CompilationStage.BindingAuthorization or CompilationStage.IndependentVerification or
        CompilationStage.EvidencePromotion ? CompilationStageStatus.NotRun :
        CompilationStageStatus.Completed,
        "Deterministic synthetic transport fixture; no native or independent proof."))
    .ToArray();
var candidate = new HardwareCandidateResearchResult(HardwareCandidateStatus.Candidate,
    stages, [], backend, validated);
var source = new HardwareBindingSource
{
    SourceDigest = ShaText("bytes-of-test-source"),
    SymbolDigest = ShaText("test-only-symbol")
};
var request = new HardwareCompilationRequest(
    new HardwareBindingEntry { Source = source },
    null,
    new HardwareSourceRequest(["src/Probe.cs"], [], [], ["Describe"],
        toolchain, ShaText("owned-input-set")),
    new HwSourceClosure(ShaText("test-assembly"), [], []),
    new HwTargetDescription("portable", "generic", "circt-cli",
        ToolchainDigest: ShaText("toolchain-pin-claim")),
    new HardwareBackendOptions("circt-cli", "/not-a-real-tool", "generic",
        new Dictionary<string, string>()),
    "/not-a-verification-workspace");
var root = Path.Combine(Path.GetTempPath(), "cw-int09-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    await ChannelPublicationChecks.Run(root, request.Target,
        stages.Where(s => s.Stage == CompilationStage.HardwareIrValidation).ToArray());
    var golden = Path.Combine(root, "golden-source-test-only.cs");
    byte[] goldenBytes = Encoding.UTF8.GetBytes("class Golden { int Sum(int a, int b) => a + b; }\n");
    File.WriteAllBytes(golden, goldenBytes);
    var rawBytes = Encoding.UTF8.GetBytes("{\"status\":\"PASS\",\"note\":\"untrusted external raw\"}");
    var raw = new StudioCandidateRawReport("tool-stdout", "results/tool.stdout.json",
        rawBytes, Sha(rawBytes), "circt-report", "unqualified/1",
        ShaText("claimed-tool-binary"));

    var fake = new ResearchOnlyCompiler(candidate);
    var service = new StudioCompilationPublicationService(fake, new StudioSnapshotPublisher());
    var first = await service.ResearchAndPublishCandidateAsync(request,
        "cwint09fixture", "CWINT09 candidate-only fixture", "build-001", root, [raw]);
    Check(first.Publication is { Status: StudioPublicationStatus.CandidateOnly },
        "research result is a published candidate only");
    Check(first.PublicationRefusal is null && fake.ResearchCalls == 1 &&
        fake.CompileCalls == 0, "research never falls back to accepted compilation");
    var receipt = first.Publication!;
    var active = File.ReadAllBytes(receipt.StableManifestPath);
    Check(Sha(active) == receipt.ManifestSha256, "stable CAS pointer SHA matches actual bytes");
    var stored = Path.Combine(receipt.SnapshotDirectory, "cw-int09-canonical-hwir.json");
    Check(File.ReadAllBytes(stored).SequenceEqual(actualHwir),
        "actual normative canonical HWIR bytes, not a preview digest");
    Check(File.ReadAllText(Path.Combine(receipt.SnapshotDirectory, "rtl-000.sv")) == sv,
        "backend RTL content and original relative path preserved");
    using (var journal = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(receipt.SnapshotDirectory, "cw-int09-stages.json"))))
    {
        Check(journal.RootElement.GetProperty("verification").GetProperty("status")
            .GetString() == "notRun", "no verification status can become Verified");
        Check(journal.RootElement.GetProperty("stages")[5].GetProperty("status")
            .GetString() == "notRun", "independent verification explicitly NotRun");
    }
    using (var pins = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(receipt.SnapshotDirectory, "cw-int09-pins.json"))))
    {
        Check(pins.RootElement.GetProperty("hwirSemanticAdmissionDigest").GetString() ==
            validated.CanonicalDigest, "semantic validator identity pinned");
        Check(pins.RootElement.GetProperty("hwirCodecDigest").GetString() ==
            codecDigest, "domain-separated canonical wire identity pinned");
        Check(pins.RootElement.GetProperty("hwirFileSha256").GetString() ==
            Sha(actualHwir), "actual canonical file SHA pinned separately");
        Check(pins.RootElement.GetProperty("rtl")[0].GetProperty("originalRelativePath")
            .GetString() == rtl.Path, "original backend relative path retained");
    }
    using (var rawIndex = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(receipt.SnapshotDirectory, "cw-int09-raw-index.json"))))
    {
        Check(rawIndex.RootElement.GetProperty("reports")[0]
            .GetProperty("originalRelativePath").GetString() == raw.OriginalRelativePath,
            "external original relative path preserved");
        Check(rawIndex.RootElement.GetProperty("reports")[0]
            .GetProperty("sha256").GetString() == raw.Sha256,
            "external raw SHA is exact");
    }
    using (var manifest = JsonDocument.Parse(active))
    {
        var entries = manifest.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
        Check(!entries.Any(e => e.GetProperty("kind").GetString() == "verificationReport"),
            "untrusted raw status PASS is not indexed as proof");
        Check(!entries.Any(e => e.GetProperty("relativePath").GetString()!
            .Contains("cw-int09-raw-", StringComparison.Ordinal)),
            "raw reports and diagnostic index are unindexed in Studio v1");
    }
    Check(File.ReadAllBytes(Path.Combine(receipt.SnapshotDirectory, "cw-int09-raw-000.bin"))
        .SequenceEqual(rawBytes), "raw report content-addressed in immutable snapshot");

    // CW-INT-09 post-merge S9: validate the *current* content-addressed
    // snapshot, not only a caller-pinned hash of its stable pointer.
    // Use a separate history project so mutation tests do not taint the
    // candidate research fixture or its last valid pointer.
    string historyRoot = Path.Combine(root, "history-cas");
    Directory.CreateDirectory(historyRoot);
    var historyPublisher = new StudioSnapshotPublisher();
    var historyRequest = new StudioCompilerPublicationRequest(
        "cwint09history", "Integrity candidate fixture", "history-001",
        validated, request.Target, stages, backend,
        [new StudioSupplementArtifact("unindexed-raw", StudioArtifactKind.CandidateRunProvenance,
            "unindexed-raw.json", rawBytes, Sha(rawBytes), Unindexed: true)]);
    var historyFirst = await historyPublisher.PublishAsync(historyRequest, historyRoot);
    var historySecond = await historyPublisher.PublishAsync(historyRequest with
    {
        BuildId = "history-002", ExpectedManifestSha256 = historyFirst.ManifestSha256
    }, historyRoot);
    Check(historyFirst.Status == StudioPublicationStatus.CandidateOnly &&
        historySecond.Status == StudioPublicationStatus.CandidateOnly &&
        historySecond.SnapshotDigest != historyFirst.SnapshotDigest,
        "valid previous CAS allows an atomic next candidate publication");
    byte[] historyPointer = File.ReadAllBytes(historySecond.StableManifestPath);

    // The host callback is the synchronization point immediately before the move.
    string authorityRoot = Path.Combine(root, "authority-cas");
    Directory.CreateDirectory(authorityRoot);
    var authorityFirst = await historyPublisher.PublishAsync(historyRequest, authorityRoot);
    var authorityNext = historyRequest with
    {
        BuildId = "authority-002", ExpectedManifestSha256 = authorityFirst.ManifestSha256
    };
    int claims = 0, moves = 0;
    Task<bool> Claim(Guid _, CancellationToken __)
    {
        claims++;
        return Task.FromResult(false);
    }
    byte[] originalAuthority = File.ReadAllBytes(authorityFirst.StableManifestPath);
    byte[] competing = originalAuthority.Concat(new byte[] { 32 }).ToArray();
    try
    {
        await historyPublisher.PublishWithResultAsync(authorityNext, authorityRoot, static (r, _) => r,
            default, Claim, (id, pin, _) =>
            {
                moves++;
                Check(id != Guid.Empty && pin.Length == 64, "move receives staged identity");
                File.WriteAllBytes(authorityFirst.StableManifestPath, competing);
                return true;
            });
        throw new InvalidOperationException("Changed predecessor was accepted.");
    }
    catch (StudioVisualizationException e) when (e.Message.Contains("CWSP1307", StringComparison.Ordinal)) { }
    Check(moves == 1 && claims == 0 && File.ReadAllBytes(authorityFirst.StableManifestPath).SequenceEqual(competing),
        "changed predecessor is preserved without retry or claim");
    File.WriteAllBytes(authorityFirst.StableManifestPath, originalAuthority);
    // Restore the exact predecessor for the cancellation and successful move cases.
    var restored = File.ReadAllBytes(authorityFirst.StableManifestPath);
    Check(Sha(restored) == authorityFirst.ManifestSha256, "restored predecessor identity");
    using (var cancelMove = new CancellationTokenSource())
    {
        moves = 0;
        try
        {
            await historyPublisher.PublishWithResultAsync(authorityNext, authorityRoot, static (r, _) => r,
                cancelMove.Token, Claim, (_, _, _) => { moves++; cancelMove.Cancel(); return true; });
            throw new InvalidOperationException("Cancelled move was accepted.");
        }
        catch (OperationCanceledException) when (cancelMove.IsCancellationRequested) { }
        Check(moves == 1 && claims == 0 && File.ReadAllBytes(authorityFirst.StableManifestPath).SequenceEqual(restored),
            "cancelled move preserves predecessor without claim");
    }
    moves = 0;
    var authorityResult = await historyPublisher.PublishWithResultAsync(authorityNext, authorityRoot,
        static (r, _) => r, default, Claim, (_, pin, _) => { moves++; return pin.Length == 64; });
    Check(moves == 1 && claims == 0 && Sha(File.ReadAllBytes(authorityResult.StableManifestPath)) == authorityResult.ManifestSha256,
        "unchanged predecessor commits once");
    string creationRoot = Path.Combine(root, "authority-first-creation");
    Directory.CreateDirectory(creationRoot);
    string creationPointer = Path.Combine(creationRoot, "studio.project.json");
    moves = 0;
    bool creationRefused = false;
    try
    {
        await historyPublisher.PublishWithResultAsync(historyRequest with { RequireMissingManifest = true }, creationRoot,
            static (r, _) => r, default, Claim, (_, _, _) =>
            {
                moves++;
                File.WriteAllBytes(creationPointer, competing);
                return true;
            });
    }
    catch (IOException) { creationRefused = true; }
    Check(creationRefused && moves == 1 && claims == 0 && File.ReadAllBytes(creationPointer).SequenceEqual(competing),
        "competing first creation is preserved");
    Console.WriteLine("P1/U3 predecessor after callback PASS");

    using (var cancellationDuringPublish = new CancellationTokenSource())
    {
        byte[] cancellationPayload = new byte[16 * 1024 * 1024];
        var cancellationSupplement = new StudioSupplementArtifact("cancel-fill",
            StudioArtifactKind.CandidateRunProvenance, "000-cancel.bin", cancellationPayload,
            Sha(cancellationPayload), Unindexed: true);
        StudioCompilerPublicationRequest cancellationRequest = historyRequest with
        {
            BuildId = "history-cancelled",
            ExpectedManifestSha256 = historySecond.ManifestSha256,
            Supplements = historyRequest.Supplements!.Append(cancellationSupplement).ToArray()
        };
        var stagedFileObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stageWatcher = new FileSystemWatcher(historyRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName
        };
        stageWatcher.Created += (_, eventArgs) =>
        {
            string? parent = Path.GetFileName(Path.GetDirectoryName(eventArgs.FullPath));
            if (Path.GetFileName(eventArgs.FullPath) == "000-cancel.bin" &&
                parent?.StartsWith(".studio-staging-", StringComparison.Ordinal) == true)
            {
                cancellationDuringPublish.Cancel();
                stagedFileObserved.TrySetResult(true);
            }
        };
        stageWatcher.EnableRaisingEvents = true;
        int snapshotsBeforeCancellation = Directory.EnumerateDirectories(
            Path.Combine(historyRoot, "snapshots")).Count();
        bool cancellationObserved = false;
        try
        {
            await historyPublisher.PublishAsync(cancellationRequest, historyRoot,
                cancellationDuringPublish.Token);
        }
        catch (OperationCanceledException) { cancellationObserved = true; }
        bool stagedCancellationObserved = stagedFileObserved.Task.IsCompletedSuccessfully ||
            await Task.WhenAny(stagedFileObserved.Task, Task.Delay(TimeSpan.FromSeconds(10))) ==
            stagedFileObserved.Task;
        Check(cancellationObserved,
            "cancellation during staged Design Set payload write aborts before committing the next pointer");
        Check(stagedCancellationObserved,
            "cancellation fixture observes the bounded payload inside the private staging directory");
        Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(historyPointer),
            "cancelled Design Set publication preserves exact last-good manifest bytes");
        Check(!Directory.EnumerateDirectories(historyRoot).Any(path =>
                Path.GetFileName(path).StartsWith(".studio-staging-", StringComparison.Ordinal)) &&
            !Directory.EnumerateFiles(historyRoot).Any(path =>
                Path.GetFileName(path).StartsWith(".studio-project-", StringComparison.Ordinal) &&
                Path.GetFileName(path).EndsWith(".tmp", StringComparison.Ordinal)) &&
            Directory.EnumerateDirectories(Path.Combine(historyRoot, "snapshots")).Count() ==
                snapshotsBeforeCancellation,
            "cancelled Design Set publication removes partial staging without creating a snapshot or pointer temp");
    }
    Console.WriteLine("CWSP last-good cancellation PASS: stagedPayload=observed; priorManifestBytes=unchanged; " +
        "partialSnapshot=absent; stagingAndPointerTemps=cleaned.");

    async Task RefuseCurrentCas(string label,
        StudioCompilerPublicationRequest proposed, string errorCode)
    {
        try
        {
            await historyPublisher.PublishAsync(proposed, historyRoot);
            throw new InvalidOperationException(label + ": invalid current CAS was accepted.");
        }
        catch (StudioVisualizationException ex)
        {
            Check(ex.Message.Contains(errorCode, StringComparison.Ordinal),
                label + ": expected " + errorCode + ", actual " + ex.Message);
        }
    }
    var historyNext = historyRequest with
    {
        BuildId = "history-003",
        ExpectedManifestSha256 = historySecond.ManifestSha256
    };
    var unindexedPath = Path.Combine(historySecond.SnapshotDirectory, "unindexed-raw.json");
    byte[] tamperedRaw = (byte[])rawBytes.Clone();
    tamperedRaw[0] ^= 1; // same byte length, changed content only
    File.WriteAllBytes(unindexedPath, tamperedRaw);
    await RefuseCurrentCas("same-length unindexed raw mutation",
        historyNext, "CWSP1309");
    Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(historyPointer),
        "unindexed raw mutation cannot replace the last pointer");
    File.WriteAllBytes(unindexedPath, rawBytes);

    string internalManifest = Path.Combine(historySecond.SnapshotDirectory,
        "studio.project.json");
    byte[] intactInternal = File.ReadAllBytes(internalManifest);
    byte[] changedInternal = (byte[])intactInternal.Clone();
    changedInternal[^2] ^= 1;
    File.WriteAllBytes(internalManifest, changedInternal);
    await RefuseCurrentCas("self-contained CAS manifest mutation",
        historyNext, "CWSP1309");
    Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(historyPointer),
        "self-contained manifest mutation cannot replace the pointer");
    File.WriteAllBytes(internalManifest, intactInternal);

    using (JsonDocument intactDocument = JsonDocument.Parse(intactInternal))
    {
        string schema = intactDocument.RootElement.GetProperty("schemaVersion").GetString()
            ?? throw new InvalidDataException("CAS fixture has no schema version.");
        string duplicatePropertyText = Encoding.UTF8.GetString(intactInternal).Replace(
            "\"schemaVersion\":", "\"schemaVersion\":\"" + schema + "\",\"schemaVersion\":",
            StringComparison.Ordinal);
        Check(duplicatePropertyText != Encoding.UTF8.GetString(intactInternal),
            "duplicate-property fixture found the internal manifest schema field");
        File.WriteAllBytes(internalManifest, Encoding.UTF8.GetBytes(duplicatePropertyText));
    }
    await RefuseCurrentCas("duplicate self-contained CAS manifest property",
        historyNext, "CWSP1309");
    Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(historyPointer),
        "duplicate manifest property cannot replace the last pointer");
    File.WriteAllBytes(internalManifest, intactInternal);

    using (JsonDocument pointerDocument = JsonDocument.Parse(historyPointer))
    {
        JsonElement artifacts = pointerDocument.RootElement.GetProperty("artifacts");
        JsonElement firstArtifact = artifacts[0], secondArtifact = artifacts[1];
        string firstPath = firstArtifact.GetProperty("relativePath").GetString()!;
        string secondPath = secondArtifact.GetProperty("relativePath").GetString()!;
        string firstName = firstPath[(firstPath.LastIndexOf('/') + 1)..];
        string secondName = secondPath[(secondPath.LastIndexOf('/') + 1)..];
        Check(!firstName.Equals(secondName, StringComparison.OrdinalIgnoreCase),
            "case-collision fixture starts with distinct artifact names");
        string collisionPointerText = Encoding.UTF8.GetString(historyPointer).Replace(
            secondPath, secondPath[..(secondPath.LastIndexOf('/') + 1)] + firstName.ToUpperInvariant(),
            StringComparison.Ordinal);
        Check(collisionPointerText != Encoding.UTF8.GetString(historyPointer),
            "case-collision fixture changed one artifact path");
        byte[] collisionPointer = Encoding.UTF8.GetBytes(collisionPointerText);
        File.WriteAllBytes(historySecond.StableManifestPath, collisionPointer);
        await RefuseCurrentCas("case-colliding current pointer artifact paths with refreshed pointer digest",
            historyNext with { ExpectedManifestSha256 = Sha(collisionPointer) }, "CWSP1309");
        Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(collisionPointer),
            "publisher did not repair a case-colliding current pointer");
        File.WriteAllBytes(historySecond.StableManifestPath, historyPointer);
    }

    string caseSensitiveRoot = Path.Combine(root, "case-sensitive-inventory");
    string caseSensitiveSnapshot = Path.Combine(caseSensitiveRoot, "snapshots",
        Path.GetFileName(historySecond.SnapshotDirectory));
    Directory.CreateDirectory(caseSensitiveSnapshot);
    string upperCasePayload = Path.Combine(caseSensitiveSnapshot, "CaseOnly-U1.bin");
    string lowerCasePayload = Path.Combine(caseSensitiveSnapshot, "caseonly-u1.bin");
    bool caseSensitiveDirectory = CaseSensitiveDirectory.TryEnable(caseSensitiveSnapshot);
    if (caseSensitiveDirectory)
    {
        try
        {
            File.WriteAllBytes(Path.Combine(caseSensitiveRoot, "studio.project.json"), historyPointer);
            File.Copy(internalManifest, Path.Combine(caseSensitiveSnapshot, "studio.project.json"));
            byte[] collisionBytes = Encoding.UTF8.GetBytes("synthetic unindexed case-only collision");
            File.WriteAllBytes(upperCasePayload, collisionBytes);
            File.WriteAllBytes(lowerCasePayload, collisionBytes);
            Check(File.Exists(upperCasePayload) && File.Exists(lowerCasePayload) &&
                Directory.EnumerateFiles(caseSensitiveSnapshot)
                    .Count(path => Path.GetFileName(path).Equals("CaseOnly-U1.bin", StringComparison.OrdinalIgnoreCase)) == 2,
                "case-sensitive snapshot contains both physical unindexed names");
            try
            {
                await historyPublisher.PublishAsync(historyRequest with
                {
                    BuildId = "case-collision",
                    ExpectedManifestSha256 = Sha(historyPointer)
                }, caseSensitiveRoot);
                throw new InvalidOperationException("Physical case-colliding snapshot was accepted.");
            }
            catch (StudioVisualizationException ex)
            {
                Check(ex.Message.Contains("CWSP1309", StringComparison.Ordinal),
                    "physical case-colliding snapshot returns CWSP1309");
            }
            Check(File.ReadAllBytes(Path.Combine(caseSensitiveRoot, "studio.project.json")).SequenceEqual(historyPointer),
                "physical case-colliding inventory cannot replace the last pointer");
            Console.WriteLine("U1 physical unindexed case-only file collision PASS");
        }
        finally
        {
            if (File.Exists(upperCasePayload)) File.Delete(upperCasePayload);
            if (File.Exists(lowerCasePayload)) File.Delete(lowerCasePayload);
        }
    }
    else
    {
        Console.WriteLine("U1 physical case-only file collision NotRun: case-sensitive directory mode unavailable");
    }

    // Even with a freshly recalculated expected SHA, a reworded current
    // pointer is not the exact pointer derived from the snapshot's manifest.
    string pointerText = Encoding.UTF8.GetString(historyPointer);
    string changedPointerText = pointerText.Replace("Integrity candidate fixture",
        "INTEGRITY candidate fixture", StringComparison.Ordinal);
    Check(changedPointerText != pointerText, "pointer mutation fixture matches title");
    byte[] changedPointer = Encoding.UTF8.GetBytes(changedPointerText);
    File.WriteAllBytes(historySecond.StableManifestPath, changedPointer);
    await RefuseCurrentCas("rehash forged stable pointer",
        historyNext with { ExpectedManifestSha256 = Sha(changedPointer) }, "CWSP1309");
    Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(changedPointer),
        "publisher did not repair or overwrite forged current pointer");
    File.WriteAllBytes(historySecond.StableManifestPath, historyPointer);

    // Stage journals may not report successful RTL emission without bytes
    // or report NotRun while an accepted-by-backend candidate is provided.
    await RefuseCurrentCas("missing RTL despite Completed emission",
        historyNext with { Backend = null }, "CWSP1310");
    await RefuseCurrentCas("RTL present despite NotRun emission",
        historyNext with
        {
            Stages = stages.Select(stage =>
                stage.Stage == CompilationStage.RtlEmission
                    ? stage with { Status = CompilationStageStatus.NotRun }
                    : stage).ToArray()
        }, "CWSP1310");
    Check(File.ReadAllBytes(historySecond.StableManifestPath).SequenceEqual(historyPointer),
        "contradictory RTL stage status cannot change current pointer");

    // A mixed multi-root publication may have no RTL for the selected default
    // backend while a different independently indexed root emitted candidate RTL.
    string supplementOnlyRoot = Path.Combine(root, "rtl-supplement-only");
    Directory.CreateDirectory(supplementOnlyRoot);
    byte[] supplementaryRtlBytes = Encoding.UTF8.GetBytes(
        "module independent_root(output logic ready); assign ready = 1'b1; endmodule\n");
    var supplementOnly = await historyPublisher.PublishAsync(historyRequest with
    {
        BuildId = "supplement-only-rtl",
        Backend = null,
        Supplements = historyRequest.Supplements!.Append(new StudioSupplementArtifact(
            "independent-root-rtl", StudioArtifactKind.SystemVerilog,
            "independent-root.sv", supplementaryRtlBytes, Sha(supplementaryRtlBytes))).ToArray()
    }, supplementOnlyRoot);
    using (var supplementManifest = JsonDocument.Parse(File.ReadAllBytes(supplementOnly.StableManifestPath)))
        Check(supplementOnly.Status == StudioPublicationStatus.CandidateOnly &&
              supplementManifest.RootElement.GetProperty("artifacts").EnumerateArray().Any(a =>
                  a.GetProperty("id").GetString() == "independent-root-rtl" &&
                  a.GetProperty("kind").GetString() == "systemVerilog" &&
                  a.GetProperty("sha256").GetString() == Sha(supplementaryRtlBytes)),
            "Completed RTL stage accepts an independently emitted, hash-bound SystemVerilog supplement without labeling it as default backend output");

    // After negative mutations were repaired *by the test owner*, a new
    // candidate may commit. The publisher itself never repairs damaged CAS.
    var historyThird = await historyPublisher.PublishAsync(historyNext, historyRoot);
    Check(historyThird.Status == StudioPublicationStatus.CandidateOnly &&
        historyThird.SnapshotDigest != historySecond.SnapshotDigest,
        "valid CAS chain remains forward-progress capable without proof promotion");

    async Task Refused(HardwareCompilationRequest input,
        HardwareCandidateResearchResult produced,
        IReadOnlyList<StudioCandidateRawReport>? reports, string name,
        string expectedCode)
    {
        var refused = await new StudioCompilationPublicationService(
            new ResearchOnlyCompiler(produced), new StudioSnapshotPublisher())
            .ResearchAndPublishCandidateAsync(input, "cwint09fixture",
                "CWINT09 candidate-only fixture", "build-" + name, root, reports);
        Check(refused.Publication is null &&
            refused.PublicationRefusal?.Contains(expectedCode, StringComparison.Ordinal) == true,
            name + " must fail closed with " + expectedCode + "; observed " + refused.PublicationRefusal);
        Check(File.ReadAllBytes(receipt.StableManifestPath).SequenceEqual(active),
            name + " cannot change last committed pointer");
    }

    await Refused(request, candidate with
    {
        ValidatedDesign = new HwValidatedDesign(
            design, Sha(new CircuitWeave.Visualization.Export.StudioHwirPreviewSerializer()
                .Serialize(design)), [])
    }, [raw], "synthetic-hwir-preview", "CWEXT1510");
    await Refused(request, candidate with
    {
        CandidateRtl = backend with { Files = [rtl with
        {
            Content = sv.Replace("lhs + rhs", "lhs - rhs", StringComparison.Ordinal)
        }] }
    }, [raw], "rtl-stale-byte-sha", "CWSP0905");
    await Refused(request, candidate with
    {
        Stages = stages.Select(s => s.Stage == CompilationStage.IndependentVerification
            ? s with { Status = CompilationStageStatus.Completed } : s).ToArray()
    }, [raw], "fake-verified-stage", "CWEXT1505");
    await Refused(request, candidate, [raw, raw with { Id = "tool-second" }],
        "duplicated-original-path", "CWSP0904");
    await Refused(request, candidate, [raw with { OriginalRelativePath = "../escape.txt" }],
        "unsafe-original-path", "CWSP0904");
    await Refused(request, candidate, [raw with
    {
        Bytes = Encoding.UTF8.GetBytes("replaced status"), Sha256 = raw.Sha256
    }], "wrong-raw-sha", "CWSP0904");
    await Refused(request with
    {
        Target = request.Target with { ToolchainDigest = "not-a-digest" }
    }, candidate, [raw], "bad-toolchain-pin", "CWSP0901");
    await Refused(request, candidate with { Status = HardwareCandidateStatus.Refused },
        [raw], "research-refusal", "CWSP0903");

    // A rehashed semantic RTL mutation can be retained ONLY as another
    // candidate. No publisher or preflight can certify RTL equivalence.
    string changedSv = sv.Replace("lhs + rhs", "lhs - rhs", StringComparison.Ordinal);
    var changedRtl = rtl with { Content = changedSv, Sha256 = ShaText(changedSv) };
    var mutant = candidate with
    {
        CandidateRtl = backend with { Files = [changedRtl] }
    };
    var mutation = await new StudioCompilationPublicationService(
        new ResearchOnlyCompiler(mutant), new StudioSnapshotPublisher())
        .ResearchAndPublishCandidateAsync(request, "cwint09fixture",
            "CWINT09 candidate-only fixture", "build-mutation", root);
    Check(mutation.Publication is { Status: StudioPublicationStatus.CandidateOnly } &&
        mutation.Publication.SnapshotDigest != receipt.SnapshotDigest,
        "rehash permits diagnostics but never equivalence or acceptance");
    var mutatedActive = File.ReadAllBytes(receipt.StableManifestPath);
    Check(!mutatedActive.SequenceEqual(active), "distinct candidate must change CAS pointer");
    Check(File.ReadAllBytes(golden).SequenceEqual(goldenBytes),
        "source fixture was not modified by the publisher");

    // Simulate power loss after staging and before stable-manifest replacement.
    // Next locked publication removes only known GUID staging/temp names.
    string orphan = Path.Combine(root, ".studio-staging-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(orphan);
    File.WriteAllText(Path.Combine(orphan, "incomplete.bin"), "UNCOMMITTED");
    string tempPointer = Path.Combine(root,
        ".studio-project-" + Guid.NewGuid().ToString("N") + ".tmp");
    File.WriteAllText(tempPointer, "UNCOMMITTED");
    var replay = await service.ResearchAndPublishCandidateAsync(request,
        "cwint09fixture", "CWINT09 candidate-only fixture", "build-001", root, [raw]);
    Check(replay.Publication is { ReusedSnapshot: true } &&
        !Directory.Exists(orphan) && !File.Exists(tempPointer),
        "crash leftovers cleaned with immutable CAS replay");
    Check(File.ReadAllBytes(golden).SequenceEqual(goldenBytes),
        "source bytes unchanged across replay and crash recovery");
    // A stale 'expected no manifest' CAS cannot replace an existing pointer.
    var beforeStaleCas = File.ReadAllBytes(receipt.StableManifestPath);
    try
    {
        await new StudioSnapshotPublisher().PublishAsync(
            new StudioCompilerPublicationRequest("cwint09fixture",
                "CWINT09 candidate-only fixture", "build-cas-race", validated,
                request.Target, stages, backend, RequireMissingManifest: true), root);
        throw new InvalidOperationException("Expected missing-manifest CAS refusal.");
    }
    catch (StudioVisualizationException ex) when (ex.Message.Contains("CWSP1307", StringComparison.Ordinal)) { }
    Check(File.ReadAllBytes(receipt.StableManifestPath).SequenceEqual(beforeStaleCas),
        "missing-pointer race cannot overwrite an existing pointer");

    // When supported by the host, the publication root must not be a symlink.
    string link = Path.Combine(root, "linked-out");
    string linkTarget = Path.Combine(root, "link-target");
    Directory.CreateDirectory(linkTarget);
    bool linkCreated = false;
    try
    {
        Directory.CreateSymbolicLink(link, linkTarget);
        linkCreated = true;
        var linked = await service.ResearchAndPublishCandidateAsync(request,
            "cwint09fixture", "CWINT09 candidate-only fixture",
            "build-linked", link, [raw]);
        Check(linked.Publication is null &&
            linked.PublicationRefusal?.Contains("CWSP0902", StringComparison.Ordinal) == true,
            "linked output workspace denied before research or CAS");
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or
        PlatformNotSupportedException or IOException)
    {
        Console.WriteLine("CW-INT-09 symlink-negative NOT RUN: " + ex.GetType().Name);
    }
    finally
    {
        if (linkCreated)
            Directory.Delete(link);
    }
    Check(File.ReadAllBytes(receipt.StableManifestPath).SequenceEqual(beforeStaleCas),
        "stale-pointer and linked workspace refusal preserve active manifest");

    // CW-INT-07 → CW-INT-09: pass journals are published by the existing
    // immutable candidate publisher, not by a second sidecar writer/authority.
    // This is a synthetic test fixture; no hardware equivalence is inferred.
    const string passOptions = "{\"fixture\":\"no-op\"}";
    string projectedDigest = codec.ComputeSha256(design with
    {
        TopModule = module.Id, Modules = [module with { Origin = origin }],
        Evidence = []
    });
    var passEntry = new HardwareModulePassExecutionRecord(
        "fixture-identity", 0, module.Id, false)
    {
        PlanOrdinal = 0,
        Mode = HardwarePassDependencyMode.Serial,
        Effects = HardwareModulePassEffects.ReadModule,
        PassVersion = "fixture/v1", ProfileId = "fixture/unqualified",
        ExactOptions = passOptions, OptionsSha256 = ShaText(passOptions),
        OriginalCanonicalDigest = projectedDigest,
        PostCanonicalDigest = projectedDigest,
        ChildCanonicalDigests = new SortedDictionary<string, string>(StringComparer.Ordinal)
    };
    var realJournal = HardwarePassJournalCodec.Seal(codecDigest, codecDigest, [passEntry]);
    var journalStages = stages.Select(stage =>
        stage.Stage == CompilationStage.HardwareIrValidation ?
            stage with { Message = "Candidate HWIR journal " + realJournal.Sha256 } : stage).ToArray();
    var journalCandidate = candidate with
    {
        PassJournal = realJournal,
        Stages = journalStages
    };
    var journalWorkspace = Path.Combine(root, "journal-workspace");
    Directory.CreateDirectory(journalWorkspace);
    var journalService = new StudioCompilationPublicationService(
        new ResearchOnlyCompiler(journalCandidate), new StudioSnapshotPublisher());
    var journalPublished = await journalService.ResearchAndPublishCandidateAsync(
        request, "cwint09journal", "CWINT07 journal fixture", "build-journal",
        journalWorkspace);
    Check(journalPublished.Publication is { Status: StudioPublicationStatus.CandidateOnly },
        "versioned P09 journal must be allowed as candidate-only provenance");
    byte[] passBytes = HardwarePassJournalCodec.Serialize(realJournal);
    var journalReceipt = journalPublished.Publication!;
    var passPath = Path.Combine(journalReceipt.SnapshotDirectory, "cw-int07-pass-journal.json");
    Check(File.Exists(passPath) && File.ReadAllBytes(passPath).SequenceEqual(passBytes),
        "real journal canonical v1 bytes retained inside immutable CAS snapshot");
    var parsedPass = HardwarePassJournalCodec.Deserialize(File.ReadAllBytes(passPath));
    HardwarePassJournalCodec.RequireCandidate(parsedPass, design);
    byte[] passPointer = File.ReadAllBytes(journalReceipt.StableManifestPath);

    async Task JournalRefused(HardwareCandidateResearchResult changed, string name)
    {
        var result = await new StudioCompilationPublicationService(
            new ResearchOnlyCompiler(changed), new StudioSnapshotPublisher())
            .ResearchAndPublishCandidateAsync(request,
                "cwint09journal", "CWINT07 journal fixture", "build-" + name,
                journalWorkspace);
        Check(result.Publication is null && result.PublicationRefusal?.Contains(
                "CWSP0905", StringComparison.Ordinal) == true,
            name + " must refuse stale/mutated journal");
        Check(File.ReadAllBytes(journalReceipt.StableManifestPath).SequenceEqual(passPointer),
            name + " must not modify last committed Studio pointer");
    }
    await JournalRefused(journalCandidate with
    {
        PassJournal = realJournal with { Sha256 = ShaText("forged-journal-sha") }
    }, "hash-mutated");
    await JournalRefused(journalCandidate with
    {
        PassJournal = HardwarePassJournalCodec.Seal(codecDigest, ShaText("stale-hwir"), [passEntry])
    }, "post-hwir-stale");
    await JournalRefused(journalCandidate with { Stages = stages }, "unbound-stage");
    await JournalRefused(journalCandidate with
    {
        PassJournal = realJournal with { Entries = [passEntry with
        {
            ChildCanonicalDigests = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["bogus-child"] = ShaText("stale-child")
            }
        }] }
    }, "child-tampered");
    Check(File.ReadAllBytes(golden).SequenceEqual(goldenBytes),
        "journal publication and refusal never mutate synthetic Golden source bytes");
    Console.WriteLine("CW-INT-07 CAS journal fixture: immutable publish, canonical replay, stale digest/options and pointer rollback.");

    // Deliberate on-disk corruption must not repair an immutable snapshot.
    File.AppendAllText(stored, "TAMPER");
    var pointerBeforeCorruption = File.ReadAllBytes(receipt.StableManifestPath);
    var tampered = await service.ResearchAndPublishCandidateAsync(request,
        "cwint09fixture", "CWINT09 candidate-only fixture", "build-001", root, [raw]);
    Check(tampered.Publication is null &&
        tampered.PublicationRefusal?.Contains("CWSP0905", StringComparison.Ordinal) == true,
        "tampered CAS snapshot refused");
    Check(File.ReadAllBytes(receipt.StableManifestPath).SequenceEqual(pointerBeforeCorruption),
        "tampered CAS rollback preserves valid pointer");

    // CompileAsync is not a loophole for structural candidates or fake proof.
    var legacy = await service.CompileAndPublishAsync(request, "cwint09fixture",
        "CWINT09 candidate-only fixture", "build-legacy", root);
    Check(legacy.Publication is null &&
        legacy.PublicationRefusal?.Contains("CWSP0101", StringComparison.Ordinal) == true,
        "accepted-path refused result never becomes a candidate publication");

    var acceptedShapeOnly = new ResearchOnlyCompiler(candidate)
    {
        CompileReturn = new HardwareCompilationResult(true, stages, [], backend, null, validated)
    };
    var acceptedPath = await new StudioCompilationPublicationService(
        acceptedShapeOnly, new StudioSnapshotPublisher())
        .CompileAndPublishAsync(request, "cwint09fixture",
            "CWINT09 candidate-only fixture", "build-fake-accepted", root);
    Check(acceptedPath.Publication is null &&
        acceptedPath.PublicationRefusal?.Contains("CWSP0103", StringComparison.Ordinal) == true,
        "candidate publisher must not impersonate accepted publication");

    using var cts = new CancellationTokenSource();
    cts.Cancel();
    try
    {
        await service.ResearchAndPublishCandidateAsync(request, "cwint09fixture",
            "CWINT09 candidate-only fixture", "cancelled", root, null, cts.Token);
        throw new InvalidOperationException("Cancelled publication unexpectedly completed.");
    }
    catch (OperationCanceledException) { }
    Check(File.ReadAllBytes(receipt.StableManifestPath).SequenceEqual(pointerBeforeCorruption),
        "cancellation cannot update pointer");
    Check(File.ReadAllBytes(golden).SequenceEqual(goldenBytes),
        "source fixture unchanged after refusals and cancellation");
    Console.WriteLine("CW-INT-09 MANAGED SAFE-SCOPE PASS: canonical HWIR, candidate RTL, stage journal, untrusted raw, stale-pointer/CAS, mutation/refusal/cancel/crash.");
    Console.WriteLine("CW-INT-09 NATIVE/INDEPENDENT NOT RUN: source fixture and backend are synthetic; CIRCT, ToolBridge binary pins, P02/P06 and Golden CPU qualification not executed.");
    Console.WriteLine("Snapshot CAS SHA-256: " + receipt.SnapshotDigest);
    Console.WriteLine("Canonical HWIR file SHA-256: " + Sha(actualHwir));
}
finally
{
    Directory.Delete(root, recursive: true);
}

sealed class ResearchOnlyCompiler(HardwareCandidateResearchResult candidate) : IHardwareCompilationCoordinator
{
    public int ResearchCalls { get; private set; }
    public int CompileCalls { get; private set; }
    public HardwareCompilationResult? CompileReturn { get; set; }

    public Task<HardwareCandidateResearchResult> ResearchCandidateAsync(
        HardwareCompilationRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ResearchCalls++;
        return Task.FromResult(candidate);
    }

    public Task<HardwareCompilationResult> CompileAsync(
        HardwareCompilationRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CompileCalls++;
        return Task.FromResult(CompileReturn ?? new HardwareCompilationResult(
            false, [], [], null, null));
    }
}

sealed class ProbeComponent : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        Hw.Module(context, "ProbeComponent", builder =>
        {
            var lhs = builder.Input<U8>("lhs");
            var rhs = builder.Input<U8>("rhs");
            var result = builder.Output<U8>("result");
            builder.Assign(result, Hw.Add(Hw.Read(lhs), Hw.Read(rhs)));
        });
}

static class CaseSensitiveDirectory
{
    private const uint FileCaseSensitiveInfo = 23;
    private const uint CaseSensitiveDirectoryFlag = 1;
    private const uint FileReadAttributes = 0x80;
    private const uint FileWriteAttributes = 0x100;
    private const uint ShareReadWriteDelete = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Information { public uint Flags; }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, nint security,
        uint creation, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, uint informationClass,
        ref Information information, uint size);

    public static bool TryEnable(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        using SafeFileHandle handle = CreateFile(path, FileReadAttributes | FileWriteAttributes,
            ShareReadWriteDelete, 0, OpenExisting, BackupSemantics, 0);
        if (handle.IsInvalid) return false;
        Information information = new() { Flags = CaseSensitiveDirectoryFlag };
        return SetFileInformationByHandle(handle, FileCaseSensitiveInfo, ref information,
            (uint)Marshal.SizeOf<Information>());
    }
}

