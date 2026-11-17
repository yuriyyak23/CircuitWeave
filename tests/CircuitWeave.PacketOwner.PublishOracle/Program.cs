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

static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static byte[] Read(string path, int maxBytes = 64 * 1024 * 1024)
{
    var info = new FileInfo(path);
    if (!info.Exists || info.Length is < 1 || info.Length > maxBytes || (info.Attributes & FileAttributes.ReparsePoint) != 0)
        throw new InvalidDataException("Missing, oversized, or linked input: " + path);
    return File.ReadAllBytes(path);
}

if (args.Length is < 6 or > 7 || args.Any(path => !Path.IsPathFullyQualified(path)))
    throw new ArgumentException("Expected absolute source root, candidate dir, inventory, captured-sources, dependencies, publication dir, and optional singleton Store independent receipt.");
string sourceRoot = Path.GetFullPath(args[0]);
string candidateRoot = Path.GetFullPath(args[1]);
string publicationRoot = Path.GetFullPath(args[5]);
if (!Directory.Exists(candidateRoot) || !Directory.Exists(publicationRoot))
    throw new DirectoryNotFoundException("Candidate and publication directories must already exist.");

byte[] caller = Read(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "CPU_Core.PacketOwnerIssue.cs"));
byte[] scheduler = Read(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "Admission", "MicroOpScheduler.PacketOwner.cs"));
byte[] inventory = Read(args[2]);
byte[] captured = Read(args[3]);
byte[] dependencies = Read(args[4]);
byte[] hwirBytes = Read(Path.Combine(candidateRoot, "packet-owner-partial-grant.hwir.json"));
byte[] mlirBytes = Read(Path.Combine(candidateRoot, "packet-owner-partial-grant.mlir"));
byte[] rtlBytes = Read(Path.Combine(candidateRoot, "packet-owner-partial-grant.sv"));
byte[] provenanceBytes = Read(Path.Combine(candidateRoot, "candidate-provenance.json"));
byte[] independentBytes = Read(Path.Combine(candidateRoot, "independent-check.json"));
byte[] testbenchBytes = Read(Path.Combine(candidateRoot, "tb.sv"));
byte[] simulationBytes = Read(Path.Combine(candidateRoot, "iverilog-exhaustive.log"));
byte[]? storeIndependentBytes = args.Length == 7 ? Read(args[6]) : null;

const string modelHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign design = BridgeHwirPacketOwnerPartialGrant.Compile(caller, scheduler, toolchain);
if (!new CanonicalHwirSerializer().Serialize(design).AsSpan().SequenceEqual(hwirBytes))
    throw new InvalidDataException("Published HWIR bytes differ from a fresh bridge compile.");
var lowerer = new HierarchicalCirctMlirLowerer();
var options = new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>());
byte[] regeneratedMlir = Encoding.UTF8.GetBytes(lowerer.LowerToMlir(design, options).Text);
if (!regeneratedMlir.AsSpan().SequenceEqual(mlirBytes))
    throw new InvalidDataException("Published MLIR differs from a fresh lowerer result.");

using (JsonDocument provenance = JsonDocument.Parse(provenanceBytes))
{
    JsonElement root = provenance.RootElement;
    if (root.GetProperty("modelHead").GetString() != modelHead ||
        root.GetProperty("sourceHashes").GetProperty("caller").GetString() != Hash(caller) ||
        root.GetProperty("sourceHashes").GetProperty("scheduler").GetString() != Hash(scheduler))
        throw new InvalidDataException("Candidate provenance does not bind the current source inputs.");
}
string? independentCheckStatus;
using (JsonDocument check = JsonDocument.Parse(independentBytes))
{
    JsonElement root = check.RootElement;
    independentCheckStatus = root.GetProperty("status").GetString();
    if (independentCheckStatus is not ("INDEPENDENT_COMBINATIONAL_CHECK_PASS" or "INDEPENDENT_SOURCE_TO_HWIRE_TRACE_PASS") ||
        root.GetProperty("artifacts").GetProperty("packet-owner-partial-grant.hwir.json").GetString() != Hash(hwirBytes) ||
        root.GetProperty("artifacts").GetProperty("packet-owner-partial-grant.mlir").GetString() != Hash(mlirBytes) ||
        root.GetProperty("artifacts").GetProperty("packet-owner-partial-grant.sv").GetString() != Hash(rtlBytes))
        throw new InvalidDataException("Independent check receipt does not bind this HWIR/MLIR/RTL set.");
}
using (JsonDocument inventoryDoc = JsonDocument.Parse(inventory))
{
    JsonElement files = inventoryDoc.RootElement.GetProperty("capturedSourceFiles");
    foreach ((string suffix, string expected) in new[]
    {
        ("CPU_Core.PacketOwnerIssue.cs", Hash(caller)),
        ("MicroOpScheduler.PacketOwner.cs", Hash(scheduler))
    })
    {
        if (!files.EnumerateArray().Any(file =>
            file.GetProperty("path").GetString()!.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
            file.GetProperty("sha256").GetString() == expected))
            throw new InvalidDataException("Release source inventory does not capture the pinned source bytes: " + suffix);
    }
}
var supplements = new List<StudioSupplementArtifact>
{
    new("packet-owner-provenance", StudioArtifactKind.CandidateRunProvenance, "candidate-provenance.json", provenanceBytes, Hash(provenanceBytes)),
    new("packet-owner-mlir", StudioArtifactKind.Mlir, "packet-owner-partial-grant.mlir", mlirBytes, Hash(mlirBytes)),
    new("packet-owner-independent-check", StudioArtifactKind.CandidateRunProvenance, "independent-check.json", independentBytes, Hash(independentBytes)),
    new("packet-owner-testbench", StudioArtifactKind.CandidateRunProvenance, "tb.sv", testbenchBytes, Hash(testbenchBytes)),
    new("packet-owner-simulation-log", StudioArtifactKind.CandidateRunProvenance, "iverilog-exhaustive.log", simulationBytes, Hash(simulationBytes)),
    new("processor-source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Hash(inventory)),
    new("processor-captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", captured, Hash(captured)),
    new("processor-source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Hash(dependencies))
};
if (storeIndependentBytes is not null)
{
    using JsonDocument storeCheck = JsonDocument.Parse(storeIndependentBytes);
    JsonElement storeRoot = storeCheck.RootElement;
    if (storeRoot.GetProperty("schema").GetString() != "circuitweave.packet-owner-store-independent-check/v1" ||
        storeRoot.GetProperty("status").GetString() != "INDEPENDENT_ACTIVE_MODEL_SINGLETON_STORE_RECEIPT_PASS" ||
        storeRoot.GetProperty("activeSourceHashes").GetProperty("CPU_Core.PacketOwnerIssue.cs").GetString() != Hash(caller) ||
        storeRoot.GetProperty("activeSourceHashes").GetProperty("MicroOpScheduler.PacketOwner.cs").GetString() != Hash(scheduler))
        throw new InvalidDataException("Optional Store runtime receipt does not bind the active packet-owner source inputs.");
    supplements.Add(new("packet-owner-singleton-store-runtime", StudioArtifactKind.CandidateRunProvenance,
        "packet-owner-store-independent-check.json", storeIndependentBytes, Hash(storeIndependentBytes)));
}
var stages = new[]
{
    new CompilationStageRecord(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Active caller and scheduler inputs are SHA-pinned and parsed by Roslyn."),
    new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.Completed, "Dirty input files are content-addressed captures; no repository commit is claimed for them."),
    new CompilationStageRecord(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Fail-closed HWIR validation passed for the bounded combinational projection."),
    new CompilationStageRecord(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT firtool 1.163.0 emitted the included SystemVerilog."),
    new CompilationStageRecord(CompilationStage.IndependentVerification, CompilationStageStatus.Completed,
        independentCheckStatus == "INDEPENDENT_SOURCE_TO_HWIRE_TRACE_PASS"
            ? storeIndependentBytes is not null
                ? "Exhaustive combinational Icarus comparison and ALU-only source-local vectors were replayed against emitted RTL; a separate canonical singleton Store software-cycle receipt is attached. No Store RTL or physical cycle proof."
                : "Exhaustive combinational Icarus comparison and ALU-only source-local runtime vectors were replayed against emitted RTL; no cycle proof."
            : "Exhaustive combinational Icarus comparison and ALU-only runtime mask cross-check passed; no cycle proof.")
};
var backend = new HardwareBackendResult(true,
    new[] { new RtlSourceFile("packet-owner-partial-grant.sv", Encoding.UTF8.GetString(rtlBytes), Hash(rtlBytes)) },
    Array.Empty<HwDiagnostic>(), Hash(mlirBytes));
string sourceDigest = Hash(SHA256.HashData(caller.Concat(scheduler).ToArray()));
var request = new StudioCompilerPublicationRequest("hybridcpu-packet-owner-partial-grant",
    "HybridCPU packet-owner partial grant (candidate)", design.CanonicalDigest, design,
    new HwTargetDescription("portable", "generic", "circt-firtool-1.163.0"), stages,
    Backend: backend, Supplements: supplements, SourceDigest: sourceDigest);
StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, publicationRoot);
Console.WriteLine(JsonSerializer.Serialize(receipt));
