using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;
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

static string DotnetSdkVersion()
{
    ProcessStartInfo start = new("dotnet")
    {
        UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
    };
    start.ArgumentList.Add("--version");
    using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet --version.");
    if (!process.WaitForExit(10_000))
    {
        process.Kill(entireProcessTree: true);
        throw new InvalidOperationException("dotnet --version exceeded its 10-second bound.");
    }
    string output = process.StandardOutput.ReadToEnd().Trim();
    string error = process.StandardError.ReadToEnd().Trim();
    if (process.ExitCode != 0 || !Version.TryParse(output, out _))
        throw new InvalidOperationException("dotnet --version failed: " + error);
    return output;
}

const string Source = """
    namespace CandidateCheckedArithmetic
    {
        public static class ExactSource
        {
            public static byte AddU8(byte a, byte b) => unchecked((byte)(a + b));
            public static byte SubU8(byte a, byte b) => unchecked((byte)(a - b));
            public static sbyte AddI8(sbyte a, sbyte b) => unchecked((sbyte)(a + b));
            public static sbyte SubI8(sbyte a, sbyte b) => unchecked((sbyte)(a - b));
            public static byte MulU8(byte a, byte b) => unchecked((byte)(a * b));
            public static sbyte MulI8(sbyte a, sbyte b) => unchecked((sbyte)(a * b));
            public static byte MulU8U16(byte a, ushort b) => unchecked((byte)(a * b));
            public static byte CheckedAddU8(byte a, byte b) => checked((byte)(a + b));
            public static sbyte CheckedAddI8(sbyte a, sbyte b) => checked((sbyte)(a + b));
            public static byte CheckedMulU8(byte a, byte b) => checked((byte)(a * b));
            public static sbyte CheckedMulI8(sbyte a, sbyte b) => checked((sbyte)(a * b));
            public static byte EffectfulMulU8(byte a, byte b) => unchecked((byte)(a * b++));
        }
    }
    """;
const string SourcePath = "candidate/CheckedArithmetic.cs";
const string TypeName = "CandidateCheckedArithmetic.ExactSource";
const string Repository = "urn:circuitweave:candidate-source:checked-arithmetic";
const string AssemblyName = "CW_INT06_CheckedArithmetic";

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
string sourceHash = Sha(sourceBytes);
PinnedRoslynCandidateInputs Inputs(string source = Source)
{
    byte[] bytes = Encoding.UTF8.GetBytes(source);
    return new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, bytes, Sha(bytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
}

var toolchain = new HwToolchainIdentity(DotnetSdkVersion(), "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string method, string parameterType, string resultType,
    string signedness, string source = Source, string? secondParameterType = null)
{
    secondParameterType ??= parameterType;
    PinnedRoslynCandidateInputs inputs = Inputs(source);
    CSharpCompilation probe = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(source,
        new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    string[] compileErrors = probe.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToArray();
    Require(compileErrors.Length == 0, "Fixture source did not compile: " + string.Join(" | ", compileErrors));
    string[] observed = probe.GetTypeByMetadataName(TypeName)!.GetMembers(method)
        .OfType<IMethodSymbol>().Select(m => string.Join(",", m.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))) + ":" +
            RoslynHardwareSymbolFingerprint.CanonicalType(m.ReturnType)).ToArray();
    Require(observed.Contains("System." + parameterType + ",System." + secondParameterType + ":System." + resultType),
        "Exact signature not found. Observed: " + string.Join(";", observed));
    HardwareBindingSource bindingSource = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        method, ["System." + parameterType, "System." + secondParameterType], "System." + resultType);
    HardwareBindingEntry binding = new()
    {
        BindingId = "s1-arithmetic-" + method.ToLowerInvariant(),
        Source = bindingSource,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "scalar_arithmetic",
            ModuleName = "scalar_arithmetic_" + method.ToLowerInvariant(),
            ResultWidth = resultType switch { "Byte" or "SByte" => 8, "UInt16" or "Int16" => 16, _ => throw new InvalidOperationException("Unsupported fixture result type.") }, Signedness = signedness, Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + method + "(System." + parameterType + ",System." + secondParameterType + "):System." + resultType;
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(
        inputs.CreateRequest(toolchain, selector), binding);
}

Func<T, T, T> CompileOracle<T>(string methodName) where T : struct
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_CheckedArithmetic_" + methodName,
        [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent arithmetic oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(T), typeof(T)])
        ?? throw new InvalidOperationException("Exact arithmetic oracle method missing: " + methodName);
    return method.CreateDelegate<Func<T, T, T>>();
}

Func<byte, ushort, byte> CompileMixedOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_CheckedArithmetic_" + methodName,
        [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent mixed-width oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(byte), typeof(ushort)])
        ?? throw new InvalidOperationException("Exact mixed-width oracle method missing: " + methodName);
    return method.CreateDelegate<Func<byte, ushort, byte>>();
}

BigInteger Evaluate(HwDesign design, byte a, byte b)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> valueTypes = new(StringComparer.Ordinal);
    HwPortContract[] ports = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(ports.Length == 2 && ports.All(port => port.Type.Width == 8), "Expected two exact 8-bit inputs.");
    values.Add(ports[0].Name, a);
    values.Add(ports[1].Name, b);
    valueTypes.Add(ports[0].Name, ports[0].Type);
    valueTypes.Add(ports[1].Name, ports[1].Type);
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, Convert.ToInt64(constant.BitPattern, 2));
                valueTypes.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode operation:
            {
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger value = operation.Opcode switch
                {
                    "add" => operands[0] + operands[1],
                    "sub" => operands[0] - operands[1],
                    "mul" => operands[0] * operands[1],
                    "trunc" or "zext" or "bitcast" => operands[0],
                    "sext" => (operands[0] & (BigInteger.One << valueTypes[operation.Operands[0]].Width - 1)) != 0
                        ? operands[0] - (BigInteger.One << valueTypes[operation.Operands[0]].Width) : operands[0],
                    _ => throw new InvalidOperationException("Unexpected arithmetic opcode: " + operation.Opcode)
                };
                value &= (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, value);
                valueTypes.Add(operation.Id, operation.ResultType);
                break;
            }
        }
    }
    return values[module.Nodes.OfType<HwOutputDriveNode>().Single().Value];
}

BigInteger EvaluateMixed(HwDesign design, byte a, ushort b)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> valueTypes = new(StringComparer.Ordinal);
    HwPortContract[] ports = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(ports.Length == 2 && ports[0].Type.Width == 8 && ports[1].Type.Width == 16,
        "Expected byte and ushort input widths for mixed multiplication.");
    values.Add(ports[0].Name, a);
    values.Add(ports[1].Name, b);
    valueTypes.Add(ports[0].Name, ports[0].Type);
    valueTypes.Add(ports[1].Name, ports[1].Type);
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, Convert.ToInt64(constant.BitPattern, 2));
                valueTypes.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode operation:
            {
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger value = operation.Opcode switch
                {
                    "add" => operands[0] + operands[1],
                    "mul" => operands[0] * operands[1],
                    "trunc" or "zext" or "bitcast" => operands[0],
                    "sext" => (operands[0] & (BigInteger.One << (valueTypes[operation.Operands[0]].Width - 1))) != 0
                        ? operands[0] - (BigInteger.One << valueTypes[operation.Operands[0]].Width) : operands[0],
                    _ => throw new InvalidOperationException("Unexpected mixed arithmetic opcode: " + operation.Opcode)
                };
                value &= (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, value);
                valueTypes.Add(operation.Id, operation.ResultType);
                break;
            }
        }
    }
    return values[module.Nodes.OfType<HwOutputDriveNode>().Single().Value];
}

var validator = new FailClosedHardwareIrValidator();
string[] methods = ["AddU8", "SubU8", "AddI8", "SubI8", "MulU8", "MulI8"];
foreach (string method in methods)
{
    bool signed = method.EndsWith("I8", StringComparison.Ordinal);
    PrototypeRoslynCandidateResult candidate = Extract(method, signed ? "SByte" : "Byte",
        signed ? "SByte" : "Byte", signed ? "signed" : "unsigned");
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
        candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted && candidate.Extraction.CandidateDesign is not null,
        method + " exact unchecked expression refused: " + string.Join(" | ", candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    HwDesign design = candidate.Extraction.CandidateDesign!;
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" } &&
        validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        method + " must validate only as CandidateOnly with explicit source provenance gap.");
    PrototypeCandidatePayloadV1 payload = PrototypeCandidatePayloadV1Codec.Create(validation.Validated!);
    byte[] serialized = PrototypeCandidatePayloadV1Codec.Serialize(payload);
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(serialized);
    Require(serialized.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)), method + " payload changed on round-trip.");

    if (signed)
    {
        Func<sbyte, sbyte, sbyte> oracle = CompileOracle<sbyte>(method);
        for (int a = sbyte.MinValue; a <= sbyte.MaxValue; a++)
        for (int b = sbyte.MinValue; b <= sbyte.MaxValue; b++)
        {
            byte actual = (byte)Evaluate(design, unchecked((byte)(sbyte)a), unchecked((byte)(sbyte)b));
            byte expected = unchecked((byte)oracle((sbyte)a, (sbyte)b));
            Require(actual == expected, $"{method} mismatch a={a} b={b}: {actual} != {expected}.");
        }
    }
    else
    {
        Func<byte, byte, byte> oracle = CompileOracle<byte>(method);
        for (int a = byte.MinValue; a <= byte.MaxValue; a++)
        for (int b = byte.MinValue; b <= byte.MaxValue; b++)
        {
            byte actual = (byte)Evaluate(design, (byte)a, (byte)b);
            byte expected = oracle((byte)a, (byte)b);
            Require(actual == expected, $"{method} mismatch a={a} b={b}: {actual} != {expected}.");
        }
    }
    HwValidationResult strict = validator.Validate(design);
    Require(!strict.Accepted && strict.Validated is null, method + " must not pass strict provenance validation.");
}

foreach ((string method, string type, string signedness) in new[]
{
    ("CheckedAddU8", "Byte", "unsigned"), ("CheckedAddI8", "SByte", "signed"),
    ("CheckedMulU8", "Byte", "unsigned"), ("CheckedMulI8", "SByte", "signed")
})
{
    PrototypeRoslynCandidateResult checkedCandidate = Extract(method, type, type, signedness);
    Require(checkedCandidate.Status == "Refused" || checkedCandidate.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
        checkedCandidate.Extraction.CandidateDesign is null,
        method + " must refuse potentially overflowing checked arithmetic without input proofs.");
}

PrototypeRoslynCandidateResult effectful = Extract("EffectfulMulU8", "Byte", "Byte", "unsigned");
Require(effectful.Status == "Refused" || effectful.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
    effectful.Extraction.CandidateDesign is null,
    "Effectful multiplication RHS must refuse.");

PrototypeRoslynCandidateResult mixedCandidate = Extract("MulU8U16", "Byte", "Byte", "unsigned",
    secondParameterType: "UInt16");
Require(mixedCandidate.Status == "CandidateOnly" && mixedCandidate.SourceRevision == "NotEstablished" &&
    mixedCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted && mixedCandidate.Extraction.CandidateDesign is not null,
    "Exact byte×ushort unchecked multiplication refused: " + string.Join(" | ", mixedCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign mixedDesign = mixedCandidate.Extraction.CandidateDesign!;
HwModule mixedModule = mixedDesign.Modules.Single();
HwBitVectorType MixedValueType(string id)
{
    HwOperationNode? operation = mixedModule.Nodes.OfType<HwOperationNode>().SingleOrDefault(node => node.Id == id);
    if (operation is not null) return operation.ResultType;
    return mixedModule.Ports.Single(port => port.Name == id).Type;
}
HwOperationNode mixedMul = mixedModule.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "mul");
HwOperationNode mixedTrunc = mixedModule.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "trunc" && node.ResultType.Width == 8);
Require(mixedMul.ResultType.Width == 32 && mixedMul.ResultType.Signedness == HwSignedness.Signed &&
    mixedMul.Operands.All(id => MixedValueType(id).Width == 32 && MixedValueType(id).Signedness == HwSignedness.Signed) &&
    mixedModule.Nodes.OfType<HwOperationNode>().Count(node => node.Opcode == "zext" && node.ResultType.Width == 32) >= 2 &&
    MixedValueType(mixedTrunc.Operands.Single()).Width == 32 &&
    MixedValueType(mixedTrunc.Operands.Single()).Signedness == HwSignedness.Signed,
    "Mixed multiplication HWIR must explicitly promote to signed i32, multiply there, then truncate to u8.");
HwPrototypeValidationResult mixedValidation = validator.ValidatePrototypeCandidate(mixedDesign);
Require(mixedValidation.Accepted && mixedValidation.Validated is { Status: "CandidateOnly" },
    "Mixed multiplication must validate only as CandidateOnly.");
HwValidationResult mixedStrict = validator.Validate(mixedDesign);
Require(!mixedStrict.Accepted && mixedStrict.Validated is null,
    "Mixed multiplication must not pass strict provenance validation.");
PrototypeCandidatePayloadV1 mixedPayload = PrototypeCandidatePayloadV1Codec.Create(mixedValidation.Validated!);
byte[] mixedSerialized = PrototypeCandidatePayloadV1Codec.Serialize(mixedPayload);
var mixedDecoded = PrototypeCandidatePayloadV1Codec.Deserialize(mixedSerialized);
Require(mixedSerialized.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(mixedDecoded.Artifact)),
    "Mixed multiplication CandidateOnly payload changed on round-trip.");
Func<byte, ushort, byte> mixedOracle = CompileMixedOracle("MulU8U16");
long mixedVectors = 0;
foreach (byte a in new byte[] { 0, 1, 2, 127, 128, 255 })
for (int b = ushort.MinValue; b <= ushort.MaxValue; b++)
{
    byte actual = (byte)EvaluateMixed(mixedDesign, a, (ushort)b);
    byte expected = mixedOracle(a, (ushort)b);
    Require(actual == expected, $"MulU8U16 boundary-grid mismatch a={a} b={b}: {actual} != {expected}.");
    mixedVectors++;
}
Random mixedRandom = new(0x8080);
for (int i = 0; i < 65_536; i++)
{
    byte a = (byte)mixedRandom.Next(256);
    ushort b = (ushort)mixedRandom.Next(ushort.MaxValue + 1);
    byte actual = (byte)EvaluateMixed(mixedDesign, a, b);
    byte expected = mixedOracle(a, b);
    Require(actual == expected, $"MulU8U16 deterministic-grid mismatch a={a} b={b}: {actual} != {expected}.");
    mixedVectors++;
}
HwOperationNode wrongMixedMulNode = mixedMul with { Opcode = "add" };
HwDesign wrongMixedMultiply = mixedDesign with
{
    Modules = mixedDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node.Id == mixedMul.Id ? wrongMixedMulNode : node).ToArray()
    }).ToArray()
};
Require(Enumerable.Range(0, 128).Any(i =>
{
    byte a = (byte)(i * 73 + 29);
    ushort b = (ushort)(i * 997 + 31);
    return (byte)EvaluateMixed(wrongMixedMultiply, a, b) != mixedOracle(a, b);
}), "Independent oracle failed to detect mixed-width mul→add mutation.");

HwDesign addDesign = Extract("AddU8", "Byte", "Byte", "unsigned").Extraction.CandidateDesign!;
HwModule addModule = addDesign.Modules.Single();
HwOperationNode addOperation = addModule.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode is "add" or "sub");
HwDesign wrongOperation = addDesign with
{
    Modules = addDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node.Id == addOperation.Id ? addOperation with { Opcode = "sub" } : node).ToArray()
    }).ToArray()
};
Func<byte, byte, byte> addOracle = CompileOracle<byte>("AddU8");
bool detectsMutation = Enumerable.Range(0, 256).Any(a => Enumerable.Range(0, 256)
    .Any(b => (byte)Evaluate(wrongOperation, (byte)a, (byte)b) != addOracle((byte)a, (byte)b)));
Require(detectsMutation, "Independent oracle failed to detect add→sub mutation.");

HwDesign mulDesign = Extract("MulU8", "Byte", "Byte", "unsigned").Extraction.CandidateDesign!;
HwModule mulModule = mulDesign.Modules.Single();
HwOperationNode mulOperation = mulModule.Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "mul");
HwDesign wrongMultiply = mulDesign with
{
    Modules = mulDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node.Id == mulOperation.Id ? mulOperation with { Opcode = "add" } : node).ToArray()
    }).ToArray()
};
Func<byte, byte, byte> multiplyOracle = CompileOracle<byte>("MulU8");
bool detectsMultiplyMutation = Enumerable.Range(0, 256).Any(a => Enumerable.Range(0, 256)
    .Any(b => (byte)Evaluate(wrongMultiply, (byte)a, (byte)b) != multiplyOracle((byte)a, (byte)b)));
Require(detectsMultiplyMutation, "Independent oracle failed to detect mul→add mutation.");

Console.WriteLine($"PASS checked arithmetic slice: {methods.Length} unchecked same-width methods, 393216 vectors including exhaustive byte/sbyte multiplication domains; mixed byte×ushort multiply passed {mixedVectors} exact-source oracle vectors with signed i32 promotion/truncation structure; checked/effectful forms refused; CandidateOnly payload byte-roundtrip; strict provenance validation refused for all candidates; add→sub and mul→add mutations detected; sourceSha256={sourceHash}; result=CandidateOnly; sourceRevision=NotEstablished; canonicalHwir=NotRun; rtl=NotRun.");
