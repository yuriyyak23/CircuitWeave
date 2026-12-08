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

const string Source = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static ushort Unsigned16(ushort value)
            {
                switch (value)
                {
                    case 0x007f: return 0x1234;
                    case 0x8000: return unchecked((ushort)(value + 1));
                    case 0xffff: return 0xabcd;
                    default: return value;
                }
            }
        }
    }
    """;

const string MissingDefaultSource = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static ushort Unsigned16(ushort value)
            {
                switch (value)
                {
                    case 0x007f: return 0x1234;
                    case 0x8000: return unchecked((ushort)(value + 1));
                    case 0xffff: return 0xabcd;
                }
                return value;
            }
        }
    }
    """;

const string ByteSource = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static byte Unsigned8(byte value)
            {
                switch (value)
                {
                    case 0x7f: return 0x34;
                    case 0x80: return unchecked((byte)(value + 1));
                    case 0xff: return 0xcd;
                    default: return value;
                }
            }
        }
    }
    """;

const string ByteMissingDefaultSource = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static byte Unsigned8(byte value)
            {
                switch (value)
                {
                    case 0x7f: return 0x34;
                    case 0x80: return unchecked((byte)(value + 1));
                    case 0xff: return 0xcd;
                }
                return value;
            }
        }
    }
    """;

const string Unsigned32Source = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static uint Unsigned32(uint value)
            {
                switch (value)
                {
                    case 0x00000000u: return 0x12345678u;
                    case 0x7fffffffu: return 0x87654321u;
                    case 0x80000000u: return unchecked(value + 1u);
                    case 0xffffffffu: return 0x89abcdefu;
                    default: return value;
                }
            }
        }
    }
    """;

const string Unsigned32MissingDefaultSource = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static uint Unsigned32(uint value)
            {
                switch (value)
                {
                    case 0x00000000u: return 0x12345678u;
                    case 0x7fffffffu: return 0x87654321u;
                    case 0x80000000u: return unchecked(value + 1u);
                    case 0xffffffffu: return 0x89abcdefu;
                }
                return value;
            }
        }
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
const string sourcePath = "candidate/Unsigned16Switch.cs";
const string repository = "urn:circuitweave:candidate-source:ushort-switch";
const string assembly = "CW_INT06_UShortSwitch";
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string sourceText, string suffix = "",
    string methodName = "Unsigned16", string scalarType = "System.UInt16", int width = 16)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = sourcePath + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, assembly + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(repository, "NotEstablished",
        "CandidateSwitches.ExactSource", methodName, [scalarType], scalarType);
    var binding = new HardwareBindingEntry
    {
        BindingId = "candidate-switch-" + methodName.ToLowerInvariant() + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "candidate-switch-" + methodName.ToLowerInvariant(),
            ModuleName = "candidate_switch_" + methodName.ToLowerInvariant(), ResultWidth = width,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

T CompileOracle<T>(string sourceText, string methodName) where T : Delegate
{
    var compilation = CSharpCompilation.Create("RenamedSwitchOracle_" + methodName,
        [CSharpSyntaxTree.ParseText(sourceText, new CSharpParseOptions(LanguageVersion.CSharp15), sourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent renamed switch oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateSwitches.ExactSource")!;
    return (T)type.GetMethod(methodName)!.CreateDelegate(typeof(T));
}

BigInteger Evaluate(HwDesign design, BigInteger input)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    HwPortContract inputPort = module.Ports.Single(p => p.Direction == HwPortDirection.Input);
    values.Add(inputPort.Name, input);
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                BigInteger bits = constant.BitPattern.Aggregate(BigInteger.Zero,
                    (value, bit) => value * 2 + (bit == '1' ? BigInteger.One : BigInteger.Zero));
                values.Add(constant.Id, bits);
                break;
            case HwOperationNode operation:
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "add" => operands[0] + operands[1],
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

var oracleCompilation = CSharpCompilation.Create("UShortSwitchIndependentOracle",
    [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), sourcePath, Encoding.UTF8)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
using var oracleImage = new MemoryStream();
EmitResult emitted = oracleCompilation.Emit(oracleImage);
Require(emitted.Success, "Independent C# oracle failed: " + string.Join(" | ",
    emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
Type oracleType = Assembly.Load(oracleImage.ToArray()).GetType("CandidateSwitches.ExactSource")!;
Func<ushort, ushort> oracle = oracleType.GetMethod("Unsigned16")!.CreateDelegate<Func<ushort, ushort>>();

PrototypeRoslynCandidateResult accepted = Extract(Source);
Require(accepted.Status == "CandidateOnly" && accepted.SourceRevision == "NotEstablished" &&
        accepted.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        accepted.Extraction.CandidateDesign is not null,
    "Exact ushort switch-return candidate refused: " + string.Join(" | ",
        accepted.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));

HwDesign design = accepted.Extraction.CandidateDesign!;
for (int value = ushort.MinValue; value <= ushort.MaxValue; value++)
{
    ushort input = (ushort)value;
    ushort actual = (ushort)Evaluate(design, input);
    Require(actual == oracle(input), $"ushort C# oracle mismatch at 0x{input:X4}: {actual:X4} != {oracle(input):X4}");
}

string narrowLabelSource = Source.Replace("case 0x8000:", "case 0x0080:", StringComparison.Ordinal);
Require(narrowLabelSource != Source, "Case-width mutation did not change fixture bytes");
PrototypeRoslynCandidateResult narrowLabel = Extract(narrowLabelSource, ".narrow-label");
Require(narrowLabel.Extraction.CandidateDesign is not null &&
        (ushort)Evaluate(narrowLabel.Extraction.CandidateDesign, 0x8000) != oracle(0x8000),
    "Oracle did not detect the 0x8000-to-0x0080 case-label mutation");

string armSource = Source.Replace("return 0xabcd;", "return 0xabcc;", StringComparison.Ordinal);
Require(armSource != Source, "Return-arm mutation did not change fixture bytes");
PrototypeRoslynCandidateResult arm = Extract(armSource, ".wrong-arm");
Require(arm.Extraction.CandidateDesign is not null &&
        (ushort)Evaluate(arm.Extraction.CandidateDesign, ushort.MaxValue) != oracle(ushort.MaxValue),
    "Oracle did not detect the wrong switch-return arm mutation");

PrototypeRoslynCandidateResult missingDefault = Extract(MissingDefaultSource, ".missing-default");
Require(missingDefault.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        missingDefault.Extraction.CandidateDesign is null,
    "A switch-return method without a final default arm must refuse");

var byteOracleCompilation = CSharpCompilation.Create("ByteSwitchIndependentOracle",
    [CSharpSyntaxTree.ParseText(ByteSource, new CSharpParseOptions(LanguageVersion.CSharp15), sourcePath, Encoding.UTF8)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
using var byteOracleImage = new MemoryStream();
EmitResult byteEmitted = byteOracleCompilation.Emit(byteOracleImage);
Require(byteEmitted.Success, "Independent byte C# oracle failed: " + string.Join(" | ",
    byteEmitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
Type byteOracleType = Assembly.Load(byteOracleImage.ToArray()).GetType("CandidateSwitches.ExactSource")!;
Func<byte, byte> byteOracle = byteOracleType.GetMethod("Unsigned8")!.CreateDelegate<Func<byte, byte>>();
PrototypeRoslynCandidateResult byteAccepted = Extract(ByteSource, ".byte8", "Unsigned8", "System.Byte", 8);
Require(byteAccepted.Status == "CandidateOnly" && byteAccepted.SourceRevision == "NotEstablished" &&
        byteAccepted.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        byteAccepted.Extraction.CandidateDesign is not null,
    "Exact byte switch-return candidate refused: " + string.Join(" | ",
        byteAccepted.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(byteAccepted.Extraction.CandidateDesign!, input);
    Require(actual == byteOracle(input), $"byte C# oracle mismatch at 0x{input:X2}: {actual:X2} != {byteOracle(input):X2}");
}
string byteNarrowLabelSource = ByteSource.Replace("case 0x80:", "case 0x08:", StringComparison.Ordinal);
Require(byteNarrowLabelSource != ByteSource, "byte case-width mutation did not change fixture bytes");
PrototypeRoslynCandidateResult byteNarrowLabel = Extract(byteNarrowLabelSource,
    ".byte8-narrow-label", "Unsigned8", "System.Byte", 8);
Require(byteNarrowLabel.Extraction.CandidateDesign is not null &&
        (byte)Evaluate(byteNarrowLabel.Extraction.CandidateDesign, 0x80) != byteOracle(0x80),
    "Oracle did not detect the 0x80-to-0x08 byte case-label mutation");
string byteArmSource = ByteSource.Replace("return 0xcd;", "return 0xcc;", StringComparison.Ordinal);
Require(byteArmSource != ByteSource, "byte return-arm mutation did not change fixture bytes");
PrototypeRoslynCandidateResult byteArm = Extract(byteArmSource,
    ".byte8-wrong-arm", "Unsigned8", "System.Byte", 8);
Require(byteArm.Extraction.CandidateDesign is not null &&
        (byte)Evaluate(byteArm.Extraction.CandidateDesign, byte.MaxValue) != byteOracle(byte.MaxValue),
    "Oracle did not detect the wrong byte switch-return arm mutation");
PrototypeRoslynCandidateResult byteMissingDefault = Extract(ByteMissingDefaultSource,
    ".byte8-missing-default", "Unsigned8", "System.Byte", 8);
Require(byteMissingDefault.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        byteMissingDefault.Extraction.CandidateDesign is null,
    "A byte switch-return method without a final default arm must refuse");

var unsigned32OracleCompilation = CSharpCompilation.Create("UInt32SwitchIndependentOracle",
    [CSharpSyntaxTree.ParseText(Unsigned32Source,
        new CSharpParseOptions(LanguageVersion.CSharp15), sourcePath, Encoding.UTF8)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
using var unsigned32OracleImage = new MemoryStream();
EmitResult unsigned32Emitted = unsigned32OracleCompilation.Emit(unsigned32OracleImage);
Require(unsigned32Emitted.Success, "Independent uint C# oracle failed: " + string.Join(" | ",
    unsigned32Emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
Type unsigned32OracleType = Assembly.Load(unsigned32OracleImage.ToArray()).GetType("CandidateSwitches.ExactSource")!;
Func<uint, uint> unsigned32Oracle = unsigned32OracleType.GetMethod("Unsigned32")!
    .CreateDelegate<Func<uint, uint>>();
PrototypeRoslynCandidateResult unsigned32Accepted = Extract(Unsigned32Source,
    ".uint32", "Unsigned32", "System.UInt32", 32);
Require(unsigned32Accepted.Status == "CandidateOnly" && unsigned32Accepted.SourceRevision == "NotEstablished" &&
        unsigned32Accepted.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        unsigned32Accepted.Extraction.CandidateDesign is not null,
    "Exact uint switch-return candidate refused: " + string.Join(" | ",
        unsigned32Accepted.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));

SortedSet<uint> unsigned32Inputs = [];
void AddUnsigned32Neighborhood(uint center)
{
    ulong lower = center >= 2 ? (ulong)center - 2 : 0;
    ulong upper = Math.Min(uint.MaxValue, (ulong)center + 2);
    for (ulong value = lower; value <= upper; value++) unsigned32Inputs.Add((uint)value);
}
foreach (uint center in new uint[]
{
    0u, 0x7fffffffu, 0x80000000u, uint.MaxValue
})
    AddUnsigned32Neighborhood(center);
uint variedState = 0x9e3779b9u;
for (int index = 0; index < 1024; index++)
{
    variedState ^= variedState << 13;
    variedState ^= variedState >> 17;
    variedState ^= variedState << 5;
    unsigned32Inputs.Add(variedState);
}
int unsigned32Vectors = 0;
foreach (uint input in unsigned32Inputs)
{
    uint actual = (uint)Evaluate(unsigned32Accepted.Extraction.CandidateDesign!, input);
    uint expected = unsigned32Oracle(input);
    Require(actual == expected,
        $"uint C# oracle mismatch at 0x{input:X8}: {actual:X8} != {expected:X8}");
    unsigned32Vectors++;
}

string unsigned32NarrowLabelSource = Unsigned32Source.Replace(
    "case 0x80000000u:", "case 0x00000080u:", StringComparison.Ordinal);
Require(unsigned32NarrowLabelSource != Unsigned32Source,
    "uint high-bit case-width mutation did not change fixture bytes");
PrototypeRoslynCandidateResult unsigned32NarrowLabel = Extract(unsigned32NarrowLabelSource,
    ".uint32-narrow-label", "Unsigned32", "System.UInt32", 32);
Require(unsigned32NarrowLabel.Extraction.CandidateDesign is not null &&
        (uint)Evaluate(unsigned32NarrowLabel.Extraction.CandidateDesign, 0x80000000u) !=
        unsigned32Oracle(0x80000000u),
    "Oracle did not detect the 0x80000000-to-0x00000080 case-label mutation");
string unsigned32ArmSource = Unsigned32Source.Replace(
    "return 0x89abcdefu;", "return 0x89abcdeeu;", StringComparison.Ordinal);
Require(unsigned32ArmSource != Unsigned32Source, "uint return-arm mutation did not change fixture bytes");
PrototypeRoslynCandidateResult unsigned32Arm = Extract(unsigned32ArmSource,
    ".uint32-wrong-arm", "Unsigned32", "System.UInt32", 32);
Require(unsigned32Arm.Extraction.CandidateDesign is not null &&
        (uint)Evaluate(unsigned32Arm.Extraction.CandidateDesign, uint.MaxValue) !=
        unsigned32Oracle(uint.MaxValue),
    "Oracle did not detect the wrong uint switch-return arm mutation");
PrototypeRoslynCandidateResult unsigned32MissingDefault = Extract(Unsigned32MissingDefaultSource,
    ".uint32-missing-default", "Unsigned32", "System.UInt32", 32);
Require(unsigned32MissingDefault.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        unsigned32MissingDefault.Extraction.CandidateDesign is null,
    "A uint switch-return method without a final default arm must refuse");

string renamedUshortSource = Source.Replace("Unsigned16", "RenamedUshort", StringComparison.Ordinal);
var renamedUshortCandidate = Extract(renamedUshortSource, ".renamed-ushort", "RenamedUshort", "System.UInt16", 16);
var renamedUshortOracle = CompileOracle<Func<ushort, ushort>>(renamedUshortSource, "RenamedUshort");
Require(renamedUshortCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamedUshortCandidate.Extraction.CandidateDesign is not null,
    "Renaming the ushort method changed generic switch lowering: " + string.Join(" | ",
        renamedUshortCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = ushort.MinValue; value <= ushort.MaxValue; value++)
{
    ushort input = (ushort)value;
    Require((ushort)Evaluate(renamedUshortCandidate.Extraction.CandidateDesign!, input) == renamedUshortOracle(input),
        $"Renamed ushort oracle mismatch at 0x{input:X4}.");
}

string renamedByteSource = ByteSource.Replace("Unsigned8", "RenamedByte", StringComparison.Ordinal);
var renamedByteCandidate = Extract(renamedByteSource, ".renamed-byte", "RenamedByte", "System.Byte", 8);
var renamedByteOracle = CompileOracle<Func<byte, byte>>(renamedByteSource, "RenamedByte");
Require(renamedByteCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamedByteCandidate.Extraction.CandidateDesign is not null,
    "Renaming the byte method changed generic switch lowering: " + string.Join(" | ",
        renamedByteCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    Require((byte)Evaluate(renamedByteCandidate.Extraction.CandidateDesign!, input) == renamedByteOracle(input),
        $"Renamed byte oracle mismatch at 0x{input:X2}.");
}

string renamedUintSource = Unsigned32Source.Replace("Unsigned32", "RenamedUint32", StringComparison.Ordinal);
var renamedUintCandidate = Extract(renamedUintSource, ".renamed-uint32", "RenamedUint32", "System.UInt32", 32);
var renamedUintOracle = CompileOracle<Func<uint, uint>>(renamedUintSource, "RenamedUint32");
Require(renamedUintCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamedUintCandidate.Extraction.CandidateDesign is not null,
    "Renaming the uint method changed generic switch lowering: " + string.Join(" | ",
        renamedUintCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (uint input in unsigned32Inputs)
    Require((uint)Evaluate(renamedUintCandidate.Extraction.CandidateDesign!, input) == renamedUintOracle(input),
        $"Renamed uint oracle mismatch at 0x{input:X8}.");

Console.WriteLine($"S1 switch returns: ushort full domain (65,536), byte full domain (256), and uint boundary/seeded grid ({unsigned32Vectors}) match independent exact-source C# oracles; all three renamed method identifiers match those same oracle grids; high-bit case-width and return-arm mutations detected; missing-default forms refused; CandidateOnly/sourceRevision=NotEstablished; canonical HWIR/RTL=NotRun.");
