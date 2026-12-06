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
            private const uint ConfiguredClearMask = 0xff00f00fu;
            private const uint ConfiguredSetBits = 0x000000a5u;
            public static uint ConfiguredFlags(uint value) => (value & ConfiguredClearMask) | ConfiguredSetBits;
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
            public static int PositiveInt32(int value) => +value + 0;
            public static ulong PositiveUInt64(ulong value) => +value + 0UL;
            public static int AtMostSigned(int a, int b) => a <= b ? a : b;
            public static uint NotEqual(uint a, uint b) => a != b ? a : b;
            public static int MinSigned(int a, int b) => a < b ? a : b;
            public static uint MaxUnsigned(uint a, uint b) => a > b ? a : b;
            public static uint AtLeastUnsigned(uint a, uint b) => a >= b ? a : b;
            public static uint SelectByBitwiseConditions(uint a, uint b, uint c) => (a != b & b != c) ? a : c;
            public static uint SelectByShortCircuitConditions(uint a, uint b, uint c) => (a != b && b != c) ? a : c;
            public static int AtLeastSigned(int a, int b) => a >= b ? a : b;
            public static int MaxSigned(int a, int b) => a > b ? a : b;
            public static bool SignedLessThanUnsigned(int signedValue, uint unsignedValue) => signedValue < unsignedValue;
            public static bool UnsignedLessThanSigned(uint unsignedValue, int signedValue) => unsignedValue < signedValue;
            public static uint ShiftLeft32(uint value, int count) => value << count;
            public static int ShiftSigned32(int value, int count) =>
                SignedShiftHelper(value, count);
            private static int SignedShiftHelper(int value, int count) => value >> count;
            public static int LogicalShiftRight32(int value, int count) => value >>> count;
            public static ulong ShiftLeftUnsigned64(ulong value, int count) => value << count;
            public static ulong ShiftUnsigned64(ulong value, int count) => value >> count;
            public static long ShiftSigned64(long value, int count) => value << count;
            public static long LogicalShiftRight64(long value, int count) => value >>> count;
            public static int Not32(int value) => ~value;
            public static bool NotBoolean(bool value) => !value;
            public static bool LogicalAnd(bool left, bool right) => left && right;
            public static bool LogicalOr(bool left, bool right) => left || right;
            public static long Negate64(long value) => unchecked(-value);
            public static char MinChar(char a, char b) => a <= b ? a : b;
            public static int AddChars(char a, char b) => a + b;
            public static byte WrapByte(int value) => unchecked((byte)value);
            public static byte CheckedByte(int value) => checked((byte)value);
            public static byte GetLow(int value) => unchecked((byte)(value & 0xff));
            public static byte GetLowU16(ushort value) => (byte)(value & 0xff);
            public static byte ExtractLowOctet(ushort value) => (byte)(value & 0xff);
            public static byte MergeAssignedBranch(sbyte condition, byte left, byte right)
            {
                byte merged;
                if (condition < 0) merged = unchecked((byte)(left + right));
                else merged = unchecked((byte)(left - right));
                return merged;
            }
            public static byte CheckedGetLowU16(ushort value) => checked((byte)(value & 0xff));
            public static ushort JoinOctets(byte upperByte, byte lowerByte) =>
                unchecked((ushort)((upperByte << 8) | lowerByte));
            public static ushort CheckedJoinOctets(byte upperByte, byte lowerByte) =>
                checked((ushort)((upperByte << 8) | lowerByte));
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
HardwareFrontendResult Refuses(string name, string content, string[] parameters, string ret, int width)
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
    return first;
}

// Explicit capture binds both source files and metadata bytes before Roslyn sees them.
byte[] multiRoot = Encoding.UTF8.GetBytes("namespace GoldenShape { public static class Words { public static uint AddWord(uint a, uint b) => Helper.Add(a, b); } }");
byte[] multiHelper = Encoding.UTF8.GetBytes("namespace GoldenShape { public static class Helper { public static uint Add(uint a, uint b) => unchecked(a + b); } }");
string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
// Reuse the immutable Golden evidence already pinned by the AddWordImmediate
// candidate test. Inputs are read-only; the generic frontend receives these
// exact captured source bytes, while PE and vectors remain independent oracles.
DirectoryInfo? coreRoot = new(AppContext.BaseDirectory);
while (coreRoot is not null &&
       !File.Exists(System.IO.Path.Combine(coreRoot.FullName,
           "artifacts/processor-20261114/addword-immediate-golden-oracle-20261124/input/ScalarAluOps.pinned-blob.cs")))
    coreRoot = coreRoot.Parent;
Check(coreRoot is not null, "Could not locate pinned AddWordImmediate evidence under Core artifacts");
string addiwEvidenceRoot = System.IO.Path.Combine(coreRoot!.FullName,
    "artifacts/processor-20261114/addword-immediate-golden-oracle-20261124");
string addiwSourcePath = System.IO.Path.Combine(addiwEvidenceRoot, "input/ScalarAluOps.pinned-blob.cs");
string addiwPePath = System.IO.Path.Combine(addiwEvidenceRoot, "input/HybridCPU_ISE.dll");
string addiwVectorPath = System.IO.Path.Combine(addiwEvidenceRoot, "output/golden-vectors.txt");
byte[] addiwGoldenSource = File.ReadAllBytes(addiwSourcePath);
byte[] addiwGoldenPeBytes = File.ReadAllBytes(addiwPePath);
byte[] addiwGoldenVectorBytes = File.ReadAllBytes(addiwVectorPath);
string coreLibraryReferenceSha256 = Sha(coreBytes);
Check(Sha(addiwGoldenSource) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe" &&
      Sha(addiwGoldenPeBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0" &&
      Sha(addiwGoldenVectorBytes) == "e6db8057a1f284b797ba7cfb5d92bf3ae33a3af087acb31255e4faa178d9b199",
    "Pinned AddWordImmediate source/PE/vector bytes changed");
using JsonDocument addiwOracle = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(addiwEvidenceRoot, "oracle.json")));
Check(addiwOracle.RootElement.GetProperty("method").GetString() == "AddWordImmediate" &&
      addiwOracle.RootElement.GetProperty("token").GetString() == "0x06001833" &&
      addiwOracle.RootElement.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      addiwOracle.RootElement.GetProperty("count").GetInt32() == 8292,
    "Pinned AddWordImmediate actual-PE oracle identity changed");
const string addiwGoldenSourcePath =
    "HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs";
const string addiwGoldenRepository = "https://github.com/yuriyyak23/HybridCPU-v2";
const string addiwGoldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
var addiwGoldenInputs = new PinnedRoslynCandidateInputs(addiwGoldenSourcePath,
    "CW_INT06_PinnedGoldenScalarAluOps", addiwGoldenSource, coreBytes);
string addiwGoldenType = "YAKSys_Hybrid_CPU.Core.ScalarAluOps";
string[] addiwGoldenParameters = ["System.UInt64", "System.Int64"];
CSharpCompilation addiwGoldenCompilation = CompilePinned(addiwGoldenInputs);
Diagnostic[] addiwGoldenErrors = addiwGoldenCompilation.GetDiagnostics()
    .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
Check(addiwGoldenErrors.Length > 0 && addiwGoldenErrors.All(d =>
        (d.Id is "CS0246" or "CS0103") && d.GetMessage().Contains("Processor", StringComparison.Ordinal)),
    "Pinned source's known unrelated Processor.CPU_Core context errors changed: " +
    string.Join("; ", addiwGoldenErrors.Select(d => d.ToString()).Take(4)));
IMethodSymbol addiwGoldenMethodSymbol = addiwGoldenCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers("AddWordImmediate").OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(addiwGoldenParameters, StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource addiwGoldenSourceIdentity = new()
{
    Repository = addiwGoldenRepository, Commit = addiwGoldenCommit, Path = addiwGoldenSourcePath,
    Assembly = "CW_INT06_PinnedGoldenScalarAluOps", Type = addiwGoldenType,
    Member = "AddWordImmediate", MemberKind = "method",
    ParameterTypes = addiwGoldenParameters, ReturnType = "System.UInt64", GenericArity = 0
};
string addiwGoldenTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenCompilation.SyntaxTrees.Single());
addiwGoldenSourceIdentity = addiwGoldenSourceIdentity with
{
    SourceDigest = addiwGoldenTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        addiwGoldenMethodSymbol, addiwGoldenSourceIdentity, addiwGoldenTreeDigest)
};
HardwareBindingEntry addiwGoldenBinding = new()
{
    BindingId = "cw-int06-pinned-golden-addwordimmediate", Source = addiwGoldenSourceIdentity,
    Hardware = new HardwareBindingHardware
    {
        Kind = "combinational", SemanticId = "test-only-pinned-golden-addiw",
        ModuleName = "test_pinned_golden_addiw", ResultWidth = 64,
        Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0,
        InitiationInterval = 1
    },
    Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
};
HardwareFrontendResult addiwGoldenGeneric = Extract(addiwGoldenInputs, addiwGoldenBinding, pins);
Check(addiwGoldenGeneric.Admission.Verdict == HwAdmissionVerdict.Refused &&
      addiwGoldenGeneric.CandidateDesign is null &&
      addiwGoldenGeneric.Admission.Diagnostics.Any(d => d.Code == "HWR0603"),
    "Generic frontend must refuse pinned Golden source with unrelated compilation errors");
Assembly addiwGoldenAssembly = Assembly.Load(addiwGoldenPeBytes);
Check(addiwGoldenAssembly.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72"),
    "Pinned AddWordImmediate PE MVID changed");
MethodInfo addiwGoldenMethod = addiwGoldenAssembly.GetType(
        "YAKSys_Hybrid_CPU.Core.ScalarAluOps", true)!.GetMethod("AddWordImmediate",
        BindingFlags.NonPublic | BindingFlags.Static)!;
Check(addiwGoldenMethod.MetadataToken == 0x06001833 &&
      addiwGoldenMethod.ReturnType == typeof(ulong) &&
      addiwGoldenMethod.GetParameters().Select(p => p.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(long)]),
    "Pinned AddWordImmediate PE MethodDef signature changed");
Func<ulong, long, ulong> addiwGoldenDelegate =
    addiwGoldenMethod.CreateDelegate<Func<ulong, long, ulong>>();
int addiwGoldenVectorCount = 0;
foreach (string vectorLine in File.ReadLines(addiwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3, $"Malformed pinned AddWordImmediate vector at {addiwGoldenVectorCount}");
    ulong actualPe = addiwGoldenDelegate(row[0], unchecked((long)row[1]));
    Check(actualPe == row[2],
        $"Pinned Golden PE/vector oracle mismatch at vector {addiwGoldenVectorCount}");
    addiwGoldenVectorCount++;
}
Check(addiwGoldenVectorCount == 8292,
    $"Expected 8292 pinned AddWordImmediate vectors, found {addiwGoldenVectorCount}");
// Diagnostic experiment: bind the same exact source bytes against the exact
// pinned oracle PE to see whether its unrelated Processor.CPU_Core symbols can
// be resolved without a synthetic stub. This is an explicit-file compile
// context, not a reconstruction of the original Csc/MSBuild closure.
string systemRuntimeReferencePath = System.IO.Path.Combine(
    System.IO.Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll");
byte[] systemRuntimeReferenceBytes = File.ReadAllBytes(systemRuntimeReferencePath);
string systemRuntimeReferenceSha256 = Sha(systemRuntimeReferenceBytes);
var addiwGoldenPeContextInputs = new PinnedRoslynCandidateInputs(addiwGoldenSourcePath,
    "CW_INT06_PinnedGoldenScalarAluOps",
    [(addiwGoldenSourcePath, addiwGoldenSource, Sha(addiwGoldenSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation addiwGoldenPeContextCompilation = CompilePinned(addiwGoldenPeContextInputs);
Diagnostic[] addiwGoldenPeContextErrors = addiwGoldenPeContextCompilation.GetDiagnostics()
    .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
HardwareFrontendResult addiwGoldenPeContextCandidate = Extract(addiwGoldenPeContextInputs,
    addiwGoldenBinding, pins);
int addiwGoldenPeContextVectors = 0;
int addiwGoldenPeContextMutationVector = -1;
string? addiwGoldenPeContextDesignSha256 = null;
if (addiwGoldenPeContextCandidate.Admission.Verdict == HwAdmissionVerdict.Admitted &&
    addiwGoldenPeContextCandidate.CandidateDesign is HwDesign addiwGoldenPeContextDesign)
{
    Check(addiwGoldenPeContextErrors.Length == 0,
        "Generic candidate admitted despite errors in the explicit pinned-PE compile context");
    Check(new FailClosedHardwareIrValidator().Validate(addiwGoldenPeContextDesign).Accepted,
        "Generic candidate from explicit pinned-PE context failed HWIR validation");
    addiwGoldenPeContextDesignSha256 = new CanonicalHwirSerializer()
        .ComputeSha256(addiwGoldenPeContextDesign);
    foreach (string vectorLine in File.ReadLines(addiwVectorPath))
    {
        ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => Convert.ToUInt64(value, 16)).ToArray();
        Check((ulong)Evaluate(addiwGoldenPeContextDesign, row[0], unchecked((long)row[1])) == row[2],
            $"Exact-source generic candidate with pinned-PE context diverged at vector {addiwGoldenPeContextVectors}");
        addiwGoldenPeContextVectors++;
    }
    Check(addiwGoldenPeContextVectors == addiwGoldenVectorCount,
        "Generic pinned-PE context did not consume the complete independent vector set");
    HwModule genericAddiwModule = addiwGoldenPeContextDesign.Modules.Single();
    HwOperationNode genericAddOperation = genericAddiwModule.Nodes.OfType<HwOperationNode>()
        .FirstOrDefault(operation => operation.Opcode == "add") ??
        throw new InvalidOperationException("Generic AddWordImmediate candidate has no add operation to mutate.");
    HwDesign mutatedGenericAddiw = addiwGoldenPeContextDesign with
    {
        Modules = [genericAddiwModule with
        {
            Nodes = genericAddiwModule.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == genericAddOperation.Id ? operation with { Opcode = "xor" } : node).ToArray()
        }]
    };
    Check(new FailClosedHardwareIrValidator().Validate(mutatedGenericAddiw).Accepted,
        "Generic AddWordImmediate xor mutation must remain structurally valid for the independent oracle check");
    int mutatedVectorIndex = 0;
    foreach (string vectorLine in File.ReadLines(addiwVectorPath))
    {
        ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => Convert.ToUInt64(value, 16)).ToArray();
        if ((ulong)Evaluate(mutatedGenericAddiw, row[0], unchecked((long)row[1])) != row[2])
        {
            addiwGoldenPeContextMutationVector = mutatedVectorIndex;
            break;
        }
        mutatedVectorIndex++;
    }
    Check(addiwGoldenPeContextMutationVector >= 0,
        "Independent pinned PE vectors did not detect the generic AddWordImmediate operation mutation");
}
else
{
    Check(addiwGoldenPeContextCandidate.CandidateDesign is null,
        "Explicit pinned-PE compile context refusal leaked a candidate design");
}
string addiwGoldenPeContextErrorSample = string.Join(" | ", addiwGoldenPeContextErrors.Take(3)
    .Select(diagnostic => diagnostic.Id + ":" + diagnostic.GetMessage()));
Console.WriteLine($"A10 pinned Golden AddWordImmediate: exact-source-only=REFUSED (HWR0603); exact source + pinned PE metadata context={(addiwGoldenPeContextCandidate.Admission.Verdict == HwAdmissionVerdict.Admitted ? "ADMITTED" : "REFUSED")} ({addiwGoldenPeContextErrors.Length} compiler errors, {addiwGoldenPeContextVectors}/{addiwGoldenVectorCount} independent PE vectors, candidate design SHA-256={addiwGoldenPeContextDesignSha256 ?? "NotProduced"}, System.Runtime ref SHA-256={systemRuntimeReferenceSha256}, System.Private.CoreLib ref SHA-256={coreLibraryReferenceSha256}, xor mutation mismatch vector={addiwGoldenPeContextMutationVector}); first diagnostics={addiwGoldenPeContextErrorSample}; actual PE MethodDef 0x06001833 matches all {addiwGoldenVectorCount}/{addiwGoldenVectorCount}; original Csc closure parity=NotEstablished.");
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

// A10 probe: generic lowering of the exact AddWordImmediate expression shape
// admitted by ScalarWordDispatchEvidence. This is a test-only source fixture;
// GoldenAddWordCandidateCompiler parity is deliberately not claimed here.
const string addWordImmediateProbeSource = """
    namespace GoldenShape
    {
        public static class Words
        {
            public static ulong SignExtendWord(uint word) => unchecked((ulong)(long)(int)word);
            public static ulong AddWordImmediate(ulong op1, long signedImmediate)
            {
                uint sum = unchecked((uint)op1 + (uint)signedImmediate);
                return SignExtendWord(sum);
            }
        }
    }
    """;
byte[] addWordImmediateProbeBytes = Encoding.UTF8.GetBytes(addWordImmediateProbeSource);
var addWordImmediateProbeInputs = new PinnedRoslynCandidateInputs(
    "owned/AddWordImmediateProbe.cs", "CW_INT06_AddWordImmediateProbe",
    addWordImmediateProbeBytes, coreBytes);
HardwareBindingEntry addWordImmediateProbeBinding = Binding(addWordImmediateProbeInputs,
    "AddWordImmediate", ["System.UInt64", "System.Int64"], "System.UInt64", 64);
HardwareFrontendResult addWordImmediateProbe = Extract(addWordImmediateProbeInputs,
    addWordImmediateProbeBinding, pins);
Check(addWordImmediateProbe.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      addWordImmediateProbe.CandidateDesign is not null,
    "Generic AddWordImmediate source-shape probe outcome changed: " +
    string.Join("; ", addWordImmediateProbe.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult addWordImmediateProbeValidation =
    new FailClosedHardwareIrValidator().Validate(addWordImmediateProbe.CandidateDesign!);
Check(addWordImmediateProbeValidation.Accepted && addWordImmediateProbeValidation.Validated is not null,
    "Generic AddWordImmediate source-shape probe failed HWIR validation");
Func<ulong, long, ulong> addWordImmediateProbeReference = (op1, signedImmediate) =>
    unchecked((ulong)(long)(int)unchecked((uint)op1 + (uint)signedImmediate));
ulong[] addWordImmediateProbeWords = [0UL, 1UL, 0x7fff_ffffUL, 0x8000_0000UL,
    0xffff_ffffUL, 0x1_0000_0000UL, ulong.MaxValue];
long[] addWordImmediateProbeImmediates = [long.MinValue, int.MinValue, -1, 0, 1,
    int.MaxValue, (long)uint.MaxValue, long.MaxValue];
int addWordImmediateProbeVectors = 0;
foreach (ulong op1 in addWordImmediateProbeWords)
foreach (long immediate in addWordImmediateProbeImmediates)
{
    Check((ulong)Evaluate(addWordImmediateProbe.CandidateDesign!, op1, immediate) ==
          addWordImmediateProbeReference(op1, immediate),
        $"Generic AddWordImmediate source-shape differential failed op1=0x{op1:x16}, immediate={immediate}");
    addWordImmediateProbeVectors++;
}
Console.WriteLine($"A10 generic AddWordImmediate source-shape probe: ADMITTED; validated; {addWordImmediateProbeVectors}/{addWordImmediateProbeVectors} edge vectors PASS; Golden specialized parity=NotRun (its fixture exercises GoldenAddWordCandidateCompiler, not this generic frontend).");

var extraSpecs = new (string Name, string[] Parameters, string ReturnType, int Width, string Sign)[]
{
    ("ShiftLeft32", ["System.UInt32", "System.Int32"], "System.UInt32", 32, "unsigned"),
    ("ShiftSigned32", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("LogicalShiftRight32", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("ShiftLeftUnsigned64", ["System.UInt64", "System.Int32"], "System.UInt64", 64, "unsigned"),
    ("ShiftUnsigned64", ["System.UInt64", "System.Int32"], "System.UInt64", 64, "unsigned"),
    ("ShiftSigned64", ["System.Int64", "System.Int32"], "System.Int64", 64, "signed"),
    ("LogicalShiftRight64", ["System.Int64", "System.Int32"], "System.Int64", 64, "signed"),
    ("ConfiguredFlags", ["System.UInt32"], "System.UInt32", 32, "unsigned"),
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
    ("PositiveInt32", ["System.Int32"], "System.Int32", 32, "signed"),
    ("PositiveUInt64", ["System.UInt64"], "System.UInt64", 64, "unsigned"),
    ("AtMostUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("AtMostSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("NotEqual", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("MinSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("MaxUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("AtLeastUnsigned", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("AtLeastSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("MaxSigned", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"),
    ("SignedLessThanUnsigned", ["System.Int32", "System.UInt32"], "System.Boolean", 1, "unsigned"),
    ("UnsignedLessThanSigned", ["System.UInt32", "System.Int32"], "System.Boolean", 1, "unsigned"),
    ("SelectByBitwiseConditions", ["System.UInt32", "System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("SelectByShortCircuitConditions", ["System.UInt32", "System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("MinChar", ["System.Char", "System.Char"], "System.Char", 16, "unsigned"),
    ("AddChars", ["System.Char", "System.Char"], "System.Int32", 32, "signed"),
    ("WrapByte", ["System.Int32"], "System.Byte", 8, "unsigned"),
    ("GetLow", ["System.Int32"], "System.Byte", 8, "unsigned"),
    ("GetLowU16", ["System.UInt16"], "System.Byte", 8, "unsigned"),
    ("ExtractLowOctet", ["System.UInt16"], "System.Byte", 8, "unsigned"),
    ("JoinOctets", ["System.Byte", "System.Byte"], "System.UInt16", 16, "unsigned")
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
// Test-only projection of the byte return-value arithmetic from captured
// Utils.Increment. It deliberately omits the captured method's Flags effects.
const string incrementProjectionSource = """
    using System;
    namespace GoldenShape
    {
        public sealed class Registers { public Flags Flags { get; } = new(); }
        public sealed class Flags
        {
            public void CalcZeroFlag(ushort value) { }
            public void CalcSignFlag(ushort value) { }
            public void CalcParityFlag(byte value) { }
            public void CalcAuxCarryFlag(byte value, byte mask) { }
        }
        public static class Words
        {
            public static byte IncrementLowProjection(byte a)
            {
                UInt16 result = (UInt16)(a + 1);
                return (byte)(result & 0xff);
            }
            public static byte Increment(byte a, Registers state)
            {
                UInt16 result = (UInt16)(a + 1);
                state.Flags.CalcZeroFlag(result);
                state.Flags.CalcSignFlag(result);
                byte bRes = (byte)(result & 0xff);
                state.Flags.CalcParityFlag(bRes);
                state.Flags.CalcAuxCarryFlag(bRes, 0x0F);
                return bRes;
            }
            public static byte DecrementLowProjection(byte a)
            {
                return (byte)((a - 1) & 0xff);
            }
            public static byte Decrement(byte a, Registers state)
            {
                byte result = (byte)((a - 1) & 0xff);
                state.Flags.CalcZeroFlag(result);
                state.Flags.CalcSignFlag(result);
                state.Flags.CalcParityFlag(result);
                return result;
            }
        }
    }
    """;
var incrementProjectionInputs = new PinnedRoslynCandidateInputs(Path,
    AssemblyName + "_IncrementProjection", Encoding.UTF8.GetBytes(incrementProjectionSource), coreBytes);
HardwareFrontendResult incrementProjection = Extract(incrementProjectionInputs,
    Binding(incrementProjectionInputs, "IncrementLowProjection", ["System.Byte"], "System.Byte", 8), pins);
Check(incrementProjection.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      incrementProjection.CandidateDesign is not null,
    "Test-only Increment return-value projection must remain admitted: " +
    string.Join("; ", incrementProjection.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult incrementProjectionValidation = new FailClosedHardwareIrValidator()
    .Validate(incrementProjection.CandidateDesign!);
Check(incrementProjectionValidation.Accepted,
    "Test-only Increment return-value projection failed HWIR validation.");
for (int value = 0; value <= byte.MaxValue; value++)
{
    byte expected = value == byte.MaxValue ? (byte)0 : (byte)(value + 1);
    byte actual = (byte)Evaluate(incrementProjection.CandidateDesign!, new BigInteger(value));
    Check(actual == expected,
        $"Test-only Increment projection differs from independent wrap oracle at 0x{value:x2}.");
}

string incrementMaskMutantSource = incrementProjectionSource.Replace(
    "return (byte)(result & 0xff);", "return (byte)(result & 0x7f);", StringComparison.Ordinal);
var incrementMaskMutantInputs = new PinnedRoslynCandidateInputs(Path,
    AssemblyName + "_IncrementMaskMutant", Encoding.UTF8.GetBytes(incrementMaskMutantSource), coreBytes);
HardwareFrontendResult incrementMaskMutant = Extract(incrementMaskMutantInputs,
    Binding(incrementMaskMutantInputs, "IncrementLowProjection", ["System.Byte"], "System.Byte", 8), pins);
Check(incrementMaskMutant.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      incrementMaskMutant.CandidateDesign is not null,
    "The bounded mask mutant should lower so the independent vector oracle can detect it.");
int firstIncrementMaskMismatch = -1;
for (int value = 0; value <= byte.MaxValue; value++)
{
    byte expected = value == byte.MaxValue ? (byte)0 : (byte)(value + 1);
    byte actual = (byte)Evaluate(incrementMaskMutant.CandidateDesign!, new BigInteger(value));
    if (actual != expected)
    {
        firstIncrementMaskMismatch = value;
        break;
    }
}
Check(firstIncrementMaskMismatch == 0x7f,
    $"The 0x7f mask mutant must first fail at 0x7f, got 0x{firstIncrementMaskMismatch:x2}.");

var decrementProjectionInputs = new PinnedRoslynCandidateInputs(Path,
    AssemblyName + "_DecrementProjection", Encoding.UTF8.GetBytes(incrementProjectionSource), coreBytes);
HardwareFrontendResult decrementProjection = Extract(decrementProjectionInputs,
    Binding(decrementProjectionInputs, "DecrementLowProjection", ["System.Byte"], "System.Byte", 8), pins);
Check(decrementProjection.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      decrementProjection.CandidateDesign is not null,
    "Test-only Decrement return-value projection must remain admitted: " +
    string.Join("; ", decrementProjection.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult decrementProjectionValidation = new FailClosedHardwareIrValidator()
    .Validate(decrementProjection.CandidateDesign!);
Check(decrementProjectionValidation.Accepted,
    "Test-only Decrement return-value projection failed HWIR validation.");
for (int value = 0; value <= byte.MaxValue; value++)
{
    byte expected = value == 0 ? byte.MaxValue : (byte)(value - 1);
    byte actual = (byte)Evaluate(decrementProjection.CandidateDesign!, new BigInteger(value));
    Check(actual == expected,
        $"Test-only Decrement projection differs from independent wrap oracle at 0x{value:x2}.");
}

string decrementMaskMutantSource = incrementProjectionSource.Replace(
    "return (byte)((a - 1) & 0xff);", "return (byte)((a - 1) & 0x7f);", StringComparison.Ordinal);
var decrementMaskMutantInputs = new PinnedRoslynCandidateInputs(Path,
    AssemblyName + "_DecrementMaskMutant", Encoding.UTF8.GetBytes(decrementMaskMutantSource), coreBytes);
HardwareFrontendResult decrementMaskMutant = Extract(decrementMaskMutantInputs,
    Binding(decrementMaskMutantInputs, "DecrementLowProjection", ["System.Byte"], "System.Byte", 8), pins);
Check(decrementMaskMutant.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      decrementMaskMutant.CandidateDesign is not null,
    "The bounded Decrement mask mutant should lower so the independent vector oracle can detect it.");
int firstDecrementMaskMismatch = -1;
for (int value = 0; value <= byte.MaxValue; value++)
{
    byte expected = value == 0 ? byte.MaxValue : (byte)(value - 1);
    byte actual = (byte)Evaluate(decrementMaskMutant.CandidateDesign!, new BigInteger(value));
    if (actual != expected)
    {
        firstDecrementMaskMismatch = value;
        break;
    }
}
Check(firstDecrementMaskMismatch == 0x00,
    $"The Decrement 0x7f mask mutant must first fail at 0x00, got 0x{firstDecrementMaskMismatch:x2}.");

HardwareFrontendResult incrementEffectRefusal = Refuses("Increment", incrementProjectionSource,
    ["System.Byte", "GoldenShape.Registers"], "System.Byte", 8);
Check(incrementEffectRefusal.Admission.Diagnostics.Any(d => d.Code == "HWR0400") &&
      incrementEffectRefusal.CandidateDesign is null,
    "Captured Increment(byte, Registers) must keep refusing the non-scalar state/effect boundary with HWR0400.");
HardwareFrontendResult decrementEffectRefusal = Refuses("Decrement", incrementProjectionSource,
    ["System.Byte", "GoldenShape.Registers"], "System.Byte", 8);
Check(decrementEffectRefusal.Admission.Diagnostics.Any(d => d.Code == "HWR0400") &&
      decrementEffectRefusal.CandidateDesign is null,
    "Captured Decrement(byte, Registers) must keep refusing the non-scalar state/effect boundary with HWR0400.");
Console.WriteLine("INCREMENT projection: 256/256 PASS; 0x7f mask mutant first mismatch=0x7f; stateful Registers method HWR0400 REFUSED");
Console.WriteLine("DECREMENT projection: 256/256 PASS; 0x7f mask mutant first mismatch=0x00; stateful Registers method HWR0400 REFUSED");

Refuses("CheckedByte", Original, ["System.Int32"], "System.Byte", 8);
HardwareFrontendResult checkedGetLow = Refuses("CheckedGetLow", Original.Replace(
    "public static byte GetLow(int value) => unchecked((byte)(value & 0xff));",
    "public static byte CheckedGetLow(int value) => checked((byte)(value & 0xff));",
    StringComparison.Ordinal), ["System.Int32"], "System.Byte", 8);
Check(checkedGetLow.Admission.Diagnostics.Any(x => x.Code == "HWR0404"),
    "Checked GetLow conversion must fail with the explicit checked-conversion refusal HWR0404.");
HardwareFrontendResult checkedGetLowU16 = Refuses("CheckedGetLowU16", Original,
    ["System.UInt16"], "System.Byte", 8);
Check(checkedGetLowU16.Admission.Diagnostics.Any(x => x.Code == "HWR0404"),
    "Checked UInt16-to-Byte narrowing must fail with HWR0404 even when paired with a low-byte mask.");
Refuses("CheckedJoinOctets", Original, ["System.Byte", "System.Byte"], "System.UInt16", 16);
Refuses("MutableMask", "namespace GoldenShape { public static class Words { " +
    "private static uint Mask = 0xff00f00fu; public static uint MutableMask(uint value) => value & Mask; } }",
    ["System.UInt32"], "System.UInt32", 32);
Refuses("ReadOnlyMask", "namespace GoldenShape { public static class Words { " +
    "private static readonly uint Mask = 0xff00f00fu; public static uint ReadOnlyMask(uint value) => value & Mask; } }",
    ["System.UInt32"], "System.UInt32", 32);
const string parityLookupSource = "namespace GoldenShape { public static class Words { " +
    "private static byte[] ParityTable = new byte[256]; " +
    "public static bool GetParity(byte val) { return 1 == ParityTable[val]; } " +
    "public static bool IsZero(byte val) => val == 0; } }";
var parityLookupInputs = new PinnedRoslynCandidateInputs(Path,
    AssemblyName + "_ParityLookup", Encoding.UTF8.GetBytes(parityLookupSource), coreBytes);
HardwareFrontendResult parityLookupPositive = Extract(parityLookupInputs,
    Binding(parityLookupInputs, "IsZero", ["System.Byte"], "System.Boolean", 1), pins);
Check(parityLookupPositive.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      parityLookupPositive.CandidateDesign is not null,
    "A pure scalar bool(byte) control in the same pinned fixture must remain admitted.");
HardwareFrontendResult parityLookupRefusal = Refuses("GetParity", parityLookupSource,
    ["System.Byte"], "System.Boolean", 1);
Check(parityLookupRefusal.Admission.Diagnostics.Any(x => x.Code == "HWR0407" &&
      x.Message.Contains("ArrayElementReference", StringComparison.Ordinal)),
    "A GetParity-shaped C# array element read must refuse specifically with HWR0407.");
Refuses("ExternalReadOnly", "namespace GoldenShape { public static class Words { " +
    "public static int ExternalReadOnly(int value) => System.BitConverter.IsLittleEndian ? value : 0; } }",
    ["System.Int32"], "System.Int32", 32);
Refuses("NonScalarLocalConstant", "namespace GoldenShape { public static class Words { " +
    "public static int NonScalarLocalConstant(int value) { const double scale = 1.5; return value; } } }",
    ["System.Int32"], "System.Int32", 32);
byte[] frameworkConstantSource = Encoding.UTF8.GetBytes("""
    namespace GoldenShape { public static class Words {
        public static sbyte SwapFrameworkBounds(sbyte value) => value switch {
            sbyte.MinValue => sbyte.MaxValue,
            sbyte.MaxValue => sbyte.MinValue,
            _ => value
        };
    } }
    """);
PinnedRoslynCandidateInputs frameworkConstantInputs = new(Path,
    AssemblyName + "_FrameworkConstants", frameworkConstantSource, coreBytes);
HardwareFrontendResult frameworkConstantResult = Extract(frameworkConstantInputs,
    Binding(frameworkConstantInputs, "SwapFrameworkBounds", ["System.SByte"], "System.SByte", 8, "signed"), pins);
Check(frameworkConstantResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      frameworkConstantResult.CandidateDesign is not null &&
      frameworkConstantResult.CandidateDesign.Modules.Single().Nodes.OfType<HwConstantNode>()
          .Any(node => node.Type.Width == 8 && node.Type.Signedness == HwSignedness.Signed &&
              node.BitPattern == "10000000") &&
      frameworkConstantResult.CandidateDesign.Modules.Single().Nodes.OfType<HwConstantNode>()
          .Any(node => node.Type.Width == 8 && node.Type.Signedness == HwSignedness.Signed &&
              node.BitPattern == "01111111"),
    "Pinned metadata-owned sbyte.MinValue/MaxValue constants must lower to exact signed 8-bit HWIR constants: " +
    string.Join(" | ", frameworkConstantResult.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation frameworkConstantReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_FrameworkConstantsReference",
    [CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(frameworkConstantSource), path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream frameworkConstantReferencePe = new();
var frameworkConstantReferenceEmit = frameworkConstantReferenceCompilation.Emit(frameworkConstantReferencePe);
Check(frameworkConstantReferenceEmit.Success,
    "Independent framework-constant C# reference failed to compile: " +
    string.Join("; ", frameworkConstantReferenceEmit.Diagnostics));
Assembly frameworkConstantReference = Assembly.Load(frameworkConstantReferencePe.ToArray());
MethodInfo frameworkConstantReferenceMethod = frameworkConstantReference.GetType("GoldenShape.Words")!
    .GetMethod("SwapFrameworkBounds", BindingFlags.Public | BindingFlags.Static)!;
foreach (sbyte value in new[] { sbyte.MinValue, -1, 0, 1, sbyte.MaxValue })
{
    sbyte expected = (sbyte)frameworkConstantReferenceMethod.Invoke(null, [value])!;
    Check(Evaluate(frameworkConstantResult.CandidateDesign!, value) == (byte)expected,
        "Metadata constant switch must match independent C# execution at sbyte input " + value + ".");
}
byte[] localConstantSource = Encoding.UTF8.GetBytes("""
    namespace GoldenShape { public static class Words {
        public static sbyte ReturnLocalConstant() {
            const sbyte Upper = sbyte.MaxValue;
            return Upper;
        }
    } }
    """);
PinnedRoslynCandidateInputs localConstantInputs = new(Path,
    AssemblyName + "_LocalConstants", localConstantSource, coreBytes);
HardwareFrontendResult localConstantResult = Extract(localConstantInputs,
    Binding(localConstantInputs, "ReturnLocalConstant", [], "System.SByte", 8, "signed"), pins);
Check(localConstantResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      localConstantResult.CandidateDesign is not null &&
      localConstantResult.CandidateDesign.Modules.Single().Nodes.OfType<HwConstantNode>()
          .Any(node => node.Type.Width == 8 && node.Type.Signedness == HwSignedness.Signed &&
              node.BitPattern == "01111111"),
    "Scalar local const must substitute its typed sbyte initializer into HWIR: " +
    string.Join(" | ", localConstantResult.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation localConstantReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_LocalConstantsReference",
    [CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(localConstantSource), path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream localConstantReferencePe = new();
var localConstantReferenceEmit = localConstantReferenceCompilation.Emit(localConstantReferencePe);
Check(localConstantReferenceEmit.Success,
    "Independent local-constant C# reference failed to compile: " +
    string.Join("; ", localConstantReferenceEmit.Diagnostics));
Assembly localConstantReference = Assembly.Load(localConstantReferencePe.ToArray());
MethodInfo localConstantReferenceMethod = localConstantReference.GetType("GoldenShape.Words")!
    .GetMethod("ReturnLocalConstant", BindingFlags.Public | BindingFlags.Static)!;
sbyte localConstantExpected = (sbyte)localConstantReferenceMethod.Invoke(null, [])!;
Check(Evaluate(localConstantResult.CandidateDesign!) == (byte)localConstantExpected,
    "Scalar local const lowering differs from independent C# execution.");
byte[] threeLevelIfSource = Encoding.UTF8.GetBytes("""
    namespace GoldenShape { public static class Words {
        public static int SelectThreeLevel(int a, int b, int c, uint selector) {
            if (a < b) {
                if (selector == 0u) {
                    if (b < c) return a;
                    else return b;
                }
                else return c;
            }
            else {
                if (selector != 0u) {
                    if (a < c) return c;
                    else return a;
                }
                else return b;
            }
        }
    } }
    """);
PinnedRoslynCandidateInputs threeLevelIfInputs = new(Path,
    AssemblyName + "_ThreeLevelIf", threeLevelIfSource, coreBytes);
byte[] assignedMergeSource = Encoding.UTF8.GetBytes("""
    namespace GoldenShape { public static class Words {
        public static byte MergeAssignedBranch(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = unchecked((byte)(left + right));
            else merged = unchecked((byte)(left - right));
            return merged;
        }
        public static byte MergeDifferentLocals(sbyte condition, byte left, byte right) {
            byte a = left; byte b = right;
            if (condition < 0) a = left; else b = right;
            return a;
        }
        public static byte MergeWithEffect(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = left; else merged = right;
            return SideEffect(merged);
        }
        public static byte MergeChecked(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = checked((byte)(left + right)); else merged = right;
            return merged;
        }
        public static byte MergeInitializedLocal(sbyte condition, byte left, byte right) {
            byte merged = left;
            if (condition < 0) merged = unchecked((byte)(left + right)); else merged = right;
            return merged;
        }
        public static byte MergeWithPostProcessing(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = left; else merged = right;
            return unchecked((byte)(merged + 1));
        }
        public static byte MergeWithExtraArmStatement(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) { merged = left; merged = right; } else merged = right;
            return merged;
        }
        private static byte sideEffectState;
        private static byte SideEffect(byte value) { sideEffectState++; return value; }
    } }
    """);
PinnedRoslynCandidateInputs assignedMergeInputs = new(Path, AssemblyName + "_AssignedMerge", assignedMergeSource, coreBytes);
HardwareFrontendResult assignedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeAssignedBranch", ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(assignedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted && assignedMerge.CandidateDesign is not null,
    "Single assigned scalar branch merge is admitted: " + string.Join(" | ", assignedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign assignedMergeSwappedArms = assignedMerge.CandidateDesign! with
{
    Modules = assignedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
CSharpCompilation assignedMergeReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_AssignedMergeReference",
    [CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(assignedMergeSource), path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream assignedMergePe = new();
Check(assignedMergeReferenceCompilation.Emit(assignedMergePe).Success, "Independent branch-merge C# reference compiles.");
Assembly assignedMergeAssembly = Assembly.Load(assignedMergePe.ToArray());
Func<sbyte, byte, byte, byte> assignedMergeMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeAssignedBranch")!
        .CreateDelegate<Func<sbyte, byte, byte, byte>>();
int[] branchMergeConditions = [sbyte.MinValue, -1, 0, 1, sbyte.MaxValue];
int[] branchMergeBoundaries = [0, 1, 2, 0x7f, 0x80, 0xfe, 0xff];
foreach (int c in branchMergeConditions)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = assignedMergeMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(assignedMerge.CandidateDesign!, c, a, b);
    Check(actual == expected, "Assigned branch-merge differs from independent C# reference.");
}
for (int c = sbyte.MinValue; c <= sbyte.MaxValue; c++)
foreach (int a in branchMergeBoundaries)
foreach (int b in branchMergeBoundaries)
{
    byte expected = assignedMergeMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(assignedMerge.CandidateDesign!, c, a, b);
    Check(actual == expected, "Assigned branch-merge differs at selector/data boundary from independent C# reference.");
}
Check(Evaluate(assignedMergeSwappedArms, sbyte.MinValue, 1, 2) !=
      assignedMergeMethod(sbyte.MinValue, 1, 2),
    "Independent C# oracle detects a swapped branch-merge mux edge.");
Console.WriteLine("ASSIGNED BRANCH MERGE: 340224 boundary/exhaustive vectors PASS; swapped-mux mutation detected; unsupported shapes refused");
HardwareFrontendResult differentLocals = Refuses("MergeDifferentLocals", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
HardwareFrontendResult effectMerge = Refuses("MergeWithEffect", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
HardwareFrontendResult checkedMerge = Refuses("MergeChecked", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeInitializedLocal", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeWithPostProcessing", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeWithExtraArmStatement", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);

HardwareFrontendResult threeLevelIfResult = Extract(threeLevelIfInputs,
    Binding(threeLevelIfInputs, "SelectThreeLevel",
        ["System.Int32", "System.Int32", "System.Int32", "System.UInt32"],
        "System.Int32", 32, "signed"), pins);
Check(threeLevelIfResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      threeLevelIfResult.CandidateDesign is not null,
    "A pure three-level direct if/else scalar-return tree must be admitted: " +
    string.Join(" | ", threeLevelIfResult.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation threeLevelIfReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_ThreeLevelIfReference",
    [CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(threeLevelIfSource), path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream threeLevelIfReferencePe = new();
var threeLevelIfReferenceEmit = threeLevelIfReferenceCompilation.Emit(threeLevelIfReferencePe);
Check(threeLevelIfReferenceEmit.Success,
    "Independent three-level if/else C# reference failed to compile: " +
    string.Join(" | ", threeLevelIfReferenceEmit.Diagnostics));
Assembly threeLevelIfReference = Assembly.Load(threeLevelIfReferencePe.ToArray());
MethodInfo threeLevelIfReferenceMethod = threeLevelIfReference.GetType("GoldenShape.Words")!
    .GetMethod("SelectThreeLevel", BindingFlags.Public | BindingFlags.Static)!;
int[] threeLevelIfEdges = [int.MinValue, -1, 0, 1, int.MaxValue];
uint[] threeLevelSelectorEdges = [0u, 1u, 0x7fffffffu, 0x80000000u, uint.MaxValue];
foreach (int a in threeLevelIfEdges)
foreach (int b in threeLevelIfEdges)
foreach (int c in threeLevelIfEdges)
foreach (uint selector in threeLevelSelectorEdges)
{
    int expected = (int)threeLevelIfReferenceMethod.Invoke(null, [a, b, c, selector])!;
    int actual = ToSigned32(Evaluate(threeLevelIfResult.CandidateDesign!, a, b, c, selector));
    Check(actual == expected,
        $"Three-level if/else HWIR differs from independent C# on boundary input ({a},{b},{c},{selector}).");
}
Random threeLevelRandom = new(0x43C17);
for (int sample = 0; sample < 256; sample++)
{
    int a = unchecked((int)(uint)threeLevelRandom.NextInt64(0, 1L << 32));
    int b = unchecked((int)(uint)threeLevelRandom.NextInt64(0, 1L << 32));
    int c = unchecked((int)(uint)threeLevelRandom.NextInt64(0, 1L << 32));
    uint selector = (uint)threeLevelRandom.NextInt64(0, 1L << 32);
    int expected = (int)threeLevelIfReferenceMethod.Invoke(null, [a, b, c, selector])!;
    int actual = ToSigned32(Evaluate(threeLevelIfResult.CandidateDesign!, a, b, c, selector));
    Check(actual == expected,
        $"Three-level if/else HWIR differs from independent C# on random input ({a},{b},{c},{selector}).");
}
string EmitIfTree(int depth, int leaf)
{
    if (depth == 4) return leaf % 2 == 0 ? "return a;" : "return b;";
    return $"if (p{depth}) {{ {EmitIfTree(depth + 1, leaf * 2)} }} " +
        $"else {{ {EmitIfTree(depth + 1, leaf * 2 + 1)} }}";
}
string fourLevelIfSourceText = "namespace GoldenShape { public static class Words { " +
    "public static int SelectFourLevel(int a, int b, bool p0, bool p1, bool p2, bool p3) { " +
    EmitIfTree(0, 0) + " } } }";
byte[] fourLevelIfSource = Encoding.UTF8.GetBytes(fourLevelIfSourceText);
PinnedRoslynCandidateInputs fourLevelIfInputs = new(Path,
    AssemblyName + "_FourLevelIf", fourLevelIfSource, coreBytes);
HardwareBindingEntry fourLevelIfBinding = Binding(fourLevelIfInputs, "SelectFourLevel",
    ["System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean"],
    "System.Int32", 32, "signed");
HardwareFrontendResult fourLevelIfResult = Extract(fourLevelIfInputs, fourLevelIfBinding, pins);
Check(fourLevelIfResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      fourLevelIfResult.CandidateDesign is not null,
    "A full four-level direct if/else return tree (15 tests, 16 leaves) must be admitted: " +
    string.Join(" | ", fourLevelIfResult.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation fourLevelIfReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_FourLevelIfReference",
    [CSharpSyntaxTree.ParseText(fourLevelIfSourceText, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream fourLevelIfReferencePe = new();
var fourLevelIfReferenceEmit = fourLevelIfReferenceCompilation.Emit(fourLevelIfReferencePe);
Check(fourLevelIfReferenceEmit.Success,
    "Independent four-level if/else C# reference failed to compile: " +
    string.Join(" | ", fourLevelIfReferenceEmit.Diagnostics));
Assembly fourLevelIfReference = Assembly.Load(fourLevelIfReferencePe.ToArray());
MethodInfo fourLevelIfReferenceMethod = fourLevelIfReference.GetType("GoldenShape.Words")!
    .GetMethod("SelectFourLevel", BindingFlags.Public | BindingFlags.Static)!;
int[] fourLevelEdges = [int.MinValue, -1, 0, 1, int.MaxValue];
for (int aIndex = 0; aIndex < fourLevelEdges.Length; aIndex++)
for (int bIndex = 0; bIndex < fourLevelEdges.Length; bIndex++)
for (int selectors = 0; selectors < 16; selectors++)
{
    int a = fourLevelEdges[aIndex], b = fourLevelEdges[bIndex];
    bool p0 = (selectors & 1) != 0, p1 = (selectors & 2) != 0;
    bool p2 = (selectors & 4) != 0, p3 = (selectors & 8) != 0;
    int expected = (int)fourLevelIfReferenceMethod.Invoke(null, [a, b, p0, p1, p2, p3])!;
    int actual = ToSigned32(Evaluate(fourLevelIfResult.CandidateDesign!, a, b,
        p0 ? BigInteger.One : BigInteger.Zero, p1 ? BigInteger.One : BigInteger.Zero,
        p2 ? BigInteger.One : BigInteger.Zero, p3 ? BigInteger.One : BigInteger.Zero));
    Check(actual == expected,
        $"Four-level if/else HWIR differs from independent C# at edge inputs ({a},{b},{selectors}).");
}
Random fourLevelRandom = new(0x43C174);
for (int sample = 0; sample < 256; sample++)
{
    int a = (int)fourLevelRandom.NextInt64(int.MinValue, (long)int.MaxValue + 1);
    int b = (int)fourLevelRandom.NextInt64(int.MinValue, (long)int.MaxValue + 1);
    int selectors = fourLevelRandom.Next(16);
    bool p0 = (selectors & 1) != 0, p1 = (selectors & 2) != 0;
    bool p2 = (selectors & 4) != 0, p3 = (selectors & 8) != 0;
    int expected = (int)fourLevelIfReferenceMethod.Invoke(null, [a, b, p0, p1, p2, p3])!;
    int actual = ToSigned32(Evaluate(fourLevelIfResult.CandidateDesign!, a, b,
        p0 ? BigInteger.One : BigInteger.Zero, p1 ? BigInteger.One : BigInteger.Zero,
        p2 ? BigInteger.One : BigInteger.Zero, p3 ? BigInteger.One : BigInteger.Zero));
    Check(actual == expected,
        $"Four-level if/else HWIR differs from independent C# on random input ({a},{b},{selectors}).");
}
string EmitTree(int depth, int maximumDepth, int leaf)
{
    if (depth == maximumDepth) return leaf % 2 == 0 ? "return a;" : "return b;";
    return $"if (p{depth}) {{ {EmitTree(depth + 1, maximumDepth, leaf * 2)} }} " +
        $"else {{ {EmitTree(depth + 1, maximumDepth, leaf * 2 + 1)} }}";
}
string fiveLevelIfSourceText = "namespace GoldenShape { public static class Words { " +
    "public static int SelectFiveLevel(int a, int b, bool p0, bool p1, bool p2, bool p3, bool p4) { " +
    EmitTree(0, 5, 0) + " } } }";
PinnedRoslynCandidateInputs fiveLevelIfInputs = new(Path,
    AssemblyName + "_FiveLevelIf", Encoding.UTF8.GetBytes(fiveLevelIfSourceText), coreBytes);
HardwareFrontendResult fiveLevelIfResult = Extract(fiveLevelIfInputs,
    Binding(fiveLevelIfInputs, "SelectFiveLevel",
        ["System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean"],
        "System.Int32", 32, "signed"), pins);
var fiveLevelNodes = fiveLevelIfResult.CandidateDesign?.Modules.SingleOrDefault()?.Nodes;
Check(fiveLevelIfResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      fiveLevelNodes is not null && fiveLevelNodes.Count <= 64 &&
      fiveLevelNodes.OfType<HwOperationNode>().Count(node => node.Opcode == "mux") == 31,
    "A full five-level direct if/else return tree (31 tests, 32 leaves, 31 mux operations) must be admitted within the existing 64-node budget: " +
    $"verdict={fiveLevelIfResult.Admission.Verdict}; nodes={fiveLevelNodes?.Count}; " +
    string.Join(" | ", fiveLevelIfResult.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation fiveLevelIfReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_FiveLevelIfReference",
    [CSharpSyntaxTree.ParseText(fiveLevelIfSourceText, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream fiveLevelIfReferencePe = new();
var fiveLevelIfReferenceEmit = fiveLevelIfReferenceCompilation.Emit(fiveLevelIfReferencePe);
Check(fiveLevelIfReferenceEmit.Success,
    "Independent five-level if/else C# reference failed to compile: " +
    string.Join(" | ", fiveLevelIfReferenceEmit.Diagnostics));
Assembly fiveLevelIfReference = Assembly.Load(fiveLevelIfReferencePe.ToArray());
MethodInfo fiveLevelIfReferenceMethod = fiveLevelIfReference.GetType("GoldenShape.Words")!
    .GetMethod("SelectFiveLevel", BindingFlags.Public | BindingFlags.Static)!;
int[] fiveLevelEdges = [int.MinValue, -1, 0, 1, int.MaxValue];
for (int aIndex = 0; aIndex < fiveLevelEdges.Length; aIndex++)
for (int bIndex = 0; bIndex < fiveLevelEdges.Length; bIndex++)
for (int selectors = 0; selectors < 32; selectors++)
{
    int a = fiveLevelEdges[aIndex], b = fiveLevelEdges[bIndex];
    bool p0 = (selectors & 1) != 0, p1 = (selectors & 2) != 0;
    bool p2 = (selectors & 4) != 0, p3 = (selectors & 8) != 0, p4 = (selectors & 16) != 0;
    int expected = (int)fiveLevelIfReferenceMethod.Invoke(null, [a, b, p0, p1, p2, p3, p4])!;
    int actual = ToSigned32(Evaluate(fiveLevelIfResult.CandidateDesign!, a, b,
        p0 ? BigInteger.One : BigInteger.Zero, p1 ? BigInteger.One : BigInteger.Zero,
        p2 ? BigInteger.One : BigInteger.Zero, p3 ? BigInteger.One : BigInteger.Zero,
        p4 ? BigInteger.One : BigInteger.Zero));
    Check(actual == expected,
        $"Five-level if/else HWIR differs from independent C# at edge inputs ({a},{b},{selectors}).");
}
Random fiveLevelRandom = new(0x43C175);
for (int sample = 0; sample < 256; sample++)
{
    int a = (int)fiveLevelRandom.NextInt64(int.MinValue, (long)int.MaxValue + 1);
    int b = (int)fiveLevelRandom.NextInt64(int.MinValue, (long)int.MaxValue + 1);
    int selectors = fiveLevelRandom.Next(32);
    bool p0 = (selectors & 1) != 0, p1 = (selectors & 2) != 0;
    bool p2 = (selectors & 4) != 0, p3 = (selectors & 8) != 0, p4 = (selectors & 16) != 0;
    int expected = (int)fiveLevelIfReferenceMethod.Invoke(null, [a, b, p0, p1, p2, p3, p4])!;
    int actual = ToSigned32(Evaluate(fiveLevelIfResult.CandidateDesign!, a, b,
        p0 ? BigInteger.One : BigInteger.Zero, p1 ? BigInteger.One : BigInteger.Zero,
        p2 ? BigInteger.One : BigInteger.Zero, p3 ? BigInteger.One : BigInteger.Zero,
        p4 ? BigInteger.One : BigInteger.Zero));
    Check(actual == expected,
        $"Five-level if/else HWIR differs from independent C# on random input ({a},{b},{selectors}).");
}
string sixLevelIfSourceText = "namespace GoldenShape { public static class Words { " +
    "public static int SelectSixLevel(int a, int b, bool p0, bool p1, bool p2, bool p3, bool p4, bool p5) { " +
    EmitTree(0, 6, 0) + " } } }";
PinnedRoslynCandidateInputs sixLevelIfInputs = new(Path,
    AssemblyName + "_SixLevelIf", Encoding.UTF8.GetBytes(sixLevelIfSourceText), coreBytes);
HardwareFrontendResult sixLevelIfResult = Extract(sixLevelIfInputs,
    Binding(sixLevelIfInputs, "SelectSixLevel",
        ["System.Int32", "System.Int32", "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean"],
        "System.Int32", 32, "signed"), pins);
Check(sixLevelIfResult.Admission.Verdict == HwAdmissionVerdict.Refused &&
      sixLevelIfResult.CandidateDesign is null &&
      sixLevelIfResult.Admission.Diagnostics.Any(d => d.Code == "HWR0407" &&
          d.Message.Contains("depth-five direct if/else return trees", StringComparison.Ordinal)),
    "A depth-six direct if/else return tree must fail closed with HWR0407.");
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
int[] mixedSignedEdges = [int.MinValue, -1, 0, 1, int.MaxValue];
uint[] mixedUnsignedEdges = [0u, 1u, 0x7fffffffu, 0x80000000u, uint.MaxValue];
foreach (int signedValue in mixedSignedEdges)
foreach (uint unsignedValue in mixedUnsignedEdges)
{
    Check(Evaluate(extras["SignedLessThanUnsigned"].CandidateDesign!, signedValue, unsignedValue) ==
          (signedValue < unsignedValue ? BigInteger.One : BigInteger.Zero),
        "C# int < uint promotion mismatch at signed=" + signedValue + ", unsigned=" + unsignedValue);
    Check(Evaluate(extras["UnsignedLessThanSigned"].CandidateDesign!, unsignedValue, signedValue) ==
          (unsignedValue < signedValue ? BigInteger.One : BigInteger.Zero),
        "C# uint < int promotion mismatch at unsigned=" + unsignedValue + ", signed=" + signedValue);
}
HwOperationNode[] signedUnsignedCompareNodes = extras["SignedLessThanUnsigned"].CandidateDesign!
    .Modules.Single().Nodes.OfType<HwOperationNode>().ToArray();
HwOperationNode[] unsignedSignedCompareNodes = extras["UnsignedLessThanSigned"].CandidateDesign!
    .Modules.Single().Nodes.OfType<HwOperationNode>().ToArray();
Check(signedUnsignedCompareNodes.Any(node => node.Opcode == "sext") &&
      signedUnsignedCompareNodes.Any(node => node.Opcode == "zext") &&
      signedUnsignedCompareNodes.Any(node => node.Opcode == "lt_signed") &&
      unsignedSignedCompareNodes.Any(node => node.Opcode == "sext") &&
      unsignedSignedCompareNodes.Any(node => node.Opcode == "zext") &&
      unsignedSignedCompareNodes.Any(node => node.Opcode == "lt_signed"),
    "C# int/uint relational promotion must sign-extend int, zero-extend uint and compare signed Int64 values.");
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
HwDesign octetJoin = extras["JoinOctets"].CandidateDesign!;
var joinOctetsReference = wordType.GetMethod("JoinOctets")!.CreateDelegate<Func<byte, byte, ushort>>();
for (int bits = 0; bits <= ushort.MaxValue; bits++)
{
    byte upperByte = (byte)(bits >> 8);
    byte lowerByte = (byte)(bits & byte.MaxValue);
    Check(Evaluate(octetJoin, upperByte, lowerByte) == joinOctetsReference(upperByte, lowerByte),
        "C# byte packing mismatch at " + bits);
    vectors++;
}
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
foreach (uint value in edges)
{
    Check((uint)Evaluate(extras["ConfiguredFlags"].CandidateDesign!, value) ==
        (uint)Golden("ConfiguredFlags", value),
        "Source-owned const field lowering changed C# mask semantics");
    vectors++;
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
HwDesign getLow = extras["GetLow"].CandidateDesign!;
HwOperationNode[] getLowOps = getLow.Modules.Single().Nodes.OfType<HwOperationNode>().ToArray();
int getLowTrunc = Array.FindIndex(getLowOps, x => x.Opcode == "trunc");
Check(getLowOps.Any(x => x.Opcode == "and") && getLowTrunc >= 0 &&
      Array.FindIndex(getLowOps, getLowTrunc + 1, x => x.Opcode == "bitcast") > getLowTrunc,
    "GetLow must lower the mask and signed-32-to-unsigned-8 narrowing as and → trunc → bitcast");
const string independentGetLowSource = "namespace IndependentReference { public static class BitLogic { " +
    "public static byte ProjectLowByte(int input) => unchecked((byte)((uint)input & 0xffu)); } }";
SyntaxTree independentGetLowTree = CSharpSyntaxTree.ParseText(independentGetLowSource,
    path: "independent/BitLogic.cs");
CSharpCompilation independentGetLowCompilation = CSharpCompilation.Create(
    "CWINT06_GetLow_IndependentReference", [independentGetLowTree],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true,
        checkOverflow: false));
using MemoryStream independentGetLowImage = new();
Check(independentGetLowCompilation.Emit(independentGetLowImage).Success,
    "Independent GetLow reference compilation failed.");
Func<int, byte> independentGetLow = Assembly.Load(independentGetLowImage.ToArray())
    .GetType("IndependentReference.BitLogic")!.GetMethod("ProjectLowByte")!
    .CreateDelegate<Func<int, byte>>();
uint[] getLowHighWords = [0x000000u, 0x000001u, 0x007fffu, 0x008000u,
    0x7fffffu, 0x800000u, 0xffffffu];
foreach (uint highWord in getLowHighWords)
foreach (uint lowByte in Enumerable.Range(0, 256).Select(x => (uint)x))
{
    int value = unchecked((int)((highWord << 8) | lowByte));
    Check((byte)Evaluate(getLow, value) == independentGetLow(value),
        "GetLow differed from independent unsigned-mask reference for 0x" +
        unchecked((uint)value).ToString("x8", System.Globalization.CultureInfo.InvariantCulture));
    vectors++;
}
HwModule getLowModule = getLow.Modules.Single();
HwConstantNode getLowMask = getLowModule.Nodes.OfType<HwConstantNode>().Single(x =>
    x.Type.Width == 32 && x.BitPattern == new string('0', 24) + "11111111");
HwNode[] wrongGetLowMaskNodes = getLowModule.Nodes.Select(x => x.Id == getLowMask.Id
    ? getLowMask with { BitPattern = new string('0', 25) + "1111111" } : x).ToArray();
HwDesign wrongGetLowMask = getLow with
{
    Modules = [getLowModule with { Nodes = wrongGetLowMaskNodes }]
};
Check(new FailClosedHardwareIrValidator().Validate(wrongGetLowMask).Accepted,
    "GetLow mask mutation fixture must remain structurally valid, not fake a validator refusal");
Check((byte)Evaluate(wrongGetLowMask, -1) != independentGetLow(-1),
    "Independent low-byte differential did not detect a truncated mask mutation");
HwDesign getLowU16 = extras["GetLowU16"].CandidateDesign!;
HwDesign extractLowOctet = extras["ExtractLowOctet"].CandidateDesign!;
const string independentGetLowU16Source = "namespace IndependentReference { public static class BitLogic { " +
    "public static byte ProjectLowByte(ushort input) => unchecked((byte)((uint)input & 0xffu)); } }";
SyntaxTree independentGetLowU16Tree = CSharpSyntaxTree.ParseText(independentGetLowU16Source,
    path: "independent/BitLogicU16.cs");
CSharpCompilation independentGetLowU16Compilation = CSharpCompilation.Create(
    "CWINT06_GetLowU16_IndependentReference", [independentGetLowU16Tree],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true,
        checkOverflow: false));
using MemoryStream independentGetLowU16Image = new();
Check(independentGetLowU16Compilation.Emit(independentGetLowU16Image).Success,
    "Independent GetLowU16 reference compilation failed.");
Func<ushort, byte> independentGetLowU16 = Assembly.Load(independentGetLowU16Image.ToArray())
    .GetType("IndependentReference.BitLogic")!.GetMethod("ProjectLowByte")!
    .CreateDelegate<Func<ushort, byte>>();
for (int value = 0; value <= ushort.MaxValue; value++)
{
    ushort lowWord = (ushort)value;
    Check((byte)Evaluate(getLowU16, lowWord) == independentGetLowU16(lowWord),
        "GetLowU16 differed from independent unsigned-mask reference at 0x" +
        lowWord.ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
    Check((byte)Evaluate(extractLowOctet, lowWord) == independentGetLowU16(lowWord),
        "Renamed ushort-to-byte scalar lowering differed from independent unsigned-mask reference at 0x" +
        lowWord.ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
    vectors += 2;
}
HwModule getLowU16Module = getLowU16.Modules.Single();
HwConstantNode getLowU16Mask = getLowU16Module.Nodes.OfType<HwConstantNode>().Single(x =>
    x.Type.Width == 32 && x.BitPattern == new string('0', 24) + "11111111");
HwDesign wrongGetLowU16Mask = getLowU16 with
{
    Modules = [getLowU16Module with
    {
        Nodes = getLowU16Module.Nodes.Select(x => x.Id == getLowU16Mask.Id
            ? getLowU16Mask with { BitPattern = new string('0', 25) + "1111111" } : x).ToArray()
    }]
};
Check(new FailClosedHardwareIrValidator().Validate(wrongGetLowU16Mask).Accepted,
    "GetLowU16 mask mutation must remain structurally valid to exercise the independent oracle");
Check((byte)Evaluate(wrongGetLowU16Mask, (ushort)0x0080) != independentGetLowU16(0x0080),
    "Independent GetLowU16 differential did not detect the 0xff-to-0x7f mask mutation");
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
    Check((uint)Evaluate(extras["LogicalShiftRight32"].CandidateDesign!, signed, count) ==
        unchecked((uint)(int)Golden("LogicalShiftRight32", signed, count)),
        "C# masked logical right shift of signed Int32 mismatch");
    vectors += 3;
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
    Check((ulong)Evaluate(extras["LogicalShiftRight64"].CandidateDesign!, signed, count) ==
        unchecked((ulong)(long)Golden("LogicalShiftRight64", signed, count)),
        "C# masked logical right shift of signed Int64 mismatch");
    vectors += 4;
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
int[] signedPlusEdges = [int.MinValue, -1, 0, 1, int.MaxValue];
foreach (int value in signedPlusEdges)
{
    Check(ToSigned32(Evaluate(extras["PositiveInt32"].CandidateDesign!, value)) ==
        (int)Golden("PositiveInt32", value),
        "Built-in Int32 unary plus must preserve signed scalar bits");
    vectors++;
}
foreach (ulong value in word64)
{
    Check((ulong)Evaluate(extras["PositiveUInt64"].CandidateDesign!, value) ==
        (ulong)Golden("PositiveUInt64", value),
        "Built-in UInt64 unary plus must preserve unsigned scalar bits");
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

void RunIndependentMixedComparisonRtlSimulation(string workspace,
    CirctScalarCandidateArtifacts signedLessThanUnsignedRtl,
    CirctScalarCandidateArtifacts unsignedLessThanSignedRtl)
{
    string iverilogPath = Environment.GetEnvironmentVariable("CWINT06_IVERILOG")!;
    string vvpPath = Environment.GetEnvironmentVariable("CWINT06_VVP")!;
    string iverilogSha = Environment.GetEnvironmentVariable("CWINT06_IVERILOG_SHA256")!;
    string vvpSha = Environment.GetEnvironmentVariable("CWINT06_VVP_SHA256")!;
    var simulator = new PinnedProcessToolBridge(
        [new PinnedTool("iverilog", iverilogPath, iverilogSha), new PinnedTool("vvp", vvpPath, vvpSha)],
        new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1, MaximumTimeout = TimeSpan.FromMinutes(2) });
    StringBuilder testbench = new();
    testbench.AppendLine("module cw_int06_mixed_compare_tb;");
    testbench.AppendLine("reg [31:0] signedValue, unsignedValue;");
    testbench.AppendLine("wire signedResult, unsignedResult;");
    testbench.Append("  ").Append(signedLessThanUnsignedRtl.ModuleName)
        .AppendLine(" signed_dut(.signedValue(signedValue), .unsignedValue(unsignedValue), .result(signedResult));");
    testbench.Append("  ").Append(unsignedLessThanSignedRtl.ModuleName)
        .AppendLine(" unsigned_dut(.unsignedValue(unsignedValue), .signedValue(signedValue), .result(unsignedResult));");
    testbench.AppendLine("initial begin");
    int vector = 0;
    int[] signedEdges = [int.MinValue, -1, 0, 1, int.MaxValue];
    uint[] unsignedEdges = [0u, 1u, 0x7fffffffu, 0x80000000u, uint.MaxValue];
    foreach (int signedValue in signedEdges)
    foreach (uint unsignedValue in unsignedEdges)
    {
        int signedExpected = signedValue < unsignedValue ? 1 : 0;
        int unsignedExpected = unsignedValue < signedValue ? 1 : 0;
        testbench.Append("  signedValue = 32'h").Append(unchecked((uint)signedValue).ToString("x8", System.Globalization.CultureInfo.InvariantCulture))
            .Append("; unsignedValue = 32'h").Append(unsignedValue.ToString("x8", System.Globalization.CultureInfo.InvariantCulture)).AppendLine("; #1;");
        testbench.Append("  if (signedResult !== 1'b").Append(signedExpected).Append(" || unsignedResult !== 1'b")
            .Append(unsignedExpected).Append(" ) $fatal(1, \"vector ").Append(vector++).AppendLine(" mismatch\");");
    }
    testbench.AppendLine("  $display(\"PASS CWINT06 independent Icarus mixed comparison vectors=25\");");
    testbench.AppendLine("  $finish;");
    testbench.AppendLine("end");
    testbench.AppendLine("endmodule");
    string signedPath = System.IO.Path.Combine(workspace, "cwint06-mixed-signed.sv");
    string unsignedPath = System.IO.Path.Combine(workspace, "cwint06-mixed-unsigned.sv");
    string testbenchPath = System.IO.Path.Combine(workspace, "cwint06-mixed-tb.sv");
    File.WriteAllText(signedPath, signedLessThanUnsignedRtl.SystemVerilogText, new UTF8Encoding(false));
    File.WriteAllText(unsignedPath, unsignedLessThanSignedRtl.SystemVerilogText, new UTF8Encoding(false));
    File.WriteAllText(testbenchPath, testbench.ToString(), new UTF8Encoding(false));
    ToolInvocationResult compile = simulator.InvokeAsync(new ToolInvocation("iverilog",
        ["-g2012", "-s", "cw_int06_mixed_compare_tb", "-o", "cwint06-mixed.vvp",
         "cwint06-mixed-signed.sv", "cwint06-mixed-unsigned.sv", "cwint06-mixed-tb.sv"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(compile.Succeeded, "Icarus rejected freshly emitted mixed-comparison RTL: " + compile.StandardError);
    ToolInvocationResult simulation = simulator.InvokeAsync(new ToolInvocation("vvp", ["cwint06-mixed.vvp"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(simulation.Succeeded && simulation.StandardOutput.Contains(
            "PASS CWINT06 independent Icarus mixed comparison vectors=25", StringComparison.Ordinal),
        "Independent Icarus execution disagreed with C# mixed signed/unsigned comparison vectors: " +
        simulation.StandardOutput + simulation.StandardError);

    string mutant = new System.Text.RegularExpressions.Regex(
        @"(?m)(assign\s+result\s*=\s*.*)\s<\s(.*;)",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant).Replace(
        signedLessThanUnsignedRtl.SystemVerilogText, "$1 >= $2", 1);
    Check(mutant != signedLessThanUnsignedRtl.SystemVerilogText,
        "Could not create mixed-comparison RTL mutant; emitted comparison shape changed.");
    string mutantPath = System.IO.Path.Combine(workspace, "cwint06-mixed-mutant.sv");
    File.WriteAllText(mutantPath, mutant, new UTF8Encoding(false));
    ToolInvocationResult mutantCompile = simulator.InvokeAsync(new ToolInvocation("iverilog",
        ["-g2012", "-s", "cw_int06_mixed_compare_tb", "-o", "cwint06-mixed-mutant.vvp",
         "cwint06-mixed-mutant.sv", "cwint06-mixed-unsigned.sv", "cwint06-mixed-tb.sv"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(mutantCompile.Succeeded, "Icarus failed to compile mixed-comparison mutant.");
    ToolInvocationResult mutantSimulation = simulator.InvokeAsync(new ToolInvocation("vvp", ["cwint06-mixed-mutant.vvp"],
        workspace, TimeSpan.FromSeconds(60), 32_768)).GetAwaiter().GetResult();
    Check(!mutantSimulation.Succeeded && (mutantSimulation.StandardOutput + mutantSimulation.StandardError)
            .Contains("vector 0 mismatch", StringComparison.Ordinal),
        "Independent Icarus did not detect the mixed-comparison mutant at the expected edge vector.");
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
        CirctScalarCandidateArtifacts? signedLessThanUnsignedRtl = null;
        CirctScalarCandidateArtifacts? unsignedLessThanSignedRtl = null;
        foreach (string candidateName in new[] { "SelectByBitwiseConditions", "SelectByShortCircuitConditions", "LogicalAnd", "LogicalOr", "ShiftLeftUnsigned64", "ShiftUnsigned64", "ShiftSigned64", "MinUnsigned64", "MinSigned64", "AddUnsigned64", "SubSigned64", "MultiplySigned64", "MinChar", "AddChars", "SignedLessThanUnsigned", "UnsignedLessThanSigned" })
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
            if (candidateName == "SignedLessThanUnsigned") signedLessThanUnsignedRtl = rtl;
            if (candidateName == "UnsignedLessThanSigned") unsignedLessThanSignedRtl = rtl;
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
            Check(signedLessThanUnsignedRtl is not null && unsignedLessThanSignedRtl is not null,
                "Current mixed-comparison emissions were not retained for independent simulation.");
            RunIndependentMixedComparisonRtlSimulation(workspace, signedLessThanUnsignedRtl!, unsignedLessThanSignedRtl!);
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
foreach ((string name, int width, string logicalOpcode, string arithmeticOpcode, BigInteger signBit) in new[]
{
    ("LogicalShiftRight32", 32, "lshr32_mask5", "ashr32_mask5", BigInteger.One << 31),
    ("LogicalShiftRight64", 64, "lshr64_mask6", "ashr64_mask6", BigInteger.One << 63)
})
{
    HwDesign logical = extras[name].CandidateDesign!;
    HwModule logicalModule = logical.Modules.Single();
    HwNode[] arithmeticNodes = logicalModule.Nodes.Select(node => node is HwOperationNode operation &&
        operation.Opcode == logicalOpcode ? operation with { Opcode = arithmeticOpcode } : node).ToArray();
    HwDesign arithmeticMutant = logical with { Modules = [logicalModule with { Nodes = arithmeticNodes }] };
    Check(new FailClosedHardwareIrValidator().Validate(arithmeticMutant).Accepted,
        "Arithmetic-shift mutant must remain structurally valid for differential detection: " + name);
    const int amount = 1;
    Check(Evaluate(arithmeticMutant, signBit, amount) !=
        new BigInteger(width == 32
            ? unchecked((uint)(int)Golden(name, int.MinValue, amount))
            : unchecked((ulong)(long)Golden(name, long.MinValue, amount))),
        "Arithmetic shift mutant escaped unsigned-right-shift differential: " + name);
}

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
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static int Run(short a, int b) => a >>> b; } }",
    ["System.Int16", "System.Int32"], "System.Int32", 32);
HardwareFrontendResult overloadedUnsignedRightShift = Refuses("OverloadedUnsignedRightShift", "namespace GoldenShape { public readonly struct Word { " +
    "public static Word operator >>>(Word value, int count) => value; } " +
    "public static class Words { public static Word OverloadedUnsignedRightShift(Word value, int count) => value >>> count; } }",
    ["GoldenShape.Word", "System.Int32"], "GoldenShape.Word", 32);
Check(overloadedUnsignedRightShift.Admission.Diagnostics.Any(diagnostic => diagnostic.Code == "HWR0405"),
    "User-defined unsigned right shift must be rejected by the overloaded-operation preflight.");
Refuses("PromotedUnaryPlus", "namespace GoldenShape { public static class Words { " +
    "public static int PromotedUnaryPlus(byte value) => +value; } }",
    ["System.Byte"], "System.Int32", 32);
Refuses("CheckedUnaryPlus", "namespace GoldenShape { public static class Words { " +
    "public static int CheckedUnaryPlus(int value) => checked(+value); } }",
    ["System.Int32"], "System.Int32", 32);
Refuses("OverloadedUnaryPlus", "namespace GoldenShape { public struct Word { " +
    "public static Word operator +(Word value) => value; } " +
    "public static class Words { public static Word OverloadedUnaryPlus(Word value) => +value; } }",
    ["GoldenShape.Word"], "GoldenShape.Word", 32);
Refuses("OverloadedNot", "namespace GoldenShape { public struct Flag { public static Flag operator !(Flag value) => value; } " +
    "public static class Words { public static Flag OverloadedNot(Flag value) => !value; } }",
    ["GoldenShape.Flag"], "GoldenShape.Flag", 1);
Refuses("OverloadedLessThan", "namespace GoldenShape { public struct Word { " +
    "public static bool operator <(Word left, Word right) => true; " +
    "public static bool operator >(Word left, Word right) => false; } " +
    "public static class Words { public static bool OverloadedLessThan(Word left, Word right) => left < right; } }",
    ["GoldenShape.Word", "GoldenShape.Word"], "System.Boolean", 1);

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
