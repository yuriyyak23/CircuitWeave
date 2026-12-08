using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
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

const string Int32Source = """
    namespace CandidateSwitchWidths
    {
        public static class ExactSource
        {
            public static int SelectSigned(int value)
            {
                switch (value)
                {
                    case int.MinValue: return 0x12345678;
                    case -1: return unchecked(value + 1);
                    case 0: return int.MaxValue;
                    case int.MaxValue: return int.MinValue;
                    default: return value;
                }
            }
        }
    }
    """;

const string Int32MissingDefault = """
    namespace CandidateSwitchWidths
    {
        public static class ExactSource
        {
            public static int SelectSigned(int value)
            {
                switch (value)
                {
                    case int.MinValue: return 0x12345678;
                    case -1: return unchecked(value + 1);
                    case 0: return int.MaxValue;
                    case int.MaxValue: return int.MinValue;
                }
                return value;
            }
        }
    }
    """;

const string UInt64Source = """
    namespace CandidateSwitchWidths
    {
        public static class ExactSource
        {
            public static ulong SelectUnsigned(ulong value)
            {
                switch (value)
                {
                    case 0x0000000000000000UL: return 0x123456789abcdef0UL;
                    case 0x7fffffffffffffffUL: return 0x8000000000000001UL;
                    case 0x8000000000000000UL: return 0x0000000000000080UL;
                    case 0xffffffffffffffffUL: return value;
                    default: return value;
                }
            }
        }
    }
    """;

const string UInt64MissingDefault = """
    namespace CandidateSwitchWidths
    {
        public static class ExactSource
        {
            public static ulong SelectUnsigned(ulong value)
            {
                switch (value)
                {
                    case 0x0000000000000000UL: return 0x123456789abcdef0UL;
                    case 0x7fffffffffffffffUL: return 0x8000000000000001UL;
                    case 0x8000000000000000UL: return 0x0000000000000080UL;
                    case 0xffffffffffffffffUL: return value;
                }
                return value;
            }
        }
    }
    """;

const string SourcePath = "candidate/Signed64Switch.cs";
const string Repository = "urn:circuitweave:candidate-source:signed64-switch";
const string AssemblyName = "CW_INT06_SwitchSigned64";
byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string sourceText, string caseName, string scalarType,
    HwSignedness signedness, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = SourcePath + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateSwitchWidths.ExactSource", caseName, [scalarType], scalarType);
    int width = scalarType switch
    {
        "System.Int32" or "System.UInt32" => 32,
        "System.Int64" or "System.UInt64" => 64,
        _ => throw new ArgumentOutOfRangeException(nameof(scalarType))
    };
    var binding = new HardwareBindingEntry
    {
        BindingId = "switch-width-" + width + "-" + signedness.ToString().ToLowerInvariant() + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "switch-width-" + width,
            ModuleName = "switch_width_" + width, ResultWidth = width,
            Signedness = signedness.ToString().ToLowerInvariant(), Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

BigInteger Evaluate(HwDesign design, BigInteger inputBits)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    HwPortContract inputPort = module.Ports.Single(p => p.Direction == HwPortDirection.Input);
    values.Add(inputPort.Name, inputBits);
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (value, bit) => value * 2 + (bit == '1' ? BigInteger.One : BigInteger.Zero)));
                break;
            case HwOperationNode operation:
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "add" => operands[0] + operands[1],
                    "sub" => operands[0] - operands[1],
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "or" => operands[0] | operands[1],
                    "mux" => operands[0] != BigInteger.Zero ? operands[1] : operands[2],
                    "trunc" or "zext" or "bitcast" => operands[0],
                    _ => throw new InvalidOperationException("Unsupported switch test opcode: " + operation.Opcode)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, result & mask);
                break;
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[output.Value];
}

T CompileOracle<T>(string sourceText, string methodName) where T : Delegate
{
    var compilation = CSharpCompilation.Create("IndependentOracle_" + methodName,
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateSwitchWidths.ExactSource")!;
    return (T)type.GetMethod(methodName)!.CreateDelegate(typeof(T));
}

var intOracle = CompileOracle<Func<int, int>>(Int32Source, "SelectSigned");
PrototypeRoslynCandidateResult intCandidate = Extract(Int32Source, "SelectSigned", "System.Int32", HwSignedness.Signed);
Require(intCandidate.Status == "CandidateOnly" && intCandidate.SourceRevision == "NotEstablished" &&
        intCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        intCandidate.Extraction.CandidateDesign is not null,
    "Signed int switch candidate refused: " + string.Join(" | ",
        intCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign intDesign = intCandidate.Extraction.CandidateDesign!;
int[] intInputs = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, int.MaxValue - 1, int.MaxValue];
foreach (int input in intInputs)
{
    uint actual = (uint)Evaluate(intDesign, unchecked((uint)input));
    uint expected = unchecked((uint)intOracle(input));
    Require(actual == expected, $"int C# oracle mismatch at {input}: 0x{actual:X8} != 0x{expected:X8}");
}
string intLabelMutant = Int32Source.Replace("case int.MinValue:", "case int.MinValue + 1:", StringComparison.Ordinal);
Require(intLabelMutant != Int32Source, "Signed int case-label mutation did not change fixture bytes");
var intMutant = Extract(intLabelMutant, "SelectSigned", "System.Int32", HwSignedness.Signed, ".mutant-label");
Require(intMutant.Extraction.CandidateDesign is not null &&
        (uint)Evaluate(intMutant.Extraction.CandidateDesign, unchecked((uint)int.MinValue)) !=
        unchecked((uint)intOracle(int.MinValue)), "Oracle did not detect the signed int case-label mutation");
var intMissing = Extract(Int32MissingDefault, "SelectSigned", "System.Int32", HwSignedness.Signed, ".missing-default");
Require(intMissing.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        intMissing.Extraction.CandidateDesign is null, "Signed int switch without final default must refuse");

string renamedIntSource = Int32Source.Replace("SelectSigned", "RenamedSigned", StringComparison.Ordinal);
var renamedIntOracle = CompileOracle<Func<int, int>>(renamedIntSource, "RenamedSigned");
var renamedIntCandidate = Extract(renamedIntSource, "RenamedSigned", "System.Int32", HwSignedness.Signed, ".renamed");
Require(renamedIntCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamedIntCandidate.Extraction.CandidateDesign is not null,
    "Renaming the signed int method changed generic switch lowering: " + string.Join(" | ",
        renamedIntCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (int input in intInputs)
    Require((uint)Evaluate(renamedIntCandidate.Extraction.CandidateDesign!, unchecked((uint)input)) ==
            unchecked((uint)renamedIntOracle(input)), $"Renamed signed int oracle mismatch at {input}.");

var ulongOracle = CompileOracle<Func<ulong, ulong>>(UInt64Source, "SelectUnsigned");
PrototypeRoslynCandidateResult ulongCandidate = Extract(UInt64Source, "SelectUnsigned", "System.UInt64", HwSignedness.Unsigned);
Require(ulongCandidate.Status == "CandidateOnly" && ulongCandidate.SourceRevision == "NotEstablished" &&
        ulongCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        ulongCandidate.Extraction.CandidateDesign is not null,
    "Unsigned ulong switch candidate refused: " + string.Join(" | ",
        ulongCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign ulongDesign = ulongCandidate.Extraction.CandidateDesign!;
SortedSet<ulong> ulongInputs = [];
void Add64Neighborhood(ulong center)
{
    ulong lower = center >= 2 ? center - 2 : 0;
    ulong upper = ulong.MaxValue - center >= 2 ? center + 2 : ulong.MaxValue;
    for (ulong value = lower; ; value++)
    {
        ulongInputs.Add(value);
        if (value == upper) break;
    }
}
foreach (ulong center in new[] { 0UL, 0x7fffffffffffffffUL, 0x8000000000000000UL, ulong.MaxValue })
    Add64Neighborhood(center);
ulong random = 0x9e3779b97f4a7c15UL;
for (int index = 0; index < 512; index++)
{
    random ^= random << 13;
    random ^= random >> 7;
    random ^= random << 17;
    ulongInputs.Add(random);
}
foreach (ulong input in ulongInputs)
{
    ulong actual = (ulong)Evaluate(ulongDesign, input);
    Require(actual == ulongOracle(input), $"ulong C# oracle mismatch at 0x{input:X16}: 0x{actual:X16} != 0x{ulongOracle(input):X16}");
}
string ulongLabelMutant = UInt64Source.Replace("case 0x8000000000000000UL:", "case 0x0000000000000080UL:", StringComparison.Ordinal);
Require(ulongLabelMutant != UInt64Source, "ulong high-bit case-label mutation did not change fixture bytes");
var ulongMutant = Extract(ulongLabelMutant, "SelectUnsigned", "System.UInt64", HwSignedness.Unsigned, ".mutant-label");
Require(ulongMutant.Extraction.CandidateDesign is not null &&
        (ulong)Evaluate(ulongMutant.Extraction.CandidateDesign, 0x8000000000000000UL) !=
        ulongOracle(0x8000000000000000UL), "Oracle did not detect the ulong case-width mutation");
string ulongArmMutant = UInt64Source.Replace("return 0x0000000000000080UL;", "return 0x0000000000000081UL;", StringComparison.Ordinal);
Require(ulongArmMutant != UInt64Source, "ulong return-arm mutation did not change fixture bytes");
var ulongArm = Extract(ulongArmMutant, "SelectUnsigned", "System.UInt64", HwSignedness.Unsigned, ".mutant-arm");
Require(ulongArm.Extraction.CandidateDesign is not null &&
        (ulong)Evaluate(ulongArm.Extraction.CandidateDesign, 0x8000000000000000UL) !=
        ulongOracle(0x8000000000000000UL), "Oracle did not detect the ulong wrong-arm mutation");
var ulongMissing = Extract(UInt64MissingDefault, "SelectUnsigned", "System.UInt64", HwSignedness.Unsigned, ".missing-default");
Require(ulongMissing.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        ulongMissing.Extraction.CandidateDesign is null, "Unsigned ulong switch without final default must refuse");

string renamedUlongSource = UInt64Source.Replace("SelectUnsigned", "RenamedUnsigned64", StringComparison.Ordinal);
var renamedUlongOracle = CompileOracle<Func<ulong, ulong>>(renamedUlongSource, "RenamedUnsigned64");
var renamedUlongCandidate = Extract(renamedUlongSource, "RenamedUnsigned64", "System.UInt64",
    HwSignedness.Unsigned, ".renamed");
Require(renamedUlongCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamedUlongCandidate.Extraction.CandidateDesign is not null,
    "Renaming the ulong method changed generic switch lowering: " + string.Join(" | ",
        renamedUlongCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (ulong input in ulongInputs)
    Require((ulong)Evaluate(renamedUlongCandidate.Extraction.CandidateDesign!, input) == renamedUlongOracle(input),
        $"Renamed ulong oracle mismatch at 0x{input:X16}.");

Console.WriteLine($"S1 switch returns: signed int boundary cases ({intInputs.Length}) and unsigned ulong boundary/seeded grid ({ulongInputs.Count}) match independent exact-source C# oracles; renamed method identifiers match the same oracle grids; signed/64-bit high-label and arm mutations detected; missing-default forms refused; CandidateOnly/sourceRevision=NotEstablished; canonical HWIR/RTL=NotRun.");
