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

const string SourcePath = "fixture/FullWidthBitwise32.cs";
const string AssemblyName = "CWINT06_FullWidthBitwise32";
const string Repository = "urn:circuitweave:test-only:full-width-bitwise32";
const string TypeName = "FullWidthBitwise.Bitwise";
const string RenamedType = "RenamedBits.Ops";
const string Source = """
    namespace FullWidthBitwise
    {
    public static class Bitwise
    {
        public static int AndI32(int left, int right) => left & right;
        public static int OrI32(int left, int right) => left | right;
        public static int XorI32(int left, int right) => left ^ right;
        public static uint AndU32(uint left, uint right) => left & right;
        public static uint OrU32(uint left, uint right) => left | right;
        public static uint XorU32(uint left, uint right) => left ^ right;
        public static int EffectfulI32(int left, int right) => left++ ^ right;
        public static uint MixedWidthU32(uint left, ushort right) => left ^ right;
    }
    }
    namespace FullWidthBitwise.UserDefined
    {
        public readonly struct Bits
        {
            public static Bits operator ^(Bits left, Bits right) => left;
        }
        public static class Overloaded
        {
            public static Bits Xor(Bits left, Bits right) => left ^ right;
        }
    }
    namespace RenamedBits
    {
        public static class Ops
        {
            public static int Toggle(int lhs, int rhs) => lhs ^ rhs;
        }
    }
    """;

byte[] coreLibraryBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string typeName, string methodName, string[] parameterTypes,
    string returnType, string sourceText = Source)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, sourceBytes, Sha(sourceBytes))],
        [("refs/corelib.dll", coreLibraryBytes, Sha(coreLibraryBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, parameterTypes, returnType);
    int resultWidth = returnType switch
    {
        "System.Int32" or "System.UInt32" => 32,
        _ => 0
    };
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational",
            SemanticId = "test-only-full-width-bitwise32",
            ModuleName = "bitwise_" + methodName.ToLowerInvariant(),
            ResultWidth = resultWidth,
            Signedness = returnType == "System.Int32" ? "signed" : "unsigned",
            Overflow = "wrap",
            LatencyCycles = 0,
            InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = $"{typeName}.{methodName}({string.Join(',', parameterTypes)}):{returnType}";
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
}

HwDesign Design(PrototypeRoslynCandidateResult candidate, string method)
{
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        method + " was not admitted as CandidateOnly: " +
        string.Join("; ", candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return candidate.Extraction.CandidateDesign!;
}

string[] methods = ["AndI32", "OrI32", "XorI32", "AndU32", "OrU32", "XorU32"];
Dictionary<string, (string Type, string Scalar, HwSignedness Signedness, Func<uint, uint, uint> Oracle)> specs =
    new(StringComparer.Ordinal)
    {
        ["AndI32"] = ("System.Int32", "i32", HwSignedness.Signed, (a, b) => unchecked((uint)(unchecked((int)a) & unchecked((int)b)))),
        ["OrI32"] = ("System.Int32", "i32", HwSignedness.Signed, (a, b) => unchecked((uint)(unchecked((int)a) | unchecked((int)b)))),
        ["XorI32"] = ("System.Int32", "i32", HwSignedness.Signed, (a, b) => unchecked((uint)(unchecked((int)a) ^ unchecked((int)b)))),
        ["AndU32"] = ("System.UInt32", "u32", HwSignedness.Unsigned, (a, b) => a & b),
        ["OrU32"] = ("System.UInt32", "u32", HwSignedness.Unsigned, (a, b) => a | b),
        ["XorU32"] = ("System.UInt32", "u32", HwSignedness.Unsigned, (a, b) => a ^ b)
    };
Dictionary<string, HwDesign> designs = methods.ToDictionary(method => method,
    method => Design(Extract(TypeName, method,
        [specs[method].Type, specs[method].Type], specs[method].Type), method), StringComparer.Ordinal);
HwDesign renamedXor = Design(Extract(RenamedType, "Toggle", ["System.Int32", "System.Int32"], "System.Int32"), "Toggle");

foreach ((string method, HwDesign design) in designs)
{
    (string _, string scalar, HwSignedness signedness, _) = specs[method];
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs.All(port => port.Type == new HwBitVectorType(32, signedness)) &&
            output.Type == new HwBitVectorType(32, signedness),
        method + " failed to preserve exact " + scalar + " inputs/result.");
    HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
    string expectedOpcode = method.StartsWith("And", StringComparison.Ordinal) ? "and" :
        method.StartsWith("Or", StringComparison.Ordinal) ? "or" : "xor";
    Require(operations.Length == 1 && operations[0].Opcode == expectedOpcode &&
            operations[0].ResultType == new HwBitVectorType(32, signedness) &&
            operations[0].Overflow == HwOverflowMode.Wrap && operations[0].Faults == HwFaultSemantics.None,
        method + " did not lower to one typed, wrap/no-fault " + expectedOpcode + " operation.");
    Require(module.Nodes.All(node => node is not
                (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
            module.Instances.Count == 0,
        method + " unexpectedly includes state, memory, or effects.");
    var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
        method + " failed CandidateOnly validation: " + string.Join("; ", validation.Diagnostics.Select(d => d.Code)));
    byte[] payload = PrototypeCandidatePayloadV1Codec.Serialize(
        PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payload);
    byte[] reserialized = PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact);
    Require(payload.AsSpan().SequenceEqual(reserialized) && decoded.Candidate.Status == "CandidateOnly",
        method + " CandidateOnly payload failed byte-exact round-trip.");
}
Require(JsonSerializer.Serialize(Normalized(designs["XorI32"])) ==
        JsonSerializer.Serialize(Normalized(renamedXor)),
    "Alpha-renamed type/method/parameter names changed the normalized XOR graph.");

var oracleReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(path => MetadataReference.CreateFromFile(path));
var oracleCompilation = CSharpCompilation.Create("FullWidthBitwise32Oracle",
    [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
    oracleReferences,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
using var oracleBytes = new MemoryStream();
EmitResult oracleEmit = oracleCompilation.Emit(oracleBytes);
Require(oracleEmit.Success, "Independent oracle did not compile: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleBytes.ToArray());
Type oracleType = oracleAssembly.GetType(TypeName, throwOnError: true)!;
Dictionary<string, Func<uint, uint, uint>> oracleMethods = methods.ToDictionary(method => method,
    method =>
    {
        Type argType = specs[method].Type == "System.Int32" ? typeof(int) : typeof(uint);
        MethodInfo info = oracleType.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!;
        Delegate typed = info.CreateDelegate(argType == typeof(int) ? typeof(Func<int, int, int>) : typeof(Func<uint, uint, uint>));
        return method.EndsWith("I32", StringComparison.Ordinal)
            ? (Func<uint, uint, uint>)((a, b) => unchecked((uint)((Func<int, int, int>)typed)(unchecked((int)a), unchecked((int)b))))
            : (Func<uint, uint, uint>)typed;
    }, StringComparer.Ordinal);

uint[] edges = [0, 1, 0x7fff_ffff, 0x8000_0000, 0xffff_ffff, 0xaaaa_aaaa, 0x5555_5555];
int checkedPairs = 0;
foreach (string method in methods)
{
    Func<uint, uint, uint> oracle = oracleMethods[method];
    foreach (uint left in edges)
    foreach (uint right in edges)
    {
        Check(method, left, right, oracle);
    }
    var random = new Random(0xB17_3200 + Array.IndexOf(methods, method));
    for (int i = 0; i < 20_000; i++)
        Check(method, NextUInt(random), NextUInt(random), oracle);
}

// Mutation: XOR accidentally lowered as OR. Chosen overlapping masks distinguish the operators.
string xorMutantSource = Source.Replace("public static uint XorU32(uint left, uint right) => left ^ right;",
    "public static uint XorU32(uint left, uint right) => left | right;", StringComparison.Ordinal);
Require(xorMutantSource != Source, "XOR-to-OR mutation did not change source bytes.");
HwDesign xorMutant = Design(Extract(TypeName, "XorU32", ["System.UInt32", "System.UInt32"],
    "System.UInt32", xorMutantSource), "XOR-to-OR mutant");
Require(Eval(xorMutant, 0b1100, 0b1010) != specs["XorU32"].Oracle(0b1100, 0b1010),
    "XOR-to-OR mutation was not observable on overlapping bits.");

// Metamorphic checks use the lowered candidate evaluator, independent of the compiled oracle.
foreach (string method in methods)
{
    HwDesign design = designs[method];
    var random = new Random(unchecked((int)0xC0FF_EE00) + Array.IndexOf(methods, method));
    for (int i = 0; i < 2_000; i++)
    {
        uint x = NextUInt(random), y = NextUInt(random);
        Require(Eval(design, x, y) == Eval(design, y, x), method + " violated commutativity.");
        if (method.StartsWith("And", StringComparison.Ordinal))
            Require(Eval(design, x, x) == x, method + " violated x & x = x.");
        else if (method.StartsWith("Or", StringComparison.Ordinal))
            Require(Eval(design, x, 0) == x, method + " violated x | 0 = x.");
        else
            Require(Eval(design, x, x) == 0, method + " violated x ^ x = 0.");
    }
}

PrototypeRoslynCandidateResult effectful = Extract(TypeName, "EffectfulI32",
    ["System.Int32", "System.Int32"], "System.Int32");
Require(effectful.Status == "Refused" || effectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Post-increment operand must be refused by the pure profile.");
bool mixedWidthSignatureRefused = false;
try
{
    _ = Extract(TypeName, "MixedWidthU32",
        ["System.UInt32", "System.UInt32"], "System.UInt32");
}
catch (ArgumentException)
{
    mixedWidthSignatureRefused = true;
}
Require(mixedWidthSignatureRefused,
    "A requested equal-width signature must refuse when the owned source symbol is mixed-width u32/u16.");
bool overloadedRefused = false;
try
{
    PrototypeRoslynCandidateResult overloaded = Extract("FullWidthBitwise.UserDefined.Overloaded", "Xor",
        ["FullWidthBitwise.UserDefined.Bits", "FullWidthBitwise.UserDefined.Bits"],
        "FullWidthBitwise.UserDefined.Bits");
    overloadedRefused = overloaded.Status == "Refused" ||
        overloaded.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused;
}
catch (ArgumentException)
{
    overloadedRefused = true;
}
Require(overloadedRefused,
    "User-defined overloaded XOR must refuse pure scalar lowering.");

Console.WriteLine($"PASS full-width 32-bit bitwise: six exact i32/u32 methods; {checkedPairs} independent C# oracle pairs; alpha-rename and metamorphic checks; XOR→OR mutation detected; effectful, mixed-signature, overloaded forms refused; CandidateOnly/sourceRevision=NotEstablished; strict canonical HWIR/RTL=NotRun.");

void Check(string method, uint left, uint right, Func<uint, uint, uint> oracle)
{
    uint expected = oracle(left, right);
    uint actual = Eval(designs[method], left, right);
    Require(actual == expected,
        $"{method} differs from independent C# oracle at ({left:x8}, {right:x8}): expected {expected:x8}, got {actual:x8}.");
    checkedPairs++;
}

static uint NextUInt(Random random)
{
    Span<byte> bytes = stackalloc byte[4];
    random.NextBytes(bytes);
    return BitConverter.ToUInt32(bytes);
}

static uint Eval(HwDesign design, uint left, uint right)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [module.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Name == "left").Name] = left,
        [module.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Name == "right").Name] = right
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwOperationNode operation:
            {
                BigInteger[] args = operation.Operands.Select(id => values.TryGetValue(id, out BigInteger value)
                    ? value : throw new InvalidOperationException("Missing bitwise operand " + id)).ToArray();
                values[operation.Id] = operation.Opcode switch
                {
                    "and" when args.Length == 2 => args[0] & args[1],
                    "or" when args.Length == 2 => args[0] | args[1],
                    "xor" when args.Length == 2 => args[0] ^ args[1],
                    _ => throw new InvalidOperationException("Unexpected bitwise opcode/arity " + operation.Opcode + "/" + args.Length)
                };
                break;
            }
            case HwOutputDriveNode drive:
                if (drive.OutputPort != "result" || !values.TryGetValue(drive.Value, out BigInteger output))
                    throw new InvalidOperationException("Unexpected or unresolved bitwise output driver.");
                return (uint)(output & uint.MaxValue);
            case HwWireNode:
                throw new InvalidOperationException("Bitwise graph must not contain undriven wires.");
            default:
                throw new InvalidOperationException("Unexpected state/effect node: " + node.GetType().Name);
        }
    }
    throw new InvalidOperationException("Candidate has no bitwise output driver.");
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
        HwOperationNode operation => (object)new
        {
            kind = "operation", id = Ref(operation.Id), operation.Opcode,
            operands = operation.Operands.Select(Ref).ToArray(), type = Type(operation.ResultType),
            overflow = operation.Overflow.ToString(), faults = operation.Faults.ToString()
        },
        HwOutputDriveNode drive => new { kind = "output-drive", output = Ref(drive.OutputPort), value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected node in bitwise graph: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.Select(port => (object)new
        { direction = port.Direction.ToString(), kind = port.Kind.ToString(), type = Type(port.Type) }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}
