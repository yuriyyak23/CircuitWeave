using System.Numerics;
using System.Reflection;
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

const string SourcePath = "fixture/ScalarProjection.cs";
const string AssemblyName = "CWINT06_NameIndependentScalar";
const string Repository = "urn:circuitweave:test-only:name-independent-scalar";
const string Commit = "NotEstablished";
const string TypeName = "NameIndependent.ScalarProjection";
const string Source = """
    namespace NameIndependent;
    public static class ScalarProjection
    {
        public static byte LowA(ushort value) => unchecked((byte)value);
        public static byte LowB(ushort value) => unchecked((byte)value);
        public static byte High(ushort value) => unchecked((byte)(value >> 8));
        public static byte Checked(ushort value) => checked((byte)value);
        private static ushort State;
        public static byte Effectful(ushort value)
        {
            State = unchecked((ushort)(State + 1));
            return unchecked((byte)value);
        }
    }
    """;

byte[] coreLibraryBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string methodName, string sourceText = Source)
{
    byte[] methodBytes = Encoding.UTF8.GetBytes(sourceText);
    var methodInputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, methodBytes, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(methodBytes)))],
        [("refs/corelib.dll", coreLibraryBytes,
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(coreLibraryBytes)))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = methodInputs.DescribeSource(Repository, Commit, TypeName,
        methodName, ["System.UInt16"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "test-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational",
            SemanticId = "test-only-scalar-projection",
            ModuleName = "projection_" + methodName.ToLowerInvariant(),
            ResultWidth = 8,
            Signedness = "unsigned",
            Overflow = "wrap",
            LatencyCycles = 0,
            InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + methodName + "(System.UInt16):System.Byte";
    HardwareSourceRequest request = methodInputs.CreateRequest(toolchain, selector);
    return new BoundedRoslynHardwareFrontend(methodInputs).ExtractPrototypeCandidate(request, binding);
}

PrototypeRoslynCandidateResult lowA = Extract("LowA");
PrototypeRoslynCandidateResult lowB = Extract("LowB");
PrototypeRoslynCandidateResult high = Extract("High");

static HwDesign Design(PrototypeRoslynCandidateResult candidate, string method)
{
    Require(candidate.Status == "CandidateOnly" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        method + " was not admitted as a CandidateOnly scalar: " +
        string.Join("; ", candidate.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return candidate.Extraction.CandidateDesign!;
}

HwDesign lowADesign = Design(lowA, "LowA");
HwDesign lowBDesign = Design(lowB, "LowB");
HwDesign highDesign = Design(high, "High");

var oracleReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(path => MetadataReference.CreateFromFile(path));
var oracleCompilation = CSharpCompilation.Create("NameIndependentScalarOracle",
    [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
    oracleReferences,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
using var oracleBytes = new MemoryStream();
EmitResult oracleEmit = oracleCompilation.Emit(oracleBytes);
Require(oracleEmit.Success, "Independent C# oracle compilation failed: " +
    string.Join(" | ", oracleEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
Assembly oracleAssembly = Assembly.Load(oracleBytes.ToArray());
Type oracleType = oracleAssembly.GetType(TypeName, throwOnError: true)!;
var oracleMethods = new Dictionary<string, Func<ushort, byte>>(StringComparer.Ordinal);
foreach (string method in new[] { "LowA", "LowB", "High" })
{
    MethodInfo info = oracleType.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!;
    oracleMethods.Add(method, info.CreateDelegate<Func<ushort, byte>>());
}

static BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;

static BigInteger Eval(HwDesign design, ushort input)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, (HwBitVectorType Type, BigInteger Bits)>(StringComparer.Ordinal)
    {
        ["value"] = (new HwBitVectorType(16), input)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values[constant.Id] = (constant.Type,
                    Convert.ToInt64(constant.BitPattern, 2));
                break;
            case HwOperationNode operation:
            {
                var args = operation.Operands.Select(id => values.TryGetValue(id, out var value)
                    ? value : throw new InvalidOperationException("Missing HWIR value " + id)).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "trunc" or "zext" or "bitcast" when args.Length == 1 => args[0].Bits,
                    "lshr32_mask5" when args.Length == 2 => args[0].Bits >> (int)(args[1].Bits & 31),
                    "ashr32_mask5" when args.Length == 2 =>
                        SignExtend32(args[0].Bits) >> (int)(args[1].Bits & 31),
                    _ => throw new InvalidOperationException("Unexpected candidate opcode/arity: " +
                        operation.Opcode + "/" + args.Length)
                };
                values[operation.Id] = (operation.ResultType, result & Mask(operation.ResultType.Width));
                break;
            }
            case HwOutputDriveNode drive:
                if (drive.OutputPort != "result" || !values.TryGetValue(drive.Value, out var output))
                    throw new InvalidOperationException("Unexpected or unresolved output driver.");
                return output.Bits & Mask(module.Ports.Single(p => p.Name == "result").Type.Width);
            case HwWireNode:
                throw new InvalidOperationException("Scalar fixture must not introduce undriven wires.");
            default:
                throw new InvalidOperationException("Unexpected state/effect node: " + node.GetType().Name);
        }
    }
    throw new InvalidOperationException("Candidate has no result driver.");
}

static BigInteger SignExtend32(BigInteger bits) =>
    (bits & (BigInteger.One << 31)) == BigInteger.Zero
        ? bits : bits - (BigInteger.One << 32);

foreach ((string method, HwDesign design) in new[]
         { ("LowA", lowADesign), ("LowB", lowBDesign), ("High", highDesign) })
{
    Func<ushort, byte> oracle = oracleMethods[method];
    for (int raw = 0; raw <= ushort.MaxValue; raw++)
    {
        ushort value = (ushort)raw;
        BigInteger actual = Eval(design, value);
        byte expected = oracle(value);
        Require(actual == expected,
            $"{method} candidate differs from the independent C# oracle at 0x{value:X4}: {actual} != {expected}.");
    }
}

static IReadOnlyList<object> TypedGraph(HwDesign design)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, string> canonicalIds = module.Nodes
        .Select((node, index) => (node.Id, CanonicalId: "n" + index.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        .ToDictionary(x => x.Id, x => x.CanonicalId, StringComparer.Ordinal);
    string Ref(string id) => canonicalIds.TryGetValue(id, out string? canonical)
        ? canonical : "external:" + id;
    string Type(HwBitVectorType type) => $"{type.Width}:{type.Signedness}:{type.FourState}";
    object[] nodes = module.Nodes.Select(node => node switch
    {
        HwConstantNode value => (object)new
        {
            kind = "constant", id = Ref(value.Id), type = Type(value.Type), value.BitPattern
        },
        HwOperationNode op => new
        {
            kind = "operation", id = Ref(op.Id), opcode = op.Opcode,
            operands = op.Operands.Select(Ref).ToArray(), type = Type(op.ResultType),
            overflow = op.Overflow.ToString(), faults = op.Faults.ToString()
        },
        HwMuxNode mux => new
        {
            kind = "mux", id = Ref(mux.Id), condition = Ref(mux.Condition),
            whenTrue = Ref(mux.WhenTrue), whenFalse = Ref(mux.WhenFalse), type = Type(mux.ResultType)
        },
        HwWireNode wire => new
        {
            kind = "wire", id = Ref(wire.Id), type = Type(wire.WireType)
        },
        HwOutputDriveNode drive => new
        {
            kind = "output-drive", id = Ref(drive.Id), output = "output", value = Ref(drive.Value)
        },
        _ => throw new InvalidDataException("Unexpected effect/state node in scalar projection: " + node.GetType().Name)
    }).ToArray();
    object[] ports = module.Ports.OrderBy(port => port.Direction).ThenBy(port => port.Name, StringComparer.Ordinal)
        .Select(port => (object)new
        {
            direction = port.Direction.ToString(), kind = port.Kind.ToString(), type = Type(port.Type)
        }).ToArray();
    return [new { ports, nodes, instances = module.Instances.Count }];
}

Require(JsonSerializer.Serialize(TypedGraph(lowADesign)) == JsonSerializer.Serialize(TypedGraph(lowBDesign)),
    "Renaming the exact owned scalar method changed its normalized typed graph.");
Require(JsonSerializer.Serialize(TypedGraph(lowADesign)) != JsonSerializer.Serialize(TypedGraph(highDesign)),
    "High-byte semantic mutation was not distinguished from low-byte truncation.");

foreach ((string method, HwDesign design) in new[]
         { ("LowA", lowADesign), ("LowB", lowBDesign), ("High", highDesign) })
{
    HwModule module = design.Modules.Single();
    HwPortContract input = module.Ports.Single(port => port.Direction == HwPortDirection.Input);
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(input.Type == new HwBitVectorType(16, HwSignedness.Unsigned) &&
            output.Type == new HwBitVectorType(8, HwSignedness.Unsigned),
        method + " must preserve ushort/u16 input and byte/u8 output types.");
    Require(module.Nodes.All(node => node is not (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
            module.Nodes.OfType<HwOperationNode>().All(node => node.Faults == HwFaultSemantics.None),
        method + " must remain combinational and effect-free.");
}
Require(lowADesign.Modules.Single().Nodes.OfType<HwOperationNode>()
        .All(node => node.Overflow == HwOverflowMode.Wrap),
    "Unchecked ushort-to-byte conversion must lower with wrap semantics.");

PrototypeRoslynCandidateResult checkedResult = Extract("Checked");
Require(checkedResult.Status == "Refused" ||
        checkedResult.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Checked narrowing unexpectedly entered the unchecked CandidateOnly profile.");
PrototypeRoslynCandidateResult effectfulResult = Extract("Effectful");
Require(effectfulResult.Status == "Refused" ||
        effectfulResult.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "A mutable static write unexpectedly entered the pure CandidateOnly profile.");

HwModule lowModule = lowADesign.Modules.Single();
HwOperationNode truncate = lowModule.Nodes.OfType<HwOperationNode>().Single();
HwDesign wrongOpcode = lowADesign with
{
    Modules = [lowModule with
    {
        Nodes = lowModule.Nodes.Select(node => node.Id == truncate.Id
            ? (HwNode)(truncate with { Opcode = "mul", Operands = ["value", "value"] })
            : node).ToArray()
    }]
};
Require(!new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(wrongOpcode).Accepted,
    "A wrong operator/width mutation unexpectedly passed candidate validation.");

HwDesign wrongInputType = lowADesign with
{
    Modules = [lowModule with
    {
        Ports = lowModule.Ports.Select(port => port.Name == "value"
            ? port with { Type = new HwBitVectorType(8) } : port).ToArray()
    }]
};
Require(!new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(wrongInputType).Accepted,
    "An input-width mutation unexpectedly passed candidate validation.");

Console.WriteLine("PASS name-independent scalar lowering: LowA/LowB/High matched independent C# oracle over 65,536 values each; exact u16/u8 types, unchecked wrap, pure/no effects, alpha-renamed graphs equal; wrong-op and wrong-width HWIR mutations refused; checked/effectful source refused; all positives CandidateOnly.");
