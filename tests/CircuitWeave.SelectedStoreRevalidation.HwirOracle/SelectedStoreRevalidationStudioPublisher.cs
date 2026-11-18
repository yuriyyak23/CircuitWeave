using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using HybridCPU.Compiler.HardwareBridge.Hwir;

internal static class SelectedStoreRevalidationStudioPublisher
{
    private const string Head = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
    private const string Golden = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
    private static string Sha(ReadOnlySpan<byte> b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    public static async Task PublishAsync(string modelArg, string candidateArg, string publishArg,
        string? runtimeArg = null, string? expectedManifestSha256 = null, string? storeRuntimeArg = null)
    {
        string producer = Path.GetFullPath(Environment.CurrentDirectory);
        string artifacts = Path.Combine(producer, "artifacts", "processor-20261114");
        string model = Path.GetFullPath(modelArg), candidate = Path.GetFullPath(candidateArg), publish = Path.GetFullPath(publishArg);
        if (!Directory.Exists(candidate) || !candidate.StartsWith(artifacts + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !publish.StartsWith(artifacts + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || File.Exists(publish))
            throw new InvalidDataException("Candidate and publication path must remain below processor artifacts.");
        string existingManifest = Path.Combine(publish, "studio.project.json");
        if (expectedManifestSha256 is null)
        {
            if (Directory.Exists(publish)) throw new InvalidDataException("New publication root already exists; use compare-and-swap update for an existing project.");
        }
        else
        {
            if (!Directory.Exists(publish) || !File.Exists(existingManifest) || Sha(File.ReadAllBytes(existingManifest)) != expectedManifestSha256)
                throw new InvalidDataException("Existing stable Studio manifest does not match the expected compare-and-swap digest.");
        }
        string modelRoot = Path.GetFileName(model).Equals("HybridCPU_ISE", StringComparison.OrdinalIgnoreCase) ? model : Path.Combine(model, "HybridCPU_ISE");
        string repoRoot = Path.GetFileName(model).Equals("HybridCPU_ISE", StringComparison.OrdinalIgnoreCase) ? Directory.GetParent(model)!.FullName : model;
        string head = (await Run("git", ["-C", repoRoot, "rev-parse", "HEAD"])).Trim();
        if (head != Head) throw new InvalidDataException("Model HEAD differs from pinned active worktree: " + head);

        string memoryRel = "CloseToHSL/Core/Pipeline/Stages/Memory/CPU_Core.PipelineExecution.Memory.cs";
        string layoutRel = "CloseToHSL/Core/Runtime/Memory/Translation/CpuPhysicalRangeLayout.cs";
        string retireRel = "CloseToHSL/Core/Pipeline/Retire/Evidence/CPU_Core.PipelineExecution.Retire.cs";
        byte[] memory = File.ReadAllBytes(Path.Combine(modelRoot, memoryRel)), layout = File.ReadAllBytes(Path.Combine(modelRoot, layoutRel)), retire = File.ReadAllBytes(Path.Combine(modelRoot, retireRel));
        foreach (var (name, bytes) in new[] { ("source-active-memory.cs", memory), ("source-active-layout.cs", layout), ("source-active-retire.cs", retire) })
            if (!bytes.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(candidate, name)))) throw new InvalidDataException("Candidate source differs from current active bytes: " + name);

        var tc = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
        var design = BridgeHwirSelectedStoreRevalidation.Compile(memory, layout, retire, tc);
        byte[] hwir = new CanonicalHwirSerializer().Serialize(design);
        byte[] candidateHwir = File.ReadAllBytes(Path.Combine(candidate, "selected-store-revalidation.hwir.json"));
        if (!hwir.AsSpan().SequenceEqual(candidateHwir)) throw new InvalidDataException("Fresh source-bound HWIR differs from the selected candidate.");
        byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
        byte[] candidateMlir = File.ReadAllBytes(Path.Combine(candidate, "selected-store-revalidation.mlir"));
        if (!mlir.AsSpan().SequenceEqual(candidateMlir)) throw new InvalidDataException("Fresh MLIR differs from the selected candidate.");

        byte[] provenance = File.ReadAllBytes(Path.Combine(candidate, "candidate-provenance.json"));
        byte[] independent = File.ReadAllBytes(Path.Combine(candidate, "independent-check-parent-final.json"));
        int vectorCount;
        using (JsonDocument p = JsonDocument.Parse(provenance))
        {
            vectorCount = p.RootElement.GetProperty("vectorSet").GetProperty("count").GetInt32();
            if (p.RootElement.GetProperty("modelHead").GetString() != Head || p.RootElement.GetProperty("goldenCommit").GetString() != Golden || vectorCount < 100)
                throw new InvalidDataException("Candidate provenance is outside pinned scope or vector set changed.");
        }
        using (JsonDocument d = JsonDocument.Parse(independent))
        {
            JsonElement x = d.RootElement;
            if (x.GetProperty("status").GetString() != "PASS_SOURCE_BYTES_INDEPENDENT_TRUTH_TABLE_AND_ICARUS_RTL" || x.GetProperty("modelHead").GetString() != Head || x.GetProperty("goldenCommit").GetString() != Golden ||
                x.GetProperty("vectorCount").GetInt32() != vectorCount || !x.GetProperty("negativeSourceHashDriftRejected").GetBoolean())
                throw new InvalidDataException("Independent check receipt did not meet required pinned checks.");
            ValidateReceiptHashes(x, candidate);
        }

        string release = Path.Combine(artifacts, "release-processor-studio-sources-v8");
        byte[] inventory = File.ReadAllBytes(Path.Combine(release, "source-inventory.json"));
        byte[] captured = File.ReadAllBytes(Path.Combine(release, "captured-sources.json"));
        byte[] dependencies = File.ReadAllBytes(Path.Combine(release, "source-dependencies.json"));
        byte[] exportReceipt = File.ReadAllBytes(Path.Combine(release, "export-receipt.json"));
        using (JsonDocument invDoc = JsonDocument.Parse(inventory))
        using (JsonDocument capDoc = JsonDocument.Parse(captured))
        using (JsonDocument depDoc = JsonDocument.Parse(dependencies))
        using (JsonDocument expDoc = JsonDocument.Parse(exportReceipt))
        {
            JsonElement inv = invDoc.RootElement, cap = capDoc.RootElement, dep = depDoc.RootElement, exp = expDoc.RootElement;
            if (inv.GetProperty("disposition").GetString() != "incomplete-unqualified" || exp.GetProperty("status").GetString() != "PASS_RELEASE_SOURCE_AND_GENERATOR_BYTES_REHASHED" || exp.GetProperty("modelHead").GetString() != Head ||
                cap.GetProperty("inventorySha256").GetString() != Sha(inventory) || dep.GetProperty("semanticReportSha256").GetString() != inv.GetProperty("semanticReportSha256").GetString())
                throw new InvalidDataException("Release inventory-v8 receipts are stale or qualification changed.");
            foreach (var (relative, bytes) in new[] { (memoryRel, memory), (layoutRel, layout), (retireRel, retire) })
            {
                string full = Path.GetFullPath(Path.Combine(modelRoot, relative));
                JsonElement indexed = inv.GetProperty("capturedSourceFiles").EnumerateArray().Single(f => Path.GetFullPath(f.GetProperty("path").GetString()!).Equals(full, StringComparison.OrdinalIgnoreCase));
                if (indexed.GetProperty("sha256").GetString() != Sha(bytes)) throw new InvalidDataException("Release inventory source hash is stale: " + relative);
                JsonElement payload = cap.GetProperty("files").EnumerateArray().Single(f => Path.GetFullPath(f.GetProperty("path").GetString()!).Equals(full, StringComparison.OrdinalIgnoreCase));
                if (!Convert.FromBase64String(payload.GetProperty("bytes").GetString()!).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Captured Release source payload differs: " + relative);
            }
            RequireMember(inv, "global::YAKSys_Hybrid_CPU.Processor.CPU_Core", "M:YAKSys_Hybrid_CPU.Processor.CPU_Core.RequireCurrentSelectedStoreLayout(YAKSys_Hybrid_CPU.Core.StoreMicroOp,YAKSys_Hybrid_CPU.Core.Memory.CpuPhysicalRangeLayout)", Path.GetFullPath(Path.Combine(modelRoot, memoryRel)));
            RequireMember(inv, "global::YAKSys_Hybrid_CPU.Processor.CPU_Core", "M:YAKSys_Hybrid_CPU.Processor.CPU_Core.PrevalidateScalarStoreEffect(System.UInt64,System.Byte,System.String)", Path.GetFullPath(Path.Combine(modelRoot, retireRel)));
            RequireMember(inv, "global::YAKSys_Hybrid_CPU.Core.Memory.CpuPhysicalRangeLayout", "M:YAKSys_Hybrid_CPU.Core.Memory.CpuPhysicalRangeLayout.MatchesTranslation(YAKSys_Hybrid_CPU.Core.Memory.CpuPhysicalRangeLayout)", Path.GetFullPath(Path.Combine(modelRoot, layoutRel)));
        }

        string runtimeRoot = runtimeArg is null ? Path.Combine(artifacts, "selected-store-current-pte-active-only-v5") : Path.GetFullPath(runtimeArg);
        if (!runtimeRoot.StartsWith(artifacts + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Runtime evidence must remain below processor artifacts.");
        byte[] runtime = File.ReadAllBytes(Path.Combine(runtimeRoot, "comparison.json"));
        byte[] trace = File.ReadAllBytes(Path.Combine(runtimeRoot, "selected-store-current-pte-active-only.jsonl"));
        using (JsonDocument rt = JsonDocument.Parse(runtime))
        {
            JsonElement x = rt.RootElement;
            if (x.GetProperty("status").GetString() != "ACTIVE_GOLDEN_SELECTED_TESTS_AND_OBSERVATIONS_MATCH" || x.GetProperty("goldenCommit").GetString() != Golden || !x.GetProperty("selectedStoreCurrentPteProbeIncluded").GetBoolean() ||
                x.GetProperty("selectedStoreCurrentPteProbeTraceSha256").GetString() != Sha(trace)) throw new InvalidDataException("Runtime PTE evidence is absent, stale, or does not identify its active-only boundary.");
        }

        byte[]? storePolicyReceipt = null, storePolicyCheck = null, storePolicyTrx = null;
        byte[]? staleStoreReceipt = null, staleStoreTrx = null;
        byte[]? backingOwnerReceipt = null, backingOwnerTrx = null;
        byte[]? goldenStoreByteComparison = null;
        byte[]? storeTestSource = null, storeTestingOverlay = null, storeTestingPatch = null;
        byte[]? storeBaseFixtureManifest = null;
        if (storeRuntimeArg is not null)
        {
            string storeRoot = Path.GetFullPath(storeRuntimeArg);
            if (!storeRoot.StartsWith(artifacts + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Store runtime evidence must remain below processor artifacts.");
            byte[] ReadStore(string name) => File.ReadAllBytes(Path.Combine(storeRoot, name));
            storePolicyReceipt = ReadStore("provider-policy-reject-receipt.json");
            storePolicyCheck = ReadStore("provider-policy-reject-independent-check.json");
            storePolicyTrx = ReadStore("provider-policy-reject.trx");
            staleStoreReceipt = ReadStore("stale-backing-store-receipt.json");
            staleStoreTrx = ReadStore("stale-backing-store.trx");
            backingOwnerReceipt = ReadStore("selected-store-backing-owner-receipt.json");
            backingOwnerTrx = ReadStore("owner-only.trx");
            goldenStoreByteComparison = ReadStore("pinned-golden-store-byte-comparison.json");
            storeTestSource = ReadStore("Rf105SingleLaneScalarStoreMemoryCycleTests.cs");
            storeTestingOverlay = ReadStore("CPU_Core.PipelineExecution.Retire.TESTING-overlay.cs");
            storeTestingPatch = ReadStore("TESTING-hooks.patch");
            storeBaseFixtureManifest = ReadStore("successful-store-fixture-manifest.json");
            ValidateStorePolicyReceipt(storePolicyReceipt, storePolicyCheck, storePolicyTrx, storeTestSource, storeTestingOverlay, repoRoot);
            ValidateStaleStoreReceipt(staleStoreReceipt, staleStoreTrx, repoRoot);
            ValidateOwnerReceipt(backingOwnerReceipt, backingOwnerTrx);
            ValidateGoldenStoreByteComparison(goldenStoreByteComparison);
        }

        var extras = new List<StudioSupplementArtifact>();
        void Add(string id, string name, byte[] bytes, StudioArtifactKind kind = StudioArtifactKind.CandidateRunProvenance) => extras.Add(new(id, kind, name, bytes, Sha(bytes)));
        Add("candidate-provenance", "candidate-provenance.json", provenance);
        Add("independent-check-parent-final", "independent-check-parent-final.json", independent);
        Add("release-export-receipt", "release-export-receipt.json", exportReceipt);
        Add("runtime-pte-receipt", "runtime-pte-comparison.json", runtime);
        Add("runtime-pte-trace", "selected-store-current-pte-active-only.jsonl", trace);
        if (storeRuntimeArg is not null)
        {
            Add("runtime-store-policy-reject-receipt", "provider-policy-reject-receipt.json", storePolicyReceipt!);
            Add("runtime-store-policy-reject-check", "provider-policy-reject-independent-check.json", storePolicyCheck!);
            Add("runtime-store-policy-reject-trx", "provider-policy-reject.trx", storePolicyTrx!);
            Add("runtime-store-stale-epoch-receipt", "stale-backing-store-receipt.json", staleStoreReceipt!);
            Add("runtime-store-stale-epoch-trx", "stale-backing-store.trx", staleStoreTrx!);
            Add("runtime-store-owner-atomic-receipt", "selected-store-backing-owner-receipt.json", backingOwnerReceipt!);
            Add("runtime-store-owner-atomic-trx", "owner-only.trx", backingOwnerTrx!);
            Add("runtime-store-golden-source-comparison", "pinned-golden-store-byte-comparison.json", goldenStoreByteComparison!);
            Add("runtime-store-test-source", "Rf105SingleLaneScalarStoreMemoryCycleTests.cs", storeTestSource!);
            Add("runtime-store-testing-overlay", "CPU_Core.PipelineExecution.Retire.TESTING-overlay.cs", storeTestingOverlay!);
            Add("runtime-store-testing-patch", "TESTING-hooks.patch", storeTestingPatch!);
            Add("runtime-store-base-fixture-manifest", "successful-store-fixture-manifest.json", storeBaseFixtureManifest!);
        }
        Add("captured-release-inventory", "source-inventory.json", inventory, StudioArtifactKind.SourceInventory);
        Add("captured-release-sources", "captured-sources.json", captured, StudioArtifactKind.CapturedSources);
        Add("captured-release-dependencies", "source-dependencies.json", dependencies, StudioArtifactKind.SourceDependencies);
        Add("active-memory-source", "source-active-memory.cs", memory);
        Add("active-layout-source", "source-active-layout.cs", layout);
        Add("active-retire-source", "source-active-retire.cs", retire);
        Add("candidate-hwir", "selected-store-revalidation.hwir.json", candidateHwir);
        Add("candidate-mlir", "selected-store-revalidation.mlir", candidateMlir);
        foreach (string file in new[] { "selected-store-revalidation.vectors.json", "selected-store-revalidation.tb.sv", "selected-store-revalidation.sv", "simulation.log", "selected-store-revalidation.mutant.sv" })
            if (File.Exists(Path.Combine(candidate, file))) Add("candidate-" + file.Replace('.', '-'), file, File.ReadAllBytes(Path.Combine(candidate, file)));

        byte[] rtl = File.ReadAllBytes(Path.Combine(candidate, "selected-store-revalidation.sv"));
        var backend = new HardwareBackendResult(true, [new RtlSourceFile("selected-store-revalidation.sv", Encoding.UTF8.GetString(rtl), Sha(rtl))], Array.Empty<HwDiagnostic>(), Sha(mlir));
        string sourceDigest = Sha(Encoding.UTF8.GetBytes(string.Join('|', Sha(memory), Sha(layout), Sha(retire), Sha(inventory), Sha(candidateHwir), Sha(independent),
            storePolicyReceipt is null ? "" : Sha(storePolicyReceipt), staleStoreReceipt is null ? "" : Sha(staleStoreReceipt),
            backingOwnerReceipt is null ? "" : Sha(backingOwnerReceipt), goldenStoreByteComparison is null ? "" : Sha(goldenStoreByteComparison))));
        Directory.CreateDirectory(publish);
        var stages = new[]
        {
            new CompilationStageRecord(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Selected-store source members resolve in captured Release inventory v8; broader inventory remains incomplete-unqualified."),
            new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.Completed, "Active Memory, Layout and Retire bytes match the model worktree and captured Release source payloads."),
            new CompilationStageRecord(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Fresh source-bound HWIR matches the selected candidate for the combinational selected-layout predicate."),
            new CompilationStageRecord(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "Attached candidate RTL is a combinational projection; no state, timing, RAM, or store publication is represented."),
            new CompilationStageRecord(CompilationStage.IndependentVerification, CompilationStageStatus.Completed,
                $"Independent {vectorCount}-vector truth-table/Icarus receipt attached. Runtime PTE trace is separately active/Golden evidence. " +
                (storeRuntimeArg is null ? "" : "Active dirty-source software traces for selected-store stale-epoch and provider-policy reject/retry, plus direct Buffered/Paged owner tests, are attached separately; they do not represent RTL execution or prove Golden selected-layout parity.")),
        };
        var request = new StudioCompilerPublicationRequest("hybridcpu-selected-store-revalidation-v1", "HybridCPU selected-store layout predicate (INCOMPLETE — combinational candidate only)", design.CanonicalDigest, design,
            new HwTargetDescription("portable", "generic", "circt-firtool-1.163.0"), stages, Backend: backend, Supplements: extras, SourceDigest: sourceDigest,
            ExpectedManifestSha256: expectedManifestSha256);
        StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, publish);
        string manifest = receipt.StableManifestPath;
        using (JsonDocument m = JsonDocument.Parse(File.ReadAllBytes(manifest)))
        {
            JsonElement root = m.RootElement;
            if (!root.GetProperty("projectId").GetString()!.Contains("selected-store-revalidation", StringComparison.Ordinal)) throw new InvalidDataException("Published Studio project identity did not persist.");
        }
        string sourceMapPath = Path.Combine(receipt.SnapshotDirectory, "source-map.json");
        using (JsonDocument sm = JsonDocument.Parse(File.ReadAllBytes(sourceMapPath)))
        {
            JsonElement mappings = sm.RootElement.GetProperty("mappings");
            bool mappedGuard = mappings.EnumerateArray().Any(x => x.GetProperty("source").GetProperty("symbol").GetString() == "YAKSys_Hybrid_CPU.Processor.CPU_Core.RequireCurrentSelectedStoreLayout" &&
                x.GetProperty("source").GetProperty("relativePath").GetString() == "HybridCPU_ISE/" + memoryRel.Replace('\\', '/'));
            if (!mappedGuard) throw new InvalidDataException("Publisher's source/origin map does not resolve the selected-layout guard to active Memory.cs.");
        }
        Console.WriteLine(JsonSerializer.Serialize(new { status = receipt.Status.ToString(), manifest, receipt.SnapshotDirectory, receipt.SnapshotDigest, receipt.ManifestSha256,
            inventoryDisposition = "incomplete-unqualified", vectorCount, sourceHashes = new { memory = Sha(memory), layout = Sha(layout), retire = Sha(retire) },
            boundary = "CandidateOnly/StructuralOnly; the attached RTL remains a combinational selected-layout predicate with no physical RAM timing. " +
                (storeRuntimeArg is null ? "No store runtime trace is attached." : "Separate active dirty-source software failure/retry and owner traces are attached; they do not represent RTL execution or prove Golden selected-layout parity.") }));
    }

    private static void RequireMember(JsonElement inv, string typeId, string memberId, string file)
    {
        JsonElement type = inv.GetProperty("symbols").EnumerateArray().Single(x => x.GetProperty("symbol").GetString() == typeId);
        JsonElement member = type.GetProperty("members").EnumerateArray().Single(x => x.GetProperty("id").GetString() == memberId);
        if (!member.GetProperty("locations").EnumerateArray().Any(x => Path.GetFullPath(x.GetProperty("file").GetString()!).Equals(file, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Captured inventory member lacks expected active source location: " + memberId);
    }

    private static void ValidateStorePolicyReceipt(byte[] receiptBytes, byte[] checkBytes, byte[] trxBytes,
        byte[] testSourceBytes, byte[] overlayBytes, string modelRepo)
    {
        using JsonDocument receiptDoc = JsonDocument.Parse(receiptBytes);
        using JsonDocument checkDoc = JsonDocument.Parse(checkBytes);
        JsonElement receipt = receiptDoc.RootElement, check = checkDoc.RootElement;
        if (receipt.GetProperty("status").GetString() != "PASS_PROVIDER_REJECTED_STORE_RETRIED" ||
            receipt.GetProperty("modelHead").GetString() != Head ||
            receipt.GetProperty("test").GetProperty("passed").GetInt32() != 1 ||
            receipt.GetProperty("test").GetProperty("failed").GetInt32() != 0 ||
            receipt.GetProperty("test").GetProperty("sourceSha256").GetString() != Sha(testSourceBytes) ||
            receipt.GetProperty("test").GetProperty("overlaySha256").GetString() != Sha(overlayBytes) ||
            receipt.GetProperty("test").GetProperty("trxSha256").GetString() != Sha(trxBytes))
            throw new InvalidDataException("Provider-policy runtime receipt is stale or does not match its bundled source/TRX.");
        if (check.GetProperty("result").GetString() != "PASS" || check.GetProperty("modelHead").GetString() != Head ||
            check.GetProperty("receiptSha256").GetString() != Sha(receiptBytes) ||
            check.GetProperty("sourcePinsMatched").GetInt32() != 11 ||
            !check.GetProperty("testSourceHashMatched").GetBoolean() || !check.GetProperty("overlayHashMatched").GetBoolean())
            throw new InvalidDataException("Independent provider-policy verification receipt is stale or incomplete.");
        ValidateTrx(trxBytes, 1, "RealDecodedStorePolicyRejectionKeepsAttemptIssuedAndRetries");
        ValidateModelSourcePins(receipt.GetProperty("sourcePins"), modelRepo);
    }

    private static void ValidateStaleStoreReceipt(byte[] receiptBytes, byte[] trxBytes, string modelRepo)
    {
        using JsonDocument receiptDoc = JsonDocument.Parse(receiptBytes);
        JsonElement receipt = receiptDoc.RootElement;
        if (receipt.GetProperty("status").GetString() != "PASS_STALE_SELECTED_STORE_REJECTED_AND_RETRIED" ||
            receipt.GetProperty("model").GetProperty("head").GetString() != Head ||
            receipt.GetProperty("model").GetProperty("inputMode").GetString() is not string inputMode ||
            !inputMode.Contains("current dirty", StringComparison.OrdinalIgnoreCase) ||
            receipt.GetProperty("golden").GetProperty("used").GetBoolean() ||
            receipt.GetProperty("result").GetProperty("tests").GetInt32() != 1 ||
            receipt.GetProperty("inputs").GetProperty("additionalExactFileHashes").GetProperty("testResultTrx").GetString() != Sha(trxBytes))
            throw new InvalidDataException("Stale-epoch runtime receipt is stale or outside active dirty source scope.");
        ValidateTrx(trxBytes, 1, "RealDecodedStoreRejectsStaleBackingWithoutPublishingOrTerminalizing");
        ValidateModelSourcePins(receipt.GetProperty("inputs").GetProperty("successfulFixtureSourceInputs"), modelRepo);
    }

    private static void ValidateOwnerReceipt(byte[] receiptBytes, byte[] trxBytes)
    {
        using JsonDocument receiptDoc = JsonDocument.Parse(receiptBytes);
        JsonElement receipt = receiptDoc.RootElement;
        JsonElement oracle = receipt.GetProperty("independentTrxOracle");
        if (receipt.GetProperty("status").GetString() != "ACTIVE_OWNER_REJECTION_AND_SUCCESS_ASSERTIONS_PASSED" ||
            receipt.GetProperty("modelHead").GetString() != Head || oracle.GetProperty("total").GetInt32() != 14 ||
            oracle.GetProperty("passed").GetInt32() != 14 || oracle.GetProperty("failed").GetInt32() != 0 ||
            oracle.GetProperty("bufferedCases").GetInt32() != 6 || oracle.GetProperty("pagedCases").GetInt32() != 8 ||
            receipt.GetProperty("trxSha256").GetString() != Sha(trxBytes))
            throw new InvalidDataException("Buffered/Paged owner receipt is stale or incomplete.");
        ValidateTrx(trxBytes, 14, null);
    }

    private static void ValidateGoldenStoreByteComparison(byte[] comparisonBytes)
    {
        using JsonDocument comparisonDoc = JsonDocument.Parse(comparisonBytes);
        JsonElement comparison = comparisonDoc.RootElement;
        if (comparison.GetProperty("goldenCommit").GetString() != Golden ||
            comparison.GetProperty("goldenTree").GetString() != "243a67c8ef462c1da2d1f06df9bee2c31508cb40")
            throw new InvalidDataException("Pinned-Golden source comparison identifies the wrong commit/tree.");
        JsonElement[] rows = comparison.GetProperty("comparison").EnumerateArray().ToArray();
        if (rows.Length != 5 || rows.Any(row => row.GetProperty("byteEqual").GetBoolean()) ||
            rows.Count(row => !row.GetProperty("goldenPresent").GetBoolean()) != 2)
            throw new InvalidDataException("Pinned-Golden selected-store source comparison no longer matches recorded byte facts.");
    }

    private static void ValidateModelSourcePins(JsonElement pins, string modelRepo)
    {
        foreach (JsonElement pin in pins.EnumerateArray())
        {
            string relative = pin.GetProperty("path").GetString() ?? throw new InvalidDataException("Model source pin has no path.");
            string expected = pin.GetProperty("sha256").GetString() ?? throw new InvalidDataException("Model source pin has no SHA-256.");
            string full = Path.GetFullPath(Path.Combine(modelRepo, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!File.Exists(full) || Sha(File.ReadAllBytes(full)) != expected)
                throw new InvalidDataException("Model source pin no longer matches current bytes: " + relative);
        }
    }

    private static void ValidateTrx(byte[] trxBytes, int expectedTotal, string? requiredTestFragment)
    {
        using var stream = new MemoryStream(trxBytes, writable: false);
        XDocument document = XDocument.Load(stream);
        XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
        XElement counters = document.Descendants(ns + "Counters").Single();
        if ((int?)counters.Attribute("total") != expectedTotal || (int?)counters.Attribute("passed") != expectedTotal ||
            (int?)counters.Attribute("failed") != 0)
            throw new InvalidDataException("Runtime evidence TRX does not contain the expected all-pass result count.");
        XElement[] results = document.Descendants(ns + "UnitTestResult").ToArray();
        if (results.Length != expectedTotal || results.Any(result => (string?)result.Attribute("outcome") != "Passed") ||
            (requiredTestFragment is not null && !results.Any(result => ((string?)result.Attribute("testName"))?.Contains(requiredTestFragment, StringComparison.Ordinal) == true)))
            throw new InvalidDataException("Runtime evidence TRX includes failed or unexpected test rows.");
    }

    private static void ValidateReceiptHashes(JsonElement check, string candidate)
    {
        if (!check.TryGetProperty("artifactHashes", out JsonElement hashes)) return;
        foreach (JsonProperty p in hashes.EnumerateObject())
        {
            string file = Path.Combine(candidate, p.Name);
            if (!File.Exists(file) || Sha(File.ReadAllBytes(file)) != p.Value.GetString()) throw new InvalidDataException("Independent check artifact hash mismatch: " + p.Name);
        }
    }

    private static async Task<string> Run(string exe, string[] argv)
    {
        using var p = new System.Diagnostics.Process { StartInfo = new(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
        foreach (string a in argv) p.StartInfo.ArgumentList.Add(a);
        p.Start(); string stdout = await p.StandardOutput.ReadToEndAsync(), stderr = await p.StandardError.ReadToEndAsync(); await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new InvalidOperationException(exe + " failed: " + stderr); return stdout;
    }
}
