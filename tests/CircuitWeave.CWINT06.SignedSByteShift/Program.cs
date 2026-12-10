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

const string SourcePath = "fixture/SignedSByteShift.cs";
const string AssemblyName = "CWINT06_SignedSByteShift";
const string Repository = "urn:circuitweave:test-only:signed-sbyte-shift";
const string TypeName = "SignedSByteShift.ExactMethods";
const string Source = """
    namespace SignedSByteShift;
    public static class ExactMethods
    {
        public static sbyte ShiftAlpha(sbyte value, int count) => unchecked((sbyte)(value >> count));
        public static sbyte ShiftBeta(sbyte sample, int amount) => unchecked((sbyte)(sample >> amount));
        public static sbyte CheckedNarrow(sbyte value, int count) => checked((sbyte)(value >> count));
        public static sbyte EffectfulCount(sbyte value, int count) => unchecked((sbyte)(value >> count++));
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

PrototypeRoslynCandidateResult Extract(string methodName, string source = Source)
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
            .SequenceEqual(["System.SByte", "System.Int32"], StringComparer.Ordinal) &&
            RoslynHardwareSymbolFingerprint.CanonicalType(symbol.ReturnType) == "System.SByte",
        methodName + " did not resolve to the exact sbyte(sbyte,int):sbyte symbol.");

    HardwareBindingSource sourceBinding = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        methodName, ["System.SByte", "System.Int32"], "System.SByte");
    HardwareBindingEntry binding = new()
    {
        BindingId = "s1-signed-sbyte-shift-" + methodName.ToLowerInvariant(),
        Source = sourceBinding,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "scalar_signed_arithmetic_shift",
            ModuleName = "signed_sbyte_shift_" + methodName.ToLowerInvariant(),
            ResultWidth = 8, Signedness = "signed", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + methodName + "(System.SByte,System.Int32):System.SByte";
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
Require(inputs.Length == 2 && inputs[0].Type == new HwBitVectorType(8, HwSignedness.Signed) &&
        inputs[1].Type == new HwBitVectorType(32, HwSignedness.Signed) &&
        output.Type == new HwBitVectorType(8, HwSignedness.Signed),
    "Candidate ports must preserve signed i8 value, signed i32 count, and signed i8 result.");
HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>().ToArray();
Require(operations.Any(o => o.Opcode == "sext" && o.ResultType == new HwBitVectorType(32, HwSignedness.Signed)) &&
        operations.Any(o => o.Opcode == "ashr32_mask5" && o.ResultType == new HwBitVectorType(32)) &&
        operations.Any(o => o.Opcode == "trunc" && o.ResultType == new HwBitVectorType(8, HwSignedness.Signed)) &&
        operations.All(o => o.Overflow == HwOverflowMode.Wrap && o.Faults == HwFaultSemantics.None),
    "Candidate must sign-extend to i32, arithmetic-shift with C# mask-5 semantics, then wrap-truncate to i8.");
Require(module.Instances.Count == 0 && module.Nodes.All(n => n is not
        (HwRegisterNode or HwMemoryNode or HwChannelNode or HwAssertionNode)),
    "Shift candidate must be combinational with no state, memory, channels, assertions or instances.");

Func<sbyte, int, sbyte> CompileOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_SignedSByteShift_" + methodName,
        [CSharpSyntaxTree.ParseText(Source, parseOptions, SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult emit = compilation.Emit(image);
    Require(emit.Success, "Independent C# oracle compilation failed: " + string.Join(" | ",
        emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type oracleType = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = oracleType.GetMethod(methodName, [typeof(sbyte), typeof(int)])
        ?? throw new InvalidOperationException("Independent exact C# oracle method missing: " + methodName);
    return method.CreateDelegate<Func<sbyte, int, sbyte>>();
}

static BigInteger Evaluate(HwDesign design, sbyte input, int count, string? opcodeMutation = null,
    bool zeroExtendPromotion = false, bool removeTruncation = false)
{
    HwModule current = design.Modules.Single();
    HwPortContract valuePort = current.Ports.Single(p => p.Direction == HwPortDirection.Input && p.Type.Width == 8);
    HwPortContract countPort = current.Ports.Single(p => p.Direction == HwPortDirection.Input && p.Type.Width == 32);
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        [valuePort.Name] = new(valuePort.Type, unchecked((byte)input)),
        [countPort.Name] = new(countPort.Type, unchecked((uint)count))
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
                if (opcodeMutation is not null && operation.Opcode == "ashr32_mask5") opcode = opcodeMutation;
                if (zeroExtendPromotion && opcode == "sext") opcode = "test-zext-signed";
                if (removeTruncation && operation.Opcode == "trunc") continue;
                HwScalarValue[] arguments = operation.Operands.Select(id => values[id]).ToArray();
                HwScalarValue result;
                if (opcode == "test-zext-signed")
                    result = new(operation.ResultType, arguments[0].Bits);
                else if (opcode == "ashr32_mask6")
                {
                    BigInteger sign = BigInteger.One << 31;
                    BigInteger signed = (arguments[0].Bits & sign) == 0 ? arguments[0].Bits :
                        arguments[0].Bits - (BigInteger.One << 32);
                    BigInteger shifted = signed >> (int)(arguments[1].Bits & 63);
                    result = new(operation.ResultType, shifted & uint.MaxValue);
                }
                else if (opcode == "bitcast-mutant")
                    result = new(operation.ResultType, arguments[0].Bits);
                else
                {
                    HwOperationNode selected = operation with { Opcode = opcode };
                    result = HwScalarReferenceEvaluator.Evaluate(selected, arguments);
                }
                values.Add(operation.Id, result);
                break;
            }
        }
    }
    HwOutputDriveNode drive = current.Nodes.OfType<HwOutputDriveNode>().Single();
    if (removeTruncation)
    {
        HwOperationNode removed = current.Nodes.OfType<HwOperationNode>().Single(o => o.Opcode == "trunc");
        return values[removed.Operands[0]].Bits;
    }
    return values[drive.Value].Bits;
}

Func<sbyte, int, sbyte> oracle = CompileOracle("ShiftAlpha");
int checkedVectors = 0;
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
for (int count = -64; count <= 64; count++)
{
    byte actual = (byte)Evaluate(alpha, (sbyte)value, count);
    byte expected = unchecked((byte)oracle((sbyte)value, count));
    Require(actual == expected,
        $"HWIR/C# mismatch value={value}, count={count}: 0x{actual:x2} != 0x{expected:x2}.");
    checkedVectors++;
}
foreach (int count in new[] { int.MinValue, -1025, -33, -32, -31, -1, 0, 1, 31, 32, 33, 1024, int.MaxValue })
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
{
    byte actual = (byte)Evaluate(alpha, (sbyte)value, count);
    byte expected = unchecked((byte)oracle((sbyte)value, count));
    Require(actual == expected, $"Extreme count mismatch value={value}, count={count}.");
    checkedVectors++;
}
int equivalenceChecks = 0;
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
for (int countClass = -32; countClass < 32; countClass++)
{
    BigInteger baseResult = Evaluate(alpha, (sbyte)value, countClass);
    BigInteger wrappedResult = Evaluate(alpha, (sbyte)value, countClass + 32);
    Require(baseResult == wrappedResult,
        $"C# count mask-5 equivalence failed value={value}, count={countClass} vs {countClass + 32}.");
    equivalenceChecks++;
}

static bool Differs(Func<sbyte, int, sbyte> oracle, Func<sbyte, int, BigInteger> evaluate)
{
    for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
    for (int count = -64; count <= 64; count++)
        if (evaluate((sbyte)value, count) != unchecked((byte)oracle((sbyte)value, count))) return true;
    return false;
}

Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count, zeroExtendPromotion: true)),
    "Zero-extension mutation was not detected.");
Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count, opcodeMutation: "lshr32_mask5")),
    "Logical-right-shift mutation was not detected.");
Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count, opcodeMutation: "ashr32_mask6")),
    "Six-bit shift-count mask mutation was not detected.");
Require(Differs(oracle, (value, count) => Evaluate(alpha, value, count, removeTruncation: true)),
    "Removing the final unchecked i8 truncation was not detected.");

foreach (string method in new[] { "CheckedNarrow", "EffectfulCount" })
{
    PrototypeRoslynCandidateResult refused = Extract(method);
    Require(refused.Status != "CandidateOnly" || refused.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
            refused.Extraction.CandidateDesign is null,
        method + " must refuse the checked/effectful form.");
}

Console.WriteLine($"PASS signed sbyte arithmetic shift: i8→sign-extend i32→ashr32_mask5→unchecked trunc i8; {checkedVectors} independent C# vectors; {equivalenceChecks} count-wrap checks; sign/ashr/mask/trunc mutations detected; checked/effectful refusals; CandidateOnly.");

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
