using System.Buffers.Binary;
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

const string SourcePath = "fixture/MixedLongUIntComparison.cs";
const string AssemblyName = "CWINT06_MixedLongUIntComparison";
const string Repository = "urn:circuitweave:test-only:mixed-long-uint-comparison";
const string AlphaType = "MixedCompare.Alpha";
const string BetaType = "RenamedMixedCompare.Beta";
const string Source = """
    namespace MixedCompare
    {
        public static class Alpha
        {
            public static bool Less(long signedValue, uint unsignedValue) => signedValue < unsignedValue;
            public static bool LessEqual(long signedValue, uint unsignedValue) => signedValue <= unsignedValue;
            public static bool Greater(long signedValue, uint unsignedValue) => signedValue > unsignedValue;
            public static bool GreaterEqual(long signedValue, uint unsignedValue) => signedValue >= unsignedValue;
            public static bool Equal(long signedValue, uint unsignedValue) => signedValue == unsignedValue;
            public static bool NotEqual(long signedValue, uint unsignedValue) => signedValue != unsignedValue;
            public static bool Effectful(long signedValue, uint unsignedValue) => signedValue++ < unsignedValue;
            public static bool WrongSignExtension(long signedValue, uint unsignedValue) =>
                signedValue < unchecked((long)(int)unsignedValue);
        }
    }
    namespace RenamedMixedCompare
    {
        public static class Beta
        {
            public static bool Earlier(long lhs, uint rhs) => lhs < rhs;
        }
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt", roslynVersion);

PrototypeRoslynCandidateResult Extract(string typeName, string methodName, string sourceText = Source)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, sourceBytes, Sha(sourceBytes))],
        [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, ["System.Int64", "System.UInt32"], "System.Boolean");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-mixed-long-uint-comparison",
            ModuleName = "compare_" + methodName.ToLowerInvariant(), ResultWidth = 1,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = $"{typeName}.{methodName}(System.Int64,System.UInt32):System.Boolean";
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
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

foreach ((string method, HwDesign design) in designs.Select(pair => (pair.Key, pair.Value))
             .Append(("Earlier", renamed)))
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs[0].Type == new HwBitVectorType(64, HwSignedness.Signed) &&
            inputs[1].Type == new HwBitVectorType(32, HwSignedness.Unsigned) && output.Type.Width == 1,
        method + " must preserve i64/u32 ports and a one-bit Boolean result.");
    HwOperationNode zeroExtend = module.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "zext");
    HwOperationNode signedView = module.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "bitcast" &&
        node.Operands.Contains(zeroExtend.Id));
    Require(TypeOf(module, zeroExtend.Operands[0]) == new HwBitVectorType(32, HwSignedness.Unsigned) &&
            zeroExtend.ResultType == new HwBitVectorType(64, HwSignedness.Unsigned) &&
            signedView.ResultType == new HwBitVectorType(64, HwSignedness.Signed),
        method + " must zero-extend u32 to u64 bits, then reinterpret those bits as i64 before comparison.");
    Require(module.Nodes.All(node => node is not
                (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
            module.Instances.Count == 0 && module.Nodes.OfType<HwOperationNode>().All(node =>
                node.Faults == HwFaultSemantics.None),
        method + " must be pure, combinational and fault-free.");
    var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
        method + " prototype candidate validation failed: " + string.Join("; ",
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
    "Alpha-renaming method/type/parameters changed the mixed-comparison graph.");

var oracleMethods = methods.ToDictionary(method => method,
    method => CompileOracle(AlphaType, method), StringComparer.Ordinal);
Func<long, uint, bool> renamedOracle = CompileOracle(BetaType, "Earlier");
long vectors = 0;
long[] signedEdges = [long.MinValue, long.MinValue + 1, -1, 0, 1, int.MinValue, int.MaxValue,
    (long)uint.MaxValue, long.MaxValue];
uint[] unsignedEdges = [0, 1, (uint)int.MaxValue, 0x8000_0000, uint.MaxValue];
foreach (long left in signedEdges)
foreach (uint right in unsignedEdges)
{
    foreach (string method in methods)
    {
        Check(designs[method], oracleMethods[method], left, right, method);
        vectors++;
    }
    Check(renamed, renamedOracle, left, right, "Earlier");
    vectors++;
}

var random = new Random(unchecked((int)0x4D_1A_7C01));
byte[] randomBytes = new byte[12];
for (int i = 0; i < 50_000; i++)
{
    random.NextBytes(randomBytes);
    long left = BinaryPrimitives.ReadInt64LittleEndian(randomBytes.AsSpan(0, 8));
    uint right = BinaryPrimitives.ReadUInt32LittleEndian(randomBytes.AsSpan(8, 4));
    foreach (string method in methods)
    {
        Check(designs[method], oracleMethods[method], left, right, method);
        vectors++;
    }
    Check(renamed, renamedOracle, left, right, "Earlier");
    vectors++;
}

string lessMutation = Source.Replace(
    "public static bool Less(long signedValue, uint unsignedValue) => signedValue < unsignedValue;",
    "public static bool Less(long signedValue, uint unsignedValue) => signedValue <= unsignedValue;",
    StringComparison.Ordinal);
Require(lessMutation != Source, "The less-than mutation anchor was not found.");
HwDesign lessMutant = Design(Extract(AlphaType, "Less", lessMutation), "Less mutation");
Require(Evaluate(lessMutant, 9, 9) && !Evaluate(designs["Less"], 9, 9),
    "`<` to `<=` mutation must be observable at equality.");

HwDesign wrongSign = Design(Extract(AlphaType, "WrongSignExtension"), "WrongSignExtension");
Func<long, uint, bool> wrongSignOracle = CompileOracle(AlphaType, "WrongSignExtension");
Check(wrongSign, wrongSignOracle, 0, uint.MaxValue, "WrongSignExtension");
Require(Evaluate(designs["Less"], 0, uint.MaxValue) &&
        !Evaluate(wrongSign, 0, uint.MaxValue),
    "A sign-extension mutation on the u32 operand was not detected at the high-bit boundary.");

PrototypeRoslynCandidateResult effectful = Extract(AlphaType, "Effectful");
Require(effectful.Status == "Refused" || effectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "An effectful left++ comparison unexpectedly entered the pure CandidateOnly profile.");

Console.WriteLine($"PASS mixed long/u32 comparisons: six exact operators plus renamed Less matched independent C# oracles over {vectors} operator cases; u32->i64 zero-extension is explicit; sign-extension and < to <= mutations detected; left++ refused; i64/u32/bool pure no-overflow profile and CandidateOnly payload byte-roundtrips passed.");

static Func<long, uint, bool> CompileOracle(string typeName, string methodName)
{
    MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    CSharpCompilation compilation = CSharpCompilation.Create("MixedLongUIntComparisonOracle",
        [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(typeName, throwOnError: true)!;
    return type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!
        .CreateDelegate<Func<long, uint, bool>>();
}

static void Check(HwDesign design, Func<long, uint, bool> oracle, long left, uint right, string method)
{
    bool expected = oracle(left, right);
    Require(Evaluate(design, left, right) == expected,
        $"{method} differs at ({left}, {right}): graph={Evaluate(design, left, right)}, C#={expected}.");
}

static bool Evaluate(HwDesign design, long signedInput, uint unsignedInput)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(inputs.Length == 2 && inputs[0].Type.Width == 64 && inputs[1].Type.Width == 32,
        "Expected ordered i64/u32 input ports.");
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
                    "mux" when operands.Length == 3 => operands[0].Bits != BigInteger.Zero ? operands[1].Bits : operands[2].Bits,
                    _ => HwScalarReferenceEvaluator.Evaluate(operation, operands).Bits
                };
                values[operation.Id] = result & ((BigInteger.One << operation.ResultType.Width) - BigInteger.One);
                break;
            }
            case HwMuxNode mux:
                values[mux.Id] = values[mux.Condition] != BigInteger.Zero ? values[mux.WhenTrue] : values[mux.WhenFalse];
                break;
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name);
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return !values[output.Value].IsZero;
}

static BigInteger Encode(long value) => value < 0 ? (BigInteger.One << 64) + value : value;

static BigInteger Decode(HwScalarValue value)
{
    BigInteger signBit = BigInteger.One << (value.Type.Width - 1);
    return (value.Bits & signBit) == BigInteger.Zero ? value.Bits : value.Bits - (BigInteger.One << value.Type.Width);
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
    Dictionary<string, string> ids = module.Nodes.Select((node, index) => (node.Id, Canonical: "n" + index))
        .ToDictionary(pair => pair.Id, pair => pair.Canonical, StringComparer.Ordinal);
    Dictionary<string, string> inputIds = module.Ports.Where(port => port.Direction == HwPortDirection.Input)
        .Select((port, index) => (port.Name, Canonical: "input" + index))
        .ToDictionary(pair => pair.Name, pair => pair.Canonical, StringComparer.Ordinal);
    string Ref(string id) => ids.TryGetValue(id, out string? canonical) ? canonical :
        inputIds.TryGetValue(id, out canonical) ? canonical : "port:" + id;
    string Type(HwBitVectorType type) => $"{type.Width}:{type.Signedness}:{type.FourState}";
    object[] nodes = module.Nodes.Select(node => node switch
    {
        HwConstantNode constant => (object)new { kind = "const", id = Ref(constant.Id), type = Type(constant.Type), bits = constant.BitPattern },
        HwOperationNode op => (object)new { kind = "op", id = Ref(op.Id), opcode = op.Opcode,
            operands = op.Operands.Select(Ref).ToArray(), type = Type(op.ResultType) },
        HwMuxNode mux => (object)new { kind = "mux", id = Ref(mux.Id), condition = Ref(mux.Condition),
            whenTrue = Ref(mux.WhenTrue), whenFalse = Ref(mux.WhenFalse), type = Type(mux.ResultType) },
        HwOutputDriveNode drive => new { kind = "output", output = drive.OutputPort, value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(port => port.Direction).ThenBy(port => port.Name, StringComparer.Ordinal)
        .Select(port => (object)new { direction = port.Direction.ToString(), type = Type(port.Type) }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}
