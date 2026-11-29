using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static void Check(bool yes, string why)
{
    if (!yes) throw new InvalidOperationException(why);
}
const string Repository = "https://github.com/example/independent-test-only-source";
const string Commit = "0123456789abcdef0123456789abcdef01234567";
const string Path = "owned/Words.cs";
const string AssemblyName = "CW_INT06_TestOnly_GoldenShapes";
const string Original = """
    namespace GoldenShape
    {
        public static class Words
        {
            public static uint AddWord(uint a, uint b)
            {
                uint result = unchecked(a + b);
                return result ^ 0x5a5a5a5au;
            }
            public static uint SubWord(uint a, uint b)
            {
                uint difference = unchecked(a - b);
                return difference & 0xffff00ffu;
            }
            public static ulong SignExtendWord(uint word) =>
                unchecked((ulong)(long)(int)word);
            public static ulong ConditionalZeroIfEqualZero(ulong op1, ulong op2) =>
                op2 == 0 ? 0UL : op1;
            public static uint MinUnsigned(uint a, uint b) => a < b ? a : b;
            public static uint AtMostUnsigned(uint a, uint b) => a <= b ? a : b;
            public static ulong MinUnsigned64(ulong a, ulong b) => a < b ? a : b;
            public static long MinSigned64(long a, long b) => a < b ? a : b;
            public static ulong AddUnsigned64(ulong a, ulong b) => unchecked(a + b);
            public static long SubSigned64(long a, long b) => unchecked(a - b);
            public static long MultiplySigned64(long a, long b) => unchecked(a * b);
            public static int AtMostSigned(int a, int b) => a <= b ? a : b;
            public static uint NotEqual(uint a, uint b) => a != b ? a : b;
            public static int MinSigned(int a, int b) => a < b ? a : b;
            public static uint MaxUnsigned(uint a, uint b) => a > b ? a : b;
            public static uint AtLeastUnsigned(uint a, uint b) => a >= b ? a : b;
            public static uint SelectByBitwiseConditions(uint a, uint b, uint c) => (a != b & b != c) ? a : c;
            public static uint SelectByShortCircuitConditions(uint a, uint b, uint c) => (a != b && b != c) ? a : c;
            public static int AtLeastSigned(int a, int b) => a >= b ? a : b;
            public static int MaxSigned(int a, int b) => a > b ? a : b;
            public static uint ShiftLeft32(uint value, int count) => value << count;
            public static int ShiftSigned32(int value, int count) =>
                SignedShiftHelper(value, count);
            private static int SignedShiftHelper(int value, int count) => value >> count;
            public static ulong ShiftLeftUnsigned64(ulong value, int count) => value << count;
            public static ulong ShiftUnsigned64(ulong value, int count) => value >> count;
            public static long ShiftSigned64(long value, int count) => value << count;
            public static int Not32(int value) => ~value;
            public static bool NotBoolean(bool value) => !value;
            public static bool LogicalAnd(bool left, bool right) => left && right;
            public static bool LogicalOr(bool left, bool right) => left || right;
            public static long Negate64(long value) => unchecked(-value);
            public static char MinChar(char a, char b) => a <= b ? a : b;
            public static int AddChars(char a, char b) => a + b;
            public static byte WrapByte(int value) => unchecked((byte)value);
            public static byte CheckedByte(int value) => checked((byte)value);
        }
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
byte[] initial = Encoding.UTF8.GetBytes(Original);
byte[] immutableDigest = SHA256.HashData(initial);
HwToolchainIdentity pins = new(
    "11.0.100-rc.2.26504.105", "15.0", "hwp-scalar-v1",
    "circt", typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
PinnedRoslynCandidateInputs input = new(Path, AssemblyName, initial, coreBytes);
string projectDigest = Sha("captured-project-configuration-fixture"u8.ToArray());
var debugConfiguredInputs = new PinnedRoslynCandidateInputs(Path, AssemblyName,
    [(Path, initial, Sha(initial))], [("refs/core.dll", coreBytes, Sha(coreBytes))],
    ["DEBUG"], "Debug", "net11.0", projectDigest, "ProjectEvaluated", "ExplicitIncludes");
var releaseConfiguredInputs = new PinnedRoslynCandidateInputs(Path, AssemblyName,
    [(Path, initial, Sha(initial))], [("refs/core.dll", coreBytes, Sha(coreBytes))],
    ["RELEASE"], "Release", "net11.0", projectDigest, "ProjectEvaluated", "ExplicitIncludes");
static CSharpCompilation CompilePinned(PinnedRoslynCandidateInputs snapshot) =>
    (CSharpCompilation)typeof(PinnedRoslynCandidateInputs).GetMethod("Compile",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(snapshot, [CancellationToken.None])!;
byte[] csharp13Feature = Encoding.UTF8.GetBytes(
    "public static class CSharp13Feature { public static int Count(params System.ReadOnlySpan<int> values) => values.Length; }");
var csharp13Pinned = new PinnedRoslynCandidateInputs("Language13.cs", "CW_INT06_CSharp13",
    [("Language13.cs", csharp13Feature, Sha(csharp13Feature))], [("refs/core.dll", coreBytes, Sha(coreBytes))],
    languageVersion: "13.0");
CSharpCompilation csharp13Compilation = CompilePinned(csharp13Pinned);
Check(((CSharpParseOptions)csharp13Compilation.SyntaxTrees.Single().Options).LanguageVersion ==
          Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13 &&
      !csharp13Compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Typed per-project LangVersion 13.0 must select Roslyn CSharp13 and compile params collection syntax.");
byte[] csharp14OnlyFeature = Encoding.UTF8.GetBytes(
    "public sealed class CSharp14OnlyFeature { public int Value { get => field; set => field = value; } }");
var csharp13Negative = new PinnedRoslynCandidateInputs("Language13.cs", "CW_INT06_CSharp13Negative",
    [("Language13.cs", csharp14OnlyFeature, Sha(csharp14OnlyFeature))], [("refs/core.dll", coreBytes, Sha(coreBytes))],
    languageVersion: "13.0");
Check(CompilePinned(csharp13Negative).GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "C#14 field accessor syntax must fail under the typed C#13 Roslyn profile.");
Check(CompilePinned(debugConfiguredInputs).Options.OptimizationLevel == OptimizationLevel.Debug &&
      CompilePinned(releaseConfiguredInputs).Options.OptimizationLevel == OptimizationLevel.Release &&
      debugConfiguredInputs.ComputeInputsDigest(pins) != releaseConfiguredInputs.ComputeInputsDigest(pins),
    "Captured Debug/Release configuration must control Roslyn compilation options and snapshot identity.");

string Selector(string method, string[] parameterTypes, string returnType) =>
    "GoldenShape.Words." + method + "(" + string.Join(",", parameterTypes) + "):" + returnType;
HardwareBindingEntry Binding(PinnedRoslynCandidateInputs snapshot, string name,
    string[] parameterTypes, string returnType, int outputWidth, string sign = "unsigned")
{
    return new HardwareBindingEntry
    {
        BindingId = "cw-int06-test-" + name,
        Source = snapshot.DescribeSource(Repository, Commit, "GoldenShape.Words",
            name, parameterTypes, returnType),
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-" + name,
            ModuleName = "test_" + name, ResultWidth = outputWidth,
            Signedness = sign, Overflow = "wrap", LatencyCycles = 0,
            InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
}
HardwareFrontendResult Extract(PinnedRoslynCandidateInputs snapshot, HardwareBindingEntry binding,
    HwToolchainIdentity toolchain, CancellationToken ct = default)
{
    string selector = binding.Source.Type + "." + binding.Source.Member + "(" +
        string.Join(",", binding.Source.ParameterTypes) + "):" + binding.Source.ReturnType;
    return new BoundedRoslynHardwareFrontend(snapshot)
        .Extract(snapshot.CreateRequest(toolchain, selector), binding, ct);
}
void Refuses(string name, string content, string[] parameters, string ret, int width)
{
    var snap = new PinnedRoslynCandidateInputs(Path, AssemblyName,
        Encoding.UTF8.GetBytes(content), coreBytes);
    var b = Binding(snap, name, parameters, ret, width);
    HardwareFrontendResult first = Extract(snap, b, pins);
    HardwareFrontendResult second = Extract(snap, b, pins);
    Check(first.Admission.Verdict == HwAdmissionVerdict.Refused && first.CandidateDesign is null,
        "Unexpected admission of unsafe method " + name);
    Check(first.Admission.Diagnostics.Select(d => (d.Code,d.Message))
        .SequenceEqual(second.Admission.Diagnostics.Select(d => (d.Code,d.Message))),
        "Unstable refusal of " + name);
}

// Explicit capture binds both source files and metadata bytes before Roslyn sees them.
byte[] multiRoot = Encoding.UTF8.GetBytes("namespace GoldenShape { public static class Words { public static uint AddWord(uint a, uint b) => Helper.Add(a, b); } }");
byte[] multiHelper = Encoding.UTF8.GetBytes("namespace GoldenShape { public static class Helper { public static uint Add(uint a, uint b) => unchecked(a + b); } }");
string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
var sourceRows = new[] { (Path, multiRoot, Sha(multiRoot)), ("owned/Helper.cs", multiHelper, Sha(multiHelper)) };
var metadataRows = new[] { ("refs/core.dll", coreBytes, Sha(coreBytes)) };
var multi = new PinnedRoslynCandidateInputs(Path, AssemblyName, sourceRows, metadataRows);
var multiBinding = Binding(multi, "AddWord", ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
multiHelper[0] ^= 1; // The frozen snapshot must not observe caller mutations.
var multiResult = Extract(multi, multiBinding, pins);
Check(multiResult.Admission.Verdict == HwAdmissionVerdict.Admitted && multiResult.CandidateDesign is not null,
    "Multi-file capture refused: " + string.Join("; ", multiResult.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));

// Project graph bodies keep distinct Roslyn compilations and assembly identities.
byte[] graphHelperBytes = Encoding.UTF8.GetBytes(
    "namespace GraphChild { public static class Helper { public static uint Add(uint a, uint b) => unchecked(a + b); } }");
byte[] graphRootBytes = Encoding.UTF8.GetBytes(
    "namespace GraphRoot { public static class Logic { public static uint Add(uint a, uint b) => GraphChild.Helper.Add(a, b); } }");
SyntaxTree graphHelperTree = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(graphHelperBytes), path: "child/Helper.cs");
SyntaxTree graphRootTree = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(graphRootBytes), path: "root/Logic.cs");
MetadataReference graphCore = MetadataReference.CreateFromImage(coreBytes);
CSharpCompilation graphHelperCompilation = CSharpCompilation.Create("GraphChild", [graphHelperTree], [graphCore],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
using MemoryStream graphHelperImage = new();
Check(graphHelperCompilation.Emit(graphHelperImage).Success, "Project graph helper fixture did not compile.");
CSharpCompilation graphRootCompilation = CSharpCompilation.Create("GraphRoot", [graphRootTree],
    [graphCore, MetadataReference.CreateFromImage(graphHelperImage.ToArray())],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
IMethodSymbol graphRootMethod = graphRootCompilation.GetTypeByMetadataName("GraphRoot.Logic")!
    .GetMembers("Add").OfType<IMethodSymbol>().Single();
string TreeSha(SyntaxTree tree) => Sha(Encoding.UTF8.GetBytes(tree.GetText().ToString()));
RoslynProjectCompilationNode[] graphNodes =
[
    new(graphRootCompilation, new Dictionary<string, string> { ["root/Logic.cs"] = TreeSha(graphRootTree) }),
    new(graphHelperCompilation, new Dictionary<string, string> { ["child/Helper.cs"] = TreeSha(graphHelperTree) })
];
RoslynProjectOwnedBodyClosure graphClosure = new RoslynProjectGraphOwnedClosureAnalyzer().Analyze(
    graphRootCompilation, graphRootMethod, graphNodes);
Check(graphClosure.Methods.Count == 2 && graphClosure.Methods.Select(m => m.AssemblyIdentity).Distinct().Count() == 2 &&
      graphClosure.Methods.Any(m => m.SourcePath == "child/Helper.cs"),
    "Project graph closure must resolve the helper in its separately pinned assembly compilation.");
bool refusedMissingProjectNode = false;
try { _ = new RoslynProjectGraphOwnedClosureAnalyzer().Analyze(graphRootCompilation, graphRootMethod, [graphNodes[0]]); }
catch (RoslynOwnedClosureException ex) { refusedMissingProjectNode = ex.Code == RoslynOwnedClosureDiagnosticCodes.ExternalCall; }
Check(refusedMissingProjectNode, "Project graph closure must fail closed when a called project node is missing.");
PinnedRoslynProjectNodeV1 childProject = new("child", "GraphChild",
    [new("Helper.cs", graphHelperBytes, Sha(graphHelperBytes))],
    [new("refs/core.dll", coreBytes, Sha(coreBytes))], ["DEBUG"],
    projectSha256: Sha("child-project"u8.ToArray()), targetFramework: "net11.0", configuration: "Debug");
PinnedRoslynCandidateInputs graphInputs = new("root/Logic.cs", "GraphRoot",
    [("root/Logic.cs", graphRootBytes, Sha(graphRootBytes))],
    [("refs/core.dll", coreBytes, Sha(coreBytes))], ["DEBUG"], "Debug", "net11.0",
    Sha("root-project"u8.ToArray()), "ProjectEvaluated", "ExplicitIncludes", [childProject]);
PinnedRoslynProjectGraphCompilationV1 graphInputsCompiled = graphInputs.CompileProjectGraph();
IMethodSymbol graphInputsRoot = graphInputsCompiled.Root.GetTypeByMetadataName("GraphRoot.Logic")!
    .GetMembers("Add").OfType<IMethodSymbol>().Single();
RoslynProjectOwnedBodyClosure capturedGraphClosure = new RoslynProjectGraphOwnedClosureAnalyzer().Analyze(
    graphInputsCompiled.Root, graphInputsRoot, graphInputsCompiled.Nodes);
Check(capturedGraphClosure.Methods.Count == 2 &&
      graphInputsCompiled.Root.ReferencedAssemblyNames.Any(a => a.Name == "GraphChild"),
    "Pinned candidate inputs must compile project nodes separately and reference their emitted metadata image.");
HardwareBindingEntry graphBinding = new()
{
    BindingId = "cw-int06-project-graph-add",
    Source = graphInputs.DescribeSource(Repository, Commit, "GraphRoot.Logic", "Add",
        ["System.UInt32", "System.UInt32"], "System.UInt32"),
    Hardware = new HardwareBindingHardware
    {
        Kind = "combinational", SemanticId = "test-project-graph-add", ModuleName = "test_project_graph_add",
        ResultWidth = 32, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
    },
    Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
};
HardwareFrontendResult graphFrontend = Extract(graphInputs, graphBinding, pins);
Check(graphFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted && graphFrontend.CandidateDesign is not null &&
      graphFrontend.SourceMaps.Any(map => map.Assembly == "GraphChild" && map.Path == "project/child/Helper.cs") &&
      graphInputs.CompileProjectGraph().Nodes.All(node =>
          ((CSharpCompilation)node.Compilation).Options.OptimizationLevel == OptimizationLevel.Debug),
    "HLS frontend must close and lower a source helper across separate project compilations: " +
    string.Join(" | ", graphFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
try
{
    _ = new PinnedRoslynCandidateInputs(Path, AssemblyName, sourceRows, metadataRows);
    throw new InvalidOperationException("Stale source SHA was accepted.");
}
catch (ArgumentException) { }

HardwareBindingEntry add = Binding(input, "AddWord",
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
HardwareBindingEntry sub = Binding(input, "SubWord",
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
HardwareBindingEntry sext = Binding(input, "SignExtendWord",
    ["System.UInt32"], "System.UInt64", 64);
HardwareFrontendResult addition = Extract(input, add, pins);
HardwareFrontendResult subtraction = Extract(input, sub, pins);
HardwareFrontendResult signExtension = Extract(input, sext, pins);
var extraSpecs = new (string Name, string[] Parameters, string ReturnType, int Width, string Sign)[]
{
    ("ShiftLeft32", ["System.UInt32", "System.Int32"], "System.UInt32", 32, "unsigned"),
    ("ShiftSigned32", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("ShiftLeftUnsigned64", ["System.UInt64", "System.Int32"], "System.UInt64", 64, "unsigned"),
    ("ShiftUnsigned64", ["System.UInt64", "System.Int32"], "System.UInt64", 64, "unsigned"),
    ("ShiftSigned64", ["System.Int64", "System.Int32"], "System.Int64", 64, "signed"),
    ("Not32", ["System.Int32"], "System.Int32", 32, "signed"),
    ("NotBoolean", ["System.Boolean"], "System.Boolean", 1, "unsigned"),
    ("LogicalAnd", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"),
    ("LogicalOr", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"),
    ("Negate64", ["System.Int64"], "System.Int64", 64, "signed"),
    ("ConditionalZeroIfEqualZero", ["System.UInt64", "System.UInt64"], "System.UInt64", 64, "unsigned"),
    ("MinUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("MinUnsigned64", ["System.UInt64", "System.UInt64"], "System.UInt64", 64, "unsigned"),
    ("MinSigned64", ["System.Int64", "System.Int64"], "System.Int64", 64, "signed"),
    ("AddUnsigned64", ["System.UInt64", "System.UInt64"], "System.UInt64", 64, "unsigned"),
    ("SubSigned64", ["System.Int64", "System.Int64"], "System.Int64", 64, "signed"),
    ("MultiplySigned64", ["System.Int64", "System.Int64"], "System.Int64", 64, "signed"),
    ("AtMostUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("AtMostSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("NotEqual", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("MinSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("MaxUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("AtLeastUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("AtLeastSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("MaxSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("SelectByBitwiseConditions", ["System.UInt32", "System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("SelectByShortCircuitConditions", ["System.UInt32", "System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("MinChar", ["System.Char", "System.Char"], "System.Char", 16, "unsigned"),
    ("AddChars", ["System.Char", "System.Char"], "System.Int32", 32, "signed"),
    ("WrapByte", ["System.Int32"], "System.Byte", 8, "unsigned")
};
Dictionary<string, HardwareFrontendResult> extras = extraSpecs.ToDictionary(s => s.Name,
    s => Extract(input, Binding(input, s.Name, s.Parameters, s.ReturnType,
        s.Width, s.Sign), pins), StringComparer.Ordinal);
foreach (HardwareFrontendResult r in new[] { addition, subtraction, signExtension }
    .Concat(extras.Values))
{
    Check(r.Admission.Verdict == HwAdmissionVerdict.Admitted && r.CandidateDesign is not null,
        "Safe source-owned method refused: " +
        string.Join("; ", r.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    HwValidationResult semantic = new FailClosedHardwareIrValidator().Validate(r.CandidateDesign!);
    Check(semantic.Accepted && semantic.Validated is not null,
        "Validator refused frontend HWIR");
    Check(semantic.Validated!.CanonicalDigest ==
        new CanonicalHwirSerializer().ComputeSha256(r.CandidateDesign!),
        "Canonical serializer digest differs");
    Check(r.SourceMaps.Count > 1 &&
        r.CandidateDesign!.Modules.Single().Nodes
            .OfType<HwOperationNode>().All(n => n.Origin?.Line is > 0 && n.Origin?.Column is > 0),
        "Operation-level source locations missing");
}
Refuses("CheckedByte", Original, ["System.Int32"], "System.Byte", 8);
var circtLowerer = new ScalarCirctMlirLowerer();
string unsignedCompareMlir = circtLowerer.LowerToMlir(
    new ScalarCombinationalHardwareIrValidator().Validate(extras["MinUnsigned"].CandidateDesign!).Validated!,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text;
string signedCompareMlir = circtLowerer.LowerToMlir(
    new ScalarCombinationalHardwareIrValidator().Validate(extras["MinSigned"].CandidateDesign!).Validated!,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text;
string charCompareMlir = circtLowerer.LowerToMlir(
    new ScalarCombinationalHardwareIrValidator().Validate(extras["MinChar"].CandidateDesign!).Validated!,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text;
Check(unsignedCompareMlir.Contains("comb.icmp bin ult", StringComparison.Ordinal) &&
      signedCompareMlir.Contains("comb.icmp bin slt", StringComparison.Ordinal) &&
      charCompareMlir.Contains("comb.icmp bin slt", StringComparison.Ordinal) &&
      charCompareMlir.Contains("comb.concat", StringComparison.Ordinal) &&
      charCompareMlir.Contains("hw.output", StringComparison.Ordinal),
    "CIRCT lowering must preserve signed/unsigned comparison widths. Char MLIR: " + charCompareMlir);
Check(
      circtLowerer.LowerToMlir(
          new ScalarCombinationalHardwareIrValidator().Validate(extras["MaxUnsigned"].CandidateDesign!).Validated!,
          new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text
          .Contains("comb.icmp bin ult", StringComparison.Ordinal) &&
      circtLowerer.LowerToMlir(
          new ScalarCombinationalHardwareIrValidator().Validate(extras["MaxSigned"].CandidateDesign!).Validated!,
          new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text
          .Contains("comb.icmp bin slt", StringComparison.Ordinal),
    "CIRCT lowering must preserve signed and unsigned less-than semantics");
Check(addition.Admission.TypedBodyDigest == Extract(input, add, pins).Admission.TypedBodyDigest,
    "Same pinned compiler bytes did not reproduce canonical digest");
Check(subtraction.Admission.TypedBodyDigest == Extract(input, sub, pins).Admission.TypedBodyDigest,
    "Subtraction digest not deterministic");
Check(addition.Admission.TypedBodyDigest != subtraction.Admission.TypedBodyDigest,
    "Distinct source-owned arithmetic methods produced identical canonical digest");

// Independent software reference: Roslyn emits the authored C# source to IL;
// the reference invocation never sees or interprets the lowered HWIR.
CSharpCompilation compilation = CSharpCompilation.Create(AssemblyName + "_Reference",
    [CSharpSyntaxTree.ParseText(Original, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream pe = new();
var emit = compilation.Emit(pe);
Check(emit.Success, "Independent software reference failed to compile: " +
    string.Join("; ", emit.Diagnostics));
Assembly reference = Assembly.Load(pe.ToArray());
Type wordType = reference.GetType("GoldenShape.Words")!;
object Golden(string method, params object[] args) =>
    wordType.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
        .Invoke(null, args)!;

// Independent HWIR test interpreter: used only to detect wrong candidate arithmetic.
// This is NOT the production verification ladder, an RTL simulator or proof receipt.
static BigInteger Evaluate(HwDesign design, params BigInteger[] args)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> types = new(StringComparer.Ordinal);
    HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
    Check(inputs.Length == args.Length, "Bad test interpreter input arity");
    for (int i = 0; i < inputs.Length; ++i)
    {
        // HWIR operands are two-state bit patterns, even for signed input ports.
        // Never pass a negative BigInteger directly to a bitcast/extension.
        values.Add(inputs[i].Name,
            args[i] & ((BigInteger.One << inputs[i].Type.Width) - BigInteger.One));
        types.Add(inputs[i].Name, inputs[i].Type);
    }
    static BigInteger Signed(BigInteger bits, int width)
    {
        BigInteger mask = (BigInteger.One << width) - 1;
        bits &= mask;
        return (bits & (BigInteger.One << (width - 1))) != BigInteger.Zero
            ? bits - (BigInteger.One << width) : bits;
    }
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (a, bit) => a * 2 + (bit == '1' ? 1 : 0)));
                types.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode op:
            {
                BigInteger[] operands = op.Operands.Select(id => values[id]).ToArray();
                BigInteger bits = op.Opcode switch
                {
                    "add" => operands[0] + operands[1],
                    "sub" => operands[0] - operands[1],
                    "mul" => operands[0] * operands[1],
                    "and" => operands[0] & operands[1],
                    "or" => operands[0] | operands[1],
                    "xor" => operands[0] ^ operands[1],
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "lt_unsigned" => operands[0] < operands[1] ? BigInteger.One : BigInteger.Zero,
                    "lt_signed" => Signed(operands[0], types[op.Operands[0]].Width) <
                        Signed(operands[1], types[op.Operands[1]].Width) ? BigInteger.One : BigInteger.Zero,
                    "mux" => operands[0] != BigInteger.Zero ? operands[1] : operands[2],
                    "not" => ~operands[0],
                    "shl32_mask5" or "shl64_mask6" =>
                        operands[0] << (int)(operands[1] & (op.ResultType.Width - 1)),
                    "lshr32_mask5" or "lshr64_mask6" =>
                        operands[0] >> (int)(operands[1] & (op.ResultType.Width - 1)),
                    "ashr32_mask5" or "ashr64_mask6" =>
                        Signed(operands[0], op.ResultType.Width) >>
                            (int)(operands[1] & (op.ResultType.Width - 1)),
                    "bitcast" or "trunc" or "zext" => operands[0],
                    "sext" => (operands[0] & (BigInteger.One <<
                        (types[op.Operands[0]].Width - 1))) != BigInteger.Zero
                            ? operands[0] - (BigInteger.One << types[op.Operands[0]].Width)
                            : operands[0],
                    _ => throw new Exception("Unsupported *test* opcode: " + op.Opcode)
                };
                values.Add(op.Id, bits & ((BigInteger.One << op.ResultType.Width) - 1));
                types.Add(op.Id, op.ResultType);
                break;
            }
            case HwOutputDriveNode: break;
            default: throw new Exception("Unexpected node in independent test interpreter.");
        }
    }
    return values[module.Nodes.OfType<HwOutputDriveNode>().Single().Value];
}
static int ToSigned32(BigInteger bits) => unchecked((int)(uint)(bits & uint.MaxValue));
static long ToSigned64(BigInteger bits) => unchecked((long)(ulong)(bits & ulong.MaxValue));
uint[] edges = [0u, 1u, 2u, 7u, 0x80000000u, 0xffffffffu, 0x7fffffffu, 0x5a5a5a5au];
int vectors = 0;
foreach (uint a in edges)
foreach (uint b in edges)
foreach (uint c in edges)
{
    Check((uint)Evaluate(extras["SelectByShortCircuitConditions"].CandidateDesign!, a, b, c) ==
        (uint)Golden("SelectByShortCircuitConditions", a, b, c),
        "C# short-circuit compound selector mismatch");
    vectors++;
}
foreach (uint a in edges)
foreach (uint b in edges)
{
    Check((uint)Evaluate(addition.CandidateDesign!, a, b) ==
        (uint)Golden("AddWord", a, b), "Golden AddWord differential mismatch");
    Check((uint)Evaluate(subtraction.CandidateDesign!, a, b) ==
        (uint)Golden("SubWord", a, b), "Golden SubWord differential mismatch");
    vectors += 2;
}
char[] charEdges = ['\0', '\u0001', '\u007f', '\u0080', '\u7fff', '\u8000', '\uffff'];
foreach (char a in charEdges)
foreach (char b in charEdges)
{
    Check((ushort)Evaluate(extras["MinChar"].CandidateDesign!, (ushort)a, (ushort)b) ==
        (ushort)(char)Golden("MinChar", a, b), "C# Char comparison/selection mismatch");
    Check((int)Evaluate(extras["AddChars"].CandidateDesign!, (ushort)a, (ushort)b) ==
        (int)Golden("AddChars", a, b), "C# Char numeric promotion/addition mismatch");
    vectors += 2;
}
int[] narrowingEdges = [-257, -256, -1, 0, 1, 127, 128, 255, 256, 511];
foreach (int value in narrowingEdges)
{
    Check((byte)Evaluate(extras["WrapByte"].CandidateDesign!, value) ==
        (byte)Golden("WrapByte", value), "Unchecked Int32-to-Byte narrowing must preserve the low eight bits");
    vectors++;
}
foreach (uint x in edges)
{
    Check((ulong)Evaluate(signExtension.CandidateDesign!, x) ==
        (ulong)Golden("SignExtendWord", x), "Signed extension changed bit pattern");
    vectors++;
}
foreach (bool value in new[] { false, true })
{
    Check((Evaluate(extras["NotBoolean"].CandidateDesign!, value ? BigInteger.One : BigInteger.Zero) != BigInteger.Zero) ==
          (bool)Golden("NotBoolean", value), "C# logical Boolean negation mismatch");
    vectors++;
}
foreach (bool left in new[] { false, true })
foreach (bool right in new[] { false, true })
{
    BigInteger leftBits = left ? BigInteger.One : BigInteger.Zero;
    BigInteger rightBits = right ? BigInteger.One : BigInteger.Zero;
    Check((Evaluate(extras["LogicalAnd"].CandidateDesign!, leftBits, rightBits) != BigInteger.Zero) ==
          (bool)Golden("LogicalAnd", left, right), "Pure C# Boolean short-circuit && mismatch");
    Check((Evaluate(extras["LogicalOr"].CandidateDesign!, leftBits, rightBits) != BigInteger.Zero) ==
          (bool)Golden("LogicalOr", left, right), "Pure C# Boolean short-circuit || mismatch");
    vectors += 2;
}
// The shift reference is compiled from the exact, test-owned C# methods;
 // mask count semantics cover negative, width, width+1 and maximum values.
int[] counts = [-65, -33, -1, 0, 1, 5, 31, 32, 33, 63, 64, 65, 255];
uint[] word32 = [0u, 1u, 3u, 0x7fffffffu, 0x80000000u, 0xffffffffu];
ulong[] word64 = [0UL, 1UL, 3UL, 0x7fffffffffffffffUL,
    0x8000000000000000UL, 0xffffffffffffffffUL];
foreach (uint u in word32)
foreach (int count in counts)
{
    int signed = unchecked((int)u);
    Check((uint)Evaluate(extras["ShiftLeft32"].CandidateDesign!, u, count) ==
        (uint)Golden("ShiftLeft32", u, count), "C# masked UInt32 left shift mismatch");
    Check((uint)Evaluate(extras["ShiftSigned32"].CandidateDesign!, signed, count) ==
        unchecked((uint)(int)Golden("ShiftSigned32", signed, count)),
        "C# masked signed right shift mismatch");
    vectors += 2;
}
foreach (ulong u in word64)
foreach (int count in counts)
{
    Check((ulong)Evaluate(extras["ShiftLeftUnsigned64"].CandidateDesign!, u, count) ==
        (ulong)Golden("ShiftLeftUnsigned64", u, count),
        "C# masked UInt64 left shift mismatch");
    long signed = unchecked((long)u);
    Check((ulong)Evaluate(extras["ShiftUnsigned64"].CandidateDesign!, u, count) ==
        (ulong)Golden("ShiftUnsigned64", u, count),
        "C# masked UInt64 logical right shift mismatch");
    Check((ulong)Evaluate(extras["ShiftSigned64"].CandidateDesign!, signed, count) ==
        unchecked((ulong)(long)Golden("ShiftSigned64", signed, count)),
        "C# masked Int64 left shift mismatch");
    vectors += 3;
}
foreach (uint u in word32)
{
    int value = unchecked((int)u);
    Check((uint)Evaluate(extras["Not32"].CandidateDesign!, value) ==
        unchecked((uint)(int)Golden("Not32", value)), "C# unary complement mismatch");
    vectors++;
}
foreach (ulong u in word64)
{
    long value = unchecked((long)u);
    Check((ulong)Evaluate(extras["Negate64"].CandidateDesign!, value) ==
        unchecked((ulong)(long)Golden("Negate64", value)),
        "C# unchecked unary minus mismatch");
    vectors++;
}
foreach (ulong a in word64)
foreach (ulong b in word64)
{
    Check((ulong)Evaluate(extras["ConditionalZeroIfEqualZero"].CandidateDesign!, a, b) ==
        (ulong)Golden("ConditionalZeroIfEqualZero", a, b),
        "Conditional zero equality and mux changed Golden bit pattern");
    vectors++;
}
uint[] compareEdges = [0u, 1u, 0x7fffffffu, 0x80000000u, 0xffffffffu];
foreach (uint a in compareEdges)
foreach (uint b in compareEdges)
{
    Check((uint)Evaluate(extras["MinUnsigned"].CandidateDesign!, a, b) == Math.Min(a, b),
        "Unsigned less-than/mux changed min semantics");
    Check((uint)Evaluate(extras["AtMostUnsigned"].CandidateDesign!, a, b) == Math.Min(a, b),
        "Unsigned less-than-or-equal/mux changed minimum semantics");
    Check((uint)Evaluate(extras["NotEqual"].CandidateDesign!, a, b) == (a != b ? a : b),
        "Unsigned not-equal/inverted-equality mux changed semantics");
    int signedA = unchecked((int)a), signedB = unchecked((int)b);
    Check(ToSigned32(Evaluate(extras["AtMostSigned"].CandidateDesign!, signedA, signedB)) == Math.Min(signedA, signedB),
        "Signed less-than-or-equal/mux changed minimum semantics");
    BigInteger signedBits = Evaluate(extras["MinSigned"].CandidateDesign!, a, b);
    int signedResult = (int)(signedBits >= (BigInteger.One << 31)
        ? signedBits - (BigInteger.One << 32) : signedBits);
    Check(signedResult ==
        Math.Min(unchecked((int)a), unchecked((int)b)),
        "Signed less-than/mux changed min semantics");
    BigInteger unsignedMax = Evaluate(extras["MaxUnsigned"].CandidateDesign!, a, b);
    Check(unsignedMax == Math.Max(a, b), "Unsigned greater-than/mux changed max semantics");
    Check((uint)Evaluate(extras["AtLeastUnsigned"].CandidateDesign!, a, b) == Math.Max(a, b),
        "Unsigned greater-than-or-equal/mux changed maximum semantics");
    Check(ToSigned32(Evaluate(extras["AtLeastSigned"].CandidateDesign!, signedA, signedB)) == Math.Max(signedA, signedB),
        "Signed greater-than-or-equal/mux changed maximum semantics");
    BigInteger signedMaxBits = Evaluate(extras["MaxSigned"].CandidateDesign!, a, b);
    int signedMax = (int)(signedMaxBits >= (BigInteger.One << 31)
        ? signedMaxBits - (BigInteger.One << 32) : signedMaxBits);
    Check(signedMax == Math.Max(unchecked((int)a), unchecked((int)b)),
        "Signed greater-than/mux changed max semantics");
    vectors += 8;
}
foreach (ulong a in word64)
foreach (ulong b in word64)
{
    Check((ulong)Evaluate(extras["MinUnsigned64"].CandidateDesign!, a, b) == Math.Min(a, b),
        "Unsigned 64-bit less-than and mux changed min semantics");
    long signedA = unchecked((long)a), signedB = unchecked((long)b);
    Check(ToSigned64(Evaluate(extras["MinSigned64"].CandidateDesign!, signedA, signedB)) == Math.Min(signedA, signedB),
        "Signed 64-bit less-than and mux changed min semantics");
    Check((ulong)Evaluate(extras["AddUnsigned64"].CandidateDesign!, a, b) ==
        (ulong)Golden("AddUnsigned64", a, b), "Unsigned 64-bit wrap addition mismatch");
    Check(ToSigned64(Evaluate(extras["SubSigned64"].CandidateDesign!, signedA, signedB)) ==
        (long)Golden("SubSigned64", signedA, signedB), "Signed 64-bit wrap subtraction mismatch");
    Check(ToSigned64(Evaluate(extras["MultiplySigned64"].CandidateDesign!, signedA, signedB)) ==
        (long)Golden("MultiplySigned64", signedA, signedB), "Signed 64-bit wrap multiplication mismatch");
    vectors += 5;
}
foreach (uint a in compareEdges)
foreach (uint b in compareEdges)
foreach (uint c in compareEdges)
{
    Check((uint)Evaluate(extras["SelectByBitwiseConditions"].CandidateDesign!, a, b, c) ==
        (a != b & b != c ? a : c), "Non-short-circuit Boolean condition and scalar mux changed semantics");
    vectors++;
}
string? firtoolPath = Environment.GetEnvironmentVariable("CWINT05_FIRTOOL");
void RunIndependentAddRtlSimulation(string workspace, CirctScalarCandidateArtifacts rtl,
    HwValidatedDesign validated)
{
    string? iverilogPath = Environment.GetEnvironmentVariable("CWINT06_IVERILOG");
    string? vvpPath = Environment.GetEnvironmentVariable("CWINT06_VVP");
    string? iverilogSha = Environment.GetEnvironmentVariable("CWINT06_IVERILOG_SHA256");
    string? vvpSha = Environment.GetEnvironmentVariable("CWINT06_VVP_SHA256");
    string? coreHead = Environment.GetEnvironmentVariable("CWINT06_CORE_HEAD");
    string? sourceSha = Environment.GetEnvironmentVariable("CWINT06_TEST_SOURCE_SHA256");
    if (string.IsNullOrWhiteSpace(iverilogPath) || string.IsNullOrWhiteSpace(vvpPath) ||
        string.IsNullOrWhiteSpace(iverilogSha) || string.IsNullOrWhiteSpace(vvpSha) ||
        coreHead is null || !System.Text.RegularExpressions.Regex.IsMatch(coreHead, @"\A[0-9a-fA-F]{40}\z") ||
        sourceSha is null || !System.Text.RegularExpressions.Regex.IsMatch(sourceSha, @"\A[0-9a-fA-F]{64}\z"))
        throw new InvalidOperationException("CWINT06 independent RTL check requires tool pins, Core HEAD and test-source SHA.");
    var simulator = new PinnedProcessToolBridge(
        [new PinnedTool("iverilog", iverilogPath, iverilogSha), new PinnedTool("vvp", vvpPath, vvpSha)],
        new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1, MaximumTimeout = TimeSpan.FromMinutes(2) });
    ToolInvocationResult version = simulator.InvokeAsync(new ToolInvocation("iverilog", ["-V"], workspace,
        TimeSpan.FromSeconds(15), 32_768)).GetAwaiter().GetResult();
    string versionLine = (version.StandardOutput + "\n" + version.StandardError).Split('\n')
        .Select(line => line.TrimEnd('\r')).FirstOrDefault(line => line.StartsWith(
            "Icarus Verilog version ", StringComparison.Ordinal)) ?? "";
    Check(version.Succeeded && versionLine == "Icarus Verilog version 12.0 (stable) ()",
        "Independent simulator is not the pinned Icarus 12.0 release.");

    const int seed = 20261129;
    const int randomCount = 256;
    List<(ulong A, ulong B)> values =
        [(0, 0), (0, ulong.MaxValue), (ulong.MaxValue, 0), (ulong.MaxValue, 1),
         (ulong.MaxValue, ulong.MaxValue), (long.MaxValue, (ulong)long.MaxValue + 1),
         ((ulong)long.MaxValue + 1, long.MaxValue)];
    for (int i = 0; i < randomCount; i++)
    {
        byte[] block = SHA256.HashData(Encoding.ASCII.GetBytes(
            $"circuitweave-csharp-hls-add-vectors/v1\n{seed}\n64\n{i}"));
        values.Add((System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(block.AsSpan(0, 8)),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(block.AsSpan(8, 8))));
    }
    StringBuilder vectors = new();
    StringBuilder testbench = new();
    testbench.AppendLine("module cw_int06_add_tb;");
    testbench.AppendLine("reg [63:0] a, b;");
    testbench.AppendLine("wire [63:0] result;");
    testbench.Append("  ").Append(rtl.ModuleName).AppendLine(" dut(.a(a), .b(b), .result(result));");
    testbench.AppendLine("initial begin");
    int vector = 0;
    foreach ((ulong a, ulong b) in values)
    {
        ulong expected = unchecked(a + b);
        vectors.Append(a.ToString("x16", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
            .Append(b.ToString("x16", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
            .Append(expected.ToString("x16", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        testbench.Append("  a = 64'h").Append(a.ToString("x16", System.Globalization.CultureInfo.InvariantCulture))
            .Append("; b = 64'h").Append(b.ToString("x16", System.Globalization.CultureInfo.InvariantCulture)).AppendLine("; #1;");
        testbench.Append("  if (result !== 64'h").Append(expected.ToString("x16", System.Globalization.CultureInfo.InvariantCulture))
            .Append(") $fatal(1, \"vector ").Append(vector++).AppendLine(" mismatch\");");
    }
    testbench.AppendLine("  $display(\"PASS CWINT06 independent Icarus add vectors=263 width=64\");");
    testbench.AppendLine("  $finish;");
    testbench.AppendLine("end");
    testbench.AppendLine("endmodule");
    string rtlPath = System.IO.Path.Combine(workspace, "cwint06-add.sv");
    string testbenchPath = System.IO.Path.Combine(workspace, "cwint06-add-tb.sv");
    File.WriteAllText(rtlPath, rtl.SystemVerilogText, new UTF8Encoding(false));
    File.WriteAllText(testbenchPath, testbench.ToString(), new UTF8Encoding(false));
    ToolInvocationResult compile = simulator.InvokeAsync(new ToolInvocation("iverilog",
        ["-g2012", "-s", "cw_int06_add_tb", "-o", "cwint06-add.vvp", "cwint06-add.sv", "cwint06-add-tb.sv"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(compile.Succeeded, "Icarus rejected freshly emitted Core RTL: " + compile.StandardError);
    ToolInvocationResult simulation = simulator.InvokeAsync(new ToolInvocation("vvp", ["cwint06-add.vvp"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(simulation.Succeeded && simulation.StandardOutput.Contains("PASS CWINT06 independent Icarus add vectors=263 width=64", StringComparison.Ordinal),
        "Independent Icarus execution disagreed with C# unsigned wrap-add vectors: " + simulation.StandardOutput + simulation.StandardError);

    Check(rtl.SystemVerilogText.Contains("a + b", StringComparison.Ordinal),
        "Current firtool add output shape changed; update the deliberate add-to-xor mutant fixture.");
    string mutant = rtl.SystemVerilogText.Replace("a + b", "a ^ b", StringComparison.Ordinal);
    Check(mutant != rtl.SystemVerilogText, "Failed to create the arithmetic RTL mutant.");
    string mutantPath = System.IO.Path.Combine(workspace, "cwint06-add-mutant.sv");
    File.WriteAllText(mutantPath, mutant, new UTF8Encoding(false));
    ToolInvocationResult mutantCompile = simulator.InvokeAsync(new ToolInvocation("iverilog",
        ["-g2012", "-s", "cw_int06_add_tb", "-o", "cwint06-add-mutant.vvp", "cwint06-add-mutant.sv", "cwint06-add-tb.sv"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(mutantCompile.Succeeded, "Icarus failed to compile arithmetic mutant; simulation negative was not exercised.");
    ToolInvocationResult mutantSimulation = simulator.InvokeAsync(new ToolInvocation("vvp", ["cwint06-add-mutant.vvp"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(!mutantSimulation.Succeeded &&
          (mutantSimulation.StandardOutput + mutantSimulation.StandardError).Contains("vector 3 mismatch", StringComparison.Ordinal),
        "Independent Icarus did not report the expected add-to-xor arithmetic mismatch.");

    string vectorText = vectors.ToString();
    string testImagePath = Environment.ProcessPath ?? throw new InvalidOperationException("CWINT06 self-contained apphost path is unavailable.");
    string testImageSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(testImagePath))).ToLowerInvariant();
    var report = new
    {
        schema = "circuitweave.cwint06-current-emission-rtl-simulation/v1",
        status = "PASS",
        scope = "current-frontend-candidate-HWIR-to-64-bit-unsigned-wrap-add-RTL",
        coreHead = coreHead.ToLowerInvariant(),
        testSourceSha256 = sourceSha.ToLowerInvariant(),
        testImageSha256 = testImageSha,
        canonicalHwirSha256 = new CanonicalHwirSerializer().ComputeSha256(validated.Design),
        rtlSha256 = rtl.SystemVerilogSha256,
        module = rtl.ModuleName,
        vectors = values.Count,
        seed,
        vectorGenerator = "circuitweave-csharp-hls-add-vectors/v1",
        vectorSetSha256 = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(vectorText))).ToLowerInvariant(),
        firtoolSha256 = rtl.CirctExecutableSha256,
        simulatorVersion = versionLine,
        iverilogSha256 = version.ExecutableSha256,
        vvpSha256 = simulation.ExecutableSha256,
        mutant = "a ^ b refused by independent RTL simulation",
        evidence = "independent RTL function check; no source equivalence, source map, publication admission, or target qualification"
    };
    string json = JsonSerializer.Serialize(report);
    Console.WriteLine("CWINT06_INDEPENDENT_RTL_RECEIPT=" + json);
    if (Environment.GetEnvironmentVariable("CWINT06_INDEPENDENT_RECEIPT") is { Length: > 0 } receiptPath)
        File.WriteAllText(receiptPath, json + "\n", new UTF8Encoding(false));
}
if (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath))
{
    string workspace = System.IO.Path.Combine(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()),
        "cw-int06-bitwise-selector-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(workspace);
    try
    {
        var bridge = new PinnedProcessToolBridge(
            [new PinnedTool("firtool", firtoolPath, CirctScalarCandidateEmitter.QualifiedExecutableSha256)],
            new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1, MaximumTimeout = TimeSpan.FromMinutes(2) });
        CirctScalarCandidateArtifacts? unsignedAddRtl = null;
        HwValidatedDesign? validatedUnsignedAdd = null;
        foreach (string candidateName in new[] { "SelectByBitwiseConditions", "SelectByShortCircuitConditions", "LogicalAnd", "LogicalOr", "ShiftLeftUnsigned64", "ShiftUnsigned64", "ShiftSigned64", "MinUnsigned64", "MinSigned64", "AddUnsigned64", "SubSigned64", "MultiplySigned64", "MinChar", "AddChars" })
        {
            HwValidationResult scalarValidation = new ScalarCombinationalHardwareIrValidator()
                .Validate(extras[candidateName].CandidateDesign!);
            Check(scalarValidation.Accepted && scalarValidation.Validated is not null,
                "Scalar validator rejected supported candidate " + candidateName + ": " +
                string.Join("; ", scalarValidation.Diagnostics.Select(d => d.Code + ":" + d.Message)));
            CirctScalarCandidateArtifacts rtl = new CirctScalarCandidateEmitter(bridge)
                .EmitCandidateAsync(scalarValidation.Validated!, workspace, "firtool").GetAwaiter().GetResult();
            if (candidateName == "AddUnsigned64")
            {
                unsignedAddRtl = rtl;
                validatedUnsignedAdd = scalarValidation.Validated;
            }
            Check(rtl.CirctVersionExitCode == 0 && rtl.CirctExportExitCode == 0 &&
                  rtl.SystemVerilogText.Length > 0 && rtl.SystemVerilogSha256.Length == 64,
                "Pinned firtool did not emit candidate RTL for " + candidateName);
            if (candidateName is "MinChar" or "AddChars")
                Check(rtl.SystemVerilogText.Contains("owned/Words.cs:", StringComparison.Ordinal),
                    "CIRCT dropped the pinned C# source location for " + candidateName);
            if (candidateName == "MinChar")
            {
                HwSourceOrigin rootOrigin = extras["MinChar"].CandidateDesign!.Modules.Single().Origin!;
                string assignRow = rtl.SystemVerilogText.Split('\n').Single(row =>
                    row.TrimStart().StartsWith("assign result =", StringComparison.Ordinal));
                System.Text.RegularExpressions.Match location = System.Text.RegularExpressions.Regex.Match(
                    assignRow, @"owned/Words\.cs:(?<line>[0-9]+):\{(?<columns>[0-9,]+)\}",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant);
                int[] columns = location.Success ? location.Groups["columns"].Value.Split(',')
                    .Select(value => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray() : [];
                Check(location.Success &&
                      int.Parse(location.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture) == rootOrigin.Line &&
                      rootOrigin.Column is int sourceColumn && columns.Contains(sourceColumn),
                    "CIRCT output assignment location did not bind the HWIR root source origin: " + assignRow);
            }
        }
        if (Environment.GetEnvironmentVariable("CWINT06_IVERILOG") is { Length: > 0 } &&
            Environment.GetEnvironmentVariable("CWINT06_VVP") is { Length: > 0 })
        {
            Check(unsignedAddRtl is not null && validatedUnsignedAdd is not null,
                "Current AddUnsigned64 emission was not retained for independent simulation.");
            RunIndependentAddRtlSimulation(workspace, unsignedAddRtl!, validatedUnsignedAdd!);
        }
        Console.WriteLine("CW-INT-06 pinned firtool 1.160.0 Boolean logic, 64-bit shift, comparison and arithmetic RTL: CandidateOnly");
    }
    finally { Directory.Delete(workspace, recursive: true); }
}
foreach (var spec in extraSpecs)
{
    HardwareBindingEntry b = Binding(input, spec.Name, spec.Parameters,
        spec.ReturnType, spec.Width, spec.Sign);
    Check(extras[spec.Name].Admission.TypedBodyDigest ==
        Extract(input, b, pins).Admission.TypedBodyDigest,
        "Generic shift/unary canonical digest not stable: " + spec.Name);
}
HwDesign valid64Shift = extras["ShiftUnsigned64"].CandidateDesign!;
HwModule valid64ShiftModule = valid64Shift.Modules.Single();
HwNode[] invalid64ShiftNodes = valid64ShiftModule.Nodes.Select(node =>
    node is HwOperationNode operation && operation.Opcode == "lshr64_mask6"
        ? operation with { ResultType = new HwBitVectorType(32, HwSignedness.Unsigned) }
        : node).ToArray();
HwDesign invalid64Shift = valid64Shift with
{ Modules = [valid64ShiftModule with { Nodes = invalid64ShiftNodes }] };
Check(!new ScalarCombinationalHardwareIrValidator().Validate(invalid64Shift).Accepted,
    "Scalar validator must refuse a 64-bit shift opcode with a narrowed result type");
// An arithmetically wrong but validator-admitted shift must fail the IL differential.
HwDesign signedShift = extras["ShiftSigned32"].CandidateDesign!;
HwModule signedModule = signedShift.Modules.Single();
HwNode[] wrongSignNodes = signedModule.Nodes.Select(n => n is HwOperationNode o &&
    o.Opcode == "ashr32_mask5" ? o with { Opcode = "lshr32_mask5" } : n).ToArray();
HwDesign wrongSign = signedShift with
{
    Modules = [signedModule with { Nodes = wrongSignNodes }]
};
Check(new FailClosedHardwareIrValidator().Validate(wrongSign).Accepted,
    "Sign-shift mutation fixture must remain valid HWIR");
Check((uint)Evaluate(wrongSign, unchecked((int)0x80000000), 1) !=
    unchecked((uint)(int)Golden("ShiftSigned32", int.MinValue, 1)),
    "Arithmetic/logical right-shift mutation escaped Golden differential");
HwNode[] wrongCountNodes = signedModule.Nodes.Select(n => n is HwOperationNode o &&
    o.Opcode == "ashr32_mask5" ? o with { Operands = [o.Operands[0], o.Operands[0]] } : n).ToArray();
HwDesign wrongCount = signedShift with
{
    Modules = [signedModule with { Nodes = wrongCountNodes }]
};
Check(new FailClosedHardwareIrValidator().Validate(wrongCount).Accepted,
    "Shift-count mutation fixture must remain valid HWIR");
Check((uint)Evaluate(wrongCount, int.MinValue, 1) !=
    unchecked((uint)(int)Golden("ShiftSigned32", int.MinValue, 1)),
    "Shift count/input mixup evaded Golden differential");

// Mutation: the HWIR type validator cannot prove arithmetic equivalence.
// A semantic mutation must be detected by independent software differential.
HwDesign clean = addition.CandidateDesign!;
HwModule m = clean.Modules.Single();
HwNode[] changedNodes = m.Nodes.Select(n => n is HwOperationNode o && o.Opcode == "add"
    ? o with { Opcode = "xor" } : n).ToArray();
HwDesign mutated = clean with { Modules = [m with { Nodes = changedNodes }] };
Check(new FailClosedHardwareIrValidator().Validate(mutated).Accepted,
    "Mutation fixture must remain structurally valid, not fake a verifier failure");
Check(Evaluate(mutated, 5, 3) !=
    new BigInteger((uint)Golden("AddWord", 5u, 3u)),
    "Operator mutation evaded independent differential");

// Mutation of frozen source/defines must invalidate the pinned request.
string addSelector = Selector("AddWord", ["System.UInt32", "System.UInt32"], "System.UInt32");
HardwareSourceRequest originalRequest = input.CreateRequest(pins, addSelector);
byte[] changedSource = Encoding.UTF8.GetBytes(Original.Replace("a + b", "a ^ b",
    StringComparison.Ordinal));
var altered = new PinnedRoslynCandidateInputs(Path, AssemblyName, changedSource, coreBytes);
Check(new BoundedRoslynHardwareFrontend(altered).Extract(originalRequest, add)
    .Admission.Verdict == HwAdmissionVerdict.Refused, "Changed source slipped through request SHA");
var alteredDefines = new PinnedRoslynCandidateInputs(Path, AssemblyName,
    Encoding.UTF8.GetBytes(Original), coreBytes, ["ALT"]);
Check(new BoundedRoslynHardwareFrontend(alteredDefines).Extract(originalRequest, add)
    .Admission.Verdict == HwAdmissionVerdict.Refused, "Changed Csc define slipped through");
HwToolchainIdentity wrongCompiler = pins with { RoslynVersion = "0.0.0.0" };
Check(Extract(input, add, wrongCompiler).Admission.Verdict == HwAdmissionVerdict.Refused,
    "Wrong Roslyn version should refuse");
HardwareBindingEntry stale = add with
{
    Source = add.Source with { SymbolDigest = new string('f', 64) }
};
Check(Extract(input, stale, pins).Admission.Verdict == HwAdmissionVerdict.Refused,
    "Stale exact-symbol digest should refuse");
HardwareBindingEntry mismatched = add with
{
    Source = add.Source with { ParameterTypes = ["System.Int32", "System.UInt32"] }
};
Check(Extract(input, mismatched, pins).Admission.Verdict == HwAdmissionVerdict.Refused,
    "Wrong overload selector should refuse");
CancellationTokenSource cancelled = new();
cancelled.Cancel();
try
{
    _ = Extract(input, add, pins, cancelled.Token);
    throw new Exception("Canceled extraction did not stop");
}
catch (OperationCanceledException) { }

Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a, uint b) => checked(a + b); } }",
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
Refuses("LogicalAndWithEffect", "namespace GoldenShape { public static class Words { " +
    "public static bool LogicalAndWithEffect(bool a) => a && MayThrow(); " +
    "private static bool MayThrow() { throw new System.Exception(); } } }",
    ["System.Boolean"], "System.Boolean", 1);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static long Run(long a, long b) => checked(a * b); } }",
    ["System.Int64", "System.Int64"], "System.Int64", 64);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a) => Run(a); } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static int Run(int a) => System.Math.Abs(a); } }",
    ["System.Int32"], "System.Int32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a) { var heap = new uint[1]; return a; } } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a) { throw new System.Exception(); } } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a) { if (a == 0) return 1; return a; } } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a) { for(int i=0;i<2;i++){} return a; } } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a) => unchecked((uint)(object)a); } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("CharAddChecked", "namespace GoldenShape { public static class Words { " +
    "public static int CharAddChecked(char a, char b) => checked(a + b); } }",
    ["System.Char", "System.Char"], "System.Int32", 32);

// Negative semantics: reject checked negation, promoted/narrowing shifts,
// and unsigned-right-shift.
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static int Run(int a) => checked(-a); } }",
    ["System.Int32"], "System.Int32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static long Run(short a, int b) => a << b; } }",
    ["System.Int16", "System.Int32"], "System.Int64", 64);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a, int b) => a >>> b; } }",
    ["System.UInt32", "System.Int32"], "System.UInt32", 32);
Refuses("OverloadedNot", "namespace GoldenShape { public struct Flag { public static Flag operator !(Flag value) => value; } " +
    "public static class Words { public static Flag OverloadedNot(Flag value) => !value; } }",
    ["GoldenShape.Flag"], "GoldenShape.Flag", 1);

// The caller buffer is never modified or consulted after capture.
Check(immutableDigest.SequenceEqual(SHA256.HashData(initial)), "Golden-shaped source bytes were written");
initial[0] ^= 1;
Check(Extract(input, add, pins).Admission.TypedBodyDigest == addition.Admission.TypedBodyDigest,
    "Mutable caller array changed frozen source behavior");
Console.WriteLine("CW-INT-06 test-only Golden-shaped IL differential: " + vectors +
    " vectors PASS; mutation detection PASS; refusal/replay PASS; RTL=" +
    (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath) ? "CandidateOnly" : "NotRun"));
Console.WriteLine("CANDIDATE ADD HWIR SHA256=" + addition.Admission.TypedBodyDigest);
Console.WriteLine("CANDIDATE SUB HWIR SHA256=" + subtraction.Admission.TypedBodyDigest);
Console.WriteLine("CANDIDATE SEXT HWIR SHA256=" + signExtension.Admission.TypedBodyDigest);
foreach (var spec in extraSpecs)
    Console.WriteLine("CANDIDATE " + spec.Name + " HWIR SHA256=" +
        extras[spec.Name].Admission.TypedBodyDigest);
Console.WriteLine("SOURCE TEST BYTES SHA256=" + Convert.ToHexString(immutableDigest).ToLowerInvariant());
