using System.Numerics;
using System.Reflection;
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

const string SourcePath = "fixture/GuardedDivision.cs";
const string AssemblyName = "CWINT06_GuardedSignedDivide";
const string Repository = "urn:circuitweave:test-only:guarded-signed-divide";
const string TypeName = "GuardedDivision.Operations";
const string Source = """
    namespace GuardedDivision;
    public static class Operations
    {
        public static int QuotientAlpha(int dividend, int divisor)
        {
            if (divisor == 0) return 123;
            if (dividend == int.MinValue && divisor == -1) return -456;
            return dividend / divisor;
        }

        public static int QuotientBeta(int numerator, int denominator)
        {
            if (denominator == 0) return 123;
            if (numerator == int.MinValue && denominator == -1) return -456;
            return numerator / denominator;
        }

        public static int WrongZeroFallback(int dividend, int divisor)
        {
            if (divisor == 0) return 124;
            if (dividend == int.MinValue && divisor == -1) return -456;
            return dividend / divisor;
        }

        public static int WrongOverflowFallback(int dividend, int divisor)
        {
            if (divisor == 0) return 123;
            if (dividend == int.MinValue && divisor == -1) return -455;
            return dividend / divisor;
        }

        public static int Unguarded(int dividend, int divisor) => dividend / divisor;

        public static int WrongGuard(int dividend, int divisor)
        {
            if (divisor == 1) return 123;
            if (dividend == int.MinValue && divisor == -1) return -456;
            return dividend / divisor;
        }
    }
    """;

byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName, sourceBytes, coreBytes);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string methodName)
{
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        methodName, ["System.Int32", "System.Int32"], "System.Int32");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-guarded-signed-divide",
            ModuleName = "quotient_" + methodName.ToLowerInvariant(), ResultWidth = 32,
            Signedness = "signed", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + methodName + "(System.Int32,System.Int32):System.Int32";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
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

HwDesign alpha = Design(Extract("QuotientAlpha"), "QuotientAlpha");
HwDesign beta = Design(Extract("QuotientBeta"), "QuotientBeta");
string normalizedAlpha = JsonSerializer.Serialize(Normalized(alpha));
string normalizedBeta = JsonSerializer.Serialize(Normalized(beta));
Require(normalizedAlpha == normalizedBeta,
    "Renaming method/parameter identifiers changed the normalized signed-division graph.");
Require(alpha.Modules.Single().Nodes.OfType<HwOperationNode>().Any(node => node.Opcode == "divw32_trunc0"),
    "Generic guarded signed division did not lower through existing total divw32_trunc0.");
HwModule alphaModule = alpha.Modules.Single();
Require(alphaModule.Ports.Count(port => port.Direction == HwPortDirection.Input &&
            port.Type == new HwBitVectorType(32, HwSignedness.Signed)) == 2 &&
        alphaModule.Ports.Single(port => port.Direction == HwPortDirection.Output).Type ==
            new HwBitVectorType(32, HwSignedness.Signed),
    "Guarded signed division must preserve signed i32 input and output types.");
Require(alphaModule.Nodes.All(node => node is not
            (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
        alphaModule.Nodes.OfType<HwOperationNode>().All(node =>
            node.Overflow == HwOverflowMode.Wrap && node.Faults == HwFaultSemantics.None),
    "Guarded signed division must remain combinational with no faulting or effectful operations.");

Func<int, int, int> oracle = CompileOracle("QuotientAlpha");
foreach ((int Dividend, int Divisor) input in new[]
         {
             (int.MinValue, 0), (int.MaxValue, 0), (0, 0), (int.MinValue, -1),
             (int.MinValue, 1), (int.MaxValue, -1), (-7, 3), (7, -3), (-7, -3),
             (0, int.MinValue), (int.MinValue, int.MinValue), (int.MaxValue, int.MinValue),
             (1, 1), (-1, 1), (1, -1)
         })
    CheckBoth(alpha, beta, input.Dividend, input.Divisor, oracle);

var random = new Random(0x5D1D1DE);
for (int i = 0; i < 50_000; i++)
    CheckBoth(alpha, beta, (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1), oracle);

HwDesign wrongZero = Design(Extract("WrongZeroFallback"), "WrongZeroFallback");
HwDesign wrongOverflow = Design(Extract("WrongOverflowFallback"), "WrongOverflowFallback");
Require(Evaluate(wrongZero, 42, 0) != (uint)oracle(42, 0), "Zero-fallback mutation escaped the independent oracle.");
Require(Evaluate(wrongOverflow, int.MinValue, -1) != (uint)oracle(int.MinValue, -1),
    "Overflow-fallback mutation escaped the independent oracle.");

foreach (string unsupported in new[] { "Unguarded", "WrongGuard" })
{
    PrototypeRoslynCandidateResult refused = Extract(unsupported);
    Require(refused.Status == "Refused" && refused.SourceRevision == "NotEstablished" &&
            refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            refused.Extraction.CandidateDesign is null,
        unsupported + " must refuse without manufacturing a candidate design.");
}

Console.WriteLine("PASS generic guarded int32 division: exact zero/overflow guards, signed truncation, divw32_trunc0; 50,015 oracle pairs; renamed graph equality; fallback mutations detected; unguarded/wrong-guard forms refused; CandidateOnly.");

void CheckBoth(HwDesign first, HwDesign second, int a, int b, Func<int, int, int> compiledOracle)
{
    uint expected = unchecked((uint)compiledOracle(a, b));
    Require(Evaluate(first, a, b) == expected,
        $"QuotientAlpha mismatch for {a}/{b}: 0x{Evaluate(first, a, b):X8} != 0x{expected:X8}");
    Require(Evaluate(second, a, b) == expected,
        $"QuotientBeta mismatch for {a}/{b}: 0x{Evaluate(second, a, b):X8} != 0x{expected:X8}");
}

Func<int, int, int> CompileOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("GuardedDivisionOracle",
        [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    return (Func<int, int, int>)type.GetMethod(methodName)!.CreateDelegate(typeof(Func<int, int, int>));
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
        _ => throw new InvalidDataException("Unexpected effect/state node in guarded divide fixture: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(port => port.Direction).ThenBy(port => port.Name, StringComparer.Ordinal)
        .Select(port => (object)new { direction = port.Direction.ToString(), type = Type(port.Type) }).ToArray();
    return new { ports, nodes, instances = module.Instances.Count };
}

static uint Evaluate(HwDesign design, int a, int b)
{
    HwModule module = design.Modules.Single();
    HwPortContract[] inputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
    Require(inputPorts.Length == 2, "Expected two input ports in the guarded divide candidate.");
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [inputPorts[0].Name] = unchecked((uint)a),
        [inputPorts[1].Name] = unchecked((uint)b)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, Convert.ToUInt64(constant.BitPattern, 2));
                break;
            case HwOperationNode operation:
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "and" => operands[0] & operands[1],
                    "sub" => operands[0] - operands[1],
                    "mux" => operands[0] != BigInteger.Zero ? operands[1] : operands[2],
                    "bitcast" => operands[0],
                    "divw32_trunc0" => HwScalarReferenceEvaluator.Evaluate(operation,
                        operation.Operands.Select(id => new HwScalarValue(TypeOf(module, id), values[id])).ToArray()).Bits,
                    _ => throw new InvalidDataException("Unexpected guarded divide opcode " + operation.Opcode)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, result & mask);
                break;
            case HwMuxNode mux:
                values.Add(mux.Id, values[mux.Condition] != BigInteger.Zero ? values[mux.WhenTrue] : values[mux.WhenFalse]);
                break;
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidDataException("Unexpected effect/state node in guarded divide fixture: " + node.GetType().Name);
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return (uint)values[output.Value];
}

static HwBitVectorType TypeOf(HwModule module, string id) =>
    module.Ports.FirstOrDefault(port => port.Name == id)?.Type ??
    module.Nodes.OfType<HwConstantNode>().FirstOrDefault(constant => constant.Id == id)?.Type ??
    module.Nodes.OfType<HwOperationNode>().FirstOrDefault(operation => operation.Id == id)?.ResultType ??
    module.Nodes.OfType<HwMuxNode>().FirstOrDefault(mux => mux.Id == id)?.ResultType ??
    throw new InvalidDataException("Unknown operand type " + id);
