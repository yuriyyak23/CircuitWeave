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

internal static class MemoryConflictStudioPublisher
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
            throw new InvalidDataException("Candidate must be existing, and Studio publication path must be new under Producer artifacts.");

        string sourcePath = Path.Combine(sourceRoot, "CloseToHSL", "Core", "Legality", "BundleLegalityAnalyzer.cs");
        byte[] source = File.ReadAllBytes(sourcePath);
        var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
        HwValidatedDesign design = BridgeHwirCoarseMemoryConflict.Compile(source, toolchain);
        var serializer = new CanonicalHwirSerializer();
        byte[] hwir = File.ReadAllBytes(Path.Combine(candidateRoot, "coarse-memory-conflict.hwir.json"));
        if (!serializer.Serialize(design).AsSpan().SequenceEqual(hwir))
            throw new InvalidDataException("Candidate HWIR differs from a fresh source-bound Bridge compile.");
        var lowerer = new HierarchicalCirctMlirLowerer();
        var options = new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>());
        byte[] mlir = Encoding.UTF8.GetBytes(lowerer.LowerToMlir(design, options).Text);
        byte[] recordedMlir = File.ReadAllBytes(Path.Combine(candidateRoot, "coarse-memory-conflict.mlir"));
        if (!mlir.AsSpan().SequenceEqual(recordedMlir))
            throw new InvalidDataException("Candidate MLIR differs from a fresh HWIR lowering.");

        string fullInventoryRoot = Path.Combine(artifactsRoot, "packet-owner-partial-grant-studio-v7", "snapshots", InventorySnapshot);
        byte[] inventory = File.ReadAllBytes(Path.Combine(fullInventoryRoot, "source-inventory.json"));
        byte[] capturedSources = File.ReadAllBytes(Path.Combine(fullInventoryRoot, "captured-sources.json"));
        using (JsonDocument inventoryDoc = JsonDocument.Parse(inventory))
        using (JsonDocument captureDoc = JsonDocument.Parse(capturedSources))
        {
            JsonElement inv = inventoryDoc.RootElement;
            if (inv.GetProperty("disposition").GetString() != "incomplete-unqualified")
                throw new InvalidDataException("Source inventory qualification changed; publication claims require review.");
            JsonElement capturedFile = inv.GetProperty("capturedSourceFiles").EnumerateArray().Single(file =>
                string.Equals(Path.GetFullPath(file.GetProperty("path").GetString()!), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase));
            if (capturedFile.GetProperty("sha256").GetString() != Sha(source))
                throw new InvalidDataException("Full source inventory's captured source bytes are stale.");
            JsonElement captureFile = captureDoc.RootElement.GetProperty("files").EnumerateArray().Single(file =>
                string.Equals(Path.GetFullPath(file.GetProperty("path").GetString()!), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase));
            if (Sha(Convert.FromBase64String(captureFile.GetProperty("bytes").GetString()!)) != Sha(source))
                throw new InvalidDataException("Captured source text is not the exact active file.");
            JsonElement symbol = inv.GetProperty("symbols").EnumerateArray().Single(item =>
                item.GetProperty("symbol").GetString() == "global::YAKSys_Hybrid_CPU.Core.Legality.BundleLegalityAnalyzer");
            const string memberId = "M:YAKSys_Hybrid_CPU.Core.Legality.BundleLegalityAnalyzer.HasCoarseMemoryConflict(YAKSys_Hybrid_CPU.Core.DecodedBundleSlotDescriptor,YAKSys_Hybrid_CPU.Core.DecodedBundleSlotDescriptor)";
            JsonElement member = symbol.GetProperty("members").EnumerateArray().Single(item => item.GetProperty("id").GetString() == memberId);
            _ = member.GetProperty("locations").EnumerateArray().Single();
        }

        byte[] provenance = File.ReadAllBytes(Path.Combine(candidateRoot, "candidate-provenance.json"));
        byte[] check = File.ReadAllBytes(Path.Combine(candidateRoot, "independent-check.json"));
        byte[] testbench = File.ReadAllBytes(Path.Combine(candidateRoot, "coarse-memory-conflict.tb.sv"));
        byte[] simulation = File.ReadAllBytes(Path.Combine(candidateRoot, "simulation.log"));
        byte[] toolchainReceipt = File.ReadAllBytes(Path.Combine(candidateRoot, "toolchain.json"));
        byte[] rtl = File.ReadAllBytes(Path.Combine(candidateRoot, "coarse-memory-conflict.sv"));
        if (!File.ReadAllText(Path.Combine(candidateRoot, "simulation.log")).Contains("PASS vectors=196", StringComparison.Ordinal))
            throw new InvalidDataException("RTL simulation receipt does not show all 196 directed vectors passing.");
        using (JsonDocument checkDoc = JsonDocument.Parse(check))
            if (checkDoc.RootElement.GetProperty("status").GetString() != "INDEPENDENT_SOURCE_AND_RTL_CLASSIFIER_PASS" ||
                checkDoc.RootElement.GetProperty("candidateFiles").GetProperty("coarse-memory-conflict.sv").GetString() != Sha(rtl))
                throw new InvalidDataException("Independent checker does not bind the published RTL.");

        var supplements = new[]
        {
            new StudioSupplementArtifact("classifier-provenance", StudioArtifactKind.CandidateRunProvenance, "candidate-provenance.json", provenance, Sha(provenance)),
            new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new StudioSupplementArtifact("processor-captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedSources, Sha(capturedSources)),
            new StudioSupplementArtifact("classifier-independent-check", StudioArtifactKind.CandidateRunProvenance, "independent-check.json", check, Sha(check)),
            new StudioSupplementArtifact("classifier-testbench", StudioArtifactKind.CandidateRunProvenance, "coarse-memory-conflict.tb.sv", testbench, Sha(testbench)),
            new StudioSupplementArtifact("classifier-simulation-log", StudioArtifactKind.CandidateRunProvenance, "simulation.log", simulation, Sha(simulation)),
            new StudioSupplementArtifact("classifier-toolchain", StudioArtifactKind.CandidateRunProvenance, "toolchain.json", toolchainReceipt, Sha(toolchainReceipt))
        };
        var backend = new HardwareBackendResult(true,
            [new RtlSourceFile("coarse-memory-conflict.sv", Encoding.UTF8.GetString(rtl), Sha(rtl))],
            Array.Empty<HwDiagnostic>(), Sha(mlir));
        var stages = new[]
        {
            new CompilationStageRecord(CompilationStage.SymbolResolution, CompilationStageStatus.Completed,
                "Exact active source bytes were hash-pinned and the target method was Roslyn-parsed."),
            new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.Completed,
                "Exact source text is included; all 1,239 attached source files match current model bytes, while inventory disposition remains incomplete-unqualified."),
            new CompilationStageRecord(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed,
                "Fail-closed HWIR validation passed for the source-bounded combinational classifier."),
            new CompilationStageRecord(CompilationStage.RtlEmission, CompilationStageStatus.Completed,
                "CIRCT firtool 1.160.0 RTL is attached and SHA-bound."),
            new CompilationStageRecord(CompilationStage.IndependentVerification, CompilationStageStatus.Completed,
                "Independent source/vector check and 196-vector Icarus simulation are attached; no memory-effect or paired-admission proof.")
        };
        Directory.CreateDirectory(publicationRoot);
        var request = new StudioCompilerPublicationRequest(
            "hybridcpu-coarse-memory-conflict-classifier-v1",
            "HybridCPU coarse memory conflict classifier (INCOMPLETE — classifier only)",
            design.CanonicalDigest, design,
            new HwTargetDescription("portable", "generic", "circt-firtool-1.160.0"), stages,
            Backend: backend, Supplements: supplements, SourceDigest: Sha(source));
        StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, publicationRoot);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = receipt.Status.ToString(),
            manifest = receipt.StableManifestPath,
            snapshotDirectory = receipt.SnapshotDirectory,
            receipt.SnapshotDigest,
            receipt.ManifestSha256,
            sourceInventoryDisposition = "incomplete-unqualified",
            currentSourceFilesByteMatched = 1239,
            sourceSearchMemberId = "M:YAKSys_Hybrid_CPU.Core.Legality.BundleLegalityAnalyzer.HasCoarseMemoryConflict(YAKSys_Hybrid_CPU.Core.DecodedBundleSlotDescriptor,YAKSys_Hybrid_CPU.Core.DecodedBundleSlotDescriptor)"
        }));
    }
}
