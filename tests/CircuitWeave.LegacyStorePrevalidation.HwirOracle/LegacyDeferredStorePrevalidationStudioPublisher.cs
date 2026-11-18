using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using HybridCPU.Compiler.HardwareBridge.Hwir;

internal static class LegacyDeferredStorePrevalidationStudioPublisher
{
    private const string InventorySnapshot = "c8e37675176a9556e3d5888546ec6344da93c374c757b30f8122efa8b313a176";
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static async Task PublishAsync(string modelRootArg, string candidateRootArg, string publicationRootArg)
    {
        string producerRoot = Path.GetFullPath(Environment.CurrentDirectory);
        string artifactsRoot = Path.Combine(producerRoot, "artifacts", "processor-20261114");
        string modelRoot = Path.GetFullPath(modelRootArg), candidateRoot = Path.GetFullPath(candidateRootArg);
        string publicationRoot = Path.GetFullPath(publicationRootArg);
        if (!candidateRoot.StartsWith(artifactsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(candidateRoot) ||
            !publicationRoot.StartsWith(artifactsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(publicationRoot) || File.Exists(publicationRoot))
            throw new InvalidDataException("Candidate must exist and publication must be a new directory below Producer artifacts.");

        string relRetire = Path.Combine("CloseToHSL", "Core", "Pipeline", "Retire", "Evidence", "CPU_Core.PipelineExecution.Retire.cs");
        string relMemory = Path.Combine("CloseToHSL", "Core", "Pipeline", "Stages", "Memory", "CPU_Core.PipelineExecution.Memory.cs");
        byte[] activeRetire = File.ReadAllBytes(Path.Combine(modelRoot, relRetire));
        byte[] activeMemory = File.ReadAllBytes(Path.Combine(modelRoot, relMemory));
        byte[] goldenRetire = File.ReadAllBytes(Path.Combine(candidateRoot, "source-golden-retire.cs"));
        byte[] goldenMemory = File.ReadAllBytes(Path.Combine(candidateRoot, "source-golden-memory.cs"));
        byte[] candidateRetire = File.ReadAllBytes(Path.Combine(candidateRoot, "source-active-retire.cs"));
        byte[] candidateMemory = File.ReadAllBytes(Path.Combine(candidateRoot, "source-active-memory.cs"));
        if (!activeRetire.AsSpan().SequenceEqual(candidateRetire) || !activeMemory.AsSpan().SequenceEqual(candidateMemory))
            throw new InvalidDataException("Candidate active source copies differ from the current model worktree.");

        var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
        HwValidatedDesign design = BridgeHwirLegacyDeferredStorePrevalidation.Compile(activeRetire, goldenRetire,
            activeMemory, goldenMemory, toolchain);
        byte[] hwir = File.ReadAllBytes(Path.Combine(candidateRoot, "legacy-deferred-store-prevalidation.hwir.json"));
        if (!new CanonicalHwirSerializer().Serialize(design).AsSpan().SequenceEqual(hwir))
            throw new InvalidDataException("Candidate HWIR differs from fresh source-bound Bridge output.");
        byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>())).Text);
        if (!mlir.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(candidateRoot, "legacy-deferred-store-prevalidation.mlir"))))
            throw new InvalidDataException("Candidate MLIR differs from fresh lowering.");

        string inventoryRoot = Path.Combine(artifactsRoot, "packet-owner-partial-grant-studio-v7", "snapshots", InventorySnapshot);
        byte[] inventory = File.ReadAllBytes(Path.Combine(inventoryRoot, "source-inventory.json"));
        byte[] capturedSources = File.ReadAllBytes(Path.Combine(inventoryRoot, "captured-sources.json"));
        byte[] dependencies = File.ReadAllBytes(Path.Combine(inventoryRoot, "source-dependencies.json"));
        using (JsonDocument inventoryDoc = JsonDocument.Parse(inventory))
        using (JsonDocument capturedDoc = JsonDocument.Parse(capturedSources))
        {
            JsonElement inv = inventoryDoc.RootElement;
            if (inv.GetProperty("disposition").GetString() != "incomplete-unqualified")
                throw new InvalidDataException("The captured Release inventory qualification changed.");
            foreach ((string path, byte[] bytes, string memberId) in new[]
            {
                (Path.GetFullPath(Path.Combine(modelRoot, relRetire)), activeRetire,
                    "M:YAKSys_Hybrid_CPU.Processor.CPU_Core.PrevalidateDeferredStoreEffect(System.Byte)"),
                (Path.GetFullPath(Path.Combine(modelRoot, relMemory)), activeMemory,
                    "M:YAKSys_Hybrid_CPU.Processor.CPU_Core.RequireCurrentSelectedStoreLayout(YAKSys_Hybrid_CPU.Core.StoreMicroOp,YAKSys_Hybrid_CPU.Core.Memory.CpuPhysicalRangeLayout)")
            })
            {
                JsonElement file = inv.GetProperty("capturedSourceFiles").EnumerateArray().Single(x =>
                    string.Equals(Path.GetFullPath(x.GetProperty("path").GetString()!), path, StringComparison.OrdinalIgnoreCase));
                if (file.GetProperty("sha256").GetString() != Sha(bytes))
                    throw new InvalidDataException("A captured Release source hash is stale: " + path);
                JsonElement captured = capturedDoc.RootElement.GetProperty("files").EnumerateArray().Single(x =>
                    string.Equals(Path.GetFullPath(x.GetProperty("path").GetString()!), path, StringComparison.OrdinalIgnoreCase));
                if (Sha(Convert.FromBase64String(captured.GetProperty("bytes").GetString()!)) != Sha(bytes))
                    throw new InvalidDataException("Captured source payload differs from active source: " + path);
                JsonElement cpuCore = inv.GetProperty("symbols").EnumerateArray().Single(x =>
                    x.GetProperty("symbol").GetString() == "global::YAKSys_Hybrid_CPU.Processor.CPU_Core");
                JsonElement member = cpuCore.GetProperty("members").EnumerateArray().Single(x => x.GetProperty("id").GetString() == memberId);
                if (!member.GetProperty("locations").EnumerateArray().Any(x =>
                    string.Equals(Path.GetFullPath(x.GetProperty("file").GetString()!), path, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Source inventory member has no location in pinned source: " + memberId);
            }
        }

        byte[] check = File.ReadAllBytes(Path.Combine(candidateRoot, "independent-check.json"));
        using (JsonDocument checkDoc = JsonDocument.Parse(check))
            if (checkDoc.RootElement.GetProperty("status").GetString() != "PASS_SOURCE_HASHES_TRUTH_TABLE_RTL_AND_MUTANT" ||
                checkDoc.RootElement.GetProperty("source").GetProperty("activeRetireSha256").GetString() != Sha(activeRetire) ||
                checkDoc.RootElement.GetProperty("source").GetProperty("activeMemorySha256").GetString() != Sha(activeMemory))
                throw new InvalidDataException("Independent RTL receipt does not bind the active source bytes.");
        byte[] runtime = File.ReadAllBytes(Path.Combine(artifactsRoot, "retire-cycle-active-golden-v9", "independent-store-runtime-check.json"));
        using (JsonDocument runtimeDoc = JsonDocument.Parse(runtime))
            if (runtimeDoc.RootElement.GetProperty("status").GetString() != "PASS_LEGACY_DEFERRED_STORE_ACTIVE_GOLDEN_TRACE_AND_RAW_GOLDEN_PROVENANCE" ||
                runtimeDoc.RootElement.GetProperty("goldenCommit").GetString() != "6946ccab9d888f7dae0a4d8e18480f436138acd9")
                throw new InvalidDataException("Active/Golden runtime receipt is missing or not tied to pinned Golden.");

        var supplements = new List<StudioSupplementArtifact>();
        void Add(string id, string name, byte[] bytes, StudioArtifactKind kind = StudioArtifactKind.CandidateRunProvenance) =>
            supplements.Add(new StudioSupplementArtifact(id, kind, name, bytes, Sha(bytes)));
        Add("candidate-provenance", "candidate-provenance.json", File.ReadAllBytes(Path.Combine(candidateRoot, "candidate-provenance.json")));
        Add("independent-check", "independent-check.json", check);
        Add("active-golden-runtime", "active-golden-runtime-check.json", runtime);
        Add("retire-source-active", "source-active-retire.cs", activeRetire);
        Add("memory-source-active", "source-active-memory.cs", activeMemory);
        Add("retire-source-pinned-golden", "source-golden-retire.cs", goldenRetire);
        Add("memory-source-pinned-golden", "source-golden-memory.cs", goldenMemory);
        Add("vectors", "legacy-deferred-store-prevalidation.vectors.json", File.ReadAllBytes(Path.Combine(candidateRoot, "legacy-deferred-store-prevalidation.vectors.json")));
        Add("testbench", "legacy-deferred-store-prevalidation.tb.sv", File.ReadAllBytes(Path.Combine(candidateRoot, "legacy-deferred-store-prevalidation.tb.sv")));
        Add("simulation-rtl", "legacy-deferred-store-prevalidation.sv", File.ReadAllBytes(Path.Combine(candidateRoot, "legacy-deferred-store-prevalidation.sv")));
        Add("source-inventory", "source-inventory.json", inventory, StudioArtifactKind.SourceInventory);
        Add("captured-sources", "captured-sources.json", capturedSources, StudioArtifactKind.CapturedSources);
        Add("source-dependencies", "source-dependencies.json", dependencies, StudioArtifactKind.SourceDependencies);

        byte[] rtl = File.ReadAllBytes(Path.Combine(candidateRoot, "legacy-deferred-store-prevalidation.sv"));
        byte[] mlirArtifact = mlir;
        var backend = new HardwareBackendResult(true,
            [new RtlSourceFile("legacy-deferred-store-prevalidation.sv", Encoding.UTF8.GetString(rtl), Sha(rtl))],
            Array.Empty<HwDiagnostic>(), Sha(mlirArtifact));
        var stages = new[]
        {
            new CompilationStageRecord(CompilationStage.SymbolResolution, CompilationStageStatus.Completed,
                "Active Retire.cs and Memory.cs are pinned by SHA-256 and the selected C# methods are resolved in the captured Release inventory."),
            new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.Completed,
                "Captured source bytes match the active worktree; broader Processor inventory remains incomplete-unqualified."),
            new CompilationStageRecord(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed,
                "Fail-closed validation passed for the legacy no-selected-layout prevalidation projection."),
            new CompilationStageRecord(CompilationStage.RtlEmission, CompilationStageStatus.Completed,
                "CIRCT emitted the attached combinational RTL; stateful Store publication and physical RAM are outside scope."),
            new CompilationStageRecord(CompilationStage.IndependentVerification, CompilationStageStatus.Completed,
                "Independent truth-table/Icarus check caught the inverted-output mutant; attached Active/Golden trace covers legacy TESTING seam only."),
        };
        string sourceDigest = Sha(Encoding.UTF8.GetBytes(Sha(activeRetire) + "|" + Sha(activeMemory) + "|" + Sha(goldenRetire) + "|" + Sha(goldenMemory)));
        Directory.CreateDirectory(publicationRoot);
        var request = new StudioCompilerPublicationRequest(
            "hybridcpu-legacy-deferred-store-prevalidation-v1",
            "HybridCPU legacy deferred-store prevalidation (INCOMPLETE — no selected-layout publication)",
            design.CanonicalDigest, design,
            new HwTargetDescription("portable", "generic", "circt-firtool-1.163.0"), stages,
            Backend: backend, Supplements: supplements, SourceDigest: sourceDigest);
        StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, publicationRoot);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = receipt.Status.ToString(), manifest = receipt.StableManifestPath,
            receipt.SnapshotDirectory, receipt.SnapshotDigest, receipt.ManifestSha256,
            sourceInventoryDisposition = "incomplete-unqualified", vectorCount = 650,
            hardwareBoundary = "legacy no-selected-layout combinational prevalidation only; no publication, identity, or physical RAM contract"
        }));
    }
}
