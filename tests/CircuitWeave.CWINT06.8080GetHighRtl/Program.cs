using System.Numerics;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge.External;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static byte[] ReadPinned(string path, long length, string sha, string label)
{
    byte[] bytes = File.ReadAllBytes(path);
    Require(bytes.LongLength == length && Sha(bytes) == sha,
        $"{label} length/SHA mismatch: expected {length}/{sha}; got {bytes.LongLength}/{Sha(bytes)}.");
    return bytes;
}

static List<(string Path, byte[] Bytes, string Sha256)> ReadRows(JsonElement rows, string root, string label)
{
    List<(string, byte[], string)> result = [];
    foreach (JsonElement row in rows.EnumerateArray())
    {
        string relative = row.GetProperty("Path").GetString()!;
        string[] segments = relative.Replace('\\', '/').Split('/');
        Require(relative.Length is > 0 and <= 4096 && !Path.IsPathRooted(relative) &&
                segments.All(segment => segment.Length > 0 && segment is not ("." or "..") &&
                    !segment.Contains(':') && !segment.Any(char.IsControl)),
            label + " contains an unsafe path");
        int length = row.GetProperty("bytes").GetInt32();
        string expected = row.GetProperty("Sha256").GetString()!;
        string path = Path.GetFullPath(Path.Combine(root, Path.Combine(segments)));
        Require(path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase), label + " path escaped its capture root");
        byte[] bytes = ReadPinned(path, length, expected, label + ":" + relative);
        result.Add((relative, bytes, expected));
    }
    return result;
}

static string FindCoreRoot()
{
    for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        if (File.Exists(Path.Combine(directory.FullName, "CircuitWeave.slnx")) &&
            File.Exists(Path.Combine(directory.FullName, "global.json"))) return directory.FullName;
    throw new DirectoryNotFoundException("Core repository root not found from fixture output.");
}

static void WriteStable(string path, byte[] bytes)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    if (File.Exists(path))
    {
        Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes),
            "existing deterministic evidence bytes differ; refusing to overwrite " + path);
        return;
    }
    Require(!Directory.Exists(path), "refusing to overwrite directory " + path);
    string stage = path + ".stage-" + Guid.NewGuid().ToString("N");
    try
    {
        using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                   4096, FileOptions.WriteThrough))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        File.Move(stage, path);
    }
    finally { if (File.Exists(stage)) File.Delete(stage); }
}

const string RunId = "20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd";
const string RunManifestSha = "19d09bbf1592274fc1a69d4410250bb78da276c4e6ea41c4cab0011cbeb9d8ef";
const string CscCaptureSha = "dc820474119cbdd30100e22e57b596bff3ac4dc94ade7d57ac7e31b2f03c8e3a";
const string AssemblySha = "47e5718a10da2c86d03e058ffab3098fb14aa0c70404660810d58bb38218ac33";
const string SourceSnapshotSha = "66988f2a678119c513af14c995aa9c569d77fc5916e46e06c0eaba0a08400805";
const string SourcePath = "Utils.cs";
const string DeclaringType = "emu8080.Core.Utils";
const string MethodSignature = "GetHigh(System.UInt16):System.Byte";
const string Selector = DeclaringType + "." + MethodSignature;
const string ProducerIdentity = "CircuitWeave.Frontend.Roslyn/1.0.0.0; local exact-capture CandidateOnly projection";
const string LowererSourceSha256 = "4c9c99a2a0cfba731854137604139d4f4d4f25e7056aa6f4397bcc8bcec87bff";
const string LowererContractVersion = "cw-prototype-scalar-mlir/v2";

Require(args.Length is 3 or 4,
    "usage: <run-root> <profile-json> <expected-profile-sha256> [core-repository-root]");
string runRoot = Path.GetFullPath(args[0]);
string profilePath = Path.GetFullPath(args[1]);
string expectedProfileSha = args[2];
byte[] profileBytes = File.ReadAllBytes(profilePath);
string profileSha = Sha(profileBytes);
Require(profileSha == expectedProfileSha, "emitter profile does not match the independent SHA-256 pin");
string outputRoot = Directory.GetParent(Path.GetDirectoryName(profilePath)!)!.FullName;
string evidenceRoot = Path.Combine(outputRoot, "run-evidence-r2");
Directory.CreateDirectory(evidenceRoot);
string coreRoot = args.Length == 4 ? Path.GetFullPath(args[3]) : FindCoreRoot();
Require(File.Exists(Path.Combine(coreRoot, "CircuitWeave.slnx")) &&
        File.Exists(Path.Combine(coreRoot, "global.json")), "explicit Core repository root is invalid");
byte[] lowererSourceBytes = File.ReadAllBytes(Path.Combine(coreRoot,
    "src/CircuitWeave.Backend.Circt/PrototypeScalarCandidateMlirLowerer.cs"));
string lowererSourceSha = Sha(lowererSourceBytes);
Require(lowererSourceSha == LowererSourceSha256 &&
        PrototypeScalarCandidateMlirLowerer.ContractVersion == LowererContractVersion,
    "shared scalar candidate lowerer source/contract changed from the independently tested v2 pin");
string manifestPath = Path.Combine(runRoot, "run-manifest.json");
byte[] manifestBytes = ReadPinned(manifestPath, 6379, RunManifestSha, "fresh run manifest");
using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
JsonElement manifest = manifestDoc.RootElement;
Require(manifest.GetProperty("runId").GetString() == RunId &&
        manifest.GetProperty("candidateHandoff").GetProperty("sourceRevision").GetString() == "NotEstablished" &&
        manifest.GetProperty("candidateHandoff").GetProperty("canonicalHwirStatus").GetString() == "NotRun",
    "fresh run or non-promotable source status differs");
string cscCapturePath = Path.Combine(runRoot, "csc-inputs", "csc-input-capture.json");
byte[] cscCaptureBytes = ReadPinned(cscCapturePath, 38883, CscCaptureSha, "fresh Csc capture");
Require(Sha(cscCaptureBytes) == manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(),
    "Csc capture differs from the exact run manifest link");
using JsonDocument captureDoc = JsonDocument.Parse(cscCaptureBytes);
JsonElement capture = captureDoc.RootElement;
Require(capture.GetProperty("configuration").GetString() == "Release" &&
        capture.GetProperty("targetFramework").GetString() == "net11.0" &&
        capture.GetProperty("languageVersion").GetString() == "15.0" &&
        capture.GetProperty("outputType").GetString() == "Library",
    "unexpected captured compiler profile");
string sdk = "11.0.101";
byte[] assemblyBytes = ReadPinned(Path.Combine(runRoot, "emu8080.Core.dll"), 29696, AssemblySha,
    "run assembly");
Assembly runAssembly = Assembly.Load(assemblyBytes);

var sourceRows = ReadRows(capture.GetProperty("sourceInputs"), Path.Combine(runRoot, "csc-inputs"), "source input");
var referenceRows = ReadRows(capture.GetProperty("metadataReferences"), Path.Combine(runRoot, "csc-inputs"), "metadata reference");
string[] defines = capture.GetProperty("defines").EnumerateArray().Select(value => value.GetString()!)
    .Order(StringComparer.Ordinal).ToArray();
string projectSha = capture.GetProperty("projectSha256").GetString()!;
var inputs = new PinnedRoslynCandidateInputs(SourcePath, "emu8080.Core", sourceRows, referenceRows,
    defines, configuration: "Release", targetFramework: "net11.0", projectSha256: projectSha,
    captureCoverage: "ProjectEvaluated", compileItemMode: "SdkDefaults", nullableMode: "disable",
    implicitUsingsMode: "disable", languageVersion: "15.0", outputType: "Library");
string utilsText = PinnedRoslynCandidateInputs.DecodeUtf8Source(sourceRows.Single(row => row.Path == SourcePath).Bytes);
byte[] utilsBytes = sourceRows.Single(row => row.Path == SourcePath).Bytes;
byte[] originalHandoffBytes = File.ReadAllBytes(Path.Combine(runRoot, "candidate-handoff.json"));
Require(originalHandoffBytes.Length == manifest.GetProperty("candidateHandoff").GetProperty("bytes").GetInt32() &&
        Sha(originalHandoffBytes) == manifest.GetProperty("candidateHandoff").GetProperty("sha256").GetString(),
    "run's source snapshot anchor is not integrity-linked");
var originalHandoff = PrototypeCandidateHandoffV2Codec.Deserialize(originalHandoffBytes);
Require(originalHandoff.Binding.SourceSnapshotSha256 == SourceSnapshotSha &&
        originalHandoff.Binding.SourceFileSha256 == Sha(utilsBytes),
    "run's source snapshot anchor does not bind this exact Utils.cs bytes");

string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity(sdk, "15.0", "hwp-scalar-v1", "circt", roslynVersion);
var selectedSource = inputs.DescribeSource("urn:circuitweave:candidate-run:" + RunId,
    "NotEstablished", DeclaringType, "GetHigh", ["System.UInt16"], "System.Byte");
var hardwareBinding = new HardwareBindingEntry
{
    BindingId = "candidate-8080-GetHigh-" + RunId,
    Source = selectedSource,
    Hardware = new HardwareBindingHardware
    {
        Kind = "combinational", SemanticId = "8080-GetHigh", ModuleName = "get_high_u16",
        ResultWidth = 8, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
    },
    Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
};
HardwareSourceRequest request = inputs.CreateRequest(toolchain, Selector);
PrototypeRoslynCandidateResult result = new BoundedRoslynHardwareFrontend(inputs)
    .ExtractPrototypeCandidate(request, hardwareBinding);
Require(result.Status == "CandidateOnly" && result.SourceRevision == "NotEstablished" &&
        result.Extraction.CandidateDesign is not null &&
        result.Extraction.Admission.Symbol is { SymbolDigest.Length: 64 },
    "fresh GetHigh exact-source Roslyn projection failed: " +
    string.Join(" | ", result.Diagnostics.Select(d => d.Code + ":" + d.Message)));
var selectedSymbol = result.Extraction.Admission.Symbol ??
    throw new InvalidOperationException("Roslyn result omitted exact owned symbol identity");
HwDesign design = result.Extraction.CandidateDesign!;
foreach (HwOperationNode operation in design.Modules.Single().Nodes.OfType<HwOperationNode>())
    Console.WriteLine("GETHIGH_GRAPH_OP " + JsonSerializer.Serialize(operation));
var validator = new FailClosedHardwareIrValidator();
HwPrototypeValidationResult prototype = validator.ValidatePrototypeCandidate(design);
HwPrototypeValidatedDesign validated = prototype.Validated ??
    throw new InvalidOperationException("Prototype validator omitted candidate");
Require(prototype.Accepted && validated.Status == "CandidateOnly",
    "fresh GetHigh candidate did not revalidate as CandidateOnly");
HwValidationResult strict = validator.Validate(design);
Require(!strict.Accepted && strict.Validated is null && strict.Diagnostics.Any(d => d.Code == "HWI0301"),
    "strict canonical validator did not refuse with HWI0301");

byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.8080-gethigh-prototype-intent/v1",
    qualification = "CandidateOnly",
    requestedMode = "Prototype",
    effectiveMode = "Prototype",
    runId = RunId,
    runManifestSha256 = RunManifestSha,
    cscInputsManifestSha256 = CscCaptureSha,
    sourceSnapshotSha256 = SourceSnapshotSha,
    sourcePath = SourcePath,
    sourceFileSha256 = Sha(utilsBytes),
    declaringType = DeclaringType,
    methodSignature = MethodSignature,
    selectedSymbolSha256 = PrototypeCandidateBindingV2Codec.ComputeSelectedSymbolSha256(
        SourcePath, DeclaringType, MethodSignature, Sha(utilsBytes)),
    sourcePaths = request.SourcePaths,
    ownedBodyReferences = request.OwnedBodyReferences,
    rootSelectors = request.RootSelectors,
    metadataOnlyReferences = request.MetadataOnlyReferences,
    sourceInputsDigest = request.SourceInputsDigest,
    toolchain = new { request.Toolchain.SdkVersion, request.Toolchain.LanguageVersion,
        request.Toolchain.HardwareLanguageProfile, request.Toolchain.BackendId,
        roslynVersion = request.Toolchain.RoslynVersion },
    semanticType = new { parameters = new[] { new { width = 16, signedness = "unsigned" } },
        result = new { width = 8, signedness = "unsigned" }, overflow = "wrap", effects = "none" },
    modeContract = "fixture intent only; upstream Core request has no mode property and host pre-observation binding is NotEstablished"
});
string requestSha = Sha(requestBytes);
PrototypeCandidateBindingV2 binding = PrototypeCandidateBindingV2Codec.Create(validated,
    SourceSnapshotSha, requestSha, ProducerIdentity, SourcePath, DeclaringType, MethodSignature,
    utilsBytes, selectedSymbol.SymbolDigest!);
var handoff = PrototypeCandidateHandoffV2Codec.Create(validated, binding);
byte[] handoffBytes = PrototypeCandidateHandoffV2Codec.Serialize(handoff);
var parsedHandoff = PrototypeCandidateHandoffV2Codec.Deserialize(handoffBytes);
Require(parsedHandoff.Binding == binding && parsedHandoff.Candidate.CandidateDesignDigest ==
        binding.CandidateDesignDigest,
    "fresh GetHigh CandidateOnly handoff failed exact round trip");
byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(
    PrototypeCandidatePayloadV1Codec.Create(parsedHandoff.Candidate));
HwDesign decodedDesign = PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes).Candidate.Design;
Require(decodedDesign is not null && decodedDesign.Modules.Single().Name == "get_high_u16",
    "nested GetHigh payload bytes failed to reproduce the selected top");
var payloadStrict = validator.Validate(decodedDesign!);
Require(!payloadStrict.Accepted && payloadStrict.Diagnostics.Any(d => d.Code == "HWI0301"),
    "nested CandidateOnly payload unexpectedly passed strict canonical validation");

// Exhaustively compare candidate graph evaluation, exact-source oracle and the assembly recorded by the build receipt.
var oracleCompilation = CSharpCompilation.Create("FreshGetHighExactSourceOracle",
    sourceRows.Select(row => CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(row.Bytes),
        new CSharpParseOptions(LanguageVersion.CSharp15, preprocessorSymbols: defines), row.Path)),
    referenceRows.Select(row => MetadataReference.CreateFromImage(row.Bytes)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
using var oracleImage = new MemoryStream();
Microsoft.CodeAnalysis.Emit.EmitResult oracleEmit = oracleCompilation.Emit(oracleImage);
Require(oracleEmit.Success, "exact-source C# oracle compilation failed: " +
        string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
Func<ushort, byte> BindGetHigh(Assembly assembly) => assembly.GetType(DeclaringType)!.GetMethods()
    .Single(method => method.Name == "GetHigh" && method.GetParameters() is [{ ParameterType: var type }] &&
        type == typeof(ushort) && method.ReturnType == typeof(byte)).CreateDelegate<Func<ushort, byte>>();
Func<ushort, byte> oracleMethod = BindGetHigh(oracleAssembly);
Func<ushort, byte> runMethod = BindGetHigh(runAssembly);
for (int i = 0; i <= ushort.MaxValue; i++)
{
    ushort input = (ushort)i;
    byte expected = oracleMethod(input);
    Require(runMethod(input) == expected && (byte)Evaluate(design, input) == expected,
        $"GetHigh candidate/oracle/run-assembly mismatch at 0x{input:x4}");
}

var preLoweringReceipt = new
{
    schema = "circuitweave.8080-gethigh-prototype-semantic-precheck/v1",
    qualification = "CandidateOnly", runId = RunId, runManifestSha256 = RunManifestSha,
    cscCaptureSha256 = CscCaptureSha, assemblySha256 = AssemblySha,
    sourceSnapshotSha256 = SourceSnapshotSha, sourcePath = SourcePath,
    sourceFileSha256 = Sha(utilsBytes), declaringType = DeclaringType, methodSignature = MethodSignature,
    selectedSymbolSha256 = binding.SelectedSymbolSha256, roslynSymbolSha256 = binding.RoslynSymbolSha256,
    requestSha256 = requestSha, requestBytes = requestBytes.LongLength,
    candidatePayloadSha256 = Sha(payloadBytes), candidatePayloadBytes = payloadBytes.LongLength,
    candidateDesignDigest = binding.CandidateDesignDigest,
    lowererContractVersion = LowererContractVersion, lowererSourceSha256 = lowererSourceSha,
    oracleVectors = ushort.MaxValue + 1, exactSourceOracleMatchesRunAssembly = true,
    candidateGraphMatchesExactSourceOracle = true,
    strictValidation = "Refused(HWI0301)", canonicalHwir = "NotRun",
    sourceRevision = "NotEstablished", sourceToRtl = "Unmapped",
    nextBoundary = "PrototypeScalarCandidateMlirLowerer"
};
WriteStable(Path.Combine(evidenceRoot, "prototype-request.json"), requestBytes);
WriteStable(Path.Combine(evidenceRoot, "prototype-candidate-handoff.json"), handoffBytes);
WriteStable(Path.Combine(evidenceRoot, "prototype-candidate-hwir.bin"), payloadBytes);
WriteStable(Path.Combine(evidenceRoot, "semantic-precheck-receipt.json"),
    JsonSerializer.SerializeToUtf8Bytes(preLoweringReceipt, new JsonSerializerOptions { WriteIndented = true }));

var lowerer = new PrototypeScalarCandidateMlirLowerer();
var mlir = lowerer.LowerToMlir(parsedHandoff.Candidate,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>(StringComparer.Ordinal)));
byte[] mlirBytes = Encoding.UTF8.GetBytes(mlir.Module.Text);
Require(mlir.Status == "CandidateOnly" && mlir.SourceRevision == "NotEstablished" &&
        mlir.CandidateDesignDigest == binding.CandidateDesignDigest,
    "CandidateOnly MLIR identity differs from exact candidate handoff");

using JsonDocument profileDocument = JsonDocument.Parse(profileBytes);
var profileRoot = profileDocument.RootElement;
string candidateRoot = profileRoot.GetProperty("candidateOutputRoot").GetString()!;
string candidateOutputDirectory = Path.Combine(candidateRoot, "GetHigh-firtool-1.165.0-run2");
if (!OperatingSystem.IsLinux())
    throw new PlatformNotSupportedException("Candidate creation and lowering passed; run ToolBridge emission in the pinned Linux host.");
var emissionRequest = new PrototypeLinuxRtlCandidateRequestV2("Prototype", RunId, requestSha,
    "", Sha(utilsBytes), binding.SelectedSymbolSha256, mlirBytes, candidateOutputDirectory);
emissionRequest = emissionRequest with
{ InvocationSha256 = PrototypeLinuxRtlCandidateIsolationV2.ComputeInvocationSha256(emissionRequest) };
var emissionReceipt = await new PrototypeLinuxRtlCandidateIsolationV2()
    .EmitAsync(profileBytes, profileSha, emissionRequest);
Require(emissionReceipt.Qualification == "CandidateOnly" && emissionReceipt.RequestedMode == "Prototype" &&
        emissionReceipt.EffectiveMode == "Prototype" && emissionReceipt.RunId == RunId &&
        emissionReceipt.RequestSha256 == requestSha && emissionReceipt.SourceSha256 == Sha(utilsBytes) &&
        emissionReceipt.SelectedSymbolSha256 == binding.SelectedSymbolSha256 &&
        emissionReceipt.MlirSha256 == Sha(mlirBytes) && emissionReceipt.ExitCode == 0 &&
        emissionReceipt.CgroupCleanup == "PopulatedZeroAndRemoved" &&
        emissionReceipt.Isolation == "cgroup-v2+bubblewrap" && emissionReceipt.ProfileStatus == "Proposed",
    "pinned ToolBridge receipt failed exact CandidateOnly request/mode/source/MLIR checks");
byte[] rtlBytes = File.ReadAllBytes(Path.Combine(candidateOutputDirectory, "candidate.sv"));
Require(rtlBytes.LongLength == emissionReceipt.OutputBytes && Sha(rtlBytes) == emissionReceipt.OutputSha256,
    "emitted RTL differs from the isolated ToolBridge receipt");

byte[] expectedVectors = new byte[ushort.MaxValue + 1];
for (int i = 0; i <= ushort.MaxValue; i++) expectedVectors[i] = oracleMethod((ushort)i);
byte[] expectedHex = Encoding.ASCII.GetBytes(string.Concat(expectedVectors.Select(value => value.ToString("x2") + "\n")));
string bench = "module cw_gethigh_tb;\n" +
    "logic [15:0] value; wire [7:0] result; reg [7:0] expected [0:65535]; integer i;\n" +
    "get_high_u16 dut(value,result);\n" +
    "initial begin $readmemh(\"/input/expected.hex\", expected); for(i=0;i<65536;i=i+1) begin " +
    "value=i; #1; if(result !== expected[i]) $fatal(1,\"mismatch %0d got %0d expected %0d\",i,result,expected[i]); end " +
    "$display(\"CW_GETHIGH_RTL_PASS vectors=65536\"); $finish; end endmodule\n";
byte[] benchBytes = Encoding.UTF8.GetBytes(bench);
byte[] rtlMutation = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(rtlBytes).Replace(
    "assign result = value[15:8];", "assign result = value[14:7];", StringComparison.Ordinal));
Require(!rtlMutation.AsSpan().SequenceEqual(rtlBytes), "expected GetHigh slice mutation target was not found");
WriteStable(Path.Combine(evidenceRoot, "design.mlir"), mlirBytes);
WriteStable(Path.Combine(evidenceRoot, "expected.hex"), expectedHex);
WriteStable(Path.Combine(evidenceRoot, "testbench.sv"), benchBytes);
WriteStable(Path.Combine(evidenceRoot, "candidate.sv"), rtlBytes);
WriteStable(Path.Combine(evidenceRoot, "candidate-mutated.sv"), rtlMutation);
WriteStable(Path.Combine(evidenceRoot, "toolbridge-profile.json"), profileBytes);
WriteStable(Path.Combine(evidenceRoot, "toolbridge-profile.sha256"), Encoding.ASCII.GetBytes(profileSha + "\n"));
WriteStable(Path.Combine(evidenceRoot, "toolbridge-candidate-receipt.json"),
    JsonSerializer.SerializeToUtf8Bytes(emissionReceipt, new JsonSerializerOptions { WriteIndented = true }));

var pins = new
{
    schema = "circuitweave.8080-gethigh-prototype-input-pins/v1",
    qualification = "CandidateOnly", runId = RunId, runManifestSha256 = RunManifestSha,
    cscInputsCaptureSha256 = CscCaptureSha, assemblySha256 = AssemblySha,
    sourceSnapshotSha256 = SourceSnapshotSha,
    sourcePath = SourcePath, sourceFileBytes = utilsBytes.LongLength, sourceFileSha256 = Sha(utilsBytes),
    declaringType = DeclaringType, methodSignature = MethodSignature, selector = Selector,
    selectedSymbolSha256 = binding.SelectedSymbolSha256,
    roslynSymbolSha256 = binding.RoslynSymbolSha256,
    requestSha256 = requestSha, requestBytes = requestBytes.LongLength,
    candidatePayloadBytes = payloadBytes.LongLength, candidatePayloadSha256 = Sha(payloadBytes),
    candidateDesignDigest = binding.CandidateDesignDigest,
    lowererContractVersion = LowererContractVersion, lowererSourceSha256 = lowererSourceSha,
    canonicalHwir = "NotRun", strictValidation = "Refused(HWI0301)",
    sourceRevision = "NotEstablished", sourceToRtl = "Unmapped",
    sdkClosureComplete = false, analyzerCoverage = "Incomplete",
    requestedMode = emissionReceipt.RequestedMode, effectiveMode = emissionReceipt.EffectiveMode,
    modeBinding = "ToolBridge request/profile pair verified; upstream Core request pre-observation binding remains NotEstablished",
    profileStatus = emissionReceipt.ProfileStatus, toolbridgeProfileSha256 = profileSha,
    mlirBytes = mlirBytes.LongLength, mlirSha256 = Sha(mlirBytes),
    rtlBytes = rtlBytes.LongLength, rtlSha256 = Sha(rtlBytes),
    oracleVectors = ushort.MaxValue + 1, exactSourceOracleMatchesRunAssembly = true,
    candidateGraphMatchesOracle = true
};
byte[] pinBytes = JsonSerializer.SerializeToUtf8Bytes(pins, new JsonSerializerOptions { WriteIndented = true });
WriteStable(Path.Combine(evidenceRoot, "input-pins.json"), pinBytes);
foreach (string variant in new[] { "positive", "mutant" })
{
    string variantRoot = Path.Combine(evidenceRoot, "verification-input-" + variant);
    Directory.CreateDirectory(variantRoot);
    WriteStable(Path.Combine(variantRoot, "candidate.sv"), variant == "positive" ? rtlBytes : rtlMutation);
    WriteStable(Path.Combine(variantRoot, "testbench.sv"), benchBytes);
    WriteStable(Path.Combine(variantRoot, "expected.hex"), expectedHex);
}
string verifierPath = Path.Combine(AppContext.BaseDirectory, "verify-rtl-bounded.sh");
if (!File.Exists(verifierPath))
    verifierPath = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory,
        "tests/CircuitWeave.CWINT06.8080GetHighRtl/verify-rtl-bounded.sh"));
Require(File.Exists(verifierPath), "bounded RTL verifier script is unavailable");
string emitterRtlPath = Path.Combine(candidateOutputDirectory, "candidate.sv");
string emitterReceiptPath = Path.Combine(candidateOutputDirectory, "toolbridge-candidate-receipt.json");
string emitterRtlSha = Sha(File.ReadAllBytes(emitterRtlPath));
string emitterReceiptSha = Sha(File.ReadAllBytes(emitterReceiptPath));
var verificationRows = new List<object>();
foreach (string variant in new[] { "positive", "mutant" })
{
    string variantRoot = Path.Combine(evidenceRoot, "verification-input-" + variant);
    string rtlSha = Sha(File.ReadAllBytes(Path.Combine(variantRoot, "candidate.sv")));
    string benchSha = Sha(benchBytes);
    string vectorsSha = Sha(expectedHex);
    string label = "gethigh-" + variant + "-r1";
    using Process process = new()
    {
        StartInfo = new ProcessStartInfo("/usr/bin/bash")
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false
        }
    };
    process.StartInfo.ArgumentList.Add(verifierPath);
    foreach (string arg in new[] { variant, rtlSha, benchSha, vectorsSha, emitterRtlSha, emitterReceiptSha, label })
        process.StartInfo.ArgumentList.Add(arg);
    Require(process.Start(), "could not start pinned bounded RTL verifier");
    Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
    Task<string> stderrTask = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    string stdout = await stdoutTask;
    string stderr = await stderrTask;
    byte[] stdoutBytes = Encoding.UTF8.GetBytes(stdout);
    byte[] stderrBytes = Encoding.UTF8.GetBytes(stderr);
    WriteStable(Path.Combine(evidenceRoot, $"rtl-verify-{variant}.stdout.log"), stdoutBytes);
    WriteStable(Path.Combine(evidenceRoot, $"rtl-verify-{variant}.stderr.log"), stderrBytes);
    bool expected = variant == "positive"
        ? process.ExitCode == 0 && stdout.Contains("PASS GETHIGH_RTL_BOUNDED vectors=65536", StringComparison.Ordinal)
        : process.ExitCode == 0 && stdout.Contains("EXPECTED_MUTATION_REFUSAL GETHIGH_RTL_BOUNDED", StringComparison.Ordinal);
    Require(expected, $"bounded RTL verification did not meet expected {variant} outcome (exit={process.ExitCode})");
    int iverilogExit = ExtractExit(stdout, "CW_IVERILOG_EXIT");
    int vvpExit = ExtractExit(stdout, "CW_VVP_EXIT");
    Require(iverilogExit == 0 && (variant == "positive" ? vvpExit == 0 : vvpExit != 0),
        $"unexpected pinned simulator tool exits for {variant}: iverilog={iverilogExit}, vvp={vvpExit}");
    verificationRows.Add(new
    {
        variant, expectedOutcome = variant == "positive" ? "PASS" : "ExpectedMutationRefusal",
        verifierExitCode = process.ExitCode, iverilogExitCode = iverilogExit, vvpExitCode = vvpExit,
        stdoutBytes = stdoutBytes.LongLength, stdoutSha256 = Sha(stdoutBytes),
        stderrBytes = stderrBytes.LongLength, stderrSha256 = Sha(stderrBytes),
        rtlBytes = File.ReadAllBytes(Path.Combine(variantRoot, "candidate.sv")).LongLength,
        rtlSha256 = rtlSha, testbenchBytes = benchBytes.LongLength, testbenchSha256 = benchSha,
        vectorsBytes = expectedHex.LongLength, vectorsSha256 = vectorsSha,
        emittedRtlSha256BeforeAndAfter = emitterRtlSha,
        emitterReceiptSha256BeforeAndAfter = emitterReceiptSha,
        cgroupCleanup = "PopulatedZeroAndRemoved"
    });
}
WriteStable(Path.Combine(evidenceRoot, "rtl-verification-receipt.json"),
    JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.8080-gethigh-bounded-rtl-verification/v1",
        qualification = "CandidateOnly", runId = RunId, runManifestSha256 = RunManifestSha,
        exactToolchain = new
        {
            host = "WSL2 Ubuntu 24.04 root; cgroup-v2 + bubblewrap network namespace",
            bwrapSha256 = "523da3e7399044be5163aee6f57a77a6bef7454376e28f0a0627920bae1b76b6",
            dashSha256 = "c626229526bb58ec2d0f585f3c3ae1412e6f973b4353385042d11c38d8426917",
            iverilogSha256 = "a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631",
            vvpSha256 = "e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d",
            timeoutSha256 = "f84e76ea4da1e0c4e92254bd0d7dccdabe2c8b3098e734f27997dae3ee5d8e02"
        },
        runs = verificationRows,
        lowererContractVersion = LowererContractVersion, lowererSourceSha256 = lowererSourceSha,
        mlirBytes = mlirBytes.LongLength, mlirSha256 = Sha(mlirBytes),
        rtlBytes = rtlBytes.LongLength, rtlSha256 = Sha(rtlBytes),
        emitterReceiptBytes = File.ReadAllBytes(emitterReceiptPath).LongLength,
        emitterReceiptSha256 = emitterReceiptSha,
        publicationRetention = "emitted positive RTL and ToolBridge receipt were independently SHA-checked before and after each run",
        scope = "exact emitted CandidateOnly RTL; sourceRevision NotEstablished; Source-to-RTL Unmapped"
    }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS GETHIGH-CANDIDATE-CREATION run={RunId} request={requestSha} symbol={binding.SelectedSymbolSha256} vectors=65536 candidate=CandidateOnly canonicalHWIR=NotRun strict=HWI0301 rtl={Sha(rtlBytes)}; output={candidateOutputDirectory}; evidence={evidenceRoot}");

static BigInteger Evaluate(HwDesign design, params BigInteger[] args)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> types = new(StringComparer.Ordinal);
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(inputs.Length == args.Length, "candidate graph has unexpected input count");
    for (int i = 0; i < inputs.Length; ++i)
    {
        values.Add(inputs[i].Name, args[i] & ((BigInteger.One << inputs[i].Type.Width) - 1));
        types.Add(inputs[i].Name, inputs[i].Type);
    }
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (acc, bit) => acc * 2 + (bit == '1' ? 1 : 0)));
                types.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode operation:
            {
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger bits = operation.Opcode switch
                {
                    "and" => operands[0] & operands[1],
                    "or" => operands[0] | operands[1],
                    "shl32_mask5" => operands[0] << (int)(operands[1] & 31),
                    "lshr32_mask5" => operands[0] >> (int)(operands[1] & 31),
                    "ashr32_mask5" => Signed(operands[0], types[operation.Operands[0]].Width) >>
                        (int)(operands[1] & 31),
                    "bitcast" or "trunc" or "zext" => operands[0],
                    _ => throw new InvalidOperationException("unexpected candidate opcode " + operation.Opcode)
                };
                values.Add(operation.Id, bits & ((BigInteger.One << operation.ResultType.Width) - 1));
                types.Add(operation.Id, operation.ResultType);
                break;
            }
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidOperationException("unexpected node in candidate graph");
        }
    }
    return values[module.Nodes.OfType<HwOutputDriveNode>().Single().Value];
}

static int ExtractExit(string text, string name)
{
    Match match = Regex.Match(text, $@"(?m)^{Regex.Escape(name)}=(\d+)$");
    Require(match.Success, "bounded verifier omitted tool exit marker " + name);
    return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
}

static BigInteger Signed(BigInteger bits, int width)
{
    BigInteger mask = (BigInteger.One << width) - 1;
    bits &= mask;
    return (bits & (BigInteger.One << (width - 1))) != BigInteger.Zero
        ? bits - (BigInteger.One << width) : bits;
}
