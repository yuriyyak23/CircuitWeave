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
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                if (value == 0)
                    return 0x80;
                else
                    return value;
            }
        }
    }
    """;

const string WrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                if (value == 0)
                    return 0x81;
                else
                    return value;
            }
        }
    }
    """;

const string EffectfulCondition = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                if (value++ == 0)
                    return 0x80;
                else
                    return value;
            }
        }
    }
    """;

const string AlphaRenamedOverload = """
    namespace RenamedNamespace
    {
        public static class RenamedContainer
        {
            public static byte Choose(ushort value) => (byte)(value ^ 0x55);

            public static byte Choose(byte value)
            {
                if (value == 0)
                    return 0x80;
                else
                    return value;
            }
        }
    }
    """;

const string SourcePath = "candidate/IfElseScalar.cs";
const string Repository = "urn:circuitweave:candidate-source:if-else-scalar";
const string AssemblyName = "CW_INT06_IfElseScalar";
byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = SourcePath + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.ExactSource", "Select", ["System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8",
            ModuleName = "if_else_u8", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractRenamedMethod(string sourceText)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName + "_RenamedMethod",
        [(SourcePath, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.ExactSource", "Choose", ["System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-renamed",
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8",
            ModuleName = "if_else_u8", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    const string selector = "CandidateIfElseScalar.ExactSource.Choose(System.Byte):System.Byte";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractAlphaRenamedOverload(string sourceText)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    const string path = "candidate/renamed/ValueTransform.cs";
    const string type = "RenamedNamespace.RenamedContainer";
    const string method = "Choose";
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_AlphaRenamed",
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        type, method, ["System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-alpha-renamed-overload",
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8",
            ModuleName = "if_else_u8", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    const string selector = "RenamedNamespace.RenamedContainer.Choose(System.Byte):System.Byte";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

BigInteger Evaluate(HwDesign design, byte input)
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
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (value, bit) => value * 2 + (bit == '1' ? BigInteger.One : BigInteger.Zero)));
                break;
            case HwOperationNode operation:
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "mux" => operands[0] != BigInteger.Zero ? operands[1] : operands[2],
                    "trunc" or "zext" or "bitcast" => operands[0],
                    _ => throw new InvalidOperationException("Unsupported if/else test opcode: " + operation.Opcode)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, result & mask);
                break;
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[output.Value];
}

T CompileOracle<T>(string sourceText, string typeName = "CandidateIfElseScalar.ExactSource",
    string methodName = "Select") where T : Delegate
{
    var compilation = CSharpCompilation.Create("IndependentOracle_Select",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(typeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(byte)]) ??
        throw new InvalidOperationException("Independent oracle method with the exact byte signature was not found.");
    return (T)method.CreateDelegate(typeof(T));
}

var oracle = CompileOracle<Func<byte, byte>>(Source);
PrototypeRoslynCandidateResult candidate = Extract(Source);
Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
        candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        candidate.Extraction.CandidateDesign is not null,
    "Direct if/else candidate refused: " + string.Join(" | ",
        candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign design = candidate.Extraction.CandidateDesign!;
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(design, input);
    byte expected = oracle(input);
    Require(actual == expected, $"C# oracle mismatch at {input}: 0x{actual:X2} != 0x{expected:X2}");
}

var alphaRenamedOracle = CompileOracle<Func<byte, byte>>(AlphaRenamedOverload,
    "RenamedNamespace.RenamedContainer", "Choose");
PrototypeRoslynCandidateResult alphaRenamed = ExtractAlphaRenamedOverload(AlphaRenamedOverload);
Require(alphaRenamed.Status == "CandidateOnly" &&
        alphaRenamed.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        alphaRenamed.Extraction.CandidateDesign is not null &&
        alphaRenamed.Extraction.Admission.Symbol?.DeclaringType == "RenamedNamespace.RenamedContainer" &&
        alphaRenamed.Extraction.Admission.Symbol.Member == "Choose" &&
        alphaRenamed.Extraction.Admission.Symbol.ParameterTypes.SequenceEqual(["System.Byte"]),
    "Alpha-renamed namespace/type plus exact overloaded byte method did not lower: " + string.Join(" | ",
        alphaRenamed.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign alphaRenamedDesign = alphaRenamed.Extraction.CandidateDesign!;
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(alphaRenamedDesign, input);
    byte expected = alphaRenamedOracle(input);
    Require(actual == expected, $"Alpha-renamed overload oracle mismatch at {input}: 0x{actual:X2} != 0x{expected:X2}");
}

string renamedSource = Source.Replace("Select", "Choose", StringComparison.Ordinal);
PrototypeRoslynCandidateResult renamed = ExtractRenamedMethod(renamedSource);
Require(renamed.Status == "CandidateOnly" &&
        renamed.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamed.Extraction.CandidateDesign is not null,
    "Renaming the method changed generic if/else lowering: " + string.Join(" | ",
        renamed.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign renamedDesign = renamed.Extraction.CandidateDesign!;
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(renamedDesign, input);
    byte expected = oracle(input);
    Require(actual == expected, $"Renamed-method oracle mismatch at {input}: 0x{actual:X2} != 0x{expected:X2}");
}

PrototypeRoslynCandidateResult mutant = Extract(WrongArmMutant, ".mutant");
Require(mutant.Extraction.CandidateDesign is not null, "Wrong-arm mutant did not lower to a candidate.");
Require(Enumerable.Range(byte.MinValue, byte.MaxValue + 1).Select(value => (byte)value)
        .Any(input => (byte)Evaluate(mutant.Extraction.CandidateDesign!, input) != oracle(input)),
    "Independent C# oracle did not detect the if/else arm mutation.");

PrototypeRoslynCandidateResult effectful = Extract(EffectfulCondition, ".effectful");
Require(effectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        effectful.Extraction.CandidateDesign is null,
    "An effectful if/else selector must refuse rather than lose C# evaluation order.");
Require(effectful.Extraction.Admission.Diagnostics.Count > 0,
    "Effectful if/else refusal must carry a diagnostic.");

Console.WriteLine("S1 direct scalar if/else return: unsigned u8 (wrap, pure combinational, zero latency), renamed method, and alpha-renamed namespace/type with overloaded exact-byte symbol matched independent C# oracles for all 256 inputs; wrong-arm mutation detected; effectful post-increment condition refused (" + string.Join(',', effectful.Extraction.Admission.Diagnostics.Select(d => d.Code).Distinct()) + "); CandidateOnly/sourceRevision=NotEstablished; canonical HWIR/RTL=NotRun; sourceSha256=" + Sha(Encoding.UTF8.GetBytes(Source)) + "; renamedSourceSha256=" + Sha(Encoding.UTF8.GetBytes(renamedSource)) + "; alphaRenamedSourceSha256=" + Sha(Encoding.UTF8.GetBytes(AlphaRenamedOverload)) + "; mutantSourceSha256=" + Sha(Encoding.UTF8.GetBytes(WrongArmMutant)) + ".");
