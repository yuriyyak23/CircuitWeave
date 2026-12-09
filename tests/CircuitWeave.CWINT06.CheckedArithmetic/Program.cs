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
            public static byte CheckedAddU8(byte a, byte b) => checked((byte)(a + b));
            public static sbyte CheckedAddI8(sbyte a, sbyte b) => checked((sbyte)(a + b));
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
    string signedness, string source = Source)
{
    PinnedRoslynCandidateInputs inputs = Inputs(source);
    CSharpCompilation probe = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(source,
        new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    string[] compileErrors = probe.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToArray();
    Require(compileErrors.Length == 0, "Fixture source did not compile: " + string.Join(" | ", compileErrors));
    string[] observed = probe.GetTypeByMetadataName(TypeName)!.GetMembers(method)
        .OfType<IMethodSymbol>().Select(m => string.Join(",", m.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))) + ":" +
            RoslynHardwareSymbolFingerprint.CanonicalType(m.ReturnType)).ToArray();
    Require(observed.Contains("System." + parameterType + ",System." + parameterType + ":System." + resultType),
        "Exact signature not found. Observed: " + string.Join(";", observed));
    HardwareBindingSource bindingSource = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        method, ["System." + parameterType, "System." + parameterType], "System." + resultType);
    HardwareBindingEntry binding = new()
    {
        BindingId = "s1-arithmetic-" + method.ToLowerInvariant(),
        Source = bindingSource,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "scalar_arithmetic",
            ModuleName = "scalar_arithmetic_" + method.ToLowerInvariant(),
            ResultWidth = 8, Signedness = signedness, Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + method + "(System." + parameterType + ",System." + parameterType + "):System." + resultType;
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

var validator = new FailClosedHardwareIrValidator();
string[] methods = ["AddU8", "SubU8", "AddI8", "SubI8"];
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
    ("CheckedAddU8", "Byte", "unsigned"), ("CheckedAddI8", "SByte", "signed")
})
{
    PrototypeRoslynCandidateResult checkedCandidate = Extract(method, type, type, signedness);
    Require(checkedCandidate.Status == "Refused" || checkedCandidate.Extraction.Admission.Verdict != HwAdmissionVerdict.Admitted ||
        checkedCandidate.Extraction.CandidateDesign is null,
        method + " must refuse potentially overflowing checked arithmetic without input proofs.");
}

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

Console.WriteLine($"PASS checked arithmetic slice: {methods.Length} unchecked methods, 262144 vectors, checked overflow refused, CandidateOnly payload byte-roundtrip, add→sub mutation detected; sourceSha256={sourceHash}; result=CandidateOnly; sourceRevision=NotEstablished; canonicalHwir=NotRun; rtl=NotRun.");
