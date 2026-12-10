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
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string SourcePath = "fixture/SignedInt32Comparison.cs";
const string AssemblyName = "CWINT06_SignedInt32Comparison";
const string Repository = "urn:circuitweave:test-only:signed-int32-comparison";
const string AlphaType = "SignedCompare.Alpha";
const string BetaType = "RenamedCompare.Beta";
const string Source = """
    namespace SignedCompare
    {
        public static class Alpha
        {
            public static bool Less(int left, int right) => left < right;
            public static bool LessEqual(int left, int right) => left <= right;
            public static bool Greater(int left, int right) => left > right;
            public static bool GreaterEqual(int left, int right) => left >= right;
            public static bool Equal(int left, int right) => left == right;
            public static bool NotEqual(int left, int right) => left != right;
            public static bool Effectful(int left, int right) => left++ < right;
        }
    }
    namespace RenamedCompare
    {
        public static class Beta
        {
            public static bool Before(int lhs, int rhs) => lhs < rhs;
        }
    }
    """;

byte[] coreLibraryBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt", roslynVersion);

PrototypeRoslynCandidateResult Extract(string typeName, string methodName, string sourceText = Source)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, sourceBytes, Sha(sourceBytes))],
        [("refs/corelib.dll", coreLibraryBytes, Sha(coreLibraryBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, ["System.Int32", "System.Int32"], "System.Boolean");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational",
            SemanticId = "test-only-signed-int32-comparison",
            ModuleName = "compare_" + methodName.ToLowerInvariant(),
            ResultWidth = 1,
            Signedness = "unsigned",
            Overflow = "wrap",
            LatencyCycles = 0,
            InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = $"{typeName}.{methodName}(System.Int32,System.Int32):System.Boolean";
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
}

HwDesign Design(PrototypeRoslynCandidateResult candidate, string method)
{
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        method + " was not admitted as a CandidateOnly scalar: " +
        string.Join("; ", candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return candidate.Extraction.CandidateDesign!;
}

string[] methodPairs = ["Less", "LessEqual", "Greater", "GreaterEqual", "Equal", "NotEqual"];
Dictionary<string, HwDesign> designs = methodPairs.ToDictionary(method => method,
    method => Design(Extract(AlphaType, method), method), StringComparer.Ordinal);
HwDesign beforeDesign = Design(Extract(BetaType, "Before"), "Before");

foreach ((string method, HwDesign design) in designs.Select(pair => (pair.Key, pair.Value))
             .Concat([("Before", beforeDesign)]))
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs.All(port => port.Type == new HwBitVectorType(32, HwSignedness.Signed)) &&
            output.Type.Width == 1,
        method + " must preserve signed i32 operands and one-bit Boolean result.");
    Require(module.Nodes.All(node => node is not
                (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
            module.Instances.Count == 0 &&
            module.Nodes.OfType<HwOperationNode>().All(node =>
                node.Faults == HwFaultSemantics.None),
        method + " must be pure, combinational, fault-free, and have no overflow semantics.");
    Require(module.Nodes.OfType<HwOperationNode>().Any(), method + " did not produce a typed comparison graph.");

    var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
        method + " candidate validation failed: " + string.Join("; ", validation.Diagnostics.Select(d => d.Code)));
    byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(
        PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes);
    byte[] reserialized = PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact);
    Require(payloadBytes.AsSpan().SequenceEqual(reserialized) &&
            decoded.Candidate.Status == "CandidateOnly" &&
            decoded.Candidate.CandidateDesignDigest == validation.Validated!.CandidateDesignDigest,
        method + " prototype payload did not round-trip byte-exactly as CandidateOnly.");
}

Require(JsonSerializer.Serialize(Normalized(designs["Less"])) ==
        JsonSerializer.Serialize(Normalized(beforeDesign)),
    "Renaming the exact owned method/type/parameters changed the signed-less-than graph.");

string mutatedLessSource = Source.Replace(
    "public static bool Less(int left, int right) => left < right;",
    "public static bool Less(int left, int right) => left <= right;", StringComparison.Ordinal);
Require(mutatedLessSource != Source, "The `<` to `<=` mutation did not change the fixture bytes.");
HwDesign lessMutant = Design(Extract(AlphaType, "Less", mutatedLessSource), "Less mutant");
Require(Eval(lessMutant, -1, -1), "`<` to `<=` mutation was not observable for equal signed operands.");
Require(!Eval(designs["Less"], -1, -1), "Original `<` candidate returned true for equal operands.");

PrototypeRoslynCandidateResult effectful = Extract(AlphaType, "Effectful");
Require(effectful.Status == "Refused" || effectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "An effectful left++ comparison unexpectedly entered the pure CandidateOnly profile.");

var oracleReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(path => MetadataReference.CreateFromFile(path));
var oracleCompilation = CSharpCompilation.Create("SignedInt32ComparisonOracle",
    [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
    oracleReferences,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
using var oracleBytes = new MemoryStream();
EmitResult oracleEmit = oracleCompilation.Emit(oracleBytes);
Require(oracleEmit.Success, "Independent C# oracle compilation failed: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleBytes.ToArray());
Type oracleType = oracleAssembly.GetType(AlphaType, throwOnError: true)!;
var oracleMethods = methodPairs.ToDictionary(method => method,
    method => oracleType.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
        .CreateDelegate<Func<int, int, bool>>(), StringComparer.Ordinal);

int[] edges = [int.MinValue, -1, 0, 1, int.MaxValue];
foreach ((string method, HwDesign design) in designs)
{
    Func<int, int, bool> oracle = oracleMethods[method];
    foreach (int left in edges)
    foreach (int right in edges)
        Require(Eval(design, left, right) == oracle(left, right),
            $"{method} differs from independent C# oracle at boundary pair ({left}, {right}).");
    var random = new Random(0x5EED_3200 + Array.IndexOf(methodPairs, method));
    for (int i = 0; i < 50_000; i++)
    {
        int left = checked((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1));
        int right = checked((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1));
        Require(Eval(design, left, right) == oracle(left, right),
            $"{method} differs from independent C# oracle at deterministic vector {i}: ({left}, {right}).");
    }
}

Console.WriteLine("PASS signed int32 comparisons: six exact owned operators matched independent C# oracle over 25 boundary pairs + 50,000 deterministic pairs each; alpha rename preserved graph; < to <= mutation detected at equality; left++ refused; i32/i1, pure/no-overflow profile and byte-exact CandidateOnly payload round-trips passed.");

static bool Eval(HwDesign design, int left, int right)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [module.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Name == "left").Name] = Encode(left),
        [module.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Name == "right").Name] = Encode(right)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values[constant.Id] = Convert.ToInt64(constant.BitPattern, 2);
                break;
            case HwOperationNode operation:
            {
                BigInteger[] args = operation.Operands.Select(id => values.TryGetValue(id, out BigInteger value)
                    ? value : throw new InvalidOperationException("Missing comparison operand " + id)).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "lt_signed" when args.Length == 2 => Decode(args[0]) < Decode(args[1]) ? BigInteger.One : BigInteger.Zero,
                    "eq" when args.Length == 2 => args[0] == args[1] ? BigInteger.One : BigInteger.Zero,
                    "not" when args.Length == 1 => args[0].IsZero ? BigInteger.One : BigInteger.Zero,
                    _ => throw new InvalidOperationException("Unexpected candidate comparison opcode/arity: " + operation.Opcode + "/" + args.Length)
                };
                values[operation.Id] = result;
                break;
            }
            case HwOutputDriveNode drive:
                if (drive.OutputPort != "result" || !values.TryGetValue(drive.Value, out BigInteger output))
                    throw new InvalidOperationException("Unexpected or unresolved Boolean output driver.");
                return !output.IsZero;
            case HwWireNode:
                throw new InvalidOperationException("Comparison graph must not contain undriven wires.");
            default:
                throw new InvalidOperationException("Unexpected state/effect node: " + node.GetType().Name);
        }
    }
    throw new InvalidOperationException("Candidate has no Boolean result driver.");
}

static BigInteger Encode(int value) => (uint)value;
static int Decode(BigInteger value)
{
    BigInteger bits = value & uint.MaxValue;
    return (int)(uint)bits;
}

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
    string Type(HwBitVectorType type) => $"{type.Width}:{type.Signedness}:{type.FourState}";
    object[] nodes = module.Nodes.Select(node => node switch
    {
        HwConstantNode constant => (object)new { kind = "constant", id = Ref(constant.Id), type = Type(constant.Type), constant.BitPattern },
        HwOperationNode operation => new
        {
            kind = "operation", id = Ref(operation.Id), operation.Opcode,
            operands = operation.Operands.Select(Ref).ToArray(), type = Type(operation.ResultType),
            overflow = operation.Overflow.ToString(), faults = operation.Faults.ToString()
        },
        HwOutputDriveNode drive => new { kind = "output-drive", output = Ref(drive.OutputPort), value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected node in direct scalar comparison: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.Select(port => (object)new
        { direction = port.Direction.ToString(), kind = port.Kind.ToString(), type = Type(port.Type) }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}
