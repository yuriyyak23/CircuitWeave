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

const string SourcePath = "fixture/MixedIntUIntComparison.cs";
const string AssemblyName = "CWINT06_MixedIntUIntComparison";
const string Repository = "urn:circuitweave:test-only:mixed-int-uint-comparison";
const string AlphaType = "MixedIntUIntComparison.Alpha";
const string BetaType = "RenamedMixedIntUIntComparison.Beta";
const string Source = """
    namespace MixedIntUIntComparison
    {
        public static class Alpha
        {
            public static bool Less(int left, uint right) => left < right;
            public static bool LessEqual(int left, uint right) => left <= right;
            public static bool Greater(int left, uint right) => left > right;
            public static bool GreaterEqual(int left, uint right) => left >= right;
            public static bool Equal(int left, uint right) => left == right;
            public static bool NotEqual(int left, uint right) => left != right;
            public static bool Effectful(int left, uint right) => left++ < right;
            public static bool WrongRightSignExtension(int left, uint right) => left < unchecked((int)right);
            public static bool WrongLeftZeroExtension(int left, uint right) => unchecked((uint)left) < right;
            public static bool WrongSignature(int left, long right) => left < right;
            public static bool UserDefined(int left, WrappedUInt right) => left < right;
        }

        public readonly struct WrappedUInt
        {
            public readonly uint Value;
            public WrappedUInt(uint value) => Value = value;
            public static bool operator <(int left, WrappedUInt right) => left < (long)right.Value;
            public static bool operator >(int left, WrappedUInt right) => left > (long)right.Value;
        }
    }

    namespace RenamedMixedIntUIntComparison
    {
        public static class Beta
        {
            public static bool Earlier(int lhs, uint rhs) => lhs < rhs;
        }
    }
    """;

byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
byte[] coreLibraryBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt", roslynVersion);

PrototypeRoslynCandidateResult Extract(string typeName, string methodName, string sourceText = Source,
    string leftType = "System.Int32", string rightType = "System.UInt32")
{
    byte[] exactSourceBytes = Encoding.UTF8.GetBytes(sourceText);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, exactSourceBytes, Sha(exactSourceBytes))],
        [("refs/corelib.dll", coreLibraryBytes, Sha(coreLibraryBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, [leftType, rightType], "System.Boolean");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-mixed-int-uint-comparison",
            ModuleName = "compare_" + methodName.ToLowerInvariant(), ResultWidth = 1,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = $"{typeName}.{methodName}({leftType},{rightType}):System.Boolean";
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
}

static void ExpectRefusal(Func<PrototypeRoslynCandidateResult> extraction, string label)
{
    try
    {
        PrototypeRoslynCandidateResult candidate = extraction();
        Require(candidate.Status == "Refused" || candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
            label + " unexpectedly entered the CandidateOnly profile.");
    }
    catch (ArgumentException)
    {
        // The exact source-owned selector fails closed before candidate extraction.
    }
}

static HwDesign Design(PrototypeRoslynCandidateResult candidate, string method)
{
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        method + " was not admitted as CandidateOnly: " + string.Join("; ",
            candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return candidate.Extraction.CandidateDesign!;
}

string[] methods = ["Less", "LessEqual", "Greater", "GreaterEqual", "Equal", "NotEqual"];
Dictionary<string, HwDesign> designs = methods.ToDictionary(method => method,
    method => Design(Extract(AlphaType, method), method), StringComparer.Ordinal);
HwDesign renamed = Design(Extract(BetaType, "Earlier"), "Earlier");
foreach ((string method, HwDesign design) in designs.Select(pair => (pair.Key, pair.Value)).Append(("Earlier", renamed)))
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs[0].Type == new HwBitVectorType(32, HwSignedness.Signed) &&
            inputs[1].Type == new HwBitVectorType(32, HwSignedness.Unsigned) &&
            output.Type == new HwBitVectorType(1, HwSignedness.Unsigned),
        method + " must preserve i32/u32 ports and a one-bit Boolean result.");
    HwOperationNode signedExtend = module.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "sext");
    HwOperationNode zeroExtend = module.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "zext");
    Require(signedExtend.Operands.Single() == inputs[0].Name &&
            TypeOf(module, signedExtend.Operands.Single()) == new HwBitVectorType(32, HwSignedness.Signed) &&
            signedExtend.ResultType == new HwBitVectorType(64, HwSignedness.Signed),
        method + " must sign-extend int to i64.");
    HwOperationNode signedView = module.Nodes.OfType<HwOperationNode>().Single(node =>
        node.Opcode == "bitcast" && node.Operands.Contains(zeroExtend.Id));
    Require(zeroExtend.Operands.Single() == inputs[1].Name &&
            TypeOf(module, zeroExtend.Operands.Single()) == new HwBitVectorType(32, HwSignedness.Unsigned) &&
            zeroExtend.ResultType == new HwBitVectorType(64, HwSignedness.Unsigned) &&
            signedView.ResultType == new HwBitVectorType(64, HwSignedness.Signed),
        method + " must zero-extend uint to u64 bits and reinterpret as C#-promoted i64.");
    HwOperationNode[] comparisons = module.Nodes.OfType<HwOperationNode>()
        .Where(node => node.Opcode is "eq" or "lt_signed" or "not").ToArray();
    Require(comparisons.Length >= 1 && module.Nodes.OfType<HwOperationNode>().All(node =>
                node.Faults == HwFaultSemantics.None) && module.Instances.Count == 0 &&
            module.Nodes.All(node => node is not
                (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)),
        method + " must be pure combinational comparison with no fault/state/effect nodes.");
    Require(comparisons.All(node => node.ResultType.Width == 1) &&
            module.Nodes.OfType<HwOperationNode>().Where(node => node.Opcode is "lt_signed" or "eq")
                .Any(node => node.Operands.Contains(signedExtend.Id) && node.Operands.Contains(signedView.Id)) &&
            module.Nodes.OfType<HwOperationNode>().Where(node => node.Opcode is "lt_signed" or "eq")
                .All(node => node.Operands.All(id => TypeOf(module, id) == new HwBitVectorType(64, HwSignedness.Signed))),
        method + " comparison must consume both promoted signed i64 operands and produce Boolean bits.");
    var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
        method + " Prototype candidate validation failed: " + string.Join("; ",
            validation.Diagnostics.Select(d => d.Code)));
    byte[] payload = PrototypeCandidatePayloadV1Codec.Serialize(
        PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payload);
    Require(payload.AsSpan().SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.Status == "CandidateOnly",
        method + " CandidateOnly payload did not round-trip byte-exactly.");
}

Require(JsonSerializer.Serialize(Normalized(designs["Less"])) ==
        JsonSerializer.Serialize(Normalized(renamed)),
    "Alpha-renaming namespace/type/method/parameters changed the mixed comparison graph.");

Dictionary<string, Func<int, uint, bool>> oracleMethods = methods.ToDictionary(method => method,
    method => CompileOracle(AlphaType, method), StringComparer.Ordinal);
Func<int, uint, bool> renamedOracle = CompileOracle(BetaType, "Earlier");
long comparisonsChecked = 0;
foreach ((int left, uint right) in InputPairs())
{
    foreach (string method in methods)
    {
        Check(designs[method], oracleMethods[method], left, right, method);
        comparisonsChecked++;
    }
    Check(renamed, renamedOracle, left, right, "Earlier");
    comparisonsChecked++;
}

string lessMutation = Source.Replace(
    "public static bool Less(int left, uint right) => left < right;",
    "public static bool Less(int left, uint right) => left <= right;", StringComparison.Ordinal);
Require(lessMutation != Source, "The less-than mutation anchor was not found.");
HwDesign lessMutant = Design(Extract(AlphaType, "Less", lessMutation), "Less mutation");
Require(Evaluate(lessMutant, 9, 9) && !Evaluate(designs["Less"], 9, 9),
    "`<` to `<=` mutation must be observable at equality.");

HwDesign wrongRightExtension = Design(Extract(AlphaType, "WrongRightSignExtension"), "WrongRightSignExtension");
HwDesign wrongLeftExtension = Design(Extract(AlphaType, "WrongLeftZeroExtension"), "WrongLeftZeroExtension");
Require(Evaluate(designs["Less"], 0, uint.MaxValue) &&
        !Evaluate(wrongRightExtension, 0, uint.MaxValue),
    "The uint zero-to-sign extension mutation must diverge for a high unsigned uint.");
Require(Evaluate(designs["Less"], -1, 0) &&
        !Evaluate(wrongLeftExtension, -1, 0),
    "The int sign-to-zero extension mutation must diverge for a negative left operand.");

ExpectRefusal(() => Extract(AlphaType, "Effectful"), "Effectful left++ comparison");
ExpectRefusal(() => Extract(AlphaType, "WrongSignature"), "Wrong owned parameter signature");
ExpectRefusal(() => Extract(AlphaType, "UserDefined", Source, "System.Int32", "MixedIntUIntComparison.WrappedUInt"), "User-defined comparison overload");

var result = new
{
    schema = "circuitweave.cwint06-mixed-int-uint-comparison-result/v1",
    outcome = "PASS",
    qualification = "CandidateOnly",
    sourceRevision = "NotEstablished",
    strictAdmission = "NotRun",
    canonicalHwir = "NotRun",
    rtl = "NotRun",
    source = new { path = SourcePath, byteLength = sourceBytes.Length, sha256 = Sha(sourceBytes) },
    compiler = new { sdk = "11.0.101", languageVersion = "15.0", roslynVersion },
    exactSymbols = methods.Select(method => $"{AlphaType}.{method}(System.Int32,System.UInt32):System.Boolean")
        .Append($"{BetaType}.Earlier(System.Int32,System.UInt32):System.Boolean").ToArray(),
    semanticProfile = new
    {
        left = "i32/signed",
        right = "u32/unsigned",
        numericPromotion = "sext(left,i64); zext(right,u64); bitcast(right,i64); compare signed i64",
        result = "bool/u1 unsigned",
        overflow = "not applicable",
        effects = "pure combinational; no state, memory, time, channels, assertions, instances or faults"
    },
    oracle = new { comparisonsChecked, domain = "boundary cross-product plus 50,000 deterministic full-width int × uint pairs for six operators and alpha-renamed <", independentSource = "separately compiled exact-source C# assembly" },
    mutationsAndRefusals = new
    {
        lessToLessEqual = "detected at equality",
        uintZeroExtensionToSignExtension = "detected for (int)0, uint.MaxValue",
        intSignExtensionToZeroExtension = "detected for (int)-1, (uint)0",
        effectfulIncrement = "refused",
        wrongOwnedSignature = "refused",
        userDefinedComparisonOverload = "refused"
    }
};
Console.WriteLine(JsonSerializer.Serialize(result));

static IEnumerable<(int Left, uint Right)> InputPairs()
{
    int[] leftBoundary = [int.MinValue, int.MinValue + 1, -1, 0, 1, int.MaxValue - 1, int.MaxValue];
    uint[] rightBoundary = [uint.MinValue, 1, 2, 0x7fff_ffff, 0x8000_0000, 0xffff_fffe, uint.MaxValue];
    foreach (int left in leftBoundary)
    foreach (uint right in rightBoundary)
        yield return (left, right);

    uint state = 0x6d2b_79f5;
    uint Next()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }

    for (int i = 0; i < 50_000; i++)
        yield return (unchecked((int)Next()), Next());
}

static Func<int, uint, bool> CompileOracle(string typeName, string methodName)
{
    MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    CSharpCompilation compilation = CSharpCompilation.Create("MixedIntUIntComparisonOracle",
        [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(typeName, throwOnError: true)!;
    return type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!
        .CreateDelegate<Func<int, uint, bool>>();
}

static void Check(HwDesign design, Func<int, uint, bool> oracle, int left, uint right, string method)
{
    bool expected = oracle(left, right);
    Require(Evaluate(design, left, right) == expected,
        $"{method} differs at ({left}, {right}): graph={Evaluate(design, left, right)}, C#={expected}.");
}

static bool Evaluate(HwDesign design, int signedInput, uint unsignedInput)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(inputs.Length == 2 && inputs[0].Type.Width == 32 && inputs[1].Type.Width == 32,
        "Expected ordered 32-bit input ports.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [inputs[0].Name] = Encode(signedInput),
        [inputs[1].Name] = unsignedInput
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
                BigInteger result = operation.Opcode switch
                {
                    "eq" when operands.Length == 2 => operands[0].Bits == operands[1].Bits ? BigInteger.One : BigInteger.Zero,
                    "lt_signed" when operands.Length == 2 => Decode(operands[0]) < Decode(operands[1]) ? BigInteger.One : BigInteger.Zero,
                    "lt_unsigned" when operands.Length == 2 => operands[0].Bits < operands[1].Bits ? BigInteger.One : BigInteger.Zero,
                    "not" when operands.Length == 1 => operands[0].Bits.IsZero ? BigInteger.One : BigInteger.Zero,
                    _ => HwScalarReferenceEvaluator.Evaluate(operation, operands).Bits
                };
                values[operation.Id] = result & ((BigInteger.One << operation.ResultType.Width) - BigInteger.One);
                break;
            }
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name);
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return !values[output.Value].IsZero;
}

static BigInteger Encode(int value) => value < 0 ? (BigInteger.One << 32) + value : value;

static BigInteger Decode(HwScalarValue value)
{
    BigInteger signBit = BigInteger.One << (value.Type.Width - 1);
    return (value.Bits & signBit) == BigInteger.Zero ? value.Bits : value.Bits - (BigInteger.One << value.Type.Width);
}

static HwBitVectorType TypeOf(HwModule module, string id) =>
    module.Ports.FirstOrDefault(port => port.Name == id)?.Type ??
    module.Nodes.OfType<HwConstantNode>().FirstOrDefault(constant => constant.Id == id)?.Type ??
    module.Nodes.OfType<HwOperationNode>().FirstOrDefault(operation => operation.Id == id)?.ResultType ??
    throw new InvalidDataException("Unknown operand type " + id);

static object Normalized(HwDesign design)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, string> ids = module.Nodes.Select((node, index) => (node.Id, Canonical: "n" + index))
        .ToDictionary(pair => pair.Id, pair => pair.Canonical, StringComparer.Ordinal);
    Dictionary<string, string> inputIds = module.Ports.Where(port => port.Direction == HwPortDirection.Input)
        .Select((port, index) => (port.Name, Canonical: "input" + index))
        .ToDictionary(pair => pair.Name, pair => pair.Canonical, StringComparer.Ordinal);
    string Ref(string id) => ids.TryGetValue(id, out string? canonical) ? canonical :
        inputIds.TryGetValue(id, out canonical) ? canonical : "port:" + id;
    static string Type(HwBitVectorType type) => $"{type.Width}:{type.Signedness}:{type.FourState}";
    object[] nodes = module.Nodes.Select(node => node switch
    {
        HwConstantNode constant => (object)new { kind = "const", id = Ref(constant.Id), type = Type(constant.Type), bits = constant.BitPattern },
        HwOperationNode op => (object)new { kind = "op", id = Ref(op.Id), opcode = op.Opcode,
            operands = op.Operands.Select(Ref).ToArray(), type = Type(op.ResultType) },
        HwOutputDriveNode drive => new { kind = "output", output = Ref(drive.OutputPort), value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(port => port.Direction).ThenBy(port => port.Name, StringComparer.Ordinal)
        .Select(port => (object)new { direction = port.Direction.ToString(), type = Type(port.Type) }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}
