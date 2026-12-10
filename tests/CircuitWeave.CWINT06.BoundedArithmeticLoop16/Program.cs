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
using Microsoft.CodeAnalysis.Text;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string SourcePath = "tests/CircuitWeave.CWINT06.BoundedArithmeticLoop16/fixtures/BoundedArithmeticLoop.cs";
const int SourceByteLength = 2099;
const string SourceSha256 = "21af601fb8049ebee5f1eabecd79b4e9a3c71f6f1593071333d8bf8358b9b5a8";
const string AssemblyName = "CWINT06_BoundedArithmeticLoop16";
const string Repository = "urn:circuitweave:test-only:bounded-arithmetic-loop16";
const string AlphaType = "LoopA.Accumulator";
const string BetaType = "LoopB.RenamedAccumulator";
string fixtureFilePath = FindFixtureFile();
byte[] sourceBytes = File.ReadAllBytes(fixtureFilePath);
Require(sourceBytes.Length == SourceByteLength && Sha(sourceBytes) == SourceSha256,
    $"Fixture source pin mismatch for {SourcePath}: {sourceBytes.Length} bytes / {Sha(sourceBytes)}.");
var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
_ = strictUtf8.GetString(sourceBytes);

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt", roslynVersion);

PinnedRoslynCandidateInputs CreateInputs(string primarySourcePath = SourcePath,
    string capturedSourcePath = SourcePath, byte[]? capturedSourceBytes = null,
    string? capturedSourceSha256 = null) =>
    new(primarySourcePath, AssemblyName,
        [(capturedSourcePath, capturedSourceBytes ?? sourceBytes, capturedSourceSha256 ?? SourceSha256)],
        [("refs/corelib.dll", coreBytes, Sha(coreBytes))], languageVersion: "15.0", outputType: "Library");

PrototypeRoslynCandidateResult Extract(string typeName, string methodName)
{
    var methodInputs = CreateInputs();
    HardwareBindingSource source = methodInputs.DescribeSource(Repository, "NotEstablished", typeName,
        methodName, ["System.UInt32"], "System.UInt32");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-bounded-uint-arithmetic-loop",
            ModuleName = "weighted_" + methodName.ToLowerInvariant(), ResultWidth = 32,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    HardwareSourceRequest request = methodInputs.CreateRequest(toolchain,
        $"{typeName}.{methodName}(System.UInt32):System.UInt32");
    return new BoundedRoslynHardwareFrontend(methodInputs).ExtractPrototypeCandidate(request, binding);
}

static string FindFixtureFile()
{
    DirectoryInfo? directory = new(AppContext.BaseDirectory);
    for (int depth = 0; directory is not null && depth < 12; depth++, directory = directory.Parent)
    {
        string candidate = Path.Combine(directory.FullName, "Fixtures", "BoundedArithmeticLoop.cs");
        if (File.Exists(candidate)) return Path.GetFullPath(candidate);
    }
    throw new FileNotFoundException("Could not locate fixtures/BoundedArithmeticLoop.cs above the runner output directory.");
}

static void RequireInputRefused(Action createInputs, string name)
{
    try { createInputs(); }
    catch (ArgumentException) { return; }
    throw new InvalidOperationException(name + " must refuse before Roslyn compilation.");
}

static HwDesign Design(PrototypeRoslynCandidateResult candidate, string name)
{
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        name + " was not admitted as CandidateOnly: " + string.Join("; ",
            candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return candidate.Extraction.CandidateDesign!;
}

static void RequireRefused(PrototypeRoslynCandidateResult result, string name)
{
    Require(result.Status == "Refused" && result.SourceRevision == "NotEstablished" &&
            result.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            result.Extraction.CandidateDesign is null,
        name + " must refuse without a candidate.");
}

HwDesign alpha = Design(Extract(AlphaType, "Weighted"), "Weighted");
HwDesign beta = Design(Extract(BetaType, "Evaluate"), "Evaluate");
Require(JsonSerializer.Serialize(Normalized(alpha)) == JsonSerializer.Serialize(Normalized(beta)),
    "Type/method/parameter/loop-local alpha-renaming changed the typed arithmetic-loop graph.");

HwModule module = alpha.Modules.Single();
HwPortContract input = module.Ports.Single(port => port.Direction == HwPortDirection.Input);
HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
Require(input.Type == new HwBitVectorType(32, HwSignedness.Unsigned) &&
        output.Type == new HwBitVectorType(32, HwSignedness.Unsigned),
    "The source contract must preserve unsigned u32 input and result types.");
HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
HwBitVectorType u32 = new(32, HwSignedness.Unsigned);
HwBitVectorType i32 = new(32, HwSignedness.Signed);
HwOperationNode[] products = operations.Where(node => node.Opcode == "mul").ToArray();
Require(products.Length == 16 && products.All(node => node.ResultType == u32 &&
            node.Operands.All(id => TypeOf(module, id) == u32)) &&
        operations.Count(node => node.Opcode == "add" && node.ResultType == u32) == 16 &&
        operations.Count(node => node.Opcode == "add" && node.ResultType == i32) == 16 &&
        operations.All(node => node.Faults == HwFaultSemantics.None),
    "Expected sixteen i32 induction increments, sixteen u32 products/additions and fault-free operations.");
Require(operations.Where(node => (node.Opcode is "mul" or "add") && node.ResultType.Width == 32)
            .All(node => node.Overflow == HwOverflowMode.Wrap) &&
        products.Length == 16,
    "Unsigned u32 arithmetic must use 32-bit wrap and preserve the multiply result type.");
Require(module.Nodes.All(node => node is not
            (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) && module.Instances.Count == 0,
    "A pure arithmetic loop must not introduce state, memory, channels, assertions or instances.");

var validation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(alpha);
Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" },
    "Prototype validation failed: " + string.Join(" | ", validation.Diagnostics.Select(d => d.Code)));
byte[] payload = PrototypeCandidatePayloadV1Codec.Serialize(
    PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payload);
Require(payload.AsSpan().SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
        decoded.Candidate.Status == "CandidateOnly" &&
        decoded.Candidate.Design.Modules.Single().Origin is { Path: SourcePath, Commit: "NotEstablished" },
    "CandidateOnly payload did not round-trip byte-exactly.");

byte[] changedSourceBytes = (byte[])sourceBytes.Clone();
changedSourceBytes[0] = changedSourceBytes[0] == (byte)'n' ? (byte)'m' : (byte)'n';
RequireInputRefused(() => { _ = CreateInputs(capturedSourceBytes: changedSourceBytes); },
    "Changed source bytes with the original SHA-256 pin");
RequireInputRefused(() => { _ = CreateInputs(primarySourcePath: "tests/CircuitWeave.CWINT06.BoundedArithmeticLoop16/fixtures/Other.cs"); },
    "Changed primary source path");

Func<uint, uint> oracle = CompileOracle("Weighted");
uint[] edges = [0, 1, 2, 0x7fff_ffff, 0x8000_0000, 0xffff_fffe, uint.MaxValue, 0x5555_5555, 0xaaaa_aaaa];
long vectors = 0;
foreach (uint value in edges)
{
    Require(Evaluate(alpha, value) == oracle(value), $"Boundary mismatch at 0x{value:X8}.");
    Require(Evaluate(beta, value) == oracle(value), $"Renamed boundary mismatch at 0x{value:X8}.");
    vectors++;
}
Require(Evaluate(alpha, 0) == 0 && Evaluate(alpha, uint.MaxValue) == oracle(uint.MaxValue),
    "Zero/max wrap boundary failed.");

var random = new Random(unchecked((int)0xA71_4E2D));
byte[] randomBytes = new byte[4];
for (int i = 0; i < 50_000; i++)
{
    random.NextBytes(randomBytes);
    uint value = BinaryPrimitives.ReadUInt32LittleEndian(randomBytes);
    uint expected = oracle(value);
    Require(Evaluate(alpha, value) == expected, $"Unsigned loop mismatch for 0x{value:X8}.");
    Require(Evaluate(beta, value) == expected, $"Renamed loop mismatch for 0x{value:X8}.");
    vectors++;
}

HwDesign wrongOffset = Design(Extract(AlphaType, "WrongOffset"), "WrongOffset");
HwDesign wrongOperation = Design(Extract(AlphaType, "WrongOperation"), "WrongOperation");
bool OffsetMutationDetected = edges.Any(value => Evaluate(wrongOffset, value) != oracle(value));
bool operationMutationDetected = edges.Any(value => Evaluate(wrongOperation, value) != oracle(value));
Require(OffsetMutationDetected, "Oracle did not detect the i+1 to i+2 arithmetic mutation.");
Require(operationMutationDetected, "Oracle did not detect the add-to-xor mutation.");

foreach (string method in new[] { "Checked", "TooMany", "RuntimeBound", "Effectful" })
    RequireRefused(Extract(AlphaType, method), method);

Console.WriteLine("S2_SOURCE_INPUT " + JsonSerializer.Serialize(new
{
    path = SourcePath,
    byteLength = sourceBytes.Length,
    sha256 = SourceSha256,
    sourceRevision = "NotEstablished",
    qualification = "CandidateOnly",
    canonicalHwir = "NotRun",
    rtl = "NotRun"
}));
Console.WriteLine($"PASS S2 finite unsigned arithmetic loop: {vectors} alpha/beta C# oracle checks; 16 unsigned u32 multiply/add steps wrap modulo 2^32; renaming and byte-exact CandidateOnly payload verified; source-byte/path mutation refusals passed; offset/arithmetic mutations detected; checked, N=17, runtime-bound and effectful forms refused; pure combinational, no faults/state.");

Func<uint, uint> CompileOracle(string methodName)
{
    MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    CSharpCompilation compilation = CSharpCompilation.Create("BoundedArithmeticLoopOracle",
        [CSharpSyntaxTree.ParseText(SourceText.From(sourceBytes, sourceBytes.Length, strictUtf8),
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath)],
        references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(AlphaType, throwOnError: true)!;
    return type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!
        .CreateDelegate<Func<uint, uint>>();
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
            operands = op.Operands.Select(Ref).ToArray(), type = Type(op.ResultType), overflow = op.Overflow.ToString(), faults = op.Faults.ToString() },
        HwOutputDriveNode drive => new { kind = "output", output = "result", value = Ref(drive.Value) },
        _ => throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(port => port.Direction).ThenBy(port => port.Name, StringComparer.Ordinal)
        .Select(port => (object)new { direction = port.Direction.ToString(), type = Type(port.Type) }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}

static uint Evaluate(HwDesign design, uint inputValue)
{
    HwModule module = design.Modules.Single();
    HwPortContract input = module.Ports.Single(port => port.Direction == HwPortDirection.Input);
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal) { [input.Name] = inputValue };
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
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidDataException("Unexpected effect/state node " + node.GetType().Name);
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return (uint)values[output.Value];
}

static HwBitVectorType TypeOf(HwModule module, string id) =>
    module.Ports.FirstOrDefault(port => port.Name == id)?.Type ??
    module.Nodes.OfType<HwConstantNode>().FirstOrDefault(constant => constant.Id == id)?.Type ??
    module.Nodes.OfType<HwOperationNode>().FirstOrDefault(operation => operation.Id == id)?.ResultType ??
    throw new InvalidDataException("Unknown operand type " + id);
