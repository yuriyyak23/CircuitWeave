using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Require(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
static string Sha(ReadOnlySpan<byte> b) => Convert.ToHexStringLower(SHA256.HashData(b));
if (args.Length != 1) throw new ArgumentException("Pass the retained r3 run directory explicitly.");
string runRoot = Path.GetFullPath(args[0]);
string runId = Path.GetFileName(runRoot);
Require(runId == "20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f", "Unexpected pinned r3 run.");
string repo = Directory.GetParent(AppContext.BaseDirectory)!.FullName;
while (!File.Exists(Path.Combine(repo, "global.json"))) repo = Directory.GetParent(repo)?.FullName ?? throw new DirectoryNotFoundException();
byte[] manifestBytes = File.ReadAllBytes(Path.Combine(runRoot, "run-manifest.json"));
Require(Sha(manifestBytes) == "1d1ca9b9c9bb03e40e9012c9c4bcbbdf1b6969b755a6a43a661137f0c3fb16ac", "r3 manifest pin mismatch.");
using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
JsonElement manifest = manifestDoc.RootElement;
Require(manifest.GetProperty("runId").GetString() == runId, "Manifest run ID mismatch.");
string capturePath = Path.Combine(runRoot, "csc-inputs", "csc-input-capture.json");
byte[] captureBytes = File.ReadAllBytes(capturePath);
Require(Sha(captureBytes) == "0c23620c228834b307968ac4c2d717c8d235ea0a9fefc6387c8635e38fb4eb7e" &&
    Sha(captureBytes) == manifest.GetProperty("cscInputs").GetProperty("sha256").GetString(), "r3 Csc capture pin mismatch.");
using JsonDocument capDoc = JsonDocument.Parse(captureBytes);
JsonElement cap = capDoc.RootElement;
JsonElement sdkRef = manifest.GetProperty("sdkProjectCapture");
byte[] sdkCaptureBytes = File.ReadAllBytes(Path.Combine(runRoot, sdkRef.GetProperty("path").GetString()!));
Require(sdkCaptureBytes.Length == sdkRef.GetProperty("bytes").GetInt32() && Sha(sdkCaptureBytes) == "5bf0611945e290d12cb63179ba2be313f896f38e1166d5d3397b71718e2a19ae" && Sha(sdkCaptureBytes) == sdkRef.GetProperty("sha256").GetString(), "SDK project capture byte pin mismatch.");
using JsonDocument sdkCaptureDoc = JsonDocument.Parse(sdkCaptureBytes);
Require(sdkCaptureDoc.RootElement.GetProperty("sdkVersion").GetString() == "11.0.101", "Unexpected SDK version in run-pinned SDK project capture.");
Require(cap.GetProperty("sourceInputs").GetArrayLength() == 9 && cap.GetProperty("metadataReferences").GetArrayLength() == 176,
    "Expected exactly 9 captured source rows and 176 reference rows.");
Require(cap.GetProperty("nullable").GetString() == "disabled-by-absence-of-nullable-option" && cap.GetProperty("implicitUsings").GetString() == "disabled-by-absence-of-GlobalUsings.g.cs", "Unexpected captured nullable/implicit-using profile.");
string captureRoot = Path.Combine(runRoot, "csc-inputs");
byte[] currentResultBytes = File.ReadAllBytes(Path.Combine(runRoot, "roslyn-result.json"));
Require(Sha(currentResultBytes) == manifest.GetProperty("roslynResult").GetProperty("sha256").GetString(), "r3 Roslyn result pin mismatch.");
using JsonDocument currentResultDoc = JsonDocument.Parse(currentResultBytes);
string currentSelectedSymbol = currentResultDoc.RootElement.GetProperty("prototypeBinding").GetProperty("MethodSignature").GetString()!;
Require(currentSelectedSymbol == "GetValue(System.Byte,System.Byte):System.UInt16", "Unexpected selected symbol in current r3 run.");
byte[] currentRequestBytes = File.ReadAllBytes(Path.Combine(runRoot, "roslyn-request.json"));
string currentRequestSha = Sha(currentRequestBytes);
Require(currentRequestSha == currentResultDoc.RootElement.GetProperty("requestSha256").GetString(), "r3 request/result SHA join mismatch.");
byte[] ReadPinned(string relative, int length, string digest)
{
    if (Path.IsPathRooted(relative) || relative.Contains('\\') || relative.Split('/').Any(s => s is "" or "." or ".."))
        throw new InvalidDataException("Unsafe captured path: " + relative);
    string path = Path.GetFullPath(Path.Combine(captureRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
    if (!path.StartsWith(Path.GetFullPath(captureRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Captured path escaped root.");
    byte[] bytes = File.ReadAllBytes(path);
    Require(bytes.Length == length && Sha(bytes) == digest, "Captured byte pin mismatch: " + relative);
    return bytes;
}
var sourceRows = cap.GetProperty("sourceInputs").EnumerateArray().Select(row =>
    (Path: row.GetProperty("Path").GetString()!, Bytes: ReadPinned(row.GetProperty("Path").GetString()!, row.GetProperty("bytes").GetInt32(), row.GetProperty("Sha256").GetString()!), Sha256: row.GetProperty("Sha256").GetString()!)).ToArray();
var referenceRows = cap.GetProperty("metadataReferences").EnumerateArray().Select(row =>
    (Path: row.GetProperty("Path").GetString()!, Bytes: ReadPinned(row.GetProperty("Path").GetString()!, row.GetProperty("bytes").GetInt32(), row.GetProperty("Sha256").GetString()!), Sha256: row.GetProperty("Sha256").GetString()!)).ToArray();
byte[] utils = sourceRows.Single(r => r.Path == "Utils.cs").Bytes;
Require(utils.Length == 2501 && Sha(utils) == "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6", "Utils.cs pin mismatch.");
string sourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(utils);
string[] defines = cap.GetProperty("defines").EnumerateArray().Select(x => x.GetString()!).Order(StringComparer.Ordinal).ToArray();
const string method = "GetHigh";
const string selector = "emu8080.Core.Utils.GetHigh(System.Int32):System.Byte";
string toolchainSdk = "11.0.101";
string language = cap.GetProperty("languageVersion").GetString()!;
Require(language == "15.0" && cap.GetProperty("targetFramework").GetString() == "net11.0" && cap.GetProperty("configuration").GetString() == "Release", "Unexpected captured Csc profile.");
var toolchain = new HwToolchainIdentity(toolchainSdk, language, "hwp-scalar-v1", "circt", typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
string assembly = "emu8080.Core";
var inputs = new PinnedRoslynCandidateInputs("Utils.cs", assembly, sourceRows, referenceRows, defines,
    configuration: "Release", targetFramework: "net11.0", projectSha256: cap.GetProperty("projectSha256").GetString(),
    captureCoverage: "ProjectEvaluated", compileItemMode: cap.GetProperty("compileItemMode").GetString(),
    nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: language, outputType: "Library");
HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
Require(request.SourcePaths.Count == 9 && request.MetadataOnlyReferences.Count == 176 &&
    request.OwnedBodyReferences.SequenceEqual([selector]) && request.RootSelectors.SequenceEqual([selector]),
    "Local typed intent did not retain all compiler companions and exact selector.");
string requestBytes = JsonSerializer.Serialize(request);
string requestSha = Sha(Encoding.UTF8.GetBytes(requestBytes));
byte[] mutatedUtils = (byte[])utils.Clone();
mutatedUtils[mutatedUtils.Length - 1] ^= 0x01;
Require(Sha(mutatedUtils) != sourceRows.Single(r => r.Path == "Utils.cs").Sha256, "Mutated source did not fail its captured byte pin.");
var sourcePinMutation = sourceRows.Select(r => r.Path == "Utils.cs" ? (r.Path, mutatedUtils, r.Sha256) : r).ToArray();
bool mutatedSourceRefused;
try { _ = new PinnedRoslynCandidateInputs("Utils.cs", assembly, sourcePinMutation, referenceRows, defines, configuration: "Release", targetFramework: "net11.0", projectSha256: cap.GetProperty("projectSha256").GetString(), captureCoverage: "ProjectEvaluated", compileItemMode: cap.GetProperty("compileItemMode").GetString(), nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: language, outputType: "Library"); mutatedSourceRefused = false; }
catch (ArgumentException) { mutatedSourceRefused = true; }
Require(mutatedSourceRefused, "Pinned inputs accepted mutated source bytes with the old SHA.");
string digestMutation = request.SourceInputsDigest!;
HardwareSourceRequest staleRequest = request with { SourceInputsDigest = new string(digestMutation[0] == '0' ? '1' : '0', 1) + digestMutation[1..] };
var staleResult = new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(staleRequest, Binding(inputs));
Require(staleResult.Status == "Refused", "Stale local request digest was not refused.");
byte[] changedReference = (byte[])referenceRows[0].Bytes.Clone();
changedReference[0] ^= 0x01;
Require(Sha(changedReference) != referenceRows[0].Sha256, "Mutated metadata reference did not fail its captured byte pin.");
var referencePinMutation = referenceRows.Select((r, i) => i == 0 ? (r.Path, changedReference, r.Sha256) : r).ToArray();
bool mutatedReferenceRefused;
try { _ = new PinnedRoslynCandidateInputs("Utils.cs", assembly, sourceRows, referencePinMutation, defines, configuration: "Release", targetFramework: "net11.0", projectSha256: cap.GetProperty("projectSha256").GetString(), captureCoverage: "ProjectEvaluated", compileItemMode: cap.GetProperty("compileItemMode").GetString(), nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: language, outputType: "Library"); mutatedReferenceRefused = false; }
catch (ArgumentException) { mutatedReferenceRefused = true; }
Require(mutatedReferenceRefused, "Pinned inputs accepted mutated metadata bytes with the old SHA.");

var references = referenceRows.Select(r => MetadataReference.CreateFromImage(r.Bytes)).ToArray();
var trees = sourceRows.Select(r => CSharpSyntaxTree.ParseText(SourceText(r.Bytes),
    new CSharpParseOptions(LanguageVersion.CSharp15, preprocessorSymbols: defines), r.Path, Encoding.UTF8)).ToArray();
var exactCompilation = CSharpCompilation.Create(assembly, trees, references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
        checkOverflow: false, nullableContextOptions: NullableContextOptions.Disable, deterministic: true));
Diagnostic[] compileErrors = exactCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Require(compileErrors.Length == 0, "Captured-byte reconstructed compilation errors: " + string.Join(" | ", compileErrors.Take(8)));
IMethodSymbol[] exactMethods = exactCompilation.GetTypeByMetadataName("emu8080.Core.Utils")!.GetMembers("GetHigh").OfType<IMethodSymbol>()
    .Where(m => m.Parameters.Select(p => p.Type.SpecialType).SequenceEqual([SpecialType.System_Int32]) && m.ReturnType.SpecialType == SpecialType.System_Byte).ToArray();
Require(exactMethods.Length == 1 && exactMethods[0].ContainingAssembly.Name == assembly && exactMethods[0].DeclaringSyntaxReferences.Single().SyntaxTree.FilePath == "Utils.cs",
    "Exact owned Roslyn symbol did not resolve uniquely from reconstructed captured compilation.");
var candidate = new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, Binding(inputs));
Require(candidate.Status == "CandidateOnly" && candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted && candidate.Extraction.CandidateDesign is not null,
    "Bounded CandidateOnly extraction refused: " + string.Join(" | ", candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign design = candidate.Extraction.CandidateDesign!;
HwSourceSymbolIdentity owned = candidate.Extraction.Admission.Symbol!;
Require(owned.Member == method && owned.ParameterTypes.SequenceEqual(["System.Int32"]) && owned.ReturnType == "System.Byte" && owned.Path == "Utils.cs",
    "Candidate binding symbol differs from the intended exact overload.");

using var oracleImage = new MemoryStream();
var emitted = exactCompilation.Emit(oracleImage);
Require(emitted.Success, "Captured compilation could not emit independent C# oracle.");
Assembly oracleAssembly = Assembly.Load(oracleImage.ToArray());
var oracle = (Func<int, byte>)oracleAssembly.GetType("emu8080.Core.Utils")!.GetMethod("GetHigh", [typeof(int)])!.CreateDelegate(typeof(Func<int, byte>));
int[] edges = [int.MinValue, int.MinValue + 1, -0x01000001, -0x01000000, -0x10001, -0x10000, -0x8001, -0x8000, -0x101, -0x100, -0xff, -1, 0, 1, 0x7f, 0x80, 0xff, 0x100, 0x101, 0x7fff, 0x8000, 0xffff, 0x10000, int.MaxValue - 1, int.MaxValue];
int checkedCount = 0;
void Check(int x)
{
    byte expected = oracle(x);
    byte lowered = (byte)Evaluate(design, x);
    Require(lowered == expected, $"Lowering/oracle mismatch at {x}.");
    checkedCount++;
}
foreach (int x in edges) Check(x);
for (int x = 0; x <= ushort.MaxValue; x++) Check(x);
var random = new Random(unchecked((int)0x80802026));
byte[] randomBytes = new byte[4];
for (int i = 0; i < 50_000; i++) { random.NextBytes(randomBytes); Check(BitConverter.ToInt32(randomBytes)); }
string wrongMaskText = sourceText.Replace("(value >> 8) & 0xff", "(value >> 8) & 0x7f", StringComparison.Ordinal);
var wrongMaskInputs = NewMutation(wrongMaskText);
var wrongMask = new BoundedRoslynHardwareFrontend(wrongMaskInputs).ExtractPrototypeCandidate(wrongMaskInputs.CreateRequest(toolchain, selector), Binding(wrongMaskInputs));
Require(wrongMask.Status == "CandidateOnly" && wrongMask.Extraction.CandidateDesign is { } wrongMaskDesign && Evaluate(wrongMaskDesign, 0x8000) != Evaluate(design, 0x8000), "Mask mutation did not change candidate output.");
string wrongShiftText = sourceText.Replace("value >> 8", "value >> 7", StringComparison.Ordinal);
var wrongShiftInputs = NewMutation(wrongShiftText);
var wrongShift = new BoundedRoslynHardwareFrontend(wrongShiftInputs).ExtractPrototypeCandidate(wrongShiftInputs.CreateRequest(toolchain, selector), Binding(wrongShiftInputs));
Require(wrongShift.Status == "CandidateOnly" && wrongShift.Extraction.CandidateDesign is { } wrongShiftDesign && Evaluate(wrongShiftDesign, 0x8000) != Evaluate(design, 0x8000), "Shift mutation did not change candidate output.");

string alpha = "namespace Renamed8080.Core { public static class ByteParts { public static byte HighByte(int value) => (byte)((value >> 8) & 0xff); } }";
var alphaInputs = new PinnedRoslynCandidateInputs("Alpha.cs", "Alpha", [("Alpha.cs", Encoding.UTF8.GetBytes(alpha), Sha(Encoding.UTF8.GetBytes(alpha)))], referenceRows,
    configuration: "Release", targetFramework: "net11.0", projectSha256: cap.GetProperty("projectSha256").GetString(), captureCoverage: "ProjectEvaluated",
    compileItemMode: cap.GetProperty("compileItemMode").GetString(), nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: language, outputType: "Library");
var alphaToolchain = toolchain;
HardwareSourceRequest alphaReq = alphaInputs.CreateRequest(alphaToolchain, "Renamed8080.Core.ByteParts.HighByte(System.Int32):System.Byte");
var alphaBinding = MakeBinding(alphaInputs, "Renamed8080.Core.ByteParts", "HighByte");
var alphaResult = new BoundedRoslynHardwareFrontend(alphaInputs).ExtractPrototypeCandidate(alphaReq, alphaBinding);
Require(alphaResult.Status == "CandidateOnly" && alphaResult.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted, "Alpha-renamed candidate refused.");
string wrongSource = sourceText.Replace("GetHigh(this int value)", "GetHigh(this long value)", StringComparison.Ordinal);
var wrongBytes = Encoding.UTF8.GetBytes(wrongSource);
var wrongSources = sourceRows.Select(r => r.Path == "Utils.cs" ? (r.Path, wrongBytes, Sha(wrongBytes)) : r).ToArray();
var wrongInputs = new PinnedRoslynCandidateInputs("Utils.cs", assembly, wrongSources, referenceRows, defines,
    configuration: "Release", targetFramework: "net11.0", projectSha256: cap.GetProperty("projectSha256").GetString(), captureCoverage: "ProjectEvaluated",
    compileItemMode: cap.GetProperty("compileItemMode").GetString(), nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: language, outputType: "Library");
var wrongResult = new BoundedRoslynHardwareFrontend(wrongInputs).ExtractPrototypeCandidate(wrongInputs.CreateRequest(toolchain, selector), Binding(inputs));
Require(wrongResult.Status == "Refused", "Wrong overload was not refused.");
var checkedSource = sourceText.Replace("public static byte GetHigh(this int value)", "public static byte CheckedHigh(int value) => checked((byte)value);\n        public static byte GetHigh(this int value)", StringComparison.Ordinal);
var checkedInputs = NewMutation(checkedSource);
var checkedResult = new BoundedRoslynHardwareFrontend(checkedInputs).ExtractPrototypeCandidate(checkedInputs.CreateRequest(toolchain, "emu8080.Core.Utils.CheckedHigh(System.Int32):System.Byte"), MakeBinding(checkedInputs, "emu8080.Core.Utils", "CheckedHigh"));
Require(checkedResult.Status == "Refused", "Unsupported checked narrowing was not refused.");

string BindingSha = Sha(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(owned)));
string receiptPath = Path.Combine(repo, "artifacts", "csharp-hls", "capture-verifications", "20261211-gethigh-int32-r3-replay");
Directory.CreateDirectory(receiptPath);
var receipt = new { schema="circuitweave.8080-gethigh-int32-source-row-replay/v1", runId, sourceRowReplayed=true, newCscCapture=false,
    currentR3SelectedSymbol="emu8080.Core.Utils." + currentSelectedSymbol, localCandidateSymbol=selector, handoff="NotProduced",
    canonicalHwir="NotRun", rtl="NotRun", publisher="NotRun", studio="NotRun", strictAdmission="NotRun",
    runManifestSha256=Sha(manifestBytes), sdkProjectCaptureSha256=Sha(sdkCaptureBytes), sdkVersion="11.0.101", cscCaptureSha256=Sha(captureBytes), roslynResultSha256=Sha(currentResultBytes), currentRoslynRequestSha256=currentRequestSha,
    sourceRows=sourceRows.Select(r=>new {r.Path, bytes=r.Bytes.Length, sha256=r.Sha256}),
    referenceRows=referenceRows.Select(r=>new {r.Path, bytes=r.Bytes.Length, sha256=r.Sha256}), requestSha256=requestSha, requestInputDigest=request.SourceInputsDigest,
    selectedSymbolSha256=owned.SymbolDigest, bindingSha256=BindingSha, sourceSha256=Sha(utils), vectorChecks=checkedCount,
    alphaRename="CandidateOnly", wrongOverload="Refused", mutatedSource="RefusedByHashPin", staleRequestDigest="Refused", mutatedReference="RefusedByHashPin", maskMutation="Detected", shiftMutation="Detected", checkedNarrowing="Refused", sourceRevision="NotEstablished" };
string receiptFile = Path.Combine(receiptPath, "receipt.json");
File.WriteAllText(Path.Combine(receiptPath, "local-typed-request.json"), requestBytes + "\n");
File.WriteAllText(receiptFile, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented=true }) + "\n");
Console.WriteLine(JsonSerializer.Serialize(new { status="PASS/CandidateOnly", selector, vectorChecks=checkedCount, requestSha, receipt=receiptFile }));

HardwareBindingEntry Binding(PinnedRoslynCandidateInputs i) => MakeBinding(i, "emu8080.Core.Utils", method);
PinnedRoslynCandidateInputs NewMutation(string changed)
{
    byte[] b = Encoding.UTF8.GetBytes(changed);
    var changedRows = sourceRows.Select(r => r.Path == "Utils.cs" ? (r.Path, b, Sha(b)) : r).ToArray();
    return new PinnedRoslynCandidateInputs("Utils.cs", assembly, changedRows, referenceRows, defines,
        configuration: "Release", targetFramework: "net11.0", projectSha256: cap.GetProperty("projectSha256").GetString(), captureCoverage: "ProjectEvaluated",
        compileItemMode: cap.GetProperty("compileItemMode").GetString(), nullableMode: "disable", implicitUsingsMode: "disable", languageVersion: language, outputType: "Library");
}
HardwareBindingEntry MakeBinding(PinnedRoslynCandidateInputs i, string type, string name)
{
    HardwareBindingSource source = i.DescribeSource("urn:circuitweave:candidate-run:" + runId, "NotEstablished", type, name, ["System.Int32"], "System.Byte");
    return new HardwareBindingEntry { BindingId="candidate-gethigh-int32-r3", Source=source,
        Hardware=new HardwareBindingHardware { Kind="combinational", SemanticId="8080-gethigh-int32-source-row", ModuleName="get_high_i32_candidate", ResultWidth=8, Signedness="unsigned", Overflow="wrap", LatencyCycles=0, InitiationInterval=1 },
        Policy=new HardwareBindingPolicy { LanguageProfile="hwp-scalar-v1" } };
}
static string SourceText(byte[] bytes) => PinnedRoslynCandidateInputs.DecodeUtf8Source(bytes);
static BigInteger Evaluate(HwDesign design, int input)
{
    HwModule module = design.Modules.Single();
    HwPortContract port = module.Ports.Single(p => p.Direction == HwPortDirection.Input);
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal) { [port.Name] = unchecked((uint)input) };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode c: values[c.Id] = Convert.ToUInt64(c.BitPattern, 2); break;
            case HwOperationNode op:
            {
                HwBitVectorType TypeOf(string id) => module.Ports.FirstOrDefault(p => p.Name == id)?.Type ??
                    module.Nodes.OfType<HwConstantNode>().FirstOrDefault(c => c.Id == id)?.Type ??
                    module.Nodes.OfType<HwOperationNode>().FirstOrDefault(o => o.Id == id)?.ResultType ??
                    throw new InvalidDataException("Unknown candidate operand " + id);
                var args = op.Operands.Select(id => new HwScalarValue(TypeOf(id), values[id])).ToArray();
                values[op.Id] = HwScalarReferenceEvaluator.Evaluate(op, args).Bits; break;
            }
            case HwOutputDriveNode o: return values[o.Value] & 0xff;
            default: throw new InvalidDataException("Unexpected candidate node " + node.GetType().Name);
        }
    }
    throw new InvalidDataException("Candidate has no output.");
}
