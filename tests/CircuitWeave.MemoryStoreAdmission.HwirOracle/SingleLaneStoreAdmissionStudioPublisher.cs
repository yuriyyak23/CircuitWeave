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

internal static class SingleLaneStoreAdmissionStudioPublisher
{
    private const string InventorySnapshot = "c8e37675176a9556e3d5888546ec6344da93c374c757b30f8122efa8b313a176";
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static async Task PublishAsync(string sourceRootArg, string candidateRootArg, string publicationRootArg)
    {
        string producerRoot = Path.GetFullPath(Environment.CurrentDirectory);
        string artifactsRoot = Path.Combine(producerRoot, "artifacts", "processor-20261114");
        string sourceRoot = Path.GetFullPath(sourceRootArg);
        string candidateRoot = Path.GetFullPath(candidateRootArg);
        string publicationRoot = Path.GetFullPath(publicationRootArg);
        if (!candidateRoot.StartsWith(artifactsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(candidateRoot) ||
            !publicationRoot.StartsWith(artifactsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(publicationRoot) || File.Exists(publicationRoot))
            throw new InvalidDataException("Candidate must exist and publication path must be new under Producer artifacts.");

        string sourcePath = Path.Combine(sourceRoot, "CloseToHSL", "Memory", "Timing", "MemoryCycleController.cs");
        byte[] source = File.ReadAllBytes(sourcePath);
        var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
        HwValidatedDesign design = BridgeHwirSingleLaneStoreAdmission.Compile(source, toolchain);
        byte[] hwir = File.ReadAllBytes(Path.Combine(candidateRoot, "single-lane-store-admission.hwir.json"));
        if (!new CanonicalHwirSerializer().Serialize(design).AsSpan().SequenceEqual(hwir))
            throw new InvalidDataException("Candidate HWIR differs from fresh source-bound Bridge output.");
        byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>())).Text);
        if (!mlir.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(candidateRoot, "single-lane-store-admission.mlir"))))
            throw new InvalidDataException("Candidate MLIR differs from fresh Bridge lowering.");

        string fullInventoryRoot = Path.Combine(artifactsRoot, "packet-owner-partial-grant-studio-v7", "snapshots", InventorySnapshot);
        byte[] inventory = File.ReadAllBytes(Path.Combine(fullInventoryRoot, "source-inventory.json"));
        byte[] capturedSources = File.ReadAllBytes(Path.Combine(fullInventoryRoot, "captured-sources.json"));
        using (JsonDocument inventoryDoc = JsonDocument.Parse(inventory))
        using (JsonDocument captureDoc = JsonDocument.Parse(capturedSources))
        {
            JsonElement inv = inventoryDoc.RootElement;
            if (inv.GetProperty("disposition").GetString() != "incomplete-unqualified")
                throw new InvalidDataException("Source inventory qualification changed; publication claims need review.");
            JsonElement capturedFile = inv.GetProperty("capturedSourceFiles").EnumerateArray().Single(file =>
                string.Equals(Path.GetFullPath(file.GetProperty("path").GetString()!), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase));
            if (capturedFile.GetProperty("sha256").GetString() != Sha(source))
                throw new InvalidDataException("Release inventory captured source bytes are stale.");
            JsonElement captureFile = captureDoc.RootElement.GetProperty("files").EnumerateArray().Single(file =>
                string.Equals(Path.GetFullPath(file.GetProperty("path").GetString()!), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase));
            if (Sha(Convert.FromBase64String(captureFile.GetProperty("bytes").GetString()!)) != Sha(source))
                throw new InvalidDataException("Captured source payload is not the active source file.");
            JsonElement symbol = inv.GetProperty("symbols").EnumerateArray().Single(item =>
                item.GetProperty("symbol").GetString() == "global::HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController");
            const string memberId = "M:HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController.TryAcceptScalarStore(HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController.ScalarStoreRequestClass,System.UInt64,System.UInt64,System.Int32,System.ReadOnlySpan{System.Byte},YAKSys_Hybrid_CPU.Core.Memory.CpuPhysicalRangeLayout)";
            JsonElement member = symbol.GetProperty("members").EnumerateArray().Single(item => item.GetProperty("id").GetString() == memberId);
            _ = member.GetProperty("locations").EnumerateArray().Single();
        }

        byte[] check = File.ReadAllBytes(Path.Combine(candidateRoot, "independent-check-v2.json"));
        using (JsonDocument checkDoc = JsonDocument.Parse(check))
            if (checkDoc.RootElement.GetProperty("status").GetString() != "PASS_SOURCE_BOUND_HWIR_RTL_AND_ACTIVE_GOLDEN_ADMISSION_TRACE" ||
                checkDoc.RootElement.GetProperty("capturedSourceSha256").GetString() != Sha(source))
                throw new InvalidDataException("Independent check does not bind current source bytes.");
        byte[] runtime = File.ReadAllBytes(Path.Combine(artifactsRoot, "memory-controller-active-golden-v5", "comparison.json"));
        using (JsonDocument runtimeDoc = JsonDocument.Parse(runtime))
            if (runtimeDoc.RootElement.GetProperty("goldenCommit").GetString() != "6946ccab9d888f7dae0a4d8e18480f436138acd9" ||
                !runtimeDoc.RootElement.GetProperty("storeAdmission").GetProperty("tracesEqual").GetBoolean())
                throw new InvalidDataException("Active/Golden store admission runtime trace is not matched.");

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["candidate-provenance.json"] = File.ReadAllBytes(Path.Combine(candidateRoot, "candidate-provenance.json")),
            ["independent-check.json"] = check,
            ["memory-controller-active-golden-runtime.json"] = runtime,
            ["single-lane-store-admission.tb.sv"] = File.ReadAllBytes(Path.Combine(candidateRoot, "single-lane-store-admission.tb.sv")),
            ["single-lane-store-admission.vectors.json"] = File.ReadAllBytes(Path.Combine(candidateRoot, "single-lane-store-admission.vectors.json")),
            ["simulation.log"] = File.ReadAllBytes(Path.Combine(candidateRoot, "simulation.log")),
            ["source-MemoryCycleController.cs"] = source,
            ["toolchain.json"] = File.ReadAllBytes(Path.Combine(candidateRoot, "toolchain.json")),
        };
        byte[] rtl = File.ReadAllBytes(Path.Combine(candidateRoot, "single-lane-store-admission.sv"));
        byte[] hwirArtifact = hwir;
        byte[] mlirArtifact = mlir;
        var supplements = files.Select(pair => new StudioSupplementArtifact(
            pair.Key == "source-MemoryCycleController.cs" ? "processor-active-source" :
            pair.Key == "independent-check.json" ? "store-admission-independent-check" :
            pair.Key == "memory-controller-active-golden-runtime.json" ? "active-golden-runtime" :
            pair.Key == "simulation.log" ? "store-admission-simulation-log" :
            pair.Key == "single-lane-store-admission.tb.sv" ? "store-admission-testbench" :
            pair.Key == "single-lane-store-admission.vectors.json" ? "store-admission-vectors" :
            pair.Key == "toolchain.json" ? "store-admission-toolchain" : "store-admission-provenance",
            StudioArtifactKind.CandidateRunProvenance,
            pair.Key, pair.Value, Sha(pair.Value))).ToList();
        supplements.Add(new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)));
        supplements.Add(new StudioSupplementArtifact("processor-captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedSources, Sha(capturedSources)));
        var backend = new HardwareBackendResult(true,
            [new RtlSourceFile("single-lane-store-admission.sv", Encoding.ASCII.GetString(rtl), Sha(rtl))],
            Array.Empty<HwDiagnostic>(), Sha(mlirArtifact));
        var stages = new[]
        {
            new CompilationStageRecord(CompilationStage.SymbolResolution, CompilationStageStatus.Completed,
                "TryAcceptScalarStore was Roslyn parsed from source bytes pinned to the active model SHA."),
            new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.Completed,
                "The exact active method is in the captured Release inventory; the broader inventory remains incomplete-unqualified."),
            new CompilationStageRecord(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed,
                "Fail-closed validation passed for the combinational status projection."),
            new CompilationStageRecord(CompilationStage.RtlEmission, CompilationStageStatus.Completed,
                "CIRCT firtool-1.163.0 RTL is attached with its source-bound HWIR/MLIR and simulation artifacts."),
            new CompilationStageRecord(CompilationStage.IndependentVerification, CompilationStageStatus.Completed,
                "Independent truth-table checker and matched active/pinned-Golden runtime admission traces are attached; no RAM/write effect proof."),
        };
        Directory.CreateDirectory(publicationRoot);
        var request = new StudioCompilerPublicationRequest(
            "hybridcpu-single-lane-scalar-store-admission-v1",
            "HybridCPU single-lane scalar-store admission (INCOMPLETE — admission only)",
            design.CanonicalDigest, design,
            new HwTargetDescription("portable", "generic", "circt-firtool-1.163.0"), stages,
            Backend: backend, Supplements: supplements, SourceDigest: Sha(source));
        StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, publicationRoot);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = receipt.Status.ToString(), manifest = receipt.StableManifestPath,
            snapshotDirectory = receipt.SnapshotDirectory, receipt.SnapshotDigest, receipt.ManifestSha256,
            inventoryDisposition = "incomplete-unqualified", sourceMember = "TryAcceptScalarStore",
            hardwareBoundary = "combinational admission status only; no store effect or RAM timing"
        }));
    }
}
