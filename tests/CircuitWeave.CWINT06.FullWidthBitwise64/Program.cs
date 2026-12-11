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

const string SourcePath = "fixture/FullWidthBitwise64.cs";
const string AssemblyName = "CWINT06_FullWidthBitwise64";
const string Repository = "urn:circuitweave:test-only:full-width-bitwise64";
const string TypeName = "FullWidthBitwise.Bitwise";
const string RenamedType = "RenamedBits.Ops";
const string Source = """
    namespace FullWidthBitwise
    {
    public static class Bitwise
    {
        public static long AndI64(long left, long right) => left & right;
        public static long OrI64(long left, long right) => left | right;
        public static long XorI64(long left, long right) => left ^ right;
        public static ulong AndU64(ulong left, ulong right) => left & right;
        public static ulong OrU64(ulong left, ulong right) => left | right;
        public static ulong XorU64(ulong left, ulong right) => left ^ right;
        // Held-out composition of already admitted pure u64 bitwise operations.
        public static ulong ComposeU64(ulong left, ulong right) => (left ^ right) | (left & right);
        public static long EffectfulI64(long left, long right) => left++ ^ right;
        public static ulong MixedWidthU64(ulong left, uint right) => left ^ right;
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
            public static long Toggle(long lhs, long rhs) => lhs ^ rhs;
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
        "System.Int64" or "System.UInt64" => 64,
        _ => 0
    };
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational",
            SemanticId = "test-only-full-width-bitwise64",
            ModuleName = "bitwise_" + methodName.ToLowerInvariant(),
            ResultWidth = resultWidth,
            Signedness = returnType == "System.Int64" ? "signed" : "unsigned",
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

string[] methods = ["AndI64", "OrI64", "XorI64", "AndU64", "OrU64", "XorU64"];
Dictionary<string, (string Type, string Scalar, HwSignedness Signedness, Func<ulong, ulong, ulong> Oracle)> specs =
    new(StringComparer.Ordinal)
    {
        ["AndI64"] = ("System.Int64", "i64", HwSignedness.Signed, (a, b) => unchecked((ulong)(unchecked((long)a) & unchecked((long)b)))),
        ["OrI64"] = ("System.Int64", "i64", HwSignedness.Signed, (a, b) => unchecked((ulong)(unchecked((long)a) | unchecked((long)b)))),
        ["XorI64"] = ("System.Int64", "i64", HwSignedness.Signed, (a, b) => unchecked((ulong)(unchecked((long)a) ^ unchecked((long)b)))),
        ["AndU64"] = ("System.UInt64", "u64", HwSignedness.Unsigned, (a, b) => a & b),
        ["OrU64"] = ("System.UInt64", "u64", HwSignedness.Unsigned, (a, b) => a | b),
        ["XorU64"] = ("System.UInt64", "u64", HwSignedness.Unsigned, (a, b) => a ^ b)
    };
Dictionary<string, HwDesign> designs = methods.ToDictionary(method => method,
    method => Design(Extract(TypeName, method,
        [specs[method].Type, specs[method].Type], specs[method].Type), method), StringComparer.Ordinal);
HwDesign renamedXor = Design(Extract(RenamedType, "Toggle", ["System.Int64", "System.Int64"], "System.Int64"), "Toggle");
HwDesign composed = Design(Extract(TypeName, "ComposeU64", ["System.UInt64", "System.UInt64"], "System.UInt64"), "ComposeU64");
Require(composed.Modules.Single().Nodes.OfType<HwOperationNode>().Count() == 3,
    "Held-out composition must remain three typed operations rather than a whole-method special case.");
HwOperationNode[] composedOperations = composed.Modules.Single().Nodes.OfType<HwOperationNode>().ToArray();
Require(composedOperations.All(operation => operation.ResultType == new HwBitVectorType(64, HwSignedness.Unsigned) &&
        operation.Overflow == HwOverflowMode.Wrap && operation.Faults == HwFaultSemantics.None) &&
        composed.Modules.Single().Nodes.All(node => node is not
            (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
        composed.Modules.Single().Instances.Count == 0,
    "Composed u64 graph must preserve widths and remain pure, combinational, and fault-free.");

foreach ((string method, HwDesign design) in designs)
{
    (string _, string scalar, HwSignedness signedness, _) = specs[method];
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs.All(port => port.Type == new HwBitVectorType(64, signedness)) &&
            output.Type == new HwBitVectorType(64, signedness),
        method + " failed to preserve exact " + scalar + " inputs/result.");
    HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
    string expectedOpcode = method.StartsWith("And", StringComparison.Ordinal) ? "and" :
        method.StartsWith("Or", StringComparison.Ordinal) ? "or" : "xor";
    Require(operations.Length == 1 && operations[0].Opcode == expectedOpcode &&
            operations[0].ResultType == new HwBitVectorType(64, signedness) &&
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
Require(JsonSerializer.Serialize(Normalized(designs["XorI64"])) ==
        JsonSerializer.Serialize(Normalized(renamedXor)),
    "Alpha-renamed type/method/parameter names changed the normalized XOR graph.");
Require(JsonSerializer.Serialize(Normalized(designs["XorI64"])) !=
        JsonSerializer.Serialize(Normalized(designs["XorU64"])),
    "Changing XOR from signed i64 to unsigned u64 must alter the typed graph.");

string signednessMutantSource = Source.Replace(
    "public static ulong XorU64(ulong left, ulong right) => left ^ right;",
    "public static long XorU64(long left, long right) => left ^ right;", StringComparison.Ordinal);
Require(signednessMutantSource != Source, "i64/u64 type mutation did not change source bytes.");
HwDesign signednessMutant = Design(Extract(TypeName, "XorU64", ["System.Int64", "System.Int64"],
    "System.Int64", signednessMutantSource), "u64-to-i64 signedness mutant");
Require(JsonSerializer.Serialize(Normalized(signednessMutant)) ==
        JsonSerializer.Serialize(Normalized(designs["XorI64"])) &&
        JsonSerializer.Serialize(Normalized(signednessMutant)) !=
        JsonSerializer.Serialize(Normalized(designs["XorU64"])),
    "Source type mutation did not change the graph's signedness from u64 to i64.");

var oracleReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(path => MetadataReference.CreateFromFile(path));
var oracleCompilation = CSharpCompilation.Create("FullWidthBitwise64Oracle",
    [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
    oracleReferences,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
using var oracleBytes = new MemoryStream();
EmitResult oracleEmit = oracleCompilation.Emit(oracleBytes);
Require(oracleEmit.Success, "Independent oracle did not compile: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleBytes.ToArray());
Type oracleType = oracleAssembly.GetType(TypeName, throwOnError: true)!;
Func<ulong, ulong, ulong> composeOracle = oracleType.GetMethod("ComposeU64", BindingFlags.Public | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
Dictionary<string, Func<ulong, ulong, ulong>> oracleMethods = methods.ToDictionary(method => method,
    method =>
    {
        Type argType = specs[method].Type == "System.Int64" ? typeof(long) : typeof(ulong);
        MethodInfo info = oracleType.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!;
        Delegate typed = info.CreateDelegate(argType == typeof(long) ? typeof(Func<long, long, long>) : typeof(Func<ulong, ulong, ulong>));
        return method.EndsWith("I64", StringComparison.Ordinal)
            ? (Func<ulong, ulong, ulong>)((a, b) => unchecked((ulong)((Func<long, long, long>)typed)(unchecked((long)a), unchecked((long)b))))
            : (Func<ulong, ulong, ulong>)typed;
    }, StringComparer.Ordinal);

ulong[] edges = [0, 1, 0x7fff_ffff_ffff_ffff, 0x8000_0000_0000_0000, 0xffff_ffff_ffff_ffff, 0xaaaa_aaaa_aaaa_aaaa, 0x5555_5555_5555_5555];
int checkedPairs = 0;
foreach (string method in methods)
{
    Func<ulong, ulong, ulong> oracle = oracleMethods[method];
    foreach (ulong left in edges)
    foreach (ulong right in edges)
    {
        Check(method, left, right, oracle);
    }
    var random = new Random(0xB17_3200 + Array.IndexOf(methods, method));
    for (int i = 0; i < 20_000; i++)
        Check(method, NextULong(random), NextULong(random), oracle);
}

// The composed shape reuses XOR/OR/AND without introducing new effects or widths.
var composeRandom = new Random(unchecked((int)0xC05E_0064));
for (int i = 0; i < 20_049; i++)
{
    ulong left = i < edges.Length ? edges[i] : NextULong(composeRandom);
    ulong right = i < edges.Length ? edges[(i + 1) % edges.Length] : NextULong(composeRandom);
    ulong actual = Eval(composed, left, right);
    Require(actual == composeOracle(left, right), $"ComposeU64 mismatch at ({left:x16}, {right:x16}).");
    checkedPairs++;
}
string composedMutationSource = Source.Replace("(left ^ right) | (left & right)",
    "(left & right) | (left & right)", StringComparison.Ordinal);
HwDesign composedMutation = Design(Extract(TypeName, "ComposeU64", ["System.UInt64", "System.UInt64"],
    "System.UInt64", composedMutationSource), "ComposeU64 XOR-to-AND mutation");
Require(Eval(composedMutation, 0xC0, 0xA0) != composeOracle(0xC0, 0xA0),
    "Held-out composition XOR-to-AND mutation was not observable.");

// Mutation: XOR accidentally lowered as OR. Chosen overlapping masks distinguish the operators.
string xorMutantSource = Source.Replace("public static ulong XorU64(ulong left, ulong right) => left ^ right;",
    "public static ulong XorU64(ulong left, ulong right) => left | right;", StringComparison.Ordinal);
Require(xorMutantSource != Source, "XOR-to-OR mutation did not change source bytes.");
HwDesign xorMutant = Design(Extract(TypeName, "XorU64", ["System.UInt64", "System.UInt64"],
    "System.UInt64", xorMutantSource), "XOR-to-OR mutant");
Require(Eval(xorMutant, 0x0000_0000_0000_00c0, 0x0000_0000_0000_00a0) != specs["XorU64"].Oracle(0x0000_0000_0000_00c0, 0x0000_0000_0000_00a0),
    "XOR-to-OR mutation was not observable on overlapping bits.");

// Metamorphic checks use the lowered candidate evaluator, independent of the compiled oracle.
foreach (string method in methods)
{
    HwDesign design = designs[method];
    var random = new Random(unchecked((int)0xC0FF_EE00) + Array.IndexOf(methods, method));
    for (int i = 0; i < 2_000; i++)
    {
        ulong x = NextULong(random), y = NextULong(random);
        Require(Eval(design, x, y) == Eval(design, y, x), method + " violated commutativity.");
        if (method.StartsWith("And", StringComparison.Ordinal))
            Require(Eval(design, x, x) == x, method + " violated x & x = x.");
        else if (method.StartsWith("Or", StringComparison.Ordinal))
            Require(Eval(design, x, 0) == x, method + " violated x | 0 = x.");
        else
            Require(Eval(design, x, x) == 0, method + " violated x ^ x = 0.");
    }
}

PrototypeRoslynCandidateResult effectful = Extract(TypeName, "EffectfulI64",
    ["System.Int64", "System.Int64"], "System.Int64");
Require(effectful.Status == "Refused" || effectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Post-increment operand must be refused by the pure profile.");
bool mixedWidthSignatureRefused = false;
try
{
    _ = Extract(TypeName, "MixedWidthU64",
        ["System.UInt64", "System.UInt64"], "System.UInt64");
}
catch (ArgumentException)
{
    mixedWidthSignatureRefused = true;
}
Require(mixedWidthSignatureRefused,
    "A requested equal-width signature must refuse when the owned source symbol is mixed-width u64/u32.");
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

Console.WriteLine($"PASS full-width 64-bit bitwise/composition: six exact i64/u64 methods plus held-out composed u64; {checkedPairs} independent C# oracle pairs; alpha-rename and metamorphic checks; XOR→OR mutation detected; effectful, mixed-signature, overloaded forms refused; CandidateOnly/sourceRevision=NotEstablished; strict canonical HWIR/RTL=NotRun.");

void Check(string method, ulong left, ulong right, Func<ulong, ulong, ulong> oracle)
{
    ulong expected = oracle(left, right);
    ulong actual = Eval(designs[method], left, right);
    Require(actual == expected,
    $"{method} differs from independent C# oracle at ({left:x16}, {right:x16}): expected {expected:x16}, got {actual:x16}.");
    checkedPairs++;
}

static ulong NextULong(Random random)
{
    Span<byte> bytes = stackalloc byte[8];
    random.NextBytes(bytes);
    return BitConverter.ToUInt64(bytes);
}

static ulong Eval(HwDesign design, ulong left, ulong right)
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
                return (ulong)(output & ulong.MaxValue);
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
