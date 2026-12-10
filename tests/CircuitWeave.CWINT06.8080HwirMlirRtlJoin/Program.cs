using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha256(ReadOnlySpan<byte> bytes) =>
    Convert.ToHexStringLower(SHA256.HashData(bytes));

static byte[] ReadPinned(string path, long expectedBytes, string expectedSha, string label)
{
    var file = new FileInfo(path);
    Require(file.Exists, $"{label} is missing: {path}");
    Require((file.Attributes & FileAttributes.ReparsePoint) == 0, $"{label} is a reparse point.");
    byte[] bytes = File.ReadAllBytes(path);
    string actualSha = Sha256(bytes);
    Require(bytes.LongLength == expectedBytes && actualSha == expectedSha,
        $"{label} length/SHA mismatch: expected {expectedBytes}/{expectedSha}; got {bytes.LongLength}/{actualSha}.");
    return bytes;
}

static string FindCoreRoot()
{
    DirectoryInfo? directory = new(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "CircuitWeave.slnx")) &&
            File.Exists(Path.Combine(directory.FullName, "global.json")))
            return directory.FullName;
        directory = directory.Parent;
    }
    throw new DirectoryNotFoundException("Could not find the Core repository root from the fixture output directory.");
}

static string CorePath(string coreRoot, string relative) => Path.GetFullPath(Path.Combine(coreRoot, relative));

const string RunId = "20261210T000430255Z-c3fd4580e7384d3dae4913ca4c20801f";
const string RunManifestSha = "b2a8a2999e5edbf8c71e8a80d7f390f3a36b6b6bd15ec4cbcb168be22cd1092a";
const string RoslynResultSha = "ecc2ece3ad4c26d0efdcf63a2457289865edd5a644a77d232b663b4e3e83af4e";
const string CandidateHandoffSha = "897ccab42752744bd9e9658c56fe1fd932892156bd4a1696f0275b82831ecc24";
const string CscCaptureSha = "d3c1ac4901225e0736d8eb9fe7f04aa0401e8a3009340d0b14050c4f8af10f76";
const string RequestSha = "1f45d3c73c566ad3e9d5d70a139ab8a871fb4960a8718ab4ef200e8b2eee2aa5";
const string SourceSha = "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6";
const string SelectedSymbolSha = "d50388f15ecbdc575e326f600416bd6207342a2be8cbc262faefe8dea69a349a";
const string MaterializedHwirSha = "eddf7d648792c759ca676c9e0e0248a641e43280d96a0df7b84903135094d2f8";
const string MaterializedCanonicalDigest = "ff0dd48cd7f791ce4b642c1473356d8581057eb598427cf6711c87bc032b67f3";
const string CandidateDesignDigest = "2584efebd7b1bc5143b2bfdbbde2904b24bb78a65a79f0189e0c3349148391a4";
const string MlirSha = "da2f1f92e79855f96f194a711fcae869c16e034762d3e24fb6ec62a9d5ae27f0";
const string EmitterReceiptSha = "13dbf8798c441bd100460aa10a161d42694e84a890de33ab5ebcace46ba9fe69";
const string RtlSha = "04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e";
const string VerificationReceiptSha = "0768dc8c847b37a9fef67098ce23efb6f3a160b570df12a1e838b246a6bdd1bf";

Require(args.Length == 0, "This fixture is pinned to one run and takes no caller-controlled input paths.");
string coreRoot = FindCoreRoot();
string runRoot = CorePath(coreRoot, "artifacts/csharp-hls/runs/" + RunId);
string materializationRoot = CorePath(coreRoot, "artifacts/csharp-hls/capture-verifications/" + RunId);
string emitterRoot = CorePath(coreRoot,
    "artifacts/csharp-hls/candidate-outputs/20261210-8080-getlow-toolbridge-v2/GetLow-firtool-1.165.0-run2");
string verifierRoot = CorePath(coreRoot, "TempEnv/verifier-v1/evidence/8080-getlow-positive-final3");

byte[] runManifestBytes = ReadPinned(Path.Combine(runRoot, "run-manifest.json"), 6379, RunManifestSha, "run manifest");
byte[] handoffBytes = ReadPinned(Path.Combine(runRoot, "candidate-handoff.json"), 10826, CandidateHandoffSha, "candidate handoff");
byte[] cscCaptureBytes = ReadPinned(Path.Combine(runRoot, "csc-inputs/csc-input-capture.json"), 38883, CscCaptureSha, "Csc input capture");
byte[] requestBytes = ReadPinned(Path.Combine(runRoot, "roslyn-request.json"), 13677,
    "1f45d3c73c566ad3e9d5d70a139ab8a871fb4960a8718ab4ef200e8b2eee2aa5", "Roslyn request");
byte[] roslynResultBytes = ReadPinned(Path.Combine(runRoot, "roslyn-result.json"), 2602,
    RoslynResultSha, "exact-symbol Roslyn result");
byte[] materializedHwir = ReadPinned(Path.Combine(materializationRoot, "GetLow.current-tree-candidate-only.hwir.json"),
    5010, MaterializedHwirSha, "CandidateOnly HWIR v0.1 bytes");
byte[] materializationSidecarBytes = ReadPinned(Path.Combine(materializationRoot,
    "GetLow.current-tree-candidate-only.hwir.json.candidate.json"), 1030,
    "971b80cd7f8eb4487edb078e79b99b5a295a787989806a111fe407cc63ef4be2", "CandidateOnly materialization sidecar");
byte[] capturedSourceBytes = ReadPinned(Path.Combine(runRoot, "csc-inputs/Utils.cs"), 2501, SourceSha, "captured Utils.cs source");
byte[] emitterReceiptBytes = ReadPinned(Path.Combine(emitterRoot, "toolbridge-candidate-receipt.json"), 2299,
    EmitterReceiptSha, "ToolBridge v2 emitter receipt");
byte[] emittedRtlBytes = ReadPinned(Path.Combine(emitterRoot, "candidate.sv"), 263, RtlSha, "ToolBridge emitted RTL");
byte[] verifiedRtlBytes = ReadPinned(Path.Combine(verifierRoot, "candidate.sv"), 263, RtlSha, "independent verifier RTL copy");
byte[] verificationReceiptBytes = ReadPinned(Path.Combine(verifierRoot, "verification-receipt.json"), 1778,
    VerificationReceiptSha, "independent RTL verification receipt");
byte[] verifierTestbenchBytes = ReadPinned(Path.Combine(verifierRoot, "testbench.sv"), 292,
    "c482005176437d5f841e8778b8700cb0c85f6472796d03d1129286e815e05705", "independent RTL testbench");
byte[] verifierProfileBytes = ReadPinned(CorePath(coreRoot, "TempEnv/verifier-v1/profile.json"), 1404,
    "978ca9e4d4c2932e98b987167a82ca158679bbd5b056f6f5ac07670dd14adf28", "independent verifier profile");

using JsonDocument manifestDocument = JsonDocument.Parse(runManifestBytes);
JsonElement manifest = manifestDocument.RootElement;
Require(manifest.GetProperty("runId").GetString() == RunId &&
        manifest.GetProperty("candidateHandoff").GetProperty("sha256").GetString() == CandidateHandoffSha &&
        manifest.GetProperty("candidateHandoff").GetProperty("bytes").GetInt64() == handoffBytes.LongLength &&
        manifest.GetProperty("cscInputs").GetProperty("sha256").GetString() == CscCaptureSha &&
        manifest.GetProperty("roslynResult").GetProperty("sha256").GetString() == RoslynResultSha,
    "Run manifest does not bind the exact run, Roslyn result, handoff and Csc capture.");

using JsonDocument requestDocument = JsonDocument.Parse(requestBytes);
JsonElement request = requestDocument.RootElement;
Require(Sha256(requestBytes) == RequestSha &&
        request.GetProperty("RootSelectors").EnumerateArray().Select(value => value.GetString())
            .SequenceEqual(["emu8080.Core.Utils.GetLow(System.UInt16):System.Byte"], StringComparer.Ordinal) &&
        request.GetProperty("Toolchain").GetProperty("SdkVersion").GetString() == "11.0.101",
    "Roslyn request bytes do not bind the exact method selector and SDK version.");
using JsonDocument cscDocument = JsonDocument.Parse(cscCaptureBytes);
JsonElement sourceRow = cscDocument.RootElement.GetProperty("sourceInputs").EnumerateArray()
    .Single(row => row.GetProperty("Path").GetString() == "Utils.cs");
Require(sourceRow.GetProperty("bytes").GetInt64() == capturedSourceBytes.LongLength &&
        sourceRow.GetProperty("Sha256").GetString() == SourceSha,
    "Captured Utils.cs bytes do not match the Csc source-input row.");
JsonElement capturedGenerators = cscDocument.RootElement.GetProperty("generatedSources");
JsonElement manifestGeneratedOutput = manifest.GetProperty("generatedOutputCapture");
JsonElement manifestCrosswalk = manifest.GetProperty("cscAnalyzerCrosswalk");
Require(capturedGenerators.GetProperty("status").GetString() == "DiagnosticOnly/NotAdmitted" &&
        capturedGenerators.GetProperty("fileCount").GetInt32() == 0 &&
        capturedGenerators.GetProperty("generatorCallbackObservation").GetString() == "NotEstablished" &&
        capturedGenerators.GetProperty("acceptedZeroOutput").GetString() == "NotEstablished" &&
        manifestGeneratedOutput.GetProperty("status").GetString() == "DiagnosticOnly/NotAdmitted" &&
        manifestCrosswalk.GetProperty("status").GetString() == "Refused" &&
        manifestCrosswalk.GetProperty("accepted").GetBoolean() == false &&
        manifestCrosswalk.GetProperty("dependencyClosure").GetString() == "NotEvaluated",
    "The fresh snapshot's generator/crosswalk gaps changed; CandidateOnly must retain them explicitly.");
using JsonDocument roslynResultDocument = JsonDocument.Parse(roslynResultBytes);
JsonElement roslynResult = roslynResultDocument.RootElement;
Require(roslynResult.GetProperty("schema").GetString() == "circuitweave.8080-roslyn-candidate-result/v2" &&
        roslynResult.GetProperty("outcome").GetString() == "Passed" &&
        roslynResult.GetProperty("candidateOnly").GetBoolean() &&
        roslynResult.GetProperty("candidateStatus").GetString() == "CandidateOnly" &&
        roslynResult.GetProperty("canonicalHwirStatus").GetString() == "NotRun" &&
        roslynResult.GetProperty("requestSha256").GetString() == RequestSha &&
        roslynResult.GetProperty("cscInputsManifestSha256").GetString() == CscCaptureSha &&
        roslynResult.GetProperty("candidateDesignDigest").GetString() == CandidateDesignDigest &&
        roslynResult.GetProperty("candidateHandoff").GetProperty("sha256").GetString() == CandidateHandoffSha &&
        roslynResult.GetProperty("symbol").GetProperty("DeclaringType").GetString() == "emu8080.Core.Utils" &&
        roslynResult.GetProperty("symbol").GetProperty("Member").GetString() == "GetLow" &&
        roslynResult.GetProperty("symbol").GetProperty("ParameterTypes").EnumerateArray()
            .Select(value => value.GetString()).SequenceEqual(["System.UInt16"], StringComparer.Ordinal) &&
        roslynResult.GetProperty("symbol").GetProperty("ReturnType").GetString() == "System.Byte",
    "The exact-symbol Roslyn result does not bind the current request, Csc capture, candidate and handoff.");

var (handoff, candidateFromHandoff, sourceBinding) = PrototypeCandidateHandoffV2Codec.Deserialize(handoffBytes);
Require(handoff.Schema == PrototypeCandidateHandoffV2Codec.Schema && handoff.Status == "CandidateOnly" &&
        sourceBinding.Status == "CandidateOnly" && sourceBinding.CanonicalHwirStatus == "NotRun" &&
        sourceBinding.SourceRevision == "NotEstablished" && sourceBinding.RequestSha256 == RequestSha &&
        sourceBinding.SourceFileSha256 == SourceSha && sourceBinding.SelectedSymbolSha256 == SelectedSymbolSha &&
        sourceBinding.ProducerIdentity == "CircuitWeave.Frontend.Roslyn/1.0.0.0" &&
        sourceBinding.RoslynSymbolSha256 == roslynResult.GetProperty("symbol").GetProperty("SymbolDigest").GetString() &&
        sourceBinding.SourcePath == "Utils.cs" && sourceBinding.DeclaringType == "emu8080.Core.Utils" &&
        sourceBinding.MethodSignature == "GetLow(System.UInt16):System.Byte",
    "Candidate handoff source binding does not match the exact captured GetLow method.");

using JsonDocument sidecarDocument = JsonDocument.Parse(materializationSidecarBytes);
JsonElement sidecar = sidecarDocument.RootElement;
Require(sidecar.GetProperty("schema").GetString() == "circuitweave.prototype-candidate-hwir-materialization/v1" &&
        sidecar.GetProperty("status").GetString() == "CandidateOnly" &&
        sidecar.GetProperty("candidateHwirV01Encoding").GetString() == "PrototypeValidated/CandidateOnly" &&
        sidecar.GetProperty("sourceRevision").GetString() == "NotEstablished" &&
        sidecar.GetProperty("canonicalHwirStatus").GetString() == "NotRun" &&
        sidecar.GetProperty("runId").GetString() == RunId &&
        sidecar.GetProperty("runManifestSha256").GetString() == RunManifestSha &&
        sidecar.GetProperty("candidateHandoffSha256").GetString() == CandidateHandoffSha &&
        sidecar.GetProperty("cscCaptureSha256").GetString() == CscCaptureSha &&
        sidecar.GetProperty("sourceFileSha256").GetString() == SourceSha &&
        sidecar.GetProperty("methodSignature").GetString() == "GetLow(System.UInt16):System.Byte" &&
        sidecar.GetProperty("rawPayloadSha256").GetString() == MaterializedHwirSha &&
        sidecar.GetProperty("candidateDesignDigest").GetString() == CandidateDesignDigest &&
        sidecar.GetProperty("strictAdmission").GetString() == "Refused" &&
        sidecar.GetProperty("strictDiagnostic").GetString() == "HWI0301",
    "Candidate HWIR materialization sidecar does not bind the exact run or fail-closed status.");

// Ensure the detached HWIR bytes are byte-identical to the candidate payload nested in the
// run-pinned handoff before parsing or lowering them.
byte[] nestedPayloadEnvelopeBytes = Convert.FromBase64String(handoff.CandidatePayloadBase64);
var (nestedPayloadArtifact, _) = PrototypeCandidatePayloadV1Codec.Deserialize(nestedPayloadEnvelopeBytes);
byte[] nestedRawHwirBytes = Convert.FromBase64String(nestedPayloadArtifact.PayloadBase64);
Require(nestedRawHwirBytes.AsSpan().SequenceEqual(materializedHwir),
    "Materialized HWIR bytes differ from the run-pinned nested candidate payload.");

var serializer = new CanonicalHwirSerializer();
HwDesign design = serializer.Deserialize(materializedHwir);
Require(design.SchemaVersion == "hwir/v0.1", "Candidate payload has an unexpected HWIR version.");
string parsedCanonicalDigest = serializer.ComputeSha256(design);
Require(parsedCanonicalDigest == MaterializedCanonicalDigest &&
        sidecar.GetProperty("canonicalHwirSha256").GetString() == parsedCanonicalDigest,
    "Canonical HWIR digest derived from exact parsed bytes differs from the sidecar.");

FailClosedHardwareIrValidator validator = new();
HwPrototypeValidationResult prototype = validator.ValidatePrototypeCandidate(design);
HwPrototypeValidatedDesign validated = prototype.Validated ??
    throw new InvalidOperationException("Exact HWIR bytes failed Prototype validation.");
Require(prototype.Accepted && validated.Status == "CandidateOnly" &&
        validated.CandidateDesignDigest == CandidateDesignDigest,
    "Exact HWIR bytes failed Prototype validation or changed candidate identity.");
HwValidationResult strict = validator.Validate(design);
Require(!strict.Accepted && strict.Validated is null && strict.Diagnostics.Any(d => d.Code == "HWI0301"),
    "Strict HWIR validation did not preserve the expected HWI0301 refusal.");

var lowerer = new PrototypeScalarCandidateMlirLowerer();
PrototypeScalarMlirCandidateV1 lowered = lowerer.LowerToMlir(validated!,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>(StringComparer.Ordinal)));
byte[] mlirBytes = Encoding.UTF8.GetBytes(lowered.Module.Text);
string mlirSha = Sha256(mlirBytes);
Require(lowered.Status == "CandidateOnly" && lowered.SourceRevision == "NotEstablished" &&
        lowered.CandidateDesignDigest == CandidateDesignDigest && mlirBytes.LongLength == 517 &&
        mlirSha == MlirSha && lowered.Module.ContentDigest == MlirSha,
    $"Exact CandidateOnly HWIR did not lower to the ToolBridge-consumed MLIR bytes; got {mlirBytes.LongLength}/{mlirSha}.");

using JsonDocument emitterDocument = JsonDocument.Parse(emitterReceiptBytes);
JsonElement emitter = emitterDocument.RootElement;
Require(emitter.GetProperty("schema").GetString() == "circuitweave.linux-rtl-candidate-receipt/v2" &&
        emitter.GetProperty("qualification").GetString() == "CandidateOnly" &&
        emitter.GetProperty("requestedMode").GetString() == "Prototype" &&
        emitter.GetProperty("effectiveMode").GetString() == "Prototype" &&
        emitter.GetProperty("runId").GetString() == RunId &&
        emitter.GetProperty("requestSha256").GetString() == RequestSha &&
        emitter.GetProperty("sourceSha256").GetString() == SourceSha &&
        emitter.GetProperty("selectedSymbolSha256").GetString() == SelectedSymbolSha &&
        emitter.GetProperty("mlirSha256").GetString() == MlirSha &&
        emitter.GetProperty("mlirBytes").GetInt64() == mlirBytes.LongLength &&
        emitter.GetProperty("outputFile").GetString() == "candidate.sv" &&
        emitter.GetProperty("outputSha256").GetString() == RtlSha &&
        emitter.GetProperty("outputBytes").GetInt64() == emittedRtlBytes.LongLength &&
        emitter.GetProperty("exitCode").GetInt32() == 0 &&
        emitter.GetProperty("cgroupCleanup").GetString() == "PopulatedZeroAndRemoved" &&
        emitter.GetProperty("isolation").GetString() == "cgroup-v2+bubblewrap" &&
        emitter.GetProperty("profileStatus").GetString() == "Proposed",
    "ToolBridge receipt does not bind the exact MLIR, request, source, symbol, output and isolation result.");
Require(emitter.GetProperty("provenanceGaps").EnumerateArray().Any(gap =>
        gap.GetString() == "canonical HWIR validation is NotRun; emitter input is typed Prototype candidate MLIR"),
    "ToolBridge receipt no longer records the original HWIR-validation gap.");

using JsonDocument verificationDocument = JsonDocument.Parse(verificationReceiptBytes);
JsonElement verification = verificationDocument.RootElement;
Require(verification.GetProperty("schema").GetString() == "circuitweave.linux-rtl-candidate-verification-receipt/v1" &&
        verification.GetProperty("qualification").GetString() == "CandidateOnly" &&
        verification.GetProperty("requestedMode").GetString() == "Prototype" &&
        verification.GetProperty("effectiveMode").GetString() == "Prototype" &&
        verification.GetProperty("runId").GetString() == RunId &&
        verification.GetProperty("requestSha256").GetString() == RequestSha &&
        verification.GetProperty("sourceSha256").GetString() == SourceSha &&
        verification.GetProperty("selectedSymbolSha256").GetString() == SelectedSymbolSha &&
        verification.GetProperty("candidateRtlSha256").GetString() == RtlSha &&
        verification.GetProperty("candidateRtlBytes").GetInt64() == emittedRtlBytes.LongLength &&
        verification.GetProperty("testbenchSha256").GetString() == Sha256(verifierTestbenchBytes) &&
        verification.GetProperty("testbenchBytes").GetInt64() == verifierTestbenchBytes.LongLength &&
        verification.GetProperty("profileSha256").GetString() == Sha256(verifierProfileBytes) &&
        verification.GetProperty("result").GetString() == "PASS-GETLOW-65536" &&
        verification.GetProperty("icarusExitCode").GetInt32() == 0 &&
        verification.GetProperty("vvpExitCode").GetInt32() == 0 &&
        verification.GetProperty("cgroupCleanup").GetString() == "PopulatedZeroAndRemoved",
    "Independent RTL verification receipt does not bind the exact same candidate bytes and run.");
Require(emittedRtlBytes.AsSpan().SequenceEqual(verifiedRtlBytes),
    "Independent verifier input bytes differ from the ToolBridge output bytes.");

// A changed HWIR byte is rejected against the independently pinned raw-payload digest.
// Mutation stays in memory; no prior input/output artifact is written or replaced.
byte[] mutatedHwir = materializedHwir.ToArray();
mutatedHwir[mutatedHwir.Length / 2] ^= 0x01;
bool mutationRefused = Sha256(mutatedHwir) != MaterializedHwirSha;
Require(mutationRefused, "A changed HWIR byte did not fail the exact raw-payload pin.");
Require(Sha256(File.ReadAllBytes(Path.Combine(emitterRoot, "candidate.sv"))) == RtlSha &&
        Sha256(File.ReadAllBytes(Path.Combine(verifierRoot, "candidate.sv"))) == RtlSha,
    "HWIR mutation check changed or replaced a prior RTL artifact.");

string receiptDirectory = CorePath(coreRoot,
    "artifacts/csharp-hls/capture-verifications/" + RunId + "/hwir-mlir-rtl-join-r2");
string receiptPath = Path.Combine(receiptDirectory, "receipt.json");
Require(!File.Exists(receiptPath), "Refusing to overwrite an existing HWIR→MLIR→RTL join receipt.");
Directory.CreateDirectory(receiptDirectory);
Require((File.GetAttributes(receiptDirectory) & FileAttributes.ReparsePoint) == 0,
    "Join receipt directory is a reparse point.");

var joinReceipt = new
{
    schema = "circuitweave.8080-prototype-hwir-mlir-rtl-join/v1",
    qualification = "CandidateOnly",
    status = "ExactCandidateBytesJoinedToExistingToolBridgeAndVerifierReceipts",
    runId = RunId,
    runManifest = new { byteLength = runManifestBytes.LongLength, sha256 = RunManifestSha },
    requestSha256 = RequestSha,
    candidateHandoff = new { byteLength = handoffBytes.LongLength, sha256 = CandidateHandoffSha },
    roslynResult = new { byteLength = roslynResultBytes.LongLength, sha256 = RoslynResultSha,
        outcome = roslynResult.GetProperty("outcome").GetString(), candidateStatus = "CandidateOnly",
        ownedSymbol = "emu8080.Core.Utils.GetLow(System.UInt16):System.Byte" },
    cscCapture = new { byteLength = cscCaptureBytes.LongLength, sha256 = CscCaptureSha,
        generatedSources = capturedGenerators.GetProperty("status").GetString(),
        generatorCallbackObservation = capturedGenerators.GetProperty("generatorCallbackObservation").GetString(),
        acceptedZeroOutput = capturedGenerators.GetProperty("acceptedZeroOutput").GetString(),
        crosswalk = manifestCrosswalk.GetProperty("status").GetString(),
        dependencyClosure = manifestCrosswalk.GetProperty("dependencyClosure").GetString() },
    source = new { path = "Utils.cs", byteLength = capturedSourceBytes.LongLength, sha256 = SourceSha,
        declaringType = "emu8080.Core.Utils", method = "GetLow(System.UInt16):System.Byte",
        selectedSymbolSha256 = SelectedSymbolSha, producerIdentity = sourceBinding.ProducerIdentity },
    candidateHwir = new
    {
        path = "GetLow.current-tree-candidate-only.hwir.json",
        encoding = "hwir/v0.1 in PrototypeValidated/CandidateOnly materialization",
        byteLength = materializedHwir.LongLength,
        rawPayloadSha256 = MaterializedHwirSha,
        parsedCanonicalDigest = parsedCanonicalDigest,
        candidateDesignDigest = CandidateDesignDigest,
        prototypeValidator = "CircuitWeave.HWIR.FailClosedHardwareIrValidator.ValidatePrototypeCandidate",
        strictCanonicalHwir = "NotRun",
        strictValidation = "Refused/HWI0301",
        sourceRevision = "NotEstablished"
    },
    mlir = new
    {
        producerIdentity = PrototypeScalarCandidateMlirLowerer.ContractVersion,
        byteLength = mlirBytes.LongLength,
        sha256 = mlirSha,
        exactToolBridgeInputSha256Match = true
    },
    toolBridge = new
    {
        producerIdentity = emitter.GetProperty("schema").GetString(),
        receiptSha256 = EmitterReceiptSha,
        requestedMode = emitter.GetProperty("requestedMode").GetString(),
        effectiveMode = emitter.GetProperty("effectiveMode").GetString(),
        modeNegotiation = "NotEstablished",
        profileStatus = emitter.GetProperty("profileStatus").GetString(),
        profileSha256 = emitter.GetProperty("profileSha256").GetString(),
        isolation = emitter.GetProperty("isolation").GetString(),
        cgroupCleanup = emitter.GetProperty("cgroupCleanup").GetString(),
        outputPath = "artifacts/csharp-hls/candidate-outputs/20261210-8080-getlow-toolbridge-v2/GetLow-firtool-1.165.0-run2/candidate.sv",
        outputBytes = emittedRtlBytes.LongLength,
        outputSha256 = RtlSha
    },
    independentVerifier = new
    {
        producerIdentity = verification.GetProperty("schema").GetString(),
        receiptSha256 = VerificationReceiptSha,
        profileSha256 = Sha256(verifierProfileBytes),
        testbenchSha256 = Sha256(verifierTestbenchBytes),
        result = verification.GetProperty("result").GetString(),
        vectors = 65536,
        sameInputBytes = true
    },
    mutationCheck = new { changedRawHwirByteRefused = mutationRefused, previousRtlByteShaPreserved = true },
    sourceRevision = "NotEstablished",
    sourceToRtl = "Unmapped",
    admission = "NotEstablished",
    producerModeNegotiation = "NotEstablished",
    sdkClosureComplete = false
};

byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(joinReceipt,
    new JsonSerializerOptions { WriteIndented = true });
Require(receiptBytes.Length is > 0 and <= 16 * 1024, "Bounded join receipt exceeds its 16 KiB limit.");
string temporaryPath = receiptPath + ".tmp-" + Guid.NewGuid().ToString("N");
try
{
    await File.WriteAllBytesAsync(temporaryPath, receiptBytes);
    File.Move(temporaryPath, receiptPath, overwrite: false);
}
finally
{
    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
}

Console.WriteLine($"PASS CandidateOnly exact HWIR→MLIR→existing ToolBridge RTL join; rawHwirSha256={MaterializedHwirSha}; canonicalDigest={parsedCanonicalDigest}; candidateDesignDigest={CandidateDesignDigest}; mlirSha256={mlirSha}; rtlSha256={RtlSha}; vectors=65536; strictCanonicalHwir=NotRun; strictValidation=HWI0301; sourceRevision=NotEstablished; sourceToRtl=Unmapped; modeNegotiation=NotEstablished; admission=NotEstablished; receipt={receiptPath}");
