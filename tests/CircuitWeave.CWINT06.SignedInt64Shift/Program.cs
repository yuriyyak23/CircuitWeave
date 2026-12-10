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

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string SourcePath = "fixture/SignedInt64Shift.cs";
const string AssemblyName = "CWINT06_SignedInt64Shift";
const string Repository = "urn:circuitweave:test-only:signed-int64-shift";
const string TypeName = "SignedInt64Shift.ExactMethods";
const string Source = """
    namespace SignedInt64Shift;
    public static class ExactMethods
    {
        public static long ShiftAlpha(long value, int count) => value >> count;
        public static long ShiftBeta(long sample, int amount) => sample >> amount;
        public static int CheckedNarrow(long value, int count) => checked((int)(value >> count));
        public static long EffectfulCount(long value, int count) => value >> count++;
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp15);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PinnedRoslynCandidateInputs Inputs(string source = Source)
{
    byte[] bytes = Encoding.UTF8.GetBytes(source);
    return new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, bytes, Sha(bytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
}

PrototypeRoslynCandidateResult Extract(string methodName, string source = Source,
    string returnType = "System.Int64", int resultWidth = 64)
{
    PinnedRoslynCandidateInputs inputs = Inputs(source);
    CSharpCompilation compilation = CSharpCompilation.Create("ExactSymbolProbe",
        [CSharpSyntaxTree.ParseText(source, parseOptions, SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    string[] compileErrors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
        .Select(d => d.ToString()).ToArray();
    Require(compileErrors.Length == 0, "Fixture source did not compile: " + string.Join(" | ", compileErrors));
    IMethodSymbol symbol = compilation.GetTypeByMetadataName(TypeName)?.GetMembers(methodName)
        .OfType<IMethodSymbol>().SingleOrDefault() ?? throw new InvalidOperationException("Exact owned method missing: " + methodName);
    Require(symbol.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
            .SequenceEqual(["System.Int64", "System.Int32"], StringComparer.Ordinal) &&
            RoslynHardwareSymbolFingerprint.CanonicalType(symbol.ReturnType) == returnType,
        methodName + " did not resolve to the exact long(long,int) owned signature and expected result.");

    HardwareBindingSource sourceBinding = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        methodName, ["System.Int64", "System.Int32"], returnType);
    HardwareBindingEntry binding = new()
    {
        BindingId = "s1-signed-int64-shift-" + methodName.ToLowerInvariant(),
        Source = sourceBinding,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "scalar_signed_arithmetic_shift",
            ModuleName = "signed_int64_shift_" + methodName.ToLowerInvariant(),
            ResultWidth = resultWidth, Signedness = "signed",
            Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + methodName + "(System.Int64,System.Int32):" + returnType;
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
}

static HwDesign Candidate(PrototypeRoslynCandidateResult result, string method)
{
    Require(result.Status == "CandidateOnly" && result.SourceRevision == "NotEstablished" &&
        result.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        result.Extraction.CandidateDesign is not null,
        method + " did not produce an admitted CandidateOnly design: " + string.Join("; ",
            result.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return result.Extraction.CandidateDesign!;
}

HwDesign alpha = Candidate(Extract("ShiftAlpha"), "ShiftAlpha");
HwDesign beta = Candidate(Extract("ShiftBeta"), "ShiftBeta");
Require(JsonSerializer.Serialize(Normalized(alpha)) == JsonSerializer.Serialize(Normalized(beta)),
    "Renaming the exact owned method and parameters changed the normalized typed graph.");

HwModule module = alpha.Modules.Single();
HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
HwPortContract output = module.Ports.Single(p => p.Direction == HwPortDirection.Output);
Require(inputs.Length == 2 && inputs.Single(p => p.Type.Width == 64).Type == new HwBitVectorType(64, HwSignedness.Signed) &&
        inputs.Single(p => p.Type.Width == 32).Type == new HwBitVectorType(32, HwSignedness.Signed) &&
        output.Type == new HwBitVectorType(64, HwSignedness.Signed),
    "Candidate ports must preserve signed i64 value, signed i32 count, and signed i64 result.");
HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
Require(operations.Any(o => o.Opcode == "sext" && o.ResultType == new HwBitVectorType(64, HwSignedness.Signed)) &&
        operations.Any(o => o.Opcode == "ashr64_mask6" && o.ResultType == new HwBitVectorType(64) &&
            o.Operands.All(id => operations.FirstOrDefault(x => x.Id == id)?.ResultType == new HwBitVectorType(64) ||
                inputs.Any(p => p.Name == id && p.Type == new HwBitVectorType(64, HwSignedness.Unsigned)))) &&
        operations.Any(o => o.Opcode == "bitcast" && o.ResultType == new HwBitVectorType(64, HwSignedness.Signed) &&
            o.Operands.Any(id => operations.Any(x => x.Id == id && x.Opcode == "ashr64_mask6"))),
    "Candidate must sign-extend count to i64, arithmetic-shift unsigned bit patterns with mask-6 semantics, then bitcast to signed i64.");
Require(operations.All(o => o.Overflow == HwOverflowMode.Wrap && o.Faults == HwFaultSemantics.None) &&
        module.Contract is { Kind: HwModuleKind.Combinational, Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None,
            Timing.LatencyCycles: 0, Timing.InitiationInterval: 1, Timing.ClockDomain: null } &&
        module.Instances.Count == 0 && module.Nodes.All(n => n is not
            (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)),
    "Shift candidate must be pure combinational wrap/no-fault with no state, memory, channels, assertions or instances.");
HwPrototypeValidationResult prototype = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(alpha);
HwPrototypeValidatedDesign candidate = prototype.Validated ??
    throw new InvalidOperationException("The exact shift graph failed Prototype semantic validation.");
Require(prototype.Accepted && candidate.Status == "CandidateOnly" &&
        candidate.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
    "The exact shift graph must pass Prototype semantic revalidation while retaining the source-revision gap.");
PrototypeCandidatePayloadV1 envelope = PrototypeCandidatePayloadV1Codec.Create(candidate);
byte[] envelopeBytes = PrototypeCandidatePayloadV1Codec.Serialize(envelope);
var roundTrip = PrototypeCandidatePayloadV1Codec.Deserialize(envelopeBytes);
Require(roundTrip.Artifact == envelope && roundTrip.Candidate.CandidateDesignDigest == candidate.CandidateDesignDigest,
    "CandidateOnly payload must round-trip and revalidate the exact graph.");
HwValidationResult strict = new FailClosedHardwareIrValidator().Validate(alpha);
Require(!strict.Accepted && strict.Diagnostics.Any(d => d.Code == "HWI0301"),
    "The research source revision must not be promoted into strict canonical admission.");

Func<long, int, long> CompileOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_SignedInt64Shift_" + methodName,
        [CSharpSyntaxTree.ParseText(Source, parseOptions, SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type oracleType = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = oracleType.GetMethod(methodName, [typeof(long), typeof(int)])
        ?? throw new InvalidOperationException("Independent exact C# oracle method missing: " + methodName);
    return method.CreateDelegate<Func<long, int, long>>();
}

static BigInteger Mask64() => (BigInteger.One << 64) - BigInteger.One;
static BigInteger Sign64() => BigInteger.One << 63;
static BigInteger Raw64(long value) => new(unchecked((ulong)value));

static BigInteger Evaluate(HwDesign design, long input, int count,
    string? opcodeMutation = null, bool forceMask5 = false)
{
    HwModule current = design.Modules.Single();
    HwPortContract valuePort = current.Ports.Single(p => p.Direction == HwPortDirection.Input && p.Type.Width == 64);
    HwPortContract countPort = current.Ports.Single(p => p.Direction == HwPortDirection.Input && p.Type.Width == 32);
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        [valuePort.Name] = new(valuePort.Type, Raw64(input)),
        [countPort.Name] = new(countPort.Type, new BigInteger(unchecked((uint)count)))
    };
    foreach (HwNode node in current.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, new(constant.Type, Convert.ToUInt64(constant.BitPattern, 2)));
                break;
            case HwOperationNode operation:
            {
                string opcode = operation.Opcode;
                if (opcodeMutation is not null && operation.Opcode == "ashr64_mask6") opcode = opcodeMutation;
                HwScalarValue[] arguments = operation.Operands.Select(id => values[id]).ToArray();
                HwScalarValue result;
                if (opcode is "ashr64_mask6" or "lshr64_mask6")
                {
                    int amount = (int)(arguments[1].Bits & (forceMask5 ? 31 : 63));
                    BigInteger shifted;
                    if (opcode == "lshr64_mask6") shifted = arguments[0].Bits >> amount;
                    else
                    {
                        BigInteger signed = (arguments[0].Bits & Sign64()) == BigInteger.Zero
                            ? arguments[0].Bits : arguments[0].Bits - (BigInteger.One << 64);
                        shifted = signed >> amount;
                    }
                    result = new(operation.ResultType, shifted & Mask64());
                }
                else
                {
                    result = HwScalarReferenceEvaluator.Evaluate(operation with { Opcode = opcode }, arguments);
                }
                values.Add(operation.Id, result);
                break;
            }
        }
    }
    HwOutputDriveNode drive = current.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[drive.Value].Bits;
}

Func<long, int, long> oracle = CompileOracle("ShiftAlpha");
int checkedVectors = 0;
long[] boundaryValues = [long.MinValue, long.MinValue + 1, -0x4000000000000001L, -2, -1, 0, 1, 2,
    0x4000000000000000L, long.MaxValue - 1, long.MaxValue];
int[] boundaryCounts = [int.MinValue, -1025, -65, -64, -63, -33, -32, -1, 0, 1, 31, 32, 33, 63, 64, 65, 1024, int.MaxValue];
foreach (long value in boundaryValues)
foreach (int count in boundaryCounts)
{
    BigInteger actual = Evaluate(alpha, value, count);
    BigInteger expected = new(unchecked((ulong)oracle(value, count)));
    Require(actual == expected,
        $"HWIR/C# mismatch value=0x{unchecked((ulong)value):x16}, count={count}: 0x{actual:x16} != 0x{expected:x16}.");
    checkedVectors++;
}

ulong rng = 0x9E3779B97F4A7C15UL;
ulong NextUInt64()
{
    rng ^= rng >> 12;
    rng ^= rng << 25;
    rng ^= rng >> 27;
    return rng * 2685821657736338717UL;
}
for (int i = 0; i < 50_000; i++)
{
    long value = unchecked((long)NextUInt64());
    int count = unchecked((int)NextUInt64());
    BigInteger actual = Evaluate(alpha, value, count);
    BigInteger expected = new(unchecked((ulong)oracle(value, count)));
    Require(actual == expected,
        $"Deterministic C# oracle mismatch index={i}, value=0x{unchecked((ulong)value):x16}, count={count}.");
    checkedVectors++;
}

int wrapChecks = 0;
foreach (long value in boundaryValues)
for (int count = -32; count < 32; count++)
{
    Require(Evaluate(alpha, value, count) == Evaluate(alpha, value, count + 64),
        $"C# count mask-6 equivalence failed value=0x{unchecked((ulong)value):x16}, count={count} vs {count + 64}.");
    wrapChecks++;
}

static bool Differs(Func<long, int, long> oracle, Func<long, int, BigInteger> evaluate,
    IEnumerable<long> values, IEnumerable<int> counts)
{
    foreach (long value in values)
    foreach (int count in counts)
        if (evaluate(value, count) != new BigInteger(unchecked((ulong)oracle(value, count)))) return true;
    return false;
}

Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count, opcodeMutation: "lshr64_mask6"),
        boundaryValues, boundaryCounts),
    "Logical-right-shift mutation was not detected.");
Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count, forceMask5: true),
        boundaryValues, boundaryCounts),
    "Five-bit shift-count mask mutation was not detected.");

foreach (string method in new[] { "CheckedNarrow", "EffectfulCount" })
{
    PrototypeRoslynCandidateResult refused = Extract(method,
        returnType: method == "CheckedNarrow" ? "System.Int32" : "System.Int64",
        resultWidth: method == "CheckedNarrow" ? 32 : 64);
    Require(refused.Status != "CandidateOnly" || refused.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
            refused.Extraction.CandidateDesign is null,
        method + " must refuse the checked/effectful form.");
}

Console.WriteLine($"PASS signed Int64 arithmetic shift: i64 value + i32 count → sext/count normalization → ashr64_mask6 → i64; {checkedVectors} independent C# vectors; {wrapChecks} count-wrap checks; logical-shift/mask mutations detected; checked/effectful refusals; CandidateOnly.");

static object Normalized(HwDesign design)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, string> canonicalIds = module.Nodes.Select((node, i) =>
            (node.Id, CanonicalId: "n" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        .ToDictionary(x => x.Id, x => x.CanonicalId, StringComparer.Ordinal);
    HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input)
        .OrderBy(p => p.Type.Width).ThenBy(p => p.Type.Signedness).ToArray();
    for (int i = 0; i < inputs.Length; i++) canonicalIds.Add(inputs[i].Name, "arg" + i);
    foreach (HwPortContract output in module.Ports.Where(p => p.Direction == HwPortDirection.Output))
        canonicalIds.Add(output.Name, "result");
    string Ref(string id) => canonicalIds.TryGetValue(id, out string? canonical) ? canonical : "external:" + id;
    object[] nodes = module.Nodes.Select(node => node switch
    {
        HwConstantNode c => (object)new { kind = "const", id = Ref(c.Id), type = c.Type, c.BitPattern },
        HwOperationNode op => new { kind = "operation", id = Ref(op.Id), op.Opcode,
            operands = op.Operands.Select(Ref).ToArray(), op.ResultType, op.Overflow, op.Faults },
        HwOutputDriveNode drive => new { kind = "output", output = drive.OutputPort, value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected candidate node: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(p => p.Direction).ThenBy(p => p.Type.Width)
        .Select(p => (object)new { p.Direction, p.Type }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}


