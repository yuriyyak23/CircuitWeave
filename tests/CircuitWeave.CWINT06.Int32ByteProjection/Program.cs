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
using Microsoft.CodeAnalysis.Emit;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string SourcePath = "emu8080/Utils.cs";
const string StubPath = "fixture/RegistersStub.cs";
const string AssemblyName = "CWINT06_Int32ByteProjection";
const string Repository = "urn:circuitweave:test-only:8080-captured-utils";
const string TypeName = "emu8080.Core.Utils";
const string RenamedType = "Renamed8080.Core.ByteParts";
const string CapturedSourceSha256 = "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6";

byte[] capturedSource = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CapturedUtils.cs"));
byte[] stubSource = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "RegistersStub.cs"));
Require(capturedSource.Length == 2501 && Sha(capturedSource) == CapturedSourceSha256,
    "Captured Utils.cs bytes do not match the r6 Csc input pin.");
Require(Sha(stubSource) == "44c58174a1624fd26115e8a5d7c810a30eb7f657aed42459f9eefbd0af27b167",
    "Fixture-only Registers stub changed without a pin update.");
byte[] coreLibraryBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string sourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(capturedSource);
string stubText = PinnedRoslynCandidateInputs.DecodeUtf8Source(stubSource);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PinnedRoslynCandidateInputs BuildInputs(string source, string assemblyName = AssemblyName,
    string? auxiliarySource = null)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
    string effectiveStub = auxiliarySource ?? stubText;
    byte[] auxiliaryBytes = auxiliarySource is null ? stubSource : Encoding.UTF8.GetBytes(effectiveStub);
    return new PinnedRoslynCandidateInputs(SourcePath, assemblyName,
        [
            (SourcePath, sourceBytes, Sha(sourceBytes)),
            (StubPath, auxiliaryBytes, Sha(auxiliaryBytes))
        ],
        [("refs/corelib.dll", coreLibraryBytes, Sha(coreLibraryBytes))],
        languageVersion: "15.0", outputType: "Library");
}

HardwareBindingEntry CreateBinding(PinnedRoslynCandidateInputs inputs, string typeName, string methodName,
    string parameterType = "System.Int32", string returnType = "System.Byte")
{
    HardwareBindingSource sourceIdentity = inputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, [parameterType], returnType);
    return new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = sourceIdentity,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational",
            SemanticId = "test-only-int32-byte-projection",
            ModuleName = "projection_" + methodName.ToLowerInvariant(),
            ResultWidth = 8,
            Signedness = "unsigned",
            Overflow = "wrap",
            LatencyCycles = 0,
            InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
}

PrototypeRoslynCandidateResult Extract(string source, string typeName, string methodName,
    string parameterType = "System.Int32", string returnType = "System.Byte", string assemblyName = AssemblyName,
    string? auxiliarySource = null)
{
    PinnedRoslynCandidateInputs inputs = BuildInputs(source, assemblyName, auxiliarySource);
    HardwareBindingEntry binding = CreateBinding(inputs, typeName, methodName, parameterType, returnType);
    string selector = $"{typeName}.{methodName}({parameterType}):{returnType}";
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
}

HwDesign Design(PrototypeRoslynCandidateResult candidate, string exactMember, string typeName = TypeName,
    string parameterType = "System.Int32", string returnType = "System.Byte")
{
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        exactMember + " was not admitted as CandidateOnly: " +
        string.Join("; ", candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    HwSourceSymbolIdentity symbol = candidate.Extraction.Admission.Symbol ??
        throw new InvalidOperationException(exactMember + " has no resolved source symbol.");
    Require(symbol.Repository == Repository && symbol.Commit == "NotEstablished" &&
            symbol.Path == SourcePath && symbol.Assembly == AssemblyName && symbol.DeclaringType == typeName &&
            symbol.Member == exactMember && symbol.MemberKind == "method" && symbol.GenericArity == 0 &&
            symbol.ParameterTypes.SequenceEqual([parameterType], StringComparer.Ordinal) &&
            symbol.ReturnType == returnType,
        exactMember + " did not resolve the exact owned symbol/overload: " +
        JsonSerializer.Serialize(symbol));
    return candidate.Extraction.CandidateDesign!;
}

HwDesign low = Design(Extract(sourceText, TypeName, "GetLow"), "GetLow");
HwDesign high = Design(Extract(sourceText, TypeName, "GetHigh"), "GetHigh");
string renamedStub = stubText.Replace("namespace emu8080.Core", "namespace Renamed8080.Core", StringComparison.Ordinal);
HwDesign renamedLow = Design(Extract(RenameTypeAndMember(sourceText, "GetLow", "LowByte"),
    RenamedType, "LowByte", auxiliarySource: renamedStub), "LowByte", RenamedType);
HwDesign renamedHigh = Design(Extract(RenameTypeAndMember(sourceText, "GetHigh", "HighByte"),
    RenamedType, "HighByte", auxiliarySource: renamedStub), "HighByte", RenamedType);

ValidateShape(low, "GetLow");
ValidateShape(high, "GetHigh");
ValidateShape(renamedLow, "LowByte");
ValidateShape(renamedHigh, "HighByte");
ValidateGetLowGraph(low);
ValidateGetHighGraph(high);
Require(JsonSerializer.Serialize(Normalized(low)) == JsonSerializer.Serialize(Normalized(renamedLow)),
    "Namespace/type/method renaming changed the GetLow typed graph.");
Require(JsonSerializer.Serialize(Normalized(high)) == JsonSerializer.Serialize(Normalized(renamedHigh)),
    "Namespace/type/method renaming changed the GetHigh typed graph.");

var oracleReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(path => MetadataReference.CreateFromFile(path));
var oracleCompilation = CSharpCompilation.Create("Int32ByteProjectionOracle",
    [
        CSharpSyntaxTree.ParseText(sourceText, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8),
        CSharpSyntaxTree.ParseText(stubText, new CSharpParseOptions(LanguageVersion.CSharp15), StubPath, Encoding.UTF8)
    ],
    oracleReferences,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
using var oracleBytes = new MemoryStream();
EmitResult oracleEmit = oracleCompilation.Emit(oracleBytes);
Require(oracleEmit.Success, "Independent exact-source oracle did not compile: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleBytes.ToArray());
Type oracleType = oracleAssembly.GetType(TypeName, throwOnError: true)!;
var lowOracle = (Func<int, byte>)oracleType.GetMethod("GetLow", BindingFlags.Public | BindingFlags.Static,
    binder: null, types: [typeof(int)], modifiers: null)!.CreateDelegate(typeof(Func<int, byte>));
var highOracle = (Func<int, byte>)oracleType.GetMethod("GetHigh", BindingFlags.Public | BindingFlags.Static,
    binder: null, types: [typeof(int)], modifiers: null)!.CreateDelegate(typeof(Func<int, byte>));

int[] edges =
[
    int.MinValue, int.MinValue + 1, -0x0100_0001, -0x0100_0000, -0x0001_0001, -0x1_0001,
    -0x1_0000, -0x8001, -0x8000, -0x7fff, -0x0101, -0x0100, -0x00ff, -0x0081, -0x0080,
    -0x007f, -2, -1, 0, 1, 2, 0x7f, 0x80, 0x81, 0xff, 0x100, 0x101, 0x7fff, 0x8000,
    0x8001, 0xffff, 0x1_0000, 0x1_0001, 0x0100_0000, int.MaxValue - 1, int.MaxValue
];
int checkedValues = 0;
foreach (int value in edges.Distinct()) Check(value);
for (int value = 0; value <= ushort.MaxValue; value++) Check(value);
var random = new Random(unchecked((int)0x8080_2026u));
byte[] randomBytes = new byte[sizeof(int)];
for (int i = 0; i < 50_000; i++)
{
    random.NextBytes(randomBytes);
    Check(BitConverter.ToInt32(randomBytes));
}

string lowMaskMutation = ReplaceInMethod(sourceText,
    "public static byte GetLow(this int value)", "value & 0xff", "value & 0x7f");
HwDesign wrongLowMask = Design(Extract(lowMaskMutation, TypeName, "GetLow"), "GetLow");
Require(Evaluate(wrongLowMask, 0x80) != Evaluate(low, 0x80),
    "GetLow mask mutation was not observable at input 0x80.");

string highMaskMutation = ReplaceInMethod(sourceText,
    "public static byte GetHigh(this int value)", "& 0xff", "& 0x7f");
HwDesign wrongHighMask = Design(Extract(highMaskMutation, TypeName, "GetHigh"), "GetHigh");
Require(Evaluate(wrongHighMask, 0x8000) != Evaluate(high, 0x8000),
    "GetHigh mask mutation was not observable at input 0x8000.");

string highShiftMutation = ReplaceInMethod(sourceText,
    "public static byte GetHigh(this int value)", "value >> 8", "value >> 7");
HwDesign wrongHighShift = Design(Extract(highShiftMutation, TypeName, "GetHigh"), "GetHigh");
Require(Evaluate(wrongHighShift, 0x8000) != Evaluate(high, 0x8000),
    "GetHigh shift-count mutation was not observable at input 0x8000.");

string wrongOwnedParameter = sourceText.Replace("public static byte GetLow(this int value)",
    "public static byte GetLow(this long value)", StringComparison.Ordinal);
Require(wrongOwnedParameter != sourceText, "Wrong-signature fixture mutation was not applied.");
PinnedRoslynCandidateInputs exactInputs = BuildInputs(sourceText);
HardwareBindingEntry exactLowBinding = CreateBinding(exactInputs, TypeName, "GetLow");
PinnedRoslynCandidateInputs wrongInputs = BuildInputs(wrongOwnedParameter);
HardwareSourceRequest wrongRequest = wrongInputs.CreateRequest(toolchain,
    $"{TypeName}.GetLow(System.Int32):System.Byte");
PrototypeRoslynCandidateResult wrongSignature =
    new BoundedRoslynHardwareFrontend(wrongInputs).ExtractPrototypeCandidate(wrongRequest, exactLowBinding);
Require(wrongSignature.Status == "Refused" &&
        wrongSignature.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "A mismatched Int32 owned binding was not refused by the frontend.");

string checkedSource = InsertBefore(sourceText, "        public static byte GetLow(this ushort value)",
    "        public static byte CheckedNarrow(int value) => checked((byte)value);\r\n\r\n");
PrototypeRoslynCandidateResult checkedNarrow = Extract(checkedSource, TypeName, "CheckedNarrow");
Require(checkedNarrow.Status == "Refused" &&
        checkedNarrow.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Checked Int32-to-Byte narrowing without a range proof was not refused.");

Console.WriteLine(JsonSerializer.Serialize(new
{
    schema = "circuitweave.cwint06-int32-byte-projection-result/v1",
    outcome = "PASS",
    qualification = "CandidateOnly",
    sourceRevision = "NotEstablished",
    strictAdmission = "NotRun",
    canonicalHwir = "NotRun",
    rtl = "NotRun",
    sourceInput = new { path = "Fixtures/CapturedUtils.cs", bytes = capturedSource.Length, sha256 = Sha(capturedSource) },
    compiler = new { sdk = toolchain.SdkVersion, languageVersion = toolchain.LanguageVersion, roslynVersion = toolchain.RoslynVersion },
    exactSymbols = new[]
    {
        "emu8080.Core.Utils.GetLow(System.Int32):System.Byte",
        "emu8080.Core.Utils.GetHigh(System.Int32):System.Byte"
    },
    profile = new
    {
        input = "i32/signed/32 bits",
        result = "u8/unsigned/8 bits",
        getLow = "trunc_u8(and_i32(value, 0xff))",
        getHigh = "trunc_u8(and_i32(bitcast_i32(ashr32_mask5(bitcast_u32(value), 8)), 0xff))",
        overflow = "wrap on explicit i32-to-u8 conversion; bitwise/shift operations have no arithmetic overflow",
        effects = "pure combinational; no state, memory, time, channels, assertions, instances or faults"
    },
    normalizedGraphs = new { getLow = Normalized(low), getHigh = Normalized(high) },
    oracleChecks = checkedValues,
    checks = new[]
    {
        "independent C# oracle compiled from byte-pinned exact captured Utils.cs plus fixture-only Registers/Flags stub",
        "alpha-renamed namespace/type/methods preserve both normalized typed graphs",
        "GetLow wrong-mask, GetHigh wrong-mask and wrong-shift-count mutations produce different values",
        "wrong Int32 owned overload binding refused while exact overload selected",
        "checked Int32-to-Byte narrowing without range proof refused",
        "arithmetic-vs-logical right shift was not claimed as a mutation because final 0xff mask makes it unobservable"
    }
}));

void Check(int value)
{
    byte expectedLow = lowOracle(value);
    byte expectedHigh = highOracle(value);
    Require(Evaluate(low, value) == expectedLow && Evaluate(renamedLow, value) == expectedLow,
        $"GetLow mismatch for {value}: candidate=0x{Evaluate(low, value):X2}, oracle=0x{expectedLow:X2}.");
    Require(Evaluate(high, value) == expectedHigh && Evaluate(renamedHigh, value) == expectedHigh,
        $"GetHigh mismatch for {value}: candidate=0x{Evaluate(high, value):X2}, oracle=0x{expectedHigh:X2}.");
    checkedValues += 2;
}

static string RenameTypeAndMember(string source, string oldName, string newName)
{
    string renamed = source.Replace("namespace emu8080.Core", "namespace Renamed8080.Core", StringComparison.Ordinal)
        .Replace("public static class Utils", "public static class ByteParts", StringComparison.Ordinal);
    return ReplaceMethodSignature(renamed, $"public static byte {oldName}(this int value)",
        $"public static byte {newName}(this int value)");
}

static string ReplaceMethodSignature(string source, string oldSignature, string newSignature)
{
    string updated = source.Replace(oldSignature, newSignature, StringComparison.Ordinal);
    Require(updated != source && source.IndexOf(oldSignature, StringComparison.Ordinal) ==
            source.LastIndexOf(oldSignature, StringComparison.Ordinal),
        "Expected one exact method signature for mutation: " + oldSignature);
    return updated;
}

static string ReplaceInMethod(string source, string signature, string oldText, string newText)
{
    int start = source.IndexOf(signature, StringComparison.Ordinal);
    Require(start >= 0, "Mutation method not found: " + signature);
    int nextMethod = source.IndexOf("        public static byte ", start + signature.Length, StringComparison.Ordinal);
    if (nextMethod < 0) nextMethod = source.Length;
    string method = source[start..nextMethod];
    string changed = method.Replace(oldText, newText, StringComparison.Ordinal);
    Require(changed != method, "Mutation text not found in " + signature + ": " + oldText);
    return source[..start] + changed + source[nextMethod..];
}

static string InsertBefore(string source, string marker, string insertion)
{
    int index = source.IndexOf(marker, StringComparison.Ordinal);
    Require(index >= 0, "Insertion marker not found: " + marker);
    return source.Insert(index, insertion);
}

static void ValidateShape(HwDesign design, string method)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 1 && inputs[0].Type == new HwBitVectorType(32, HwSignedness.Signed) &&
            output.Type == new HwBitVectorType(8, HwSignedness.Unsigned),
        method + " did not preserve the exact signed i32 to unsigned u8 signature.");
    Require(module.Nodes.All(node => node is HwOperationNode or HwConstantNode or HwOutputDriveNode or HwWireNode) &&
            module.Instances.Count == 0,
        method + " contains state, memory, channel, assertion, instance or unsupported effects.");
    var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
        method + " failed Prototype semantic validation: " +
        string.Join("; ", validation.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    byte[] payload = PrototypeCandidatePayloadV1Codec.Serialize(
        PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payload);
    Require(payload.AsSpan().SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.Status == "CandidateOnly",
        method + " CandidateOnly payload failed byte-exact round-trip.");
}

static void ValidateGetLowGraph(HwDesign design)
{
    HwModule module = design.Modules.Single();
    HwPortContract input = module.Ports.Single(port => port.Direction == HwPortDirection.Input);
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
    HwConstantNode[] constants = module.Nodes.OfType<HwConstantNode>().ToArray();
    HwBitVectorType i32 = new(32, HwSignedness.Signed);
    HwBitVectorType i8 = new(8, HwSignedness.Signed);
    HwBitVectorType u8 = new(8, HwSignedness.Unsigned);
    HwConstantNode mask = constants.Single(node => node.Type == i32 && node.BitPattern == Convert.ToString(0xff, 2).PadLeft(32, '0'));
    HwOperationNode andNode = operations.Single(node => node.Opcode == "and" && node.ResultType == i32 &&
        node.Operands.Contains(input.Name, StringComparer.Ordinal) && node.Operands.Contains(mask.Id, StringComparer.Ordinal));
    HwOperationNode trunc = operations.Single(node => node.Opcode == "trunc" && node.ResultType == i8 &&
        node.Operands.SequenceEqual([andNode.Id], StringComparer.Ordinal));
    HwOperationNode bitcast = operations.Single(node => node.Opcode == "bitcast" && node.ResultType == u8 &&
        node.Operands.SequenceEqual([trunc.Id], StringComparer.Ordinal));
    Require(output.Value == bitcast.Id,
        "GetLow graph is not input i32 AND 0xff, truncation to i8, then unsigned u8 bitcast.");
}

static void ValidateGetHighGraph(HwDesign design)
{
    HwModule module = design.Modules.Single();
    HwPortContract input = module.Ports.Single(port => port.Direction == HwPortDirection.Input);
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
    HwConstantNode[] constants = module.Nodes.OfType<HwConstantNode>().ToArray();
    HwBitVectorType i32 = new(32, HwSignedness.Signed);
    HwBitVectorType u32 = new(32, HwSignedness.Unsigned);
    HwBitVectorType i8 = new(8, HwSignedness.Signed);
    HwBitVectorType u8 = new(8, HwSignedness.Unsigned);
    HwOperationNode inputBitcast = operations.Single(node => node.Opcode == "bitcast" && node.ResultType == u32 &&
        node.Operands.SequenceEqual([input.Name], StringComparer.Ordinal));
    HwConstantNode amount = constants.Single(node => node.Type == i32 && node.BitPattern == Convert.ToString(8, 2).PadLeft(32, '0'));
    HwOperationNode amountBitcast = operations.Single(node => node.Opcode == "bitcast" && node.ResultType == u32 &&
        node.Operands.SequenceEqual([amount.Id], StringComparer.Ordinal));
    HwOperationNode shift = operations.Single(node => node.Opcode == "ashr32_mask5" && node.ResultType == u32 &&
        node.Operands.SequenceEqual([inputBitcast.Id, amountBitcast.Id], StringComparer.Ordinal));
    HwOperationNode shiftedBitcast = operations.Single(node => node.Opcode == "bitcast" && node.ResultType == i32 &&
        node.Operands.SequenceEqual([shift.Id], StringComparer.Ordinal));
    HwConstantNode mask = constants.Single(node => node.Type == i32 && node.BitPattern == Convert.ToString(0xff, 2).PadLeft(32, '0'));
    HwOperationNode andNode = operations.Single(node => node.Opcode == "and" && node.ResultType == i32 &&
        node.Operands.SequenceEqual([shiftedBitcast.Id, mask.Id], StringComparer.Ordinal));
    HwOperationNode trunc = operations.Single(node => node.Opcode == "trunc" && node.ResultType == i8 &&
        node.Operands.SequenceEqual([andNode.Id], StringComparer.Ordinal));
    HwOperationNode resultBitcast = operations.Single(node => node.Opcode == "bitcast" && node.ResultType == u8 &&
        node.Operands.SequenceEqual([trunc.Id], StringComparer.Ordinal));
    Require(output.Value == resultBitcast.Id,
        "GetHigh graph does not preserve the exact typed shift/mask/narrowing chain.");
}

static BigInteger Evaluate(HwDesign design, int input)
{
    HwModule module = design.Modules.Single();
    HwPortContract inputPort = module.Ports.Single(port => port.Direction == HwPortDirection.Input);
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [inputPort.Name] = unchecked((uint)input)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values[constant.Id] = Convert.ToUInt64(constant.BitPattern, 2);
                break;
            case HwOperationNode operation:
            {
                HwScalarValue[] operands = operation.Operands.Select(id =>
                    new HwScalarValue(TypeOf(module, id), values[id])).ToArray();
                values[operation.Id] = HwScalarReferenceEvaluator.Evaluate(operation, operands).Bits;
                break;
            }
            case HwOutputDriveNode drive:
                return values[drive.Value] & 0xff;
            case HwWireNode:
                throw new InvalidDataException("Candidate unexpectedly contains an undriven wire.");
            default:
                throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name);
        }
    }
    throw new InvalidDataException("Candidate has no output driver.");
}

static HwBitVectorType TypeOf(HwModule module, string id) =>
    module.Ports.FirstOrDefault(port => port.Name == id)?.Type ??
    module.Nodes.OfType<HwConstantNode>().FirstOrDefault(constant => constant.Id == id)?.Type ??
    module.Nodes.OfType<HwOperationNode>().FirstOrDefault(operation => operation.Id == id)?.ResultType ??
    module.Nodes.OfType<HwMuxNode>().FirstOrDefault(mux => mux.Id == id)?.ResultType ??
    throw new InvalidDataException("Unknown operand type " + id);

static object Normalized(HwDesign design)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, string> canonicalIds = module.Nodes
        .Select((node, index) => (node.Id, CanonicalId: "n" + index.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        .ToDictionary(item => item.Id, item => item.CanonicalId, StringComparer.Ordinal);
    Dictionary<string, string> canonicalPorts = module.Ports.Where(port => port.Direction == HwPortDirection.Input)
        .Select((port, index) => (port.Name, CanonicalId: "input:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        .Concat(module.Ports.Where(port => port.Direction == HwPortDirection.Output)
            .Select((port, index) => (port.Name, CanonicalId: "output:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture))))
        .ToDictionary(item => item.Name, item => item.CanonicalId, StringComparer.Ordinal);
    string Ref(string id) => canonicalIds.TryGetValue(id, out string? canonical) ? canonical :
        canonicalPorts.TryGetValue(id, out string? canonicalPort) ? canonicalPort : "external:" + id;
    static string Type(HwBitVectorType type) => $"{type.Width}:{type.Signedness}:{type.FourState}";
    object[] nodes = module.Nodes.Select(node => node switch
    {
        HwOperationNode operation => (object)new
        {
            kind = "operation", id = Ref(operation.Id), operation.Opcode,
            operands = operation.Operands.Select(Ref).ToArray(), type = Type(operation.ResultType),
            overflow = operation.Overflow.ToString(), faults = operation.Faults.ToString()
        },
        HwConstantNode constant => new { kind = "constant", id = Ref(constant.Id), type = Type(constant.Type), constant.BitPattern },
        HwOutputDriveNode drive => new { kind = "output-drive", output = Ref(drive.OutputPort), value = Ref(drive.Value) },
        HwWireNode wire => new { kind = "wire", id = Ref(wire.Id), type = Type(wire.WireType) },
        _ => throw new InvalidDataException("Unexpected node in normalized scalar graph: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.Select(port => (object)new
    {
        direction = port.Direction.ToString(), type = Type(port.Type)
    }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}
