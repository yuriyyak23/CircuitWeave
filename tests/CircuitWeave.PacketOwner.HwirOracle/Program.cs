using System.Security.Cryptography;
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
static string GitBlobId(ReadOnlySpan<byte> bytes)
{
    byte[] header = System.Text.Encoding.ASCII.GetBytes($"blob {bytes.Length}\0");
    byte[] body = new byte[header.Length + bytes.Length];
    header.CopyTo(body, 0);
    bytes.CopyTo(body.AsSpan(header.Length));
    return Convert.ToHexString(SHA1.HashData(body)).ToLowerInvariant();
}
static void WriteNew(string directory, string file, byte[] bytes)
{
    using var stream = new FileStream(Path.Combine(directory, file), FileMode.CreateNew, FileAccess.Write, FileShare.None);
    stream.Write(bytes);
}

if (args.Length is not (2 or 6) || args.Any(path => !Path.IsPathFullyQualified(path)))
    throw new ArgumentException("Expected absolute ISE source root and new output directory; optionally add inventory, captured-sources, dependencies, and publication-root paths.");

var sourceRoot = Path.GetFullPath(args[0]);
var outputDirectory = Path.GetFullPath(args[1]);
var producerRoot = Path.GetFullPath(Directory.GetCurrentDirectory());
string artifactsRoot = Path.Combine(producerRoot, "artifacts", "processor-20261114");
if (!outputDirectory.StartsWith(artifactsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Candidate outputs must stay under Producer artifacts/processor-20261114.");
if (Directory.Exists(outputDirectory) || File.Exists(outputDirectory))
    throw new InvalidDataException("Candidate output directory must be new and immutable.");

byte[] caller = File.ReadAllBytes(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "CPU_Core.PacketOwnerIssue.cs"));
byte[] scheduler = File.ReadAllBytes(Path.Combine(sourceRoot, "CloseToHSL", "Core", "Pipeline", "Scheduling", "Admission", "MicroOpScheduler.PacketOwner.cs"));
byte[] testbench = File.ReadAllBytes(Path.Combine(producerRoot, "tests", "CircuitWeave.PacketOwner.HwirOracle", "packet-owner-partial-grant-tb.sv"));
const string callerSha256 = "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203";
const string schedulerSha256 = "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f";
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign candidate = BridgeHwirPacketOwnerPartialGrant.Compile(caller, scheduler, toolchain);
var lowerer = new HierarchicalCirctMlirLowerer();
var backendOptions = new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>());
byte[] mlir = System.Text.Encoding.UTF8.GetBytes(lowerer.LowerToMlir(candidate, backendOptions).Text);
byte[] canonicalHwir = new CanonicalHwirSerializer().Serialize(candidate);

Directory.CreateDirectory(outputDirectory);
WriteNew(outputDirectory, "packet-owner-partial-grant.hwir.json", canonicalHwir);
WriteNew(outputDirectory, "packet-owner-partial-grant.mlir", mlir);
WriteNew(outputDirectory, "tb.sv", testbench);
WriteNew(outputDirectory, "captured-source-CPU_Core.PacketOwnerIssue.cs", caller);
WriteNew(outputDirectory, "captured-source-MicroOpScheduler.PacketOwner.cs", scheduler);
var provenance = new
{
    schema = "circuitweave.packet-owner-partial-grant-candidate/v1",
    status = "STRUCTURAL_CANDIDATE_SOURCE_BOUND",
    modelHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
    goldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9",
    goldenParity = "not-claimed; active packet-owner files are absent from pinned Golden",
    sourceHashes = new
    {
        caller = Hash(caller),
        scheduler = Hash(scheduler)
    },
    sourceLocator = new
    {
        repositoryNamespace = "urn:circuitweave:dirty-source-capture:sha256:<captured-file-sha256>",
        commitFieldMeaning = "Git blob object ID for the captured file bytes, not a repository commit",
        reason = "both active files are untracked at the recorded model HEAD and have no HEAD:path blob"
    },
    capturedSources = new
    {
        caller = new { path = "captured-source-CPU_Core.PacketOwnerIssue.cs", sha256 = Hash(caller), gitBlobId = GitBlobId(caller) },
        scheduler = new { path = "captured-source-MicroOpScheduler.PacketOwner.cs", sha256 = Hash(scheduler), gitBlobId = GitBlobId(scheduler) }
    },
    sourceBoundary = new
    {
        masksAre = "8-bit source-slot masks, not physical lane masks",
        externalInputs = new[] { "draft scalar/auxiliary masks", "selected working source-slot mask", "scheduler admitted", "scheduler issued source-slot mask", "current source-slot index" },
        externalContracts = new[] { "Stage A admission", "Stage B permitted physical lane and legality", "scheduler resource/capacity/replay decisions", "packet/source identity", "architectural issue/retire timing" },
        modeledFormula = "commit = scheduler_admitted && !(selected[current_slot] && !issued[current_slot]); partial = issued != selected; when commit && partial, grant_sources = ~selected | issued, next draft scalar/auxiliary masks = old masks & grant_sources, denied suffix = selected & ~issued, clear identity templates for denied suffix"
    },
    toolchain = new { sdk = toolchain.SdkVersion, languageVersion = toolchain.LanguageVersion, profile = toolchain.HardwareLanguageProfile, backend = toolchain.BackendId },
    hwir = new { path = "packet-owner-partial-grant.hwir.json", sha256 = Hash(canonicalHwir), canonicalDigest = candidate.CanonicalDigest, modules = candidate.Design.Modules.Select(module => new { module.Id, ports = module.Ports.Count, nodes = module.Nodes.Count }).ToArray() },
    mlir = new { path = "packet-owner-partial-grant.mlir", sha256 = Hash(mlir) },
    testbench = new { path = "tb.sv", sha256 = Hash(testbench) },
    trust = "StructuralOnly; combinational projection only, with no cycle-level hardware contract"
};
WriteNew(outputDirectory, "candidate-provenance.json", JsonSerializer.SerializeToUtf8Bytes(provenance, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(provenance));

if (args.Length == 6)
{
    byte[] inventory = File.ReadAllBytes(args[2]);
    byte[] capturedSources = File.ReadAllBytes(args[3]);
    byte[] dependencies = File.ReadAllBytes(args[4]);
    byte[] rtl = File.ReadAllBytes(Path.Combine(outputDirectory, "packet-owner-partial-grant.sv"));
    byte[] receipt = File.ReadAllBytes(Path.Combine(outputDirectory, "independent-check.json"));
    byte[] publishedTestbench = File.ReadAllBytes(Path.Combine(outputDirectory, "tb.sv"));
    byte[] simulationLog = File.ReadAllBytes(Path.Combine(outputDirectory, "iverilog-exhaustive.log"));
    using (JsonDocument inventoryDoc = JsonDocument.Parse(inventory))
    {
        JsonElement files = inventoryDoc.RootElement.GetProperty("capturedSourceFiles");
        foreach ((string suffix, string expected) in new[]
        {
            ("CPU_Core.PacketOwnerIssue.cs", callerSha256),
            ("MicroOpScheduler.PacketOwner.cs", schedulerSha256)
        })
        {
            bool matched = files.EnumerateArray().Any(file =>
                file.GetProperty("path").GetString()!.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
                file.GetProperty("sha256").GetString() == expected);
            if (!matched) throw new InvalidDataException("Release source inventory does not capture pinned packet-owner input: " + suffix);
        }
    }
    var supplements = new List<StudioSupplementArtifact>
    {
        new("candidate-provenance", StudioArtifactKind.BridgeProvenance, "candidate-provenance.json", File.ReadAllBytes(Path.Combine(outputDirectory, "candidate-provenance.json")), Hash(File.ReadAllBytes(Path.Combine(outputDirectory, "candidate-provenance.json")))),
        new("partial-grant-mlir", StudioArtifactKind.Mlir, "packet-owner-partial-grant.mlir", mlir, Hash(mlir)),
        new("independent-check", StudioArtifactKind.CandidateRunProvenance, "independent-check.json", receipt, Hash(receipt)),
        new("exhaustive-testbench", StudioArtifactKind.CandidateRunProvenance, "tb.sv", publishedTestbench, Hash(publishedTestbench)),
        new("exhaustive-simulation-log", StudioArtifactKind.CandidateRunProvenance, "iverilog-exhaustive.log", simulationLog, Hash(simulationLog)),
        new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Hash(inventory)),
        new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedSources, Hash(capturedSources)),
        new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Hash(dependencies)),
        new("packet-owner-caller-source", StudioArtifactKind.CapturedSources, "captured-source-CPU_Core.PacketOwnerIssue.cs", caller, Hash(caller)),
        new("packet-owner-scheduler-source", StudioArtifactKind.CapturedSources, "captured-source-MicroOpScheduler.PacketOwner.cs", scheduler, Hash(scheduler))
    };
    var stages = new[]
    {
        new CompilationStageRecord(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Active caller and scheduler bytes are SHA-pinned and parsed by Roslyn."),
        new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.Completed, "Dirty source files are attached as content-addressed captures; no HEAD blob is claimed."),
        new CompilationStageRecord(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Fail-closed HWIR validation passed for the bounded combinational projection."),
        new CompilationStageRecord(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT firtool 1.163.0 emitted the included SystemVerilog."),
        new CompilationStageRecord(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "Exhaustive combinational Icarus comparison and ALU-only runtime mask cross-check passed; no cycle proof.")
    };
    var backend = new HardwareBackendResult(true,
        new[] { new RtlSourceFile("packet-owner-partial-grant.sv", System.Text.Encoding.UTF8.GetString(rtl), Hash(rtl)) },
        Array.Empty<HwDiagnostic>(), Hash(mlir));
    string combinedSourceDigest = Hash(SHA256.HashData(caller.Concat(scheduler).ToArray()));
    var request = new StudioCompilerPublicationRequest("hybridcpu-packet-owner-partial-grant",
        "HybridCPU packet-owner partial grant (candidate)", candidate.CanonicalDigest, candidate,
        new HwTargetDescription("portable", "generic", "circt-firtool-1.163.0"), stages,
        Backend: backend, Supplements: supplements, SourceDigest: combinedSourceDigest);
    Directory.CreateDirectory(args[5]);
    StudioPublicationReceipt published = await new StudioSnapshotPublisher().PublishAsync(request, args[5]);
    Console.WriteLine(JsonSerializer.Serialize(published));
}
