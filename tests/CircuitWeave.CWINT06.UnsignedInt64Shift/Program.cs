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

const string SourcePath = "fixture/UnsignedInt64Shift.cs";
const string AssemblyName = "CWINT06_UnsignedInt64Shift";
const string Repository = "urn:circuitweave:test-only:unsigned-int64-shift";
const string TypeName = "UnsignedInt64Shift.ExactMethods";
const string Source = """
    namespace UnsignedInt64Shift;
    public static class ExactMethods
    {
        public static ulong ShiftAlpha(ulong value, int count) => value >> count;
        public static ulong ShiftBeta(ulong sample, int amount) => sample >> amount;
        public static int CheckedNarrow(ulong value, int count) => checked((int)(value >> count));
        public static ulong EffectfulCount(ulong value, int count) => value >> count++;
        public static long WrongSignature(long value, int count) => value >> count;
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
    string returnType = "System.UInt64", int resultWidth = 64,
    string resultSignedness = "unsigned", bool exactSymbolMustExist = true)
{
    PinnedRoslynCandidateInputs inputs = Inputs(source);
    CSharpCompilation compilation = CSharpCompilation.Create("ExactUnsignedShiftProbe",
        [CSharpSyntaxTree.ParseText(source, parseOptions, SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    string[] compileErrors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
        .Select(d => d.ToString()).ToArray();
    Require(compileErrors.Length == 0, "Fixture source did not compile: " + string.Join(" | ", compileErrors));
    IMethodSymbol? symbol = compilation.GetTypeByMetadataName(TypeName)?.GetMembers(methodName)
        .OfType<IMethodSymbol>().SingleOrDefault();
    if (exactSymbolMustExist)
    {
        Require(symbol is not null, "Exact owned method is missing: " + methodName);
        Require(symbol!.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                .SequenceEqual(["System.UInt64", "System.Int32"], StringComparer.Ordinal) &&
                RoslynHardwareSymbolFingerprint.CanonicalType(symbol.ReturnType) == returnType,
            methodName + " did not resolve to the requested ulong(ulong,int) owned signature.");
    }

    HardwareBindingSource sourceBinding = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        methodName, ["System.UInt64", "System.Int32"], returnType);
    HardwareBindingEntry binding = new()
    {
        BindingId = "s1-unsigned-int64-shift-" + methodName.ToLowerInvariant(),
        Source = sourceBinding,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "scalar_unsigned_logical_shift",
            ModuleName = "unsigned_int64_shift_" + methodName.ToLowerInvariant(),
            ResultWidth = resultWidth, Signedness = resultSignedness,
            Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + methodName + "(System.UInt64,System.Int32):" + returnType;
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
HwPortContract valuePort = inputs.Single(p => p.Type.Width == 64);
HwPortContract countPort = inputs.Single(p => p.Type.Width == 32);
HwPortContract output = module.Ports.Single(p => p.Direction == HwPortDirection.Output);
var u64 = new HwBitVectorType(64, HwSignedness.Unsigned);
var i32 = new HwBitVectorType(32, HwSignedness.Signed);
Require(inputs.Length == 2 && valuePort.Type == u64 && countPort.Type == i32 && output.Type == u64,
    "Candidate ports must preserve unsigned u64 value, signed i32 count, and unsigned u64 result.");
HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
HwOperationNode shift = operations.Single(o => o.Opcode == "lshr64_mask6");
HwOperationNode countCast = operations.Single(o => o.Opcode == "bitcast" && o.ResultType == u64);
HwOperationNode countExtend = operations.Single(o => o.Opcode == "sext" &&
    o.ResultType == new HwBitVectorType(64, HwSignedness.Signed));
Require(shift.ResultType == u64 && shift.Operands.Count == 2 && shift.Operands[0] == valuePort.Name &&
        shift.Operands[1] == countCast.Id && countCast.Operands.SequenceEqual([countExtend.Id]) &&
        countExtend.Operands.SequenceEqual([countPort.Name]),
    "Expected typed i32 count sign-extension/bitcast and unsigned lshr64_mask6 with u64 result.");
Require(operations.All(o => o.Overflow == HwOverflowMode.Wrap && o.Faults == HwFaultSemantics.None) &&
        module.Contract is { Kind: HwModuleKind.Combinational, Overflow: HwOverflowMode.Wrap,
            Faults: HwFaultSemantics.None, Timing.LatencyCycles: 0, Timing.InitiationInterval: 1,
            Timing.ClockDomain: null } && module.Instances.Count == 0 && module.Nodes.All(n => n is not
            (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)),
    "Shift candidate must be pure combinational wrap/no-fault with no state, memory, channels, assertions or instances.");

HwPrototypeValidationResult prototype = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(alpha);
HwPrototypeValidatedDesign candidate = prototype.Validated ??
    throw new InvalidOperationException("Exact unsigned shift graph failed Prototype semantic validation.");
Require(prototype.Accepted && candidate.Status == "CandidateOnly" &&
        candidate.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
    "Exact shift graph must pass Prototype semantic revalidation while retaining the source-revision gap.");
PrototypeCandidatePayloadV1 envelope = PrototypeCandidatePayloadV1Codec.Create(candidate);
byte[] envelopeBytes = PrototypeCandidatePayloadV1Codec.Serialize(envelope);
var roundTrip = PrototypeCandidatePayloadV1Codec.Deserialize(envelopeBytes);
Require(roundTrip.Artifact == envelope && roundTrip.Candidate.CandidateDesignDigest == candidate.CandidateDesignDigest,
    "CandidateOnly payload must round-trip and revalidate the exact graph.");
HwValidationResult strict = new FailClosedHardwareIrValidator().Validate(alpha);
Require(!strict.Accepted && strict.Diagnostics.Any(d => d.Code == "HWI0301"),
    "Research source revision must not be promoted into strict canonical admission.");
Console.WriteLine($"pins: source={Sha(Encoding.UTF8.GetBytes(Source))} ({Encoding.UTF8.GetByteCount(Source)} B); corelib={Sha(coreBytes)} ({coreBytes.Length} B); roslyn={typeof(CSharpCompilation).Assembly.GetName().Version}; candidateDesignDigest={candidate.CandidateDesignDigest}; payload={Sha(envelopeBytes)} ({envelopeBytes.Length} B); status=CandidateOnly; strict=Refused:HWI0301.");

Func<ulong, int, ulong> oracle = CompileOracle("ShiftAlpha");
ulong[] boundaryValues = BuildBoundaryValues();
int[] boundaryCounts = Enumerable.Range(-129, 259).Concat([int.MinValue, int.MaxValue])
    .Distinct().Order().ToArray();
int checkedVectors = 0;
foreach (ulong value in boundaryValues)
foreach (int count in boundaryCounts)
{
    BigInteger actual = Evaluate(alpha, value, count);
    BigInteger expected = new(oracle(value, count));
    Require(actual == expected,
        $"HWIR/C# mismatch value=0x{value:x16}, count={count}: 0x{actual:x16} != 0x{expected:x16}.");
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
    ulong value = NextUInt64();
    int count = unchecked((int)NextUInt64());
    BigInteger actual = Evaluate(alpha, value, count);
    BigInteger expected = new(oracle(value, count));
    Require(actual == expected,
        $"Deterministic C# oracle mismatch index={i}, value=0x{value:x16}, count={count}.");
    checkedVectors++;
}

int wrapChecks = 0;
foreach (ulong value in boundaryValues)
for (int count = -32; count < 32; count++)
{
    Require(Evaluate(alpha, value, count) == Evaluate(alpha, value, count + 64),
        $"C# count mask-6 equivalence failed value=0x{value:x16}, count={count} vs {count + 64}.");
    wrapChecks++;
}

Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count,
            opcodeMutation: "ashr64_mask6"), boundaryValues, boundaryCounts),
    "Arithmetic-right-shift mutation was not detected.");
Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count,
            forceMask5: true), boundaryValues, boundaryCounts),
    "Five-bit shift-count mask mutation was not detected.");

PrototypeRoslynCandidateResult checkedNarrow = Extract("CheckedNarrow", returnType: "System.Int32",
    resultWidth: 32, resultSignedness: "signed");
Require(IsRefused(checkedNarrow), "Checked narrowing to int must refuse this slice.");
PrototypeRoslynCandidateResult effectfulCount = Extract("EffectfulCount");
Require(IsRefused(effectfulCount), "Incrementing the shift count must refuse this pure slice.");
bool wrongSignatureRefused = false;
try
{
    Inputs().DescribeSource(Repository, "NotEstablished", TypeName, "WrongSignature",
        ["System.UInt64", "System.Int32"], "System.UInt64");
}
catch (ArgumentException)
{
    wrongSignatureRefused = true;
}
Require(wrongSignatureRefused, "A signed long signature must not bind to the requested ulong symbol.");

Console.WriteLine($"PASS unsigned Int64 logical shift: u64 value + i32 count → sext/bitcast/count normalization → lshr64_mask6 → u64; {checkedVectors} independent C# vectors; {wrapChecks} count-wrap checks; arithmetic-shift/mask-5 mutations detected; wrong-signature/checked/effectful refusals; CandidateOnly; strict HWI0301 preserved.");

static bool IsRefused(PrototypeRoslynCandidateResult result) =>
    result.Status != "CandidateOnly" || result.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
    result.Extraction.CandidateDesign is null;

static ulong[] BuildBoundaryValues()
{
    List<ulong> result =
    [
        0UL, 1UL, ulong.MaxValue, ulong.MaxValue - 1, 0xAAAAAAAAAAAAAAAAUL,
        0x5555555555555555UL
    ];
    for (int bit = 0; result.Count < 64; bit++) result.Add(1UL << bit);
    return result.ToArray();
}

Func<ulong, int, ulong> CompileOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_UnsignedInt64Shift_" + methodName,
        [CSharpSyntaxTree.ParseText(Source, parseOptions, SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type oracleType = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = oracleType.GetMethod(methodName, [typeof(ulong), typeof(int)])
        ?? throw new InvalidOperationException("Independent exact C# oracle method missing: " + methodName);
    return method.CreateDelegate<Func<ulong, int, ulong>>();
}

static BigInteger Mask64() => (BigInteger.One << 64) - BigInteger.One;

static BigInteger Evaluate(HwDesign design, ulong input, int count,
    string? opcodeMutation = null, bool forceMask5 = false)
{
    HwModule current = design.Modules.Single();
    HwPortContract valuePort = current.Ports.Single(p => p.Direction == HwPortDirection.Input && p.Type.Width == 64);
    HwPortContract countPort = current.Ports.Single(p => p.Direction == HwPortDirection.Input && p.Type.Width == 32);
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        [valuePort.Name] = new(valuePort.Type, new BigInteger(input)),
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
                if (opcodeMutation is not null && operation.Opcode == "lshr64_mask6") opcode = opcodeMutation;
                HwScalarValue[] arguments = operation.Operands.Select(id => values[id]).ToArray();
                HwScalarValue result;
                if (opcode is "ashr64_mask6" or "lshr64_mask6")
                {
                    int amount = (int)(arguments[1].Bits & (forceMask5 ? 31 : 63));
                    BigInteger shifted;
                    if (opcode == "lshr64_mask6") shifted = arguments[0].Bits >> amount;
                    else
                    {
                        BigInteger signBit = BigInteger.One << 63;
                        BigInteger signed = (arguments[0].Bits & signBit) == BigInteger.Zero
                            ? arguments[0].Bits : arguments[0].Bits - (BigInteger.One << 64);
                        shifted = signed >> amount;
                    }
                    result = new(operation.ResultType, shifted & Mask64());
                }
                else result = HwScalarReferenceEvaluator.Evaluate(operation with { Opcode = opcode }, arguments);
                values.Add(operation.Id, result);
                break;
            }
        }
    }
    HwOutputDriveNode drive = current.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[drive.Value].Bits;
}

static bool Differs(Func<ulong, int, ulong> oracle, Func<ulong, int, BigInteger> evaluate,
    IEnumerable<ulong> values, IEnumerable<int> counts)
{
    foreach (ulong value in values)
    foreach (int count in counts)
        if (evaluate(value, count) != new BigInteger(oracle(value, count))) return true;
    return false;
}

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
        HwOutputDriveNode drive => new { kind = "output", output = Ref(drive.OutputPort), value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected candidate node: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(p => p.Direction).ThenBy(p => p.Type.Width)
        .Select(p => (object)new { p.Direction, p.Type }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}
