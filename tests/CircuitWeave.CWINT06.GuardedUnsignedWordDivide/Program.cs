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

const string SourcePath = "fixture/UnsignedWordDivision.cs";
const string AssemblyName = "CWINT06_GuardedUnsignedWordDivide";
const string Repository = "urn:circuitweave:test-only:guarded-unsigned-word-divide";
const string AlphaType = "UnsignedWord.Alpha";
const string BetaType = "RenamedUnsignedWord.Beta";
const string Source = """
    namespace UnsignedWord
    {
        public static class Alpha
        {
            private static ulong Extend(uint value) => unchecked((ulong)(long)(int)value);
            public static ulong Quotient(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)dividend);
                uint lowDivisor = unchecked((uint)divisor);
                if (lowDivisor == 0) return ulong.MaxValue;
                uint quotient = lowDividend / lowDivisor;
                return Extend(quotient);
            }
            public static ulong WrongZeroFallback(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)dividend);
                uint lowDivisor = unchecked((uint)divisor);
                if (lowDivisor == 0) return ulong.MaxValue - 1;
                uint quotient = lowDividend / lowDivisor;
                return Extend(quotient);
            }
            public static ulong WrongLowWord(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)(dividend >> 1));
                uint lowDivisor = unchecked((uint)divisor);
                if (lowDivisor == 0) return ulong.MaxValue;
                uint quotient = lowDividend / lowDivisor;
                return Extend(quotient);
            }
            public static ulong WrongZeroGuard(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)dividend);
                uint lowDivisor = unchecked((uint)divisor);
                if (lowDivisor == 1) return ulong.MaxValue;
                uint quotient = lowDividend / lowDivisor;
                return Extend(quotient);
            }
            public static ulong WrongExtension(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)dividend);
                uint lowDivisor = unchecked((uint)divisor);
                if (lowDivisor == 0) return ulong.MaxValue;
                uint quotient = lowDividend / lowDivisor;
                return quotient;
            }
            public static ulong Unguarded(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)dividend);
                uint lowDivisor = unchecked((uint)divisor);
                uint quotient = lowDividend / lowDivisor;
                return Extend(quotient);
            }
            public static ulong Effectful(ulong dividend, ulong divisor)
            {
                uint lowDividend = unchecked((uint)dividend);
                uint lowDivisor = unchecked((uint)divisor);
                if (lowDivisor == 0) return ulong.MaxValue;
                uint quotient = lowDividend / lowDivisor;
                return Extend(quotient++);
            }
        }
    }
    namespace RenamedUnsignedWord
    {
        public static class Beta
        {
            private static ulong Widen(uint word) => unchecked((ulong)(long)(int)word);
            public static ulong Ratio(ulong numerator, ulong denominator)
            {
                uint n = unchecked((uint)numerator);
                uint d = unchecked((uint)denominator);
                if (d == 0) return ulong.MaxValue;
                uint q = n / d;
                return Widen(q);
            }
        }
    }
    """;

byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt", roslynVersion);
var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
    [(SourcePath, sourceBytes, Sha(sourceBytes))],
    [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
    languageVersion: "15.0", outputType: "Library");

PrototypeRoslynCandidateResult Extract(string typeName, string methodName,
    string[] parameterNames, string sourceText = Source)
{
    byte[] bytes = Encoding.UTF8.GetBytes(sourceText);
    var methodInputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, bytes, Sha(bytes))],
        [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = methodInputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, ["System.UInt64", "System.UInt64"], "System.UInt64");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-guarded-unsigned-word-divide",
            ModuleName = "quotient_" + methodName.ToLowerInvariant(), ResultWidth = 64,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = $"{typeName}.{methodName}(System.UInt64,System.UInt64):System.UInt64";
    HardwareSourceRequest request = methodInputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(methodInputs).ExtractPrototypeCandidate(request, binding);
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

HwDesign alpha = Design(Extract(AlphaType, "Quotient", ["dividend", "divisor"]), "Quotient");
HwDesign beta = Design(Extract(BetaType, "Ratio", ["numerator", "denominator"]), "Ratio");
Require(JsonSerializer.Serialize(Normalized(alpha)) == JsonSerializer.Serialize(Normalized(beta)),
    "Method/type/parameter/helper alpha-renaming changed the typed unsigned word-division graph.");
HwModule module = alpha.Modules.Single();
HwPortContract[] ports = module.Ports.ToArray();
HwPortContract[] inputsPorts = ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
HwPortContract outputPort = ports.Single(port => port.Direction == HwPortDirection.Output);
Require(inputsPorts.Length == 2 && inputsPorts.All(port => port.Type == new HwBitVectorType(64, HwSignedness.Unsigned)) &&
        outputPort.Type == new HwBitVectorType(64, HwSignedness.Unsigned),
    "The source contract must preserve u64 inputs and the u64 result.");
HwOperationNode division = module.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "divuw32_divzero_ones");
Require(division.ResultType == new HwBitVectorType(32, HwSignedness.Unsigned) &&
        division.Overflow == HwOverflowMode.Wrap && division.Faults == HwFaultSemantics.None,
    "The exact lowering must retain total unsigned u32 quotient semantics without HW faults.");
Require(module.Nodes.All(node => node is not
            (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) && module.Instances.Count == 0,
    "Unsigned word division must remain pure combinational with no state/effect nodes.");

var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(alpha);
Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
    "Prototype candidate validation failed: " + string.Join("; ", validation.Diagnostics.Select(d => d.Code)));
byte[] payload = PrototypeCandidatePayloadV1Codec.Serialize(
    PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payload);
Require(payload.AsSpan().SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
        decoded.Candidate.Status == "CandidateOnly",
    "CandidateOnly payload did not round-trip byte-exactly.");

Func<ulong, ulong, ulong> oracle = CompileOracle("Quotient");
ulong[] edges = [0, 1, 2, uint.MaxValue, (ulong)uint.MaxValue + 1, 1UL << 31,
    1UL << 32, (1UL << 32) + 1, 1UL << 63, ulong.MaxValue];
long vectors = 0;
foreach (ulong left in edges)
foreach (ulong right in edges)
{
    CheckBoth(alpha, beta, left, right, oracle);
    vectors++;
}
Require(Evaluate(alpha, 0x8000_0000UL, 1) == 0xffff_ffff_8000_0000UL,
    "A quotient with bit 31 set must use the source's signed-word extension semantics.");
var random = new Random(unchecked((int)0xD1_32_5EED));
byte[] randomBytes = new byte[16];
for (int i = 0; i < 50_000; i++)
{
    random.NextBytes(randomBytes);
    ulong left = BinaryPrimitives.ReadUInt64LittleEndian(randomBytes.AsSpan(0, 8));
    ulong right = BinaryPrimitives.ReadUInt64LittleEndian(randomBytes.AsSpan(8, 8));
    CheckBoth(alpha, beta, left, right, oracle);
    vectors++;
}

foreach ((string method, string[] parameters) in new[]
         {
             ("WrongZeroFallback", new[] { "dividend", "divisor" }),
             ("WrongLowWord", new[] { "dividend", "divisor" }),
             ("WrongZeroGuard", new[] { "dividend", "divisor" }),
             ("WrongExtension", new[] { "dividend", "divisor" }),
             ("Unguarded", new[] { "dividend", "divisor" }),
             ("Effectful", new[] { "dividend", "divisor" })
         })
{
    PrototypeRoslynCandidateResult refused = Extract(AlphaType, method, parameters);
    Require(refused.Status == "Refused" && refused.SourceRevision == "NotEstablished" &&
            refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            refused.Extraction.CandidateDesign is null,
        method + " must refuse without a CandidateOnly design.");
}

Console.WriteLine($"PASS generic guarded unsigned u64/u64 word division: {vectors} alpha/beta oracle pairs; low-u32 quotient, zero fallback, signed extension, rename and byte-exact CandidateOnly payload verified; wrong fallback/low-word/guard/extension, unguarded and effectful forms refused; pure u32 div, no overflow/fault/state.");

void CheckBoth(HwDesign first, HwDesign second, ulong a, ulong b, Func<ulong, ulong, ulong> compiledOracle)
{
    ulong expected = compiledOracle(a, b);
    Require(Evaluate(first, a, b) == expected,
        $"Quotient mismatch for {a}/{b}: 0x{Evaluate(first, a, b):X16} != 0x{expected:X16}");
    Require(Evaluate(second, a, b) == expected,
        $"Renamed Ratio mismatch for {a}/{b}: 0x{Evaluate(second, a, b):X16} != 0x{expected:X16}");
}

Func<ulong, ulong, ulong> CompileOracle(string methodName)
{
    MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    CSharpCompilation compilation = CSharpCompilation.Create("UnsignedWordDivisionOracle",
        [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(AlphaType, throwOnError: true)!;
    return type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!
        .CreateDelegate<Func<ulong, ulong, ulong>>();
}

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

static ulong Evaluate(HwDesign design, ulong a, ulong b)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(inputs.Length == 2, "Expected two input ports.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [inputs[0].Name] = a,
        [inputs[1].Name] = b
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
                values[operation.Id] = operation.Opcode switch
                {
                    "eq" when operands.Length == 2 => operands[0].Bits == operands[1].Bits ? BigInteger.One : BigInteger.Zero,
                    "mux" when operands.Length == 3 => operands[0].Bits != BigInteger.Zero ? operands[1].Bits : operands[2].Bits,
                    _ => HwScalarReferenceEvaluator.Evaluate(operation, operands).Bits
                };
                break;
            }
            case HwMuxNode mux:
                values[mux.Id] = values[mux.Condition] != BigInteger.Zero ?
                    values[mux.WhenTrue] : values[mux.WhenFalse];
                break;
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name);
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return (ulong)values[output.Value];
}

static HwBitVectorType TypeOf(HwModule module, string id) =>
    module.Ports.FirstOrDefault(port => port.Name == id)?.Type ??
    module.Nodes.OfType<HwConstantNode>().FirstOrDefault(constant => constant.Id == id)?.Type ??
    module.Nodes.OfType<HwOperationNode>().FirstOrDefault(operation => operation.Id == id)?.ResultType ??
    module.Nodes.OfType<HwMuxNode>().FirstOrDefault(mux => mux.Id == id)?.ResultType ??
    throw new InvalidDataException("Unknown operand type " + id);
