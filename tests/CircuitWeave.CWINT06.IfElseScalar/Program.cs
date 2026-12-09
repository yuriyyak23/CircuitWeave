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

const string SignedSource = """
    namespace CandidateIfElseScalar
    {
        public static class SignedExactSource
        {
            public static sbyte Select(sbyte value)
            {
                if (value < 0)
                    return -1;
                else
                    return value;
            }
        }
    }
    """;

const string SignedWrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class SignedExactSource
        {
            public static sbyte Select(sbyte value)
            {
                if (value < 0)
                    return 1;
                else
                    return value;
            }
        }
    }
    """;

const string SignedWrongComparisonMutant = """
    namespace CandidateIfElseScalar
    {
        public static class SignedExactSource
        {
            public static sbyte Select(sbyte value)
            {
                if (value <= 0)
                    return -1;
                else
                    return value;
            }
        }
    }
    """;

const string SignedSourceSha256 = "c86f90d13f4868aaac4b4e492144eff8d1d8a90f84cbf56aea17586ce90f8892";

const string DynamicNestedSource = """
    namespace CandidateIfElseScalar
    {
        public static class NestedExactSource
        {
            public static byte SelectNested(byte outer, byte inner)
            {
                if (outer == 0)
                {
                    if (inner == 0) return 0x10;
                    else return 0x20;
                }
                else
                {
                    if (inner == 0) return 0x30;
                    else return 0x40;
                }
            }
        }
    }
    """;

const string DynamicNestedEffectfulSource = """
    namespace CandidateIfElseScalar
    {
        public static class NestedExactSource
        {
            public static byte SelectNested(byte outer, byte inner)
            {
                if (outer == 0)
                {
                    if (inner++ == 0) return 0x10;
                    else return 0x20;
                }
                else
                {
                    if (inner == 0) return 0x30;
                    else return 0x40;
                }
            }
        }
    }
    """;

const string AssignedLocalMergeSource = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte result;
                if (value == 0)
                    result = 0x80;
                else
                    result = value;
                return result;
            }
        }
    }
    """;

const string AssignedLocalMergeWrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte result;
                if (value == 0)
                    result = 0x81;
                else
                    result = value;
                return result;
            }
        }
    }
    """;

const string AssignedLocalMergeEffectful = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte result;
                if (value == 0)
                    result = value++;
                else
                    result = value;
                return result;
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

PrototypeRoslynCandidateResult ExtractSigned(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = "candidate/SignedIfElseScalar.cs" + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_Signed" + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.SignedExactSource", "Select", ["System.SByte"], "System.SByte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-i8" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_i8_signed_lt",
            ModuleName = "if_else_i8_signed_lt", ResultWidth = 8,
            Signedness = "signed", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractDynamicNested(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    const string path = "candidate/DynamicNestedReturns.cs";
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_DynamicNested" + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.NestedExactSource", "SelectNested",
        ["System.Byte", "System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-dynamic-nested" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8_dynamic_nested",
            ModuleName = "if_else_u8_dynamic_nested", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    const string selector = "CandidateIfElseScalar.NestedExactSource.SelectNested(System.Byte,System.Byte):System.Byte";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

Func<byte, byte, byte> CompileDynamicNestedOracle(string sourceText)
{
    var compilation = CSharpCompilation.Create("IndependentOracle_DynamicNested",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), "candidate/DynamicNestedReturns.cs", Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent dynamic nested C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateIfElseScalar.NestedExactSource")!;
    MethodInfo method = type.GetMethod("SelectNested", [typeof(byte), typeof(byte)]) ??
        throw new InvalidOperationException("Independent oracle method with exact (byte,byte) signature was not found.");
    return method.CreateDelegate<Func<byte, byte, byte>>();
}

BigInteger Evaluate(HwDesign design, params byte[] inputs)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    var valueTypes = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
    HwPortContract[] inputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
    Require(inputPorts.Length == inputs.Length, "Candidate input arity differs from the semantic fixture.");
    for (int i = 0; i < inputs.Length; ++i)
    {
        values.Add(inputPorts[i].Name, inputs[i]);
        valueTypes.Add(inputPorts[i].Name, inputPorts[i].Type);
    }
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (value, bit) => value * 2 + (bit == '1' ? BigInteger.One : BigInteger.Zero)));
                valueTypes.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode operation:
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "lt_signed" => SignedValue(operands[0], valueTypes[operation.Operands[0]]) <
                        SignedValue(operands[1], valueTypes[operation.Operands[1]]) ? BigInteger.One : BigInteger.Zero,
                    "not" => ~operands[0],
                    "sub" => operands[0] - operands[1],
                    "mux" => operands[0] != BigInteger.Zero ? operands[1] : operands[2],
                    "sext" => SignedValue(operands[0], valueTypes[operation.Operands[0]]),
                    "trunc" or "zext" or "bitcast" => operands[0],
                    _ => throw new InvalidOperationException("Unsupported if/else test opcode: " + operation.Opcode)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, result & mask);
                valueTypes.Add(operation.Id, operation.ResultType);
                break;
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[output.Value];
}

static BigInteger SignedValue(BigInteger raw, HwBitVectorType type)
{
    BigInteger signBit = BigInteger.One << (type.Width - 1);
    return (raw & signBit) == BigInteger.Zero ? raw : raw - (BigInteger.One << type.Width);
}

BigInteger EvaluateSigned(HwDesign design, sbyte input) =>
    Evaluate(design, unchecked((byte)input));

Func<sbyte, sbyte> CompileSignedOracle(string sourceText)
{
    var compilation = CSharpCompilation.Create("IndependentOracle_SignedSelect",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent signed C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateIfElseScalar.SignedExactSource")!;
    MethodInfo method = type.GetMethod("Select", [typeof(sbyte)]) ??
        throw new InvalidOperationException("Independent oracle method with exact sbyte signature was not found.");
    return method.CreateDelegate<Func<sbyte, sbyte>>();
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

Func<sbyte, sbyte> signedOracle = CompileSignedOracle(SignedSource);
Require(Sha(Encoding.UTF8.GetBytes(SignedSource)) == SignedSourceSha256,
    "Signed i8 fixture source bytes differ from the pinned input.");
PrototypeRoslynCandidateResult signedCandidate = ExtractSigned(SignedSource);
Require(signedCandidate.Status == "CandidateOnly" && signedCandidate.SourceRevision == "NotEstablished" &&
        signedCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        signedCandidate.Extraction.CandidateDesign is not null,
    "Signed i8 if/else candidate refused: " + string.Join(" | ",
        signedCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign signedDesign = signedCandidate.Extraction.CandidateDesign!;
HwPrototypeValidationResult signedValidation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(signedDesign);
Require(signedValidation.Accepted,
    "Signed i8 if/else candidate must pass fail-closed prototype HWIR validation: " +
    string.Join(" | ", signedValidation.Diagnostics.Select(d => d.Code + ":" + d.Message)));
PrototypeCandidatePayloadV1 signedPayload = PrototypeCandidatePayloadV1Codec.Create(signedValidation.Validated!);
byte[] signedPayloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(signedPayload);
var signedPayloadRoundTrip = PrototypeCandidatePayloadV1Codec.Deserialize(signedPayloadBytes);
Require(signedPayloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(signedPayloadRoundTrip.Artifact)) &&
        signedPayloadRoundTrip.Candidate.CandidateDesignDigest == signedValidation.Validated!.CandidateDesignDigest,
    "Signed i8 CandidateOnly payload must survive a byte-exact v1 round trip.");
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
{
    sbyte input = (sbyte)value;
    sbyte actual = unchecked((sbyte)(byte)EvaluateSigned(signedDesign, input));
    sbyte expected = signedOracle(input);
    Require(actual == expected, $"Signed C# oracle mismatch at {input}: {actual} != {expected}");
}

PrototypeRoslynCandidateResult signedArmMutant = ExtractSigned(SignedWrongArmMutant, ".wrong-arm");
Require(signedArmMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(sbyte.MinValue, byte.MaxValue + 1).Select(value => (sbyte)value)
            .Any(input => unchecked((sbyte)(byte)EvaluateSigned(signedArmMutant.Extraction.CandidateDesign!, input)) != signedOracle(input)),
    "Independent signed C# oracle did not detect the if/else return-arm mutation.");
PrototypeRoslynCandidateResult signedComparisonMutant = ExtractSigned(SignedWrongComparisonMutant, ".wrong-comparison");
Require(signedComparisonMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(sbyte.MinValue, byte.MaxValue + 1).Select(value => (sbyte)value)
            .Any(input => unchecked((sbyte)(byte)EvaluateSigned(signedComparisonMutant.Extraction.CandidateDesign!, input)) != signedOracle(input)),
    "Independent signed C# oracle did not detect the signed comparison boundary mutation.");

Func<byte, byte, byte> dynamicNestedOracle = CompileDynamicNestedOracle(DynamicNestedSource);
PrototypeRoslynCandidateResult dynamicNested = ExtractDynamicNested(DynamicNestedSource);
Require(dynamicNested.Status == "CandidateOnly" &&
        dynamicNested.SourceRevision == "NotEstablished" &&
        dynamicNested.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        dynamicNested.Extraction.CandidateDesign is not null &&
        dynamicNested.Extraction.Admission.Symbol?.ParameterTypes.SequenceEqual(["System.Byte", "System.Byte"]) == true,
    "Fully dynamic nested direct-return tree did not lower with exact two-byte selector ownership: " +
    string.Join(" | ", dynamicNested.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign dynamicNestedDesign = dynamicNested.Extraction.CandidateDesign!;
for (int outerValue = byte.MinValue; outerValue <= byte.MaxValue; ++outerValue)
for (int innerValue = byte.MinValue; innerValue <= byte.MaxValue; ++innerValue)
{
    byte outer = (byte)outerValue, inner = (byte)innerValue;
    byte actual = (byte)Evaluate(dynamicNestedDesign, outer, inner);
    byte expected = dynamicNestedOracle(outer, inner);
    Require(actual == expected,
        $"Fully dynamic nested return tree mismatch at outer={outer}, inner={inner}: {actual} != {expected}");
}
PrototypeRoslynCandidateResult nestedMuxMutant = ExtractDynamicNested(
    DynamicNestedSource.Replace("return 0x20;", "return 0x21;", StringComparison.Ordinal), ".mutated");
Require(nestedMuxMutant.Extraction.CandidateDesign is not null &&
        (byte)Evaluate(nestedMuxMutant.Extraction.CandidateDesign!, 0, 1) != dynamicNestedOracle(0, 1),
    "Nested return-arm mutation was not detected at its selected branch");
PrototypeRoslynCandidateResult dynamicNestedEffectful = ExtractDynamicNested(DynamicNestedEffectfulSource, ".effectful");
Require(dynamicNestedEffectful.Status == "Refused" &&
        dynamicNestedEffectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Effectful nested selector was not refused");

Func<byte, byte> assignedLocalMergeOracle = CompileOracle<Func<byte, byte>>(AssignedLocalMergeSource);
PrototypeRoslynCandidateResult assignedLocalMerge = Extract(AssignedLocalMergeSource, ".assigned-merge");
Require(assignedLocalMerge.Status == "CandidateOnly" &&
        assignedLocalMerge.SourceRevision == "NotEstablished" &&
        assignedLocalMerge.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        assignedLocalMerge.Extraction.CandidateDesign is not null,
    "Assigned-local branch merge did not lower as the bounded CandidateOnly profile: " +
    string.Join(" | ", assignedLocalMerge.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = byte.MinValue; value <= byte.MaxValue; ++value)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(assignedLocalMerge.Extraction.CandidateDesign!, input);
    byte expected = assignedLocalMergeOracle(input);
    Require(actual == expected, $"Assigned-local branch merge mismatch at {input}: {actual} != {expected}");
}
PrototypeRoslynCandidateResult assignedMergeMutant = Extract(AssignedLocalMergeWrongArmMutant, ".assigned-merge-mutant");
Require(assignedMergeMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(byte.MinValue, byte.MaxValue + 1).Select(value => (byte)value)
            .Any(input => (byte)Evaluate(assignedMergeMutant.Extraction.CandidateDesign!, input) != assignedLocalMergeOracle(input)),
    "Independent C# oracle did not detect the assigned-local wrong-arm mutation.");
PrototypeRoslynCandidateResult assignedMergeEffectful = Extract(AssignedLocalMergeEffectful, ".assigned-merge-effectful");
Require(assignedMergeEffectful.Status == "Refused" &&
        assignedMergeEffectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Effectful assignment in an assigned-local branch merge was not refused.");

Console.WriteLine("S1 bounded scalar branches: unsigned u8 and signed i8 direct returns, a two-level dynamic return tree, and one uninitialized-local branch merge matched independent C# oracles over 256, 256, 65,536, and 256 inputs; alpha-rename/overload ownership and wrong-arm/boundary mutations detected; effectful selectors and merge assignments refused; CandidateOnly/sourceRevision=NotEstablished; prototype-payload-v1-roundtrip=Passed (" + signedPayloadBytes.Length + " bytes, sha256=" + Sha(signedPayloadBytes) + "); canonical HWIR/RTL=NotRun; signedSourceSha256=" + SignedSourceSha256 + "; assignedMergeSourceSha256=" + Sha(Encoding.UTF8.GetBytes(AssignedLocalMergeSource)) + ".");
