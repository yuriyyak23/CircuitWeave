using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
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

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string SourcePath = "fixture/FullWidthUncheckedMultiply.cs";
const string AssemblyName = "CWINT06_FullWidthUncheckedMultiply";
const string Repository = "urn:circuitweave:test-only:full-width-unchecked-multiply";
const string TypeName = "CandidateFullWidthMultiply.ExactMethods";
const string Source = """
    namespace CandidateFullWidthMultiply;
    public static class ExactMethods
    {
        public static int MulI32(int a, int b) => unchecked(a * b);
        public static uint MulU32(uint a, uint b) => unchecked(a * b);
        public static long MulI64(long a, long b) => unchecked(a * b);
        public static ulong MulU64(ulong a, ulong b) => unchecked(a * b);
        public static int CheckedI32(int a, int b) => checked(a * b);
        public static uint CheckedU32(uint a, uint b) => checked(a * b);
        public static long CheckedI64(long a, long b) => checked(a * b);
        public static ulong CheckedU64(ulong a, ulong b) => checked(a * b);
        public static int EffectfulI32(int a, int b) => unchecked(a * b++);
    }
    """;

byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
byte[] coreLibraryBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string sourceHash = Sha(sourceBytes);
var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName, sourceBytes, coreLibraryBytes);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

var compilerOptions = new CSharpParseOptions(LanguageVersion.CSharp15);
var probe = CSharpCompilation.Create("FullWidthMultiplySignatureProbe",
    [CSharpSyntaxTree.ParseText(Source, compilerOptions, SourcePath, Encoding.UTF8)],
    [MetadataReference.CreateFromImage(coreLibraryBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
string[] probeErrors = probe.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
    .Select(d => d.ToString()).ToArray();
Require(probeErrors.Length == 0, "Source signature probe failed: " + string.Join(" | ", probeErrors));

PrototypeRoslynCandidateResult Extract(string method, string type, string signedness,
    int width, string? sourceOverride = null, int? bindingWidth = null)
{
    string source = sourceOverride ?? Source;
    byte[] bytes = Encoding.UTF8.GetBytes(source);
    var methodInputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, bytes, Sha(bytes))],
        [("refs/corelib.dll", coreLibraryBytes, Sha(coreLibraryBytes))],
        languageVersion: "15.0", outputType: "Library");
    string canonicalType = "System." + type;
    IMethodSymbol? symbol = CSharpCompilation.Create("ExactSymbolProbe",
            [CSharpSyntaxTree.ParseText(source, compilerOptions, SourcePath, Encoding.UTF8)],
            [MetadataReference.CreateFromImage(coreLibraryBytes)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
        .GetTypeByMetadataName(TypeName)?.GetMembers(method).OfType<IMethodSymbol>().SingleOrDefault();
    Require(symbol is not null &&
            symbol.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                .SequenceEqual([canonicalType, canonicalType], StringComparer.Ordinal) &&
            RoslynHardwareSymbolFingerprint.CanonicalType(symbol.ReturnType) == canonicalType,
        $"Exact owned symbol {TypeName}.{method}({canonicalType},{canonicalType}):{canonicalType} was not found.");
    HardwareBindingSource bindingSource = methodInputs.DescribeSource(Repository, "NotEstablished", TypeName,
        method, [canonicalType, canonicalType], canonicalType);
    HardwareBindingEntry binding = new()
    {
        BindingId = "s1-fullwidth-mul-" + method.ToLowerInvariant(),
        Source = bindingSource,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational",
            SemanticId = "scalar_unchecked_multiply",
            ModuleName = "fullwidth_multiply_" + method.ToLowerInvariant(),
            ResultWidth = bindingWidth ?? width,
            Signedness = signedness,
            Overflow = "wrap",
            LatencyCycles = 0,
            InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + method + "(" + canonicalType + "," + canonicalType + "):" + canonicalType;
    HardwareSourceRequest request = methodInputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(methodInputs).ExtractPrototypeCandidate(request, binding);
}

static HwDesign CandidateDesign(PrototypeRoslynCandidateResult result, string method)
{
    Require(result.Status == "CandidateOnly" &&
            result.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            result.Extraction.CandidateDesign is not null,
        method + " did not produce an admitted CandidateOnly design: " +
        string.Join("; ", result.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return result.Extraction.CandidateDesign!;
}

static HwOperationNode ValidateGraph(HwDesign design, string method, int width, HwSignedness signedness)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs.All(port => port.Type.Width == width && port.Type.Signedness == signedness) &&
            output.Type.Width == width && output.Type.Signedness == signedness,
        method + " lost same-width/signedness port typing.");
    Require(module.Instances.Count == 0 && module.Nodes.OfType<HwMemoryNode>().Count() == 0 &&
            module.Nodes.OfType<HwRegisterNode>().Count() == 0 && module.Nodes.OfType<HwChannelNode>().Count() == 0 &&
            module.Nodes.OfType<HwAssertionNode>().Count() == 0,
        method + " introduced state, memory, channel, assertion or instance effects.");
    HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
    HwOperationNode multiply = operations.SingleOrDefault(operation => operation.Opcode == "mul")
        ?? throw new InvalidOperationException(method + " did not lower to exactly one mul.");
    Require(operations.Length == 1 && multiply.Operands.Count == 2 &&
            multiply.ResultType.Width == width && multiply.ResultType.Signedness == signedness &&
            multiply.Overflow == HwOverflowMode.Wrap && multiply.Faults == HwFaultSemantics.None &&
            module.Nodes.OfType<HwOutputDriveNode>().Single().Value == multiply.Id,
        method + " graph must be a same-width, no-fault wrapping multiply driving output.");
    return multiply;
}

static BigInteger Evaluate(HwDesign design, BigInteger aBits, BigInteger bBits)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    BigInteger mask = (BigInteger.One << inputs[0].Type.Width) - BigInteger.One;
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [inputs.Single(port => port.Name == "a").Name] = aBits & mask,
        [inputs.Single(port => port.Name == "b").Name] = bBits & mask
    };
    foreach (HwOperationNode operation in module.Nodes.OfType<HwOperationNode>())
    {
        BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
        BigInteger result = operation.Opcode switch
        {
            "mul" => operands[0] * operands[1],
            "add" => operands[0] + operands[1],
            _ => throw new InvalidOperationException("Unexpected candidate opcode " + operation.Opcode)
        };
        values.Add(operation.Id, result & ((BigInteger.One << operation.ResultType.Width) - BigInteger.One));
    }
    return values[module.Nodes.OfType<HwOutputDriveNode>().Single().Value];
}

static (byte[] EnvelopeBytes, string EnvelopeSha256, string CandidateDesignDigest, string InnerPayloadSha256)
    CandidateOnlyCanonicalRoundTrip(HwDesign design, string method)
{
    var validator = new FailClosedHardwareIrValidator();
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    HwPrototypeValidatedDesign candidate = validation.Validated
        ?? throw new InvalidOperationException(method + " was refused by the CandidateOnly validator.");
    Require(validation.Accepted && candidate.Status == "CandidateOnly" &&
            candidate.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        method + " did not validate as CandidateOnly with explicit source provenance gap.");
    PrototypeCandidatePayloadV1 artifact = PrototypeCandidatePayloadV1Codec.Create(validation.Validated!);
    byte[] envelopeBytes = PrototypeCandidatePayloadV1Codec.Serialize(artifact);
    byte[] innerCanonicalBytes = Convert.FromBase64String(artifact.PayloadBase64);
    Require(Sha(innerCanonicalBytes) == artifact.PayloadSha256,
        method + " inner HWIR payload SHA did not match the candidate envelope.");
    HwDesign parsed = new CanonicalHwirSerializer().Deserialize(innerCanonicalBytes);
    Require(parsed.SchemaVersion == "hwir/v0.1",
        method + " candidate payload did not parse as canonical HWIR v0.1.");
    HwPrototypeValidationResult reparsedValidation = validator.ValidatePrototypeCandidate(parsed);
    HwPrototypeValidatedDesign reparsed = reparsedValidation.Validated
        ?? throw new InvalidOperationException(method + " parsed design was refused by CandidateOnly validator.");
    Require(reparsedValidation.Accepted && reparsed.Status == "CandidateOnly" &&
            reparsed.CandidateDesignDigest == candidate.CandidateDesignDigest,
        method + " parsed design did not revalidate as the same CandidateOnly design.");
    byte[] rerendered = PrototypeCandidatePayloadV1Codec.Serialize(
        PrototypeCandidatePayloadV1Codec.Create(reparsedValidation.Validated!));
    Require(rerendered.SequenceEqual(envelopeBytes),
        method + " canonical candidate payload changed after HWIR parse/revalidate/serialize.");
    return (envelopeBytes, Sha(envelopeBytes), candidate.CandidateDesignDigest, artifact.PayloadSha256);
}

Func<T, T, T> CompileOracle<T>(string methodName) where T : struct
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentFullWidthOracle_" + methodName,
        [CSharpSyntaxTree.ParseText(Source, compilerOptions, SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreLibraryBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle compile failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(T), typeof(T)])
        ?? throw new InvalidOperationException("Exact oracle method missing: " + methodName);
    return method.CreateDelegate<Func<T, T, T>>();
}

var int32 = CandidateDesign(Extract("MulI32", "Int32", "signed", 32), "MulI32");
var uint32 = CandidateDesign(Extract("MulU32", "UInt32", "unsigned", 32), "MulU32");
var int64 = CandidateDesign(Extract("MulI64", "Int64", "signed", 64), "MulI64");
var uint64 = CandidateDesign(Extract("MulU64", "UInt64", "unsigned", 64), "MulU64");
HwOperationNode int32Mul = ValidateGraph(int32, "MulI32", 32, HwSignedness.Signed);
HwOperationNode uint32Mul = ValidateGraph(uint32, "MulU32", 32, HwSignedness.Unsigned);
HwOperationNode int64Mul = ValidateGraph(int64, "MulI64", 64, HwSignedness.Signed);
HwOperationNode uint64Mul = ValidateGraph(uint64, "MulU64", 64, HwSignedness.Unsigned);

var candidateRoundTrips = new[]
{
    ("MulI32", CandidateOnlyCanonicalRoundTrip(int32, "MulI32")),
    ("MulU32", CandidateOnlyCanonicalRoundTrip(uint32, "MulU32")),
    ("MulI64", CandidateOnlyCanonicalRoundTrip(int64, "MulI64")),
    ("MulU64", CandidateOnlyCanonicalRoundTrip(uint64, "MulU64"))
};

Func<int, int, int> oracleI32 = CompileOracle<int>("MulI32");
Func<uint, uint, uint> oracleU32 = CompileOracle<uint>("MulU32");
Func<long, long, long> oracleI64 = CompileOracle<long>("MulI64");
Func<ulong, ulong, ulong> oracleU64 = CompileOracle<ulong>("MulU64");
ulong rng = 0xD1B54A32D192ED03UL;
ulong NextBits()
{
    rng ^= rng >> 12;
    rng ^= rng << 25;
    rng ^= rng >> 27;
    return rng * 0x2545F4914F6CDD1DUL;
}
int vectors = 0;
void CheckI32(int a, int b)
{
    BigInteger expected = new BigInteger(unchecked((uint)oracleI32(a, b)));
    BigInteger actual = Evaluate(int32, unchecked((uint)a), unchecked((uint)b));
    Require(actual == expected, $"MulI32 mismatch a={a} b={b} bits={actual} expected={expected}.");
    vectors++;
}
void CheckU32(uint a, uint b)
{
    BigInteger expected = new BigInteger(oracleU32(a, b));
    BigInteger actual = Evaluate(uint32, a, b);
    Require(actual == expected, $"MulU32 mismatch a={a} b={b} bits={actual} expected={expected}.");
    vectors++;
}
void CheckI64(long a, long b)
{
    BigInteger expected = new BigInteger(unchecked((ulong)oracleI64(a, b)));
    BigInteger actual = Evaluate(int64, unchecked((ulong)a), unchecked((ulong)b));
    Require(actual == expected, $"MulI64 mismatch a={a} b={b} bits={actual} expected={expected}.");
    vectors++;
}
void CheckU64(ulong a, ulong b)
{
    BigInteger expected = new BigInteger(oracleU64(a, b));
    BigInteger actual = Evaluate(uint64, a, b);
    Require(actual == expected, $"MulU64 mismatch a={a} b={b} bits={actual} expected={expected}.");
    vectors++;
}

int[] i32Edges = [int.MinValue, int.MinValue + 1, -65_537, -65_536, -2, -1, 0, 1, 2, 65_535, 65_536, int.MaxValue - 1, int.MaxValue];
uint[] u32Edges = [0, 1, 2, 3, 0x7FFF_FFFF, 0x8000_0000, 0xFFFF_FFFE, 0xFFFF_FFFF];
long[] i64Edges = [long.MinValue, long.MinValue + 1, -(1L << 32), -65_536, -2, -1, 0, 1, 2, 65_536, 1L << 32, long.MaxValue - 1, long.MaxValue];
ulong[] u64Edges = [0, 1, 2, 3, 0x7FFF_FFFF_FFFF_FFFF, 0x8000_0000_0000_0000, 0xFFFF_FFFF_FFFF_FFFE, ulong.MaxValue];
foreach (int a in i32Edges) foreach (int b in i32Edges) CheckI32(a, b);
foreach (uint a in u32Edges) foreach (uint b in u32Edges) CheckU32(a, b);
foreach (long a in i64Edges) foreach (long b in i64Edges) CheckI64(a, b);
foreach (ulong a in u64Edges) foreach (ulong b in u64Edges) CheckU64(a, b);
for (int i = 0; i < 25_000; i++)
{
    uint a32 = (uint)NextBits(), b32 = (uint)NextBits();
    ulong a64 = NextBits(), b64 = NextBits();
    CheckI32(unchecked((int)a32), unchecked((int)b32));
    CheckU32(a32, b32);
    CheckI64(unchecked((long)a64), unchecked((long)b64));
    CheckU64(a64, b64);
}

HwDesign WrongOpcode(HwDesign design, HwOperationNode operation, string opcode) => design with
{
    Modules = design.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node.Id == operation.Id ? operation with { Opcode = opcode } : node).ToArray()
    }).ToArray()
};
HwDesign wrongAdd = WrongOpcode(int64, int64Mul, "add");
bool catchesArithmeticMutation = Enumerable.Range(0, 100).Any(i =>
{
    long a = unchecked((long)NextBits()), b = unchecked((long)NextBits());
    return Evaluate(wrongAdd, unchecked((ulong)a), unchecked((ulong)b)) !=
           new BigInteger(unchecked((ulong)oracleI64(a, b)));
});
Require(catchesArithmeticMutation, "Oracle failed to catch mul→add mutation.");

HwDesign wrongSignedness = int64 with
{
    Modules = int64.Modules.Select(module => module with
    {
        Ports = module.Ports.Select(port => port with
        {
            Type = port.Type.Width == 64
                ? new HwBitVectorType(64, HwSignedness.Unsigned, port.Type.FourState)
                : port.Type
        }).ToArray(),
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation
            ? operation with { ResultType = new HwBitVectorType(64, HwSignedness.Unsigned, operation.ResultType.FourState) }
            : node).ToArray()
    }).ToArray()
};
bool signednessInvariantRejectsMutation = false;
try { _ = ValidateGraph(wrongSignedness, "MutatedSignedness", 64, HwSignedness.Signed); }
catch (InvalidOperationException) { signednessInvariantRejectsMutation = true; }
Require(signednessInvariantRejectsMutation, "Typed graph invariant failed to catch signed→unsigned mutation.");

PrototypeRoslynCandidateResult wrongWidth = Extract("MulI64", "Int64", "signed", 64, bindingWidth: 32);
Require(wrongWidth.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
        wrongWidth.Extraction.CandidateDesign is null,
    "Wrong-width binding was admitted.");

PrototypeRoslynCandidateResult checkedI32 = Extract("CheckedI32", "Int32", "signed", 32);
PrototypeRoslynCandidateResult checkedU32 = Extract("CheckedU32", "UInt32", "unsigned", 32);
PrototypeRoslynCandidateResult checkedI64 = Extract("CheckedI64", "Int64", "signed", 64);
PrototypeRoslynCandidateResult checkedU64 = Extract("CheckedU64", "UInt64", "unsigned", 64);
PrototypeRoslynCandidateResult effectful = Extract("EffectfulI32", "Int32", "signed", 32);
Require(checkedI32.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted || checkedI32.Extraction.CandidateDesign is null,
    "Checked int32 multiply must refuse the unchecked-wrap profile.");
Require(checkedU32.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted || checkedU32.Extraction.CandidateDesign is null,
    "Checked uint32 multiply must refuse the unchecked-wrap profile.");
Require(checkedI64.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted || checkedI64.Extraction.CandidateDesign is null,
    "Checked int64 multiply must refuse the unchecked-wrap profile.");
Require(checkedU64.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted || checkedU64.Extraction.CandidateDesign is null,
    "Checked uint64 multiply must refuse the unchecked-wrap profile.");
Require(effectful.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted || effectful.Extraction.CandidateDesign is null,
    "Effectful post-increment multiply must refuse the pure scalar profile.");

Console.WriteLine($"PASS full-width unchecked multiply: int32,uint32,int64,uint64; widths 32/64; typed signedness; mul; Overflow.Wrap; no faults/effects; {vectors} C# oracle vectors; mul→add, signedness and wrong-width mutations caught/refused; checked signed/unsigned 32/64-bit and effectful forms refused; CandidateOnly canonical v0.1 parse/revalidate/serialize round-trip retained CandidateOnly and exact bytes.");
foreach (var (method, hashes) in candidateRoundTrips)
    Console.WriteLine($"CandidateOnly evidence {method}: envelopeSha256={hashes.EnvelopeSha256}; candidateDesignDigest={hashes.CandidateDesignDigest}; innerHwirV0_1PayloadSha256={hashes.InnerPayloadSha256}; envelopeBytes={hashes.EnvelopeBytes.Length}; sourceSha256={sourceHash}; sourceRevision=NotEstablished.");
Console.WriteLine($"sourceSha256={sourceHash}; result=CandidateOnly; sourceRevision=NotEstablished; strictCanonicalHwir=NotRun; rtl=NotRun.");
