using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Require(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

if (args.Length != 2) throw new ArgumentException("usage: <exact-run-directory> <new-output-directory>");
const string RunId = "20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd";
const string RunManifestSha = "19d09bbf1592274fc1a69d4410250bb78da276c4e6ea41c4cab0011cbeb9d8ef";
const string CaptureSha = "dc820474119cbdd30100e22e57b596bff3ac4dc94ade7d57ac7e31b2f03c8e3a";
const string GetLowPinsSha = "e7352dd1ff84499dd5d98b0a0ac6fd7afa4fca2aa502a228ada526b012ebbcec";
const string ExactSelector = "emu8080.Core.Utils.GetValue(System.Byte,System.Byte):System.UInt16";
const string MethodSignature = "GetValue(System.Byte,System.Byte):System.UInt16";
string runRoot = Path.GetFullPath(args[0]);
string outputRoot = Path.GetFullPath(args[1]);
Require(Path.GetFileName(runRoot) == RunId, "only the pinned fresh capture is accepted");
Require(!Directory.Exists(outputRoot) && !File.Exists(outputRoot), "refusing to overwrite output root");

byte[] manifestBytes = File.ReadAllBytes(Path.Combine(runRoot, "run-manifest.json"));
Require(Sha(manifestBytes) == RunManifestSha, "run manifest SHA differs");
using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
JsonElement manifest = manifestDoc.RootElement;
Require(manifest.GetProperty("runId").GetString() == RunId &&
        manifest.GetProperty("cscInputs").GetProperty("sha256").GetString() == CaptureSha,
    "manifest does not bind the expected exact Csc capture");
byte[] captureBytes = File.ReadAllBytes(Path.Combine(runRoot, "csc-inputs", "csc-input-capture.json"));
Require(Sha(captureBytes) == CaptureSha, "Csc input capture SHA differs");
using JsonDocument captureDoc = JsonDocument.Parse(captureBytes);
JsonElement capture = captureDoc.RootElement;
Require(capture.GetProperty("configuration").GetString() == "Release" &&
        capture.GetProperty("targetFramework").GetString() == "net11.0" &&
        capture.GetProperty("languageVersion").GetString() == "15.0" &&
        capture.GetProperty("outputType").GetString() == "Library",
    "unexpected Csc compilation profile");

static List<(string Path, byte[] Bytes, string Sha256)> ReadRows(JsonElement rows, string root)
{
    var list = new List<(string, byte[], string)>();
    string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    foreach (JsonElement row in rows.EnumerateArray())
    {
        string rel = row.GetProperty("Path").GetString() ?? throw new InvalidDataException("null input path");
        string[] pieces = rel.Replace('\\', '/').Split('/', StringSplitOptions.None);
        Require(rel.Length is > 0 and <= 4096 && !Path.IsPathRooted(rel) &&
                pieces.All(p => p.Length > 0 && p is not ("." or "..") && !p.Contains(':')),
            "captured input has unsafe path");
        string full = Path.GetFullPath(Path.Combine(fullRoot, Path.Combine(pieces)));
        Require(full.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
            "captured input escaped the run root");
        byte[] bytes = File.ReadAllBytes(full);
        string sha = Sha(bytes);
        Require(bytes.LongLength == row.GetProperty("bytes").GetInt64() &&
                sha == row.GetProperty("Sha256").GetString(), "captured input pin mismatch: " + rel);
        list.Add((rel, bytes, sha));
    }
    return list;
}

var sourceRows = ReadRows(capture.GetProperty("sourceInputs"), Path.Combine(runRoot, "csc-inputs"));
var referenceRows = ReadRows(capture.GetProperty("metadataReferences"), Path.Combine(runRoot, "csc-inputs"));
byte[] utilsBytes = sourceRows.Single(r => r.Path == "Utils.cs").Bytes;
string[] defines = capture.GetProperty("defines").EnumerateArray().Select(e => e.GetString()!)
    .Order(StringComparer.Ordinal).ToArray();
string sdkVersion = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(runRoot, "sdk-project-capture.json")))
    .RootElement.GetProperty("sdkVersion").GetString()!;
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity(sdkVersion, "15.0", "hwp-scalar-v1", "circt", roslynVersion);
var inputs = new PinnedRoslynCandidateInputs("Utils.cs", "emu8080.Core", sourceRows, referenceRows,
    defines, configuration: "Release", targetFramework: "net11.0",
    projectSha256: capture.GetProperty("projectSha256").GetString(),
    captureCoverage: "ProjectEvaluated", compileItemMode: "SdkDefaults",
    nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: "15.0", outputType: "Library");

CSharpCompilation compilation = (CSharpCompilation)typeof(PinnedRoslynCandidateInputs)
    .GetMethod("Compile", BindingFlags.Instance | BindingFlags.NonPublic)!
    .Invoke(inputs, [CancellationToken.None])!;
IMethodSymbol[] selected = compilation.GetTypeByMetadataName("emu8080.Core.Utils")!
    .GetMembers("GetValue").OfType<IMethodSymbol>().Where(m =>
        m.Parameters.Select(p => p.Type.SpecialType).SequenceEqual(
            [SpecialType.System_Byte, SpecialType.System_Byte]) &&
        m.ReturnType.SpecialType == SpecialType.System_UInt16 &&
        m.DeclaringSyntaxReferences.Length == 1).ToArray();
Require(selected.Length == 1, "exact owned GetValue overload did not resolve uniquely");
HardwareBindingSource source = inputs.DescribeSource("urn:circuitweave:candidate-run:" + RunId,
    "NotEstablished", "emu8080.Core.Utils", "GetValue",
    ["System.Byte", "System.Byte"], "System.UInt16");

byte[] oldPinsBytes = File.ReadAllBytes(Path.Combine(
    Path.GetDirectoryName(Path.GetDirectoryName(runRoot))!,
    "candidate-outputs", "20261210-8080-getlow-toolbridge-v2",
    RunId + "-prototype-r1", "input-pins.json"));
// The GetLow sidecar is used only to carry forward the exact project snapshot identity from this same run.
Require(Sha(oldPinsBytes) == GetLowPinsSha, "same-run source snapshot sidecar SHA differs");
using JsonDocument oldPinsDoc = JsonDocument.Parse(oldPinsBytes);
JsonElement oldPins = oldPinsDoc.RootElement;
string sourceSnapshotSha = oldPins.GetProperty("sourceSnapshotSha256").GetString()!;
Require(oldPins.GetProperty("runId").GetString() == RunId &&
        oldPins.GetProperty("runManifestSha256").GetString() == RunManifestSha &&
        oldPins.GetProperty("sourceFileSha256").GetString() == Sha(utilsBytes),
    "same-run snapshot linkage does not match exact Utils.cs bytes");
string selectedSymbolSha = PrototypeCandidateBindingV2Codec.ComputeSelectedSymbolSha256(
    source.Path, source.Type, MethodSignature, Sha(utilsBytes));
string runnerSha = Sha(File.ReadAllBytes(Assembly.GetExecutingAssembly().Location));
string repoRoot = FindRepositoryRoot(runRoot);
string lowererPath = Path.Combine(repoRoot, "src", "CircuitWeave.Backend.Circt",
    "PrototypeScalarCandidateMlirLowerer.cs");
string lowererSourceSha = Sha(File.ReadAllBytes(lowererPath));

// This explicit local intent is the request for this CandidateOnly runner. It is not a
// pre-observation Core producer request or evidence of producer mode negotiation.
var intent = new
{
    schema = "circuitweave.8080-prototype-method-intent/v1",
    requestedMode = "Prototype",
    runId = RunId,
    runManifestSha256 = RunManifestSha,
    cscCaptureSha256 = CaptureSha,
    sourceSnapshotSha256 = sourceSnapshotSha,
    sourcePath = source.Path,
    sourceFileSha256 = Sha(utilsBytes),
    declaringType = source.Type,
    methodSignature = MethodSignature,
    selectedSymbolSha256 = selectedSymbolSha,
    sourceInputs = sourceRows.Select(r => new { r.Path, bytes = r.Bytes.LongLength, sha256 = r.Sha256 }).ToArray(),
    metadataReferences = referenceRows.Select(r => new { r.Path, bytes = r.Bytes.LongLength, sha256 = r.Sha256 }).ToArray(),
    compilerProfile = new { sdkVersion, targetFramework = "net11.0", languageVersion = "15.0", roslynVersion },
    producer = new { identity = "CircuitWeave.CWINT06.8080GetValueRtl/v1", assemblySha256 = runnerSha },
    lowerer = new { contract = PrototypeScalarCandidateMlirLowerer.ContractVersion, sourceSha256 = lowererSourceSha },
    provenance = new { sourceRevision = "NotEstablished", canonicalHwir = "NotRun", coreProducerModeBinding = "NotEstablished" }
};
byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(intent, new JsonSerializerOptions { WriteIndented = true });
string requestSha = Sha(requestBytes);
HardwareBindingEntry binding = new()
{
    BindingId = "candidate-8080-GetValue",
    Source = source,
    Hardware = new HardwareBindingHardware
    {
        Kind = "combinational", SemanticId = "8080-GetValue", ModuleName = "candidate_8080_getvalue",
        ResultWidth = 16, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
    },
    Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
};
PrototypeRoslynCandidateResult result = new BoundedRoslynHardwareFrontend(inputs)
    .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, ExactSelector), binding);
Require(result.Status == "CandidateOnly" && result.SourceRevision == "NotEstablished" &&
        result.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        result.Extraction.CandidateDesign is not null,
    "GetValue Prototype extraction refused: " +
    string.Join(" | ", result.Diagnostics.Select(d => d.Code + ":" + d.Message)));
PrototypeCandidateBindingV2 bound = PrototypeCandidateBindingFactoryV2.Create(result,
    sourceSnapshotSha, requestSha, "CircuitWeave.CWINT06.8080GetValueRtl/v1", utilsBytes);
Require(bound.SelectedSymbolSha256 == selectedSymbolSha && bound.RequestSha256 == requestSha &&
        bound.MethodSignature == MethodSignature && bound.CanonicalHwirStatus == "NotRun",
    "CandidateOnly binding failed exact source/request/symbol join");
Console.WriteLine("CANDIDATE_GRAPH " + string.Join(" | ", result.Extraction.CandidateDesign!.Modules.Single().Nodes.Select(n =>
    n is HwOperationNode o ? $"{o.Id}:{o.Opcode}:({string.Join(',', o.Operands)})->i{o.ResultType.Width}/signed={o.ResultType.Signedness}" :
    n is HwConstantNode c ? $"{c.Id}:const:{c.BitPattern}:i{c.Type.Width}/signed={c.Type.Signedness}" :
    n is HwOutputDriveNode d ? $"{d.Id}:drive:{d.Value}->{d.OutputPort}" : n.GetType().Name)));
HwPrototypeValidationResult prototype = new FailClosedHardwareIrValidator()
    .ValidatePrototypeCandidate(result.Extraction.CandidateDesign!);
Require(prototype.Accepted && prototype.Validated is not null, "candidate failed Prototype revalidation");
HwPrototypeValidatedDesign validated = prototype.Validated!;
PrototypeCandidateHandoffV2 handoff = PrototypeCandidateHandoffV2Codec.Create(validated, bound);
byte[] handoffBytes = PrototypeCandidateHandoffV2Codec.Serialize(handoff);
var parsedHandoff = PrototypeCandidateHandoffV2Codec.Deserialize(handoffBytes);
Require(parsedHandoff.Binding == bound && parsedHandoff.Candidate.Status == "CandidateOnly",
    "method-specific CandidateOnly handoff failed byte round-trip");
var strict = new FailClosedHardwareIrValidator().Validate(parsedHandoff.Candidate.Design);
Require(!strict.Accepted && strict.Diagnostics.Any(d => d.Code == "HWI0301"),
    "candidate unexpectedly passed strict canonical HWIR validation");
var lowerer = new PrototypeScalarCandidateMlirLowerer();
Require(PrototypeScalarCandidateMlirLowerer.ContractVersion == "cw-prototype-scalar-mlir/v2",
    "multi-input/opcode lowerer contract must not reuse v1 producer identity");
PrototypeScalarMlirCandidateV1 lowered = lowerer.LowerToMlir(parsedHandoff.Candidate,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>(StringComparer.Ordinal)));
byte[] mlirBytes = Encoding.UTF8.GetBytes(lowered.Module.Text);
Console.WriteLine("GETVALUE_MLIR\n" + lowered.Module.Text);
Require(lowered.Status == "CandidateOnly" && lowered.SourceRevision == "NotEstablished" &&
        lowered.CandidateDesignDigest == parsedHandoff.Candidate.CandidateDesignDigest &&
        lowered.Module.Text.Contains("in %hi : i8, in %lo : i8, out result : i16", StringComparison.Ordinal) &&
        lowered.Module.Text.Contains("comb.extract %n0003 from 0 : (i32) -> i5", StringComparison.Ordinal) &&
        lowered.Module.Text.Contains("comb.shl bin %n0000, %n0005_amount : i32", StringComparison.Ordinal) &&
        lowered.Module.Text.Contains("comb.or bin %n0005, %n0007 : i32", StringComparison.Ordinal),
    "two-input GetValue MLIR does not preserve ordered byte ports and masked shift/OR semantics");

// Rejoin GetLow through the new lowerer contract and require the exact historical
// MLIR bytes from this same fresh run; one-input lowering must remain byte-identical.
var lowPair = PrototypeCandidateHandoffV2Codec.Deserialize(
    File.ReadAllBytes(Path.Combine(runRoot, "candidate-handoff.json")));
PrototypeScalarMlirCandidateV1 lowLowered = lowerer.LowerToMlir(lowPair.Candidate,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>(StringComparer.Ordinal)));
string lowArtifactDirectory = Path.Combine(Directory.GetParent(Directory.GetParent(runRoot)!.FullName)!.FullName,
    "candidate-outputs", "20261210-8080-getlow-toolbridge-v2", RunId + "-prototype-r1");
byte[] expectedLowMlir = File.ReadAllBytes(Path.Combine(lowArtifactDirectory, "design.mlir"));
byte[] newLowMlir = Encoding.UTF8.GetBytes(lowLowered.Module.Text);
using JsonDocument oldGetLowEvidence = JsonDocument.Parse(File.ReadAllBytes(
    Path.Combine(lowArtifactDirectory, "candidateonly-run-evidence.json")));
string expectedLowSha = oldGetLowEvidence.RootElement.GetProperty("emission").GetProperty("mlirSha256").GetString()!;
Require(newLowMlir.AsSpan().SequenceEqual(expectedLowMlir) &&
        Sha(newLowMlir) == expectedLowSha && expectedLowMlir.Length == 517,
    "v2 lowerer changed the exact prior single-input GetLow MLIR bytes");

HwModule getValueModule = parsedHandoff.Candidate.Design.Modules.Single();
HwDesign deadInputDesign = parsedHandoff.Candidate.Design with
{
    Modules = [getValueModule with
    {
        Ports = getValueModule.Ports.Append(new HwPortContract(
            "unused", HwPortDirection.Input, new HwBitVectorType(8))).ToArray()
    }]
};
HwPrototypeValidationResult deadInput = new FailClosedHardwareIrValidator()
    .ValidatePrototypeCandidate(deadInputDesign);
if (deadInput.Accepted && deadInput.Validated is { } deadValidated)
{
    bool deadInputRefused = false;
    try { _ = lowerer.LowerToMlir(deadValidated, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())); }
    catch (CirctScalarCandidateException e) when (e.Code == "HWC0703") { deadInputRefused = true; }
    Require(deadInputRefused, "lowerer accepted a disconnected additional input port");
}
else
    Require(deadInput.Diagnostics.Count > 0, "prototype validator did not explain disconnected input refusal");
HwDesign unsupportedOpcodeDesign = parsedHandoff.Candidate.Design with
{
    Modules = [getValueModule with
    {
        Nodes = getValueModule.Nodes.Select(node => node is HwOperationNode { Opcode: "or" } operation
            ? operation with { Opcode = "xor" }
            : node).ToArray()
    }]
};
HwPrototypeValidationResult unsupported = new FailClosedHardwareIrValidator()
    .ValidatePrototypeCandidate(unsupportedOpcodeDesign);
if (unsupported.Accepted && unsupported.Validated is { } unsupportedValidated)
{
    bool unsupportedRefused = false;
    try { _ = lowerer.LowerToMlir(unsupportedValidated, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())); }
    catch (CirctScalarCandidateException e) when (e.Code == "HWC0704") { unsupportedRefused = true; }
    Require(unsupportedRefused, "lowerer accepted an unimplemented multi-input opcode mutation");
}
else
    Require(unsupported.Diagnostics.Count > 0, "prototype validator did not explain opcode mutation refusal");

static void RequireLowererRefusal(HwDesign design, string expectedCode, string label,
    PrototypeScalarCandidateMlirLowerer lowerer)
{
    HwPrototypeValidationResult validation = new FailClosedHardwareIrValidator()
        .ValidatePrototypeCandidate(design);
    if (!validation.Accepted || validation.Validated is null)
    {
        Require(validation.Diagnostics.Count > 0, label + " was refused without a diagnostic");
        return;
    }
    bool refused = false;
    try
    {
        _ = lowerer.LowerToMlir(validation.Validated,
            new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
    }
    catch (CirctScalarCandidateException error) when (error.Code == expectedCode)
    {
        refused = true;
    }
    Require(refused, label + " was not rejected by the lowerer as expected");
}

HwDesign malformedShiftArity = parsedHandoff.Candidate.Design with
{
    Modules = [getValueModule with
    {
        Nodes = getValueModule.Nodes.Select(node => node is HwOperationNode { Opcode: "shl32_mask5" } operation
            ? operation with { Operands = operation.Operands.Take(1).ToArray() }
            : node).ToArray()
    }]
};
RequireLowererRefusal(malformedShiftArity, "HWC0704", "one-operand 32-bit shift", lowerer);

HwDesign malformedShiftWidth = parsedHandoff.Candidate.Design with
{
    Modules = [getValueModule with
    {
        Nodes = getValueModule.Nodes.Select(node => node is HwOperationNode { Opcode: "shl32_mask5" } operation
            ? operation with { ResultType = new HwBitVectorType(31) }
            : node).ToArray()
    }]
};
RequireLowererRefusal(malformedShiftWidth, "HWC0704", "31-bit masked shift", lowerer);

HwDesign mismatchedOrTypes = parsedHandoff.Candidate.Design with
{
    Modules = [getValueModule with
    {
        Nodes = getValueModule.Nodes.Select(node => node is HwOperationNode { Id: "n0008", Opcode: "bitcast" } operation
            ? operation with { ResultType = new HwBitVectorType(32, HwSignedness.Unsigned) }
            : node).ToArray()
    }]
};
RequireLowererRefusal(mismatchedOrTypes, "HWC0704", "or with mismatched signed input types", lowerer);

byte[] buildReceiptBytes = File.ReadAllBytes(Path.Combine(runRoot, "8080-build-receipt.json"));
Require(Sha(buildReceiptBytes) == manifest.GetProperty("buildReceipt").GetProperty("sha256").GetString(),
    "build receipt differs from exact run manifest");
using JsonDocument buildReceipt = JsonDocument.Parse(buildReceiptBytes);
byte[] builtAssembly = File.ReadAllBytes(Path.Combine(runRoot, "emu8080.Core.dll"));
Require(Sha(builtAssembly) == buildReceipt.RootElement.GetProperty("assemblySha256").GetString() &&
        builtAssembly.LongLength == buildReceipt.RootElement.GetProperty("assemblyBytes").GetInt64(),
    "isolated run assembly differs from its build receipt");
Assembly capturedAssembly = Assembly.Load(builtAssembly);
Func<byte, byte, ushort> sourceOracle = await CompileOracle(sourceRows, referenceRows, defines);
Func<byte, byte, ushort> built = capturedAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(m => m.Name == "GetValue" && m.GetParameters() is
        [{ ParameterType: var p0 }, { ParameterType: var p1 }] && p0 == typeof(byte) && p1 == typeof(byte))
    .CreateDelegate<Func<byte, byte, ushort>>();

byte[] expectedBytes = new byte[65536 * 2];
for (int hi = 0; hi < 256; hi++)
for (int lo = 0; lo < 256; lo++)
{
    byte h = (byte)hi, l = (byte)lo;
    ushort expected = sourceOracle(h, l);
    Require(built(h, l) == expected, $"run assembly differs from source oracle at {h:x2},{l:x2}");
    ushort graph = checked((ushort)Evaluate(parsedHandoff.Candidate.Design, h, l));
    Require(graph == expected, $"Candidate graph differs at {h:x2},{l:x2}");
    int index = (hi << 8) | lo;
    expectedBytes[index * 2] = (byte)(expected >> 8);
    expectedBytes[index * 2 + 1] = (byte)expected;
}
string expectedHex = string.Join('\n', Enumerable.Range(0, 65536).Select(i =>
    $"{expectedBytes[i * 2]:x2}{expectedBytes[i * 2 + 1]:x2}")) + "\n";
byte[] expectedMem = Encoding.ASCII.GetBytes(expectedHex);
const string testbench = "module cw_getvalue_tb; reg [7:0] hi; reg [7:0] lo; wire [15:0] result; reg [15:0] expected [0:65535]; integer i; integer j; integer k; candidate_8080_getvalue dut(hi,lo,result); initial begin $readmemh(\"/input/expected.mem\",expected); k=0; for(i=0;i<256;i=i+1) begin for(j=0;j<256;j=j+1) begin hi=i; lo=j; #1; if(result !== expected[k]) $fatal(1,\"mismatch hi=%0d lo=%0d got=%0d expected=%0d\",i,j,result,expected[k]); k=k+1; end end $display(\"CW_RTL_PASS vectors=65536\"); $finish; end endmodule\n";
byte[] testbenchBytes = Encoding.UTF8.GetBytes(testbench);

Directory.CreateDirectory(outputRoot);
string inputRoot = Path.Combine(outputRoot, "input");
Directory.CreateDirectory(inputRoot);
File.WriteAllBytes(Path.Combine(inputRoot, "request.json"), requestBytes);
File.WriteAllBytes(Path.Combine(inputRoot, "candidate-handoff.json"), handoffBytes);
File.WriteAllBytes(Path.Combine(inputRoot, "prototype-candidate-hwir.bin"),
    Convert.FromBase64String(handoff.CandidatePayloadBase64));
File.WriteAllBytes(Path.Combine(inputRoot, "design.mlir"), mlirBytes);
File.WriteAllBytes(Path.Combine(inputRoot, "expected.mem"), expectedMem);
File.WriteAllBytes(Path.Combine(inputRoot, "testbench.sv"), testbenchBytes);
File.WriteAllBytes(Path.Combine(inputRoot, "oracle.vectors"), expectedBytes);
File.WriteAllBytes(Path.Combine(inputRoot, "input-pins.json"), JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.8080-getvalue-prototype-rtl-input-pins/v1",
    qualification = "CandidateOnly", runId = RunId, runManifestSha256 = RunManifestSha,
    cscCaptureSha256 = CaptureSha, sourceSnapshotSha256 = sourceSnapshotSha,
    requestSha256 = requestSha, sourceFileSha256 = bound.SourceFileSha256,
    selectedSymbolSha256 = bound.SelectedSymbolSha256, roslynSymbolSha256 = bound.RoslynSymbolSha256,
    candidateDesignDigest = parsedHandoff.Candidate.CandidateDesignDigest,
    candidateHandoffSha256 = Sha(handoffBytes), candidateHandoffBytes = handoffBytes.LongLength,
    candidateHwirPayloadSha256 = Sha(Convert.FromBase64String(handoff.CandidatePayloadBase64)),
    methodSignature = MethodSignature, requestedMode = "Prototype",
    producerEffectiveMode = "NotEstablished", toolBridgeRequestedMode = "Prototype",
    toolBridgeEffectiveMode = "MustMatchPrototype", sourceRevision = "NotEstablished",
    canonicalHwir = "NotRun", strictValidation = "Refused(HWI0301)", sourceToRtl = "Unmapped",
    mlirSha256 = Sha(mlirBytes), mlirBytes = mlirBytes.LongLength,
    expectedVectorSha256 = Sha(expectedBytes), expectedVectorBytes = expectedBytes.LongLength,
    expectedMemSha256 = Sha(expectedMem), expectedMemBytes = expectedMem.LongLength,
    testbenchSha256 = Sha(testbenchBytes), testbenchBytes = testbenchBytes.LongLength,
    exhaustiveVectors = 65536, sourceOracleComparedToRunAssembly = true,
    candidateGraphComparedToSourceOracle = true,
    lowererContract = PrototypeScalarCandidateMlirLowerer.ContractVersion,
    lowererSourceSha256 = lowererSourceSha
}, new JsonSerializerOptions { WriteIndented = true }));

Console.WriteLine($"PASS GetValue CandidateOnly exact extraction; capture={CaptureSha}; request={requestSha}; symbol={bound.SelectedSymbolSha256}; candidate={parsedHandoff.Candidate.CandidateDesignDigest}; strict=Refused(HWI0301); graph+source oracle+run assembly=65536; MLIR={Sha(mlirBytes)}; output={inputRoot}");

static async Task<Func<byte, byte, ushort>> CompileOracle(
    List<(string Path, byte[] Bytes, string Sha256)> sources,
    List<(string Path, byte[] Bytes, string Sha256)> refs, string[] defines)
{
    var trees = sources.Select(row => CSharpSyntaxTree.ParseText(
        PinnedRoslynCandidateInputs.DecodeUtf8Source(row.Bytes),
        new CSharpParseOptions(LanguageVersion.CSharp15, preprocessorSymbols: defines), row.Path));
    CSharpCompilation oracle = CSharpCompilation.Create("GetValueExactSourceOracle", trees,
        refs.Select(row => MetadataReference.CreateFromImage(row.Bytes)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    var emitted = oracle.Emit(image);
    Require(emitted.Success, "exact-source oracle compilation failed: " +
        string.Join(" | ", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    Assembly asm = Assembly.Load(image.ToArray());
    return asm.GetType("emu8080.Core.Utils")!.GetMethods().Single(m => m.Name == "GetValue" &&
        m.GetParameters() is [{ ParameterType: var a }, { ParameterType: var b }] &&
        a == typeof(byte) && b == typeof(byte)).CreateDelegate<Func<byte, byte, ushort>>();
}

static string FindRepositoryRoot(string start)
{
    DirectoryInfo? current = new(Path.GetFullPath(start));
    while (current is not null)
    {
        if (File.Exists(Path.Combine(current.FullName, "src", "CircuitWeave.Backend.Circt",
                "PrototypeScalarCandidateMlirLowerer.cs")))
            return current.FullName;
        current = current.Parent;
    }
    throw new DirectoryNotFoundException("repository root containing the pinned scalar lowerer was not found");
}

static BigInteger Evaluate(HwDesign design, params BigInteger[] args)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> types = new(StringComparer.Ordinal);
    HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
    Require(inputs.Length == args.Length, "candidate graph arity mismatch");
    for (int i = 0; i < inputs.Length; ++i)
    {
        values.Add(inputs[i].Name, args[i] & ((BigInteger.One << inputs[i].Type.Width) - 1));
        types.Add(inputs[i].Name, inputs[i].Type);
    }
    static BigInteger Signed(BigInteger bits, int width)
    {
        BigInteger mask = (BigInteger.One << width) - 1;
        bits &= mask;
        return (bits & (BigInteger.One << (width - 1))) != BigInteger.Zero
            ? bits - (BigInteger.One << width) : bits;
    }
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (a, bit) => a * 2 + (bit == '1' ? 1 : 0)));
                types.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode op:
            {
                BigInteger[] operands = op.Operands.Select(id => values[id]).ToArray();
                BigInteger bits = op.Opcode switch
                {
                    "and" => operands[0] & operands[1],
                    "or" => operands[0] | operands[1],
                    "shl32_mask5" => operands[0] << (int)(operands[1] & 31),
                    "lshr32_mask5" => operands[0] >> (int)(operands[1] & 31),
                    "ashr32_mask5" => Signed(operands[0], types[op.Operands[0]].Width) >> (int)(operands[1] & 31),
                    "zext" => operands[0],
                    "trunc" => operands[0],
                    "bitcast" => operands[0],
                    _ => throw new InvalidDataException("unsupported candidate opcode: " + op.Opcode)
                };
                bits &= (BigInteger.One << op.ResultType.Width) - 1;
                values.Add(op.Id, bits);
                types.Add(op.Id, op.ResultType);
                break;
            }
            case HwOutputDriveNode output:
                return values[output.Value];
            default:
                throw new InvalidDataException("unsupported node in scalar candidate: " + node.GetType().Name);
        }
    }
    throw new InvalidDataException("candidate graph has no output drive");
}
