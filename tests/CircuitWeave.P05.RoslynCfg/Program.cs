using System.Numerics;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

static void Check(bool yes, string message)
{
    if (!yes) throw new InvalidOperationException(message);
}
static (CSharpCompilation Compilation, IMethodSymbol Method, IOperation Body) Parse(
    string methods, string methodName = "Run")
{
    var source = "namespace Demo { public static class Scalar { " + methods + " } }";
    var tree = CSharpSyntaxTree.ParseText(source, path: "owned/Scalar.cs");
    var compilation = CSharpCompilation.Create("P05Synthetic", [tree],
        [MetadataReference.CreateFromImage(File.ReadAllBytes(typeof(object).Assembly.Location))],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release, checkOverflow: false));
    var syntax = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(x => x.Identifier.ValueText == methodName);
    var model = compilation.GetSemanticModel(tree);
    var body = syntax.Body is not null
        ? model.GetOperation(syntax.Body)!
        : (model.GetOperation(syntax) as IMethodBodyOperation)?.ExpressionBody!;
    Check(body is not null, "Owned semantic body should exist");
    return (compilation, (IMethodSymbol)model.GetDeclaredSymbol(syntax)!, body!);
}
var inspector = new RoslynHardwareBodyInspector();
var binding = new HardwareBindingEntry
{
    Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
};
HardwareAdmissionReport Analyze(string code, string name = "Run")
{
    var input = Parse(code, name);
    return inspector.AnalyzeBody(input.Method, input.Body, null, binding);
}
void Admits(string source, string method = "Run")
{
    var result = Analyze(source, method);
    Check(result.Verdict == HwAdmissionVerdict.Admitted,
        "Expected CFG admission: " + string.Join(", ", result.Diagnostics.Select(x => x.Code + " " + x.Message)));
}
void Refuses(string code, string source, string method = "Run")
{
    var first = Analyze(source, method);
    var second = Analyze(source, method);
    Check(first.Verdict == HwAdmissionVerdict.Refused &&
        first.Diagnostics.Any(x => x.Code == code),
        "Expected " + code + " got " + string.Join(", ", first.Diagnostics.Select(x => x.Code)));
    Check(first.Diagnostics.Select(x => (x.Code,x.Message)).SequenceEqual(
        second.Diagnostics.Select(x => (x.Code,x.Message))),
        "Diagnostics must be deterministic on serial replay");
}

const string goldenShape = """
    public static ulong Run(ulong op1, ulong op2)
    {
        uint sum = unchecked((uint)op1 + (uint)op2);
        return SignExtendWord(sum);
    }
    internal static ulong SignExtendWord(uint word) => unchecked((ulong)(long)(int)word);
    """;
Admits(goldenShape);
Admits(goldenShape, "SignExtendWord");
Admits("public static uint Run(uint a, uint b) { return unchecked(a + b); }");
Admits("public static ulong Run(ulong op1, ulong op2) => op2 == 0 ? 0UL : op1;");

// Post-merge regression: an arbitrary INNER block was previously accepted as
// the method body. The unchecked-looking return below hides a checked addition
// that executes before entering the supplied nested IOperation.
var nested = Parse("""
    public static uint Run(uint x)
    {
        uint executedCheckedAddition = checked(x + 1);
        { return x; }
    }
    """);
var nestedDeclaration = nested.Method.DeclaringSyntaxReferences.Single().GetSyntax()
    as MethodDeclarationSyntax;
var nestedStatement = nestedDeclaration!.Body!.Statements.OfType<BlockSyntax>().Single();
var nestedOperation = nested.Compilation.GetSemanticModel(nestedStatement.SyntaxTree)
    .GetOperation(nestedStatement)!;
var nestedResult = inspector.AnalyzeBody(nested.Method, nestedOperation, null, binding);
Check(nestedResult.Verdict == HwAdmissionVerdict.Refused &&
    nestedResult.Diagnostics.Any(x => x.Code == RoslynCfgDiagnosticCodes.UnownedBody),
    "An inner IBlockOperation must NEVER be treated as the full owned method body.");
Refuses("HWR0405", """
    public static uint Run(uint x)
    {
        uint executedCheckedAddition = checked(x + 1);
        { return x; }
    }
    """);

Refuses("HWR0403", "public static long Run(long x) { return System.Math.Abs(x); }");
Refuses("HWR0405", "public static uint Run(uint a, uint b) { return checked(a + b); }");
// Current scalar profile admits built-in scalar-comparison conditional expressions.
// Compile and execute this exact C# declaration independently of the admission result
// so the branch polarity and zero/nonzero cases remain covered.
const string conditionalReturn = "public static ulong Run(ulong op1, ulong op2) => op2 != 0 ? 0UL : op1;";
Admits(conditionalReturn);
var conditionalInput = Parse(conditionalReturn);
using (var pe = new MemoryStream())
{
    var emit = conditionalInput.Compilation.Emit(pe);
    Check(emit.Success, "Conditional semantic vector must compile: " +
        string.Join(", ", emit.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error)));
    var assembly = System.Reflection.Assembly.Load(pe.ToArray());
    var method = assembly.GetType("Demo.Scalar")!.GetMethod("Run")!;
    Check((ulong)method.Invoke(null, [17UL, 0UL])! == 17UL &&
          (ulong)method.Invoke(null, [17UL, 1UL])! == 0UL &&
          (ulong)method.Invoke(null, [0UL, 0UL])! == 0UL,
        "Admitted conditional expression must preserve exact C# branch semantics.");
}
const string nestedConditional = "public static ulong Run(ulong op1, ulong op2) => op2 == 0 ? (op1 == 0 ? 0UL : op1) : op1;";
Admits(nestedConditional);
var nestedConditionalInput = Parse(nestedConditional);
using (var pe = new MemoryStream())
{
    var emit = nestedConditionalInput.Compilation.Emit(pe);
    Check(emit.Success, "Nested conditional semantic vector must compile.");
    var assembly = System.Reflection.Assembly.Load(pe.ToArray());
    var method = assembly.GetType("Demo.Scalar")!.GetMethod("Run")!;
    foreach (var (a,b) in new (ulong,ulong)[] { (0,0), (1,0), (17,1), (ulong.MaxValue,0) })
        Check((ulong)method.Invoke(null, [a,b])! == a,
            "Admitted nested conditional must preserve its C# result.");
}
Admits("public static ulong Run(ulong op1, ulong op2) { if (op2 == 0) return 0; return op1; }");
Refuses("HWR0404", "public static ulong Run(long x) { return checked((ulong)x); }");
Refuses("HWR0407", "public static ulong Run(ulong x) { var a = new ulong[4]; return x; }");
const string directBranch = "public static ulong Run(ulong x) { if (x == 0) return 1; return x; }";
Admits(directBranch);
var directBranchInput = Parse(directBranch);
using (var pe = new MemoryStream())
{
    var emit = directBranchInput.Compilation.Emit(pe);
    Check(emit.Success, "Direct branch semantic vector must compile.");
    var assembly = System.Reflection.Assembly.Load(pe.ToArray());
    var method = assembly.GetType("Demo.Scalar")!.GetMethod("Run")!;
    Check((ulong)method.Invoke(null, [0UL])! == 1UL &&
          (ulong)method.Invoke(null, [5UL])! == 5UL,
        "Admitted direct branch must preserve exact C# semantics.");
}
Refuses("HWR0410", "public static int Run(int x) { for (int i = 0; i < 2; i++) {} return x; }");
Refuses("HWR0504", "public static ulong Run(ulong x) { if (false) return 100; return x; }");
Refuses("HWR0400",
    "public static async System.Threading.Tasks.Task<ulong> Run(ulong x) { await System.Threading.Tasks.Task.Delay(1); return x; }");
Refuses("HWR0407", "public static ulong Run(ulong x) { throw new System.Exception(); }");
Refuses("HWR0405", """
    public static uint Run(uint x) { return Hidden(x); }
    private static uint Hidden(uint x) { return checked(x + 1); }
    """);
Refuses("HWR0407", """
    public static ulong Run(ulong x) => Hidden(x);
    private static ulong Hidden(ulong x) { var heap = new ulong[1]; return x; }
    """);
Refuses(RoslynOwnedClosureDiagnosticCodes.RecursiveCall, """
    public static ulong Run(ulong x) => Hidden(x);
    private static ulong Hidden(ulong x) => Run(x);
    """);
Refuses("HWR0404", "public static ulong Run(ulong x) { return (ulong)(object)x; }");
// A malformed binding policy is not a hardware-language acceptance.
var validRun = Parse("public static ulong Run(ulong x) { return x; }");
var missingPolicy = inspector.AnalyzeBody(validRun.Method, validRun.Body, null,
    binding with { Policy = null! });
Check(missingPolicy.Verdict == HwAdmissionVerdict.Refused &&
    missingPolicy.Diagnostics.Any(x => x.Code == RoslynCfgDiagnosticCodes.InvalidRequest),
    "Missing profile policy must refuse with a stable diagnostic.");
void RefuseProfile(HardwareBindingEntry incompatible, string reason)
{
    var result = inspector.AnalyzeBody(validRun.Method, validRun.Body, null, incompatible);
    Check(result.Verdict == HwAdmissionVerdict.Refused &&
        result.Diagnostics.Any(x => x.Code == RoslynCfgDiagnosticCodes.InvalidRequest),
        reason);
}
RefuseProfile(binding with
{
    Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-clocked-v1" }
}, "Unknown hardware language profile must not be admitted.");
RefuseProfile(binding with
{
    Hardware = new HardwareBindingHardware { Kind = "clocked", Clock = "clk" }
}, "Clocked hardware binding must not be admitted as scalar combinational.");
RefuseProfile(binding with
{
    Hardware = new HardwareBindingHardware { Kind = "combinational", Overflow = "checked" }
}, "Checked hardware overflow contract must not be admitted as wrap.");

// The call graph, not just the caller's local effects, enforces recursion and
// unknown helper ownership. This is a deliberately independent negative gate.
var recursive = Parse("public static ulong Run(ulong x) => Run(x);");
var sourceTree = recursive.Compilation.SyntaxTrees.Single();
var pins = new Dictionary<string,string>
{
    [sourceTree.FilePath] = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(sourceTree)
};
try
{
    new RoslynOwnedBodyClosureAnalyzer().Analyze(recursive.Compilation, recursive.Method, pins);
    throw new Exception("Recursive helper should be refused");
}
catch (RoslynOwnedClosureException ex)
{
    Check(ex.Code == RoslynOwnedClosureDiagnosticCodes.RecursiveCall, "Recursive closure diagnostic");
}

var absent = new RoslynHardwareFrontend();
var emptyRequest = new HardwareSourceRequest([], [], [], [], new HwToolchainIdentity(
    "11.0.100-rc.2.26504.105", "15", "hwp-scalar-v1", "circt"));
Check(absent.Extract(emptyRequest, binding).Admission.Diagnostics.Single().Code ==
    RoslynCfgDiagnosticCodes.UnpinnedInputs, "Path-only frontend request must be refused");

if (args.Length == 2)
{
    // Optional read-only original Golden source, not checked into this repo.
    // The identical raw bytes must pass the fixed git-blob pin in the compiler.
    var original = File.ReadAllBytes(args[0]);
    var manifest = HardwareManifestCodec.LoadFile(args[1]);
    var addWordBinding = manifest.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1");
    var toolchain = new HwToolchainIdentity(manifest.Toolchain.SdkPin,
        manifest.Toolchain.LanguageVersion, manifest.Toolchain.HardwareLanguageProfile,
        manifest.Toolchain.Backend,
        RoslynVersion: typeof(CSharpCompilation).Assembly.GetName().Version?.ToString());
    var bytes = File.ReadAllBytes(typeof(object).Assembly.Location);
    var input = new PinnedGoldenRoslynInputs(original, bytes);
    var frontend = new RoslynHardwareFrontend(input);
    var request = input.CreateRequest(toolchain);
    var extracted = frontend.Extract(request, addWordBinding);
    Check(extracted.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        extracted.CandidateDesign is not null, "Real pinned Golden must yield candidate-only HWIR: " +
        string.Join(", ", extracted.Admission.Diagnostics.Select(x => x.Code + " " + x.Message)));
    var replay = frontend.Extract(request, addWordBinding);
    var validator = new ScalarCombinationalHardwareIrValidator();
    var v1 = validator.Validate(extracted.CandidateDesign!);
    var v2 = validator.Validate(replay.CandidateDesign!);
    Check(v1.Accepted && v2.Accepted &&
        v1.Validated!.CanonicalDigest == v2.Validated!.CanonicalDigest,
        "Canonical typed HWIR must be byte-stable on repeat");

    var ops = extracted.CandidateDesign.Modules.Single().Nodes.OfType<HwOperationNode>().ToArray();
    Check(ops.Select(x => x.Opcode).SequenceEqual(
        ["trunc", "trunc", "add", "bitcast", "sext", "bitcast"]),
        "The original Golden cast/sign-extension sequence must remain intact");

    static BigInteger Mask(int width) => (BigInteger.One << width) - 1;
    ulong Evaluate(ulong a, ulong b)
    {
        var values = new Dictionary<string, BigInteger> { ["op1"] = a, ["op2"] = b };
        var types = new Dictionary<string, HwBitVectorType>
        {
            ["op1"] = new(64), ["op2"] = new(64)
        };
        foreach (var op in ops)
        {
            var x = values[op.Operands[0]];
            var result = op.Opcode switch
            {
                "add" => x + values[op.Operands[1]],
                "sub" => x - values[op.Operands[1]],
                "trunc" or "bitcast" or "zext" => x,
                "sext" => (x & (BigInteger.One << (types[op.Operands[0]].Width - 1))) != 0
                    ? x - (BigInteger.One << types[op.Operands[0]].Width) : x,
                _ => throw new Exception("Unrecognized bounded scalar opcode")
            };
            values[op.Id] = result & Mask(op.ResultType.Width);
            types[op.Id] = op.ResultType;
        }
        var driver = extracted.CandidateDesign.Modules.Single().Nodes
            .OfType<HwOutputDriveNode>().Single();
        return (ulong)values[driver.Value];
    }
    var edges = new ulong[] { 0,1,2,0x7fffffff,0x80000000,0xffffffff,
        0x100000000,0xffffffffffffffff,0x8000000000000000 };
    var count = 0;
    void Compare(ulong a, ulong b)
    {
        var expected = unchecked((ulong)(long)(int)unchecked((uint)a + (uint)b));
        Check(Evaluate(a,b) == expected, "Differential mismatch at " + a + "," + b);
        count++;
    }
    foreach (var a in edges)
    foreach (var b in edges) Compare(a,b);
    var random = new Random(5052026);
    for (var n = 0; n < 4096; n++)
        Compare(unchecked((ulong)random.NextInt64()), unchecked((ulong)random.NextInt64()));

    void ExpectCode(HardwareFrontendResult result, string code) =>
        Check(result.Admission.Verdict == HwAdmissionVerdict.Refused &&
            result.CandidateDesign is null &&
            result.Admission.Diagnostics.Any(x => x.Code == code), "Expected frontend refusal " + code);
    ExpectCode(frontend.Extract(request with { SourceInputsDigest = new string('f',64) }, addWordBinding),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    ExpectCode(frontend.Extract(request with { MetadataOnlyReferences = ["corelib.dll"] }, addWordBinding),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    // A coherent self-generated digest is NOT evidence that a claimed SDK /
    // C# language version actually compiled the immutable Golden projection.
    var fakeSdk = request.Toolchain with { SdkVersion = "fake-sdk-0.0.0" };
    var forgedSdkRequest = request with
    {
        Toolchain = fakeSdk,
        SourceInputsDigest = input.ComputeInputsDigest(fakeSdk)
    };
    ExpectCode(frontend.Extract(forgedSdkRequest, addWordBinding),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    var fakeLanguage = request.Toolchain with { LanguageVersion = "7.0" };
    var forgedLanguageRequest = request with
    {
        Toolchain = fakeLanguage,
        SourceInputsDigest = input.ComputeInputsDigest(fakeLanguage)
    };
    ExpectCode(frontend.Extract(forgedLanguageRequest, addWordBinding),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    ExpectCode(frontend.Extract(request with { OwnedBodyReferences = [] }, addWordBinding),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    ExpectCode(frontend.Extract(request, addWordBinding with { Status = HwBindingStatus.Verified }), "HWG0602");
    ExpectCode(frontend.Extract(request, addWordBinding with { Policy = null! }),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    ExpectCode(frontend.Extract(request, addWordBinding with { Hardware = null! }),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    ExpectCode(frontend.Extract(request, addWordBinding with { Source = null! }),
        RoslynCfgDiagnosticCodes.InvalidRequest);
    ExpectCode(frontend.Extract(request, addWordBinding with { Evidence = null! }),
        RoslynCfgDiagnosticCodes.InvalidRequest);

    // The direct candidate compiler must also fail closed when given a
    // malformed reference image or partially constructed binding DTO.
    void DirectRefuses(string expectedCode, byte[]? metadataImage,
        HardwareBindingEntry candidateBinding)
    {
        try
        {
            new GoldenAddWordCandidateCompiler().Compile(original,
                candidateBinding, manifest.Toolchain,
                metadataReferenceImage: metadataImage);
        }
        catch (GoldenAddWordCandidateException ex)
        {
            Check(ex.Code == expectedCode,
                "Direct compiler expected " + expectedCode + " got " + ex.Code);
            return;
        }
        throw new Exception("Direct compiler accepted malformed metadata/binding.");
    }
    DirectRefuses("HWG0604", [], addWordBinding);
    DirectRefuses("HWG0604", [0, 1, 2, 3, 4, 5], addWordBinding);
    DirectRefuses("HWG0602", bytes, addWordBinding with { Source = null! });
    var mutated = (byte[])original.Clone();
    mutated[mutated.Length / 2] ^= 1;
    var mutatedInput = new PinnedGoldenRoslynInputs(mutated, bytes);
    ExpectCode(new RoslynHardwareFrontend(mutatedInput).Extract(
        mutatedInput.CreateRequest(toolchain), addWordBinding), "HWG0601");
    // A targeted sign-extension semantic mutation is a DIFFERENT source blob.
    // It must never inherit the original binding merely because its signature,
    // syntax shape, or scalar effect profile still looks acceptable.
    const string signedCast = "unchecked((ulong)(long)(int)word)";
    const string wrongCast = "unchecked((ulong)(uint)(int)word)";
    var originalText = Encoding.UTF8.GetString(original);
    Check(originalText.Contains(signedCast, StringComparison.Ordinal),
        "Expected original frozen Golden SignExtendWord cast sequence");
    var signMutatedInput = new PinnedGoldenRoslynInputs(
        Encoding.UTF8.GetBytes(originalText.Replace(signedCast, wrongCast, StringComparison.Ordinal)),
        bytes);
    ExpectCode(new RoslynHardwareFrontend(signMutatedInput).Extract(
        signMutatedInput.CreateRequest(toolchain), addWordBinding), "HWG0601");

    var mutatedMetadata = (byte[])bytes.Clone();
    mutatedMetadata[mutatedMetadata.Length / 2] ^= 1;
    DirectRefuses("HWG0604", mutatedMetadata, addWordBinding);
    var mutatedReference = new PinnedGoldenRoslynInputs(original, mutatedMetadata);
    ExpectCode(new RoslynHardwareFrontend(mutatedReference).Extract(
        mutatedReference.CreateRequest(toolchain), addWordBinding),
        RoslynCfgDiagnosticCodes.UnpinnedInputs);
    Console.WriteLine($"P05 pinned Golden projection candidate PASS; {count} C# arithmetic vs HWIR vectors; NOT formal/RTL/full assembly proof.");
}
else
{
    Check(args.Length == 0, "Supply either no arguments or <pinned-Golden-file> <bindings-manifest>");
    Console.WriteLine("P05 synthetic CFG/effect/closure/refusal/determinism PASS; pinned Golden differential: NOT RUN (source not supplied).");
}
