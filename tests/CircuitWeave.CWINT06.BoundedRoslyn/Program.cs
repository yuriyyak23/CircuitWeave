using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

// Required independent Golden bytes are a harness-wide precondition. Check them before
// running any fixture assertions so an unavailable oracle cannot look like a test skip.
DirectoryInfo? coreRoot = new(AppContext.BaseDirectory);
while (coreRoot is not null && !Directory.Exists(System.IO.Path.Combine(coreRoot.FullName,
           "src/CircuitWeave.Frontend.Roslyn")))
    coreRoot = coreRoot.Parent;
if (coreRoot is null)
{
    coreRoot = new DirectoryInfo(Environment.CurrentDirectory);
    while (coreRoot is not null && !Directory.Exists(System.IO.Path.Combine(coreRoot.FullName,
               "src/CircuitWeave.Frontend.Roslyn")))
        coreRoot = coreRoot.Parent;
}
if (coreRoot is null)
{
    Console.Error.WriteLine("CW-INT06_PREFLIGHT_BLOCKED: Core checkout root could not be located; no harness tests were run.");
    return 2;
}
string addiwEvidenceRelativeRoot =
    "artifacts/processor-20261114/addword-immediate-golden-oracle-20261124";
string addiwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName, addiwEvidenceRelativeRoot);
string addiwSourcePath = System.IO.Path.Combine(addiwEvidenceRoot, "input/ScalarAluOps.pinned-blob.cs");
string addiwPePath = System.IO.Path.Combine(addiwEvidenceRoot, "input/HybridCPU_ISE.dll");
string addiwVectorPath = System.IO.Path.Combine(addiwEvidenceRoot, "output/golden-vectors.txt");
string addiwOraclePath = System.IO.Path.Combine(addiwEvidenceRoot, "oracle.json");
string[] addiwRequiredPaths = [addiwSourcePath, addiwPePath, addiwVectorPath, addiwOraclePath];
string[] addiwMissingPaths = addiwRequiredPaths.Where(path => !File.Exists(path)).ToArray();
if (addiwMissingPaths.Length > 0)
{
    Console.Error.WriteLine($"CW-INT06_PREFLIGHT_BLOCKED: required AddWordImmediate golden package is incomplete under '{addiwEvidenceRoot}'.");
    Console.Error.WriteLine("Status=Blocked/EvidenceUnavailable; mandatory harness lane did not execute.");
    foreach (string missingPath in addiwMissingPaths)
        Console.Error.WriteLine($"Missing required artifact: {System.IO.Path.GetRelativePath(coreRoot.FullName, missingPath)}");
    return 2;
}
byte[] addiwGoldenSource;
byte[] addiwGoldenPeBytes;
byte[] addiwGoldenVectorBytes;
byte[] addiwOracleBytes;
try
{
    addiwGoldenSource = File.ReadAllBytes(addiwSourcePath);
    addiwGoldenPeBytes = File.ReadAllBytes(addiwPePath);
    addiwGoldenVectorBytes = File.ReadAllBytes(addiwVectorPath);
    addiwOracleBytes = File.ReadAllBytes(addiwOraclePath);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"CW-INT06_PREFLIGHT_BLOCKED: failed to read mandatory AddWordImmediate golden evidence: {ex.Message}");
    return 2;
}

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
            public static uint ReassignLocalAdd(uint a, uint b)
            {
                uint value = a;
                value = unchecked(value + b);
                return value;
            }
            public static uint ReassignLocalSequence(uint a, uint b)
            {
                uint value = a;
                value = unchecked(value + b);
                value = unchecked(value ^ a);
                return value;
            }
            public static uint ReassignLocalCopy(uint a, uint b)
            {
                uint value = a;
                value = b;
                return value;
            }
            public static uint ReassignLocalScratch(uint a, uint b)
            {
                ushort value = unchecked((ushort)a);
                value = unchecked((ushort)b);
                return unchecked((uint)value);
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
            public static uint ConstantTrueBranch(uint value)
            {
                if (true) return value ^ 0x5a5a5a5au;
                else return (new uint[1])[0];
            }
            public static uint NestedConstantReturnBranch(uint value)
            {
                if (value != 0u)
                {
                    if (true) return value ^ 0x5a5a5a5au;
                    else return (new uint[1])[0];
                }
                else return value;
            }
            public static uint SwitchStatement(uint value)
            {
                switch (value)
                {
                    case 0u: return 0x13579bdfu;
                    case 1u: return value ^ 0x5a5a5a5au;
                    default: return unchecked(value + 7u);
                }
            }
            public static byte SwitchAssignedMerge(byte selector)
            {
                byte selected;
                switch (selector)
                {
                    case 0: selected = 0x15; break;
                    case 1: selected = unchecked((byte)(selector ^ 0x5a)); break;
                    default: selected = unchecked((byte)(selector + 7)); break;
                }
                return unchecked((byte)(selected ^ 0x33));
            }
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
            public static int ShortCircuitRhsCalls;
            public static int ShortCircuitRhsDivisor;
            public static bool FalseAndCountingRhs() =>
                false && (++ShortCircuitRhsCalls + (1 / ShortCircuitRhsDivisor) > 0);
            public static bool TrueOrCountingRhs() =>
                true || (++ShortCircuitRhsCalls + (1 / ShortCircuitRhsDivisor) > 0);
            public static bool NestedBoolean(bool a, bool b, bool c) => !(a && (b || !c)) || (a == c && b != c);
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
HardwareFrontendResult Refuses(string name, string content, string[] parameters, string ret, int width,
    string sign = "unsigned")
{
    var snap = new PinnedRoslynCandidateInputs(Path, AssemblyName,
        Encoding.UTF8.GetBytes(content), coreBytes);
    var b = Binding(snap, name, parameters, ret, width, sign);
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
string coreLibraryReferenceSha256 = Sha(coreBytes);
Check(Sha(addiwGoldenSource) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe" &&
      Sha(addiwGoldenPeBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0" &&
      Sha(addiwGoldenVectorBytes) == "e6db8057a1f284b797ba7cfb5d92bf3ae33a3af087acb31255e4faa178d9b199",
    "Pinned AddWordImmediate source/PE/vector bytes changed");
using JsonDocument addiwOracle = JsonDocument.Parse(addiwOracleBytes);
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

    // Compare the generic Roslyn lowering directly with the existing specialized
    // Golden compiler on the same frozen source and pinned PE vector set. This
    // is parity evidence for this method/profile only; it does not reconstruct
    // the original project Csc closure or authorize a default-route migration.
    HardwareBindingsManifest addiwGoldenSpecializedManifest = HardwareManifestCodec.LoadFile(
        System.IO.Path.Combine(addiwEvidenceRoot, "input/addword-immediate.bindings.v0.2.json"));
    HardwareBindingEntry addiwGoldenSpecializedBinding = addiwGoldenSpecializedManifest.Bindings
        .Single(entry => entry.BindingId == "hybridcpu.scalar.addwordimmediate.v1");
    GoldenAddWordCandidate addiwGoldenSpecializedCandidate = new GoldenAddWordCandidateCompiler()
        .CompileAddWordImmediate(addiwGoldenSource, addiwGoldenSpecializedBinding,
            addiwGoldenSpecializedManifest.Toolchain);
    HwDesign addiwGoldenSpecializedDesign = addiwGoldenSpecializedCandidate.ValidatedHwir.Design;
    Check(new FailClosedHardwareIrValidator().Validate(addiwGoldenSpecializedDesign).Accepted,
        "Specialized Golden AddWordImmediate candidate failed HWIR validation");
    int directHwirParityVectors = 0;
    foreach (string vectorLine in File.ReadLines(addiwVectorPath))
    {
        ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => Convert.ToUInt64(value, 16)).ToArray();
        BigInteger genericValue = Evaluate(addiwGoldenPeContextDesign, row[0], unchecked((long)row[1]));
        BigInteger specializedValue = Evaluate(addiwGoldenSpecializedDesign, row[0], unchecked((long)row[1]));
        Check(genericValue == specializedValue && (ulong)genericValue == row[2],
            $"Generic and specialized AddWordImmediate HWIR differed at pinned PE vector {directHwirParityVectors}");
        directHwirParityVectors++;
    }
    Check(directHwirParityVectors == addiwGoldenVectorCount,
        "Direct generic/specialized HWIR parity did not cover the full pinned vector set");
    Console.WriteLine($"A10 direct AddWordImmediate HWIR parity: generic Roslyn and specialized Golden candidates matched all {directHwirParityVectors}/{addiwGoldenVectorCount} actual-PE vectors.");
}
else
{
    Check(addiwGoldenPeContextCandidate.CandidateDesign is null,
        "Explicit pinned-PE compile context refusal leaked a candidate design");
}
string addiwGoldenPeContextErrorSample = string.Join(" | ", addiwGoldenPeContextErrors.Take(3)
    .Select(diagnostic => diagnostic.Id + ":" + diagnostic.GetMessage()));
Console.WriteLine($"A10 pinned Golden AddWordImmediate: exact-source-only=REFUSED (HWR0603); exact source + pinned PE metadata context={(addiwGoldenPeContextCandidate.Admission.Verdict == HwAdmissionVerdict.Admitted ? "ADMITTED" : "REFUSED")} ({addiwGoldenPeContextErrors.Length} compiler errors, {addiwGoldenPeContextVectors}/{addiwGoldenVectorCount} independent PE vectors, candidate design SHA-256={addiwGoldenPeContextDesignSha256 ?? "NotProduced"}, System.Runtime ref SHA-256={systemRuntimeReferenceSha256}, System.Private.CoreLib ref SHA-256={coreLibraryReferenceSha256}, xor mutation mismatch vector={addiwGoldenPeContextMutationVector}); first diagnostics={addiwGoldenPeContextErrorSample}; actual PE MethodDef 0x06001833 matches all {addiwGoldenVectorCount}/{addiwGoldenVectorCount}; original Csc closure parity=NotEstablished.");

// U4/A10 SRAIW differential reuses the exact pinned source and PE established
// above for AddWordImmediate, while selecting the distinct SRAIW MethodDef.
const string sraiwName = "ShiftRightArithmeticWordImmediate";
const string sraiwRepositoryRelativePath =
    "artifacts/processor-20261114/shiftright-arithmetic-word-immediate-20261124";
string sraiwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName, sraiwRepositoryRelativePath);
string sraiwVectorPath = System.IO.Path.Combine(sraiwEvidenceRoot, "output/golden-vectors.txt");
byte[] sraiwVectorBytes = File.ReadAllBytes(sraiwVectorPath);
Check(Sha(sraiwVectorBytes) == "6441381636dfb27c9fe0086ecaf273734d91cdfd8a67fe8adff624b4b2e8cbaa",
    "Pinned SRAIW actual-PE vector bytes changed.");
using JsonDocument sraiwOracleMetadata = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(sraiwEvidenceRoot, "oracle.stdout")));
Check(sraiwOracleMetadata.RootElement.GetProperty("method").GetString() == sraiwName &&
      sraiwOracleMetadata.RootElement.GetProperty("token").GetString() == "0x0600183e" &&
      sraiwOracleMetadata.RootElement.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      sraiwOracleMetadata.RootElement.GetProperty("count").GetInt32() == 8362 &&
      sraiwOracleMetadata.RootElement.GetProperty("peSha256").GetString() == Sha(addiwGoldenPeBytes),
    "Pinned SRAIW actual-PE oracle identity changed.");
IMethodSymbol sraiwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(sraiwName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(addiwGoldenParameters, StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource sraiwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = sraiwName,
    ParameterTypes = ["System.UInt64", "System.Int64"],
    ReturnType = "System.UInt64"
};
string sraiwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
sraiwSourceIdentity = sraiwSourceIdentity with
{
    SourceDigest = sraiwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        sraiwMethodSymbol, sraiwSourceIdentity, sraiwTreeDigest)
};
HardwareBindingEntry sraiwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-sraiw-generic",
    Source = sraiwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-sraiw-generic",
        ModuleName = "test_pinned_golden_sraiw"
    }
};
HardwareFrontendResult sraiwGeneric = Extract(addiwGoldenPeContextInputs, sraiwGenericBinding, pins);
Check(sraiwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sraiwGeneric.CandidateDesign is not null,
    "Generic SRAIW Roslyn candidate refused: " +
    string.Join(" | ", sraiwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign sraiwGenericDesign = sraiwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(sraiwGenericDesign).Accepted,
    "Generic SRAIW Roslyn candidate failed strict HWIR validation.");
Assembly sraiwGoldenAssembly = Assembly.Load(addiwGoldenPeBytes);
MethodInfo sraiwGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(sraiwName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(sraiwGoldenMethod.MetadataToken == 0x0600183e &&
      sraiwGoldenMethod.ReturnType == typeof(ulong) &&
      sraiwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(long)]),
    "Pinned SRAIW PE MethodDef signature changed.");
Func<ulong, long, ulong> sraiwGoldenDelegate =
    sraiwGoldenMethod.CreateDelegate<Func<ulong, long, ulong>>();
using MemoryStream sraiwSourceOraclePe = new();
Check(addiwGoldenPeContextCompilation.Emit(sraiwSourceOraclePe).Success,
    "Exact pinned SRAIW source failed independent Roslyn C# oracle emission.");
Assembly sraiwSourceOracleAssembly = Assembly.Load(sraiwSourceOraclePe.ToArray());
Func<ulong, long, ulong> sraiwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(sraiwName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, long, ulong>>();
HardwareBindingsManifest sraiwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(sraiwEvidenceRoot, "input/shiftright-arithmetic-word-immediate.bindings.v0.2.json"));
HardwareBindingEntry sraiwSpecializedBinding = sraiwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.shiftrightarithmeticwordimmediate.v1");
GoldenAddWordCandidate sraiwSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftRightArithmeticWordImmediate(addiwGoldenSource, sraiwSpecializedBinding,
        sraiwManifest.Toolchain);
HwDesign sraiwSpecializedDesign = sraiwSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(sraiwSpecializedDesign).Accepted,
    "Specialized SRAIW Golden candidate failed strict HWIR validation.");
int sraiwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(sraiwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && sraiwGoldenDelegate(row[0], unchecked((long)row[1])) == row[2],
        $"Pinned SRAIW PE/vector oracle mismatch at vector {sraiwPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(sraiwGenericDesign, row[0], unchecked((long)row[1]));
    ulong specialized = (ulong)Evaluate(sraiwSpecializedDesign, row[0], unchecked((long)row[1]));
    ulong sourceOracle = sraiwSourceOracle(row[0], unchecked((long)row[1]));
    Check(generic == row[2] && specialized == row[2] && sourceOracle == row[2],
        $"SRAIW generic/specialized/source C# parity mismatch at pinned PE vector {sraiwPinnedVectorCount}.");
    sraiwPinnedVectorCount++;
}
Check(sraiwPinnedVectorCount == 8362,
    $"Expected 8,362 pinned SRAIW PE vectors; found {sraiwPinnedVectorCount}.");
static ulong SraiwIndependentFormula(ulong op1, long signedImmediate)
{
    uint low32 = unchecked((uint)op1);
    int signedLow32 = unchecked((int)low32);
    int shift = (int)(unchecked((ulong)signedImmediate) & 31UL);
    int shifted = signedLow32 >> shift;
    return unchecked((ulong)(long)shifted);
}
ulong[] sraiwOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL,
    0xffffffffUL, 0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
long[] sraiwCountBoundaries = [0, 1, 2, 15, 16, 30, 31, 32, 33, 63, 64,
    -1, -2, -31, -32, long.MinValue, long.MaxValue];
int sraiwBoundaryVectors = 0;
foreach (ulong op1 in sraiwOp1Boundaries)
foreach (long count in sraiwCountBoundaries)
{
    ulong expected = SraiwIndependentFormula(op1, count);
    Check((ulong)Evaluate(sraiwGenericDesign, op1, count) == expected &&
          (ulong)Evaluate(sraiwSpecializedDesign, op1, count) == expected &&
          sraiwGoldenDelegate(op1, count) == expected && sraiwSourceOracle(op1, count) == expected,
        $"SRAIW boundary mismatch op1=0x{op1:x16}, immediate={count}.");
    sraiwBoundaryVectors++;
}

// Differential mutations challenge the emitted generic HWIR semantics.
HwModule sraiwGenericModule = sraiwGenericDesign.Modules.Single();
HwOperationNode[] sraiwArithmeticShifts = sraiwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "ashr32_mask5").ToArray();
Check(sraiwArithmeticShifts.Length == 1, "Generic SRAIW must emit exactly one arithmetic 32-bit masked shift.");
string sraiwArithmeticShiftId = sraiwArithmeticShifts[0].Id;
HwDesign sraiwLogicalShiftMutant = sraiwGenericDesign with
{
    Modules = sraiwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            operation.Id == sraiwArithmeticShiftId ? operation with { Opcode = "lshr32_mask5" } : node).ToArray()
    }).ToArray()
};
Check(sraiwOp1Boundaries.Any(op1 => sraiwCountBoundaries.Any(count =>
        (ulong)Evaluate(sraiwLogicalShiftMutant, op1, count) != SraiwIndependentFormula(op1, count))),
    "SRAIW independent formula detects ashr32_mask5 to lshr32_mask5 mutation.");
HwConstantNode[] sraiwMaskConstants = sraiwGenericModule.Nodes.OfType<HwConstantNode>()
    .Where(constant => Convert.ToUInt64(constant.BitPattern, 2) == 31UL).ToArray();
Check(sraiwMaskConstants.Length == 1, "Generic SRAIW must encode one exact low-five-bit mask constant.");
string sraiwMaskId = sraiwMaskConstants[0].Id;
HwDesign sraiwMask6Mutant = sraiwGenericDesign with
{
    Modules = sraiwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node switch
        {
            HwConstantNode constant when constant.Id == sraiwMaskId =>
                constant with { BitPattern = Convert.ToString(63, 2).PadLeft(constant.Type.Width, '0') },
            HwOperationNode operation when operation.Id == sraiwArithmeticShiftId =>
                operation with { Opcode = "ashr32_mask6" },
            _ => node
        }).ToArray()
    }).ToArray()
};
Check(sraiwOp1Boundaries.Any(op1 => sraiwCountBoundaries.Any(count =>
        (ulong)Evaluate(sraiwMask6Mutant, op1, count) != SraiwIndependentFormula(op1, count))),
    "SRAIW independent formula detects mask5 to mask6 mutation.");
HwOperationNode[] sraiwSignExtensions = sraiwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(sraiwSignExtensions.Length > 0, "Generic SRAIW must emit low-word sign extension.");
HashSet<string> sraiwSignExtensionIds = sraiwSignExtensions.Select(operation => operation.Id)
    .ToHashSet(StringComparer.Ordinal);
HwDesign sraiwZeroExtensionMutant = sraiwGenericDesign with
{
    Modules = sraiwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            sraiwSignExtensionIds.Contains(operation.Id) ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(sraiwOp1Boundaries.Any(op1 => sraiwCountBoundaries.Any(count =>
        (ulong)Evaluate(sraiwZeroExtensionMutant, op1, count) != SraiwIndependentFormula(op1, count))),
    "SRAIW independent formula detects removal of sign extension.");

string sraiwRenamedName = sraiwName + "Renamed";
byte[] sraiwRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(sraiwName, sraiwRenamedName, StringComparison.Ordinal));
PinnedRoslynCandidateInputs sraiwRenamedInputs = new(addiwGoldenSourcePath,
    "CW_INT06_PinnedGoldenScalarAluOps_RenamedSraiw",
    [(addiwGoldenSourcePath, sraiwRenamedSource, Sha(sraiwRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation sraiwRenamedCompilation = CompilePinned(sraiwRenamedInputs);
Check(!sraiwRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed SRAIW exact-body C# source has compilation errors.");
IMethodSymbol sraiwRenamedSymbol = sraiwRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(sraiwRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource sraiwRenamedIdentity = sraiwSourceIdentity with
{
    Member = sraiwRenamedName,
    Assembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedSraiw",
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
        sraiwRenamedCompilation.SyntaxTrees.Single())
};
sraiwRenamedIdentity = sraiwRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        sraiwRenamedSymbol, sraiwRenamedIdentity, sraiwRenamedIdentity.SourceDigest)
};
HardwareBindingEntry sraiwRenamedBinding = sraiwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-sraiw-renamed",
    Source = sraiwRenamedIdentity,
    Hardware = sraiwGenericBinding.Hardware with { ModuleName = "test_pinned_golden_sraiw_renamed" }
};
HardwareFrontendResult sraiwRenamedGeneric = Extract(sraiwRenamedInputs, sraiwRenamedBinding, pins);
Check(sraiwRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sraiwRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on the SRAIW method name: " +
    string.Join(" | ", sraiwRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(sraiwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(sraiwRenamedGeneric.CandidateDesign!, row[0], unchecked((long)row[1])) == row[2],
        "Renamed generic SRAIW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(
        addiwGoldenSource, sraiwSpecializedBinding with { Source = sraiwRenamedIdentity },
        sraiwManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact SRAIW binder accepted a renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 SRAIW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {sraiwPinnedVectorCount} actual-PE vectors + {sraiwBoundaryVectors} signed/high-bit boundaries; ashr/lshr, mask6, and zero-extension mutations detected; renamed generic body admitted and specialized exact binder refused it.");

const string srliwName = "ShiftRightLogicalWordImmediate";
string srliwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/shiftright-logical-word-immediate-20261124");
string srliwVectorPath = System.IO.Path.Combine(srliwEvidenceRoot, "output/golden-vectors.txt");
byte[] srliwVectorBytes = File.ReadAllBytes(srliwVectorPath);
Check(Sha(srliwVectorBytes) == "6296d46a610978d528ababc930c5da266c1813383079ea976d7c157fa571cf45",
    "Pinned SRLIW actual-PE vector bytes changed.");
using JsonDocument srliwOracleMetadata = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(srliwEvidenceRoot, "oracle.stdout")));
Check(srliwOracleMetadata.RootElement.GetProperty("method").GetString() == srliwName &&
      srliwOracleMetadata.RootElement.GetProperty("token").GetString() == "0x0600183d" &&
      srliwOracleMetadata.RootElement.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      srliwOracleMetadata.RootElement.GetProperty("count").GetInt32() == 8362 &&
      srliwOracleMetadata.RootElement.GetProperty("peSha256").GetString() == Sha(addiwGoldenPeBytes),
    "Pinned SRLIW actual-PE oracle identity changed.");
IMethodSymbol srliwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(srliwName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(addiwGoldenParameters, StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource srliwSourceIdentity = addiwGoldenSourceIdentity with { Member = srliwName };
string srliwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
srliwSourceIdentity = srliwSourceIdentity with
{
    SourceDigest = srliwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        srliwMethodSymbol, srliwSourceIdentity, srliwTreeDigest)
};
HardwareBindingEntry srliwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-srliw-generic",
    Source = srliwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-srliw-generic",
        ModuleName = "test_pinned_golden_srliw"
    }
};
HardwareFrontendResult srliwGeneric = Extract(addiwGoldenPeContextInputs, srliwGenericBinding, pins);
Check(srliwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      srliwGeneric.CandidateDesign is not null,
    "Generic SRLIW Roslyn candidate refused: " +
    string.Join(" | ", srliwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign srliwGenericDesign = srliwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(srliwGenericDesign).Accepted,
    "Generic SRLIW Roslyn candidate failed strict HWIR validation.");
MethodInfo srliwGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(srliwName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(srliwGoldenMethod.MetadataToken == 0x0600183d &&
      srliwGoldenMethod.ReturnType == typeof(ulong) &&
      srliwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(long)]),
    "Pinned SRLIW PE MethodDef signature changed.");
Func<ulong, long, ulong> srliwGoldenDelegate =
    srliwGoldenMethod.CreateDelegate<Func<ulong, long, ulong>>();
Func<ulong, long, ulong> srliwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(srliwName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, long, ulong>>();
HardwareBindingsManifest srliwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(srliwEvidenceRoot, "input/shiftright-logical-word-immediate.bindings.v0.2.json"));
HardwareBindingEntry srliwSpecializedBinding = srliwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.shiftrightlogicalwordimmediate.v1");
GoldenAddWordCandidate srliwSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftRightLogicalWordImmediate(addiwGoldenSource, srliwSpecializedBinding,
        srliwManifest.Toolchain);
HwDesign srliwSpecializedDesign = srliwSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(srliwSpecializedDesign).Accepted,
    "Specialized SRLIW Golden candidate failed strict HWIR validation.");
int srliwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(srliwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && srliwGoldenDelegate(row[0], unchecked((long)row[1])) == row[2],
        $"Pinned SRLIW PE/vector oracle mismatch at vector {srliwPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(srliwGenericDesign, row[0], unchecked((long)row[1]));
    ulong specialized = (ulong)Evaluate(srliwSpecializedDesign, row[0], unchecked((long)row[1]));
    ulong sourceOracle = srliwSourceOracle(row[0], unchecked((long)row[1]));
    Check(generic == row[2] && specialized == row[2] && sourceOracle == row[2],
        $"SRLIW generic/specialized/source C# parity mismatch at pinned PE vector {srliwPinnedVectorCount}.");
    srliwPinnedVectorCount++;
}
Check(srliwPinnedVectorCount == 8362,
    $"Expected 8,362 pinned SRLIW PE vectors; found {srliwPinnedVectorCount}.");
static ulong SrliwIndependentFormula(ulong op1, long signedImmediate)
{
    uint low32 = unchecked((uint)op1);
    int shift = (int)(unchecked((ulong)signedImmediate) & 31UL);
    uint logical = low32 >> shift;
    return unchecked((ulong)(long)unchecked((int)logical));
}
ulong[] srliwOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL,
    0xffffffffUL, 0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
long[] srliwCountBoundaries = [0, 1, 2, 15, 16, 30, 31, 32, 33, 63, 64,
    -1, -2, -31, -32, long.MinValue, long.MaxValue];
int srliwBoundaryVectors = 0;
foreach (ulong op1 in srliwOp1Boundaries)
foreach (long count in srliwCountBoundaries)
{
    ulong expected = SrliwIndependentFormula(op1, count);
    Check((ulong)Evaluate(srliwGenericDesign, op1, count) == expected &&
          (ulong)Evaluate(srliwSpecializedDesign, op1, count) == expected &&
          srliwGoldenDelegate(op1, count) == expected && srliwSourceOracle(op1, count) == expected,
        $"SRLIW boundary mismatch op1=0x{op1:x16}, immediate={count}.");
    srliwBoundaryVectors++;
}
Check(srliwGoldenDelegate(0x80000000UL, 1) == 0x0000000040000000UL &&
      srliwGoldenDelegate(0xffffffffUL, 1) == 0x000000007fffffffUL,
    "SRLIW logical low-word shift results must be sign-extended to U64.");

HwModule srliwGenericModule = srliwGenericDesign.Modules.Single();
HwOperationNode[] srliwLogicalShifts = srliwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "lshr32_mask5").ToArray();
Check(srliwLogicalShifts.Length == 1, "Generic SRLIW must emit exactly one logical 32-bit masked shift.");
string srliwShiftId = srliwLogicalShifts[0].Id;
HwDesign srliwArithmeticShiftMutant = srliwGenericDesign with
{
    Modules = srliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            operation.Id == srliwShiftId ? operation with { Opcode = "ashr32_mask5" } : node).ToArray()
    }).ToArray()
};
Check(srliwOp1Boundaries.Any(op1 => srliwCountBoundaries.Any(count =>
        (ulong)Evaluate(srliwArithmeticShiftMutant, op1, count) != SrliwIndependentFormula(op1, count))),
    "SRLIW independent formula detects lshr32_mask5 to ashr32_mask5 mutation.");
HwConstantNode[] srliwMaskConstants = srliwGenericModule.Nodes.OfType<HwConstantNode>()
    .Where(constant => Convert.ToUInt64(constant.BitPattern, 2) == 31UL).ToArray();
Check(srliwMaskConstants.Length == 1, "Generic SRLIW must encode one exact low-five-bit mask constant.");
string srliwMaskId = srliwMaskConstants[0].Id;
HwDesign srliwMask6Mutant = srliwGenericDesign with
{
    Modules = srliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node switch
        {
            HwConstantNode constant when constant.Id == srliwMaskId =>
                constant with { BitPattern = Convert.ToString(63, 2).PadLeft(constant.Type.Width, '0') },
            HwOperationNode operation when operation.Id == srliwShiftId =>
                operation with { Opcode = "lshr32_mask6" },
            _ => node
        }).ToArray()
    }).ToArray()
};
Check(srliwOp1Boundaries.Any(op1 => srliwCountBoundaries.Any(count =>
        (ulong)Evaluate(srliwMask6Mutant, op1, count) != SrliwIndependentFormula(op1, count))),
    "SRLIW independent formula detects mask5 to mask6 mutation.");
HwOperationNode[] srliwSignExtensions = srliwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(srliwSignExtensions.Length > 0, "Generic SRLIW must sign-extend the shifted low word to U64.");
HashSet<string> srliwSignExtensionIds = srliwSignExtensions.Select(operation => operation.Id)
    .ToHashSet(StringComparer.Ordinal);
HwDesign srliwZeroExtensionMutant = srliwGenericDesign with
{
    Modules = srliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            srliwSignExtensionIds.Contains(operation.Id) ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(srliwOp1Boundaries.Any(op1 => srliwCountBoundaries.Any(count =>
        (ulong)Evaluate(srliwZeroExtensionMutant, op1, count) != SrliwIndependentFormula(op1, count))),
    "SRLIW independent formula detects replacement of final sign extension with zero extension.");

string srliwRenamedName = srliwName + "Renamed";
byte[] srliwRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(srliwName, srliwRenamedName, StringComparison.Ordinal));
const string srliwRenamedAssembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedSrliw";
PinnedRoslynCandidateInputs srliwRenamedInputs = new(addiwGoldenSourcePath,
    srliwRenamedAssembly,
    [(addiwGoldenSourcePath, srliwRenamedSource, Sha(srliwRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation srliwRenamedCompilation = CompilePinned(srliwRenamedInputs);
Check(!srliwRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed SRLIW exact-body C# source has compilation errors.");
IMethodSymbol srliwRenamedSymbol = srliwRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(srliwRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource srliwRenamedIdentity = srliwSourceIdentity with
{
    Member = srliwRenamedName,
    Assembly = srliwRenamedAssembly,
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
        srliwRenamedCompilation.SyntaxTrees.Single())
};
srliwRenamedIdentity = srliwRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        srliwRenamedSymbol, srliwRenamedIdentity, srliwRenamedIdentity.SourceDigest)
};
HardwareBindingEntry srliwRenamedBinding = srliwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-srliw-renamed",
    Source = srliwRenamedIdentity,
    Hardware = srliwGenericBinding.Hardware with { ModuleName = "test_pinned_golden_srliw_renamed" }
};
HardwareFrontendResult srliwRenamedGeneric = Extract(srliwRenamedInputs, srliwRenamedBinding, pins);
Check(srliwRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      srliwRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on the SRLIW method name: " +
    string.Join(" | ", srliwRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(srliwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(srliwRenamedGeneric.CandidateDesign!, row[0], unchecked((long)row[1])) == row[2],
        "Renamed generic SRLIW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileShiftRightLogicalWordImmediate(
        addiwGoldenSource, srliwSpecializedBinding with { Source = srliwRenamedIdentity },
        srliwManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact SRLIW binder accepted a renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 SRLIW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {srliwPinnedVectorCount} actual-PE vectors + {srliwBoundaryVectors} signed/high-bit boundaries; lshr/ashr, mask6, and sext/zext mutations detected; renamed generic body admitted and specialized exact binder refused it.");

const string slliwName = "ShiftLeftWordImmediate";
string slliwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/shiftleft-word-immediate-golden-20261124");
string slliwVectorPath = System.IO.Path.Combine(slliwEvidenceRoot, "output/golden-vectors.txt");
byte[] slliwVectorBytes = File.ReadAllBytes(slliwVectorPath);
Check(Sha(slliwVectorBytes) == "6417035f49ef1506eea45bf9274a8b3c2fddd97c25f2815dd0ef15fe6db7b5ff",
    "Pinned SLLIW actual-PE vector bytes changed.");
using JsonDocument slliwOracleMetadata = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(slliwEvidenceRoot, "oracle.json")));
Check(slliwOracleMetadata.RootElement.GetProperty("method").GetString() == slliwName &&
      slliwOracleMetadata.RootElement.GetProperty("token").GetString() == "0x0600183c" &&
      slliwOracleMetadata.RootElement.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      slliwOracleMetadata.RootElement.GetProperty("count").GetInt32() == 8362 &&
      slliwOracleMetadata.RootElement.GetProperty("peSha256").GetString() == Sha(addiwGoldenPeBytes),
    "Pinned SLLIW actual-PE oracle identity changed.");
IMethodSymbol slliwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(slliwName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(addiwGoldenParameters, StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource slliwSourceIdentity = addiwGoldenSourceIdentity with { Member = slliwName };
string slliwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
slliwSourceIdentity = slliwSourceIdentity with
{
    SourceDigest = slliwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        slliwMethodSymbol, slliwSourceIdentity, slliwTreeDigest)
};
HardwareBindingEntry slliwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-slliw-generic",
    Source = slliwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-slliw-generic",
        ModuleName = "test_pinned_golden_slliw"
    }
};
HardwareFrontendResult slliwGeneric = Extract(addiwGoldenPeContextInputs, slliwGenericBinding, pins);
Check(slliwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      slliwGeneric.CandidateDesign is not null,
    "Generic SLLIW Roslyn candidate refused: " +
    string.Join(" | ", slliwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign slliwGenericDesign = slliwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(slliwGenericDesign).Accepted,
    "Generic SLLIW Roslyn candidate failed strict HWIR validation.");
MethodInfo slliwGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(slliwName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(slliwGoldenMethod.MetadataToken == 0x0600183c &&
      slliwGoldenMethod.ReturnType == typeof(ulong) &&
      slliwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(long)]),
    "Pinned SLLIW PE MethodDef signature changed.");
Func<ulong, long, ulong> slliwGoldenDelegate =
    slliwGoldenMethod.CreateDelegate<Func<ulong, long, ulong>>();
Func<ulong, long, ulong> slliwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(slliwName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, long, ulong>>();
HardwareBindingsManifest slliwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(slliwEvidenceRoot, "input/shiftleft-word-immediate.bindings.v0.2.json"));
HardwareBindingEntry slliwSpecializedBinding = slliwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.shiftleftwordimmediate.v1");
GoldenAddWordCandidate slliwSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftLeftWordImmediate(addiwGoldenSource, slliwSpecializedBinding,
        slliwManifest.Toolchain);
HwDesign slliwSpecializedDesign = slliwSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(slliwSpecializedDesign).Accepted,
    "Specialized SLLIW Golden candidate failed strict HWIR validation.");
int slliwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(slliwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && slliwGoldenDelegate(row[0], unchecked((long)row[1])) == row[2],
        $"Pinned SLLIW PE/vector oracle mismatch at vector {slliwPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(slliwGenericDesign, row[0], unchecked((long)row[1]));
    ulong specialized = (ulong)Evaluate(slliwSpecializedDesign, row[0], unchecked((long)row[1]));
    ulong sourceOracle = slliwSourceOracle(row[0], unchecked((long)row[1]));
    Check(generic == row[2] && specialized == row[2] && sourceOracle == row[2],
        $"SLLIW generic/specialized/source C# parity mismatch at pinned PE vector {slliwPinnedVectorCount}.");
    slliwPinnedVectorCount++;
}
Check(slliwPinnedVectorCount == 8362,
    $"Expected 8,362 pinned SLLIW PE vectors; found {slliwPinnedVectorCount}.");
static ulong SlliwIndependentFormula(ulong op1, long signedImmediate)
{
    uint low32 = unchecked((uint)op1);
    int shift = (int)(unchecked((ulong)signedImmediate) & 31UL);
    uint shifted = unchecked(low32 << shift);
    return unchecked((ulong)(long)unchecked((int)shifted));
}
ulong[] slliwOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL,
    0xffffffffUL, 0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
long[] slliwCountBoundaries = [0, 1, 2, 15, 16, 30, 31, 32, 33, 63, 64,
    -1, -2, -31, -32, long.MinValue, long.MaxValue];
int slliwBoundaryVectors = 0;
foreach (ulong op1 in slliwOp1Boundaries)
foreach (long count in slliwCountBoundaries)
{
    ulong expected = SlliwIndependentFormula(op1, count);
    Check((ulong)Evaluate(slliwGenericDesign, op1, count) == expected &&
          (ulong)Evaluate(slliwSpecializedDesign, op1, count) == expected &&
          slliwGoldenDelegate(op1, count) == expected && slliwSourceOracle(op1, count) == expected,
        $"SLLIW boundary mismatch op1=0x{op1:x16}, immediate={count}.");
    slliwBoundaryVectors++;
}

HwModule slliwGenericModule = slliwGenericDesign.Modules.Single();
HwOperationNode[] slliwLeftShifts = slliwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "shl32_mask5").ToArray();
Check(slliwLeftShifts.Length == 1, "Generic SLLIW must emit exactly one 32-bit masked left shift.");
string slliwShiftId = slliwLeftShifts[0].Id;
HwDesign slliwRightShiftMutant = slliwGenericDesign with
{
    Modules = slliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            operation.Id == slliwShiftId ? operation with { Opcode = "lshr32_mask5" } : node).ToArray()
    }).ToArray()
};
Check(slliwOp1Boundaries.Any(op1 => slliwCountBoundaries.Any(count =>
        (ulong)Evaluate(slliwRightShiftMutant, op1, count) != SlliwIndependentFormula(op1, count))),
    "SLLIW independent formula detects shl32_mask5 to lshr32_mask5 mutation.");
HwConstantNode[] slliwMaskConstants = slliwGenericModule.Nodes.OfType<HwConstantNode>()
    .Where(constant => Convert.ToUInt64(constant.BitPattern, 2) == 31UL).ToArray();
Check(slliwMaskConstants.Length == 1, "Generic SLLIW must encode one exact low-five-bit mask constant.");
string slliwMaskId = slliwMaskConstants[0].Id;
HwDesign slliwMask6Mutant = slliwGenericDesign with
{
    Modules = slliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node switch
        {
            HwConstantNode constant when constant.Id == slliwMaskId =>
                constant with { BitPattern = Convert.ToString(63, 2).PadLeft(constant.Type.Width, '0') },
            HwOperationNode operation when operation.Id == slliwShiftId =>
                operation with { Opcode = "shl32_mask6" },
            _ => node
        }).ToArray()
    }).ToArray()
};
Check(slliwOp1Boundaries.Any(op1 => slliwCountBoundaries.Any(count =>
        (ulong)Evaluate(slliwMask6Mutant, op1, count) != SlliwIndependentFormula(op1, count))),
    "SLLIW independent formula detects mask5 to mask6 mutation.");
HwOperationNode[] slliwSignExtensions = slliwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(slliwSignExtensions.Length > 0, "Generic SLLIW must sign-extend the shifted low word to U64.");
HashSet<string> slliwSignExtensionIds = slliwSignExtensions.Select(operation => operation.Id)
    .ToHashSet(StringComparer.Ordinal);
HwDesign slliwZeroExtensionMutant = slliwGenericDesign with
{
    Modules = slliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            slliwSignExtensionIds.Contains(operation.Id) ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(slliwOp1Boundaries.Any(op1 => slliwCountBoundaries.Any(count =>
        (ulong)Evaluate(slliwZeroExtensionMutant, op1, count) != SlliwIndependentFormula(op1, count))),
    "SLLIW independent formula detects replacement of final sign extension with zero extension.");
HwOperationNode[] slliwLowWordTruncations = slliwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "trunc" && operation.Operands.Count == 1 &&
        operation.Operands[0] == "op1" && operation.ResultType.Width == 32).ToArray();
Check(slliwLowWordTruncations.Length == 1,
    "Generic SLLIW must truncate op1 to the low 32-bit word exactly once.");
string slliwLowWordTruncationId = slliwLowWordTruncations[0].Id;
string slliwWrongLowWordPort = slliwGenericModule.Ports
    .Single(port => port.Direction == HwPortDirection.Input && port.Name != "op1").Name;
HwDesign slliwWrongLowWordMutant = slliwGenericDesign with
{
    Modules = slliwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            operation.Id == slliwLowWordTruncationId ? operation with { Operands = [slliwWrongLowWordPort] } : node).ToArray()
    }).ToArray()
};
Check(slliwOp1Boundaries.Any(op1 => slliwCountBoundaries.Any(count =>
        (ulong)Evaluate(slliwWrongLowWordMutant, op1, count) != SlliwIndependentFormula(op1, count))),
    "SLLIW independent formula detects wrong-lowword source mutation.");

string slliwRenamedName = slliwName + "Renamed";
byte[] slliwRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(slliwName, slliwRenamedName, StringComparison.Ordinal));
const string slliwRenamedAssembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedSlliw";
PinnedRoslynCandidateInputs slliwRenamedInputs = new(addiwGoldenSourcePath,
    slliwRenamedAssembly,
    [(addiwGoldenSourcePath, slliwRenamedSource, Sha(slliwRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation slliwRenamedCompilation = CompilePinned(slliwRenamedInputs);
Check(!slliwRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed SLLIW exact-body C# source has compilation errors.");
IMethodSymbol slliwRenamedSymbol = slliwRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(slliwRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource slliwRenamedIdentity = slliwSourceIdentity with
{
    Member = slliwRenamedName,
    Assembly = slliwRenamedAssembly,
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
        slliwRenamedCompilation.SyntaxTrees.Single())
};
slliwRenamedIdentity = slliwRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(
        slliwRenamedSymbol, slliwRenamedIdentity, slliwRenamedIdentity.SourceDigest)
};
HardwareBindingEntry slliwRenamedBinding = slliwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-slliw-renamed",
    Source = slliwRenamedIdentity,
    Hardware = slliwGenericBinding.Hardware with { ModuleName = "test_pinned_golden_slliw_renamed" }
};
HardwareFrontendResult slliwRenamedGeneric = Extract(slliwRenamedInputs, slliwRenamedBinding, pins);
Check(slliwRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      slliwRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on the SLLIW method name: " +
    string.Join(" | ", slliwRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(slliwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(slliwRenamedGeneric.CandidateDesign!, row[0], unchecked((long)row[1])) == row[2],
        "Renamed generic SLLIW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileShiftLeftWordImmediate(
        addiwGoldenSource, slliwSpecializedBinding with { Source = slliwRenamedIdentity },
        slliwManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact SLLIW binder accepted a renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 SLLIW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {slliwPinnedVectorCount} actual-PE vectors + {slliwBoundaryVectors} signed/high-bit boundaries; shl/lshr, mask6, sext/zext and wrong-lowword mutations detected; renamed generic body admitted and specialized exact binder refused it.");

const string sllwName = "ShiftLeftWord";
string sllwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/shiftleft-word-20261124-sllw");
string sllwVectorPath = System.IO.Path.Combine(sllwEvidenceRoot, "output/golden-vectors.txt");
byte[] sllwVectorBytes = File.ReadAllBytes(sllwVectorPath);
Check(Sha(sllwVectorBytes) == "7667460badb1cf6225e495f7235c626742e6c61f276b3a31256d5de4271106dd",
    "Pinned SLLW actual-PE vector bytes changed.");
using JsonDocument sllwReceipt = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(sllwEvidenceRoot, "receipt.json")));
JsonElement sllwGolden = sllwReceipt.RootElement.GetProperty("golden");
Check(sllwReceipt.RootElement.GetProperty("operation").GetString() == "ShiftLeftWord (SLLW)" &&
      sllwGolden.GetProperty("methodDef").GetString() == "0x0600183b" &&
      sllwGolden.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      sllwGolden.GetProperty("signature").GetString() == "UInt64(UInt64,UInt64)" &&
      sllwGolden.GetProperty("sourceSha256").GetString() == Sha(addiwGoldenSource) &&
      sllwGolden.GetProperty("peSha256").GetString() == Sha(addiwGoldenPeBytes) &&
      sllwReceipt.RootElement.GetProperty("vectors").GetProperty("count").GetInt32() == 8372 &&
      sllwReceipt.RootElement.GetProperty("vectors").GetProperty("vectorSha256").GetString() == Sha(sllwVectorBytes),
    "Pinned SLLW Golden receipt/source/PE/vector identity changed.");
IMethodSymbol sllwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(sllwName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource sllwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = sllwName,
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
string sllwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
sllwSourceIdentity = sllwSourceIdentity with
{
    SourceDigest = sllwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(sllwMethodSymbol,
        sllwSourceIdentity, sllwTreeDigest)
};
HardwareBindingEntry sllwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-sllw-generic",
    Source = sllwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-sllw-generic",
        ModuleName = "test_pinned_golden_sllw"
    }
};
HardwareFrontendResult sllwGeneric = Extract(addiwGoldenPeContextInputs, sllwGenericBinding, pins);
Check(sllwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && sllwGeneric.CandidateDesign is not null,
    "Generic SLLW Roslyn candidate refused: " +
    string.Join(" | ", sllwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign sllwGenericDesign = sllwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(sllwGenericDesign).Accepted,
    "Generic SLLW Roslyn candidate failed strict HWIR validation.");
MethodInfo sllwGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(sllwName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(sllwGoldenMethod.MetadataToken == 0x0600183b && sllwGoldenMethod.ReturnType == typeof(ulong) &&
      sllwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned SLLW PE MethodDef signature changed.");
Func<ulong, ulong, ulong> sllwGoldenDelegate = sllwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> sllwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(sllwName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
HardwareBindingsManifest sllwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(sllwEvidenceRoot, "input/shiftleft-word.bindings.v0.2.json"));
HardwareBindingEntry sllwSpecializedBinding = sllwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.shiftleftword.v1");
GoldenAddWordCandidate sllwSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftLeftWord(addiwGoldenSource, sllwSpecializedBinding, sllwManifest.Toolchain);
HwDesign sllwSpecializedDesign = sllwSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(sllwSpecializedDesign).Accepted,
    "Specialized SLLW Golden candidate failed strict HWIR validation.");
int sllwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(sllwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && sllwGoldenDelegate(row[0], row[1]) == row[2],
        $"Pinned SLLW PE/vector oracle mismatch at vector {sllwPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(sllwGenericDesign, row[0], row[1]);
    ulong specialized = (ulong)Evaluate(sllwSpecializedDesign, row[0], row[1]);
    Check(generic == row[2] && specialized == row[2] && sllwSourceOracle(row[0], row[1]) == row[2],
        $"SLLW generic/specialized/source C# parity mismatch at pinned PE vector {sllwPinnedVectorCount}.");
    sllwPinnedVectorCount++;
}
Check(sllwPinnedVectorCount == 8372, $"Expected 8,372 pinned SLLW PE vectors; found {sllwPinnedVectorCount}.");
static ulong SllwIndependentFormula(ulong op1, ulong op2)
{
    uint low32 = unchecked((uint)op1);
    uint shifted = unchecked(low32 << (int)(op2 & 31UL));
    return unchecked((ulong)(long)unchecked((int)shifted));
}
ulong[] sllwOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
ulong[] sllwCountBoundaries = [0, 1, 2, 15, 16, 30, 31, 32, 33, 63, 64,
    0x8000000000000000UL, 0xffffffffffffffffUL];
int sllwBoundaryVectors = 0;
foreach (ulong op1 in sllwOp1Boundaries)
foreach (ulong count in sllwCountBoundaries)
{
    ulong expected = SllwIndependentFormula(op1, count);
    Check((ulong)Evaluate(sllwGenericDesign, op1, count) == expected &&
          (ulong)Evaluate(sllwSpecializedDesign, op1, count) == expected &&
          sllwGoldenDelegate(op1, count) == expected && sllwSourceOracle(op1, count) == expected,
        $"SLLW boundary mismatch op1=0x{op1:x16}, op2=0x{count:x16}.");
    sllwBoundaryVectors++;
}
HwModule sllwGenericModule = sllwGenericDesign.Modules.Single();
HwOperationNode[] sllwShifts = sllwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "shl32_mask5").ToArray();
Check(sllwShifts.Length == 1, "Generic SLLW must emit exactly one 32-bit masked left shift.");
string sllwShiftId = sllwShifts[0].Id;
HwDesign sllwLogicalRightMutant = sllwGenericDesign with
{
    Modules = sllwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == sllwShiftId
            ? operation with { Opcode = "lshr32_mask5" } : node).ToArray()
    }).ToArray()
};
Check(sllwOp1Boundaries.Any(op1 => sllwCountBoundaries.Any(count =>
        (ulong)Evaluate(sllwLogicalRightMutant, op1, count) != SllwIndependentFormula(op1, count))),
    "SLLW independent oracle detects left/right shift mutation.");
HwConstantNode[] sllwMaskConstants = sllwGenericModule.Nodes.OfType<HwConstantNode>()
    .Where(constant => Convert.ToUInt64(constant.BitPattern, 2) == 31UL).ToArray();
Check(sllwMaskConstants.Length == 1, "Generic SLLW must encode one exact low-five-bit mask constant.");
string sllwMaskId = sllwMaskConstants[0].Id;
HwDesign sllwMask6Mutant = sllwGenericDesign with
{
    Modules = sllwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node switch
        {
            HwConstantNode constant when constant.Id == sllwMaskId =>
                constant with { BitPattern = Convert.ToString(63, 2).PadLeft(constant.Type.Width, '0') },
            HwOperationNode operation when operation.Id == sllwShiftId => operation with { Opcode = "shl32_mask6" },
            _ => node
        }).ToArray()
    }).ToArray()
};
Check(sllwOp1Boundaries.Any(op1 => sllwCountBoundaries.Any(count =>
        (ulong)Evaluate(sllwMask6Mutant, op1, count) != SllwIndependentFormula(op1, count))),
    "SLLW independent oracle detects mask5 to mask6 mutation.");
HwOperationNode[] sllwExtensions = sllwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(sllwExtensions.Length > 0, "Generic SLLW must sign-extend the shifted low word to U64.");
HashSet<string> sllwExtensionIds = sllwExtensions.Select(operation => operation.Id).ToHashSet(StringComparer.Ordinal);
HwDesign sllwZeroExtendMutant = sllwGenericDesign with
{
    Modules = sllwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && sllwExtensionIds.Contains(operation.Id)
            ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(sllwOp1Boundaries.Any(op1 => sllwCountBoundaries.Any(count =>
        (ulong)Evaluate(sllwZeroExtendMutant, op1, count) != SllwIndependentFormula(op1, count))),
    "SLLW independent oracle detects zero-extension mutation.");
HwOperationNode[] sllwTruncations = sllwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "trunc" && operation.Operands.Count == 1 &&
        operation.Operands[0] == "op1" && operation.ResultType.Width == 32).ToArray();
Check(sllwTruncations.Length == 1, "Generic SLLW must truncate op1 to the low word exactly once.");
string sllwAlternatePort = sllwGenericModule.Ports
    .Single(port => port.Direction == HwPortDirection.Input && port.Name != "op1").Name;
HwDesign sllwWrongLowWordMutant = sllwGenericDesign with
{
    Modules = sllwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == sllwTruncations[0].Id
            ? operation with { Operands = [sllwAlternatePort] } : node).ToArray()
    }).ToArray()
};
Check(sllwOp1Boundaries.Any(op1 => sllwCountBoundaries.Any(count =>
        (ulong)Evaluate(sllwWrongLowWordMutant, op1, count) != SllwIndependentFormula(op1, count))),
    "SLLW independent oracle detects wrong-lowword mutation.");
string sllwRenamedName = sllwName + "Renamed";
byte[] sllwRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(sllwName, sllwRenamedName, StringComparison.Ordinal));
const string sllwRenamedAssembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedSllw";
PinnedRoslynCandidateInputs sllwRenamedInputs = new(addiwGoldenSourcePath, sllwRenamedAssembly,
    [(addiwGoldenSourcePath, sllwRenamedSource, Sha(sllwRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation sllwRenamedCompilation = CompilePinned(sllwRenamedInputs);
Check(!sllwRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed SLLW body source has compilation errors.");
IMethodSymbol sllwRenamedSymbol = sllwRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(sllwRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource sllwRenamedIdentity = sllwSourceIdentity with
{
    Member = sllwRenamedName,
    Assembly = sllwRenamedAssembly,
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(sllwRenamedCompilation.SyntaxTrees.Single())
};
sllwRenamedIdentity = sllwRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(sllwRenamedSymbol,
        sllwRenamedIdentity, sllwRenamedIdentity.SourceDigest)
};
HardwareBindingEntry sllwRenamedBinding = sllwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-sllw-renamed",
    Source = sllwRenamedIdentity,
    Hardware = sllwGenericBinding.Hardware with { ModuleName = "test_pinned_golden_sllw_renamed" }
};
HardwareFrontendResult sllwRenamedGeneric = Extract(sllwRenamedInputs, sllwRenamedBinding, pins);
Check(sllwRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sllwRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on SLLW method name: " +
    string.Join(" | ", sllwRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(sllwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(sllwRenamedGeneric.CandidateDesign!, row[0], row[1]) == row[2],
        "Renamed generic SLLW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileShiftLeftWord(addiwGoldenSource,
        sllwSpecializedBinding with { Source = sllwRenamedIdentity }, sllwManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact SLLW binder accepted renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 SLLW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {sllwPinnedVectorCount} actual-PE vectors + {sllwBoundaryVectors} high/sign-bit boundaries; shift, mask6, sext/zext and wrong-lowword mutations detected; renamed generic body admitted and specialized exact binder refused it.");
const string srlwName = "ShiftRightLogicalWord";
string srlwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/shiftright-logical-word-20261124-srlw");
string srlwVectorPath = System.IO.Path.Combine(srlwEvidenceRoot, "output/golden-vectors.txt");
byte[] srlwVectorBytes = File.ReadAllBytes(srlwVectorPath);
Check(Sha(srlwVectorBytes) == "c2e6c560475ba752bc6199d5119edbb87577471409516cb92e893fee56d98335",
    "Pinned SRLW actual-PE vector bytes changed.");
using JsonDocument srlwReceipt = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(srlwEvidenceRoot, "receipt.json")));
JsonElement srlwGolden = srlwReceipt.RootElement.GetProperty("golden");
Check(srlwReceipt.RootElement.GetProperty("operation").GetString() == "ShiftRightLogicalWord (SRLW)" &&
      srlwGolden.GetProperty("methodDef").GetString() == "0x0600183f" &&
      srlwGolden.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      srlwGolden.GetProperty("signature").GetString() == "UInt64(UInt64,UInt64)" &&
      srlwGolden.GetProperty("sourceSha256").GetString() == Sha(addiwGoldenSource) &&
      srlwGolden.GetProperty("peSha256").GetString() == Sha(addiwGoldenPeBytes) &&
      srlwReceipt.RootElement.GetProperty("vectors").GetProperty("count").GetInt32() == 8372 &&
      srlwReceipt.RootElement.GetProperty("vectors").GetProperty("vectorSha256").GetString() == Sha(srlwVectorBytes),
    "Pinned SRLW Golden receipt/source/PE/vector identity changed.");
IMethodSymbol srlwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(srlwName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource srlwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = srlwName,
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
string srlwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
srlwSourceIdentity = srlwSourceIdentity with
{
    SourceDigest = srlwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(srlwMethodSymbol,
        srlwSourceIdentity, srlwTreeDigest)
};
HardwareBindingEntry srlwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-srlw-generic",
    Source = srlwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-srlw-generic",
        ModuleName = "test_pinned_golden_srlw"
    }
};
HardwareFrontendResult srlwGeneric = Extract(addiwGoldenPeContextInputs, srlwGenericBinding, pins);
Check(srlwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && srlwGeneric.CandidateDesign is not null,
    "Generic SRLW Roslyn candidate refused: " +
    string.Join(" | ", srlwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign srlwGenericDesign = srlwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(srlwGenericDesign).Accepted,
    "Generic SRLW Roslyn candidate failed strict HWIR validation.");
MethodInfo srlwGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(srlwName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(srlwGoldenMethod.MetadataToken == 0x0600183f && srlwGoldenMethod.ReturnType == typeof(ulong) &&
      srlwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned SRLW PE MethodDef signature changed.");
Func<ulong, ulong, ulong> srlwGoldenDelegate = srlwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> srlwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(srlwName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
HardwareBindingsManifest srlwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(srlwEvidenceRoot, "input/shiftright-logical-word.bindings.v0.2.json"));
HardwareBindingEntry srlwSpecializedBinding = srlwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.shiftrightlogicalword.v1");
GoldenAddWordCandidate srlwSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftRightLogicalWord(addiwGoldenSource, srlwSpecializedBinding, srlwManifest.Toolchain);
HwDesign srlwSpecializedDesign = srlwSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(srlwSpecializedDesign).Accepted,
    "Specialized SRLW Golden candidate failed strict HWIR validation.");
int srlwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(srlwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && srlwGoldenDelegate(row[0], row[1]) == row[2],
        $"Pinned SRLW PE/vector oracle mismatch at vector {srlwPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(srlwGenericDesign, row[0], row[1]);
    ulong specialized = (ulong)Evaluate(srlwSpecializedDesign, row[0], row[1]);
    Check(generic == row[2] && specialized == row[2] && srlwSourceOracle(row[0], row[1]) == row[2],
        $"SRLW generic/specialized/source C# parity mismatch at pinned PE vector {srlwPinnedVectorCount}.");
    srlwPinnedVectorCount++;
}
Check(srlwPinnedVectorCount == 8372, $"Expected 8,372 pinned SRLW PE vectors; found {srlwPinnedVectorCount}.");
static ulong SrlwIndependentFormula(ulong op1, ulong op2)
{
    uint low32 = unchecked((uint)op1);
    uint shifted = low32 >> (int)(op2 & 31UL);
    return unchecked((ulong)(long)unchecked((int)shifted));
}
ulong[] srlwOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
ulong[] srlwCountBoundaries = [0, 1, 2, 15, 16, 30, 31, 32, 33, 63, 64,
    0x8000000000000000UL, 0xffffffffffffffffUL];
int srlwBoundaryVectors = 0;
foreach (ulong op1 in srlwOp1Boundaries)
foreach (ulong count in srlwCountBoundaries)
{
    ulong expected = SrlwIndependentFormula(op1, count);
    Check((ulong)Evaluate(srlwGenericDesign, op1, count) == expected &&
          (ulong)Evaluate(srlwSpecializedDesign, op1, count) == expected &&
          srlwGoldenDelegate(op1, count) == expected && srlwSourceOracle(op1, count) == expected,
        $"SRLW boundary mismatch op1=0x{op1:x16}, op2=0x{count:x16}.");
    srlwBoundaryVectors++;
}
HwModule srlwGenericModule = srlwGenericDesign.Modules.Single();
HwOperationNode[] srlwShifts = srlwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "lshr32_mask5").ToArray();
Check(srlwShifts.Length == 1, "Generic SRLW must emit exactly one 32-bit masked logical right shift.");
string srlwShiftId = srlwShifts[0].Id;
HwDesign srlwLogicalRightMutant = srlwGenericDesign with
{
    Modules = srlwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == srlwShiftId
            ? operation with { Opcode = "ashr32_mask5" } : node).ToArray()
    }).ToArray()
};
Check(srlwOp1Boundaries.Any(op1 => srlwCountBoundaries.Any(count =>
        (ulong)Evaluate(srlwLogicalRightMutant, op1, count) != SrlwIndependentFormula(op1, count))),
    "SRLW independent oracle detects logical/arithmetic shift mutation.");
HwConstantNode[] srlwMaskConstants = srlwGenericModule.Nodes.OfType<HwConstantNode>()
    .Where(constant => Convert.ToUInt64(constant.BitPattern, 2) == 31UL).ToArray();
Check(srlwMaskConstants.Length == 1, "Generic SRLW must encode one exact low-five-bit mask constant.");
string srlwMaskId = srlwMaskConstants[0].Id;
HwDesign srlwMask6Mutant = srlwGenericDesign with
{
    Modules = srlwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node switch
        {
            HwConstantNode constant when constant.Id == srlwMaskId =>
                constant with { BitPattern = Convert.ToString(63, 2).PadLeft(constant.Type.Width, '0') },
            HwOperationNode operation when operation.Id == srlwShiftId => operation with { Opcode = "lshr32_mask6" },
            _ => node
        }).ToArray()
    }).ToArray()
};
Check(srlwOp1Boundaries.Any(op1 => srlwCountBoundaries.Any(count =>
        (ulong)Evaluate(srlwMask6Mutant, op1, count) != SrlwIndependentFormula(op1, count))),
    "SRLW independent oracle detects mask5 to mask6 mutation.");
HwOperationNode[] srlwExtensions = srlwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(srlwExtensions.Length > 0, "Generic SRLW must sign-extend the shifted low word to U64.");
HashSet<string> srlwExtensionIds = srlwExtensions.Select(operation => operation.Id).ToHashSet(StringComparer.Ordinal);
HwDesign srlwZeroExtendMutant = srlwGenericDesign with
{
    Modules = srlwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && srlwExtensionIds.Contains(operation.Id)
            ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(srlwOp1Boundaries.Any(op1 => srlwCountBoundaries.Any(count =>
        (ulong)Evaluate(srlwZeroExtendMutant, op1, count) != SrlwIndependentFormula(op1, count))),
    "SRLW independent oracle detects zero-extension mutation.");
HwOperationNode[] srlwTruncations = srlwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "trunc" && operation.Operands.Count == 1 &&
        operation.Operands[0] == "op1" && operation.ResultType.Width == 32).ToArray();
Check(srlwTruncations.Length == 1, "Generic SRLW must truncate op1 to the low word exactly once.");
string srlwAlternatePort = srlwGenericModule.Ports
    .Single(port => port.Direction == HwPortDirection.Input && port.Name != "op1").Name;
HwDesign srlwWrongLowWordMutant = srlwGenericDesign with
{
    Modules = srlwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == srlwTruncations[0].Id
            ? operation with { Operands = [srlwAlternatePort] } : node).ToArray()
    }).ToArray()
};
Check(srlwOp1Boundaries.Any(op1 => srlwCountBoundaries.Any(count =>
        (ulong)Evaluate(srlwWrongLowWordMutant, op1, count) != SrlwIndependentFormula(op1, count))),
    "SRLW independent oracle detects wrong-lowword mutation.");
string srlwRenamedName = srlwName + "Renamed";
byte[] srlwRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(srlwName, srlwRenamedName, StringComparison.Ordinal));
const string srlwRenamedAssembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedSrlw";
PinnedRoslynCandidateInputs srlwRenamedInputs = new(addiwGoldenSourcePath, srlwRenamedAssembly,
    [(addiwGoldenSourcePath, srlwRenamedSource, Sha(srlwRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation srlwRenamedCompilation = CompilePinned(srlwRenamedInputs);
Check(!srlwRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed SRLW body source has compilation errors.");
IMethodSymbol srlwRenamedSymbol = srlwRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(srlwRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource srlwRenamedIdentity = srlwSourceIdentity with
{
    Member = srlwRenamedName,
    Assembly = srlwRenamedAssembly,
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(srlwRenamedCompilation.SyntaxTrees.Single())
};
srlwRenamedIdentity = srlwRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(srlwRenamedSymbol,
        srlwRenamedIdentity, srlwRenamedIdentity.SourceDigest)
};
HardwareBindingEntry srlwRenamedBinding = srlwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-srlw-renamed",
    Source = srlwRenamedIdentity,
    Hardware = srlwGenericBinding.Hardware with { ModuleName = "test_pinned_golden_srlw_renamed" }
};
HardwareFrontendResult srlwRenamedGeneric = Extract(srlwRenamedInputs, srlwRenamedBinding, pins);
Check(srlwRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      srlwRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on SRLW method name: " +
    string.Join(" | ", srlwRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(srlwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(srlwRenamedGeneric.CandidateDesign!, row[0], row[1]) == row[2],
        "Renamed generic SRLW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileShiftRightLogicalWord(addiwGoldenSource,
        srlwSpecializedBinding with { Source = srlwRenamedIdentity }, srlwManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact SRLW binder accepted renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 SRLW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {srlwPinnedVectorCount} actual-PE vectors + {srlwBoundaryVectors} high/sign-bit boundaries; shift, mask6, sext/zext and wrong-lowword mutations detected; renamed generic body admitted and specialized exact binder refused it.");
const string srawName = "ShiftRightArithmeticWord";
string srawEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/shiftright-arithmetic-word-20261124-sraw");
string srawVectorPath = System.IO.Path.Combine(srawEvidenceRoot, "output/golden-vectors.txt");
byte[] srawVectorBytes = File.ReadAllBytes(srawVectorPath);
Check(Sha(srawVectorBytes) == "708045552abfcc3911a9d146fe2ef11180f0c20a8f8d94e857499c145a6efe07",
    "Pinned SRAW actual-PE vector bytes changed.");
using JsonDocument srawReceipt = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(srawEvidenceRoot, "receipt.json")));
JsonElement srawGolden = srawReceipt.RootElement.GetProperty("golden");
Check(srawReceipt.RootElement.GetProperty("operation").GetString() == "ShiftRightArithmeticWord (SRAW)" &&
      srawGolden.GetProperty("methodDef").GetString() == "0x06001840" &&
      srawGolden.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      srawGolden.GetProperty("signature").GetString() == "UInt64(UInt64,UInt64)" &&
      srawGolden.GetProperty("sourceSha256").GetString() == Sha(addiwGoldenSource) &&
      srawGolden.GetProperty("peSha256").GetString() == Sha(addiwGoldenPeBytes) &&
      addiwGoldenSource.Length == 23334 && addiwGoldenPeBytes.Length == 5500416 &&
      srawVectorBytes.Length == 435344 &&
      srawReceipt.RootElement.GetProperty("vectors").GetProperty("count").GetInt32() == 8372 &&
      srawReceipt.RootElement.GetProperty("vectors").GetProperty("vectorSha256").GetString() == Sha(srawVectorBytes),
    "Pinned SRAW Golden receipt/source/PE/vector identity changed.");
IMethodSymbol srawMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(srawName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource srawSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = srawName,
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
string srawTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
srawSourceIdentity = srawSourceIdentity with
{
    SourceDigest = srawTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(srawMethodSymbol,
        srawSourceIdentity, srawTreeDigest)
};
HardwareBindingEntry srawGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-sraw-generic",
    Source = srawSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-sraw-generic",
        ModuleName = "test_pinned_golden_sraw"
    }
};
HardwareFrontendResult srawGeneric = Extract(addiwGoldenPeContextInputs, srawGenericBinding, pins);
Check(srawGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && srawGeneric.CandidateDesign is not null,
    "Generic SRAW Roslyn candidate refused: " +
    string.Join(" | ", srawGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign srawGenericDesign = srawGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(srawGenericDesign).Accepted,
    "Generic SRAW Roslyn candidate failed strict HWIR validation.");
MethodInfo srawGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(srawName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(srawGoldenMethod.MetadataToken == 0x06001840 && srawGoldenMethod.ReturnType == typeof(ulong) &&
      srawGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned SRAW PE MethodDef signature changed.");
Func<ulong, ulong, ulong> srawGoldenDelegate = srawGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> srawSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(srawName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
HardwareBindingsManifest srawManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(srawEvidenceRoot, "input/shiftright-arithmetic-word.bindings.v0.2.json"));
HardwareBindingEntry srawSpecializedBinding = srawManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.shiftrightarithmeticword.v1");
GoldenAddWordCandidate srawSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftRightArithmeticWord(addiwGoldenSource, srawSpecializedBinding, srawManifest.Toolchain);
HwDesign srawSpecializedDesign = srawSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(srawSpecializedDesign).Accepted,
    "Specialized SRAW Golden candidate failed strict HWIR validation.");
int srawPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(srawVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && srawGoldenDelegate(row[0], row[1]) == row[2],
        $"Pinned SRAW PE/vector oracle mismatch at vector {srawPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(srawGenericDesign, row[0], row[1]);
    ulong specialized = (ulong)Evaluate(srawSpecializedDesign, row[0], row[1]);
    Check(generic == row[2] && specialized == row[2] && srawSourceOracle(row[0], row[1]) == row[2],
        $"SRAW generic/specialized/source C# parity mismatch at pinned PE vector {srawPinnedVectorCount}.");
    srawPinnedVectorCount++;
}
Check(srawPinnedVectorCount == 8372, $"Expected 8,372 pinned SRAW PE vectors; found {srawPinnedVectorCount}.");
static ulong SrawIndependentFormula(ulong op1, ulong op2)
{
    uint low32 = unchecked((uint)op1);
    int signedLow32 = unchecked((int)low32);
    int shifted = signedLow32 >> (int)(op2 & 31UL);
    return unchecked((ulong)(long)shifted);
}
ulong[] srawOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
ulong[] srawCountBoundaries = [0, 1, 2, 15, 16, 30, 31, 32, 33, 63, 64,
    0x8000000000000000UL, 0xffffffffffffffffUL];
int srawBoundaryVectors = 0;
foreach (ulong op1 in srawOp1Boundaries)
foreach (ulong count in srawCountBoundaries)
{
    ulong expected = SrawIndependentFormula(op1, count);
    Check((ulong)Evaluate(srawGenericDesign, op1, count) == expected &&
          (ulong)Evaluate(srawSpecializedDesign, op1, count) == expected &&
          srawGoldenDelegate(op1, count) == expected && srawSourceOracle(op1, count) == expected,
        $"SRAW boundary mismatch op1=0x{op1:x16}, op2=0x{count:x16}.");
    srawBoundaryVectors++;
}
HwModule srawGenericModule = srawGenericDesign.Modules.Single();
HwOperationNode[] srawShifts = srawGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "ashr32_mask5").ToArray();
Check(srawShifts.Length == 1, "Generic SRAW must emit exactly one 32-bit masked arithmetic right shift.");
string srawShiftId = srawShifts[0].Id;
HwDesign srawLogicalRightMutant = srawGenericDesign with
{
    Modules = srawGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == srawShiftId
            ? operation with { Opcode = "lshr32_mask5" } : node).ToArray()
    }).ToArray()
};
Check(srawOp1Boundaries.Any(op1 => srawCountBoundaries.Any(count =>
        (ulong)Evaluate(srawLogicalRightMutant, op1, count) != SrawIndependentFormula(op1, count))),
    "SRAW independent oracle detects arithmetic/logical shift mutation.");
HwConstantNode[] srawMaskConstants = srawGenericModule.Nodes.OfType<HwConstantNode>()
    .Where(constant => Convert.ToUInt64(constant.BitPattern, 2) == 31UL).ToArray();
Check(srawMaskConstants.Length == 1, "Generic SRAW must encode one exact low-five-bit mask constant.");
string srawMaskId = srawMaskConstants[0].Id;
HwDesign srawMask6Mutant = srawGenericDesign with
{
    Modules = srawGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node switch
        {
            HwConstantNode constant when constant.Id == srawMaskId =>
                constant with { BitPattern = Convert.ToString(63, 2).PadLeft(constant.Type.Width, '0') },
            HwOperationNode operation when operation.Id == srawShiftId => operation with { Opcode = "ashr32_mask6" },
            _ => node
        }).ToArray()
    }).ToArray()
};
Check(srawOp1Boundaries.Any(op1 => srawCountBoundaries.Any(count =>
        (ulong)Evaluate(srawMask6Mutant, op1, count) != SrawIndependentFormula(op1, count))),
    "SRAW independent oracle detects mask5 to mask6 mutation.");
HwOperationNode[] srawExtensions = srawGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(srawExtensions.Length > 0, "Generic SRAW must sign-extend the shifted low word to U64.");
HashSet<string> srawExtensionIds = srawExtensions.Select(operation => operation.Id).ToHashSet(StringComparer.Ordinal);
HwDesign srawZeroExtendMutant = srawGenericDesign with
{
    Modules = srawGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && srawExtensionIds.Contains(operation.Id)
            ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(srawOp1Boundaries.Any(op1 => srawCountBoundaries.Any(count =>
        (ulong)Evaluate(srawZeroExtendMutant, op1, count) != SrawIndependentFormula(op1, count))),
    "SRAW independent oracle detects zero-extension mutation.");
HwOperationNode[] srawTruncations = srawGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "trunc" && operation.Operands.Count == 1 &&
        operation.Operands[0] == "op1" && operation.ResultType.Width == 32).ToArray();
Check(srawTruncations.Length == 1, "Generic SRAW must truncate op1 to the low word exactly once.");
string srawAlternatePort = srawGenericModule.Ports
    .Single(port => port.Direction == HwPortDirection.Input && port.Name != "op1").Name;
HwDesign srawWrongLowWordMutant = srawGenericDesign with
{
    Modules = srawGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == srawTruncations[0].Id
            ? operation with { Operands = [srawAlternatePort] } : node).ToArray()
    }).ToArray()
};
Check(srawOp1Boundaries.Any(op1 => srawCountBoundaries.Any(count =>
        (ulong)Evaluate(srawWrongLowWordMutant, op1, count) != SrawIndependentFormula(op1, count))),
    "SRAW independent oracle detects wrong-lowword mutation.");
string srawRenamedName = srawName + "Renamed";
byte[] srawRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(srawName, srawRenamedName, StringComparison.Ordinal));
const string srawRenamedAssembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedSraw";
PinnedRoslynCandidateInputs srawRenamedInputs = new(addiwGoldenSourcePath, srawRenamedAssembly,
    [(addiwGoldenSourcePath, srawRenamedSource, Sha(srawRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation srawRenamedCompilation = CompilePinned(srawRenamedInputs);
Check(!srawRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed SRAW body source has compilation errors.");
IMethodSymbol srawRenamedSymbol = srawRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(srawRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource srawRenamedIdentity = srawSourceIdentity with
{
    Member = srawRenamedName,
    Assembly = srawRenamedAssembly,
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(srawRenamedCompilation.SyntaxTrees.Single())
};
srawRenamedIdentity = srawRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(srawRenamedSymbol,
        srawRenamedIdentity, srawRenamedIdentity.SourceDigest)
};
HardwareBindingEntry srawRenamedBinding = srawGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-sraw-renamed",
    Source = srawRenamedIdentity,
    Hardware = srawGenericBinding.Hardware with { ModuleName = "test_pinned_golden_sraw_renamed" }
};
HardwareFrontendResult srawRenamedGeneric = Extract(srawRenamedInputs, srawRenamedBinding, pins);
Check(srawRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      srawRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on SRAW method name: " +
    string.Join(" | ", srawRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(srawVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(srawRenamedGeneric.CandidateDesign!, row[0], row[1]) == row[2],
        "Renamed generic SRAW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWord(addiwGoldenSource,
        srawSpecializedBinding with { Source = srawRenamedIdentity }, srawManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact SRAW binder accepted renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 SRAW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {srawPinnedVectorCount} actual-PE vectors + {srawBoundaryVectors} high/sign-bit boundaries; shift, mask6, sext/zext and wrong-lowword mutations detected; renamed generic body admitted and specialized exact binder refused it.");
const string mulwName = "MultiplyWord";
string mulwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/multiplyword-current-core-20261124");
string mulwVectorPath = System.IO.Path.Combine(mulwEvidenceRoot, "output/golden-vectors.txt");
byte[] mulwVectorBytes = File.ReadAllBytes(mulwVectorPath);
Check(Sha(mulwVectorBytes) == "c546ef5791760cd96042eef6a591a73cb2057d5bca20bfe48a04154eba839d8f" &&
      mulwVectorBytes.Length == 422892 && addiwGoldenSource.Length == 23334 && addiwGoldenPeBytes.Length == 5500416 &&
      Sha(addiwGoldenSource) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe" &&
      Sha(addiwGoldenPeBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0",
    "Pinned MULW source/PE/vector byte pins changed.");
IMethodSymbol mulwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(mulwName).OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
HardwareBindingSource mulwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = mulwName,
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
string mulwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
mulwSourceIdentity = mulwSourceIdentity with
{
    SourceDigest = mulwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(mulwMethodSymbol,
        mulwSourceIdentity, mulwTreeDigest)
};
HardwareBindingEntry mulwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-mulw-generic",
    Source = mulwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-mulw-generic",
        ModuleName = "test_pinned_golden_mulw"
    }
};
HardwareFrontendResult mulwGeneric = Extract(addiwGoldenPeContextInputs, mulwGenericBinding, pins);
Check(mulwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && mulwGeneric.CandidateDesign is not null,
    "Generic MULW Roslyn candidate refused: " +
    string.Join(" | ", mulwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign mulwGenericDesign = mulwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(mulwGenericDesign).Accepted,
    "Generic MULW Roslyn candidate failed strict HWIR validation.");
MethodInfo mulwGoldenMethod = sraiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod(mulwName, BindingFlags.NonPublic | BindingFlags.Static)!;
Check(sraiwGoldenAssembly.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      mulwGoldenMethod.MetadataToken == 0x06001836 && mulwGoldenMethod.ReturnType == typeof(ulong) &&
      mulwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned MULW PE MethodDef signature changed.");
Func<ulong, ulong, ulong> mulwGoldenDelegate = mulwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> mulwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod(mulwName, BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
HardwareBindingsManifest mulwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(mulwEvidenceRoot, "input/bindings.multiplyword.v0.2.json"));
HardwareBindingEntry mulwSpecializedBinding = mulwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.multiplyword.v1");
GoldenAddWordCandidate mulwSpecializedCandidate = new GoldenAddWordCandidateCompiler()
    .CompileMultiplyWord(addiwGoldenSource, mulwSpecializedBinding, mulwManifest.Toolchain);
HwDesign mulwSpecializedDesign = mulwSpecializedCandidate.ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(mulwSpecializedDesign).Accepted,
    "Specialized MULW Golden candidate failed strict HWIR validation.");
int mulwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(mulwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && mulwGoldenDelegate(row[0], row[1]) == row[2],
        $"Pinned MULW PE/vector oracle mismatch at vector {mulwPinnedVectorCount}.");
    ulong generic = (ulong)Evaluate(mulwGenericDesign, row[0], row[1]);
    ulong specialized = (ulong)Evaluate(mulwSpecializedDesign, row[0], row[1]);
    Check(generic == row[2] && specialized == row[2] && mulwSourceOracle(row[0], row[1]) == row[2],
        $"MULW generic/specialized/source C# parity mismatch at pinned PE vector {mulwPinnedVectorCount}.");
    mulwPinnedVectorCount++;
}
Check(mulwPinnedVectorCount == 8292, $"Expected 8,292 pinned MULW PE vectors; found {mulwPinnedVectorCount}.");
static ulong MulwIndependentFormula(ulong op1, ulong op2)
{
    uint product = unchecked((uint)((ulong)(uint)op1 * (uint)op2));
    return unchecked((ulong)(long)unchecked((int)product));
}
ulong[] mulwOp1Boundaries = [0UL, 1UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x1234567880000000UL, ulong.MaxValue];
ulong[] mulwOp2Boundaries = [0UL, 1UL, 2UL, 3UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x1234567880000000UL, ulong.MaxValue, 0x00000000ffffffffUL,
    0xffffffffffffffffUL, 0x8000000000000000UL, 0x7fffffffffffffffUL, 0xdeadbeefcafebabeUL,
    0x0000000100000001UL, 0xffffffff00000001UL];
int mulwBoundaryVectors = 0;
foreach (ulong op1 in mulwOp1Boundaries)
foreach (ulong op2 in mulwOp2Boundaries)
{
    ulong expected = MulwIndependentFormula(op1, op2);
    Check((ulong)Evaluate(mulwGenericDesign, op1, op2) == expected &&
          (ulong)Evaluate(mulwSpecializedDesign, op1, op2) == expected &&
          mulwGoldenDelegate(op1, op2) == expected && mulwSourceOracle(op1, op2) == expected,
        $"MULW boundary mismatch op1=0x{op1:x16}, op2=0x{op2:x16}.");
    mulwBoundaryVectors++;
}
HwModule mulwGenericModule = mulwGenericDesign.Modules.Single();
HwOperationNode[] mulwProducts = mulwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "mul").ToArray();
Check(mulwProducts.Length == 1, "Generic MULW must emit exactly one multiply operation.");
string mulwProductId = mulwProducts[0].Id;
HwDesign mulwAddMutant = mulwGenericDesign with
{
    Modules = mulwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == mulwProductId
            ? operation with { Opcode = "add" } : node).ToArray()
    }).ToArray()
};
Check(mulwOp1Boundaries.Any(op1 => mulwOp2Boundaries.Any(op2 =>
        (ulong)Evaluate(mulwAddMutant, op1, op2) != MulwIndependentFormula(op1, op2))),
    "MULW independent oracle detects multiply-to-add mutation.");
HwOperationNode[] mulwExtensions = mulwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "sext").ToArray();
Check(mulwExtensions.Length > 0, "Generic MULW must sign-extend the wrapped low product word to U64.");
HashSet<string> mulwExtensionIds = mulwExtensions.Select(operation => operation.Id).ToHashSet(StringComparer.Ordinal);
HwDesign mulwZeroExtendMutant = mulwGenericDesign with
{
    Modules = mulwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && mulwExtensionIds.Contains(operation.Id)
            ? operation with { Opcode = "zext" } : node).ToArray()
    }).ToArray()
};
Check(mulwOp1Boundaries.Any(op1 => mulwOp2Boundaries.Any(op2 =>
        (ulong)Evaluate(mulwZeroExtendMutant, op1, op2) != MulwIndependentFormula(op1, op2))),
    "MULW independent oracle detects zero-extension mutation.");
HwOperationNode[] mulwTruncations = mulwGenericModule.Nodes.OfType<HwOperationNode>()
    .Where(operation => operation.Opcode == "trunc" && operation.Operands.Count == 1 &&
        (operation.Operands[0] == "op1" || operation.Operands[0] == "op2") && operation.ResultType.Width == 32).ToArray();
Check(mulwTruncations.Length == 2, "Generic MULW must truncate both inputs to low words exactly once.");
HwOperationNode mulwWrongLowWordTarget = mulwTruncations[0];
string mulwAlternatePort = mulwGenericModule.Ports
    .Single(port => port.Direction == HwPortDirection.Input && port.Name != mulwWrongLowWordTarget.Operands[0]).Name;
HwDesign mulwWrongLowWordMutant = mulwGenericDesign with
{
    Modules = mulwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == mulwWrongLowWordTarget.Id
            ? operation with { Operands = [mulwAlternatePort] } : node).ToArray()
    }).ToArray()
};
Check(mulwOp1Boundaries.Any(op1 => mulwOp2Boundaries.Any(op2 =>
        (ulong)Evaluate(mulwWrongLowWordMutant, op1, op2) != MulwIndependentFormula(op1, op2))),
    "MULW independent oracle detects wrong-lowword source mutation.");string mulwRenamedName = mulwName + "Renamed";
byte[] mulwRenamedSource = Encoding.UTF8.GetBytes(PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource)
    .Replace(mulwName, mulwRenamedName, StringComparison.Ordinal));
const string mulwRenamedAssembly = "CW_INT06_PinnedGoldenScalarAluOps_RenamedMulw";
PinnedRoslynCandidateInputs mulwRenamedInputs = new(addiwGoldenSourcePath, mulwRenamedAssembly,
    [(addiwGoldenSourcePath, mulwRenamedSource, Sha(mulwRenamedSource))],
    [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
     ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
     ("refs/core.dll", coreBytes, Sha(coreBytes))]);
CSharpCompilation mulwRenamedCompilation = CompilePinned(mulwRenamedInputs);
Check(!mulwRenamedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "Renamed MULW body source has compilation errors.");
IMethodSymbol mulwRenamedSymbol = mulwRenamedCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers(mulwRenamedName).OfType<IMethodSymbol>().Single();
HardwareBindingSource mulwRenamedIdentity = mulwSourceIdentity with
{
    Member = mulwRenamedName,
    Assembly = mulwRenamedAssembly,
    SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(mulwRenamedCompilation.SyntaxTrees.Single())
};
mulwRenamedIdentity = mulwRenamedIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(mulwRenamedSymbol,
        mulwRenamedIdentity, mulwRenamedIdentity.SourceDigest)
};
HardwareBindingEntry mulwRenamedBinding = mulwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-mulw-renamed",
    Source = mulwRenamedIdentity,
    Hardware = mulwGenericBinding.Hardware with { ModuleName = "test_pinned_golden_mulw_renamed" }
};
HardwareFrontendResult mulwRenamedGeneric = Extract(mulwRenamedInputs, mulwRenamedBinding, pins);
Check(mulwRenamedGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      mulwRenamedGeneric.CandidateDesign is not null,
    "Generic Roslyn lowering depended on MULW method name: " +
    string.Join(" | ", mulwRenamedGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
foreach (string vectorLine in File.ReadLines(mulwVectorPath))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check((ulong)Evaluate(mulwRenamedGeneric.CandidateDesign!, row[0], row[1]) == row[2],
        "Renamed generic MULW body diverged from pinned Golden PE vector.");
}
try
{
    _ = new GoldenAddWordCandidateCompiler().CompileMultiplyWord(addiwGoldenSource,
        mulwSpecializedBinding with { Source = mulwRenamedIdentity }, mulwManifest.Toolchain);
    throw new InvalidOperationException("Specialized exact MULW binder accepted renamed method identity.");
}
catch (GoldenAddWordCandidateException exception) when (exception.Code == "HWG0602") { }
Console.WriteLine($"A10 MULW direct parity: generic IOperation, specialized Golden, pinned PE and independent compiled C# source matched {mulwPinnedVectorCount} actual-PE vectors + {mulwBoundaryVectors} high/sign-bit boundaries; multiply/add, sext/zext and wrong-lowword mutations detected; renamed generic body admitted and specialized exact binder refused it.");
// DIVW uses the generic, exact typed guarded-division profile. Keep the
// archived source/PE/vector byte identities independent of its unverified
// repository commit provenance.
string divwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/divideword-current-core-20261124");
byte[] divwVectorBytes = File.ReadAllBytes(System.IO.Path.Combine(divwEvidenceRoot,
    "actual-pinned-pe-vectors-final.txt"));
byte[] divwSourceBytes = File.ReadAllBytes(System.IO.Path.Combine(divwEvidenceRoot, "ScalarAluOps.cs"));
byte[] divwPeBytes = File.ReadAllBytes(System.IO.Path.Combine(divwEvidenceRoot, "HybridCPU_ISE.dll"));
Check(Sha(divwSourceBytes) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe" &&
      Sha(divwPeBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0" &&
      Sha(divwVectorBytes) == "7bebaa6fd19257a1f72610eae3a3173e4a45c467e7ef157209edae4cb64480c5" &&
      divwVectorBytes.Length == 442052,
    "Pinned DIVW source/PE/vector bytes changed.");
HardwareBindingSource divwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = "DivideWord",
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
IMethodSymbol divwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers("DivideWord").OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
string divwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
divwSourceIdentity = divwSourceIdentity with
{
    SourceDigest = divwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(divwMethodSymbol,
        divwSourceIdentity, divwTreeDigest)
};
HardwareBindingEntry divwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-divw-generic",
    Source = divwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-divw-generic",
        ModuleName = "test_pinned_golden_divw"
    }
};
HardwareFrontendResult divwGeneric = Extract(addiwGoldenPeContextInputs, divwGenericBinding, pins);
Check(divwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && divwGeneric.CandidateDesign is not null,
    "Generic DIVW Roslyn candidate refused: " +
    string.Join(" | ", divwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign divwGenericDesign = divwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(divwGenericDesign).Accepted,
    "Generic DIVW Roslyn candidate failed strict HWIR validation.");
MethodInfo divwGoldenMethod = addiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod("DivideWord", BindingFlags.NonPublic | BindingFlags.Static)!;
Check(divwGoldenMethod.MetadataToken == 0x06001837 &&
      divwGoldenMethod.ReturnType == typeof(ulong) &&
      divwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned DIVW PE MethodDef signature changed.");
Func<ulong, ulong, ulong> divwGoldenDelegate = divwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> divwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod("DivideWord", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
HardwareBindingsManifest divwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(divwEvidenceRoot, "DivideWord.bindings.v0.1.json"));
HardwareBindingEntry divwSpecializedBinding = divwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.divideword.v1");
HwDesign divwSpecializedDesign = new GoldenAddWordCandidateCompiler()
    .CompileDivideWord(divwSourceBytes, divwSpecializedBinding, divwManifest.Toolchain)
    .ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(divwSpecializedDesign).Accepted,
    "Specialized DIVW candidate failed strict HWIR validation.");
int divwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(System.IO.Path.Combine(divwEvidenceRoot,
             "actual-pinned-pe-vectors-final.txt")))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && divwGoldenDelegate(row[0], row[1]) == row[2],
        $"Pinned DIVW PE/vector oracle mismatch at vector {divwPinnedVectorCount}.");
    Check((ulong)Evaluate(divwGenericDesign, row[0], row[1]) == row[2] &&
          (ulong)Evaluate(divwSpecializedDesign, row[0], row[1]) == row[2] &&
          divwSourceOracle(row[0], row[1]) == row[2],
        $"DIVW generic/specialized/source parity mismatch at vector {divwPinnedVectorCount}.");
    divwPinnedVectorCount++;
}
Check(divwPinnedVectorCount == 8501, $"Expected 8,501 pinned DIVW vectors; found {divwPinnedVectorCount}.");
HwOperationNode[] divwNodes = divwGenericDesign.Modules.Single().Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "divw32_trunc0").ToArray();
Check(divwNodes.Length == 1, "Generic DIVW must authorize exactly one total signed-word divide operation.");
string divwNodeId = divwNodes[0].Id;
HwDesign divwWrongOpcode = divwGenericDesign with
{
    Modules = divwGenericDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == divwNodeId
            ? operation with { Opcode = "divuw32_divzero_ones" } : node).ToArray()
    }).ToArray()
};
Check((ulong)Evaluate(divwWrongOpcode, 0xffffffffUL, 2UL) != divwGoldenDelegate(0xffffffffUL, 2UL),
    "Independent pinned PE oracle did not detect the DIVW wrong-signedness mutation.");
string divwSourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(addiwGoldenSource);
HardwareFrontendResult CompileDivwMutation(string label, string mutatedText)
{
    Check(mutatedText != divwSourceText, $"DIVW {label} mutation fixture did not apply.");
    byte[] mutatedBytes = Encoding.UTF8.GetBytes(mutatedText);
    PinnedRoslynCandidateInputs mutatedInputs = new(addiwGoldenSourcePath,
        "CW_INT06_PinnedGoldenScalarAluOps",
        [(addiwGoldenSourcePath, mutatedBytes, Sha(mutatedBytes))],
        [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
         ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
         ("refs/core.dll", coreBytes, Sha(coreBytes))]);
    CSharpCompilation mutatedCompilation = CompilePinned(mutatedInputs);
    Check(!mutatedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
        $"Mutated DIVW {label} source failed compilation unexpectedly.");
    HardwareBindingSource mutatedIdentity = divwSourceIdentity with
    {
        SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(mutatedCompilation.SyntaxTrees.Single()),
        SymbolDigest = ""
    };
    IMethodSymbol mutatedSymbol = mutatedCompilation.GetTypeByMetadataName(addiwGoldenType)!
        .GetMembers("DivideWord").OfType<IMethodSymbol>().Single();
    mutatedIdentity = mutatedIdentity with
    {
        SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(mutatedSymbol,
            mutatedIdentity, mutatedIdentity.SourceDigest)
    };
    return Extract(mutatedInputs, divwGenericBinding with { Source = mutatedIdentity }, pins);
}
void CheckDivwMutationRefused(string label, string mutatedText)
{
    HardwareFrontendResult mutated = CompileDivwMutation(label, mutatedText);
    Check(mutated.Admission.Verdict == HwAdmissionVerdict.Refused && mutated.CandidateDesign is null,
        $"Generic DIVW profile accepted {label} mutation.");
}
CheckDivwMutationRefused("divisor-zero guard", divwSourceText.Replace("if (divisor == 0)",
    "if (divisor == 1)", StringComparison.Ordinal));
CheckDivwMutationRefused("divisor-zero return value", divwSourceText.Replace(
    "return ulong.MaxValue;", "return 0UL;", StringComparison.Ordinal));
CheckDivwMutationRefused("signed overflow guard", divwSourceText.Replace(
    "if (dividend == int.MinValue && divisor == -1)",
    "if (dividend == int.MinValue && divisor == 1)", StringComparison.Ordinal));
CheckDivwMutationRefused("signed overflow return value", divwSourceText.Replace(
    "return SignExtendWord(unchecked((uint)int.MinValue));", "return 0UL;", StringComparison.Ordinal));
string zeroGuardBlock = "            if (divisor == 0)\n            {\n                return ulong.MaxValue;\n            }\n\n";
string overflowGuardBlock = "            if (dividend == int.MinValue && divisor == -1)\n            {\n                return SignExtendWord(unchecked((uint)int.MinValue));\n            }\n\n";
CheckDivwMutationRefused("guard order", divwSourceText.Replace(zeroGuardBlock + overflowGuardBlock,
    overflowGuardBlock + zeroGuardBlock, StringComparison.Ordinal));
CheckDivwMutationRefused("low-word truncation width", divwSourceText.Replace(
    "int dividend = unchecked((int)(uint)op1);",
    "int dividend = unchecked((int)(ushort)op1);", StringComparison.Ordinal));
CheckDivwMutationRefused("final signed extension", divwSourceText.Replace(
    "return unchecked((ulong)(long)quotient);",
    "return unchecked((ulong)(uint)quotient);", StringComparison.Ordinal));
CheckDivwMutationRefused("overflow helper body", divwSourceText.Replace(
    "unchecked((ulong)(long)(int)word)", "unchecked((ulong)(uint)word)", StringComparison.Ordinal));
string divwRenamedHelperSource = divwSourceText
    .Replace("SignExtendWord(", "ExtendLowWord(", StringComparison.Ordinal);
HardwareFrontendResult divwRenamedHelper = CompileDivwMutation("renamed overflow helper", divwRenamedHelperSource);
Check(divwRenamedHelper.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      divwRenamedHelper.CandidateDesign is not null,
    "Generic DIVW profile must accept a renamed helper with the same typed sign-extension body.");
foreach ((ulong op1, ulong op2) in new (ulong, ulong)[]
         { (0UL, 0UL), (0x80000000UL, 0xffffffffUL), (0xffffffffUL, 2UL), (ulong.MaxValue, 0x80000000UL) })
    Check((ulong)Evaluate(divwRenamedHelper.CandidateDesign!, op1, op2) == divwGoldenDelegate(op1, op2),
        "Renamed DIVW overflow helper changed pinned source behavior.");
HardwareFrontendResult arbitraryDivide = Refuses("ArbitrarySignedDivide",
    "namespace GoldenShape { public static class Words { public static int ArbitrarySignedDivide(int a, int b) => a / b; } }",
    ["System.Int32", "System.Int32"], "System.Int32", 32, "signed");
Check(arbitraryDivide.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Generic frontend admitted an unrelated arbitrary signed integer division.");
Console.WriteLine($"A10 DIVW exact guarded parity: generic Roslyn, specialized HWIR, pinned PE and compiled C# source matched {divwPinnedVectorCount} vectors; altered overflow guard refused, wrong signedness mutation rejected.");

string divuwEvidenceRoot = System.IO.Path.Combine(coreRoot.FullName,
    "artifacts/processor-20261114/divideunsignedword-current-core-20261124");
byte[] divuwVectorBytes = File.ReadAllBytes(System.IO.Path.Combine(divuwEvidenceRoot,
    "actual-pinned-pe-vectors-final.txt"));
byte[] divuwSourceBytes = File.ReadAllBytes(System.IO.Path.Combine(divuwEvidenceRoot, "ScalarAluOps.cs"));
byte[] divuwPeBytes = File.ReadAllBytes(System.IO.Path.Combine(divuwEvidenceRoot, "HybridCPU_ISE.dll"));
Check(Sha(divuwSourceBytes) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe" &&
      Sha(divuwPeBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0" &&
      Sha(divuwVectorBytes) == "a9c554baca896ac84e90798bec8e37bcb16ec310282a83e1759c127899c95e58" &&
      divuwSourceBytes.Length == 23334 && divuwPeBytes.Length == 5500416 &&
      divuwVectorBytes.Length == 442052,
    "Pinned DIVUW source/PE/vector bytes changed.");
using JsonDocument divuwOracleMetadata = JsonDocument.Parse(File.ReadAllBytes(
    System.IO.Path.Combine(divuwEvidenceRoot, "oracle.json")));
Check(divuwOracleMetadata.RootElement.GetProperty("method").GetString() == "DivideUnsignedWord" &&
      divuwOracleMetadata.RootElement.GetProperty("methodDef").GetString() == "0x06001838" &&
      divuwOracleMetadata.RootElement.GetProperty("mvid").GetGuid() ==
          Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      divuwOracleMetadata.RootElement.GetProperty("sourceSha256").GetString() == Sha(divuwSourceBytes) &&
      divuwOracleMetadata.RootElement.GetProperty("peSha256").GetString() == Sha(divuwPeBytes) &&
      divuwOracleMetadata.RootElement.GetProperty("vectorOutputSha256").GetString() == Sha(divuwVectorBytes) &&
      divuwOracleMetadata.RootElement.GetProperty("vectorCount").GetInt32() == 8501,
    "Pinned DIVUW oracle method/token/MVID/byte identity changed.");
HardwareBindingSource divuwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = "DivideUnsignedWord",
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
IMethodSymbol divuwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers("DivideUnsignedWord").OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
string divuwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
divuwSourceIdentity = divuwSourceIdentity with
{
    SourceDigest = divuwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(divuwMethodSymbol,
        divuwSourceIdentity, divuwTreeDigest)
};
HardwareBindingEntry divuwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-divuw-generic",
    Source = divuwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-divuw-generic",
        ModuleName = "test_pinned_golden_divuw"
    }
};
HardwareFrontendResult divuwGeneric = Extract(addiwGoldenPeContextInputs, divuwGenericBinding, pins);
Check(divuwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && divuwGeneric.CandidateDesign is not null,
    "Generic DIVUW Roslyn candidate refused: " +
    string.Join(" | ", divuwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign divuwGenericDesign = divuwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(divuwGenericDesign).Accepted,
    "Generic DIVUW Roslyn candidate failed strict HWIR validation.");
MethodInfo divuwGoldenMethod = addiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod("DivideUnsignedWord", BindingFlags.NonPublic | BindingFlags.Static)!;
Check(divuwGoldenMethod.MetadataToken == 0x06001838 &&
      addiwGoldenAssembly.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
      divuwGoldenMethod.ReturnType == typeof(ulong) &&
      divuwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned DIVUW PE MethodDef signature changed.");
Func<ulong, ulong, ulong> divuwGoldenDelegate = divuwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> divuwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod("DivideUnsignedWord", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
HardwareBindingsManifest divuwManifest = HardwareManifestCodec.LoadFile(
    System.IO.Path.Combine(divuwEvidenceRoot, "DivideUnsignedWord.bindings.v0.1.json"));
HardwareBindingEntry divuwSpecializedBinding = divuwManifest.Bindings.Single(entry =>
    entry.BindingId == "hybridcpu.scalar.divideunsignedword.v1");
HwDesign divuwSpecializedDesign = new GoldenAddWordCandidateCompiler()
    .CompileDivideUnsignedWord(divuwSourceBytes, divuwSpecializedBinding, divuwManifest.Toolchain)
    .ValidatedHwir.Design;
Check(new FailClosedHardwareIrValidator().Validate(divuwSpecializedDesign).Accepted,
    "Specialized DIVUW candidate failed strict HWIR validation.");
int divuwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(System.IO.Path.Combine(divuwEvidenceRoot,
             "actual-pinned-pe-vectors-final.txt")))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && divuwGoldenDelegate(row[0], row[1]) == row[2],
        $"Pinned DIVUW PE/vector oracle mismatch at vector {divuwPinnedVectorCount}.");
    Check((ulong)Evaluate(divuwGenericDesign, row[0], row[1]) == row[2] &&
          (ulong)Evaluate(divuwSpecializedDesign, row[0], row[1]) == row[2] &&
          divuwSourceOracle(row[0], row[1]) == row[2],
        $"DIVUW generic/specialized/source parity mismatch at vector {divuwPinnedVectorCount}.");
    divuwPinnedVectorCount++;
}
Check(divuwPinnedVectorCount == 8501, $"Expected 8,501 pinned DIVUW vectors; found {divuwPinnedVectorCount}.");
ulong[] divuwBoundaries = [0UL, 1UL, 2UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x100000001UL, 0x7fffffff00000000UL, ulong.MaxValue];
foreach (ulong op1 in divuwBoundaries)
foreach (ulong op2 in divuwBoundaries)
{
    ulong expected = divuwGoldenDelegate(op1, op2);
    Check((ulong)Evaluate(divuwGenericDesign, op1, op2) == expected &&
          (ulong)Evaluate(divuwSpecializedDesign, op1, op2) == expected &&
          divuwSourceOracle(op1, op2) == expected,
        $"DIVUW boundary parity mismatch op1=0x{op1:x16}, op2=0x{op2:x16}.");
}
string divuwSourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(divuwSourceBytes);
HardwareFrontendResult CompileDivuwMutation(string label, string mutatedText)
{
    Check(mutatedText != divuwSourceText, $"DIVUW {label} mutation fixture did not apply.");
    byte[] mutatedBytes = Encoding.UTF8.GetBytes(mutatedText);
    PinnedRoslynCandidateInputs mutatedInputs = new(addiwGoldenSourcePath,
        "CW_INT06_PinnedGoldenScalarAluOps",
        [(addiwGoldenSourcePath, mutatedBytes, Sha(mutatedBytes))],
        [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
         ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
         ("refs/core.dll", coreBytes, Sha(coreBytes))]);
    CSharpCompilation mutatedCompilation = CompilePinned(mutatedInputs);
    Check(!mutatedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
        $"Mutated DIVUW {label} source failed compilation unexpectedly.");
    HardwareBindingSource mutatedIdentity = divuwSourceIdentity with
    {
        SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(mutatedCompilation.SyntaxTrees.Single()),
        SymbolDigest = ""
    };
    IMethodSymbol mutatedSymbol = mutatedCompilation.GetTypeByMetadataName(addiwGoldenType)!
        .GetMembers("DivideUnsignedWord").OfType<IMethodSymbol>().Single();
    mutatedIdentity = mutatedIdentity with
    {
        SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(mutatedSymbol,
            mutatedIdentity, mutatedIdentity.SourceDigest)
    };
    return Extract(mutatedInputs, divuwGenericBinding with { Source = mutatedIdentity }, pins);
}
void CheckDivuwMutationRefused(string label, string mutatedText)
{
    HardwareFrontendResult mutated = CompileDivuwMutation(label, mutatedText);
    Check(mutated.Admission.Verdict == HwAdmissionVerdict.Refused && mutated.CandidateDesign is null,
        $"Generic DIVUW profile accepted {label} mutation.");
}
CheckDivuwMutationRefused("divisor-zero guard", divuwSourceText.Replace("if (divisor == 0)",
    "if (divisor == 1)", StringComparison.Ordinal));
CheckDivuwMutationRefused("divisor-zero return", divuwSourceText.Replace(
    "return ulong.MaxValue;", "return 0UL;", StringComparison.Ordinal));
CheckDivuwMutationRefused("low-word truncation width", divuwSourceText.Replace(
    "uint dividend = unchecked((uint)op1);",
    "uint dividend = unchecked((ushort)op1);", StringComparison.Ordinal));
CheckDivuwMutationRefused("unsigned quotient signedness", divuwSourceText.Replace(
    "uint quotient = dividend / divisor;",
    "uint quotient = unchecked((uint)((int)dividend / (int)divisor));", StringComparison.Ordinal));
CheckDivuwMutationRefused("result helper body", divuwSourceText.Replace(
    "unchecked((ulong)(long)(int)word)", "unchecked((ulong)(uint)word)", StringComparison.Ordinal));
string divuwRenamedHelperSource = divuwSourceText.Replace("SignExtendWord(", "ExtendLowWord(",
    StringComparison.Ordinal);
HardwareFrontendResult divuwRenamedHelper = CompileDivuwMutation("renamed helper", divuwRenamedHelperSource);
Check(divuwRenamedHelper.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      divuwRenamedHelper.CandidateDesign is not null,
    "Generic DIVUW must admit the same exact sign-extension helper under a different name.");
foreach ((ulong op1, ulong op2) in new (ulong, ulong)[]
         { (0UL, 0UL), (0x80000000UL, 1UL), (0xffffffffUL, 3UL), (ulong.MaxValue, 0x100000000UL) })
    Check((ulong)Evaluate(divuwRenamedHelper.CandidateDesign!, op1, op2) == divuwGoldenDelegate(op1, op2),
        "Renamed DIVUW helper changed pinned source behavior.");
HardwareFrontendResult arbitraryUnsignedDivide = Refuses("ArbitraryUnsignedDivide",
    "namespace GoldenShape { public static class Words { public static uint ArbitraryUnsignedDivide(uint a, uint b) => a / b; } }",
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
Check(arbitraryUnsignedDivide.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Generic frontend admitted an unrelated arbitrary uint division.");
Console.WriteLine($"A10 DIVUW exact guarded parity: generic Roslyn, specialized HWIR, pinned PE and compiled C# source matched {divuwPinnedVectorCount} vectors + {divuwBoundaries.Length * divuwBoundaries.Length} boundaries; PE token/MVID, truncation width, guard, signedness and helper mutations checked; renamed helper admitted.");

// REMW and REMUW are expanded into the existing division/multiply/subtract
// primitives. This pins the same captured source/PE input set as DIVW/DIVUW,
// then verifies the composite result against both the pinned PE and a separate
// Roslyn-compiled C# source oracle. It does not introduce a remainder opcode.
Check(Sha(divuwSourceBytes) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe" &&
      Sha(divuwPeBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0" &&
      Sha(divuwVectorBytes) == "a9c554baca896ac84e90798bec8e37bcb16ec310282a83e1759c127899c95e58" &&
      divuwSourceBytes.Length == 23334 && divuwPeBytes.Length == 5500416 &&
      divuwVectorBytes.Length == 442052,
    "Pinned REMW/REMUW source, PE or deterministic input-vector bytes changed.");
MethodInfo remwGoldenMethod = addiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod("RemainderWord", BindingFlags.NonPublic | BindingFlags.Static)!;
MethodInfo remuwGoldenMethod = addiwGoldenAssembly.GetType(addiwGoldenType, true)!
    .GetMethod("RemainderUnsignedWord", BindingFlags.NonPublic | BindingFlags.Static)!;
Check(remwGoldenMethod.MetadataToken == 0x06001839 && remwGoldenMethod.ReturnType == typeof(ulong) &&
      remwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned REMW PE MethodDef token or signature changed.");
Check(remuwGoldenMethod.MetadataToken == 0x0600183a && remuwGoldenMethod.ReturnType == typeof(ulong) &&
      remuwGoldenMethod.GetParameters().Select(parameter => parameter.ParameterType)
          .SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned REMUW PE MethodDef token or signature changed.");
Check(addiwGoldenAssembly.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72"),
    "Pinned REMW/REMUW PE MVID changed.");
Func<ulong, ulong, ulong> remwGoldenDelegate = remwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> remuwGoldenDelegate = remuwGoldenMethod.CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> remwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod("RemainderWord", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
Func<ulong, ulong, ulong> remuwSourceOracle = sraiwSourceOracleAssembly.GetType(addiwGoldenType)!
    .GetMethod("RemainderUnsignedWord", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Func<ulong, ulong, ulong>>();

HardwareBindingSource remwSourceIdentity = addiwGoldenSourceIdentity with
{
    Member = "RemainderWord",
    ParameterTypes = ["System.UInt64", "System.UInt64"]
};
IMethodSymbol remwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers("RemainderWord").OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
string remwTreeDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(
    addiwGoldenPeContextCompilation.SyntaxTrees.Single());
remwSourceIdentity = remwSourceIdentity with
{
    SourceDigest = remwTreeDigest,
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(remwMethodSymbol,
        remwSourceIdentity, remwTreeDigest)
};
HardwareBindingSource remuwSourceIdentity = remwSourceIdentity with { Member = "RemainderUnsignedWord" };
IMethodSymbol remuwMethodSymbol = addiwGoldenPeContextCompilation.GetTypeByMetadataName(addiwGoldenType)!
    .GetMembers("RemainderUnsignedWord").OfType<IMethodSymbol>().Single(method =>
        method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
            .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
        RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
remuwSourceIdentity = remuwSourceIdentity with
{
    SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(remuwMethodSymbol,
        remuwSourceIdentity, remwTreeDigest)
};
HardwareBindingEntry remwGenericBinding = addiwGoldenBinding with
{
    BindingId = "cw-int06-pinned-golden-remw-generic",
    Source = remwSourceIdentity,
    Hardware = addiwGoldenBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-remw-generic",
        ModuleName = "test_pinned_golden_remw"
    }
};
HardwareBindingEntry remuwGenericBinding = remwGenericBinding with
{
    BindingId = "cw-int06-pinned-golden-remuw-generic",
    Source = remuwSourceIdentity,
    Hardware = remwGenericBinding.Hardware with
    {
        SemanticId = "test-only-pinned-golden-remuw-generic",
        ModuleName = "test_pinned_golden_remuw"
    }
};
HardwareFrontendResult remwGeneric = Extract(addiwGoldenPeContextInputs, remwGenericBinding, pins);
HardwareFrontendResult remuwGeneric = Extract(addiwGoldenPeContextInputs, remuwGenericBinding, pins);
Check(remwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && remwGeneric.CandidateDesign is not null,
    "Generic REMW Roslyn candidate refused: " +
    string.Join(" | ", remwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Check(remuwGeneric.Admission.Verdict == HwAdmissionVerdict.Admitted && remuwGeneric.CandidateDesign is not null,
    "Generic REMUW Roslyn candidate refused: " +
    string.Join(" | ", remuwGeneric.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign remwGenericDesign = remwGeneric.CandidateDesign!;
HwDesign remuwGenericDesign = remuwGeneric.CandidateDesign!;
Check(new FailClosedHardwareIrValidator().Validate(remwGenericDesign).Accepted &&
      new FailClosedHardwareIrValidator().Validate(remuwGenericDesign).Accepted,
    "Generic REMW/REMUW composed candidate failed strict HWIR validation.");
foreach ((string profile, HwDesign design, string divideOpcode, string signedness, int canonicalByteLength,
          string expectedRawSha256, string expectedCanonicalDigest) in new[]
         {
             ("REMW", remwGenericDesign, "divw32_trunc0", "signed", 21576,
                 "d94aadae776eeff33240dc647343544d4d37e6f7f473a42eda158c834f8edbc7",
                 "c6f6c57827e01bb9bda2681fe39679e4d905d40996447f36962292652b41512f"),
             ("REMUW", remuwGenericDesign, "divuw32_divzero_ones", "unsigned", 12222,
                 "894c970c4ab0b9ee246bf0f75ec84b7f1e492bb9da08386bcfb2f4c40369140c",
                 "cbef5bc651b9e6ce653539b829763244a52c3d00d2903666dfa077a3637042df")
         })
{
    HwOperationNode[] operations = design.Modules.Single().Nodes.OfType<HwOperationNode>().ToArray();
    string opcodeSummary = string.Join(",", operations.Select(node => node.Opcode));
    Check(operations.Count(node => node.Opcode == divideOpcode) == 1 &&
          operations.Count(node => node.Opcode == "mul") == 1 &&
          operations.Any(node => node.Opcode == "sub") &&
          !operations.Any(node => node.Opcode.Contains("rem", StringComparison.OrdinalIgnoreCase)),
        $"{profile} must lower through exactly one {signedness} DIV, one MUL, and the remainder SUB without a remainder opcode; actual=[{opcodeSummary}].");
    Check(design.Modules.Single().Ports.Single(port => port.Direction == HwPortDirection.Output).Type ==
          new HwBitVectorType(64), $"{profile} result must retain its exact u64 output width.");
    CanonicalHwirSerializer remSerializer = new();
    FailClosedHardwareIrValidator remValidator = new();
    byte[] remBytes = remSerializer.Serialize(remValidator.Validate(design).Validated!);
    Check(remBytes.Length == canonicalByteLength && Sha(remBytes) == expectedRawSha256 &&
          remSerializer.ComputeSha256(design) == expectedCanonicalDigest,
        $"{profile} canonical composed HWIR pin changed: size={remBytes.Length}, raw={Sha(remBytes)}, digest={remSerializer.ComputeSha256(design)}.");
    HwDesign remDecoded = remSerializer.Deserialize(remBytes);
    HwValidationResult remRoundTrip = remValidator.Validate(remDecoded);
    Check(remRoundTrip.Accepted && remRoundTrip.Validated is not null &&
          remBytes.SequenceEqual(remSerializer.Serialize(remRoundTrip.Validated)),
        $"{profile} canonical HWIR bytes failed validate/deserialize/reserialize equality.");
    Console.WriteLine($"A10 {profile} canonical composed HWIR: {remBytes.Length} bytes SHA-256 {Sha(remBytes)}; validator digest {remSerializer.ComputeSha256(design)}.");
}

int remwPinnedVectorCount = 0;
foreach (string vectorLine in File.ReadLines(System.IO.Path.Combine(divuwEvidenceRoot,
             "actual-pinned-pe-vectors-final.txt")))
{
    ulong[] row = vectorLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Convert.ToUInt64(value, 16)).ToArray();
    Check(row.Length == 3 && remwGoldenDelegate(row[0], row[1]) == remwSourceOracle(row[0], row[1]) &&
          (ulong)Evaluate(remwGenericDesign, row[0], row[1]) == remwGoldenDelegate(row[0], row[1]),
        $"Pinned REMW PE/source/candidate mismatch at vector {remwPinnedVectorCount}.");
    Check(remuwGoldenDelegate(row[0], row[1]) == remuwSourceOracle(row[0], row[1]) &&
          (ulong)Evaluate(remuwGenericDesign, row[0], row[1]) == remuwGoldenDelegate(row[0], row[1]),
        $"Pinned REMUW PE/source/candidate mismatch at vector {remwPinnedVectorCount}.");
    remwPinnedVectorCount++;
}
Check(remwPinnedVectorCount == 8501, $"Expected 8,501 pinned REMW/REMUW input pairs; found {remwPinnedVectorCount}.");
ulong[] remBoundaries = [0UL, 1UL, 2UL, 0x7fffffffUL, 0x80000000UL, 0xffffffffUL,
    0x100000000UL, 0x100000001UL, 0x7fffffff00000000UL, ulong.MaxValue];
foreach (ulong op1 in remBoundaries)
foreach (ulong op2 in remBoundaries)
{
    Check((ulong)Evaluate(remwGenericDesign, op1, op2) == remwGoldenDelegate(op1, op2) &&
          remwSourceOracle(op1, op2) == remwGoldenDelegate(op1, op2),
        $"REMW boundary parity mismatch op1=0x{op1:x16}, op2=0x{op2:x16}.");
    Check((ulong)Evaluate(remuwGenericDesign, op1, op2) == remuwGoldenDelegate(op1, op2) &&
          remuwSourceOracle(op1, op2) == remuwGoldenDelegate(op1, op2),
        $"REMUW boundary parity mismatch op1=0x{op1:x16}, op2=0x{op2:x16}.");
}
Check(remwGoldenDelegate(0x80000000UL, 0xffffffffUL) == 0UL &&
      remwGoldenDelegate(0x1234567880000000UL, 0UL) == 0xffffffff80000000UL &&
      remuwGoldenDelegate(0x1234567880000000UL, 0UL) == 0xffffffff80000000UL,
    "REMW/REMUW explicit signed overflow or zero-divisor semantics changed.");

string remSourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(divuwSourceBytes);
HardwareFrontendResult CompileRemMutation(string label, string mutatedText, string rootMethodName,
    HardwareBindingEntry rootBinding)
{
    Check(mutatedText != remSourceText, $"REMW/REMUW {label} mutation fixture did not apply.");
    byte[] mutatedBytes = Encoding.UTF8.GetBytes(mutatedText);
    PinnedRoslynCandidateInputs mutatedInputs = new(addiwGoldenSourcePath,
        "CW_INT06_PinnedGoldenScalarAluOps",
        [(addiwGoldenSourcePath, mutatedBytes, Sha(mutatedBytes))],
        [("refs/HybridCPU_ISE.dll", addiwGoldenPeBytes, Sha(addiwGoldenPeBytes)),
         ("refs/System.Runtime.dll", systemRuntimeReferenceBytes, systemRuntimeReferenceSha256),
         ("refs/core.dll", coreBytes, Sha(coreBytes))]);
    CSharpCompilation mutatedCompilation = CompilePinned(mutatedInputs);
    Check(!mutatedCompilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
        $"REMW/REMUW {label} source failed compilation unexpectedly.");
    HardwareBindingSource mutatedIdentity = rootBinding.Source with
    {
        Member = rootMethodName,
        SourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(mutatedCompilation.SyntaxTrees.Single()),
        SymbolDigest = ""
    };
    IMethodSymbol mutatedSymbol = mutatedCompilation.GetTypeByMetadataName(addiwGoldenType)!
        .GetMembers(rootMethodName).OfType<IMethodSymbol>().Single(method =>
            method.Parameters.Select(parameter => RoslynHardwareSymbolFingerprint.CanonicalType(parameter.Type))
                .SequenceEqual(["System.UInt64", "System.UInt64"], StringComparer.Ordinal) &&
            RoslynHardwareSymbolFingerprint.CanonicalType(method.ReturnType) == "System.UInt64");
    mutatedIdentity = mutatedIdentity with
    {
        SymbolDigest = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(mutatedSymbol,
            mutatedIdentity, mutatedIdentity.SourceDigest)
    };
    return Extract(mutatedInputs, rootBinding with { Source = mutatedIdentity }, pins);
}
void CheckRemwMutationRefused(string label, string mutatedText, string rootMethodName = "RemainderWord")
{
    HardwareFrontendResult mutated = CompileRemMutation(label, mutatedText, rootMethodName, remwGenericBinding);
    Check(mutated.Admission.Verdict == HwAdmissionVerdict.Refused && mutated.CandidateDesign is null,
        $"Generic REMW profile accepted {label} mutation.");
}
void CheckRemuwMutationRefused(string label, string mutatedText, string rootMethodName = "RemainderUnsignedWord")
{
    HardwareFrontendResult mutated = CompileRemMutation(label, mutatedText, rootMethodName, remuwGenericBinding);
    Check(mutated.Admission.Verdict == HwAdmissionVerdict.Refused && mutated.CandidateDesign is null,
        $"Generic REMUW profile accepted {label} mutation.");
}
CheckRemwMutationRefused("zero-divisor guard", remSourceText.Replace("if (divisor == 0)",
    "if (divisor == 1)", StringComparison.Ordinal));
CheckRemwMutationRefused("zero-divisor return", remSourceText.Replace(
    "return SignExtendWord(unchecked((uint)dividend));", "return 0UL;", StringComparison.Ordinal));
CheckRemwMutationRefused("signed overflow guard", remSourceText.Replace(
    "if (dividend == int.MinValue && divisor == -1)",
    "if (dividend == int.MinValue && divisor == 1)", StringComparison.Ordinal));
CheckRemwMutationRefused("signed overflow return", remSourceText.Replace(
    "return 0;", "return 1;", StringComparison.Ordinal));
CheckRemwMutationRefused("low-word truncation width", remSourceText.Replace(
    "int dividend = unchecked((int)(uint)op1);", "int dividend = unchecked((int)(ushort)op1);",
    StringComparison.Ordinal));
CheckRemwMutationRefused("remainder operator", remSourceText.Replace(
    "int remainder = dividend % divisor;", "int remainder = dividend / divisor;", StringComparison.Ordinal));
CheckRemwMutationRefused("signed result extension", remSourceText.Replace(
    "return unchecked((ulong)(long)remainder);", "return unchecked((ulong)(uint)remainder);",
    StringComparison.Ordinal));
CheckRemwMutationRefused("sign-extension helper body", remSourceText.Replace(
    "unchecked((ulong)(long)(int)word)", "unchecked((ulong)(uint)word)", StringComparison.Ordinal));
CheckRemuwMutationRefused("zero-divisor guard", remSourceText.Replace("if (divisor == 0)",
    "if (divisor == 1)", StringComparison.Ordinal));
CheckRemuwMutationRefused("zero-divisor return", remSourceText.Replace(
    "return SignExtendWord(dividend);", "return 0UL;", StringComparison.Ordinal));
CheckRemuwMutationRefused("low-word truncation width", remSourceText.Replace(
    "uint dividend = unchecked((uint)op1);", "uint dividend = unchecked((ushort)op1);",
    StringComparison.Ordinal));
CheckRemuwMutationRefused("remainder operator", remSourceText.Replace(
    "uint remainder = dividend % divisor;", "uint remainder = dividend / divisor;", StringComparison.Ordinal));
CheckRemuwMutationRefused("unsigned result extension", remSourceText.Replace(
    "return SignExtendWord(remainder);", "return unchecked((ulong)remainder);", StringComparison.Ordinal));
CheckRemuwMutationRefused("sign-extension helper body", remSourceText.Replace(
    "unchecked((ulong)(long)(int)word)", "unchecked((ulong)(uint)word)", StringComparison.Ordinal));

string remwRenamedMethodText = remSourceText.Replace("RemainderWord(", "SignedResidue(", StringComparison.Ordinal);
HardwareFrontendResult remwRenamedMethod = CompileRemMutation("renamed signed method", remwRenamedMethodText,
    "SignedResidue", remwGenericBinding);
Check(remwRenamedMethod.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      remwRenamedMethod.CandidateDesign is not null,
    "Generic REMW must admit the same exact typed guarded body under a different method name.");
string remuwRenamedMethodText = remSourceText.Replace("RemainderUnsignedWord(", "UnsignedResidue(", StringComparison.Ordinal);
HardwareFrontendResult remuwRenamedMethod = CompileRemMutation("renamed unsigned method", remuwRenamedMethodText,
    "UnsignedResidue", remuwGenericBinding);
Check(remuwRenamedMethod.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      remuwRenamedMethod.CandidateDesign is not null,
    "Generic REMUW must admit the same exact typed guarded body under a different method name.");
string remRenamedHelperText = remSourceText.Replace("SignExtendWord(", "ExtendLowWord(",
    StringComparison.Ordinal);
HardwareFrontendResult remwRenamedHelper = CompileRemMutation("renamed signed extension helper",
    remRenamedHelperText, "RemainderWord", remwGenericBinding);
HardwareFrontendResult remuwRenamedHelper = CompileRemMutation("renamed unsigned extension helper",
    remRenamedHelperText, "RemainderUnsignedWord", remuwGenericBinding);
Check(remwRenamedHelper.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      remwRenamedHelper.CandidateDesign is not null &&
      remuwRenamedHelper.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      remuwRenamedHelper.CandidateDesign is not null,
    "Generic REMW/REMUW must match the exact extension-helper body independent of its name.");
foreach ((ulong op1, ulong op2) in new (ulong, ulong)[]
         { (0UL, 0UL), (0x80000000UL, 0xffffffffUL), (0xffffffffUL, 2UL), (ulong.MaxValue, 0x80000000UL) })
{
    Check((ulong)Evaluate(remwRenamedMethod.CandidateDesign!, op1, op2) == remwGoldenDelegate(op1, op2),
        "Renamed REMW method changed signed result semantics.");
    Check((ulong)Evaluate(remuwRenamedMethod.CandidateDesign!, op1, op2) == remuwGoldenDelegate(op1, op2),
        "Renamed REMUW method changed unsigned result semantics.");
    Check((ulong)Evaluate(remwRenamedHelper.CandidateDesign!, op1, op2) == remwGoldenDelegate(op1, op2) &&
          (ulong)Evaluate(remuwRenamedHelper.CandidateDesign!, op1, op2) == remuwGoldenDelegate(op1, op2),
        "Renamed REMW/REMUW extension helper changed candidate semantics.");
}
HardwareFrontendResult arbitrarySignedRemainder = Refuses("ArbitrarySignedRemainder",
    "namespace GoldenShape { public static class Words { public static int ArbitrarySignedRemainder(int a, int b) => a % b; } }",
    ["System.Int32", "System.Int32"], "System.Int32", 32, "signed");
HardwareFrontendResult arbitraryUnsignedRemainder = Refuses("ArbitraryUnsignedRemainder",
    "namespace GoldenShape { public static class Words { public static uint ArbitraryUnsignedRemainder(uint a, uint b) => a % b; } }",
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
Check(arbitrarySignedRemainder.Admission.Verdict == HwAdmissionVerdict.Refused &&
      arbitraryUnsignedRemainder.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Generic frontend admitted an unrelated arbitrary signed/unsigned remainder expression.");
Console.WriteLine($"A10 REMW/REMUW exact guarded parity: generic Roslyn composite HWIR, pinned PE, and compiled C# source matched {remwPinnedVectorCount} archived input pairs + {remBoundaries.Length * remBoundaries.Length} boundaries; division-zero, signed overflow, truncation/helper/operator mutations refused; renamed methods admitted; arbitrary % refused.");

// Pin and independently exercise the actual canonical HWIR wire bytes for the
// two bounded divide candidates. This remains a candidate-profile check; it
// does not bind either artifact to a fresh producer run or authorize RTL.
void CheckCanonicalDivideRoundTrip(string profile, HwDesign design, string operation,
    string oppositeOperation, Func<ulong, ulong, ulong> oracle, string expectedRawSha256,
    string expectedCanonicalDigest)
{
    CanonicalHwirSerializer serializer = new();
    FailClosedHardwareIrValidator validator = new();
    HwValidationResult admission = validator.Validate(design);
    Check(admission.Accepted && admission.Validated is not null,
        $"{profile} candidate was not strictly admitted before canonical serialization.");
    byte[] canonicalBytes = serializer.Serialize(admission.Validated!);
    string rawByteSha256 = Sha(canonicalBytes);
    string canonicalDigest = serializer.ComputeSha256(design);
    Check(rawByteSha256 == expectedRawSha256 && canonicalDigest == expectedCanonicalDigest,
        $"{profile} canonical HWIR byte/digest pin changed: raw={rawByteSha256}; digest={canonicalDigest}.");
    HwDesign decoded = serializer.Deserialize(canonicalBytes);
    HwValidationResult decodedAdmission = validator.Validate(decoded);
    Check(decodedAdmission.Accepted && decodedAdmission.Validated is not null &&
          canonicalBytes.SequenceEqual(serializer.Serialize(decodedAdmission.Validated)) &&
          canonicalBytes.SequenceEqual(serializer.Serialize(admission.Validated!)),
        $"{profile} canonical HWIR failed validate/deserialize/reserialize byte equality.");
    Console.WriteLine($"A10 {profile} canonical HWIR bytes: {canonicalBytes.Length} bytes; raw SHA-256 {rawByteSha256}; validator canonical digest {canonicalDigest}.");

    byte[] MutateCanonicalJson(Action<JsonObject> mutate)
    {
        JsonObject root = JsonNode.Parse(canonicalBytes)!.AsObject();
        mutate(root);
        byte[] changed = Encoding.UTF8.GetBytes(root.ToJsonString());
        _ = serializer.Deserialize(changed); // Mutation stays canonical wire JSON.
        return changed;
    }

    void CheckMutationRefused(string label, Action<JsonObject> mutate)
    {
        byte[] changed = MutateCanonicalJson(mutate);
        HwValidationResult result = validator.Validate(serializer.Deserialize(changed));
        Check(!result.Accepted && result.Validated is null,
            $"{profile} canonical HWIR validator accepted {label} mutation.");
    }

    JsonObject Operation(JsonObject root) => root["modules"]!.AsArray()[0]!["nodes"]!.AsArray()
        .Select(node => node!.AsObject())
        .Single(node => node["kind"]!.GetValue<string>() == "op" &&
                        node["opcode"]!.GetValue<string>() == operation);
    byte[] opcodeMutation = MutateCanonicalJson(root => Operation(root)["opcode"] = oppositeOperation);
    HwDesign opcodeChanged = serializer.Deserialize(opcodeMutation);
    HwValidationResult opcodeAdmission = validator.Validate(opcodeChanged);
    Check(opcodeAdmission.Accepted && opcodeAdmission.Validated is not null &&
          (ulong)Evaluate(opcodeChanged, 0x80000000UL, 3UL) != oracle(0x80000000UL, 3UL),
        $"{profile} signedness opcode mutation was not detected against the pinned PE oracle.");
    CheckMutationRefused("result width", root =>
    {
        JsonObject resultType = Operation(root)["resultType"]!.AsObject();
        resultType["width"] = resultType["width"]!.GetValue<int>() - 1;
    });
    CheckMutationRefused("operand edge", root =>
        Operation(root)["operands"]!.AsArray()[0] = "__missing_hwir_node__");
    CheckMutationRefused("constant bit pattern", root =>
    {
        JsonObject constant = root["modules"]!.AsArray()[0]!["nodes"]!.AsArray()
            .Select(node => node!.AsObject())
            .First(node => node["kind"]!.GetValue<string>() == "const");
        string bits = constant["bitPattern"]!.GetValue<string>();
        constant["bitPattern"] = new string('g', bits.Length);
    });
    Console.WriteLine($"A10 {profile} canonical HWIR round-trip and exact byte pins: PASS; signedness opcode mutation detected by pinned PE parity, malformed width/edge/constant mutations refused by validator.");
}

CheckCanonicalDivideRoundTrip("DIVW", divwGenericDesign, "divw32_trunc0", "divuw32_divzero_ones",
    divwGoldenDelegate, "18e89caaf0241ef6ee084860d5934b332e0928a9a91b746d197d3b46b08a0eda",
    "4e4550acf5334666d4c24e32fae5fa12d00f4bca95bd570fbcef1fb2ad40aec0");
CheckCanonicalDivideRoundTrip("DIVUW", divuwGenericDesign, "divuw32_divzero_ones", "divw32_trunc0",
    divuwGoldenDelegate, "93bac6b3f060bc3a8cc8dda758df87a89ef82f9f9365ba227e2a3b4c73a2e930",
    "476ab6f17db963757008d74d13ac34994c6849f2edb661b316cfa34aa0547a6e");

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
    ("ReassignLocalAdd", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("ReassignLocalSequence", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("ReassignLocalCopy", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("ReassignLocalScratch", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"),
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
    ("FalseAndCountingRhs", [], "System.Boolean", 1, "unsigned"),
    ("TrueOrCountingRhs", [], "System.Boolean", 1, "unsigned"),
    ("NestedBoolean", ["System.Boolean", "System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"),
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
    ("ConstantTrueBranch", ["System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("NestedConstantReturnBranch", ["System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("SwitchStatement", ["System.UInt32"], "System.UInt32", 32, "unsigned"),
    ("SwitchAssignedMerge", ["System.Byte"], "System.Byte", 8, "unsigned"),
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
    HwOperationNode[] operations = r.CandidateDesign!.Modules.Single().Nodes
        .OfType<HwOperationNode>().ToArray();
    Check((operations.Length == 0 ? r.SourceMaps.Count > 0 : r.SourceMaps.Count > 1) &&
        operations.All(n => n.Origin?.Line is > 0 && n.Origin?.Column is > 0),
        "Operation-level source locations missing");
}
CanonicalHwirSerializer nestedBooleanSerializer = new();
HwValidationResult nestedBooleanInitialValidation =
    new FailClosedHardwareIrValidator().Validate(extras["NestedBoolean"].CandidateDesign!);
Check(nestedBooleanInitialValidation.Accepted && nestedBooleanInitialValidation.Validated is not null,
    "Nested Boolean fixture must pass strict validation before canonical serialization");
HwValidatedDesign nestedBooleanValidated = nestedBooleanInitialValidation.Validated!;
byte[] nestedBooleanCanonicalBytes = nestedBooleanSerializer.Serialize(nestedBooleanValidated);
HwDesign nestedBooleanDecoded = nestedBooleanSerializer.Deserialize(nestedBooleanCanonicalBytes);
HwValidationResult nestedBooleanCanonicalValidation =
    new FailClosedHardwareIrValidator().Validate(nestedBooleanDecoded);
Check(nestedBooleanCanonicalValidation.Accepted && nestedBooleanCanonicalValidation.Validated is not null &&
      nestedBooleanCanonicalBytes.SequenceEqual(
          nestedBooleanSerializer.Serialize(nestedBooleanCanonicalValidation.Validated!)),
    "Nested Boolean fixture must retain exact canonical HWIR bytes after deserialize/revalidate/reserialize");
Console.WriteLine("S1 NestedBoolean canonical HWIR SHA-256=" +
    Convert.ToHexString(SHA256.HashData(nestedBooleanCanonicalBytes)).ToLowerInvariant() +
    "; strict deserialize/revalidate/reserialize byte equality PASS.");

// C# &&/|| are lazy. A pure scalar DAG may use bitwise and/or only when both
// operands are total and effect-free; a source call with observable state on
// the RHS must be rejected instead of being eagerly lowered.
const string shortCircuitEffectSource = """
    namespace GoldenShape { public static class Words {
        public static int RhsCalls;
        private static bool RightSideEffect() { RhsCalls++; return true; }
        public static bool EffectfulAnd(bool left) => left && RightSideEffect();
        public static bool EffectfulOr(bool left) => left || RightSideEffect();
    } }
    """;
foreach (string methodName in new[] { "EffectfulAnd", "EffectfulOr" })
{
    HardwareFrontendResult shortCircuitEffectRefusal = Refuses(methodName, shortCircuitEffectSource,
        ["System.Boolean"], "System.Boolean", 1);
    Check(shortCircuitEffectRefusal.Admission.Verdict == HwAdmissionVerdict.Refused &&
          shortCircuitEffectRefusal.CandidateDesign is null,
        $"Short-circuit {methodName} with observable RHS effect must refuse eager lowering.");
}
CSharpCompilation shortCircuitReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_ShortCircuitEffectReference",
    [CSharpSyntaxTree.ParseText(shortCircuitEffectSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream shortCircuitReferencePe = new();
var shortCircuitReferenceEmit = shortCircuitReferenceCompilation.Emit(shortCircuitReferencePe);
Check(shortCircuitReferenceEmit.Success,
    "Independent short-circuit effect reference failed to compile: " +
    string.Join("; ", shortCircuitReferenceEmit.Diagnostics));
Assembly shortCircuitReference = Assembly.Load(shortCircuitReferencePe.ToArray());
Type shortCircuitReferenceType = shortCircuitReference.GetType("GoldenShape.Words")!;
FieldInfo shortCircuitCalls = shortCircuitReferenceType.GetField("RhsCalls")!;
Func<bool, bool> effectfulAndReference = shortCircuitReferenceType.GetMethod("EffectfulAnd")!
    .CreateDelegate<Func<bool, bool>>();
Func<bool, bool> effectfulOrReference = shortCircuitReferenceType.GetMethod("EffectfulOr")!
    .CreateDelegate<Func<bool, bool>>();
shortCircuitCalls.SetValue(null, 0);
Check(!effectfulAndReference(false) && (int)shortCircuitCalls.GetValue(null)! == 0,
    "Independent C# && reference must skip RHS when the left operand is false.");
Check(effectfulAndReference(true) && (int)shortCircuitCalls.GetValue(null)! == 1,
    "Independent C# && reference must evaluate RHS when the left operand is true.");
Check(effectfulOrReference(true) && (int)shortCircuitCalls.GetValue(null)! == 1,
    "Independent C# || reference must skip RHS when the left operand is true.");
Check(effectfulOrReference(false) && (int)shortCircuitCalls.GetValue(null)! == 2,
    "Independent C# || reference must evaluate RHS when the left operand is false.");
Console.WriteLine("S1 short-circuit effect ordering: C# oracle confirmed lazy RHS; effectful &&/|| candidates refused.");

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
        public static byte MergeAssignedSequence(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) {
                merged = unchecked((byte)(left + right));
                merged = unchecked((byte)(merged ^ left));
                merged = unchecked((byte)(merged + right));
                merged = unchecked((byte)(merged ^ left));
            } else {
                merged = unchecked((byte)(left - right));
                merged = unchecked((byte)(merged ^ right));
                merged = unchecked((byte)(merged - left));
                merged = unchecked((byte)(merged ^ right));
            }
            return merged;
        }
        public static sbyte MergeAssignedSequenceSigned(bool condition, sbyte left, sbyte right) {
            sbyte merged;
            if (condition) {
                merged = unchecked((sbyte)(left + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(left - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            return merged;
        }
        public static sbyte MergeInitializedLocalSigned(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            return merged;
        }
        public static sbyte MergeSequentialInitializedSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) {
                merged = unchecked((sbyte)(merged + 1));
            } else {
                merged = unchecked((sbyte)(merged ^ 0x55));
            }
            if (secondCondition) {
                merged = unchecked((sbyte)(merged + right));
            } else {
                merged = unchecked((sbyte)(merged ^ right));
            }
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedThree(bool firstCondition, bool secondCondition, bool thirdCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) merged = unchecked((sbyte)(merged - left)); else merged = unchecked((sbyte)(merged ^ 0x33));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedFour(bool firstCondition, bool secondCondition, bool thirdCondition, bool fourthCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) merged = unchecked((sbyte)(merged - left)); else merged = unchecked((sbyte)(merged ^ 0x33));
            if (fourthCondition) merged = unchecked((sbyte)(merged + 7)); else merged = unchecked((sbyte)(merged ^ 0x22));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedThreeExtraStatement(bool firstCondition, bool secondCondition, bool thirdCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) merged = unchecked((sbyte)(merged - left)); else merged = unchecked((sbyte)(merged ^ 0x33));
            merged = unchecked((sbyte)(merged + 0));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedThreeChecked(bool firstCondition, bool secondCondition, bool thirdCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) merged = checked((sbyte)(merged - left)); else merged = unchecked((sbyte)(merged ^ 0x33));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedThreeFaulting(bool firstCondition, bool secondCondition, bool thirdCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) merged = unchecked((sbyte)(merged / right)); else merged = unchecked((sbyte)(merged ^ 0x33));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedThreeEffectful(bool firstCondition, bool secondCondition, bool thirdCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) merged = SideEffectSigned(merged); else merged = unchecked((sbyte)(merged ^ 0x33));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedThreeDifferentTarget(bool firstCondition, bool secondCondition, bool thirdCondition, sbyte left, sbyte right) {
            sbyte merged = left, other = right;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (thirdCondition) other = unchecked((sbyte)(other - left)); else other = unchecked((sbyte)(other ^ 0x33));
            return merged;
        }
        public static sbyte MergeSequentialInitializedSignedPostProcessing(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) {
                merged = unchecked((sbyte)(merged + 1));
            } else {
                merged = unchecked((sbyte)(merged ^ 0x55));
            }
            if (secondCondition) {
                merged = unchecked((sbyte)(merged + right));
            } else {
                merged = unchecked((sbyte)(merged ^ right));
            }
            return unchecked((sbyte)(merged + 1));
        }
        public static sbyte MergeSequentialInitializedSignedCheckedPostProcessing(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            return checked((sbyte)(merged + 1));
        }
        public static sbyte MergeSequentialInitializedSignedFaultingPostProcessing(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            return unchecked((sbyte)(merged / right));
        }
        public static sbyte MergeSequentialInitializedSignedEffectfulPostProcessing(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            return SideEffectSigned(merged);
        }
        public static sbyte MergeSequentialInitializedSignedThirdPostProcessing(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (firstCondition) merged = unchecked((sbyte)(merged - 1)); else merged = unchecked((sbyte)(merged ^ 0x33));
            return unchecked((sbyte)(merged + 1));
        }
        public static sbyte MergeSequentialInitializedSignedExtraPostProcessing(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            merged = unchecked((sbyte)(merged + 1));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            return unchecked((sbyte)(merged + 1));
        }
        public static sbyte MergeSequentialThirdSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            if (firstCondition) merged = unchecked((sbyte)(merged - 1)); else merged = unchecked((sbyte)(merged ^ 0x33));
            return merged;
        }
        public static sbyte MergeSequentialDifferentLocalSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left, other = right;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) other = unchecked((sbyte)(other + right)); else other = unchecked((sbyte)(other ^ right));
            return other;
        }
        public static sbyte MergeSequentialCheckedSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = checked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            return merged;
        }
        public static sbyte MergeSequentialFaultingSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged / right)); else merged = unchecked((sbyte)(merged ^ right));
            return merged;
        }
        public static sbyte MergeSequentialEffectfulSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            if (secondCondition) merged = unchecked((sbyte)(merged + (sbyte)SideEffect(1))); else merged = unchecked((sbyte)(merged ^ right));
            return merged;
        }
        public static sbyte MergeSequentialExtraStatementSigned(bool firstCondition, bool secondCondition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (firstCondition) merged = unchecked((sbyte)(merged + 1)); else merged = unchecked((sbyte)(merged ^ 0x55));
            merged = unchecked((sbyte)(merged + 1));
            if (secondCondition) merged = unchecked((sbyte)(merged + right)); else merged = unchecked((sbyte)(merged ^ right));
            return merged;
        }
        public static sbyte MergeInitializedLocalSignedPostProcessing(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            return unchecked((sbyte)(merged + 1));
        }
        public static sbyte MergeInitializedLocalSignedCheckedPostProcessing(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            return checked((sbyte)(merged + 1));
        }
        public static sbyte MergeInitializedLocalSignedFaultingPostProcessing(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            return unchecked((sbyte)(merged / right));
        }
        public static sbyte MergeInitializedLocalSignedEffectfulPostProcessing(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            return SideEffectSigned(merged);
        }
        private static sbyte SideEffectSigned(sbyte value) { sideEffectState++; return value; }
        public static sbyte MergeInitializedLocalSignedExtraStatement(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            sbyte extra = 1;
            return unchecked((sbyte)(merged + extra));
        }
        public static sbyte MergeInitializedLocalSignedSecondMerge(bool condition, sbyte left, sbyte right) {
            sbyte merged = left;
            if (condition) {
                merged = unchecked((sbyte)(merged + right));
                merged = unchecked((sbyte)(merged ^ left));
            } else {
                merged = unchecked((sbyte)(merged - right));
                merged = unchecked((sbyte)(merged ^ right));
            }
            if (left < 0) merged = right;
            return unchecked((sbyte)(merged + 1));
        }
        public static byte MergeOverLimit(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) {
                merged = left;
                merged = unchecked((byte)(merged + right));
                merged = unchecked((byte)(merged ^ left));
                merged = unchecked((byte)(merged - right));
                merged = unchecked((byte)(merged ^ right));
            } else merged = right;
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
        public static byte MergeInitializedLocalValid(sbyte condition, byte left, byte right) {
            byte merged = left;
            if (condition < 0) {
                merged = unchecked((byte)(merged + right));
                merged = unchecked((byte)(merged ^ left));
            } else {
                merged = unchecked((byte)(merged - right));
                merged = unchecked((byte)(merged ^ right));
            }
            return merged;
        }
        public static byte MergeEffectfulInitializer(sbyte condition, byte left, byte right) {
            byte merged = SideEffect(left);
            if (condition < 0) merged = left; else merged = right;
            return merged;
        }
        public static byte MergeCheckedInitializer(sbyte condition, byte left, byte right) {
            byte merged = checked((byte)(left + 1));
            if (condition < 0) merged = left; else merged = right;
            return merged;
        }
        public static byte MergeWithPostProcessing(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = left; else merged = right;
            return unchecked((byte)(merged + 1));
        }
        public static byte SingleArmUpdate(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) result = replacement;
            return result;
        }
        public static sbyte SingleArmUpdateSigned(bool condition, sbyte value, sbyte replacement) {
            sbyte result = value;
            if (condition) result = replacement;
            return result;
        }
        public static sbyte SingleArmUpdateSignedSequence(bool condition, sbyte value, sbyte replacement) {
            sbyte result = value;
            if (condition) {
                result = unchecked((sbyte)(result + replacement));
                result = unchecked((sbyte)(result ^ 0x5a));
            }
            return result;
        }
        public static byte SingleArmUpdateSequence(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) {
                result = unchecked((byte)(result + replacement));
                result = unchecked((byte)(result ^ 0x5a));
                result = unchecked((byte)(result + value));
                result = unchecked((byte)(result ^ replacement));
            }
            return result;
        }
        public static byte SingleArmUpdateOverLimit(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) {
                result = unchecked((byte)(result + replacement));
                result = unchecked((byte)(result ^ 0x5a));
                result = unchecked((byte)(result + value));
                result = unchecked((byte)(result ^ replacement));
                result = unchecked((byte)(result + 1));
            }
            return result;
        }
        public static byte SingleArmUpdateElse(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) {
                result = unchecked((byte)(result + replacement));
                result = unchecked((byte)(result ^ 0x5a));
            } else { }
            return result;
        }
        public static byte SingleArmUpdateDifferentLocal(bool condition, byte value, byte replacement) {
            byte result = value;
            byte scratch = replacement;
            if (condition) {
                scratch = unchecked((byte)(scratch + value));
                scratch = unchecked((byte)(scratch ^ replacement));
            }
            return result;
        }
        public static byte SingleArmUpdateWithEffect(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) result = SideEffect(replacement);
            return result;
        }
        public static byte SingleArmUpdateWithFault(bool condition, byte value, byte divisor) {
            byte result = value;
            if (condition) result = unchecked((byte)(value / divisor));
            return result;
        }
        public static byte SingleArmUpdateWithExtraArmStatement(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) { result = replacement; SideEffect(value); }
            return result;
        }
        public static byte SingleArmCompoundUpdate(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) result += replacement;
            return result;
        }
        public static byte SingleArmUpdateWithExtraStatement(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) result = replacement;
            result = unchecked((byte)(result + 1));
            return result;
        }
        public static byte SingleArmUpdateTwice(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) result = replacement;
            if (condition) result = value;
            return result;
        }
        public static byte SingleArmUpdateDifferentReturn(bool condition, byte value, byte replacement) {
            byte result = value;
            if (condition) result = replacement;
            return value;
        }
        public static byte MergeWithEffectfulPostProcessing(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = left; else merged = right;
            return SideEffect(merged);
        }
        public static byte MergeWithExtraPostMergeStatement(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = left; else merged = right;
            merged = unchecked((byte)(merged + 1));
            return merged;
        }
        public static byte MergeTwice(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) merged = left; else merged = right;
            if (left == 0) merged = unchecked((byte)(merged + right)); else merged = unchecked((byte)(merged ^ right));
            return merged;
        }
        public static byte MergeWithExtraArmStatement(sbyte condition, byte left, byte right) {
            byte merged;
            if (condition < 0) { merged = left; SideEffect(right); } else merged = right;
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
HardwareFrontendResult initializedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalValid",
        ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(initializedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      initializedMerge.CandidateDesign is not null,
    "A pure initializer must execute before a bounded assigned-local branch merge: " +
    string.Join(" | ", initializedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<sbyte, byte, byte, byte> initializedMergeMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeInitializedLocalValid")!
        .CreateDelegate<Func<sbyte, byte, byte, byte>>();
HardwareFrontendResult assignedSequence = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeAssignedSequence",
        ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(assignedSequence.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      assignedSequence.CandidateDesign is not null,
    "Short straight-line scalar assignments in both branches must merge: " +
    string.Join(" | ", assignedSequence.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<sbyte, byte, byte, byte> assignedSequenceMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeAssignedSequence")!
        .CreateDelegate<Func<sbyte, byte, byte, byte>>();
HardwareFrontendResult assignedSignedSequence = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeAssignedSequenceSigned",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(assignedSignedSequence.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      assignedSignedSequence.CandidateDesign is not null,
    "Short straight-line assignments in both branches must preserve signed scalar support: " +
    string.Join(" | ", assignedSignedSequence.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Check(assignedSignedSequence.CandidateDesign!.Modules.Single().Ports
        .Single(port => port.Direction == HwPortDirection.Output).Type ==
      new HwBitVectorType(8, HwSignedness.Signed),
    "Signed branch-sequence merge preserves its 8-bit signed output type.");
Func<bool, sbyte, sbyte, sbyte> assignedSignedSequenceMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeAssignedSequenceSigned")!
        .CreateDelegate<Func<bool, sbyte, sbyte, sbyte>>();
int signedBranchSequenceVectors = 0;
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
foreach (bool condition in new[] { false, true })
{
    sbyte expected = assignedSignedSequenceMethod(condition, (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(assignedSignedSequence.CandidateDesign!,
        condition ? 1 : 0, left, right));
    Check(actual == expected,
        "Signed assigned-branch sequence differs from the independent C# oracle.");
    signedBranchSequenceVectors++;
}
HwDesign assignedSignedSelectorMutant = assignedSignedSequence.CandidateDesign! with
{
    Modules = assignedSignedSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Evaluate(assignedSignedSelectorMutant, 1, left, 1) !=
        unchecked((byte)assignedSignedSequenceMethod(true, (sbyte)left, 1))),
    "Independent signed C# oracle detects a swapped branch selector/mux-arm mutation.");
HwDesign assignedSignedOperationMutant = assignedSignedSequence.CandidateDesign! with
{
    Modules = assignedSignedSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "xor" } xor
            ? xor with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Evaluate(assignedSignedOperationMutant, 1, left, 0x35) !=
        unchecked((byte)assignedSignedSequenceMethod(true, (sbyte)left, 0x35))),
    "Independent signed C# oracle detects a changed later branch-local operation.");
var assignedSignedSequenceSerializer = new CanonicalHwirSerializer();
HwValidationResult assignedSignedSequenceValidation = new FailClosedHardwareIrValidator()
    .Validate(assignedSignedSequence.CandidateDesign!);
Check(assignedSignedSequenceValidation.Accepted && assignedSignedSequenceValidation.Validated is not null,
    "Signed branch-sequence candidate passes fail-closed HWIR validation.");
byte[] assignedSignedSequenceBytes = assignedSignedSequenceSerializer.Serialize(
    assignedSignedSequenceValidation.Validated!);
HwDesign assignedSignedSequenceDecoded = assignedSignedSequenceSerializer.Deserialize(
    assignedSignedSequenceBytes);
HwValidationResult assignedSignedSequenceRoundTrip = new FailClosedHardwareIrValidator()
    .Validate(assignedSignedSequenceDecoded);
Check(assignedSignedSequenceRoundTrip.Accepted && assignedSignedSequenceRoundTrip.Validated is not null &&
      assignedSignedSequenceBytes.SequenceEqual(
          assignedSignedSequenceSerializer.Serialize(assignedSignedSequenceRoundTrip.Validated!)),
    "Signed branch-sequence HWIR passes fail-closed validation and canonical byte round-trip.");
Console.WriteLine($"S1 signed assigned-branch sequence: {signedBranchSequenceVectors} Boolean×sbyte×sbyte C# oracle vectors PASS; signed output and canonical HWIR round-trip PASS; selector and operation mutations detected.");
HardwareFrontendResult initializedSignedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSigned",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(initializedSignedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted && initializedSignedMerge.CandidateDesign is not null,
    "An exact-type signed initializer must precede the bounded two-branch assignment sequence: " +
    string.Join(" | ", initializedSignedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Check(initializedSignedMerge.CandidateDesign!.Modules.Single().Ports.Single(port => port.Direction == HwPortDirection.Output).Type ==
      new HwBitVectorType(8, HwSignedness.Signed), "Initialized signed branch-sequence merge preserves its signed 8-bit output.");
Func<bool, sbyte, sbyte, sbyte> initializedSignedMergeMethod = assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeInitializedLocalSigned")!
    .CreateDelegate<Func<bool, sbyte, sbyte, sbyte>>();
int initializedSignedMergeVectors = 0;
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
foreach (bool condition in new[] { false, true })
{
    sbyte expected = initializedSignedMergeMethod(condition, (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(initializedSignedMerge.CandidateDesign!, condition ? 1 : 0, left, right));
    Check(actual == expected, "Initialized signed branch sequence differs from independent C# oracle.");
    initializedSignedMergeVectors++;
}
HwDesign initializedSignedSelectorMutant = initializedSignedMerge.CandidateDesign! with
{
    Modules = initializedSignedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left => Evaluate(initializedSignedSelectorMutant, 1, left, 1) !=
        unchecked((byte)initializedSignedMergeMethod(true, (sbyte)left, 1))), "Oracle detects initializer-path mux-arm mutation.");
HwDesign initializedSignedOperationMutant = initializedSignedMerge.CandidateDesign! with
{
    Modules = initializedSignedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "xor" } xor ? xor with { Opcode = "or" } : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left => Evaluate(initializedSignedOperationMutant, 1, left, 0x35) !=
        unchecked((byte)initializedSignedMergeMethod(true, (sbyte)left, 0x35))), "Oracle detects later branch-local operation mutation.");
var initializedSignedModule = initializedSignedMerge.CandidateDesign!.Modules.Single();
var initializedSignedLeftPort = initializedSignedModule.Ports.Single(port => port.Name == "left").Name;
var initializedSignedMap = initializedSignedMerge.CandidateDesign!.Modules.Single().Nodes.OfType<HwOperationNode>().ToDictionary(node => node.Id, StringComparer.Ordinal);
string StripInitializedSignedCasts(string valueId)
{
    while (initializedSignedMap.TryGetValue(valueId, out HwOperationNode? cast) && cast.Operands.Count == 1 && cast.Opcode is "bitcast" or "zext" or "sext" or "trunc") valueId = cast.Operands[0];
    return valueId;
}
HwDesign initializedSignedInitializerMutant = initializedSignedMerge.CandidateDesign! with
{
    Modules = initializedSignedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "add" } add &&
                StripInitializedSignedCasts(add.Operands[0]) == initializedSignedLeftPort
            ? add with { Operands = [add.Operands[1], add.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left => Evaluate(initializedSignedInitializerMutant, 1, left, 0x35) !=
        unchecked((byte)initializedSignedMergeMethod(true, (sbyte)left, 0x35))), "Oracle detects initializer value mutation.");
var initializedSignedSerializer = new CanonicalHwirSerializer();
HwValidationResult initializedSignedValidation = new FailClosedHardwareIrValidator().Validate(initializedSignedMerge.CandidateDesign!);
Check(initializedSignedValidation.Accepted && initializedSignedValidation.Validated is not null, "Initialized signed candidate passes fail-closed HWIR validation.");
byte[] initializedSignedBytes = initializedSignedSerializer.Serialize(initializedSignedValidation.Validated!);
HwDesign initializedSignedDecoded = initializedSignedSerializer.Deserialize(initializedSignedBytes);
HwValidationResult initializedSignedRoundTrip = new FailClosedHardwareIrValidator().Validate(initializedSignedDecoded);
Check(initializedSignedRoundTrip.Accepted && initializedSignedRoundTrip.Validated is not null && initializedSignedBytes.SequenceEqual(initializedSignedSerializer.Serialize(initializedSignedRoundTrip.Validated!)),
    "Initialized signed HWIR passes validation and canonical byte round-trip.");
Console.WriteLine($"S1 initialized signed branch-sequence: {initializedSignedMergeVectors} Boolean×sbyte×sbyte C# oracle vectors PASS; signed output and canonical HWIR round-trip PASS; mux, recurrence and operation mutations detected.");
HardwareFrontendResult initializedSignedPostProcessedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSignedPostProcessing",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Console.WriteLine($"Initialized signed merge + post-processing probe: {initializedSignedPostProcessedMerge.Admission.Verdict}; " +
    string.Join(" | ", initializedSignedPostProcessedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Check(initializedSignedPostProcessedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      initializedSignedPostProcessedMerge.CandidateDesign is not null,
    "An initialized signed branch merge followed by a pure wrapping scalar return expression is admitted.");
Check(initializedSignedPostProcessedMerge.CandidateDesign!.Modules.Single().Ports
          .Single(port => port.Direction == HwPortDirection.Output).Type ==
      new HwBitVectorType(8, HwSignedness.Signed),
    "Initialized signed merge post-processing preserves the signed 8-bit output.");
Func<bool, sbyte, sbyte, sbyte> initializedSignedPostProcessedMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!
        .GetMethod("MergeInitializedLocalSignedPostProcessing")!
        .CreateDelegate<Func<bool, sbyte, sbyte, sbyte>>();
int initializedSignedPostProcessedVectors = 0;
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
foreach (bool condition in new[] { false, true })
{
    sbyte expected = initializedSignedPostProcessedMethod(condition, (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(
        initializedSignedPostProcessedMerge.CandidateDesign!, condition ? 1 : 0, left, right));
    Check(actual == expected,
        "Initialized signed post-merge expression differs from independent C# oracle.");
    initializedSignedPostProcessedVectors++;
}
HwDesign initializedSignedPostProcessedSelectorMutant =
    initializedSignedPostProcessedMerge.CandidateDesign! with
    {
        Modules = initializedSignedPostProcessedMerge.CandidateDesign!.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
                ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
                : node).ToArray()
        }).ToArray()
    };
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Evaluate(initializedSignedPostProcessedSelectorMutant, 1, left, 1) !=
        unchecked((byte)initializedSignedPostProcessedMethod(true, (sbyte)left, 1))),
    "Oracle detects a post-merge selector/mux-arm mutation.");
var initializedPostProcessedModule = initializedSignedPostProcessedMerge.CandidateDesign!.Modules.Single();
var initializedPostProcessedOperations = initializedPostProcessedModule.Nodes
    .OfType<HwOperationNode>().ToDictionary(node => node.Id, StringComparer.Ordinal);
string StripInitializedPostProcessedCasts(string valueId)
{
    while (initializedPostProcessedOperations.TryGetValue(valueId, out HwOperationNode? cast) &&
           cast.Operands.Count == 1 && cast.Opcode is "bitcast" or "zext" or "sext" or "trunc")
        valueId = cast.Operands[0];
    return valueId;
}
string initializedPostProcessedOutputValue = StripInitializedPostProcessedCasts(
    initializedPostProcessedModule.Nodes.OfType<HwOutputDriveNode>().Single().Value);
string initializedPostProcessedReturnAddId = initializedPostProcessedOutputValue;
Check(initializedPostProcessedOperations.TryGetValue(initializedPostProcessedReturnAddId,
          out HwOperationNode? initializedPostProcessedReturnAdd) &&
      initializedPostProcessedReturnAdd.Opcode == "add",
    "Final signed post-processing expression is represented as the output-driving add.");
HwDesign initializedSignedPostProcessedFinalMutation =
    initializedSignedPostProcessedMerge.CandidateDesign! with
    {
        Modules = initializedSignedPostProcessedMerge.CandidateDesign!.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode op &&
                    op.Id == initializedPostProcessedReturnAddId
                ? op with { Opcode = "sub" }
                : node).ToArray()
        }).ToArray()
    };
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Evaluate(initializedSignedPostProcessedFinalMutation, 1, left, 0x35) !=
        unchecked((byte)initializedSignedPostProcessedMethod(true, (sbyte)left, 0x35))),
    "Oracle detects a final post-merge add-to-sub mutation.");
HwDesign initializedSignedPostProcessedInitializerMutation =
    initializedSignedPostProcessedMerge.CandidateDesign! with
    {
        Modules = initializedSignedPostProcessedMerge.CandidateDesign!.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode op && op.Opcode == "add" &&
                    op.Id != initializedPostProcessedReturnAddId
                ? op with { Operands = [op.Operands[1], op.Operands[1]] }
                : node).ToArray()
        }).ToArray()
    };
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Evaluate(initializedSignedPostProcessedInitializerMutation, 1, left, 0x35) !=
        unchecked((byte)initializedSignedPostProcessedMethod(true, (sbyte)left, 0x35))),
    "Oracle detects mutation of the initialized value feeding a branch recurrence.");
HwDesign initializedSignedPostProcessedRecurrenceMutation =
    initializedSignedPostProcessedMerge.CandidateDesign! with
    {
        Modules = initializedSignedPostProcessedMerge.CandidateDesign!.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode op && op.Opcode == "xor"
                ? op with { Opcode = "or" }
                : node).ToArray()
        }).ToArray()
    };
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Evaluate(initializedSignedPostProcessedRecurrenceMutation, 1, left, 0x35) !=
        unchecked((byte)initializedSignedPostProcessedMethod(true, (sbyte)left, 0x35))),
    "Oracle detects mutation of a branch-local recurrence operation.");
var initializedSignedPostProcessedSerializer = new CanonicalHwirSerializer();
HwValidationResult initializedSignedPostProcessedValidation = new FailClosedHardwareIrValidator()
    .Validate(initializedSignedPostProcessedMerge.CandidateDesign!);
Check(initializedSignedPostProcessedValidation.Accepted &&
      initializedSignedPostProcessedValidation.Validated is not null,
    "Initialized signed post-processed candidate passes fail-closed HWIR validation.");
byte[] initializedSignedPostProcessedBytes = initializedSignedPostProcessedSerializer
    .Serialize(initializedSignedPostProcessedValidation.Validated!);
HwDesign initializedSignedPostProcessedDecoded = initializedSignedPostProcessedSerializer
    .Deserialize(initializedSignedPostProcessedBytes);
HwValidationResult initializedSignedPostProcessedRoundTrip = new FailClosedHardwareIrValidator()
    .Validate(initializedSignedPostProcessedDecoded);
Check(initializedSignedPostProcessedRoundTrip.Accepted &&
      initializedSignedPostProcessedRoundTrip.Validated is not null &&
      initializedSignedPostProcessedBytes.SequenceEqual(initializedSignedPostProcessedSerializer
          .Serialize(initializedSignedPostProcessedRoundTrip.Validated!)),
    "Initialized signed post-processed HWIR passes canonical byte round-trip.");
HardwareFrontendResult initializedSignedCheckedPostProcessing = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSignedCheckedPostProcessing",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(initializedSignedCheckedPostProcessing.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Checked post-merge arithmetic is refused.");
HardwareFrontendResult initializedSignedFaultingPostProcessing = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSignedFaultingPostProcessing",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(initializedSignedFaultingPostProcessing.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Faulting division in the post-merge return expression is refused.");
HardwareFrontendResult initializedSignedEffectfulPostProcessing = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSignedEffectfulPostProcessing",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(initializedSignedEffectfulPostProcessing.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Effectful post-merge return expression is refused.");
HardwareFrontendResult initializedSignedExtraStatement = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSignedExtraStatement",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(initializedSignedExtraStatement.Admission.Verdict == HwAdmissionVerdict.Refused,
    "An extra statement after the initialized merge is refused.");
HardwareFrontendResult initializedSignedSecondMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeInitializedLocalSignedSecondMerge",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(initializedSignedSecondMerge.Admission.Verdict == HwAdmissionVerdict.Refused,
    "A second conditional merge remains refused after post-processing.");
Console.WriteLine($"S1 initialized signed merge + post-processing: {initializedSignedPostProcessedVectors} Boolean×sbyte×sbyte oracle vectors PASS; signed output and canonical HWIR round-trip PASS; initializer, mux, recurrence and final operation mutations detected; checked/faulting/effectful/extra-statement/second-merge forms refused.");
HardwareFrontendResult sequentialInitializedSignedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeSequentialInitializedSigned",
        ["System.Boolean", "System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(sequentialInitializedSignedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sequentialInitializedSignedMerge.CandidateDesign is not null,
    "Two exact sequential initialized-local merges of one signed scalar are admitted: " +
    string.Join(" | ", sequentialInitializedSignedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Check(sequentialInitializedSignedMerge.CandidateDesign!.Modules.Single().Ports
          .Single(port => port.Direction == HwPortDirection.Output).Type ==
      new HwBitVectorType(8, HwSignedness.Signed),
    "Sequential signed merges preserve the signed 8-bit result type.");
Func<bool, bool, sbyte, sbyte, sbyte> sequentialInitializedSignedMergeMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!
        .GetMethod("MergeSequentialInitializedSigned")!
        .CreateDelegate<Func<bool, bool, sbyte, sbyte, sbyte>>();
int sequentialInitializedSignedMergeVectors = 0;
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
foreach (bool firstCondition in new[] { false, true })
foreach (bool secondCondition in new[] { false, true })
{
    sbyte expected = sequentialInitializedSignedMergeMethod(firstCondition, secondCondition,
        (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(sequentialInitializedSignedMerge.CandidateDesign!,
        firstCondition ? 1 : 0, secondCondition ? 1 : 0, left, right));
    Check(actual == expected,
        "Two sequential signed branch merges differ from the independent C# oracle.");
    sequentialInitializedSignedMergeVectors++;
}
var sequentialInitializedSignedModule = sequentialInitializedSignedMerge.CandidateDesign!.Modules.Single();
HwOperationNode[] sequentialMergeMuxes = sequentialInitializedSignedModule.Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "mux").ToArray();
Check(sequentialMergeMuxes.Length == 2,
    "The two sequential source merges lower to exactly two muxes.");
HwDesign SwapSequentialMergeMux(HwOperationNode selectedMux) =>
    sequentialInitializedSignedMerge.CandidateDesign! with
    {
        Modules = sequentialInitializedSignedMerge.CandidateDesign!.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode mux && mux.Id == selectedMux.Id
                ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
                : node).ToArray()
        }).ToArray()
    };
foreach (HwOperationNode mux in sequentialMergeMuxes)
{
    HwDesign muxMutation = SwapSequentialMergeMux(mux);
    Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
            Enumerable.Range(sbyte.MinValue, 256).Any(right =>
                new[] { false, true }.Any(firstCondition =>
                    new[] { false, true }.Any(secondCondition =>
                        unchecked((sbyte)(byte)Evaluate(muxMutation, firstCondition ? 1 : 0,
                            secondCondition ? 1 : 0, left, right)) !=
                        sequentialInitializedSignedMergeMethod(firstCondition, secondCondition,
                            (sbyte)left, (sbyte)right))))),
        "Independent C# oracle detects a swapped mux arm in each sequential merge.");
}
HwOperationNode secondMergeAdd = sequentialInitializedSignedModule.Nodes.OfType<HwOperationNode>()
    .Last(node => node.Opcode == "add");
HwDesign sequentialSecondRecurrenceMutation = sequentialInitializedSignedMerge.CandidateDesign! with
{
    Modules = sequentialInitializedSignedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == secondMergeAdd.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Enumerable.Range(sbyte.MinValue, 256).Any(right =>
            new[] { false, true }.Any(firstCondition =>
                new[] { false, true }.Any(secondCondition =>
                    unchecked((sbyte)(byte)Evaluate(sequentialSecondRecurrenceMutation,
                        firstCondition ? 1 : 0, secondCondition ? 1 : 0, left, right)) !=
                    sequentialInitializedSignedMergeMethod(firstCondition, secondCondition,
                        (sbyte)left, (sbyte)right))))),
    "Independent C# oracle detects a second-merge recurrence mutation.");
var sequentialInitializedSignedSerializer = new CanonicalHwirSerializer();
HwValidationResult sequentialInitializedSignedValidation = new FailClosedHardwareIrValidator()
    .Validate(sequentialInitializedSignedMerge.CandidateDesign!);
Check(sequentialInitializedSignedValidation.Accepted && sequentialInitializedSignedValidation.Validated is not null,
    "Two sequential signed merges pass fail-closed HWIR validation.");
byte[] sequentialInitializedSignedBytes = sequentialInitializedSignedSerializer
    .Serialize(sequentialInitializedSignedValidation.Validated!);
HwDesign sequentialInitializedSignedDecoded = sequentialInitializedSignedSerializer
    .Deserialize(sequentialInitializedSignedBytes);
HwValidationResult sequentialInitializedSignedRoundTrip = new FailClosedHardwareIrValidator()
    .Validate(sequentialInitializedSignedDecoded);
Check(sequentialInitializedSignedRoundTrip.Accepted && sequentialInitializedSignedRoundTrip.Validated is not null &&
      sequentialInitializedSignedBytes.SequenceEqual(sequentialInitializedSignedSerializer
          .Serialize(sequentialInitializedSignedRoundTrip.Validated!)),
    "Two sequential signed merges pass canonical HWIR serialize/deserialize/revalidate round-trip.");
foreach (string refusedMethod in new[]
         {
             "MergeSequentialDifferentLocalSigned",
             "MergeSequentialCheckedSigned", "MergeSequentialFaultingSigned",
             "MergeSequentialEffectfulSigned", "MergeSequentialExtraStatementSigned"
         })
{
    HardwareFrontendResult refusedSequentialMerge = Extract(assignedMergeInputs,
        Binding(assignedMergeInputs, refusedMethod,
            ["System.Boolean", "System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
    Check(refusedSequentialMerge.Admission.Verdict == HwAdmissionVerdict.Refused &&
          refusedSequentialMerge.CandidateDesign is null,
        $"Unsupported sequential-merge mutation {refusedMethod} is refused.");
}
const string emptyBodyProbeSource = "namespace Probe { public static class Words { public static sbyte Empty() { } } }";
SyntaxTree emptyBodyProbeTree = CSharpSyntaxTree.ParseText(emptyBodyProbeSource, path: "EmptyBodyProbe.cs");
CSharpCompilation emptyBodyProbeCompilation = CSharpCompilation.Create("EmptyBodyProbe",
    [emptyBodyProbeTree], [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax emptyBodyProbeSyntax =
    emptyBodyProbeTree.GetRoot().DescendantNodes()
        .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>()
        .Single(method => method.Identifier.ValueText == "Empty");
SemanticModel emptyBodyProbeModel = emptyBodyProbeCompilation.GetSemanticModel(emptyBodyProbeTree);
IMethodSymbol emptyBodyProbeSymbol = emptyBodyProbeModel.GetDeclaredSymbol(emptyBodyProbeSyntax)!;
IMethodBodyOperation emptyBodyProbeOperation =
    (IMethodBodyOperation)emptyBodyProbeModel.GetOperation(emptyBodyProbeSyntax)!;
MethodInfo assignedMergeAdmissionProbe = typeof(RoslynHardwareBodyInspector).GetMethod(
    "IsAssignedLocalBranchMerge", BindingFlags.NonPublic | BindingFlags.Static)!;
bool emptyBodyMergeAdmission = (bool)assignedMergeAdmissionProbe.Invoke(null,
    [emptyBodyProbeOperation.BlockBody, emptyBodyProbeSymbol.ReturnType, Array.Empty<BasicBlock>()])!;
Check(!emptyBodyMergeAdmission,
    "An invalid empty scalar body is rejected cleanly before assigned-merge indexing.");
Console.WriteLine($"S1 two sequential initialized signed merges: {sequentialInitializedSignedMergeVectors} Boolean×Boolean×sbyte×sbyte oracle vectors PASS; signed output and canonical HWIR round-trip PASS; both mux polarities and second-merge recurrence mutations detected; third/different-target/checked/faulting/effectful/extra-statement forms refused.");
HardwareFrontendResult sequentialThreeMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeSequentialInitializedSignedThree",
        ["System.Boolean", "System.Boolean", "System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(sequentialThreeMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sequentialThreeMerge.CandidateDesign is not null,
    "Exactly three sequential same-local signed merges are admitted: " +
    string.Join(" | ", sequentialThreeMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<bool, bool, bool, sbyte, sbyte, sbyte> sequentialThreeMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeSequentialInitializedSignedThree")!
        .CreateDelegate<Func<bool, bool, bool, sbyte, sbyte, sbyte>>();
int sequentialThreeVectors = 0;
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
for (int selectors = 0; selectors < 8; selectors++)
{
    bool first = (selectors & 1) != 0, second = (selectors & 2) != 0, third = (selectors & 4) != 0;
    sbyte expected = sequentialThreeMethod(first, second, third, (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(sequentialThreeMerge.CandidateDesign!,
        first ? 1 : 0, second ? 1 : 0, third ? 1 : 0, left, right));
    Check(actual == expected, "Three sequential signed branch merges differ from independent C# execution.");
    sequentialThreeVectors++;
}
HwOperationNode[] sequentialThreeMuxes = sequentialThreeMerge.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "mux").ToArray();
Check(sequentialThreeMuxes.Length == 3, "Three source merges lower to exactly three muxes.");
foreach (HwOperationNode selectedMux in sequentialThreeMuxes)
{
    HwDesign mutation = sequentialThreeMerge.CandidateDesign! with
    {
        Modules = sequentialThreeMerge.CandidateDesign!.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode mux && mux.Id == selectedMux.Id
                ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] } : node).ToArray()
        }).ToArray()
    };
    Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
            Enumerable.Range(sbyte.MinValue, 256).Any(right =>
                Enumerable.Range(0, 8).Any(bits =>
                {
                    bool first = (bits & 1) != 0, second = (bits & 2) != 0, third = (bits & 4) != 0;
                    return unchecked((sbyte)(byte)Evaluate(mutation, first ? 1 : 0, second ? 1 : 0,
                        third ? 1 : 0, left, right)) != sequentialThreeMethod(first, second, third,
                        (sbyte)left, (sbyte)right);
                }))), "Independent oracle detects each of the three mux-polarity mutations.");
}
var sequentialThreeValidated = new FailClosedHardwareIrValidator().Validate(sequentialThreeMerge.CandidateDesign!);
Check(sequentialThreeValidated.Accepted && sequentialThreeValidated.Validated is not null,
    "Three sequential signed merges pass fail-closed HWIR validation.");
var sequentialThreeSerializer = new CanonicalHwirSerializer();
byte[] sequentialThreeBytes = sequentialThreeSerializer.Serialize(sequentialThreeValidated.Validated!);
HwValidationResult sequentialThreeRoundTrip = new FailClosedHardwareIrValidator().Validate(
    sequentialThreeSerializer.Deserialize(sequentialThreeBytes));
Check(sequentialThreeRoundTrip.Accepted && sequentialThreeRoundTrip.Validated is not null &&
      sequentialThreeBytes.SequenceEqual(sequentialThreeSerializer.Serialize(sequentialThreeRoundTrip.Validated!)),
    "Three sequential signed merges pass canonical HWIR byte round-trip.");
foreach (string refusedThreeMethod in new[]
         {
             "MergeSequentialInitializedSignedFour", "MergeSequentialInitializedSignedThreeChecked",
             "MergeSequentialInitializedSignedThreeFaulting", "MergeSequentialInitializedSignedThreeEffectful",
             "MergeSequentialInitializedSignedThreeDifferentTarget",
             "MergeSequentialInitializedSignedThreeExtraStatement"
         })
{
    HardwareFrontendResult refusal = Extract(assignedMergeInputs,
        Binding(assignedMergeInputs, refusedThreeMethod,
            refusedThreeMethod.EndsWith("Four", StringComparison.Ordinal)
                ? ["System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean", "System.SByte", "System.SByte"]
                : ["System.Boolean", "System.Boolean", "System.Boolean", "System.SByte", "System.SByte"],
            "System.SByte", 8, "signed"), pins);
    Check(refusal.Admission.Verdict == HwAdmissionVerdict.Refused && refusal.CandidateDesign is null,
        $"Unsupported three-merge variant {refusedThreeMethod} is refused.");
}
Console.WriteLine($"S1 three sequential initialized signed merges: {sequentialThreeVectors} Boolean×Boolean×Boolean×sbyte×sbyte oracle vectors PASS; three mux mutations detected; canonical HWIR round-trip PASS; fourth/different-target/checked/faulting/effectful variants refused.");
HardwareFrontendResult sequentialThreePost = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeSequentialInitializedSignedThirdPostProcessing",
        ["System.Boolean", "System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(sequentialThreePost.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sequentialThreePost.CandidateDesign is not null,
    "Three exact merges may feed the already-supported pure post-merge expression.");
Func<bool, bool, sbyte, sbyte, sbyte> sequentialThreePostMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeSequentialInitializedSignedThirdPostProcessing")!
        .CreateDelegate<Func<bool, bool, sbyte, sbyte, sbyte>>();
foreach (int left in new[] { -128, -1, 0, 1, 127 })
foreach (int right in new[] { -128, -1, 0, 1, 127 })
foreach (int selectors in new[] { 0, 1, 2, 3 })
{
    bool first = (selectors & 1) != 0, second = (selectors & 2) != 0;
    sbyte expected = sequentialThreePostMethod(first, second, (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(sequentialThreePost.CandidateDesign!,
        first ? 1 : 0, second ? 1 : 0, left, right));
    Check(actual == expected, "Three-merge post-processing differs from the independent C# oracle.");
}
HardwareFrontendResult sequentialPostProcessedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeSequentialInitializedSignedPostProcessing",
        ["System.Boolean", "System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(sequentialPostProcessedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sequentialPostProcessedMerge.CandidateDesign is not null,
    "Two exact sequential signed merges followed by a pure expression on the merged target are admitted: " +
    string.Join(" | ", sequentialPostProcessedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<bool, bool, sbyte, sbyte, sbyte> sequentialPostProcessedMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeSequentialInitializedSignedPostProcessing")!
        .CreateDelegate<Func<bool, bool, sbyte, sbyte, sbyte>>();
int sequentialPostProcessedVectors = 0;
for (int left = sbyte.MinValue; left <= sbyte.MaxValue; left++)
for (int right = sbyte.MinValue; right <= sbyte.MaxValue; right++)
foreach (bool firstCondition in new[] { false, true })
foreach (bool secondCondition in new[] { false, true })
{
    sbyte expected = sequentialPostProcessedMethod(firstCondition, secondCondition, (sbyte)left, (sbyte)right);
    sbyte actual = unchecked((sbyte)(byte)Evaluate(sequentialPostProcessedMerge.CandidateDesign!,
        firstCondition ? 1 : 0, secondCondition ? 1 : 0, left, right));
    Check(actual == expected, "Two-merge post-processing differs from independent C# execution.");
    sequentialPostProcessedVectors++;
}
HwOperationNode[] sequentialPostProcessedAdds = sequentialPostProcessedMerge.CandidateDesign!.Modules.Single()
    .Nodes.OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode sequentialPostProcessedFinalAdd = sequentialPostProcessedAdds.Last();
HwDesign sequentialPostProcessedFinalMutation = sequentialPostProcessedMerge.CandidateDesign! with
{
    Modules = sequentialPostProcessedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == sequentialPostProcessedFinalAdd.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(left =>
        Enumerable.Range(sbyte.MinValue, 256).Any(right =>
            new[] { false, true }.Any(firstCondition =>
                new[] { false, true }.Any(secondCondition =>
                    unchecked((sbyte)(byte)Evaluate(sequentialPostProcessedFinalMutation,
                        firstCondition ? 1 : 0, secondCondition ? 1 : 0, left, right)) !=
                    sequentialPostProcessedMethod(firstCondition, secondCondition, (sbyte)left, (sbyte)right))))),
    "Independent C# oracle detects mutation of the final post-merge expression.");
foreach (string refusedPostMergeMethod in new[]
         {
             "MergeSequentialInitializedSignedCheckedPostProcessing",
             "MergeSequentialInitializedSignedFaultingPostProcessing",
             "MergeSequentialInitializedSignedEffectfulPostProcessing",
             "MergeSequentialInitializedSignedExtraPostProcessing"
         })
{
    HardwareFrontendResult refusedPostMerge = Extract(assignedMergeInputs,
        Binding(assignedMergeInputs, refusedPostMergeMethod,
            ["System.Boolean", "System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
    Check(refusedPostMerge.Admission.Verdict == HwAdmissionVerdict.Refused &&
          refusedPostMerge.CandidateDesign is null,
        $"Unsupported two-merge post-processing form {refusedPostMergeMethod} is refused.");
}
Console.WriteLine($"S1 two merges + scalar post-expression: {sequentialPostProcessedVectors} Boolean×Boolean×sbyte×sbyte independent C# oracle vectors PASS; final add mutation detected; checked/faulting/effectful return expressions refused; exact three-merge post-expression checked separately.");
HardwareFrontendResult sequentialUninitializedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeTwice",
        ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(sequentialUninitializedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      sequentialUninitializedMerge.CandidateDesign is not null,
    "Two sequential uninitialized-local merges preserve the existing bounded same-target form: " +
    string.Join(" | ", sequentialUninitializedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<sbyte, byte, byte, byte> sequentialUninitializedMergeMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeTwice")!
        .CreateDelegate<Func<sbyte, byte, byte, byte>>();
int sequentialUninitializedMergeVectors = 0;
foreach (sbyte condition in new sbyte[] { -1, 0 })
for (int left = 0; left <= byte.MaxValue; left++)
for (int right = 0; right <= byte.MaxValue; right++)
{
    byte expected = sequentialUninitializedMergeMethod(condition, (byte)left, (byte)right);
    byte actual = (byte)Evaluate(sequentialUninitializedMerge.CandidateDesign!, condition, left, right);
    Check(actual == expected,
        "Two sequential uninitialized-local merges differ from the independent C# oracle.");
    sequentialUninitializedMergeVectors++;
}
HwOperationNode uninitializedSecondMergeAdd = sequentialUninitializedMerge.CandidateDesign!.Modules.Single()
    .Nodes.OfType<HwOperationNode>().Single(node => node.Opcode == "add");
HwDesign uninitializedSecondMergeRecurrenceMutation = sequentialUninitializedMerge.CandidateDesign! with
{
    Modules = sequentialUninitializedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == uninitializedSecondMergeAdd.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(left =>
        Enumerable.Range(0, 256).Any(right =>
            new sbyte[] { -1, 0 }.Any(condition =>
                (byte)Evaluate(uninitializedSecondMergeRecurrenceMutation, condition, left, right) !=
                sequentialUninitializedMergeMethod(condition, (byte)left, (byte)right)))),
    "Independent C# oracle detects mutation of the second uninitialized-merge recurrence.");
var sequentialUninitializedSerializer = new CanonicalHwirSerializer();
HwValidationResult sequentialUninitializedValidation = new FailClosedHardwareIrValidator()
    .Validate(sequentialUninitializedMerge.CandidateDesign!);
Check(sequentialUninitializedValidation.Accepted && sequentialUninitializedValidation.Validated is not null,
    "Two sequential uninitialized-local merges pass fail-closed HWIR validation.");
byte[] sequentialUninitializedBytes = sequentialUninitializedSerializer.Serialize(
    sequentialUninitializedValidation.Validated!);
HwDesign sequentialUninitializedDecoded = sequentialUninitializedSerializer.Deserialize(
    sequentialUninitializedBytes);
HwValidationResult sequentialUninitializedRoundTrip = new FailClosedHardwareIrValidator()
    .Validate(sequentialUninitializedDecoded);
Check(sequentialUninitializedRoundTrip.Accepted && sequentialUninitializedRoundTrip.Validated is not null &&
      sequentialUninitializedBytes.SequenceEqual(sequentialUninitializedSerializer.Serialize(
          sequentialUninitializedRoundTrip.Validated!)),
    "Two sequential uninitialized-local merges pass canonical HWIR byte round-trip.");
Console.WriteLine($"S1 two sequential uninitialized-local merges: {sequentialUninitializedMergeVectors} full byte-pair × first-selector oracle vectors PASS; second-merge recurrence mutation detected; fail-closed HWIR canonical round-trip PASS.");
HardwareFrontendResult postProcessedMerge = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "MergeWithPostProcessing",
        ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(postProcessedMerge.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      postProcessedMerge.CandidateDesign is not null,
    "A pure exact-type scalar return expression using the branch-merged local is admitted: " +
    string.Join(" | ", postProcessedMerge.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<sbyte, byte, byte, byte> postProcessedMergeMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("MergeWithPostProcessing")!
        .CreateDelegate<Func<sbyte, byte, byte, byte>>();
HardwareFrontendResult singleArmUpdate = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "SingleArmUpdate",
        ["System.Boolean", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(singleArmUpdate.Admission.Verdict == HwAdmissionVerdict.Admitted && singleArmUpdate.CandidateDesign is not null,
    "A single conditional update of an initialized exact-type scalar local is admitted: " +
    string.Join(" | ", singleArmUpdate.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<bool, byte, byte, byte> singleArmUpdateMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("SingleArmUpdate")!
        .CreateDelegate<Func<bool, byte, byte, byte>>();
int singleArmUpdateVectors = 0;
for (int value = 0; value <= byte.MaxValue; value++)
for (int replacement = 0; replacement <= byte.MaxValue; replacement++)
foreach (bool condition in new[] { false, true })
{
    Check((byte)Evaluate(singleArmUpdate.CandidateDesign!, condition ? 1 : 0, value, replacement) ==
          singleArmUpdateMethod(condition, (byte)value, (byte)replacement),
        "Single-arm conditional update differs from independent C# oracle.");
    singleArmUpdateVectors++;
}
HwDesign singleArmPolarityMutant = singleArmUpdate.CandidateDesign! with
{
    Modules = singleArmUpdate.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(value =>
        Evaluate(singleArmPolarityMutant, 1, value, value ^ 0xff) !=
        singleArmUpdateMethod(true, (byte)value, (byte)(value ^ 0xff))),
    "Independent C# oracle detects a single-arm selector-polarity/arm mutation.");
HardwareFrontendResult singleArmSignedUpdate = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "SingleArmUpdateSigned",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(singleArmSignedUpdate.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      singleArmSignedUpdate.CandidateDesign is not null,
    "A single conditional update of an initialized exact-type signed scalar local is admitted: " +
    string.Join(" | ", singleArmSignedUpdate.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwModule signedUpdateModule = singleArmSignedUpdate.CandidateDesign!.Modules.Single();
Check(signedUpdateModule.Ports.Single(port => port.Direction == HwPortDirection.Output).Type ==
      new HwBitVectorType(8, HwSignedness.Signed),
    "Single-arm signed update preserves an 8-bit signed output type.");
Func<bool, sbyte, sbyte, sbyte> singleArmSignedUpdateMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("SingleArmUpdateSigned")!
        .CreateDelegate<Func<bool, sbyte, sbyte, sbyte>>();
int singleArmSignedUpdateVectors = 0;
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
for (int replacement = sbyte.MinValue; replacement <= sbyte.MaxValue; replacement++)
foreach (bool condition in new[] { false, true })
{
    Check(unchecked((sbyte)(byte)Evaluate(singleArmSignedUpdate.CandidateDesign!, condition ? 1 : 0,
              value, replacement)) ==
          singleArmSignedUpdateMethod(condition, (sbyte)value, (sbyte)replacement),
        "Single-arm signed conditional update differs from independent C# oracle.");
    singleArmSignedUpdateVectors++;
}
HwDesign singleArmSignedPolarityMutant = singleArmSignedUpdate.CandidateDesign! with
{
    Modules = singleArmSignedUpdate.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(value =>
        Evaluate(singleArmSignedPolarityMutant, 1, value, -value) !=
        unchecked((byte)singleArmSignedUpdateMethod(true, (sbyte)value, (sbyte)-value))),
    "Independent signed C# oracle detects a single-arm selector-polarity/arm mutation.");
HardwareFrontendResult singleArmSignedSequence = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "SingleArmUpdateSignedSequence",
        ["System.Boolean", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
Check(singleArmSignedSequence.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      singleArmSignedSequence.CandidateDesign is not null,
    "A bounded same-local conditional sequence with signed sbyte values is admitted: " +
    string.Join(" | ", singleArmSignedSequence.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwModule signedSequenceModule = singleArmSignedSequence.CandidateDesign!.Modules.Single();
Check(signedSequenceModule.Ports.Single(port => port.Direction == HwPortDirection.Output).Type ==
      new HwBitVectorType(8, HwSignedness.Signed),
    "The signed one-arm sequence preserves its 8-bit signed output type.");
Func<bool, sbyte, sbyte, sbyte> singleArmSignedSequenceMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("SingleArmUpdateSignedSequence")!
        .CreateDelegate<Func<bool, sbyte, sbyte, sbyte>>();
int singleArmSignedSequenceVectors = 0;
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
for (int replacement = sbyte.MinValue; replacement <= sbyte.MaxValue; replacement++)
foreach (bool condition in new[] { false, true })
{
    Check(unchecked((sbyte)(byte)Evaluate(singleArmSignedSequence.CandidateDesign!, condition ? 1 : 0,
              value, replacement)) ==
          singleArmSignedSequenceMethod(condition, (sbyte)value, (sbyte)replacement),
        "Signed one-arm assignment sequence differs from independent C# oracle.");
    singleArmSignedSequenceVectors++;
}
HwValidationResult signedSequenceValidation = new FailClosedHardwareIrValidator()
    .Validate(singleArmSignedSequence.CandidateDesign!);
Check(signedSequenceValidation.Accepted && signedSequenceValidation.Validated is not null,
    "Signed one-arm sequence passes the fail-closed HWIR validator.");
var signedSequenceSerializer = new CanonicalHwirSerializer();
byte[] signedSequenceBytes = signedSequenceSerializer.Serialize(signedSequenceValidation.Validated!);
HwDesign signedSequenceDecoded = signedSequenceSerializer.Deserialize(signedSequenceBytes);
HwValidationResult signedSequenceRoundTrip = new FailClosedHardwareIrValidator().Validate(signedSequenceDecoded);
Check(signedSequenceRoundTrip.Accepted && signedSequenceRoundTrip.Validated is not null &&
      signedSequenceBytes.SequenceEqual(signedSequenceSerializer.Serialize(signedSequenceRoundTrip.Validated!)),
    "Signed one-arm sequence passes canonical HWIR deserialize/validate/reserialize byte equality.");
HwDesign signedSequenceSelectorMutant = singleArmSignedSequence.CandidateDesign! with
{
    Modules = singleArmSignedSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(value =>
        Evaluate(signedSequenceSelectorMutant, 1, value, (sbyte)~value) !=
        unchecked((byte)singleArmSignedSequenceMethod(true, (sbyte)value, (sbyte)~value))),
    "Independent signed C# oracle detects a signed-sequence selector/arm mutation.");
HwDesign signedSequenceOperationMutant = singleArmSignedSequence.CandidateDesign! with
{
    Modules = singleArmSignedSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "xor" } xor
            ? xor with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(value =>
        Evaluate(signedSequenceOperationMutant, 1, value, (sbyte)~value) !=
        unchecked((byte)singleArmSignedSequenceMethod(true, (sbyte)value, (sbyte)~value))),
    "Independent signed C# oracle detects a mutation to a later sequence operation.");
HardwareFrontendResult singleArmSequence = Extract(assignedMergeInputs,
    Binding(assignedMergeInputs, "SingleArmUpdateSequence",
        ["System.Boolean", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(singleArmSequence.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      singleArmSequence.CandidateDesign is not null,
    "A bounded same-local assignment sequence in one conditional arm is admitted: " +
    string.Join(" | ", singleArmSequence.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Func<bool, byte, byte, byte> singleArmSequenceMethod =
    assignedMergeAssembly.GetType("GoldenShape.Words")!.GetMethod("SingleArmUpdateSequence")!
        .CreateDelegate<Func<bool, byte, byte, byte>>();
int singleArmSequenceVectors = 0;
for (int value = 0; value <= byte.MaxValue; value++)
for (int replacement = 0; replacement <= byte.MaxValue; replacement++)
foreach (bool condition in new[] { false, true })
{
    Check((byte)Evaluate(singleArmSequence.CandidateDesign!, condition ? 1 : 0, value, replacement) ==
          singleArmSequenceMethod(condition, (byte)value, (byte)replacement),
        "Single-arm assigned-local sequence differs from independent C# oracle.");
    singleArmSequenceVectors++;
}
HwModule singleArmSequenceModule = singleArmSequence.CandidateDesign!.Modules.Single();
HwOperationNode[] singleArmSequenceTruncations = singleArmSequenceModule.Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "trunc" && node.ResultType.Width == 8).ToArray();
Check(singleArmSequenceTruncations.Length >= 4,
    "The maximum one-arm sequence preserves each narrowing step in the HWIR graph.");
Dictionary<string, HwOperationNode> singleArmSequenceOperations = singleArmSequenceModule.Nodes
    .OfType<HwOperationNode>().ToDictionary(node => node.Id, StringComparer.Ordinal);
HwOperationNode secondAssignmentXor = singleArmSequenceOperations[singleArmSequenceTruncations[1].Operands[0]];
string StripSingleArmSequenceCasts(string valueId)
{
    while (singleArmSequenceOperations.TryGetValue(valueId, out HwOperationNode? cast) && cast.Operands.Count == 1 &&
           cast.Opcode is "bitcast" or "zext" or "sext")
        valueId = cast.Operands[0];
    return valueId;
}
HwOperationNode firstAssignmentCast = singleArmSequenceOperations.Values.Single(node =>
    node.Operands.Count == 1 && node.Operands[0] == singleArmSequenceTruncations[0].Id &&
    node.Opcode is "bitcast" or "zext" or "sext" or "trunc");
Check(secondAssignmentXor.Opcode == "xor" && secondAssignmentXor.Operands.Count == 2 &&
      StripSingleArmSequenceCasts(secondAssignmentXor.Operands[0]) == singleArmSequenceTruncations[0].Id,
    "The second assignment consumes the first assignment's exact narrowed value before the sequence mutation.");
HwDesign singleArmSequenceReordered = singleArmSequence.CandidateDesign! with
{
    Modules = singleArmSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode extension &&
                extension.Id == firstAssignmentCast.Id
            ? extension with { Operands = ["value"] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(value => Enumerable.Range(0, 256).Any(replacement =>
        Evaluate(singleArmSequenceReordered, 1, value, replacement) !=
        singleArmSequenceMethod(true, (byte)value, (byte)replacement))),
    "Independent C# oracle detects reordering a later one-arm assignment to consume the pre-sequence value.");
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
int initializedMergeVectors = 0;
foreach (int c in branchMergeConditions)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = initializedMergeMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(initializedMerge.CandidateDesign!, c, a, b);
    Check(actual == expected, "Initialized-local branch merge differs from independent C# reference.");
    initializedMergeVectors++;
}
for (int c = sbyte.MinValue; c <= sbyte.MaxValue; c++)
foreach (int a in branchMergeBoundaries)
foreach (int b in branchMergeBoundaries)
{
    byte expected = initializedMergeMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(initializedMerge.CandidateDesign!, c, a, b);
    Check(actual == expected, "Initialized-local branch merge differs at selector/data boundary.");
}
int sequenceMergeVectors = 0;
foreach (int c in branchMergeConditions)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = assignedSequenceMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(assignedSequence.CandidateDesign!, c, a, b);
    Check(actual == expected, "Sequential assigned-branch lowering differs from independent C# reference.");
    sequenceMergeVectors++;
}
for (int c = sbyte.MinValue; c <= sbyte.MaxValue; c++)
foreach (int a in branchMergeBoundaries)
foreach (int b in branchMergeBoundaries)
{
    byte expected = assignedSequenceMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(assignedSequence.CandidateDesign!, c, a, b);
    Check(actual == expected, "Sequential assigned-branch lowering differs at selector/data boundary.");
}
var sequenceMutation = assignedSequence.CandidateDesign! with
{
    Modules = assignedSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "xor" } xor
            ? xor with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 5).Any(i => Evaluate(sequenceMutation, (sbyte)branchMergeConditions[i], 0x35, 0x19) !=
          assignedSequenceMethod((sbyte)branchMergeConditions[i], 0x35, 0x19)),
    "Independent C# oracle detects a branch-sequence XOR-to-OR mutation.");
var sequenceNodeMap = assignedSequence.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().ToDictionary(node => node.Id, StringComparer.Ordinal);
string StripTransparentCasts(string valueId)
{
    while (sequenceNodeMap.TryGetValue(valueId, out HwOperationNode? cast) && cast.Operands.Count == 1 &&
           cast.Opcode is "bitcast" or "zext" or "sext" or "trunc")
        valueId = cast.Operands[0];
    return valueId;
}
var reorderedSequence = assignedSequence.CandidateDesign! with
{
    Modules = assignedSequence.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "add" } add &&
                sequenceNodeMap.TryGetValue(StripTransparentCasts(add.Operands[0]), out HwOperationNode? previous) &&
                previous.Opcode == "xor"
            ? add with { Operands = [previous.Operands[0], add.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Evaluate(reorderedSequence, (sbyte)-1, (byte)0x35, (byte)0x19) !=
      assignedSequenceMethod(-1, 0x35, 0x19),
    "Independent C# oracle detects reordering across branch-local scalar assignments.");
Check(Evaluate(assignedMergeSwappedArms, sbyte.MinValue, 1, 2) !=
      assignedMergeMethod(sbyte.MinValue, 1, 2),
    "Independent C# oracle detects a swapped branch-merge mux edge.");
int postProcessedMergeVectors = 0;
foreach (int c in branchMergeConditions)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = postProcessedMergeMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(postProcessedMerge.CandidateDesign!, c, a, b);
    Check(actual == expected, "Post-merge scalar expression differs from independent C# reference.");
    postProcessedMergeVectors++;
}
var postProcessedMutation = postProcessedMerge.CandidateDesign! with
{
    Modules = postProcessedMerge.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "add" } add
            ? add with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 5).Any(i => Evaluate(postProcessedMutation,
          (sbyte)branchMergeConditions[i], 0x35, 0x19) !=
      postProcessedMergeMethod((sbyte)branchMergeConditions[i], 0x35, 0x19)),
    "Independent C# oracle detects a post-merge add-to-sub mutation.");
Console.WriteLine($"ASSIGNED BRANCH MERGE: 340224 single-assignment + {sequenceMergeVectors} sequential + {initializedMergeVectors} initialized-local + {postProcessedMergeVectors} post-merge C# oracle vectors PASS; mux, sequence and post-merge mutations detected; unsupported shapes refused");

const string earlyReturnGuardSource = """
    namespace GoldenShape { public static class Words {
        public static byte EarlyReturnGuard(sbyte condition, byte left, byte right) {
            if (condition < 0) return unchecked((byte)(left + right));
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnExtraStatement(sbyte condition, byte left, byte right) {
            if (condition < 0) return unchecked((byte)(left + right));
            byte extra = right;
            return unchecked((byte)(left ^ extra));
        }
        public static byte EarlyReturnNestedGuard(sbyte condition, byte left, byte right) {
            if (condition < 0) { if (left != 0) return unchecked((byte)(left + right)); }
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnMultipleGuards(sbyte condition, byte left, byte right) {
            if (condition < 0) return unchecked((byte)(left + right));
            if (left != 0) return unchecked((byte)(left - right));
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnEffectful(sbyte condition, byte left, byte right) {
            if (condition < 0) return SideEffect(left);
            return right;
        }
        private static byte state;
        private static byte SideEffect(byte value) { state++; return value; }
    } }
    """;
PinnedRoslynCandidateInputs earlyReturnInputs = new(Path, AssemblyName + "_EarlyReturnGuard",
    Encoding.UTF8.GetBytes(earlyReturnGuardSource), coreBytes);
HardwareFrontendResult earlyReturn = Extract(earlyReturnInputs,
    Binding(earlyReturnInputs, "EarlyReturnGuard",
        ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(earlyReturn.Admission.Verdict == HwAdmissionVerdict.Admitted && earlyReturn.CandidateDesign is not null,
    "A single top-level early-return guard followed by a scalar fallthrough return is admitted: " +
    string.Join(" | ", earlyReturn.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation earlyReturnReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_EarlyReturnGuardReference",
    [CSharpSyntaxTree.ParseText(earlyReturnGuardSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream earlyReturnPe = new();
Check(earlyReturnReferenceCompilation.Emit(earlyReturnPe).Success,
    "Independent early-return guard C# reference compiles.");
Assembly earlyReturnAssembly = Assembly.Load(earlyReturnPe.ToArray());
Func<sbyte, byte, byte, byte> earlyReturnMethod =
    earlyReturnAssembly.GetType("GoldenShape.Words")!.GetMethod("EarlyReturnGuard")!
        .CreateDelegate<Func<sbyte, byte, byte, byte>>();
HwDesign earlyReturnSwappedArms = earlyReturn.CandidateDesign! with
{
    Modules = earlyReturn.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
int earlyReturnVectors = 0;
foreach (int c in branchMergeConditions)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = earlyReturnMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(earlyReturn.CandidateDesign!, c, a, b);
    Check(actual == expected, "Early-return guard differs from independent C# reference.");
    earlyReturnVectors++;
}
for (int c = sbyte.MinValue; c <= sbyte.MaxValue; c++)
foreach (int a in branchMergeBoundaries)
foreach (int b in branchMergeBoundaries)
{
    byte expected = earlyReturnMethod((sbyte)c, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(earlyReturn.CandidateDesign!, c, a, b);
    Check(actual == expected, "Early-return guard differs at selector/data boundary.");
}
Check(Enumerable.Range(0, 5).Any(i => Evaluate(earlyReturnSwappedArms,
          (sbyte)branchMergeConditions[i], 0x35, 0x19) !=
      earlyReturnMethod((sbyte)branchMergeConditions[i], 0x35, 0x19)),
    "Independent C# oracle detects a swapped early-return mux polarity.");
foreach (string unsupportedGuard in new[]
         { "EarlyReturnExtraStatement", "EarlyReturnNestedGuard", "EarlyReturnEffectful" })
    Refuses(unsupportedGuard, earlyReturnGuardSource,
        ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Console.WriteLine($"S1 early-return guard: {earlyReturnVectors} independent C# oracle vectors PASS; mux polarity mutation detected; unsupported guards refused");

const string earlyReturnSequenceSource = """
    namespace GoldenShape { public static class Words {
        public static byte EarlyReturnSequence2(sbyte first, sbyte second, byte left, byte right) {
            if (first < 0) return unchecked((byte)(left + right));
            if (second == 0) return unchecked((byte)(left ^ 0x5a));
            return unchecked((byte)(left - right));
        }
        public static byte EarlyReturnSequence4(sbyte first, sbyte second, sbyte third, sbyte fourth, byte left, byte right) {
            if (first < 0) return unchecked((byte)(left + right));
            if (second == 0) return unchecked((byte)(left ^ 0x5a));
            if (third > 0) return unchecked((byte)(right + 3));
            if (fourth == sbyte.MinValue) return unchecked((byte)(left - right));
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnSequence5(sbyte a, sbyte b, sbyte c, sbyte d, sbyte e, byte left, byte right) {
            if (a < 0) return left;
            if (b < 0) return right;
            if (c < 0) return unchecked((byte)(left + right));
            if (d < 0) return unchecked((byte)(left ^ right));
            if (e < 0) return unchecked((byte)(left - right));
            return 0;
        }
        public static byte EarlyReturnSequenceExtra(sbyte first, sbyte second, byte left, byte right) {
            if (first < 0) return left;
            byte extra = right;
            if (second == 0) return extra;
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnSequenceNested(sbyte first, sbyte second, byte left, byte right) {
            if (first < 0) { if (second == 0) return left; }
            if (second == 0) return right;
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnSequenceEffect(sbyte first, sbyte second, byte left, byte right) {
            if (first < 0) return SideEffect(left);
            if (second == 0) return right;
            return unchecked((byte)(left ^ right));
        }
        public static byte EarlyReturnSequenceFaulting(sbyte first, sbyte divisor, byte left, byte right) {
            if (first < 0) return left;
            if (left / divisor == 0) return right;
            return unchecked((byte)(left ^ right));
        }
        private static byte state;
        private static byte SideEffect(byte value) { state++; return value; }
    } }
    """;
PinnedRoslynCandidateInputs earlySequenceInputs = new(Path, AssemblyName + "_EarlyReturnSequence",
    Encoding.UTF8.GetBytes(earlyReturnSequenceSource), coreBytes);
HardwareFrontendResult earlySequence2 = Extract(earlySequenceInputs,
    Binding(earlySequenceInputs, "EarlyReturnSequence2",
        ["System.SByte", "System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult earlySequence4 = Extract(earlySequenceInputs,
    Binding(earlySequenceInputs, "EarlyReturnSequence4",
        ["System.SByte", "System.SByte", "System.SByte", "System.SByte", "System.Byte", "System.Byte"],
        "System.Byte", 8, "unsigned"), pins);
Check(earlySequence2.Admission.Verdict == HwAdmissionVerdict.Admitted && earlySequence2.CandidateDesign is not null,
    "Two ordered top-level early-return guards are admitted: " +
    string.Join(" | ", earlySequence2.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Check(earlySequence4.Admission.Verdict == HwAdmissionVerdict.Admitted && earlySequence4.CandidateDesign is not null,
    "Four ordered top-level early-return guards are admitted: " +
    string.Join(" | ", earlySequence4.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
CSharpCompilation earlySequenceReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_EarlyReturnSequenceReference",
    [CSharpSyntaxTree.ParseText(earlyReturnSequenceSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream earlySequencePe = new();
Check(earlySequenceReferenceCompilation.Emit(earlySequencePe).Success,
    "Independent ordered early-return C# reference compiles.");
Assembly earlySequenceAssembly = Assembly.Load(earlySequencePe.ToArray());
Func<sbyte, sbyte, byte, byte, byte> earlySequence2Method =
    earlySequenceAssembly.GetType("GoldenShape.Words")!.GetMethod("EarlyReturnSequence2")!
        .CreateDelegate<Func<sbyte, sbyte, byte, byte, byte>>();
Func<sbyte, sbyte, sbyte, sbyte, byte, byte, byte> earlySequence4Method =
    earlySequenceAssembly.GetType("GoldenShape.Words")!.GetMethod("EarlyReturnSequence4")!
        .CreateDelegate<Func<sbyte, sbyte, sbyte, sbyte, byte, byte, byte>>();
int[][] earlySequence2Paths = [[-1, 1], [1, 0], [1, 1]];
int earlySequence2Vectors = 0;
foreach (int[] selectors in earlySequence2Paths)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = earlySequence2Method((sbyte)selectors[0], (sbyte)selectors[1], (byte)a, (byte)b);
    byte actual = (byte)Evaluate(earlySequence2.CandidateDesign!, selectors[0], selectors[1], a, b);
    Check(actual == expected, "Two-guard sequence differs from independent C# oracle.");
    earlySequence2Vectors++;
}
foreach (int first in branchMergeConditions)
foreach (int second in branchMergeConditions)
foreach (int a in branchMergeBoundaries)
foreach (int b in branchMergeBoundaries)
{
    byte expected = earlySequence2Method((sbyte)first, (sbyte)second, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(earlySequence2.CandidateDesign!, first, second, a, b);
    Check(actual == expected, "Two-guard sequence differs at selector/data boundaries.");
}
int[][] earlySequence4Paths =
[
    [-1, 1, 0, 1], [1, 0, 0, 1], [1, 1, 1, 1], [1, 1, 0, sbyte.MinValue], [1, 1, 0, 1]
];
int earlySequence4Vectors = 0;
foreach (int[] selectors in earlySequence4Paths)
for (int a = 0; a <= byte.MaxValue; a++)
for (int b = 0; b <= byte.MaxValue; b++)
{
    byte expected = earlySequence4Method((sbyte)selectors[0], (sbyte)selectors[1],
        (sbyte)selectors[2], (sbyte)selectors[3], (byte)a, (byte)b);
    byte actual = (byte)Evaluate(earlySequence4.CandidateDesign!,
        selectors[0], selectors[1], selectors[2], selectors[3], a, b);
    Check(actual == expected, "Four-guard sequence differs from independent C# oracle.");
    earlySequence4Vectors++;
}
foreach (int first in branchMergeConditions)
foreach (int second in branchMergeConditions)
foreach (int third in branchMergeConditions)
foreach (int fourth in branchMergeConditions)
foreach (int a in branchMergeBoundaries)
foreach (int b in branchMergeBoundaries)
{
    byte expected = earlySequence4Method((sbyte)first, (sbyte)second, (sbyte)third,
        (sbyte)fourth, (byte)a, (byte)b);
    byte actual = (byte)Evaluate(earlySequence4.CandidateDesign!, first, second, third, fourth, a, b);
    Check(actual == expected, "Four-guard sequence differs at selector/data boundaries.");
}
var earlySequenceFourModule = earlySequence4.CandidateDesign!.Modules.Single();
HwDesign earlySequence4Swapped = earlySequence4.CandidateDesign! with
{
    Modules = earlySequence4.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
string[] earlySequenceSelectors = earlySequenceFourModule.Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "mux").Select(node => node.Operands[0]).Distinct().ToArray();
Check(earlySequenceSelectors.Length == 4, "Each ordered guard lowers to a distinct selector mux.");
string wrongSequenceSelector = earlySequenceFourModule.Ports.Single(port =>
    port.Direction == HwPortDirection.Input && port.Name == "second").Name;
HwDesign earlySequence4WrongSelector = earlySequence4.CandidateDesign! with
{
    Modules = earlySequence4.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [wrongSequenceSelector, mux.Operands[1], mux.Operands[2]] }
            : node).ToArray()
    }).ToArray()
};
Check(earlySequence4Paths.Any(selectors =>
        Evaluate(earlySequence4Swapped, selectors[0], selectors[1], selectors[2], selectors[3], 0x35, 0x91) !=
        earlySequence4Method((sbyte)selectors[0], (sbyte)selectors[1], (sbyte)selectors[2],
            (sbyte)selectors[3], 0x35, 0x91)),
    "Independent C# oracle detects inverted ordered-guard mux arms.");
Check(earlySequence4Paths.Any(selectors =>
        Evaluate(earlySequence4WrongSelector, selectors[0], selectors[1], selectors[2], selectors[3], 0x35, 0x91) !=
        earlySequence4Method((sbyte)selectors[0], (sbyte)selectors[1], (sbyte)selectors[2],
            (sbyte)selectors[3], 0x35, 0x91)),
    "Independent C# oracle detects changed ordered-guard selector wiring.");
foreach (string unsupportedGuardSequence in new[]
         { "EarlyReturnSequence5", "EarlyReturnSequenceExtra", "EarlyReturnSequenceNested",
             "EarlyReturnSequenceEffect", "EarlyReturnSequenceFaulting" })
    Refuses(unsupportedGuardSequence, earlyReturnSequenceSource,
        unsupportedGuardSequence == "EarlyReturnSequence5"
            ? ["System.SByte", "System.SByte", "System.SByte", "System.SByte", "System.SByte", "System.Byte", "System.Byte"]
            : ["System.SByte", "System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
const string missingSequenceFallbackSource = "namespace GoldenShape { public static class Words { public static byte EarlyReturnSequenceNoFallback(sbyte condition, byte value) { if (condition < 0) return value; } } }";
CSharpCompilation missingSequenceFallback = CSharpCompilation.Create(
    AssemblyName + "_EarlyReturnSequenceNoFallback",
    [CSharpSyntaxTree.ParseText(missingSequenceFallbackSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
Check(missingSequenceFallback.GetDiagnostics().Any(diagnostic => diagnostic.Id == "CS0161"),
    "C# compiler rejects an early-return sequence without a final fallback return.");
Console.WriteLine($"S1 ordered early-return guards: {earlySequence2Vectors} two-guard + {earlySequence4Vectors} four-guard oracle vectors PASS; mux-arm and selector mutations detected; unsupported sequences refused");

const string boundedLoopSource = """
    namespace GoldenShape { public static class Words {
        public static byte Loop0(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 0; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte Loop1(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 1; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte Loop16(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte Descending0(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i > 0; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte Descending1(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 1; i > 0; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte Descending16(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i > 0; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte Descending17(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 17; i > 0; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingRuntimeStart(int count, byte seed, byte delta) {
            byte acc = seed;
            for (int i = count; i > 0; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingWrongBound(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i > 1; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingWrongComparator(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i >= 0; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingWrongStep(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i > 0; i -= 1) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingPrefix(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i > 0; --i) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingCheckedStep(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i > 0; i = checked(i - 1)) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte DescendingEffectfulStep(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 16; i > 0; SideEffect(ref i)) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopPair0(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 0; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPair1(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 1; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPair16(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPairReturnSecond0(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 0; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte LoopPairReturnSecond1(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 1; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte LoopPairReturnSecond16(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte DescendingPair0(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPair1(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 1; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPair16(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairReturnSecond0(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte DescendingPairReturnSecond1(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 1; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte DescendingPairReturnSecond16(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte LoopPairReturnExpression0(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 0; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state));
        }
        public static byte LoopPairReturnExpression1(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 1; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state));
        }
        public static byte LoopPairReturnExpression16(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state));
        }
        public static byte DescendingPairReturnExpression0(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state));
        }
        public static byte DescendingPairReturnExpression1(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 1; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state));
        }
        public static byte DescendingPairReturnExpression16(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state));
        }
        public static bool LoopBoolReturnExpression0(bool seed, bool carry) {
            bool acc = seed, state = carry;
            for (int i = 0; i < 0; i++) { acc = acc ^ state; state = state ^ acc; }
            return acc == state;
        }
        public static bool LoopBoolReturnExpression1(bool seed, bool carry) {
            bool acc = seed, state = carry;
            for (int i = 0; i < 1; i++) { acc = acc ^ state; state = state ^ acc; }
            return acc == state;
        }
        public static bool LoopBoolReturnExpression16(bool seed, bool carry) {
            bool acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = acc ^ state; state = state ^ acc; }
            return acc == state;
        }
        public static bool DescendingBoolReturnExpression0(bool seed, bool carry) {
            bool acc = seed, state = carry;
            for (int i = 0; i > 0; i--) { acc = acc ^ state; state = state ^ acc; }
            return acc == state;
        }
        public static bool DescendingBoolReturnExpression1(bool seed, bool carry) {
            bool acc = seed, state = carry;
            for (int i = 1; i > 0; i--) { acc = acc ^ state; state = state ^ acc; }
            return acc == state;
        }
        public static bool DescendingBoolReturnExpression16(bool seed, bool carry) {
            bool acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = acc ^ state; state = state ^ acc; }
            return acc == state;
        }
        public static byte LoopPairReturnExpressionParameter(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state + seed));
        }
        public static byte LoopPairReturnExpressionThirdLocal(byte seed, byte carry) {
            byte acc = seed, state = carry, spare = 1;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state + spare));
        }
        public static byte LoopPairReturnExpressionInduction(byte seed, byte carry) {
            byte acc = seed, state = carry, i = 0;
            for (int step = 0; step < 2; step++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc - state + (byte)i));
        }
        public static byte LoopPairReturnExpressionChecked(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return checked((byte)(acc + state));
        }
        public static byte LoopPairReturnExpressionFaulting(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc / state));
        }
        public static byte LoopPairReturnExpressionEffectful(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return unchecked((byte)(acc + SideEffect(state)));
        }
        public static byte LoopPairReturnSecondThirdLocal(byte seed, byte carry) {
            byte acc = seed, state = carry, spare = 1;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); spare = unchecked((byte)(spare + i)); }
            return state;
        }
        public static byte LoopPairReturnSecondEffectful(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + SideEffect(state))); state = unchecked((byte)(state ^ acc)); }
            return state;
        }
        public static byte LoopPairReturnSecondExtraWrite(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); acc = unchecked((byte)(acc + 1)); }
            return state;
        }
        public static sbyte LoopPairSigned0(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 0; i < 0; i++) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte LoopPairSigned1(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 0; i < 1; i++) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte LoopPairSigned16(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte LoopPairSignedChecked(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = checked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte LoopPairSignedExtraWrite(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry, spare = 0;
            for (int i = 0; i < 16; i++) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); spare = unchecked((sbyte)(spare + i)); }
            return acc;
        }
        public static sbyte LoopPairSignedEffect(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 0; i < 16; i++) { acc = unchecked((sbyte)(acc + SideEffect((byte)state) + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte DescendingPairSigned0(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 0; i > 0; i--) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte DescendingPairSigned1(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 1; i > 0; i--) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte DescendingPairSigned16(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte DescendingPairSignedChecked(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = checked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static sbyte DescendingPairSignedExtraWrite(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry, spare = 0;
            for (int i = 16; i > 0; i--) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); spare = unchecked((sbyte)(spare + i)); }
            return acc;
        }
        public static sbyte DescendingPairSignedEffect(sbyte seed, sbyte carry) {
            sbyte acc = seed, state = carry;
            for (int i = 16; i > 0; i--) { acc = unchecked((sbyte)(acc + SideEffect((byte)state) + i)); state = unchecked((sbyte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPair17(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 17; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairRuntimeStart(int count, byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = count; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairWrongBound(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 1; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairWrongComparator(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i >= 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairWrongStep(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 0; i -= 1) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairPrefix(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 0; --i) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte DescendingPairCheckedStep(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 16; i > 0; i = checked(i - 1)) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPairThirdLocal(byte seed, byte carry) {
            byte acc = seed, state = carry, spare = 1;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); spare = unchecked((byte)(spare + i)); }
            return acc;
        }
        public static byte LoopPairWrongTarget(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); acc = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPairExtraStatement(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); acc = unchecked((byte)(acc + 1)); }
            return acc;
        }
        public static byte LoopPairChecked(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = checked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPairFaulting(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state / i)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPairEffectful(byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + SideEffect(state))); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static byte LoopPairRuntimeBound(int count, byte seed, byte carry) {
            byte acc = seed, state = carry;
            for (int i = 0; i < count; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
            return acc;
        }
        public static sbyte LoopSigned(sbyte seed, sbyte delta) {
            sbyte acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked((sbyte)(acc + delta - i));
            return acc;
        }
        public static sbyte LoopSignedChecked(sbyte seed, sbyte delta) {
            sbyte acc = seed;
            for (int i = 0; i < 3; i++) acc = checked((sbyte)(acc + delta - i));
            return acc;
        }
        public static short LoopInt16(short seed, short delta) {
            short acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked((short)(acc + delta + i));
            return acc;
        }
        public static short LoopInt16Checked(short seed, short delta) {
            short acc = seed;
            for (int i = 0; i < 3; i++) acc = checked((short)(acc + delta + i));
            return acc;
        }
        public static ushort LoopUInt16(ushort seed, ushort delta) {
            ushort acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked((ushort)(acc + delta + (ushort)i));
            return acc;
        }
        public static ushort LoopUInt16Checked(ushort seed, ushort delta) {
            ushort acc = seed;
            for (int i = 0; i < 3; i++) acc = checked((ushort)(acc + delta + (ushort)i));
            return acc;
        }
        public static uint LoopUInt32(uint seed, uint delta) {
            uint acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked(acc + delta + (uint)i);
            return acc;
        }
        public static uint Crc32ByteUpdate(uint crc, byte value) {
            uint acc = crc ^ (uint)value;
            for (int i = 0; i < 8; i++)
                acc = (acc >> 1) ^ (0xEDB88320u & (0u - (acc & 1u)));
            return acc;
        }
        public static uint Crc32ByteUpdate17(uint crc, byte value) {
            uint acc = crc ^ (uint)value;
            for (int i = 0; i < 17; i++)
                acc = (acc & 1u) != 0u ? (acc >> 1) ^ 0xEDB88320u : acc >> 1;
            return acc;
        }
        public static uint Crc32ByteUpdateRuntime(uint crc, byte value, int count) {
            uint acc = crc ^ (uint)value;
            for (int i = 0; i < count; i++)
                acc = (acc & 1u) != 0u ? (acc >> 1) ^ 0xEDB88320u : acc >> 1;
            return acc;
        }
        public static uint Crc32ByteUpdateChecked(uint crc, byte value) {
            uint acc = crc ^ (uint)value;
            for (int i = 0; i < 8; i++)
                acc = checked(acc + ((acc & 1u) != 0u ? (acc >> 1) ^ 0xEDB88320u : acc >> 1));
            return acc;
        }
        public static uint Crc32ByteUpdateEffectful(uint crc, byte value) {
            uint acc = crc ^ (uint)value;
            for (int i = 0; i < 8; i++)
                acc = ((acc & 1u) != 0u ? (acc >> 1) ^ 0xEDB88320u : acc >> 1) ^ SideEffect(value);
            return acc;
        }
        public static uint LoopUInt32Checked(uint seed, uint delta) {
            uint acc = seed;
            for (int i = 0; i < 3; i++) acc = checked(acc + delta + (uint)i);
            return acc;
        }
        public static int LoopInt32(int seed, int delta) {
            int acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked(acc + delta + i);
            return acc;
        }
        public static int LoopInt32Checked(int seed, int delta) {
            int acc = seed;
            for (int i = 0; i < 3; i++) acc = checked(acc + delta + i);
            return acc;
        }
        public static ulong LoopUInt64(ulong seed, ulong delta) {
            ulong acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked(acc + delta + (ulong)i);
            return acc;
        }
        public static ulong LoopUInt64Checked(ulong seed, ulong delta) {
            ulong acc = seed;
            for (int i = 0; i < 3; i++) acc = checked(acc + delta + (ulong)i);
            return acc;
        }
        public static long LoopInt64(long seed, long delta) {
            long acc = seed;
            for (int i = 0; i < 3; i++) acc = unchecked(acc + delta + i);
            return acc;
        }
        public static long LoopInt64Checked(long seed, long delta) {
            long acc = seed;
            for (int i = 0; i < 3; i++) acc = checked(acc + delta + i);
            return acc;
        }
        public static byte Loop17(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 17; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopOffByOne(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i <= 16; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopWrongStep(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i += 2) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopWrongInitial(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 1; i < 16; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopWrongDirection(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i--) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopRuntimeBound(byte seed, byte delta, byte count) {
            byte acc = seed;
            for (int i = 0; i < count; i++) acc = unchecked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopWhile(byte seed, byte delta) {
            byte acc = seed; int i = 0;
            while (i < 16) { acc = unchecked((byte)(acc + delta + i)); i++; }
            return acc;
        }
        public static byte LoopBreak(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) { if (i == 2) break; acc = unchecked((byte)(acc + delta + i)); }
            return acc;
        }
        public static byte LoopContinue(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) { if (i == 2) continue; acc = unchecked((byte)(acc + delta + i)); }
            return acc;
        }
        public static byte LoopExtraWrite(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) { State = unchecked((byte)i); acc = unchecked((byte)(acc + delta + i)); }
            return acc;
        }
        public static byte LoopEffect(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) acc = unchecked((byte)(acc + SideEffect(delta) + i));
            return acc;
        }
        public static byte LoopChecked(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) acc = checked((byte)(acc + delta + i));
            return acc;
        }
        public static byte LoopFaulting(byte seed, byte delta) {
            byte acc = seed;
            for (int i = 0; i < 16; i++) acc = unchecked((byte)(acc + delta / i));
            return acc;
        }
        public static byte State;
        private static byte SideEffect(byte value) { State++; return value; }
        private static void SideEffect(ref int value) { State++; value--; }
    } }
    """;
PinnedRoslynCandidateInputs boundedLoopInputs = new(Path, AssemblyName + "_BoundedLoop",
    Encoding.UTF8.GetBytes(boundedLoopSource), coreBytes);
HardwareFrontendResult loop0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Loop0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loop1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Loop1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loop16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Loop16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingLoop0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Descending0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingLoop1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Descending1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingLoop16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Descending16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPair0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPair0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPair1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPair1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPair16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPair16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPair0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPair0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPair1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPair1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPair16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPair16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPairReturnSecond0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnSecond0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPairReturnSecond1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnSecond1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPairReturnSecond16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnSecond16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPairReturnSecond0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairReturnSecond0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPairReturnSecond1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairReturnSecond1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPairReturnSecond16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairReturnSecond16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPairReturnExpression0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpression0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPairReturnExpression1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpression1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopPairReturnExpression16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpression16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPairReturnExpression0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairReturnExpression0", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPairReturnExpression1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairReturnExpression1", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult descendingPairReturnExpression16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairReturnExpression16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult loopBoolReturnExpression0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopBoolReturnExpression0", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
HardwareFrontendResult loopBoolReturnExpression1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopBoolReturnExpression1", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
HardwareFrontendResult loopBoolReturnExpression16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopBoolReturnExpression16", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
HardwareFrontendResult descendingBoolReturnExpression0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingBoolReturnExpression0", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
HardwareFrontendResult descendingBoolReturnExpression1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingBoolReturnExpression1", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
HardwareFrontendResult descendingBoolReturnExpression16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingBoolReturnExpression16", ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
HardwareFrontendResult loopPairSigned0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairSigned0", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult loopPairSigned1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairSigned1", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult loopPairSigned16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairSigned16", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult descendingPairSigned0 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairSigned0", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult descendingPairSigned1 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairSigned1", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult descendingPairSigned16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "DescendingPairSigned16", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult loopSigned = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopSigned", ["System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult loopInt16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopInt16", ["System.Int16", "System.Int16"], "System.Int16", 16, "signed"), pins);
HardwareFrontendResult loopUInt16 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopUInt16", ["System.UInt16", "System.UInt16"], "System.UInt16", 16, "unsigned"), pins);
HardwareFrontendResult loopUInt32 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopUInt32", ["System.UInt32", "System.UInt32"], "System.UInt32", 32, "unsigned"), pins);
HardwareFrontendResult crc32ByteUpdate = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "Crc32ByteUpdate", ["System.UInt32", "System.Byte"], "System.UInt32", 32, "unsigned"), pins);
HardwareFrontendResult loopInt32 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopInt32", ["System.Int32", "System.Int32"], "System.Int32", 32, "signed"), pins);
HardwareFrontendResult loopUInt64 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopUInt64", ["System.UInt64", "System.UInt64"], "System.UInt64", 64, "unsigned"), pins);
HardwareFrontendResult loopInt64 = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopInt64", ["System.Int64", "System.Int64"], "System.Int64", 64, "signed"), pins);
void CheckLoopCanonicalRoundTrip(string name, HardwareFrontendResult result)
{
    Check(result.Admission.Verdict == HwAdmissionVerdict.Admitted && result.CandidateDesign is not null,
        $"Bounded {name} loop is admitted: " +
        string.Join(" | ", result.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(result.CandidateDesign!);
    Check(validation.Accepted && validation.Validated is not null,
        $"{name} loop candidate passes fail-closed HWIR validation.");
    CanonicalHwirSerializer serializer = new();
    byte[] bytes = serializer.Serialize(validation.Validated!);
    HwDesign decoded = serializer.Deserialize(bytes);
    HwValidationResult roundTrip = new FailClosedHardwareIrValidator().Validate(decoded);
    Check(roundTrip.Accepted && roundTrip.Validated is not null &&
          bytes.SequenceEqual(serializer.Serialize(roundTrip.Validated!)),
        $"{name} loop canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
}
CheckLoopCanonicalRoundTrip("Int16", loopInt16);
CheckLoopCanonicalRoundTrip("UInt16", loopUInt16);
CheckLoopCanonicalRoundTrip("Int64", loopInt64);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPair0", loopPair0);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPair1", loopPair1);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPair16", loopPair16);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPair0", descendingPair0);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPair1", descendingPair1);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPair16", descendingPair16);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPairReturnSecond0", loopPairReturnSecond0);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPairReturnSecond1", loopPairReturnSecond1);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPairReturnSecond16", loopPairReturnSecond16);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPairReturnSecond0", descendingPairReturnSecond0);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPairReturnSecond1", descendingPairReturnSecond1);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPairReturnSecond16", descendingPairReturnSecond16);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPairReturnExpression0", loopPairReturnExpression0);
CheckLoopCanonicalRoundTrip("two-recurrence LoopPairReturnExpression1", loopPairReturnExpression1);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPairReturnExpression0", descendingPairReturnExpression0);
CheckLoopCanonicalRoundTrip("descending two-recurrence DescendingPairReturnExpression1", descendingPairReturnExpression1);
CheckLoopCanonicalRoundTrip("boolean two-recurrence LoopBoolReturnExpression0", loopBoolReturnExpression0);
CheckLoopCanonicalRoundTrip("boolean two-recurrence LoopBoolReturnExpression1", loopBoolReturnExpression1);
CheckLoopCanonicalRoundTrip("boolean two-recurrence LoopBoolReturnExpression16", loopBoolReturnExpression16);
CheckLoopCanonicalRoundTrip("descending boolean two-recurrence DescendingBoolReturnExpression0", descendingBoolReturnExpression0);
CheckLoopCanonicalRoundTrip("descending boolean two-recurrence DescendingBoolReturnExpression1", descendingBoolReturnExpression1);
CheckLoopCanonicalRoundTrip("descending boolean two-recurrence DescendingBoolReturnExpression16", descendingBoolReturnExpression16);
CheckLoopCanonicalRoundTrip("signed two-recurrence LoopPairSigned0", loopPairSigned0);
CheckLoopCanonicalRoundTrip("signed two-recurrence LoopPairSigned1", loopPairSigned1);
CheckLoopCanonicalRoundTrip("signed two-recurrence LoopPairSigned16", loopPairSigned16);
CheckLoopCanonicalRoundTrip("descending signed two-recurrence DescendingPairSigned0", descendingPairSigned0);
CheckLoopCanonicalRoundTrip("descending signed two-recurrence DescendingPairSigned1", descendingPairSigned1);
CheckLoopCanonicalRoundTrip("descending signed two-recurrence DescendingPairSigned16", descendingPairSigned16);
CheckLoopCanonicalRoundTrip("post-merge scalar return expression", postProcessedMerge);
CheckLoopCanonicalRoundTrip("single-arm initialized-local conditional update", singleArmUpdate);
CheckLoopCanonicalRoundTrip("single-arm initialized-local signed conditional update", singleArmSignedUpdate);
CheckLoopCanonicalRoundTrip("single-arm initialized-local assignment sequence", singleArmSequence);
Console.WriteLine($"S1 single-arm initialized-local update: {singleArmUpdateVectors} unsigned + {singleArmSignedUpdateVectors} signed + {singleArmSequenceVectors} unsigned-sequence + {singleArmSignedSequenceVectors} signed-sequence C# oracle vectors PASS; selector and sequence mutations detected; unsupported update shapes refused; fail-closed HWIR validation/canonical round-trip PASS.");
foreach ((string Name, HardwareFrontendResult Result) item in new[]
         { ("Loop0", loop0), ("Loop1", loop1), ("Loop16", loop16) })
{
    Check(item.Result.Admission.Verdict == HwAdmissionVerdict.Admitted && item.Result.CandidateDesign is not null,
        $"Bounded statically-known for-loop {item.Name} is admitted: " +
        string.Join(" | ", item.Result.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    HwValidationResult loopValidation = new FailClosedHardwareIrValidator().Validate(item.Result.CandidateDesign!);
    Check(loopValidation.Accepted && loopValidation.Validated is not null,
        $"Bounded loop {item.Name} candidate passes fail-closed HWIR validation.");
    Check(loopValidation.Validated!.CanonicalDigest ==
          new CanonicalHwirSerializer().ComputeSha256(item.Result.CandidateDesign!),
        $"Bounded loop {item.Name} canonical HWIR digest matches validator output.");
    CanonicalHwirSerializer loopSerializer = new();
    byte[] loopCanonicalBytes = loopSerializer.Serialize(loopValidation.Validated!);
    HwDesign loopDecoded = loopSerializer.Deserialize(loopCanonicalBytes);
    HwValidationResult loopRoundTripValidation = new FailClosedHardwareIrValidator().Validate(loopDecoded);
    Check(loopRoundTripValidation.Accepted && loopRoundTripValidation.Validated is not null &&
          loopCanonicalBytes.SequenceEqual(loopSerializer.Serialize(loopRoundTripValidation.Validated!)),
        $"Bounded loop {item.Name} canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
}
Console.WriteLine("S2 Loop0/Loop1/Loop16: validated canonical HWIR bytes round-trip exactly");
foreach ((string Name, HardwareFrontendResult Result) item in new[]
         { ("Descending0", descendingLoop0), ("Descending1", descendingLoop1), ("Descending16", descendingLoop16) })
    CheckLoopCanonicalRoundTrip(item.Name, item.Result);
Console.WriteLine("S2 Descending0/Descending1/Descending16: validated canonical HWIR bytes round-trip exactly");
Check(loopSigned.Admission.Verdict == HwAdmissionVerdict.Admitted && loopSigned.CandidateDesign is not null,
    "Bounded signed-byte loop with unchecked narrowing is admitted: " +
    string.Join(" | ", loopSigned.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult loopSignedValidation = new FailClosedHardwareIrValidator().Validate(loopSigned.CandidateDesign!);
Check(loopSignedValidation.Accepted && loopSignedValidation.Validated is not null,
    "Signed-byte loop candidate passes fail-closed HWIR validation.");
CanonicalHwirSerializer loopSignedSerializer = new();
byte[] loopSignedBytes = loopSignedSerializer.Serialize(loopSignedValidation.Validated!);
HwDesign loopSignedDecoded = loopSignedSerializer.Deserialize(loopSignedBytes);
HwValidationResult loopSignedRoundTrip = new FailClosedHardwareIrValidator().Validate(loopSignedDecoded);
Check(loopSignedRoundTrip.Accepted && loopSignedRoundTrip.Validated is not null &&
      loopSignedBytes.SequenceEqual(loopSignedSerializer.Serialize(loopSignedRoundTrip.Validated!)),
    "Signed-byte loop canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
Check((sbyte)(byte)Evaluate(loopSigned.CandidateDesign!, 120, 30) < 0 &&
      (sbyte)(byte)Evaluate(loopSigned.CandidateDesign!, -120, -30) > 0,
    "Signed-byte loop fixtures exercise wrapping overflow in both directions.");
Console.WriteLine("S2 LoopSigned: signed overflow cases and validated canonical HWIR round-trip PASS");
Check(loopUInt32.Admission.Verdict == HwAdmissionVerdict.Admitted && loopUInt32.CandidateDesign is not null,
    "Bounded uint32 loop with unchecked overflow is admitted: " +
    string.Join(" | ", loopUInt32.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult loopUInt32Validation = new FailClosedHardwareIrValidator().Validate(loopUInt32.CandidateDesign!);
Check(loopUInt32Validation.Accepted && loopUInt32Validation.Validated is not null,
    "UInt32 loop candidate passes fail-closed HWIR validation.");
CanonicalHwirSerializer loopUInt32Serializer = new();
byte[] loopUInt32Bytes = loopUInt32Serializer.Serialize(loopUInt32Validation.Validated!);
HwDesign loopUInt32Decoded = loopUInt32Serializer.Deserialize(loopUInt32Bytes);
HwValidationResult loopUInt32RoundTrip = new FailClosedHardwareIrValidator().Validate(loopUInt32Decoded);
Check(loopUInt32RoundTrip.Accepted && loopUInt32RoundTrip.Validated is not null &&
      loopUInt32Bytes.SequenceEqual(loopUInt32Serializer.Serialize(loopUInt32RoundTrip.Validated!)),
    "UInt32 loop canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
Console.WriteLine("S2 LoopUInt32: validated canonical HWIR byte round-trip PASS");
CheckLoopCanonicalRoundTrip("Crc32ByteUpdate", crc32ByteUpdate);
Check(loopInt32.Admission.Verdict == HwAdmissionVerdict.Admitted && loopInt32.CandidateDesign is not null,
    "Bounded int32 loop with unchecked overflow is admitted: " +
    string.Join(" | ", loopInt32.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult loopInt32Validation = new FailClosedHardwareIrValidator().Validate(loopInt32.CandidateDesign!);
Check(loopInt32Validation.Accepted && loopInt32Validation.Validated is not null,
    "Int32 loop candidate passes fail-closed HWIR validation.");
CanonicalHwirSerializer loopInt32Serializer = new();
byte[] loopInt32Bytes = loopInt32Serializer.Serialize(loopInt32Validation.Validated!);
HwDesign loopInt32Decoded = loopInt32Serializer.Deserialize(loopInt32Bytes);
HwValidationResult loopInt32RoundTrip = new FailClosedHardwareIrValidator().Validate(loopInt32Decoded);
Check(loopInt32RoundTrip.Accepted && loopInt32RoundTrip.Validated is not null &&
      loopInt32Bytes.SequenceEqual(loopInt32Serializer.Serialize(loopInt32RoundTrip.Validated!)),
    "Int32 loop canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
Console.WriteLine("S2 LoopInt32: validated canonical HWIR byte round-trip PASS");
Check(loopUInt64.Admission.Verdict == HwAdmissionVerdict.Admitted && loopUInt64.CandidateDesign is not null,
    "Bounded uint64 loop with unchecked overflow is admitted: " +
    string.Join(" | ", loopUInt64.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult loopUInt64Validation = new FailClosedHardwareIrValidator().Validate(loopUInt64.CandidateDesign!);
Check(loopUInt64Validation.Accepted && loopUInt64Validation.Validated is not null,
    "UInt64 loop candidate passes fail-closed HWIR validation.");
CanonicalHwirSerializer loopUInt64Serializer = new();
byte[] loopUInt64Bytes = loopUInt64Serializer.Serialize(loopUInt64Validation.Validated!);
HwDesign loopUInt64Decoded = loopUInt64Serializer.Deserialize(loopUInt64Bytes);
HwValidationResult loopUInt64RoundTrip = new FailClosedHardwareIrValidator().Validate(loopUInt64Decoded);
Check(loopUInt64RoundTrip.Accepted && loopUInt64RoundTrip.Validated is not null &&
      loopUInt64Bytes.SequenceEqual(loopUInt64Serializer.Serialize(loopUInt64RoundTrip.Validated!)),
    "UInt64 loop canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
Console.WriteLine("S2 LoopUInt64: validated canonical HWIR byte round-trip PASS");
CSharpCompilation boundedLoopReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_BoundedLoopReference",
    [CSharpSyntaxTree.ParseText(boundedLoopSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream boundedLoopPe = new();
Check(boundedLoopReferenceCompilation.Emit(boundedLoopPe).Success,
    "Independent bounded-loop C# reference compiles.");
Assembly boundedLoopAssembly = Assembly.Load(boundedLoopPe.ToArray());
const string crc32BranchOracleSource = """
    namespace IndependentCrcOracle {
        public static class Crc32 {
            public static uint Update(uint crc, byte value) {
                uint acc = crc ^ value;
                for (int bit = 0; bit < 8; bit++) {
                    uint shifted = acc >> 1;
                    if ((acc & 1u) != 0u) acc = shifted ^ 0xEDB88320u;
                    else acc = shifted;
                }
                return acc;
            }
        }
    }
    """;
CSharpCompilation crc32OracleCompilation = CSharpCompilation.Create(
    AssemblyName + "_IndependentCrc32BranchOracle",
    [CSharpSyntaxTree.ParseText(crc32BranchOracleSource, path: "independent-crc32-oracle.cs")],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream crc32OraclePe = new();
Check(crc32OracleCompilation.Emit(crc32OraclePe).Success,
    "Separate branch-form CRC32 C# oracle compiles.");
Assembly crc32OracleAssembly = Assembly.Load(crc32OraclePe.ToArray());
Func<uint, byte, uint> crc32BranchOracle = crc32OracleAssembly
    .GetType("IndependentCrcOracle.Crc32")!.GetMethod("Update")!
    .CreateDelegate<Func<uint, byte, uint>>();
Func<byte, byte, byte> loop0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("Loop0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loop1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("Loop1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loop16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("Loop16")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingLoop0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("Descending0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingLoop1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("Descending1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingLoop16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("Descending16")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPair0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPair0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPair1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPair1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPair16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPair16")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPair0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPair0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPair1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPair1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPair16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPair16")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPairReturnSecond0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairReturnSecond0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPairReturnSecond1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairReturnSecond1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPairReturnSecond16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairReturnSecond16")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPairReturnSecond0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairReturnSecond0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPairReturnSecond1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairReturnSecond1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPairReturnSecond16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairReturnSecond16")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPairReturnExpression0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairReturnExpression0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopPairReturnExpression1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairReturnExpression1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPairReturnExpression0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairReturnExpression0")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> descendingPairReturnExpression1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairReturnExpression1")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<bool, bool, bool> loopBoolReturnExpression0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopBoolReturnExpression0")!
    .CreateDelegate<Func<bool, bool, bool>>();
Func<bool, bool, bool> loopBoolReturnExpression1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopBoolReturnExpression1")!
    .CreateDelegate<Func<bool, bool, bool>>();
Func<bool, bool, bool> loopBoolReturnExpression16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopBoolReturnExpression16")!
    .CreateDelegate<Func<bool, bool, bool>>();
Func<bool, bool, bool> descendingBoolReturnExpression0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingBoolReturnExpression0")!
    .CreateDelegate<Func<bool, bool, bool>>();
Func<bool, bool, bool> descendingBoolReturnExpression1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingBoolReturnExpression1")!
    .CreateDelegate<Func<bool, bool, bool>>();
Func<bool, bool, bool> descendingBoolReturnExpression16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingBoolReturnExpression16")!
    .CreateDelegate<Func<bool, bool, bool>>();
Func<sbyte, sbyte, sbyte> loopPairSigned0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairSigned0")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte> loopPairSigned1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairSigned1")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte> loopPairSigned16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopPairSigned16")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte> descendingPairSigned0Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairSigned0")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte> descendingPairSigned1Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairSigned1")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte> descendingPairSigned16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("DescendingPairSigned16")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte> loopSignedMethod = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopSigned")!
    .CreateDelegate<Func<sbyte, sbyte, sbyte>>();
Func<short, short, short> loopInt16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopInt16")!
    .CreateDelegate<Func<short, short, short>>();
Func<ushort, ushort, ushort> loopUInt16Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopUInt16")!
    .CreateDelegate<Func<ushort, ushort, ushort>>();
Func<uint, uint, uint> loopUInt32Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopUInt32")!
    .CreateDelegate<Func<uint, uint, uint>>();
Func<int, int, int> loopInt32Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopInt32")!
    .CreateDelegate<Func<int, int, int>>();
Func<ulong, ulong, ulong> loopUInt64Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopUInt64")!
    .CreateDelegate<Func<ulong, ulong, ulong>>();
Func<long, long, long> loopInt64Method = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopInt64")!
    .CreateDelegate<Func<long, long, long>>();
Func<byte, byte, byte> loopOffByOneMethod = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopOffByOne")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopWrongStepMethod = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopWrongStep")!
    .CreateDelegate<Func<byte, byte, byte>>();
Func<byte, byte, byte> loopWrongInitialMethod = boundedLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("LoopWrongInitial")!
    .CreateDelegate<Func<byte, byte, byte>>();
int boundedLoopVectors = 0;
for (int seed = 0; seed <= byte.MaxValue; seed++)
for (int delta = 0; delta <= byte.MaxValue; delta++)
{
    Check((byte)Evaluate(loop0.CandidateDesign!, seed, delta) == loop0Method((byte)seed, (byte)delta),
        "Zero-iteration bounded loop differs from independent C# oracle.");
    Check((byte)Evaluate(loop1.CandidateDesign!, seed, delta) == loop1Method((byte)seed, (byte)delta),
        "One-iteration bounded loop differs from independent C# oracle.");
    Check((byte)Evaluate(loop16.CandidateDesign!, seed, delta) == loop16Method((byte)seed, (byte)delta),
        "Sixteen-iteration bounded loop differs from independent C# oracle.");
    boundedLoopVectors += 3;
}
int descendingLoopVectors = 0;
for (int seed = 0; seed <= byte.MaxValue; seed++)
for (int delta = 0; delta <= byte.MaxValue; delta++)
{
    Check((byte)Evaluate(descendingLoop0.CandidateDesign!, seed, delta) == descendingLoop0Method((byte)seed, (byte)delta),
        "Zero-iteration descending bounded loop differs from independent C# oracle.");
    Check((byte)Evaluate(descendingLoop1.CandidateDesign!, seed, delta) == descendingLoop1Method((byte)seed, (byte)delta),
        "One-iteration descending bounded loop differs from independent C# oracle.");
    Check((byte)Evaluate(descendingLoop16.CandidateDesign!, seed, delta) == descendingLoop16Method((byte)seed, (byte)delta),
        "Sixteen-iteration descending bounded loop differs from independent C# oracle.");
    descendingLoopVectors += 3;
}
Console.WriteLine($"S2 descending scalar loops: {descendingLoopVectors} oracle vectors PASS (induction values N..1); canonical HWIR round-trip PASS.");
int twoRecurrenceLoopVectors = 0;
for (int seed = 0; seed <= byte.MaxValue; seed++)
for (int carry = 0; carry <= byte.MaxValue; carry++)
{
    Check((byte)Evaluate(loopPair0.CandidateDesign!, seed, carry) == loopPair0Method((byte)seed, (byte)carry),
        "Zero-iteration two-recurrence loop differs from independent C# oracle.");
    Check((byte)Evaluate(loopPair1.CandidateDesign!, seed, carry) == loopPair1Method((byte)seed, (byte)carry),
        "One-iteration two-recurrence loop differs from independent C# oracle.");
    Check((byte)Evaluate(loopPair16.CandidateDesign!, seed, carry) == loopPair16Method((byte)seed, (byte)carry),
        "Sixteen-iteration two-recurrence loop differs from independent C# oracle.");
    twoRecurrenceLoopVectors += 3;
}
HwOperationNode[] pairLoopAdds = loopPair16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode pairLoopAddMutation = pairLoopAdds[^1];
HwDesign pairLoopFirstRecurrenceMutant = loopPair16.CandidateDesign! with
{
    Modules = loopPair16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == pairLoopAddMutation.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(pairLoopFirstRecurrenceMutant, seed, carry) !=
        loopPair16Method((byte)seed, (byte)carry))),
    "Independent C# oracle detects mutation of the first loop-carried recurrence.");
HwOperationNode[] pairLoopXors = loopPair16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "xor").ToArray();
Check(pairLoopXors.Length == 16, "Two-recurrence loop emits one second-state update per iteration.");
HwOperationNode pairLoopSecondRecurrenceMutation = pairLoopXors[^2];
HwDesign pairLoopSecondRecurrenceMutant = loopPair16.CandidateDesign! with
{
    Modules = loopPair16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == pairLoopSecondRecurrenceMutation.Id
            ? operation with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(pairLoopSecondRecurrenceMutant, seed, carry) !=
        loopPair16Method((byte)seed, (byte)carry))),
    "Independent C# oracle detects mutation of the second loop-carried recurrence.");
string loopPairReorderedSource = boundedLoopSource.Replace(
    "acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc));",
    "state = unchecked((byte)(state ^ acc)); acc = unchecked((byte)(acc + state + i));",
    StringComparison.Ordinal);
PinnedRoslynCandidateInputs loopPairReorderedInputs = new(Path, AssemblyName + "_LoopPairReordered",
    Encoding.UTF8.GetBytes(loopPairReorderedSource), coreBytes);
HardwareFrontendResult loopPairReordered = Extract(loopPairReorderedInputs,
    Binding(loopPairReorderedInputs, "LoopPair16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(loopPairReordered.Admission.Verdict == HwAdmissionVerdict.Refused &&
      loopPairReordered.CandidateDesign is null,
    "Assignment-order mutation is refused rather than reinterpreted as the admitted recurrence profile.");
int descendingTwoRecurrenceVectors = 0;
for (int seed = 0; seed <= byte.MaxValue; seed++)
for (int carry = 0; carry <= byte.MaxValue; carry++)
{
    Check((byte)Evaluate(descendingPair0.CandidateDesign!, seed, carry) == descendingPair0Method((byte)seed, (byte)carry),
        "Zero-iteration descending two-recurrence loop differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPair1.CandidateDesign!, seed, carry) == descendingPair1Method((byte)seed, (byte)carry),
        "One-iteration descending two-recurrence loop differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPair16.CandidateDesign!, seed, carry) == descendingPair16Method((byte)seed, (byte)carry),
        "Sixteen-iteration descending two-recurrence loop differs from independent C# oracle.");
    descendingTwoRecurrenceVectors += 3;
}
HwOperationNode[] descendingPairAdds = descendingPair16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode descendingPairAddMutation = descendingPairAdds[^1];
HwDesign descendingPairFirstRecurrenceMutant = descendingPair16.CandidateDesign! with
{
    Modules = descendingPair16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == descendingPairAddMutation.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(descendingPairFirstRecurrenceMutant, seed, carry) !=
        descendingPair16Method((byte)seed, (byte)carry))),
    "Independent C# oracle detects a descending first-recurrence mutation.");
HwOperationNode[] descendingPairXors = descendingPair16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "xor").ToArray();
HwOperationNode descendingPairXorMutation = descendingPairXors[^2];
HwDesign descendingPairSecondRecurrenceMutant = descendingPair16.CandidateDesign! with
{
    Modules = descendingPair16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == descendingPairXorMutation.Id
            ? operation with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(descendingPairSecondRecurrenceMutant, seed, carry) !=
        descendingPair16Method((byte)seed, (byte)carry))),
    "Independent C# oracle detects a descending second-recurrence mutation.");
string descendingPairReorderedSource = boundedLoopSource.Replace(
    "acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc));",
    "state = unchecked((byte)(state ^ acc)); acc = unchecked((byte)(acc + state + i));",
    StringComparison.Ordinal);
PinnedRoslynCandidateInputs descendingPairReorderedInputs = new(Path, AssemblyName + "_DescendingPairReordered",
    Encoding.UTF8.GetBytes(descendingPairReorderedSource), coreBytes);
HardwareFrontendResult descendingPairReordered = Extract(descendingPairReorderedInputs,
    Binding(descendingPairReorderedInputs, "DescendingPair16", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(descendingPairReordered.Admission.Verdict == HwAdmissionVerdict.Refused &&
      descendingPairReordered.CandidateDesign is null,
    "Descending recurrence assignment-order mutation is refused.");
Console.WriteLine($"S2 descending two-recurrence loops: {descendingTwoRecurrenceVectors} independent C# oracle vectors PASS; both recurrence mutations detected; canonical HWIR round-trip PASS.");
int secondRecurrenceReturnVectors = 0;
for (int seed = 0; seed <= byte.MaxValue; seed++)
for (int carry = 0; carry <= byte.MaxValue; carry++)
{
    Check((byte)Evaluate(loopPairReturnSecond0.CandidateDesign!, seed, carry) ==
          loopPairReturnSecond0Method((byte)seed, (byte)carry),
        "Zero-iteration loop returning the second recurrence differs from independent C# oracle.");
    Check((byte)Evaluate(loopPairReturnSecond1.CandidateDesign!, seed, carry) ==
          loopPairReturnSecond1Method((byte)seed, (byte)carry),
        "One-iteration loop returning the second recurrence differs from independent C# oracle.");
    Check((byte)Evaluate(loopPairReturnSecond16.CandidateDesign!, seed, carry) ==
          loopPairReturnSecond16Method((byte)seed, (byte)carry),
        "Sixteen-iteration loop returning the second recurrence differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPairReturnSecond0.CandidateDesign!, seed, carry) ==
          descendingPairReturnSecond0Method((byte)seed, (byte)carry),
        "Zero-iteration descending loop returning the second recurrence differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPairReturnSecond1.CandidateDesign!, seed, carry) ==
          descendingPairReturnSecond1Method((byte)seed, (byte)carry),
        "One-iteration descending loop returning the second recurrence differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPairReturnSecond16.CandidateDesign!, seed, carry) ==
          descendingPairReturnSecond16Method((byte)seed, (byte)carry),
        "Sixteen-iteration descending loop returning the second recurrence differs from independent C# oracle.");
    secondRecurrenceReturnVectors += 6;
}
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(loopPairReturnSecond16.CandidateDesign!, seed, carry) ==
            loopPairReturnSecond16Method((byte)seed, (byte)carry) &&
        (byte)Evaluate(loopPair16.CandidateDesign!, seed, carry) !=
            loopPairReturnSecond16Method((byte)seed, (byte)carry))),
    "Independent oracle detects returning the first instead of the selected second recurrence in ascending loop.");
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(descendingPairReturnSecond16.CandidateDesign!, seed, carry) ==
            descendingPairReturnSecond16Method((byte)seed, (byte)carry) &&
        (byte)Evaluate(descendingPair16.CandidateDesign!, seed, carry) !=
            descendingPairReturnSecond16Method((byte)seed, (byte)carry))),
    "Independent oracle detects returning the first instead of the selected second recurrence in descending loop.");
HardwareFrontendResult secondReturnThirdLocal = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnSecondThirdLocal", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult secondReturnEffectful = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnSecondEffectful", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult secondReturnExtraWrite = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnSecondExtraWrite", ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
foreach ((string Name, HardwareFrontendResult Result) rejectedSecondReturn in new[]
         { ("third local", secondReturnThirdLocal), ("effectful recurrence", secondReturnEffectful),
           ("extra loop write", secondReturnExtraWrite) })
    Check(rejectedSecondReturn.Result.Admission.Verdict == HwAdmissionVerdict.Refused &&
          rejectedSecondReturn.Result.CandidateDesign is null,
        $"Second-recurrence return profile refuses {rejectedSecondReturn.Name}.");
Console.WriteLine($"S2 two-recurrence return target: {secondRecurrenceReturnVectors} independent byte-pair oracle checks PASS across both directions and N=0/1/16; wrong-first-return mutations detected; third-local/effect/extra-write refusals PASS; canonical HWIR round-trip PASS.");
int postLoopReturnExpressionVectors = 0;
for (int seed = 0; seed <= byte.MaxValue; seed++)
for (int carry = 0; carry <= byte.MaxValue; carry++)
{
    Check((byte)Evaluate(loopPairReturnExpression0.CandidateDesign!, seed, carry) ==
          loopPairReturnExpression0Method((byte)seed, (byte)carry),
        "Zero-iteration loop post-expression differs from independent C# oracle.");
    Check((byte)Evaluate(loopPairReturnExpression1.CandidateDesign!, seed, carry) ==
          loopPairReturnExpression1Method((byte)seed, (byte)carry),
        "One-iteration loop post-expression differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPairReturnExpression0.CandidateDesign!, seed, carry) ==
          descendingPairReturnExpression0Method((byte)seed, (byte)carry),
        "Zero-iteration descending loop post-expression differs from independent C# oracle.");
    Check((byte)Evaluate(descendingPairReturnExpression1.CandidateDesign!, seed, carry) ==
          descendingPairReturnExpression1Method((byte)seed, (byte)carry),
        "One-iteration descending loop post-expression differs from independent C# oracle.");
    postLoopReturnExpressionVectors += 4;
}
int postLoopBoolExpressionVectors = 0;
foreach (bool seed in new[] { false, true })
foreach (bool carry in new[] { false, true })
{
    Check(Evaluate(loopBoolReturnExpression0.CandidateDesign!, seed ? BigInteger.One : BigInteger.Zero,
              carry ? BigInteger.One : BigInteger.Zero) ==
          (loopBoolReturnExpression0Method(seed, carry) ? BigInteger.One : BigInteger.Zero),
        "Zero-iteration boolean loop post-expression differs from independent C# oracle.");
    Check(Evaluate(loopBoolReturnExpression1.CandidateDesign!, seed ? BigInteger.One : BigInteger.Zero,
              carry ? BigInteger.One : BigInteger.Zero) ==
          (loopBoolReturnExpression1Method(seed, carry) ? BigInteger.One : BigInteger.Zero),
        "One-iteration boolean loop post-expression differs from independent C# oracle.");
    Check(Evaluate(loopBoolReturnExpression16.CandidateDesign!, seed ? BigInteger.One : BigInteger.Zero,
              carry ? BigInteger.One : BigInteger.Zero) ==
          (loopBoolReturnExpression16Method(seed, carry) ? BigInteger.One : BigInteger.Zero),
        "Sixteen-iteration boolean loop post-expression differs from independent C# oracle.");
    Check(Evaluate(descendingBoolReturnExpression0.CandidateDesign!, seed ? BigInteger.One : BigInteger.Zero,
              carry ? BigInteger.One : BigInteger.Zero) ==
          (descendingBoolReturnExpression0Method(seed, carry) ? BigInteger.One : BigInteger.Zero),
        "Zero-iteration descending boolean loop post-expression differs from independent C# oracle.");
    Check(Evaluate(descendingBoolReturnExpression1.CandidateDesign!, seed ? BigInteger.One : BigInteger.Zero,
              carry ? BigInteger.One : BigInteger.Zero) ==
          (descendingBoolReturnExpression1Method(seed, carry) ? BigInteger.One : BigInteger.Zero),
        "One-iteration descending boolean loop post-expression differs from independent C# oracle.");
    Check(Evaluate(descendingBoolReturnExpression16.CandidateDesign!, seed ? BigInteger.One : BigInteger.Zero,
              carry ? BigInteger.One : BigInteger.Zero) ==
          (descendingBoolReturnExpression16Method(seed, carry) ? BigInteger.One : BigInteger.Zero),
        "Sixteen-iteration descending boolean loop post-expression differs from independent C# oracle.");
    postLoopBoolExpressionVectors += 6;
}
string swappedPostLoopReturnSource = boundedLoopSource.Replace(
    "return unchecked((byte)(acc - state));",
    "return unchecked((byte)(state - acc));", StringComparison.Ordinal);
PinnedRoslynCandidateInputs swappedPostLoopReturnInputs = new(Path,
    AssemblyName + "_SwappedPostLoopReturn", Encoding.UTF8.GetBytes(swappedPostLoopReturnSource), coreBytes);
HardwareFrontendResult swappedPostLoopReturn = Extract(swappedPostLoopReturnInputs,
    Binding(swappedPostLoopReturnInputs, "LoopPairReturnExpression1",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(carry =>
        (byte)Evaluate(swappedPostLoopReturn.CandidateDesign!, seed, carry) !=
        loopPairReturnExpression1Method((byte)seed, (byte)carry))),
    "Independent C# oracle detects swapped post-loop byte expression operands.");
string mutatedBoolReturnSource = boundedLoopSource.Replace(
    "return acc == state;", "return acc != state;", StringComparison.Ordinal);
PinnedRoslynCandidateInputs mutatedBoolReturnInputs = new(Path,
    AssemblyName + "_MutatedBoolPostLoopReturn", Encoding.UTF8.GetBytes(mutatedBoolReturnSource), coreBytes);
HardwareFrontendResult mutatedBoolReturn = Extract(mutatedBoolReturnInputs,
    Binding(mutatedBoolReturnInputs, "LoopBoolReturnExpression16",
        ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned"), pins);
Check(Evaluate(mutatedBoolReturn.CandidateDesign!, BigInteger.One, BigInteger.Zero) !=
      (loopBoolReturnExpression16Method(true, false) ? BigInteger.One : BigInteger.Zero),
    "Independent C# oracle detects post-loop boolean expression mutation.");
HardwareFrontendResult postLoopReturnParameter = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpressionParameter",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult postLoopReturnThirdLocal = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpressionThirdLocal",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult postLoopReturnInduction = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpressionInduction",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult postLoopReturnChecked = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpressionChecked",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult postLoopReturnFaulting = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpressionFaulting",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult postLoopReturnEffectful = Extract(boundedLoopInputs,
    Binding(boundedLoopInputs, "LoopPairReturnExpressionEffectful",
        ["System.Byte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
foreach ((string Name, HardwareFrontendResult Result) rejectedPostLoopExpression in new[]
         { ("parameter reference", postLoopReturnParameter), ("third local", postLoopReturnThirdLocal),
           ("induction variable", postLoopReturnInduction),
           ("checked narrowing", postLoopReturnChecked), ("faulting division", postLoopReturnFaulting),
           ("effectful call", postLoopReturnEffectful) })
    Check(rejectedPostLoopExpression.Result.Admission.Verdict == HwAdmissionVerdict.Refused &&
          rejectedPostLoopExpression.Result.CandidateDesign is null,
        $"Two-recurrence loop post-expression refuses {rejectedPostLoopExpression.Name}.");
foreach ((string Name, HardwareFrontendResult Result) budgetLimitedPostLoopExpression in new[]
         { ("ascending N=16 byte expression", loopPairReturnExpression16),
           ("descending N=16 byte expression", descendingPairReturnExpression16) })
    Check(budgetLimitedPostLoopExpression.Result.Admission.Verdict == HwAdmissionVerdict.Refused &&
          budgetLimitedPostLoopExpression.Result.CandidateDesign is null &&
          budgetLimitedPostLoopExpression.Result.Admission.Diagnostics.Any(d => d.Code == "HWR0610"),
        $"Two-recurrence loop refuses {budgetLimitedPostLoopExpression.Name} at the existing node budget.");
Console.WriteLine($"S2 two-recurrence post-loop return expression: {postLoopReturnExpressionVectors} byte-pair + {postLoopBoolExpressionVectors} boolean-pair independent oracle checks PASS; byte directions N=0/1 and both boolean directions N=0/1/16; byte operand-swap and boolean-expression mutations detected; parameter/third-local/external-loop-counter-local/checked/fault/effect refusals PASS; byte N=16 profiles refused at the existing 256-node budget; canonical HWIR round-trip PASS.");
int signedTwoRecurrenceVectors = 0;
for (int seed = sbyte.MinValue; seed <= sbyte.MaxValue; seed++)
for (int carry = sbyte.MinValue; carry <= sbyte.MaxValue; carry++)
{
    sbyte signedSeed = (sbyte)seed;
    sbyte signedCarry = (sbyte)carry;
    Check(unchecked((sbyte)(byte)Evaluate(loopPairSigned0.CandidateDesign!, signedSeed, signedCarry)) ==
          loopPairSigned0Method(signedSeed, signedCarry),
        "Zero-iteration signed two-recurrence loop differs from independent C# oracle.");
    Check(unchecked((sbyte)(byte)Evaluate(loopPairSigned1.CandidateDesign!, signedSeed, signedCarry)) ==
          loopPairSigned1Method(signedSeed, signedCarry),
        "One-iteration signed two-recurrence loop differs from independent C# oracle.");
    Check(unchecked((sbyte)(byte)Evaluate(loopPairSigned16.CandidateDesign!, signedSeed, signedCarry)) ==
          loopPairSigned16Method(signedSeed, signedCarry),
        "Sixteen-iteration signed two-recurrence loop differs from independent C# oracle.");
    signedTwoRecurrenceVectors += 3;
}
HwOperationNode[] signedPairAdds = loopPairSigned16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode signedPairAddMutation = signedPairAdds[^1];
HwDesign signedPairFirstRecurrenceMutant = loopPairSigned16.CandidateDesign! with
{
    Modules = loopPairSigned16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == signedPairAddMutation.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(seed => Enumerable.Range(sbyte.MinValue, 256).Any(carry =>
        unchecked((sbyte)(byte)Evaluate(signedPairFirstRecurrenceMutant, seed, carry)) !=
        loopPairSigned16Method((sbyte)seed, (sbyte)carry))),
    "Independent C# oracle detects a signed first-recurrence mutation.");
HwOperationNode[] signedPairXors = loopPairSigned16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "xor").ToArray();
Check(signedPairXors.Length == 16, "Signed two-recurrence loop emits one second-state update per iteration.");
HwOperationNode signedPairXorMutation = signedPairXors[^2];
HwDesign signedPairSecondRecurrenceMutant = loopPairSigned16.CandidateDesign! with
{
    Modules = loopPairSigned16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == signedPairXorMutation.Id
            ? operation with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(seed => Enumerable.Range(sbyte.MinValue, 256).Any(carry =>
        unchecked((sbyte)(byte)Evaluate(signedPairSecondRecurrenceMutant, seed, carry)) !=
        loopPairSigned16Method((sbyte)seed, (sbyte)carry))),
    "Independent C# oracle detects a signed second-recurrence mutation.");
string signedPairReorderedSource = boundedLoopSource.Replace(
    "for (int i = 0; i < 16; i++) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }",
    "for (int i = 0; i < 16; i++) { state = unchecked((sbyte)(state ^ acc)); acc = unchecked((sbyte)(acc + state + i)); }",
    StringComparison.Ordinal);
Check(signedPairReorderedSource != boundedLoopSource,
    "Signed two-recurrence assignment-order mutation fixture changed the source.");
Refuses("LoopPairSigned16", signedPairReorderedSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("LoopPairSignedChecked", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("LoopPairSignedExtraWrite", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("LoopPairSignedEffect", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Console.WriteLine($"S2 signed two-recurrence loops: {signedTwoRecurrenceVectors} independent C# oracle vectors PASS across all sbyte pairs at N=0/1/16; both recurrence mutations detected; order/checked/extra/effect refusals PASS; canonical HWIR round-trip PASS.");
int descendingSignedTwoRecurrenceVectors = 0;
for (int seed = sbyte.MinValue; seed <= sbyte.MaxValue; seed++)
for (int carry = sbyte.MinValue; carry <= sbyte.MaxValue; carry++)
{
    sbyte signedSeed = (sbyte)seed;
    sbyte signedCarry = (sbyte)carry;
    Check(unchecked((sbyte)(byte)Evaluate(descendingPairSigned0.CandidateDesign!, signedSeed, signedCarry)) ==
          descendingPairSigned0Method(signedSeed, signedCarry),
        "Zero-iteration descending signed two-recurrence loop differs from independent C# oracle.");
    Check(unchecked((sbyte)(byte)Evaluate(descendingPairSigned1.CandidateDesign!, signedSeed, signedCarry)) ==
          descendingPairSigned1Method(signedSeed, signedCarry),
        "One-iteration descending signed two-recurrence loop differs from independent C# oracle.");
    Check(unchecked((sbyte)(byte)Evaluate(descendingPairSigned16.CandidateDesign!, signedSeed, signedCarry)) ==
          descendingPairSigned16Method(signedSeed, signedCarry),
        "Sixteen-iteration descending signed two-recurrence loop differs from independent C# oracle.");
    descendingSignedTwoRecurrenceVectors += 3;
}
HwOperationNode[] descendingSignedPairAdds = descendingPairSigned16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode descendingSignedPairAddMutation = descendingSignedPairAdds[^1];
HwDesign descendingSignedPairFirstRecurrenceMutant = descendingPairSigned16.CandidateDesign! with
{
    Modules = descendingPairSigned16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == descendingSignedPairAddMutation.Id
            ? operation with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(seed => Enumerable.Range(sbyte.MinValue, 256).Any(carry =>
        unchecked((sbyte)(byte)Evaluate(descendingSignedPairFirstRecurrenceMutant, seed, carry)) !=
        descendingPairSigned16Method((sbyte)seed, (sbyte)carry))),
    "Independent C# oracle detects a descending signed first-recurrence mutation.");
HwOperationNode[] descendingSignedPairXors = descendingPairSigned16.CandidateDesign!.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(node => node.Opcode == "xor").ToArray();
Check(descendingSignedPairXors.Length == 16,
    "Descending signed two-recurrence loop emits one second-state update per iteration.");
HwOperationNode descendingSignedPairXorMutation = descendingSignedPairXors[^2];
HwDesign descendingSignedPairSecondRecurrenceMutant = descendingPairSigned16.CandidateDesign! with
{
    Modules = descendingPairSigned16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
                operation.Id == descendingSignedPairXorMutation.Id
            ? operation with { Opcode = "or" }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Any(seed => Enumerable.Range(sbyte.MinValue, 256).Any(carry =>
        unchecked((sbyte)(byte)Evaluate(descendingSignedPairSecondRecurrenceMutant, seed, carry)) !=
        descendingPairSigned16Method((sbyte)seed, (sbyte)carry))),
    "Independent C# oracle detects a descending signed second-recurrence mutation.");
string descendingSignedPairReorderedSource = boundedLoopSource.Replace(
    "for (int i = 16; i > 0; i--) { acc = unchecked((sbyte)(acc + state + i)); state = unchecked((sbyte)(state ^ acc)); }",
    "for (int i = 16; i > 0; i--) { state = unchecked((sbyte)(state ^ acc)); acc = unchecked((sbyte)(acc + state + i)); }",
    StringComparison.Ordinal);
Check(descendingSignedPairReorderedSource != boundedLoopSource,
    "Descending signed two-recurrence assignment-order mutation fixture changed the source.");
Refuses("DescendingPairSigned16", descendingSignedPairReorderedSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("DescendingPairSignedChecked", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("DescendingPairSignedExtraWrite", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("DescendingPairSignedEffect", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Console.WriteLine($"S2 descending signed two-recurrence loops: {descendingSignedTwoRecurrenceVectors} independent C# oracle vectors PASS across all sbyte pairs at N=0/1/16; both recurrence mutations detected; order/checked/extra/effect refusals PASS; canonical HWIR round-trip PASS.");
int signedLoopVectors = 0;
for (int seed = sbyte.MinValue; seed <= sbyte.MaxValue; seed++)
for (int delta = sbyte.MinValue; delta <= sbyte.MaxValue; delta++)
{
    Check((sbyte)(byte)Evaluate(loopSigned.CandidateDesign!, seed, delta) ==
          loopSignedMethod((sbyte)seed, (sbyte)delta),
        "Signed-byte bounded loop differs from independent C# oracle.");
    signedLoopVectors++;
}
short[] int16Boundaries = [short.MinValue, short.MinValue + 1, -2, -1, 0, 1, 2,
    short.MaxValue - 1, short.MaxValue];
int int16LoopVectors = 0;
foreach (short seed in int16Boundaries)
foreach (short delta in int16Boundaries)
{
    Check(unchecked((short)(ushort)Evaluate(loopInt16.CandidateDesign!, seed, delta)) ==
          loopInt16Method(seed, delta),
        "Int16 bounded loop differs from independent C# oracle at a boundary pair.");
    int16LoopVectors++;
}
ushort[] uint16Boundaries = [0, 1, 2, 0x7fff, 0x8000, ushort.MaxValue - 2,
    ushort.MaxValue - 1, ushort.MaxValue];
int uint16LoopVectors = 0;
foreach (ushort seed in uint16Boundaries)
foreach (ushort delta in uint16Boundaries)
{
    Check((ushort)Evaluate(loopUInt16.CandidateDesign!, seed, delta) == loopUInt16Method(seed, delta),
        "UInt16 bounded loop differs from independent C# oracle at a boundary pair.");
    uint16LoopVectors++;
}
uint[] uint32Boundaries = [0u, 1u, 2u, 0x7fffffffu, 0x80000000u,
    0xfffffffdu, 0xfffffffeu, 0xffffffffu];
int uint32LoopVectors = 0;
foreach (uint seed in uint32Boundaries)
foreach (uint delta in uint32Boundaries)
{
    Check((uint)Evaluate(loopUInt32.CandidateDesign!, seed, delta) == loopUInt32Method(seed, delta),
        "UInt32 bounded loop differs from independent C# oracle at a boundary pair.");
    uint32LoopVectors++;
}
uint[] crc32Boundaries = [0u, 1u, 0x7fffffffu, 0x80000000u,
    0xfffffffeu, 0xffffffffu, 0xedb88320u, 0x12345678u];
int crc32BoundaryVectors = 0;
foreach (uint crc in crc32Boundaries)
for (int value = 0; value <= byte.MaxValue; value++)
{
    Check((uint)Evaluate(crc32ByteUpdate.CandidateDesign!, crc, value) ==
          crc32BranchOracle(crc, (byte)value),
        "CRC32 byte update differs from separate branch-form C# oracle on a boundary byte pair.");
    crc32BoundaryVectors++;
}
uint crc32State = 0x9e3779b9u;
uint NextCrc32State()
{
    crc32State ^= crc32State << 13;
    crc32State ^= crc32State >> 17;
    crc32State ^= crc32State << 5;
    return crc32State;
}
const int Crc32DeterministicPairCount = 131072;
for (int index = 0; index < Crc32DeterministicPairCount; index++)
{
    uint crc = NextCrc32State();
    byte value = (byte)(NextCrc32State() >> 24);
    Check((uint)Evaluate(crc32ByteUpdate.CandidateDesign!, crc, value) ==
          crc32BranchOracle(crc, value),
        $"CRC32 byte update differs from separate branch-form C# oracle at deterministic pair {index}.");
}
HwModule crc32Module = crc32ByteUpdate.CandidateDesign!.Modules.Single();
HwConstantNode[] crc32PolynomialConstants = crc32Module.Nodes.OfType<HwConstantNode>()
    .Where(node => node.Type.Width == 32 &&
        Convert.ToUInt32(node.BitPattern, 2) == 0xedb88320u).ToArray();
Check(crc32PolynomialConstants.Length == 8,
    "The eight unrolled CRC32 iterations each retain the exact IEEE polynomial constant.");
HashSet<string> crc32PolynomialIds = crc32PolynomialConstants.Select(node => node.Id)
    .ToHashSet(StringComparer.Ordinal);
HwDesign crc32PolynomialMutant = crc32ByteUpdate.CandidateDesign! with
{
    Modules = crc32ByteUpdate.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant &&
            crc32PolynomialIds.Contains(constant.Id)
                ? constant with { BitPattern = Convert.ToString(0x04c11db7u, 2).PadLeft(32, '0') }
                : node).ToArray()
    }).ToArray()
};
Check(crc32Boundaries.Any(crc => Enumerable.Range(0, 256).Any(value =>
        (uint)Evaluate(crc32PolynomialMutant, crc, value) != crc32BranchOracle(crc, (byte)value))),
    "Independent branch-form oracle detects the CRC polynomial mutation.");
HwOperationNode[] crc32LogicalShifts = crc32Module.Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "lshr32_mask5").ToArray();
Check(crc32LogicalShifts.Length == 8,
    "The eight unrolled CRC32 iterations each retain a logical U32 right shift.");
HashSet<string> crc32ShiftIds = crc32LogicalShifts.Select(node => node.Id)
    .ToHashSet(StringComparer.Ordinal);
HwDesign crc32ShiftMutant = crc32ByteUpdate.CandidateDesign! with
{
    Modules = crc32ByteUpdate.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation &&
            crc32ShiftIds.Contains(operation.Id)
                ? operation with { Opcode = "ashr32_mask5" }
                : node).ToArray()
    }).ToArray()
};
Check(crc32Boundaries.Any(crc => Enumerable.Range(0, 256).Any(value =>
        (uint)Evaluate(crc32ShiftMutant, crc, value) != crc32BranchOracle(crc, (byte)value))),
    "Independent branch-form oracle detects the logical-to-arithmetic shift mutation.");
HwOperationNode[] crc32MaskSubtractions = crc32Module.Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "sub").ToArray();
Check(crc32MaskSubtractions.Length == 8,
    "The eight unrolled CRC32 iterations each retain the exact zero-minus-low-bit mask.");
HashSet<string> crc32PolarityMaskIds = crc32MaskSubtractions.Select(node => node.Operands[0])
    .ToHashSet(StringComparer.Ordinal);
Check(crc32PolarityMaskIds.All(id => crc32Module.Nodes.OfType<HwConstantNode>().Any(constant =>
        constant.Id == id && constant.Type.Width == 32 && Convert.ToUInt32(constant.BitPattern, 2) == 0)),
    "Each CRC32 branch-polarity mask starts from the exact unsigned zero constant.");
HwDesign crc32BranchPolarityMutant = crc32ByteUpdate.CandidateDesign! with
{
    Modules = crc32ByteUpdate.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant &&
            crc32PolarityMaskIds.Contains(constant.Id)
                ? constant with { BitPattern = Convert.ToString(1, 2).PadLeft(32, '0') }
                : node).ToArray()
    }).ToArray()
};
Check(crc32Boundaries.Any(crc => Enumerable.Range(0, 256).Any(value =>
        (uint)Evaluate(crc32BranchPolarityMutant, crc, value) != crc32BranchOracle(crc, (byte)value))),
    "Independent branch-form oracle detects inversion of the CRC low-bit polarity mask.");
Console.WriteLine("S2 Crc32ByteUpdate: polynomial, logical-shift and branch-polarity mutations all detected by independent C# oracle.");
Console.WriteLine($"S2 Crc32ByteUpdate: {crc32BoundaryVectors} boundary + {Crc32DeterministicPairCount} deterministic independent branch-form C# oracle pairs PASS; validated canonical HWIR byte round-trip PASS.");
int[] int32Boundaries = [int.MinValue, int.MinValue + 1, -2, -1, 0, 1, 2,
    int.MaxValue - 2, int.MaxValue - 1, int.MaxValue];
int int32LoopVectors = 0;
foreach (int seed in int32Boundaries)
foreach (int delta in int32Boundaries)
{
    Check(unchecked((int)(uint)Evaluate(loopInt32.CandidateDesign!, seed, delta)) ==
          loopInt32Method(seed, delta),
        "Int32 bounded loop differs from independent C# oracle at a boundary pair.");
    int32LoopVectors++;
}
long[] int64Boundaries = [long.MinValue, long.MinValue + 1, -1, 0, 1,
    long.MaxValue - 1, long.MaxValue];
int int64LoopVectors = 0;
foreach (long seed in int64Boundaries)
foreach (long delta in int64Boundaries)
{
    Check(unchecked((long)(ulong)Evaluate(loopInt64.CandidateDesign!, seed, delta)) ==
          loopInt64Method(seed, delta),
        "Int64 bounded loop differs from independent C# oracle at a boundary pair.");
    int64LoopVectors++;
}
ulong[] uint64Boundaries = [0ul, 1ul, 2ul, 0x7ffffffffffffffful,
    0x8000000000000000ul, ulong.MaxValue - 2, ulong.MaxValue - 1, ulong.MaxValue];
int uint64LoopVectors = 0;
foreach (ulong seed in uint64Boundaries)
foreach (ulong delta in uint64Boundaries)
{
    Check((ulong)Evaluate(loopUInt64.CandidateDesign!, seed, delta) == loopUInt64Method(seed, delta),
        "UInt64 bounded loop differs from independent C# oracle at a boundary pair.");
    uint64LoopVectors++;
}
HwModule loop16Module = loop16.CandidateDesign!.Modules.Single();
string[] loopAccumulatorVersions = loop16Module.Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "trunc" && node.ResultType.Width == 8).Select(node => node.Id).ToArray();
Check(loopAccumulatorVersions.Length == 16,
    "Each statically-unrolled iteration emits one byte accumulator version.");
HwDesign loopOffByOneMutant = loop16.CandidateDesign! with
{
    Modules = loop16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOutputDriveNode output && output.OutputPort == "result"
            ? output with { Value = loopAccumulatorVersions[^2] }
            : node).ToArray()
    }).ToArray()
};
HwDesign loopWrongStepMutant = loop16.CandidateDesign! with
{
    Modules = loop16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant && constant.Type.Width == 32 &&
            Convert.ToUInt32(constant.BitPattern, 2) == 2
                ? constant with { BitPattern = Convert.ToString(3, 2).PadLeft(constant.Type.Width, '0') }
                : node).ToArray()
    }).ToArray()
};
HwDesign loopWrongInitialMutant = loop16.CandidateDesign! with
{
    Modules = loop16.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant && constant.Type.Width == 32 &&
            Convert.ToUInt32(constant.BitPattern, 2) == 0
                ? constant with { BitPattern = Convert.ToString(1, 2).PadLeft(constant.Type.Width, '0') }
                : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(delta =>
        (byte)Evaluate(loopOffByOneMutant, seed, delta) != loop16Method((byte)seed, (byte)delta))),
    "Independent C# oracle detects a one-iteration-short unroll mutation.");
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(delta =>
        (byte)Evaluate(loopWrongStepMutant, seed, delta) != loop16Method((byte)seed, (byte)delta))),
    "Independent C# oracle detects a wrong unrolled induction-step mutation.");
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(delta =>
        (byte)Evaluate(loopWrongInitialMutant, seed, delta) != loop16Method((byte)seed, (byte)delta))),
    "Independent C# oracle detects a wrong initial induction-value mutation.");
Check(Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(delta =>
        loopOffByOneMethod((byte)seed, (byte)delta) != loop16Method((byte)seed, (byte)delta))) &&
      Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(delta =>
        loopWrongStepMethod((byte)seed, (byte)delta) != loop16Method((byte)seed, (byte)delta))) &&
      Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256).Any(delta =>
        loopWrongInitialMethod((byte)seed, (byte)delta) != loop16Method((byte)seed, (byte)delta))),
    "Independent C# oracle distinguishes off-by-one, wrong-step and wrong-initial-value recurrences.");
foreach (string unsupportedBoundedLoop in new[]
         { "Loop17", "LoopOffByOne", "LoopWrongStep", "LoopWrongInitial", "LoopWrongDirection",
             "Descending17", "DescendingWrongBound", "DescendingWrongComparator", "DescendingWrongStep",
             "DescendingPrefix", "DescendingCheckedStep", "DescendingEffectfulStep",
             "LoopWhile", "LoopBreak", "LoopContinue", "LoopExtraWrite", "LoopEffect", "LoopChecked", "LoopFaulting",
             "LoopPairThirdLocal", "LoopPairWrongTarget", "LoopPairExtraStatement", "LoopPairChecked",
             "DescendingPair17", "DescendingPairWrongBound", "DescendingPairWrongComparator",
             "DescendingPairWrongStep", "DescendingPairPrefix", "DescendingPairCheckedStep",
             "LoopPairFaulting", "LoopPairEffectful" })
    Refuses(unsupportedBoundedLoop, boundedLoopSource, ["System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("LoopPairRuntimeBound", boundedLoopSource,
    ["System.Int32", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("DescendingPairRuntimeStart", boundedLoopSource,
    ["System.Int32", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("LoopSignedChecked", boundedLoopSource,
    ["System.SByte", "System.SByte"], "System.SByte", 8, "signed");
Refuses("LoopInt16Checked", boundedLoopSource,
    ["System.Int16", "System.Int16"], "System.Int16", 16, "signed");
Refuses("LoopUInt16Checked", boundedLoopSource,
    ["System.UInt16", "System.UInt16"], "System.UInt16", 16);
Refuses("LoopUInt32Checked", boundedLoopSource,
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
Refuses("LoopInt32Checked", boundedLoopSource,
    ["System.Int32", "System.Int32"], "System.Int32", 32, "signed");
Refuses("LoopUInt64Checked", boundedLoopSource,
    ["System.UInt64", "System.UInt64"], "System.UInt64", 64);
Refuses("LoopInt64Checked", boundedLoopSource,
    ["System.Int64", "System.Int64"], "System.Int64", 64, "signed");
Refuses("LoopRuntimeBound", boundedLoopSource,
    ["System.Byte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("DescendingRuntimeStart", boundedLoopSource,
    ["System.Int32", "System.Byte", "System.Byte"], "System.Byte", 8);
foreach ((string Name, string[] Parameters) unsupportedCrcLoop in new[]
{
    ("Crc32ByteUpdate17", new[] { "System.UInt32", "System.Byte" }),
    ("Crc32ByteUpdateRuntime", new[] { "System.UInt32", "System.Byte", "System.Int32" }),
    ("Crc32ByteUpdateChecked", new[] { "System.UInt32", "System.Byte" }),
    ("Crc32ByteUpdateEffectful", new[] { "System.UInt32", "System.Byte" })
})
    Check(Refuses(unsupportedCrcLoop.Name, boundedLoopSource, unsupportedCrcLoop.Parameters,
            "System.UInt32", 32).CandidateDesign is null,
        $"Unsupported CRC32 loop form {unsupportedCrcLoop.Name} must refuse.");
foreach (string unsupportedCrcLoop in new[] { "Loop17", "LoopRuntimeBound", "LoopUInt32Checked", "LoopEffect" })
{
    string[] parameters = unsupportedCrcLoop switch
    {
        "LoopRuntimeBound" => ["System.Byte", "System.Byte", "System.Byte"],
        "LoopUInt32Checked" => ["System.UInt32", "System.UInt32"],
        _ => ["System.Byte", "System.Byte"]
    };
    string returnType = unsupportedCrcLoop == "LoopUInt32Checked" ? "System.UInt32" : "System.Byte";
    int width = unsupportedCrcLoop == "LoopUInt32Checked" ? 32 : 8;
    Check(Refuses(unsupportedCrcLoop, boundedLoopSource, parameters, returnType, width)
            .CandidateDesign is null,
        $"Existing loop corpus refusal {unsupportedCrcLoop} remains active beside CRC32.");
}
Console.WriteLine($"S2 finite scalar for-loop: {boundedLoopVectors} independent C# oracle vectors PASS across 0/1/16 iterations; off-by-one, step and initial-value mutations detected; unsupported loops refused");
Console.WriteLine($"S2 two-local finite recurrence: {twoRecurrenceLoopVectors} independent C# oracle vectors PASS across 0/1/16 iterations; both recurrence mutations detected; assignment-order mutation, third/wrong target/extra/checked/faulting/effectful/dynamic variants refused");
Console.WriteLine($"S2 signed-byte recurrence: {signedLoopVectors} independent C# oracle vectors PASS across the full signed-byte input domain; checked narrowing refused");
Console.WriteLine($"S2 int16 recurrence: {int16LoopVectors} independent C# oracle boundary vectors PASS; checked narrowing refused");
Console.WriteLine($"S2 uint16 recurrence: {uint16LoopVectors} independent C# oracle boundary vectors PASS; checked narrowing refused");
Console.WriteLine($"S2 uint32 recurrence: {uint32LoopVectors} independent C# oracle boundary vectors PASS; checked overflow refused");
Console.WriteLine($"S2 int32 recurrence: {int32LoopVectors} independent C# oracle boundary vectors PASS; checked overflow refused");
Console.WriteLine($"S2 uint64 recurrence: {uint64LoopVectors} independent C# oracle boundary vectors PASS; checked overflow refused");
Console.WriteLine($"S2 int64 recurrence: {int64LoopVectors} independent C# oracle boundary vectors PASS; checked overflow refused");

const string popCountLoopSource = "namespace GoldenShape { public static class Words { public static byte PopCountByte(byte value) { byte acc = 0; for (int i = 0; i < 8; i++) acc = unchecked((byte)(acc + ((value >> i) & 1))); return acc; } } }";
byte[] popCountLoopBytes = Encoding.UTF8.GetBytes(popCountLoopSource);
PinnedRoslynCandidateInputs popCountLoopInputs = new(Path, AssemblyName + "_PopCountByte",
    [(Path, popCountLoopBytes, Sha(popCountLoopBytes))], [("refs/core.dll", coreBytes, Sha(coreBytes))]);
HardwareFrontendResult popCountLoop = Extract(popCountLoopInputs,
    Binding(popCountLoopInputs, "PopCountByte", ["System.Byte"], "System.Byte", 8, "unsigned"), pins);
Check(popCountLoop.Admission.Verdict == HwAdmissionVerdict.Admitted && popCountLoop.CandidateDesign is not null,
    "S2 byte popcount with an eight-iteration scalar loop is admitted: " +
    string.Join(" | ", popCountLoop.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwValidationResult popCountLoopValidation = new FailClosedHardwareIrValidator()
    .Validate(popCountLoop.CandidateDesign!);
Check(popCountLoopValidation.Accepted && popCountLoopValidation.Validated is not null,
    "PopCountByte candidate passes fail-closed HWIR validation.");
Check(popCountLoopValidation.Validated!.CanonicalDigest ==
      new CanonicalHwirSerializer().ComputeSha256(popCountLoop.CandidateDesign!),
    "PopCountByte canonical HWIR digest matches validator output.");
CanonicalHwirSerializer popCountSerializer = new();
byte[] popCountCanonicalBytes = popCountSerializer.Serialize(popCountLoopValidation.Validated!);
HwDesign popCountDecoded = popCountSerializer.Deserialize(popCountCanonicalBytes);
HwValidationResult popCountRoundTripValidation = new FailClosedHardwareIrValidator().Validate(popCountDecoded);
Check(popCountRoundTripValidation.Accepted && popCountRoundTripValidation.Validated is not null &&
      popCountCanonicalBytes.SequenceEqual(popCountSerializer.Serialize(popCountRoundTripValidation.Validated!)),
    "PopCountByte canonical HWIR bytes survive validated deserialize/reserialize round-trip.");
Console.WriteLine("S2 PopCountByte: validated canonical HWIR bytes round-trip exactly");
CSharpCompilation popCountLoopReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_PopCountByteReference",
    [CSharpSyntaxTree.ParseText(popCountLoopSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream popCountLoopPe = new();
Check(popCountLoopReferenceCompilation.Emit(popCountLoopPe).Success,
    "Independent byte-popcount C# oracle compiles.");
Assembly popCountLoopAssembly = Assembly.Load(popCountLoopPe.ToArray());
Func<byte, byte> popCountLoopMethod = popCountLoopAssembly.GetType("GoldenShape.Words")!.GetMethod("PopCountByte")!
    .CreateDelegate<Func<byte, byte>>();
for (int value = 0; value <= byte.MaxValue; value++)
    Check((byte)Evaluate(popCountLoop.CandidateDesign!, value) == popCountLoopMethod((byte)value),
        $"Byte popcount differs from independent C# oracle for 0x{value:X2}.");
HwDesign popCountWrongIndexMutant = popCountLoop.CandidateDesign! with
{
    Modules = popCountLoop.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant && constant.Type.Width == 32 &&
            Convert.ToUInt32(constant.BitPattern, 2) == 3
                ? constant with { BitPattern = Convert.ToString(4, 2).PadLeft(constant.Type.Width, '0') }
                : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Any(value =>
        (byte)Evaluate(popCountWrongIndexMutant, value) != popCountLoopMethod((byte)value)),
    "Independent C# oracle detects a mutation that changes one popcount bit index.");
Console.WriteLine("S2 PopCountByte: all 256 independent C# oracle vectors PASS; wrong-bit-index mutation detected");

const string tupleLocalCopySource = """
    namespace GoldenShape {
        public struct BytePair { public byte First; public byte Second; }
        public static class Words {
            public static byte CopyTupleFirst(byte first, byte second, byte replacement) {
                var original = (first, second);
                var copy = original;
                original = (replacement, second);
                return copy.Item1;
            }
            public static byte CopyTupleSecond(byte first, byte second, byte replacement) {
                var original = (first, second);
                var copy = original;
                original = (first, replacement);
                return copy.Item2;
            }
            public static byte CopyTupleByteSByteFirst(byte first, sbyte second,
                byte replacementFirst, sbyte replacementSecond) {
                var original = (first, second);
                var copy = original;
                original = (replacementFirst, replacementSecond);
                return copy.Item1;
            }
            public static sbyte CopyTupleByteSByteSecond(byte first, sbyte second,
                byte replacementFirst, sbyte replacementSecond) {
                var original = (first, second);
                var copy = original;
                original = (replacementFirst, replacementSecond);
                return copy.Item2;
            }
            public static sbyte CopyTupleSByteFirst(sbyte first, sbyte second, sbyte replacement) {
                var original = (first, second);
                var copy = original;
                original = (replacement, second);
                return copy.Item1;
            }
            public static sbyte CopyTupleSByteSecond(sbyte first, sbyte second, sbyte replacement) {
                var original = (first, second);
                var copy = original;
                original = (first, replacement);
                return copy.Item2;
            }
            public static sbyte CopyTupleSByteByteFirst(sbyte first, byte second,
                sbyte replacementFirst, byte replacementSecond) {
                var original = (first, second);
                var copy = original;
                original = (replacementFirst, replacementSecond);
                return copy.Item1;
            }
            public static byte CopyTupleSByteByteSecond(sbyte first, byte second,
                sbyte replacementFirst, byte replacementSecond) {
                var original = (first, second);
                var copy = original;
                original = (replacementFirst, replacementSecond);
                return copy.Item2;
            }
            public static sbyte CopyTupleByteSByteConverted(byte first, sbyte second,
                byte replacementFirst, sbyte replacementSecond) {
                var original = (first, second);
                var copy = original;
                original = ((byte)replacementSecond, replacementSecond);
                return copy.Item2;
            }
            public static sbyte CopyTupleByteSByteMutated(byte first, sbyte second,
                byte replacementFirst, sbyte replacementSecond) {
                var original = (first, second);
                var copy = original;
                copy.Item2 = replacementSecond;
                original = (replacementFirst, replacementSecond);
                return copy.Item2;
            }
            public static sbyte CopyTupleByteSByteEscaped(byte first, sbyte second,
                byte replacementFirst, sbyte replacementSecond) {
                var original = (first, second);
                var copy = original;
                copy = IdentityByteSByte(copy);
                original = (replacementFirst, replacementSecond);
                return copy.Item2;
            }
            public static (byte, sbyte) IdentityByteSByte((byte, sbyte) value) => value;
            public static byte CopyTupleSByteByteConverted(sbyte first, byte second,
                sbyte replacementFirst, byte replacementSecond) {
                var original = (first, second);
                var copy = original;
                original = ((sbyte)replacementSecond, replacementSecond);
                return copy.Item2;
            }
            public static byte CopyTupleSByteByteMutated(sbyte first, byte second,
                sbyte replacementFirst, byte replacementSecond) {
                var original = (first, second);
                var copy = original;
                copy.Item2 = replacementSecond;
                original = (replacementFirst, replacementSecond);
                return copy.Item2;
            }
            public static byte CopyTupleSByteByteEscaped(sbyte first, byte second,
                sbyte replacementFirst, byte replacementSecond) {
                var original = (first, second);
                var copy = original;
                copy = IdentitySByteByte(copy);
                original = (replacementFirst, replacementSecond);
                return copy.Item2;
            }
            public static (sbyte, byte) IdentitySByteByte((sbyte, byte) value) => value;
            public static byte CopyTupleThree(byte first, byte second, byte replacement) {
                var original = (first, second, replacement);
                var copy = original;
                original = (replacement, second, first);
                return copy.Item1;
            }
            public static byte CopyTupleNested(byte first, byte second, byte replacement) {
                var original = (first, (second, replacement));
                var copy = original;
                original = (replacement, (second, first));
                return copy.Item2.Item1;
            }
            public static byte CopyTupleEscape(byte first, byte second, byte replacement) {
                var original = (first, second);
                var copy = original;
                copy = Identity(copy);
                original = (replacement, second);
                return copy.Item1;
            }
            public static (byte, byte) Identity((byte, byte) value) => value;
            public static byte CopyUserStruct(byte first, byte second, byte replacement) {
                var original = new BytePair { First = first, Second = second };
                var copy = original;
                original.First = replacement;
                return copy.First;
            }
        }
    }
    """;
PinnedRoslynCandidateInputs tupleLocalCopyInputs = new(Path, AssemblyName + "_TupleLocalCopy",
    Encoding.UTF8.GetBytes(tupleLocalCopySource), coreBytes);
HardwareFrontendResult copyTupleFirst = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleFirst", ["System.Byte", "System.Byte", "System.Byte"],
        "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult copyTupleSecond = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleSecond", ["System.Byte", "System.Byte", "System.Byte"],
        "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult copyTupleByteSByteFirst = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleByteSByteFirst",
        ["System.Byte", "System.SByte", "System.Byte", "System.SByte"], "System.Byte", 8, "unsigned"), pins);
HardwareFrontendResult copyTupleByteSByteSecond = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleByteSByteSecond",
        ["System.Byte", "System.SByte", "System.Byte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult copyTupleSByteFirst = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleSByteFirst",
        ["System.SByte", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult copyTupleSByteSecond = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleSByteSecond",
        ["System.SByte", "System.SByte", "System.SByte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult copyTupleSByteByteFirst = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleSByteByteFirst",
        ["System.SByte", "System.Byte", "System.SByte", "System.Byte"], "System.SByte", 8, "signed"), pins);
HardwareFrontendResult copyTupleSByteByteSecond = Extract(tupleLocalCopyInputs,
    Binding(tupleLocalCopyInputs, "CopyTupleSByteByteSecond",
        ["System.SByte", "System.Byte", "System.SByte", "System.Byte"], "System.Byte", 8, "unsigned"), pins);
CheckLoopCanonicalRoundTrip("two-element tuple copy Item1", copyTupleFirst);
CheckLoopCanonicalRoundTrip("two-element tuple copy Item2", copyTupleSecond);
CheckLoopCanonicalRoundTrip("heterogeneous byte/sbyte tuple copy Item1", copyTupleByteSByteFirst);
CheckLoopCanonicalRoundTrip("heterogeneous byte/sbyte tuple copy Item2", copyTupleByteSByteSecond);
CheckLoopCanonicalRoundTrip("homogeneous sbyte tuple copy Item1", copyTupleSByteFirst);
CheckLoopCanonicalRoundTrip("homogeneous sbyte tuple copy Item2", copyTupleSByteSecond);
CheckLoopCanonicalRoundTrip("heterogeneous sbyte/byte tuple copy Item1", copyTupleSByteByteFirst);
CheckLoopCanonicalRoundTrip("heterogeneous sbyte/byte tuple copy Item2", copyTupleSByteByteSecond);
CSharpCompilation tupleLocalCopyCompilation = CSharpCompilation.Create(
    AssemblyName + "_TupleLocalCopyReference",
    [CSharpSyntaxTree.ParseText(tupleLocalCopySource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream tupleLocalCopyPe = new();
Check(tupleLocalCopyCompilation.Emit(tupleLocalCopyPe).Success,
    "Independent tuple value-copy C# oracle compiles.");
Assembly tupleLocalCopyAssembly = Assembly.Load(tupleLocalCopyPe.ToArray());
Func<byte, byte, byte, byte> copyTupleFirstMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleFirst")!.CreateDelegate<Func<byte, byte, byte, byte>>();
Func<byte, byte, byte, byte> copyTupleSecondMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleSecond")!.CreateDelegate<Func<byte, byte, byte, byte>>();
Func<byte, sbyte, byte, sbyte, byte> copyTupleByteSByteFirstMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleByteSByteFirst")!.CreateDelegate<Func<byte, sbyte, byte, sbyte, byte>>();
Func<byte, sbyte, byte, sbyte, sbyte> copyTupleByteSByteSecondMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleByteSByteSecond")!.CreateDelegate<Func<byte, sbyte, byte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte, sbyte> copyTupleSByteFirstMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleSByteFirst")!.CreateDelegate<Func<sbyte, sbyte, sbyte, sbyte>>();
Func<sbyte, sbyte, sbyte, sbyte> copyTupleSByteSecondMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleSByteSecond")!.CreateDelegate<Func<sbyte, sbyte, sbyte, sbyte>>();
Func<sbyte, byte, sbyte, byte, sbyte> copyTupleSByteByteFirstMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleSByteByteFirst")!.CreateDelegate<Func<sbyte, byte, sbyte, byte, sbyte>>();
Func<sbyte, byte, sbyte, byte, byte> copyTupleSByteByteSecondMethod = tupleLocalCopyAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTupleSByteByteSecond")!.CreateDelegate<Func<sbyte, byte, sbyte, byte, byte>>();
for (int original = 0; original <= byte.MaxValue; original++)
for (int replacement = 0; replacement <= byte.MaxValue; replacement++)
{
    Check((byte)Evaluate(copyTupleFirst.CandidateDesign!, original, 0x5a, replacement) ==
          copyTupleFirstMethod((byte)original, 0x5a, (byte)replacement),
        "Tuple value-copy Item1 differs from C# after original local reassignment.");
    Check((byte)Evaluate(copyTupleSecond.CandidateDesign!, 0xa5, original, replacement) ==
          copyTupleSecondMethod(0xa5, (byte)original, (byte)replacement),
        "Tuple value-copy Item2 differs from C# after original local reassignment.");
}
for (int first = 0; first <= byte.MaxValue; first++)
for (int secondBits = 0; secondBits <= byte.MaxValue; secondBits++)
{
    byte byteValue = (byte)first;
    sbyte signedValue = unchecked((sbyte)secondBits);
    const byte replacementByte = 0xa5;
    const sbyte replacementSigned = -37;
    Check((byte)Evaluate(copyTupleByteSByteFirst.CandidateDesign!, byteValue, signedValue,
              replacementByte, replacementSigned) ==
          copyTupleByteSByteFirstMethod(byteValue, signedValue, replacementByte, replacementSigned),
        "Heterogeneous tuple value-copy Item1 differs from C# after original reassignment.");
    Check(unchecked((sbyte)(byte)Evaluate(copyTupleByteSByteSecond.CandidateDesign!, byteValue, signedValue,
              replacementByte, replacementSigned)) ==
          copyTupleByteSByteSecondMethod(byteValue, signedValue, replacementByte, replacementSigned),
        "Heterogeneous tuple value-copy Item2 differs from C# after original reassignment.");
}
for (int firstBits = 0; firstBits <= byte.MaxValue; firstBits++)
for (int secondBits = 0; secondBits <= byte.MaxValue; secondBits++)
{
    sbyte firstSigned = unchecked((sbyte)firstBits);
    sbyte secondSigned = unchecked((sbyte)secondBits);
    sbyte replacementSigned = unchecked((sbyte)(firstBits ^ 0xa5));
    byte secondUnsigned = (byte)secondBits;
    byte replacementUnsigned = (byte)(secondBits ^ 0x5a);
    Check(unchecked((sbyte)(byte)Evaluate(copyTupleSByteFirst.CandidateDesign!, firstSigned,
              secondSigned, replacementSigned)) ==
          copyTupleSByteFirstMethod(firstSigned, secondSigned, replacementSigned),
        "Signed tuple value-copy Item1 differs from C# after original reassignment.");
    Check(unchecked((sbyte)(byte)Evaluate(copyTupleSByteSecond.CandidateDesign!, firstSigned,
              secondSigned, replacementSigned)) ==
          copyTupleSByteSecondMethod(firstSigned, secondSigned, replacementSigned),
        "Signed tuple value-copy Item2 differs from C# after original reassignment.");
    Check(unchecked((sbyte)(byte)Evaluate(copyTupleSByteByteFirst.CandidateDesign!, firstSigned,
              secondUnsigned, replacementSigned, replacementUnsigned)) ==
          copyTupleSByteByteFirstMethod(firstSigned, secondUnsigned, replacementSigned, replacementUnsigned),
        "Heterogeneous sbyte/byte tuple value-copy Item1 differs from C# after original reassignment.");
    Check((byte)Evaluate(copyTupleSByteByteSecond.CandidateDesign!, firstSigned,
              secondUnsigned, replacementSigned, replacementUnsigned) ==
          copyTupleSByteByteSecondMethod(firstSigned, secondUnsigned, replacementSigned, replacementUnsigned),
        "Heterogeneous sbyte/byte tuple value-copy Item2 differs from C# after original reassignment.");
}
Check(copyTupleByteSByteFirstMethod(0x12, -0x56, 0xa5, -37) == 0x12 &&
      copyTupleByteSByteSecondMethod(0x12, -0x56, 0xa5, -37) == -0x56,
    "Heterogeneous tuple copy oracle preserves unsigned and signed copied lanes across reassignment.");
Check(copyTupleFirstMethod(0x12, 0x5a, 0xa5) == 0x12 &&
      copyTupleFirstMethod(0x12, 0x5a, 0xa5) != 0xa5,
    "Tuple copy oracle distinguishes a preserved copied element from an alias to the reassigned original.");
foreach (string unsupportedTuple in new[]
         { "CopyTupleThree", "CopyTupleNested", "CopyTupleEscape", "CopyUserStruct" })
    Refuses(unsupportedTuple, tupleLocalCopySource,
        ["System.Byte", "System.Byte", "System.Byte"], "System.Byte", 8);
foreach (string unsupportedMixedTuple in new[]
         { "CopyTupleByteSByteConverted", "CopyTupleByteSByteMutated", "CopyTupleByteSByteEscaped" })
    Refuses(unsupportedMixedTuple, tupleLocalCopySource,
        ["System.Byte", "System.SByte", "System.Byte", "System.SByte"], "System.SByte", 8, "signed");
foreach (string unsupportedReverseTuple in new[]
         { "CopyTupleSByteByteConverted", "CopyTupleSByteByteMutated", "CopyTupleSByteByteEscaped" })
    Refuses(unsupportedReverseTuple, tupleLocalCopySource,
        ["System.SByte", "System.Byte", "System.SByte", "System.Byte"], "System.Byte", 8);
Console.WriteLine("S2 two-element local tuple copy: 131072 homogeneous byte, 131072 byte/sbyte, 131072 homogeneous sbyte, and 131072 sbyte/byte independent C# oracle vectors PASS; conversion/mutation/escape/nested/wide/user-struct forms refused");

var tuple16Scalars = new[]
{
    (CSharpType: "short", MetadataType: "System.Int16", Signedness: "signed",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)short.MinValue, new BigInteger(short.MinValue)),
            ((object)(short)-1, new BigInteger(-1)),
            ((object)(short)0, BigInteger.Zero),
            ((object)(short)1, BigInteger.One),
            ((object)short.MaxValue, new BigInteger(short.MaxValue))
        }),
    (CSharpType: "ushort", MetadataType: "System.UInt16", Signedness: "unsigned",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)(ushort)0, BigInteger.Zero),
            ((object)(ushort)1, BigInteger.One),
            ((object)(ushort)32767, new BigInteger(32767)),
            ((object)(ushort)32768, new BigInteger(32768)),
            ((object)ushort.MaxValue, new BigInteger(ushort.MaxValue))
        }),
    (CSharpType: "char", MetadataType: "System.Char", Signedness: "unsigned",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)char.MinValue, BigInteger.Zero),
            ((object)(char)1, BigInteger.One),
            ((object)(char)32767, new BigInteger(32767)),
            ((object)(char)32768, new BigInteger(32768)),
            ((object)char.MaxValue, new BigInteger(char.MaxValue))
        })
};
StringBuilder tuple16SourceBuilder = new("namespace GoldenShape { public static class Words {");
tuple16SourceBuilder.Append("public struct Pair16 { public short First; public char Second; }");
for (int firstLane = 0; firstLane < tuple16Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple16Scalars.Length; secondLane++)
for (int returnLane = 0; returnLane < 2; returnLane++)
{
    var firstType = tuple16Scalars[firstLane];
    var secondType = tuple16Scalars[secondLane];
    bool homogeneous = firstLane == secondLane;
    string methodName = $"CopyTuple16_{firstLane}_{secondLane}_{returnLane + 1}";
    string parameters = homogeneous
        ? $"{firstType.CSharpType} first, {secondType.CSharpType} second, {firstType.CSharpType} replacement"
        : $"{firstType.CSharpType} first, {secondType.CSharpType} second, {firstType.CSharpType} replacementFirst, {secondType.CSharpType} replacementSecond";
    string replacement = homogeneous
        ? (returnLane == 0 ? "(replacement, second)" : "(first, replacement)")
        : "(replacementFirst, replacementSecond)";
    string returnType = returnLane == 0 ? firstType.CSharpType : secondType.CSharpType;
    tuple16SourceBuilder.Append($"public static {returnType} {methodName}({parameters}) {{ var original = (first, second); var copy = original; original = {replacement}; return copy.Item{returnLane + 1}; }}");
}
tuple16SourceBuilder.Append("public static char CopyTuple16Converted(short first, char second, short replacementFirst, char replacementSecond) { var original = (first, second); var copy = original; original = ((short)replacementSecond, replacementSecond); return copy.Item2; }");
tuple16SourceBuilder.Append("public static char CopyTuple16Mutated(short first, char second, short replacementFirst, char replacementSecond) { var original = (first, second); var copy = original; copy.Item2 = replacementSecond; original = (replacementFirst, replacementSecond); return copy.Item2; }");
tuple16SourceBuilder.Append("public static char CopyTuple16Escaped(short first, char second, short replacementFirst, char replacementSecond) { var original = (first, second); var copy = original; copy = IdentityTuple16(copy); original = (replacementFirst, replacementSecond); return copy.Item2; }");
tuple16SourceBuilder.Append("public static (short, char) IdentityTuple16((short, char) value) => value;");
tuple16SourceBuilder.Append("public static char CopyTuple16Nested(short first, char second, ushort third) { var original = (first, (second, third)); var copy = original; original = (first, (second, third)); return copy.Item2.Item1; }");
tuple16SourceBuilder.Append("public static char CopyTuple16Wide(short first, char second, ushort third) { var original = (first, second, third); var copy = original; original = (first, second, third); return copy.Item2; }");
tuple16SourceBuilder.Append("public static char CopyTuple16UserStruct(short first, char second, short replacement) { var original = new Pair16 { First = first, Second = second }; var copy = original; original.First = replacement; return copy.Second; }");
tuple16SourceBuilder.Append("} }");
string tuple16Source = tuple16SourceBuilder.ToString();
PinnedRoslynCandidateInputs tuple16Inputs = new(Path, AssemblyName + "_Tuple16Copy",
    Encoding.UTF8.GetBytes(tuple16Source), coreBytes);
HardwareFrontendResult[,] tuple16FirstCandidates = new HardwareFrontendResult[3, 3];
HardwareFrontendResult[,] tuple16SecondCandidates = new HardwareFrontendResult[3, 3];
for (int firstLane = 0; firstLane < tuple16Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple16Scalars.Length; secondLane++)
for (int returnLane = 0; returnLane < 2; returnLane++)
{
    var firstType = tuple16Scalars[firstLane];
    var secondType = tuple16Scalars[secondLane];
    bool homogeneous = firstLane == secondLane;
    string methodName = $"CopyTuple16_{firstLane}_{secondLane}_{returnLane + 1}";
    string[] parameterTypes = homogeneous
        ? [firstType.MetadataType, secondType.MetadataType, firstType.MetadataType]
        : [firstType.MetadataType, secondType.MetadataType, firstType.MetadataType, secondType.MetadataType];
    var returnType = returnLane == 0 ? firstType : secondType;
    HardwareFrontendResult candidate = Extract(tuple16Inputs,
        Binding(tuple16Inputs, methodName, parameterTypes, returnType.MetadataType, 16, returnType.Signedness), pins);
    Check(candidate.Admission.Verdict == HwAdmissionVerdict.Admitted && candidate.CandidateDesign is not null,
        $"Exact two-lane 16-bit tuple candidate {methodName} must be admitted: {string.Join(";", candidate.Admission.Diagnostics.Select(d => d.Code))}");
    CheckLoopCanonicalRoundTrip(methodName, candidate);
    if (returnLane == 0) tuple16FirstCandidates[firstLane, secondLane] = candidate;
    else tuple16SecondCandidates[firstLane, secondLane] = candidate;
}
CSharpCompilation tuple16OracleCompilation = CSharpCompilation.Create(
    AssemblyName + "_Tuple16CopyReference", [CSharpSyntaxTree.ParseText(tuple16Source, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream tuple16OraclePe = new();
Check(tuple16OracleCompilation.Emit(tuple16OraclePe).Success, "Independent 16-bit tuple C# oracle compiles.");
Assembly tuple16OracleAssembly = Assembly.Load(tuple16OraclePe.ToArray());
static BigInteger Tuple16ResultBits(object? boxed, string csharpType) => csharpType switch
{
    "short" => unchecked((ushort)(short)boxed!),
    "ushort" => (ushort)boxed!,
    "char" => (char)boxed!,
    _ => throw new InvalidOperationException("Unknown 16-bit tuple lane type " + csharpType)
};
int tuple16Vectors = 0;
for (int firstLane = 0; firstLane < tuple16Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple16Scalars.Length; secondLane++)
for (int firstIndex = 0; firstIndex < tuple16Scalars[firstLane].Values.Length; firstIndex++)
for (int secondIndex = 0; secondIndex < tuple16Scalars[secondLane].Values.Length; secondIndex++)
{
    var firstType = tuple16Scalars[firstLane];
    var secondType = tuple16Scalars[secondLane];
    var firstValue = firstType.Values[firstIndex];
    var secondValue = secondType.Values[secondIndex];
    var replacementFirst = firstType.Values[(firstIndex + 1) % firstType.Values.Length];
    var replacementSecond = secondType.Values[(secondIndex + 1) % secondType.Values.Length];
    bool homogeneous = firstLane == secondLane;
    for (int returnLane = 0; returnLane < 2; returnLane++)
    {
        string methodName = $"CopyTuple16_{firstLane}_{secondLane}_{returnLane + 1}";
        MethodInfo method = tuple16OracleAssembly.GetType("GoldenShape.Words")!.GetMethod(methodName)!;
        object[] oracleArguments = homogeneous
            ? [firstValue.Boxed, secondValue.Boxed, (returnLane == 0 ? replacementFirst : replacementSecond).Boxed]
            : [firstValue.Boxed, secondValue.Boxed, replacementFirst.Boxed, replacementSecond.Boxed];
        BigInteger[] candidateArguments = homogeneous
            ? [firstValue.Number, secondValue.Number, (returnLane == 0 ? replacementFirst : replacementSecond).Number]
            : [firstValue.Number, secondValue.Number, replacementFirst.Number, replacementSecond.Number];
        HardwareFrontendResult candidate = returnLane == 0
            ? tuple16FirstCandidates[firstLane, secondLane]
            : tuple16SecondCandidates[firstLane, secondLane];
        BigInteger expected = Tuple16ResultBits(method.Invoke(null, oracleArguments),
            (returnLane == 0 ? firstType : secondType).CSharpType);
        Check(Evaluate(candidate.CandidateDesign!, candidateArguments) == expected,
            $"16-bit tuple oracle mismatch for pair {firstType.CSharpType}/{secondType.CSharpType}, lane {returnLane + 1}, boundary {firstIndex}/{secondIndex}.");
        tuple16Vectors++;
    }
}
HwDesign tuple16LaneSwapMutant = tuple16FirstCandidates[0, 0].CandidateDesign! with
{
    Modules = tuple16FirstCandidates[0, 0].CandidateDesign!.Modules.Select(module =>
    {
        HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
        HwPortContract otherInput = module.Ports.Single(port => port.Direction == HwPortDirection.Input &&
            port.Name == "second" &&
            port.Type == module.Ports.Single(candidate => candidate.Direction == HwPortDirection.Output).Type &&
            port.Name != output.Value);
        return module with
        {
            Nodes = module.Nodes.Select(node => node is HwOutputDriveNode drive
                ? drive with { Value = otherInput.Name } : node).ToArray()
        };
    }).ToArray()
};
Check(new FailClosedHardwareIrValidator().Validate(tuple16LaneSwapMutant).Accepted,
    "Swapping a homogeneous 16-bit tuple output lane must remain a structurally valid mutant.");
BigInteger tuple16SwapExpected = Tuple16ResultBits(tuple16OracleAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTuple16_0_0_1")!.Invoke(null, [(short)1, (short)32767, (short)2]), "short");
Check(Evaluate(tuple16LaneSwapMutant, 1, 32767, 2) != tuple16SwapExpected,
    "Independent C# oracle detects a homogeneous 16-bit tuple lane swap mutation.");
foreach (string methodName in new[]
         { "CopyTuple16Converted", "CopyTuple16Mutated", "CopyTuple16Escaped" })
    Refuses(methodName, tuple16Source, ["System.Int16", "System.Char", "System.Int16", "System.Char"], "System.Char", 16);
foreach (string methodName in new[] { "CopyTuple16Nested", "CopyTuple16Wide" })
    Refuses(methodName, tuple16Source, ["System.Int16", "System.Char", "System.UInt16"], "System.Char", 16);
Refuses("CopyTuple16UserStruct", tuple16Source,
    ["System.Int16", "System.Char", "System.Int16"], "System.Char", 16);
Check(tuple16Vectors == 450,
    $"Expected 450 16-bit tuple boundary vectors across all nine lane pairs and return lanes; got {tuple16Vectors}.");
Console.WriteLine("S2 16-bit tuple lanes: 450 independent C# boundary vectors across short/ushort/char pairs PASS; all 18 candidates canonical-round-tripped; lane-swap mutation detected; conversion/mutation/escape/nested/wide/user-struct forms refused");

var tuple32Scalars = new[]
{
    (CSharpType: "byte", MetadataType: "System.Byte", Width: 8, Signedness: "unsigned",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)(byte)0, BigInteger.Zero), ((object)(byte)1, BigInteger.One),
            ((object)(byte)127, new BigInteger(127)), ((object)(byte)128, new BigInteger(128)),
            ((object)byte.MaxValue, new BigInteger(byte.MaxValue))
        }),
    (CSharpType: "sbyte", MetadataType: "System.SByte", Width: 8, Signedness: "signed",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)sbyte.MinValue, new BigInteger(sbyte.MinValue)), ((object)(sbyte)-1, new BigInteger(-1)),
            ((object)(sbyte)0, BigInteger.Zero), ((object)(sbyte)1, BigInteger.One),
            ((object)sbyte.MaxValue, new BigInteger(sbyte.MaxValue))
        }),
    (CSharpType: "short", MetadataType: "System.Int16", Width: 16, Signedness: "signed",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)short.MinValue, new BigInteger(short.MinValue)), ((object)(short)-1, new BigInteger(-1)),
            ((object)(short)0, BigInteger.Zero), ((object)(short)1, BigInteger.One),
            ((object)short.MaxValue, new BigInteger(short.MaxValue))
        }),
    (CSharpType: "ushort", MetadataType: "System.UInt16", Width: 16, Signedness: "unsigned",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)(ushort)0, BigInteger.Zero), ((object)(ushort)1, BigInteger.One),
            ((object)(ushort)32767, new BigInteger(32767)), ((object)(ushort)32768, new BigInteger(32768)),
            ((object)ushort.MaxValue, new BigInteger(ushort.MaxValue))
        }),
    (CSharpType: "char", MetadataType: "System.Char", Width: 16, Signedness: "unsigned",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)char.MinValue, BigInteger.Zero), ((object)(char)1, BigInteger.One),
            ((object)(char)32767, new BigInteger(32767)), ((object)(char)32768, new BigInteger(32768)),
            ((object)char.MaxValue, new BigInteger(char.MaxValue))
        }),
    (CSharpType: "int", MetadataType: "System.Int32", Width: 32, Signedness: "signed",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)int.MinValue, new BigInteger(int.MinValue)), ((object)(int)-1, new BigInteger(-1)),
            ((object)(int)0, BigInteger.Zero), ((object)(int)1, BigInteger.One),
            ((object)int.MaxValue, new BigInteger(int.MaxValue))
        }),
    (CSharpType: "uint", MetadataType: "System.UInt32", Width: 32, Signedness: "unsigned",
        Values: new (object Boxed, BigInteger Number)[]
        {
            ((object)(uint)0, BigInteger.Zero), ((object)(uint)1, BigInteger.One),
            ((object)0x7fff_ffffu, new BigInteger(0x7fff_ffffu)),
            ((object)0x8000_0000u, new BigInteger(0x8000_0000u)),
            ((object)uint.MaxValue, new BigInteger(uint.MaxValue))
        })
};
StringBuilder tuple32SourceBuilder = new("namespace GoldenShape { public static class Words {");
tuple32SourceBuilder.Append("public struct Pair32 { public int First; public uint Second; }");
for (int firstLane = 0; firstLane < tuple32Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple32Scalars.Length; secondLane++)
for (int returnLane = 0; returnLane < 2; returnLane++)
{
    var firstType = tuple32Scalars[firstLane];
    var secondType = tuple32Scalars[secondLane];
    bool homogeneous = firstLane == secondLane;
    string methodName = $"CopyTuple32_{firstLane}_{secondLane}_{returnLane + 1}";
    string parameters = homogeneous
        ? $"{firstType.CSharpType} first, {secondType.CSharpType} second, {firstType.CSharpType} replacement"
        : $"{firstType.CSharpType} first, {secondType.CSharpType} second, {firstType.CSharpType} replacementFirst, {secondType.CSharpType} replacementSecond";
    string replacement = homogeneous
        ? (returnLane == 0 ? "(replacement, second)" : "(first, replacement)")
        : "(replacementFirst, replacementSecond)";
    string returnType = returnLane == 0 ? firstType.CSharpType : secondType.CSharpType;
    tuple32SourceBuilder.Append($"public static {returnType} {methodName}({parameters}) {{ var original = (first, second); var copy = original; original = {replacement}; return copy.Item{returnLane + 1}; }}");
}
tuple32SourceBuilder.Append("public static uint CopyTuple32Converted(int first, uint second, int replacementFirst, uint replacementSecond) { var original = (first, second); var copy = original; original = ((int)replacementSecond, replacementSecond); return copy.Item2; }");
tuple32SourceBuilder.Append("public static uint CopyTuple32Mutated(int first, uint second, int replacementFirst, uint replacementSecond) { var original = (first, second); var copy = original; copy.Item2 = replacementSecond; original = (replacementFirst, replacementSecond); return copy.Item2; }");
tuple32SourceBuilder.Append("public static uint CopyTuple32Escaped(int first, uint second, int replacementFirst, uint replacementSecond) { var original = (first, second); var copy = original; copy = IdentityTuple32(copy); original = (replacementFirst, replacementSecond); return copy.Item2; }");
tuple32SourceBuilder.Append("public static (int, uint) IdentityTuple32((int, uint) value) => value;");
tuple32SourceBuilder.Append("public static uint CopyTuple32Nested(int first, uint second, int third) { var original = (first, (second, third)); var copy = original; original = (first, (second, third)); return copy.Item2.Item1; }");
tuple32SourceBuilder.Append("public static uint CopyTuple32Wide(int first, uint second, uint third) { var original = (first, second, third); var copy = original; original = (first, second, third); return copy.Item2; }");
tuple32SourceBuilder.Append("public static uint CopyTuple32UserStruct(int first, uint second, int replacement) { var original = new Pair32 { First = first, Second = second }; var copy = original; original.First = replacement; return copy.Second; }");
tuple32SourceBuilder.Append("} }");
string tuple32Source = tuple32SourceBuilder.ToString();
PinnedRoslynCandidateInputs tuple32Inputs = new(Path, AssemblyName + "_Tuple32Copy",
    Encoding.UTF8.GetBytes(tuple32Source), coreBytes);
HardwareFrontendResult[,] tuple32FirstCandidates =
    new HardwareFrontendResult[tuple32Scalars.Length, tuple32Scalars.Length];
HardwareFrontendResult[,] tuple32SecondCandidates =
    new HardwareFrontendResult[tuple32Scalars.Length, tuple32Scalars.Length];
for (int firstLane = 0; firstLane < tuple32Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple32Scalars.Length; secondLane++)
for (int returnLane = 0; returnLane < 2; returnLane++)
{
    var firstType = tuple32Scalars[firstLane];
    var secondType = tuple32Scalars[secondLane];
    bool homogeneous = firstLane == secondLane;
    string methodName = $"CopyTuple32_{firstLane}_{secondLane}_{returnLane + 1}";
    string[] parameterTypes = homogeneous
        ? [firstType.MetadataType, secondType.MetadataType, firstType.MetadataType]
        : [firstType.MetadataType, secondType.MetadataType, firstType.MetadataType, secondType.MetadataType];
    var returnType = returnLane == 0 ? firstType : secondType;
    HardwareFrontendResult candidate = Extract(tuple32Inputs,
        Binding(tuple32Inputs, methodName, parameterTypes, returnType.MetadataType, returnType.Width,
            returnType.Signedness), pins);
    Check(candidate.Admission.Verdict == HwAdmissionVerdict.Admitted && candidate.CandidateDesign is not null,
        $"Exact two-lane 32-bit tuple candidate {methodName} must be admitted: {string.Join(";", candidate.Admission.Diagnostics.Select(d => d.Code))}");
    CheckLoopCanonicalRoundTrip(methodName, candidate);
    if (returnLane == 0) tuple32FirstCandidates[firstLane, secondLane] = candidate;
    else tuple32SecondCandidates[firstLane, secondLane] = candidate;
}
CSharpCompilation tuple32OracleCompilation = CSharpCompilation.Create(
    AssemblyName + "_Tuple32CopyReference", [CSharpSyntaxTree.ParseText(tuple32Source, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream tuple32OraclePe = new();
Check(tuple32OracleCompilation.Emit(tuple32OraclePe).Success, "Independent 32-bit tuple C# oracle compiles.");
Assembly tuple32OracleAssembly = Assembly.Load(tuple32OraclePe.ToArray());
static BigInteger Tuple32ResultBits(object? boxed, string csharpType) => csharpType switch
{
    "byte" => (byte)boxed!,
    "sbyte" => unchecked((byte)(sbyte)boxed!),
    "short" => unchecked((ushort)(short)boxed!),
    "ushort" => (ushort)boxed!,
    "char" => (char)boxed!,
    "int" => unchecked((uint)(int)boxed!),
    "uint" => (uint)boxed!,
    _ => throw new InvalidOperationException("Unknown tuple lane type " + csharpType)
};
int tuple32Vectors = 0;
for (int firstLane = 0; firstLane < tuple32Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple32Scalars.Length; secondLane++)
for (int firstIndex = 0; firstIndex < tuple32Scalars[firstLane].Values.Length; firstIndex++)
for (int secondIndex = 0; secondIndex < tuple32Scalars[secondLane].Values.Length; secondIndex++)
{
    var firstType = tuple32Scalars[firstLane];
    var secondType = tuple32Scalars[secondLane];
    var firstValue = firstType.Values[firstIndex];
    var secondValue = secondType.Values[secondIndex];
    var replacementFirst = firstType.Values[(firstIndex + 1) % firstType.Values.Length];
    var replacementSecond = secondType.Values[(secondIndex + 1) % secondType.Values.Length];
    bool homogeneous = firstLane == secondLane;
    for (int returnLane = 0; returnLane < 2; returnLane++)
    {
        string methodName = $"CopyTuple32_{firstLane}_{secondLane}_{returnLane + 1}";
        MethodInfo method = tuple32OracleAssembly.GetType("GoldenShape.Words")!.GetMethod(methodName)!;
        object[] oracleArguments = homogeneous
            ? [firstValue.Boxed, secondValue.Boxed, (returnLane == 0 ? replacementFirst : replacementSecond).Boxed]
            : [firstValue.Boxed, secondValue.Boxed, replacementFirst.Boxed, replacementSecond.Boxed];
        BigInteger[] candidateArguments = homogeneous
            ? [firstValue.Number, secondValue.Number, (returnLane == 0 ? replacementFirst : replacementSecond).Number]
            : [firstValue.Number, secondValue.Number, replacementFirst.Number, replacementSecond.Number];
        HardwareFrontendResult candidate = returnLane == 0
            ? tuple32FirstCandidates[firstLane, secondLane]
            : tuple32SecondCandidates[firstLane, secondLane];
        BigInteger expected = Tuple32ResultBits(method.Invoke(null, oracleArguments),
            (returnLane == 0 ? firstType : secondType).CSharpType);
        Check(Evaluate(candidate.CandidateDesign!, candidateArguments) == expected,
            $"32-bit tuple oracle mismatch for pair {firstType.CSharpType}/{secondType.CSharpType}, lane {returnLane + 1}, boundary {firstIndex}/{secondIndex}.");
        tuple32Vectors++;
    }
}
HwDesign tuple32LaneSwapMutant = tuple32FirstCandidates[5, 5].CandidateDesign! with
{
    Modules = tuple32FirstCandidates[5, 5].CandidateDesign!.Modules.Select(module =>
    {
        HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
        HwPortContract otherInput = module.Ports.Single(port => port.Direction == HwPortDirection.Input &&
            port.Name == "second" &&
            port.Type == module.Ports.Single(candidate => candidate.Direction == HwPortDirection.Output).Type &&
            port.Name != output.Value);
        return module with
        {
            Nodes = module.Nodes.Select(node => node is HwOutputDriveNode drive
                ? drive with { Value = otherInput.Name } : node).ToArray()
        };
    }).ToArray()
};
Check(new FailClosedHardwareIrValidator().Validate(tuple32LaneSwapMutant).Accepted,
    "Swapping a homogeneous 32-bit tuple output lane must remain a structurally valid mutant.");
BigInteger tuple32SwapExpected = Tuple32ResultBits(tuple32OracleAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTuple32_5_5_1")!.Invoke(null, [(int)1, (int)int.MaxValue, (int)2]), "int");
Check(Evaluate(tuple32LaneSwapMutant, 1, int.MaxValue, 2) != tuple32SwapExpected,
    "Independent C# oracle detects a homogeneous 32-bit tuple lane swap mutation.");
foreach (string methodName in new[]
         { "CopyTuple32Converted", "CopyTuple32Mutated", "CopyTuple32Escaped" })
    Refuses(methodName, tuple32Source,
        ["System.Int32", "System.UInt32", "System.Int32", "System.UInt32"], "System.UInt32", 32);
Refuses("CopyTuple32Nested", tuple32Source,
    ["System.Int32", "System.UInt32", "System.Int32"], "System.UInt32", 32);
Refuses("CopyTuple32Wide", tuple32Source,
    ["System.Int32", "System.UInt32", "System.UInt32"], "System.UInt32", 32);
Refuses("CopyTuple32UserStruct", tuple32Source,
    ["System.Int32", "System.UInt32", "System.Int32"], "System.UInt32", 32);
Check(tuple32Vectors == 2450,
    $"Expected 2450 32-bit tuple boundary vectors across all 49 lane pairs and return lanes; got {tuple32Vectors}.");
Console.WriteLine("S2 32-bit tuple lanes: 2450 independent C# boundary vectors across the combined byte/sbyte/short/ushort/char/int/uint matrix PASS; all 98 candidates canonical-round-tripped; lane-swap mutation detected; conversion/mutation/escape/nested/wide/user-struct forms refused");

var tuple64Signed = (CSharpType: "long", MetadataType: "System.Int64", Width: 64, Signedness: "signed",
    Values: new (object Boxed, BigInteger Number)[]
    {
        ((object)long.MinValue, new BigInteger(long.MinValue)), ((object)(long)-1, new BigInteger(-1)),
        ((object)(long)0, BigInteger.Zero), ((object)(long)1, BigInteger.One),
        ((object)long.MaxValue, new BigInteger(long.MaxValue))
    });
var tuple64Unsigned = (CSharpType: "ulong", MetadataType: "System.UInt64", Width: 64, Signedness: "unsigned",
    Values: new (object Boxed, BigInteger Number)[]
    {
        ((object)(ulong)0, BigInteger.Zero), ((object)(ulong)1, BigInteger.One),
        ((object)0x7fff_ffff_ffff_fffful, new BigInteger(0x7fff_ffff_ffff_fffful)),
        ((object)0x8000_0000_0000_0000ul, new BigInteger(0x8000_0000_0000_0000ul)),
        ((object)ulong.MaxValue, new BigInteger(ulong.MaxValue))
    });
var tuple64Boolean = (CSharpType: "bool", MetadataType: "System.Boolean", Width: 1, Signedness: "unsigned",
    Values: new (object Boxed, BigInteger Number)[]
    {
        ((object)false, BigInteger.Zero), ((object)true, BigInteger.One)
    });
var tuple64Scalars = tuple32Scalars.Append(tuple64Signed).Append(tuple64Unsigned).Append(tuple64Boolean).ToArray();
StringBuilder tuple64SourceBuilder = new("namespace GoldenShape { public static class Words {");
tuple64SourceBuilder.Append("public struct Pair64 { public long First; public ulong Second; }");
for (int firstLane = 0; firstLane < tuple64Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple64Scalars.Length; secondLane++)
for (int returnLane = 0; returnLane < 2; returnLane++)
{
    var firstType = tuple64Scalars[firstLane];
    var secondType = tuple64Scalars[secondLane];
    bool homogeneous = firstLane == secondLane;
    string methodName = $"CopyTuple64_{firstLane}_{secondLane}_{returnLane + 1}";
    string parameters = homogeneous
        ? $"{firstType.CSharpType} first, {secondType.CSharpType} second, {firstType.CSharpType} replacement"
        : $"{firstType.CSharpType} first, {secondType.CSharpType} second, {firstType.CSharpType} replacementFirst, {secondType.CSharpType} replacementSecond";
    string replacement = homogeneous
        ? (returnLane == 0 ? "(replacement, second)" : "(first, replacement)")
        : "(replacementFirst, replacementSecond)";
    string returnType = returnLane == 0 ? firstType.CSharpType : secondType.CSharpType;
    tuple64SourceBuilder.Append($"public static {returnType} {methodName}({parameters}) {{ var original = (first, second); var copy = original; original = {replacement}; return copy.Item{returnLane + 1}; }}");
}
tuple64SourceBuilder.Append("public static ulong CopyTuple64Converted(long first, ulong second, long replacementFirst, ulong replacementSecond) { var original = (first, second); var copy = original; original = ((long)replacementSecond, replacementSecond); return copy.Item2; }");
tuple64SourceBuilder.Append("public static ulong CopyTuple64Mutated(long first, ulong second, long replacementFirst, ulong replacementSecond) { var original = (first, second); var copy = original; copy.Item2 = replacementSecond; original = (replacementFirst, replacementSecond); return copy.Item2; }");
tuple64SourceBuilder.Append("public static ulong CopyTuple64Escaped(long first, ulong second, long replacementFirst, ulong replacementSecond) { var original = (first, second); var copy = original; copy = IdentityTuple64(copy); original = (replacementFirst, replacementSecond); return copy.Item2; }");
tuple64SourceBuilder.Append("public static (long, ulong) IdentityTuple64((long, ulong) value) => value;");
tuple64SourceBuilder.Append("public static ulong CopyTuple64Nested(long first, ulong second, long third) { var original = (first, (second, third)); var copy = original; original = (first, (second, third)); return copy.Item2.Item1; }");
tuple64SourceBuilder.Append("public static ulong CopyTuple64Wide(long first, ulong second, ulong third) { var original = (first, second, third); var copy = original; original = (first, second, third); return copy.Item2; }");
tuple64SourceBuilder.Append("public static ulong CopyTuple64UserStruct(long first, ulong second, long replacement) { var original = new Pair64 { First = first, Second = second }; var copy = original; original.First = replacement; return copy.Second; }");
tuple64SourceBuilder.Append("} }");
string tuple64Source = tuple64SourceBuilder.ToString();
PinnedRoslynCandidateInputs tuple64Inputs = new(Path, AssemblyName + "_Tuple64Copy",
    Encoding.UTF8.GetBytes(tuple64Source), coreBytes);
HardwareFrontendResult[,] tuple64FirstCandidates =
    new HardwareFrontendResult[tuple64Scalars.Length, tuple64Scalars.Length];
HardwareFrontendResult[,] tuple64SecondCandidates =
    new HardwareFrontendResult[tuple64Scalars.Length, tuple64Scalars.Length];
for (int firstLane = 0; firstLane < tuple64Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple64Scalars.Length; secondLane++)
for (int returnLane = 0; returnLane < 2; returnLane++)
{
    var firstType = tuple64Scalars[firstLane];
    var secondType = tuple64Scalars[secondLane];
    bool homogeneous = firstLane == secondLane;
    string methodName = $"CopyTuple64_{firstLane}_{secondLane}_{returnLane + 1}";
    string[] parameterTypes = homogeneous
        ? [firstType.MetadataType, secondType.MetadataType, firstType.MetadataType]
        : [firstType.MetadataType, secondType.MetadataType, firstType.MetadataType, secondType.MetadataType];
    var returnType = returnLane == 0 ? firstType : secondType;
    HardwareFrontendResult candidate = Extract(tuple64Inputs,
        Binding(tuple64Inputs, methodName, parameterTypes, returnType.MetadataType, returnType.Width,
            returnType.Signedness), pins);
    Check(candidate.Admission.Verdict == HwAdmissionVerdict.Admitted && candidate.CandidateDesign is not null,
        $"Exact two-lane 64-bit tuple candidate {methodName} must be admitted: {string.Join(";", candidate.Admission.Diagnostics.Select(d => d.Code))}");
    CheckLoopCanonicalRoundTrip(methodName, candidate);
    if (returnLane == 0) tuple64FirstCandidates[firstLane, secondLane] = candidate;
    else tuple64SecondCandidates[firstLane, secondLane] = candidate;
}
CSharpCompilation tuple64OracleCompilation = CSharpCompilation.Create(
    AssemblyName + "_Tuple64CopyReference", [CSharpSyntaxTree.ParseText(tuple64Source, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using MemoryStream tuple64OraclePe = new();
Check(tuple64OracleCompilation.Emit(tuple64OraclePe).Success, "Independent 64-bit tuple C# oracle compiles.");
Assembly tuple64OracleAssembly = Assembly.Load(tuple64OraclePe.ToArray());
static BigInteger Tuple64ResultBits(object? boxed, string csharpType) => csharpType switch
{
    "byte" => (byte)boxed!,
    "sbyte" => unchecked((byte)(sbyte)boxed!),
    "short" => unchecked((ushort)(short)boxed!),
    "ushort" => (ushort)boxed!,
    "char" => (char)boxed!,
    "int" => unchecked((uint)(int)boxed!),
    "uint" => (uint)boxed!,
    "long" => unchecked((ulong)(long)boxed!),
    "ulong" => (ulong)boxed!,
    "bool" => (bool)boxed! ? BigInteger.One : BigInteger.Zero,
    _ => throw new InvalidOperationException("Unknown tuple lane type " + csharpType)
};
int tuple64Vectors = 0;
for (int firstLane = 0; firstLane < tuple64Scalars.Length; firstLane++)
for (int secondLane = 0; secondLane < tuple64Scalars.Length; secondLane++)
for (int firstIndex = 0; firstIndex < tuple64Scalars[firstLane].Values.Length; firstIndex++)
for (int secondIndex = 0; secondIndex < tuple64Scalars[secondLane].Values.Length; secondIndex++)
{
    var firstType = tuple64Scalars[firstLane];
    var secondType = tuple64Scalars[secondLane];
    var firstValue = firstType.Values[firstIndex];
    var secondValue = secondType.Values[secondIndex];
    var replacementFirst = firstType.Values[(firstIndex + 1) % firstType.Values.Length];
    var replacementSecond = secondType.Values[(secondIndex + 1) % secondType.Values.Length];
    bool homogeneous = firstLane == secondLane;
    for (int returnLane = 0; returnLane < 2; returnLane++)
    {
        string methodName = $"CopyTuple64_{firstLane}_{secondLane}_{returnLane + 1}";
        MethodInfo method = tuple64OracleAssembly.GetType("GoldenShape.Words")!.GetMethod(methodName)!;
        object[] oracleArguments = homogeneous
            ? [firstValue.Boxed, secondValue.Boxed, (returnLane == 0 ? replacementFirst : replacementSecond).Boxed]
            : [firstValue.Boxed, secondValue.Boxed, replacementFirst.Boxed, replacementSecond.Boxed];
        BigInteger[] candidateArguments = homogeneous
            ? [firstValue.Number, secondValue.Number, (returnLane == 0 ? replacementFirst : replacementSecond).Number]
            : [firstValue.Number, secondValue.Number, replacementFirst.Number, replacementSecond.Number];
        HardwareFrontendResult candidate = returnLane == 0
            ? tuple64FirstCandidates[firstLane, secondLane]
            : tuple64SecondCandidates[firstLane, secondLane];
        BigInteger expected = Tuple64ResultBits(method.Invoke(null, oracleArguments),
            (returnLane == 0 ? firstType : secondType).CSharpType);
        Check(Evaluate(candidate.CandidateDesign!, candidateArguments) == expected,
            $"64-bit tuple oracle mismatch for pair {firstType.CSharpType}/{secondType.CSharpType}, lane {returnLane + 1}, boundary {firstIndex}/{secondIndex}.");
        tuple64Vectors++;
    }
}
HwDesign tuple64LaneSwapMutant = tuple64FirstCandidates[7, 7].CandidateDesign! with
{
    Modules = tuple64FirstCandidates[7, 7].CandidateDesign!.Modules.Select(module =>
    {
        HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
        HwPortContract otherInput = module.Ports.Single(port => port.Direction == HwPortDirection.Input &&
            port.Name == "second" &&
            port.Type == module.Ports.Single(candidate => candidate.Direction == HwPortDirection.Output).Type &&
            port.Name != output.Value);
        return module with
        {
            Nodes = module.Nodes.Select(node => node is HwOutputDriveNode drive
                ? drive with { Value = otherInput.Name } : node).ToArray()
        };
    }).ToArray()
};
Check(new FailClosedHardwareIrValidator().Validate(tuple64LaneSwapMutant).Accepted,
    "Swapping a homogeneous 64-bit tuple output lane must remain a structurally valid mutant.");
BigInteger tuple64SwapExpected = Tuple64ResultBits(tuple64OracleAssembly.GetType("GoldenShape.Words")!
    .GetMethod("CopyTuple64_7_7_1")!.Invoke(null, [(long)1, (long)long.MaxValue, (long)2]), "long");
Check(Evaluate(tuple64LaneSwapMutant, 1, long.MaxValue, 2) != tuple64SwapExpected,
    "Independent C# oracle detects a homogeneous 64-bit tuple lane swap mutation.");
foreach (string methodName in new[]
         { "CopyTuple64Converted", "CopyTuple64Mutated", "CopyTuple64Escaped" })
    Refuses(methodName, tuple64Source,
        ["System.Int64", "System.UInt64", "System.Int64", "System.UInt64"], "System.UInt64", 64);
Refuses("CopyTuple64Nested", tuple64Source,
    ["System.Int64", "System.UInt64", "System.Int64"], "System.UInt64", 64);
Refuses("CopyTuple64Wide", tuple64Source,
    ["System.Int64", "System.UInt64", "System.UInt64"], "System.UInt64", 64);
Refuses("CopyTuple64UserStruct", tuple64Source,
    ["System.Int64", "System.UInt64", "System.Int64"], "System.UInt64", 64);
Check(tuple64Vectors == 4418,
    $"Expected 4418 tuple boundary vectors across all 100 lane pairs and return lanes; got {tuple64Vectors}.");
Console.WriteLine("S2 64-bit tuple lanes: 4418 independent C# boundary vectors across the full ten-scalar matrix PASS; all 200 candidates canonical-round-tripped; lane-swap mutation detected; conversion/mutation/escape/nested/wide/user-struct forms refused");

HardwareFrontendResult differentLocals = Refuses("MergeDifferentLocals", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
HardwareFrontendResult effectMerge = Refuses("MergeWithEffect", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
HardwareFrontendResult checkedMerge = Refuses("MergeChecked", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeEffectfulInitializer", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeCheckedInitializer", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeWithEffectfulPostProcessing", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeWithExtraPostMergeStatement", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeWithExtraArmStatement", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
Refuses("MergeOverLimit", Encoding.UTF8.GetString(assignedMergeSource),
    ["System.SByte", "System.Byte", "System.Byte"], "System.Byte", 8);
foreach (string unsupportedSingleArm in new[]
         { "SingleArmUpdateWithEffect", "SingleArmUpdateWithFault", "SingleArmUpdateWithExtraArmStatement",
           "SingleArmCompoundUpdate", "SingleArmUpdateWithExtraStatement",
           "SingleArmUpdateTwice", "SingleArmUpdateDifferentReturn", "SingleArmUpdateOverLimit",
           "SingleArmUpdateElse", "SingleArmUpdateDifferentLocal" })
{
    HardwareFrontendResult refusedSingleArm = Refuses(unsupportedSingleArm,
        Encoding.UTF8.GetString(assignedMergeSource),
        ["System.Boolean", "System.Byte", "System.Byte"], "System.Byte", 8);
    Check(refusedSingleArm.Admission.Verdict == HwAdmissionVerdict.Refused &&
          refusedSingleArm.CandidateDesign is null,
        $"Unsupported single-arm update shape {unsupportedSingleArm} must refuse.");
}
const string uninitializedSingleArmSource = "namespace GoldenShape { public static class Words { " +
    "public static byte SingleArmUninitialized(bool condition, byte replacement) { " +
    "byte result; if (condition) result = replacement; return result; } } }";
var uninitializedSingleArmInputs = new PinnedRoslynCandidateInputs(Path,
    AssemblyName + "_SingleArmUninitialized", Encoding.UTF8.GetBytes(uninitializedSingleArmSource), coreBytes);
Check(CompilePinned(uninitializedSingleArmInputs).GetDiagnostics()
        .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
    "C# compiler rejects a conditional update whose local is not definitely initialized.");

const string scalarReassignmentRefusalSource = """
    namespace GoldenShape { public static class Words {
        public static uint State;
        public static uint Checked(uint a, uint b) { uint value = a; value = checked(value + b); return value; }
        public static uint Compound(uint a, uint b) { uint value = a; value += b; return value; }
        public static uint Increment(uint a, uint b) { uint value = a; value++; return value; }
        public static uint Uninitialized(uint a, uint b) { uint value; value = unchecked(a + b); return value; }
        public static uint Nonlocal(uint a, uint b) { State = unchecked(a + b); return State; }
        public static uint Branch(uint a, uint b) { uint value = a; if (b != 0) value += b; return value; }
        public static uint RefAlias(uint a, uint b) { uint value = a; ref uint alias = ref value; alias = b; return value; }
    } }
    """;
foreach (string unsupportedReassignment in new[]
         { "Checked", "Compound", "Increment", "Uninitialized", "Nonlocal", "Branch", "RefAlias" })
{
    HardwareFrontendResult refusedAssignment = Refuses(unsupportedReassignment,
        scalarReassignmentRefusalSource, ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
    Check(refusedAssignment.Admission.Verdict == HwAdmissionVerdict.Refused &&
          refusedAssignment.CandidateDesign is null,
        $"Unsupported local reassignment shape {unsupportedReassignment} must refuse.");
}
string tooManyAssignments = string.Concat(Enumerable.Repeat("value = unchecked(value + b);", 33));
string tooManyAssignmentsSource = "namespace GoldenShape { public static class Words { " +
    "public static uint TooMany(uint a, uint b) { uint value = a; " + tooManyAssignments +
    " return value; } } }";
HardwareFrontendResult tooManyAssignmentsRefused = Refuses("TooMany", tooManyAssignmentsSource,
    ["System.UInt32", "System.UInt32"], "System.UInt32", 32);
Check(tooManyAssignmentsRefused.Admission.Verdict == HwAdmissionVerdict.Refused &&
      tooManyAssignmentsRefused.CandidateDesign is null,
    "The bounded straight-line assignment count limit must refuse the next assignment.");

string maxAssignments = string.Concat(Enumerable.Repeat("value = unchecked(value + b);", 32));
string maxAssignmentsSource = "namespace GoldenShape { public static class Words { " +
    "public static uint AtLimit(uint a, uint b) { uint value = a; " + maxAssignments +
    " return value; } } }";
byte[] maxAssignmentsBytes = Encoding.UTF8.GetBytes(maxAssignmentsSource);
PinnedRoslynCandidateInputs maxAssignmentsInputs = new(Path, AssemblyName + "_AtLimit",
    [(Path, maxAssignmentsBytes, Sha(maxAssignmentsBytes))], [("refs/core.dll", coreBytes, Sha(coreBytes))]);
HardwareFrontendResult maxAssignmentsResult = Extract(maxAssignmentsInputs,
    Binding(maxAssignmentsInputs, "AtLimit", ["System.UInt32", "System.UInt32"], "System.UInt32", 32), pins);
Check(maxAssignmentsResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      maxAssignmentsResult.CandidateDesign is not null,
    "Exactly 32 straight-line local assignments must remain within the supported limit.");
CSharpCompilation maxAssignmentsReferenceCompilation = CSharpCompilation.Create(
    AssemblyName + "_AtLimitReference",
    [CSharpSyntaxTree.ParseText(maxAssignmentsSource, path: Path)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
using MemoryStream maxAssignmentsPe = new();
Check(maxAssignmentsReferenceCompilation.Emit(maxAssignmentsPe).Success,
    "Independent 32-assignment C# reference must compile.");
Assembly maxAssignmentsAssembly = Assembly.Load(maxAssignmentsPe.ToArray());
Func<uint, uint, uint> maxAssignmentsMethod = maxAssignmentsAssembly.GetType("GoldenShape.Words")!
    .GetMethod("AtLimit")!.CreateDelegate<Func<uint, uint, uint>>();
foreach ((uint a, uint b) in new[]
         { (0u, 0u), (uint.MaxValue, uint.MaxValue), (0x7fff_ffffu, 1u), (0x8000_0000u, uint.MaxValue) })
    Check((uint)Evaluate(maxAssignmentsResult.CandidateDesign!, a, b) == maxAssignmentsMethod(a, b),
        "Exactly 32 local assignments differ from independent C# wrap semantics.");
Console.WriteLine("S1 assignment bound: exactly 32 admitted and matches four independent C# wrap vectors; 33 refused.");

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

foreach (string methodName in new[] { "FalseAndCountingRhs", "TrueOrCountingRhs" })
{
    HwDesign candidate = extras[methodName].CandidateDesign!;
    wordType.GetField("ShortCircuitRhsCalls")?.SetValue(null, 0);
    wordType.GetField("ShortCircuitRhsDivisor")?.SetValue(null, 0);
    bool expected;
    try { expected = (bool)Golden(methodName); }
    catch (TargetInvocationException exception)
    {
        throw new InvalidOperationException($"Exact-source C# oracle evaluated the unreachable RHS for {methodName}.", exception);
    }
    Check((int)wordType.GetField("ShortCircuitRhsCalls")!.GetValue(null)! == 0,
        $"Exact-source C# oracle evaluated the unreachable RHS for {methodName}.");
    Check((Evaluate(candidate) != BigInteger.Zero) == expected,
        $"Pruned short-circuit candidate disagrees with exact-source C# oracle for {methodName}.");
    Check(candidate.Modules.Single().Nodes.OfType<HwOperationNode>().Count() == 0,
        $"{methodName} candidate must contain no eagerly lowered RHS operations.");
    Check(candidate.Modules.Single().Nodes.OfType<HwConstantNode>().Single().BitPattern ==
          (expected ? "1" : "0"),
        $"{methodName} must lower only to its Roslyn-proven Boolean constant.");
    HwModule module = candidate.Modules.Single();
    HwConstantNode constant = module.Nodes.OfType<HwConstantNode>().Single();
    HwDesign wrongEagerResultMutation = candidate with
    {
        Modules = [module with
        {
            Nodes = module.Nodes.Select(node => node is HwConstantNode current && current.Id == constant.Id
                ? current with { BitPattern = expected ? "0" : "1" } : node).ToArray()
        }]
    };
    Check(Evaluate(wrongEagerResultMutation) != (expected ? BigInteger.One : BigInteger.Zero),
        "Independent exact-source C# oracle missed the wrong eager short-circuit result mutation.");
}
Console.WriteLine("S1 constant-dead short-circuit RHS: false && / true || inline increment + divide-by-zero RHS matched exact-source C# oracle; counters stayed zero, RHS absent from candidate, wrong eager-result mutation detected.");

// Straight-line scalar-local reassignments update SSA values, not hardware state.
uint[] reassignmentBoundaries = [0, 1, 2, 0x7fff_ffff, 0x8000_0000, 0xffff_fffe, uint.MaxValue];
int reassignmentVectors = 0;
uint reassignmentState = 0x7f4a_7c15;
uint NextReassignmentVector()
{
    reassignmentState ^= reassignmentState << 13;
    reassignmentState ^= reassignmentState >> 17;
    reassignmentState ^= reassignmentState << 5;
    return reassignmentState;
}
foreach (string method in new[]
         { "ReassignLocalAdd", "ReassignLocalSequence", "ReassignLocalCopy", "ReassignLocalScratch" })
{
    HwDesign candidate = extras[method].CandidateDesign!;
    foreach (uint a in reassignmentBoundaries)
    foreach (uint b in reassignmentBoundaries)
    {
        Check((uint)Evaluate(candidate, a, b) == (uint)Golden(method, a, b),
            $"Straight-line local SSA boundary mismatch in {method}: a=0x{a:x8}, b=0x{b:x8}");
        reassignmentVectors++;
    }
    for (int i = 0; i < 4096; i++)
    {
        uint a = NextReassignmentVector();
        uint b = NextReassignmentVector();
        Check((uint)Evaluate(candidate, a, b) == (uint)Golden(method, a, b),
            $"Straight-line local SSA deterministic vector mismatch in {method} at index {i}");
        reassignmentVectors++;
    }
}
HwDesign reassignLocalAdd = extras["ReassignLocalAdd"].CandidateDesign!;
HwDesign reassignmentAddSubMutant = reassignLocalAdd with
{
    Modules = reassignLocalAdd.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "add" } add
            ? add with { Opcode = "sub" }
            : node).ToArray()
    }).ToArray()
};
Check((uint)Evaluate(reassignmentAddSubMutant, 1u, 2u) != (uint)Golden("ReassignLocalAdd", 1u, 2u),
    "Independent C# oracle detects local-reassignment add-to-sub mutation");
Console.WriteLine($"S1 straight-line local SSA reassignment: {reassignmentVectors} C# oracle vectors PASS across add/sequence/copy/narrow-local shapes; add-to-sub mutation detected.");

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
    static BigInteger Divw32(BigInteger dividendBits, BigInteger divisorBits)
    {
        BigInteger dividend = Signed(dividendBits, 32);
        BigInteger divisor = Signed(divisorBits, 32);
        if (divisor.IsZero) return uint.MaxValue;
        if (dividend == int.MinValue && divisor == -1) return unchecked((uint)int.MinValue);
        return (uint)(int)(dividend / divisor); // BigInteger division truncates toward zero.
    }
    static BigInteger Divuw32(BigInteger dividendBits, BigInteger divisorBits) =>
        divisorBits.IsZero ? uint.MaxValue : (uint)(dividendBits / divisorBits);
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
                    "divw32_trunc0" => Divw32(operands[0], operands[1]),
                    "divuw32_divzero_ones" => Divuw32(operands[0], operands[1]),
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
                    "shl32_mask6" => operands[0] << (int)(operands[1] & 63),
                    "lshr32_mask5" or "lshr64_mask6" =>
                        operands[0] >> (int)(operands[1] & (op.ResultType.Width - 1)),
                    "lshr32_mask6" => operands[0] >> (int)(operands[1] & 63),
                    "ashr32_mask5" or "ashr64_mask6" =>
                        Signed(operands[0], op.ResultType.Width) >>
                            (int)(operands[1] & (op.ResultType.Width - 1)),
                    "ashr32_mask6" => Signed(operands[0], op.ResultType.Width) >>
                        (int)(operands[1] & 63),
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
HwDesign constantTrueBranch = extras["ConstantTrueBranch"].CandidateDesign!;
Check(!constantTrueBranch.Modules.Single().Nodes.OfType<HwOperationNode>()
        .Any(operation => operation.Opcode == "mux"),
    "A Roslyn-proven constant branch should lower only its reachable return arm");
foreach (uint value in new uint[] { 0u, 1u, 2u, 7u, 0x80000000u, 0xffffffffu, 0x7fffffffu, 0x5a5a5a5au })
    Check((uint)Evaluate(constantTrueBranch, value) == (uint)Golden("ConstantTrueBranch", value),
        "Constant-true branch pruning changed the C# result");
string dynamicConstantBranch = Original.Replace("if (true) return value ^ 0x5a5a5a5au;",
    "if (value != 0) return value ^ 0x5a5a5a5au;", StringComparison.Ordinal);
HardwareFrontendResult dynamicBranchWithUnsupportedArm = Refuses("ConstantTrueBranch", dynamicConstantBranch,
    ["System.UInt32"], "System.UInt32", 32);
Check(dynamicBranchWithUnsupportedArm.CandidateDesign is null,
    "A data-dependent condition must not prune its unsupported alternate arm");
string constantFalseBranch = Original.Replace("if (true) return value ^ 0x5a5a5a5au;",
    "if (false) return value ^ 0x5a5a5a5au;", StringComparison.Ordinal);
HardwareFrontendResult unsupportedReachableArm = Refuses("ConstantTrueBranch", constantFalseBranch,
    ["System.UInt32"], "System.UInt32", 32);
Check(unsupportedReachableArm.CandidateDesign is null,
    "Constant-false proof must still refuse when the reachable arm is unsupported");
string constantBranchWithFollowingStatement = Original.Replace(
    "else return (new uint[1])[0];",
    "else return (new uint[1])[0]; return value;", StringComparison.Ordinal);
HardwareFrontendResult followingStatementRefusal = Refuses("ConstantTrueBranch",
    constantBranchWithFollowingStatement, ["System.UInt32"], "System.UInt32", 32);
Check(followingStatementRefusal.CandidateDesign is null,
    "Constant-arm pruning must refuse when the method has a statement after the if");
string constantBranchWithNestedDeadControlFlow = Original.Replace(
    "else return (new uint[1])[0];",
    "else { if (value == 0) return (new uint[1])[0]; else return value; }", StringComparison.Ordinal);
HardwareFrontendResult nestedDeadArmRefusal = Refuses("ConstantTrueBranch",
    constantBranchWithNestedDeadControlFlow, ["System.UInt32"], "System.UInt32", 32);
Check(nestedDeadArmRefusal.CandidateDesign is null,
    "Constant-arm pruning must refuse a dead arm containing nested control flow");
Console.WriteLine("S1 constant-arm proof: only Roslyn-proven reachable return lowered; unsupported dead arm pruned; dynamic and live-unsupported variants refused.");
HardwareFrontendResult nestedConstantBranch = extras["NestedConstantReturnBranch"];
Check(nestedConstantBranch.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      nestedConstantBranch.CandidateDesign is not null &&
      nestedConstantBranch.CandidateDesign.Modules.Single().Nodes.OfType<HwOperationNode>()
          .Count(operation => operation.Opcode == "mux") == 1,
    "A constant nested dead arm must be pruned while the reachable outer selector remains lowered.");
uint[] nestedConstantEdges = [0u, 1u, 2u, 7u, 0x80000000u, 0xffffffffu, 0x7fffffffu, 0x5a5a5a5au];
foreach (uint value in nestedConstantEdges)
    Check((uint)Evaluate(nestedConstantBranch.CandidateDesign!, value) ==
          (uint)Golden("NestedConstantReturnBranch", value),
        $"Nested constant-arm lowering differs from independent C# oracle at 0x{value:x8}.");
uint nestedState = 0x1d872b41u;
for (int i = 0; i < 2048; i++)
{
    nestedState ^= nestedState << 13;
    nestedState ^= nestedState >> 17;
    nestedState ^= nestedState << 5;
    Check((uint)Evaluate(nestedConstantBranch.CandidateDesign!, nestedState) ==
          (uint)Golden("NestedConstantReturnBranch", nestedState),
        $"Nested constant-arm deterministic C# oracle mismatch at vector {i}.");
}
HwDesign nestedConstantMuxMutant = nestedConstantBranch.CandidateDesign! with
{
    Modules = nestedConstantBranch.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(nestedConstantEdges.Any(value =>
        (uint)Evaluate(nestedConstantMuxMutant, value) != (uint)Golden("NestedConstantReturnBranch", value)),
    "Independent C# oracle detects mutation of the nested constant tree's reachable return path.");
string nestedDynamicSelector = Original.Replace(
    "if (true) return value ^ 0x5a5a5a5au;",
    "if (value == 0u) return value ^ 0x5a5a5a5au;",
    StringComparison.Ordinal);
HardwareFrontendResult nestedDynamicRefusal = Refuses("NestedConstantReturnBranch",
    nestedDynamicSelector, ["System.UInt32"], "System.UInt32", 32);
Check(nestedDynamicRefusal.CandidateDesign is null,
    "A dynamic nested selector must not prune its unsupported array-return arm.");
string nestedOppositeConstant = Original.Replace(
    "if (true) return value ^ 0x5a5a5a5au;",
    "if (false) return value ^ 0x5a5a5a5au;",
    StringComparison.Ordinal);
HardwareFrontendResult nestedLiveUnsupportedRefusal = Refuses("NestedConstantReturnBranch",
    nestedOppositeConstant, ["System.UInt32"], "System.UInt32", 32);
Check(nestedLiveUnsupportedRefusal.CandidateDesign is null,
    "An opposite nested constant that exposes the unsupported array read must refuse.");
Console.WriteLine("S1 nested constant-dead-arm tree: 2,056 independent C# oracle vectors PASS; reachable selector mux mutation detected; dynamic/live unsupported nested arms refused.");
HwDesign switchStatementDesign = extras["SwitchStatement"].CandidateDesign!;
uint[] switchStatementEdges = [0u, 1u, 2u, 3u, 7u, 0x7fffffffu, 0x80000000u, uint.MaxValue];
uint switchStatementState = 0x9e3779b9u;
foreach (uint value in switchStatementEdges)
    Check((uint)Evaluate(switchStatementDesign, value) == (uint)Golden("SwitchStatement", value),
        $"Switch statement independent oracle mismatch at 0x{value:x8}.");
for (int i = 0; i < 2048; i++)
{
    switchStatementState ^= switchStatementState << 13;
    switchStatementState ^= switchStatementState >> 17;
    switchStatementState ^= switchStatementState << 5;
    Check((uint)Evaluate(switchStatementDesign, switchStatementState) ==
          (uint)Golden("SwitchStatement", switchStatementState),
        $"Switch statement deterministic oracle mismatch at vector {i}.");
}
HwDesign switchStatementMuxMutant = switchStatementDesign with
{
    Modules = switchStatementDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(switchStatementEdges.Any(value =>
        (uint)Evaluate(switchStatementMuxMutant, value) != (uint)Golden("SwitchStatement", value)),
    "Independent C# oracle detects mutation of a switch statement arm selection.");
string switchStatementMissingDefault = """
    namespace GoldenShape { public static class Words {
        public static uint SwitchStatement(uint value)
        {
            switch (value) { case 0u: return 0x13579bdfu; case 1u: return value ^ 0x5a5a5a5au; }
            return value;
        }
    } }
    """;
HardwareFrontendResult switchStatementNoDefaultRefusal = Refuses("SwitchStatement",
    switchStatementMissingDefault, ["System.UInt32"], "System.UInt32", 32);
Check(switchStatementNoDefaultRefusal.CandidateDesign is null,
    "A switch statement without a default return must refuse.");
string switchStatementGuarded = Original.Replace(
    "case 0u: return 0x13579bdfu;", "case 0u when value < 2u: return 0x13579bdfu;",
    StringComparison.Ordinal);
Check(Refuses("SwitchStatement", switchStatementGuarded, ["System.UInt32"], "System.UInt32", 32)
        .CandidateDesign is null, "A guarded switch statement case must refuse.");
string switchStatementGotoCase = Original.Replace(
    "case 0u: return 0x13579bdfu;", "case 0u: goto case 1u;", StringComparison.Ordinal);
Check(Refuses("SwitchStatement", switchStatementGotoCase, ["System.UInt32"], "System.UInt32", 32)
        .CandidateDesign is null, "A switch statement goto-case body must refuse.");
string switchStatementEffectfulSelector = Original.Replace(
    "switch (value)", "switch (value++)", StringComparison.Ordinal);
Check(Refuses("SwitchStatement", switchStatementEffectfulSelector,
        ["System.UInt32"], "System.UInt32", 32).CandidateDesign is null,
    "An effectful switch selector must refuse.");
string switchStatementGroupedLabels = Original.Replace(
    "case 0u: return 0x13579bdfu;", "case 0u: case 2u: return 0x13579bdfu;",
    StringComparison.Ordinal);
Check(Refuses("SwitchStatement", switchStatementGroupedLabels,
        ["System.UInt32"], "System.UInt32", 32).CandidateDesign is null,
    "Multiple labels in one switch section must refuse.");
Console.WriteLine("S1 bounded switch statement: 2,056 independent C# oracle vectors PASS; arm-selection mutation detected; missing default, guard, goto-case, effectful selector, and grouped labels refused.");
HwDesign switchAssignedMergeDesign = extras["SwitchAssignedMerge"].CandidateDesign!;
var switchAssignedMergeOracle = wordType.GetMethod("SwitchAssignedMerge")!.CreateDelegate<Func<byte, byte>>();
var switchAssignedMergeValidator = new FailClosedHardwareIrValidator();
HwValidationResult switchAssignedMergeInitialValidation =
    switchAssignedMergeValidator.Validate(switchAssignedMergeDesign);
Check(switchAssignedMergeInitialValidation.Accepted &&
      switchAssignedMergeInitialValidation.Validated is not null,
    "Switch assigned-local merge candidate must pass fail-closed HWIR validation.");
var switchAssignedMergeSerializer = new CanonicalHwirSerializer();
byte[] switchAssignedMergeCanonical =
    switchAssignedMergeSerializer.Serialize(switchAssignedMergeInitialValidation.Validated!);
HwDesign switchAssignedMergeDecoded = switchAssignedMergeSerializer.Deserialize(switchAssignedMergeCanonical);
HwValidationResult switchAssignedMergeRoundTripValidation =
    switchAssignedMergeValidator.Validate(switchAssignedMergeDecoded);
Check(switchAssignedMergeRoundTripValidation.Accepted &&
      switchAssignedMergeRoundTripValidation.Validated is not null &&
      switchAssignedMergeCanonical.AsSpan().SequenceEqual(
          switchAssignedMergeSerializer.Serialize(switchAssignedMergeRoundTripValidation.Validated)),
    "Switch assigned-local merge canonical HWIR bytes must round-trip exactly after validation.");
for (int value = 0; value <= byte.MaxValue; value++)
{
    byte selector = (byte)value;
    Check((byte)Evaluate(switchAssignedMergeDesign, selector) == switchAssignedMergeOracle(selector),
        $"Switch assigned-local merge independent C# oracle mismatch at selector {selector}.");
}
HwDesign switchAssignedMergeMutation = switchAssignedMergeDesign with
{
    Modules = switchAssignedMergeDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(0, 256).Select(value => (byte)value).Any(value =>
        (byte)Evaluate(switchAssignedMergeMutation, value) != switchAssignedMergeOracle(value)),
    "Independent C# oracle detects a switch-assigned-local mux-arm mutation.");
string switchAssignedMissingDefault = Original.Replace(
    "byte selected;", "byte selected = 0;", StringComparison.Ordinal)
    .Replace("default: selected = unchecked((byte)(selector + 7)); break;", "",
        StringComparison.Ordinal);
Check(switchAssignedMissingDefault != Original &&
      switchAssignedMissingDefault.Contains("byte selected = 0;", StringComparison.Ordinal) &&
      !switchAssignedMissingDefault.Contains("default: selected =", StringComparison.Ordinal),
    "Missing-default negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedMissingDefault,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "A switch-assigned-local merge without a final default must refuse.");
string switchAssignedGroupedLabels = Original.Replace(
    "case 0: selected = 0x15; break;", "case 0: case 2: selected = 0x15; break;",
    StringComparison.Ordinal);
Check(switchAssignedGroupedLabels != Original &&
      switchAssignedGroupedLabels.Contains("case 0: case 2:", StringComparison.Ordinal),
    "Grouped-label negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedGroupedLabels,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "Grouped switch labels must refuse the assigned-local merge profile.");
string switchAssignedGuarded = Original.Replace(
    "case 0: selected = 0x15; break;", "case 0 when selector < 2: selected = 0x15; break;",
    StringComparison.Ordinal);
Check(switchAssignedGuarded != Original &&
      switchAssignedGuarded.Contains("case 0 when selector < 2:", StringComparison.Ordinal),
    "Guarded-arm negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedGuarded,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "A guarded switch arm must refuse the assigned-local merge profile.");
string switchAssignedGotoCase = Original.Replace(
    "case 0: selected = 0x15; break;", "case 0: goto case 1;",
    StringComparison.Ordinal);
Check(switchAssignedGotoCase != Original &&
      switchAssignedGotoCase.Contains("goto case 1;", StringComparison.Ordinal),
    "Goto-case negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedGotoCase,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "A switch goto-case arm must refuse the assigned-local merge profile.");
string switchAssignedDifferentTarget = Original.Replace(
    "byte selected;", "byte selected; byte alternate;", StringComparison.Ordinal)
    .Replace("case 0: selected = 0x15; break;",
        "case 0: selected = 0x15; alternate = 0x22; break;", StringComparison.Ordinal)
    .Replace("default: selected = unchecked((byte)(selector + 7)); break;",
        "default: selected = unchecked((byte)(selector + 7)); alternate = 0x44; break;", StringComparison.Ordinal);
Check(switchAssignedDifferentTarget != Original &&
      switchAssignedDifferentTarget.Contains("byte selected; byte alternate;", StringComparison.Ordinal) &&
      switchAssignedDifferentTarget.Contains("alternate = 0x22;", StringComparison.Ordinal) &&
      switchAssignedDifferentTarget.Contains("alternate = 0x44;", StringComparison.Ordinal),
    "Different-target negative fixture mutations did not all apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedDifferentTarget,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "An extra per-arm write to a different target must refuse.");
string switchAssignedExtraWrite = Original.Replace(
    "case 0: selected = 0x15; break;",
    "case 0: selected = 0x15; selected = 0x16; break;", StringComparison.Ordinal);
Check(switchAssignedExtraWrite != Original &&
      switchAssignedExtraWrite.Contains("selected = 0x15; selected = 0x16;", StringComparison.Ordinal),
    "Extra-write negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedExtraWrite,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "More than one write to the assigned-local merge target in one arm must refuse.");
string switchAssignedEffectfulSelector = Original.Replace(
    "switch (selector)", "switch (selector++)", StringComparison.Ordinal);
Check(switchAssignedEffectfulSelector != Original &&
      switchAssignedEffectfulSelector.Contains("switch (selector++)", StringComparison.Ordinal),
    "Effectful-selector negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedEffectfulSelector,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "An effectful switch selector must refuse the assigned-local merge profile.");
string switchAssignedFaultingArm = Original.Replace(
    "default: selected = unchecked((byte)(selector + 7)); break;",
    "default: selected = unchecked((byte)(10 / selector)); break;", StringComparison.Ordinal);
Check(switchAssignedFaultingArm != Original &&
      switchAssignedFaultingArm.Contains("10 / selector", StringComparison.Ordinal),
    "Faulting-arm negative fixture mutation did not apply exactly.");
Check(Refuses("SwitchAssignedMerge", switchAssignedFaultingArm,
        ["System.Byte"], "System.Byte", 8).CandidateDesign is null,
    "A faulting operation in a switch assignment arm must refuse.");
Console.WriteLine("S1 bounded switch assigned-local merge: 256 independent C# oracle vectors PASS; arm mux mutation detected; missing default, grouped/guarded/goto-case arms, extra/different-target writes, effectful selector, and faulting arm refused.");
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

// U4 real-source semantic candidate: Roslyn receives all nine source rows and
// 176 metadata references from the fresh Csc input capture. The request keeps
// SourceRevision=NotEstablished and CandidateOnly; canonical HWIR remains NotRun.
const string getHighRunId = "20261207T103735363Z-ec2ba5d8c053464fb4f501bc2b1fa153";
string getHighRunRoot = System.IO.Path.Combine(coreRoot!.FullName,
    "artifacts/csharp-hls/runs", getHighRunId);
string getHighCapturedPath = System.IO.Path.Combine(getHighRunRoot,
    "csc-inputs/emu8080.Core/Utils.cs");
byte[] getHighCapturedBytes = File.ReadAllBytes(getHighCapturedPath);
const string getHighUtilsSha256 = "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6";
Check(Sha(getHighCapturedBytes) == getHighUtilsSha256,
    "Fresh same-run Csc Utils.cs SHA-256 pin changed");
string getHighCapturedText = Encoding.UTF8.GetString(getHighCapturedBytes);
SyntaxTree getHighTree = CSharpSyntaxTree.ParseText(getHighCapturedText,
    path: "emu8080.Core/Utils.cs");
MethodDeclarationSyntax FindGetHighDeclaration(SyntaxTree tree, string name = "GetHigh") =>
    tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(method => method.Identifier.ValueText == name &&
            method.ParameterList.Parameters is [{ Type: var parameterType }] &&
            parameterType?.ToString() == "ushort" &&
            method.ReturnType.ToString() == "byte");
_ = FindGetHighDeclaration(getHighTree);
string getHighCscCapturePath = System.IO.Path.Combine(getHighRunRoot,
    "csc-inputs/csc-input-capture.json");
byte[] getHighCscCaptureBytes = File.ReadAllBytes(getHighCscCapturePath);
Check(Sha(getHighCscCaptureBytes) == "c7f937f83f3241c8f20133ae3eb6cdda3d8459f2f453496c2d53ef61a6cac06e",
    "Fresh 8080 Csc input capture manifest SHA changed");
using JsonDocument getHighCscCapture = JsonDocument.Parse(getHighCscCaptureBytes);
List<(string Path, byte[] Bytes, string Sha256)> getHighCapturedSources = [];
foreach (JsonElement row in getHighCscCapture.RootElement.GetProperty("sourceInputs").EnumerateArray())
{
    string relativePath = row.GetProperty("Path").GetString()!;
    int byteCount = row.GetProperty("bytes").GetInt32();
    string expectedSha = row.GetProperty("Sha256").GetString()!;
    byte[] bytes = File.ReadAllBytes(System.IO.Path.Combine(getHighRunRoot,
        "csc-inputs", relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar)));
    Check(bytes.Length == byteCount && Sha(bytes) == expectedSha,
        "Frozen 8080 Csc source input pin mismatch: " + relativePath);
    getHighCapturedSources.Add((relativePath, bytes, expectedSha));
}
List<(string Path, byte[] Bytes, string Sha256)> getHighCapturedReferences = [];
foreach (JsonElement row in getHighCscCapture.RootElement.GetProperty("metadataReferences").EnumerateArray())
{
    string relativePath = row.GetProperty("Path").GetString()!;
    int byteCount = row.GetProperty("bytes").GetInt32();
    string expectedSha = row.GetProperty("Sha256").GetString()!;
    byte[] bytes = File.ReadAllBytes(System.IO.Path.Combine(getHighRunRoot,
        "csc-inputs", relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar)));
    Check(bytes.Length == byteCount && Sha(bytes) == expectedSha,
        "Frozen 8080 Csc metadata reference pin mismatch: " + relativePath);
    getHighCapturedReferences.Add((relativePath, bytes, expectedSha));
}
string[] getHighDefines = getHighCscCapture.RootElement.GetProperty("defines").EnumerateArray()
    .Select(symbol => symbol.GetString()!).OrderBy(symbol => symbol, StringComparer.Ordinal).ToArray();

Func<string, string, string, (PinnedRoslynCandidateInputs Inputs, HardwareBindingEntry Binding,
    PrototypeRoslynCandidateResult Candidate)> BuildGetHighCandidate =
    (string capturedUtilsText, string methodName, string suffix) =>
{
    byte[] utilsBytes = Encoding.UTF8.GetBytes(capturedUtilsText);
    string sourcePath = "emu8080.Core/Utils.cs" + suffix;
    List<(string Path, byte[] Bytes, string Sha256)> sourceRows = methodName == "ExtractHighOctet"
        ? [(sourcePath, utilsBytes, Sha(utilsBytes))]
        : getHighCapturedSources.Select(row => row.Path == "emu8080.Core/Utils.cs"
            ? (sourcePath, utilsBytes, Sha(utilsBytes)) : row).ToList();
    var candidateInputs = new PinnedRoslynCandidateInputs(sourcePath,
        "CW_INT06_8080_GetHigh_" + methodName, sourceRows, getHighCapturedReferences,
        getHighDefines, configuration: "ExplicitFilesOnly", languageVersion: "15.0",
        outputType: "Library");
    CSharpCompilation compileProbe = CompilePinned(candidateInputs);
    string[] compileErrors = compileProbe.GetDiagnostics()
        .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
        .Select(diagnostic => diagnostic.ToString()).ToArray();
    if (compileErrors.Length != 0)
        throw new ArgumentException("Captured-source candidate compilation errors: " +
            string.Join(" | ", compileErrors.Take(12)));
    int exactMethodCount = compileProbe.GetTypeByMetadataName("emu8080.Core.Utils")?
        .GetMembers(methodName).OfType<IMethodSymbol>().Count(method =>
            method.Parameters.Length == 1 &&
            method.Parameters[0].Type.SpecialType == SpecialType.System_UInt16 &&
            method.ReturnType.SpecialType == SpecialType.System_Byte) ?? 0;
    if (exactMethodCount != 1)
        throw new ArgumentException($"Captured-source exact method count was {exactMethodCount} for {methodName}.");
    HardwareBindingSource source = candidateInputs.DescribeSource(
        "urn:circuitweave:candidate-run:" + getHighRunId, "NotEstablished",
        "emu8080.Core.Utils", methodName, ["System.UInt16"], "System.Byte");
    HardwareBindingEntry binding = new()
    {
        BindingId = "candidate-8080-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "8080-" + methodName,
            ModuleName = "candidate_8080_" + methodName.ToLowerInvariant(), ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(",", source.ParameterTypes) + "):" + source.ReturnType;
    PrototypeRoslynCandidateResult candidate = new BoundedRoslynHardwareFrontend(candidateInputs)
        .ExtractPrototypeCandidate(candidateInputs.CreateRequest(pins, selector), binding);
    return (candidateInputs, binding, candidate);
};
string MutateGetHighMethod(string source, Func<string, string> mutate)
{
    SyntaxTree tree = CSharpSyntaxTree.ParseText(source, path: "emu8080.Core/Utils.cs");
    MethodDeclarationSyntax method = FindGetHighDeclaration(tree);
    string exactMethodBytesAsText = source.Substring(method.SpanStart, method.Span.Length);
    string changed = mutate(exactMethodBytesAsText);
    return source[..method.SpanStart] + changed + source[(method.SpanStart + method.Span.Length)..];
}

var originalGetHigh = BuildGetHighCandidate(getHighCapturedText, "GetHigh", "");
HardwareFrontendResult getHighCandidate = originalGetHigh.Candidate.Extraction;
Check(originalGetHigh.Candidate.Status == "CandidateOnly" &&
      originalGetHigh.Candidate.SourceRevision == "NotEstablished" &&
      getHighCandidate.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      getHighCandidate.CandidateDesign is not null,
    "Prototype generic Roslyn refused exact captured GetHigh(ushort): " +
    string.Join("; ", getHighCandidate.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));

SyntaxTree[] getHighOracleTrees = getHighCapturedSources.Select(row =>
    CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(row.Bytes),
        new CSharpParseOptions(LanguageVersion.CSharp15, preprocessorSymbols: getHighDefines),
        path: "independent/" + row.Path)).ToArray();
CSharpCompilation getHighOracleCompilation = CSharpCompilation.Create(
    "CWINT06_8080_GetHigh_IndependentOracle",
    getHighOracleTrees,
    getHighCapturedReferences.Select(row => MetadataReference.CreateFromImage(row.Bytes)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true,
        checkOverflow: false));
using MemoryStream getHighOracleImage = new();
Check(getHighOracleCompilation.Emit(getHighOracleImage).Success,
    "Independent exact-source GetHigh compilation failed");
Func<ushort, byte> getHighOracle = Assembly.Load(getHighOracleImage.ToArray())
    .GetType("emu8080.Core.Utils")!.GetMethods().Single(method =>
        method.Name == "GetHigh" && method.GetParameters() is [{ ParameterType: var parameterType }] &&
        parameterType == typeof(ushort))
    .CreateDelegate<Func<ushort, byte>>();

string renamedGetHighFullSource = MutateGetHighMethod(getHighCapturedText,
    body => body.Replace("GetHigh", "ExtractHighOctet", StringComparison.Ordinal));
MethodDeclarationSyntax renamedGetHighDeclaration = FindGetHighDeclaration(
    CSharpSyntaxTree.ParseText(renamedGetHighFullSource), "ExtractHighOctet");
string renamedGetHighIsolatedSource = "namespace emu8080.Core { public static class Utils {" +
    renamedGetHighDeclaration.ToFullString() + "} }";
var renamedGetHigh = BuildGetHighCandidate(renamedGetHighIsolatedSource,
    "ExtractHighOctet", ".renamed-synthetic.cs");
Check(renamedGetHigh.Candidate.Status == "CandidateOnly" &&
      renamedGetHigh.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      renamedGetHigh.Candidate.Extraction.CandidateDesign is not null,
    "Generic exact-shape GetHigh lowering changed under method rename");
for (int value = 0; value <= ushort.MaxValue; value++)
{
    ushort inputValue = (ushort)value;
    byte expected = getHighOracle(inputValue);
    Check((byte)Evaluate(getHighCandidate.CandidateDesign!, inputValue) == expected,
        $"8080 GetHigh candidate mismatch for input 0x{inputValue:x4}");
    Check((byte)Evaluate(renamedGetHigh.Candidate.Extraction.CandidateDesign!, inputValue) == expected,
        $"Renamed generic GetHigh candidate mismatch for input 0x{inputValue:x4}");
    vectors += 2;
}
var wrongGetHighShift = BuildGetHighCandidate(
    MutateGetHighMethod(getHighCapturedText,
        body => body.Replace("value >> 8", "value >> 7", StringComparison.Ordinal)),
    "GetHigh", ".shift7.cs");
Check(wrongGetHighShift.Candidate.Status == "CandidateOnly" &&
      wrongGetHighShift.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      (byte)Evaluate(wrongGetHighShift.Candidate.Extraction.CandidateDesign!, (ushort)0x0100) !=
      getHighOracle(0x0100),
    "GetHigh shift-by-seven mutation was not detected by the independent oracle");
var wrongGetHighMask = BuildGetHighCandidate(
    MutateGetHighMethod(getHighCapturedText,
        body => body.Replace("0xff", "0x7f", StringComparison.Ordinal)),
    "GetHigh", ".mask7f.cs");
Check(wrongGetHighMask.Candidate.Status == "CandidateOnly" &&
      wrongGetHighMask.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      (byte)Evaluate(wrongGetHighMask.Candidate.Extraction.CandidateDesign!, (ushort)0x8000) !=
      getHighOracle(0x8000),
    "GetHigh 0x7f mask mutation was not detected by the independent oracle");
string missingGetHighNarrowing = MutateGetHighMethod(getHighCapturedText,
    body => body.Replace("(byte)", "", StringComparison.Ordinal));
bool missingNarrowingCompileRefused = false;
string missingNarrowingCompileDiagnostic = "";
try
{
    _ = BuildGetHighCandidate(missingGetHighNarrowing, "GetHigh", ".no-narrow.cs");
}
catch (ArgumentException exception)
{
    missingNarrowingCompileRefused = true;
    missingNarrowingCompileDiagnostic = exception.Message;
}
Check(missingNarrowingCompileRefused && missingNarrowingCompileDiagnostic.Contains("CS0266", StringComparison.Ordinal),
    "Removing the byte narrowing must be rejected by the captured-source compile with CS0266");
Console.WriteLine("8080 GetHigh(ushort) exact-source semantic candidate: full captured Csc source/reference set passed 65,536 independent C# input comparisons; mutations checked. A separate isolated renamed-method shape matched the same oracle domain. CandidateOnly/sourceRevision=NotEstablished; no canonical HWIR or original Csc consumption established.");

// U4 real-source semantic candidate: bind the byte-pair constructor from the
// same fresh Csc source/reference capture used above. This remains CandidateOnly.
SyntaxTree getValueTree = CSharpSyntaxTree.ParseText(getHighCapturedText,
    path: "emu8080.Core/Utils.cs");
MethodDeclarationSyntax FindGetValueDeclaration(SyntaxTree tree, string name = "GetValue") =>
    tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(method => method.Identifier.ValueText == name &&
            method.ParameterList.Parameters is [{ Type: var firstType }, { Type: var secondType }] &&
            firstType?.ToString() == "byte" && secondType?.ToString() == "byte" &&
            method.ReturnType.ToString() == "ushort");
MethodDeclarationSyntax getValueDeclaration = FindGetValueDeclaration(getValueTree);
string MutateGetValueMethod(string source, Func<string, string> mutate)
{
    SyntaxTree tree = CSharpSyntaxTree.ParseText(source, path: "emu8080.Core/Utils.cs");
    MethodDeclarationSyntax method = FindGetValueDeclaration(tree);
    string declaration = source.Substring(method.SpanStart, method.Span.Length);
    string changed = mutate(declaration);
    return source[..method.SpanStart] + changed + source[(method.SpanStart + method.Span.Length)..];
}
(PinnedRoslynCandidateInputs Inputs, HardwareBindingEntry Binding,
    PrototypeRoslynCandidateResult Candidate) BuildGetValueCandidate(
        string utilsText, string methodName, string suffix, bool isolated = false)
{
    byte[] utilsBytes = Encoding.UTF8.GetBytes(utilsText);
    string sourcePath = "emu8080.Core/Utils.cs" + suffix;
    List<(string Path, byte[] Bytes, string Sha256)> sourceRows = isolated
        ? [(sourcePath, utilsBytes, Sha(utilsBytes))]
        : getHighCapturedSources.Select(row => row.Path == "emu8080.Core/Utils.cs"
            ? (sourcePath, utilsBytes, Sha(utilsBytes)) : row).ToList();
    var inputs = new PinnedRoslynCandidateInputs(sourcePath,
        "CW_INT06_8080_GetValue_" + methodName, sourceRows, getHighCapturedReferences,
        getHighDefines, configuration: "ExplicitFilesOnly", languageVersion: "15.0",
        outputType: "Library");
    CSharpCompilation compilation = CompilePinned(inputs);
    string[] errors = compilation.GetDiagnostics()
        .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
        .Select(diagnostic => diagnostic.ToString()).ToArray();
    if (errors.Length != 0)
        throw new ArgumentException("Captured-source GetValue compilation errors: " +
            string.Join(" | ", errors.Take(12)));
    int exactMethodCount = compilation.GetTypeByMetadataName("emu8080.Core.Utils")?
        .GetMembers(methodName).OfType<IMethodSymbol>().Count(method =>
            method.Parameters.Length == 2 &&
            method.Parameters.All(parameter => parameter.Type.SpecialType == SpecialType.System_Byte) &&
            method.ReturnType.SpecialType == SpecialType.System_UInt16) ?? 0;
    if (exactMethodCount != 1)
        throw new ArgumentException($"Captured-source exact GetValue symbol count was {exactMethodCount} for {methodName}.");
    HardwareBindingSource source = inputs.DescribeSource(
        "urn:circuitweave:candidate-run:" + getHighRunId, "NotEstablished",
        "emu8080.Core.Utils", methodName, ["System.Byte", "System.Byte"], "System.UInt16");
    HardwareBindingEntry binding = new()
    {
        BindingId = "candidate-8080-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "8080-" + methodName,
            ModuleName = "candidate_8080_" + methodName.ToLowerInvariant(), ResultWidth = 16,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(",", source.ParameterTypes) + "):" + source.ReturnType;
    PrototypeRoslynCandidateResult result = new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(pins, selector), binding);
    return (inputs, binding, result);
}

var originalGetValue = BuildGetValueCandidate(getHighCapturedText, "GetValue", "");
HwDesign getValueCandidate = originalGetValue.Candidate.Extraction.CandidateDesign!;
Check(originalGetValue.Candidate.Status == "CandidateOnly" &&
      originalGetValue.Candidate.SourceRevision == "NotEstablished" &&
      originalGetValue.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      getValueCandidate is not null,
    "Prototype generic Roslyn refused exact captured GetValue(byte,byte): " +
    string.Join("; ", originalGetValue.Candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
Assembly getValueOracleAssembly = Assembly.Load(getHighOracleImage.ToArray());
Func<byte, byte, ushort> getValueOracle = getValueOracleAssembly.GetType("emu8080.Core.Utils")!
    .GetMethods().Single(method => method.Name == "GetValue" &&
        method.GetParameters() is [{ ParameterType: var first }, { ParameterType: var second }] &&
        first == typeof(byte) && second == typeof(byte) && method.ReturnType == typeof(ushort))
    .CreateDelegate<Func<byte, byte, ushort>>();
var renamedGetValueDecl = FindGetValueDeclaration(
    CSharpSyntaxTree.ParseText(getHighCapturedText)).ToFullString()
    .Replace("GetValue", "CombineBytes", StringComparison.Ordinal);
var renamedGetValue = BuildGetValueCandidate(
    "namespace emu8080.Core { public static class Utils {" + renamedGetValueDecl + "} }",
    "CombineBytes", ".renamed-synthetic.cs", isolated: true);
Check(renamedGetValue.Candidate.Status == "CandidateOnly" &&
      renamedGetValue.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      renamedGetValue.Candidate.Extraction.CandidateDesign is not null,
    "Generic GetValue-shaped lowering changed when the method name changed");
for (int upper = 0; upper <= byte.MaxValue; upper++)
for (int lower = 0; lower <= byte.MaxValue; lower++)
{
    byte hi = (byte)upper, lo = (byte)lower;
    ushort expected = getValueOracle(hi, lo);
    Check((ushort)Evaluate(getValueCandidate!, hi, lo) == expected,
        $"Captured GetValue candidate mismatch for hi=0x{hi:x2}, lo=0x{lo:x2}");
    Check((ushort)Evaluate(renamedGetValue.Candidate.Extraction.CandidateDesign!, hi, lo) == expected,
        $"Renamed GetValue-shaped candidate mismatch for hi=0x{hi:x2}, lo=0x{lo:x2}");
    vectors += 2;
}
var wrongGetValueShift = BuildGetValueCandidate(
    MutateGetValueMethod(getHighCapturedText,
        declaration => declaration.Replace("hi << 8", "hi << 7", StringComparison.Ordinal)),
    "GetValue", ".shift7.cs");
Check(wrongGetValueShift.Candidate.Status == "CandidateOnly" &&
      wrongGetValueShift.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      (ushort)Evaluate(wrongGetValueShift.Candidate.Extraction.CandidateDesign!, (byte)1, (byte)0) !=
      getValueOracle(1, 0),
    "GetValue shift-by-seven mutation was not detected by the independent oracle");
var wrongGetValueOr = BuildGetValueCandidate(
    MutateGetValueMethod(getHighCapturedText,
        declaration => declaration.Replace(" | lo", " & lo", StringComparison.Ordinal)),
    "GetValue", ".and.cs");
Check(wrongGetValueOr.Candidate.Status == "CandidateOnly" &&
      wrongGetValueOr.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      (ushort)Evaluate(wrongGetValueOr.Candidate.Extraction.CandidateDesign!, (byte)1, (byte)1) !=
      getValueOracle(1, 1),
    "GetValue OR-to-AND mutation was not detected by the independent oracle");
var narrowGetValue = BuildGetValueCandidate(
    MutateGetValueMethod(getHighCapturedText,
        declaration => declaration.Replace("(ushort)", "(byte)", StringComparison.Ordinal)),
    "GetValue", ".byte-cast.cs");
Check(narrowGetValue.Candidate.Status == "CandidateOnly" &&
      narrowGetValue.Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      (ushort)Evaluate(narrowGetValue.Candidate.Extraction.CandidateDesign!, (byte)1, (byte)0) !=
      getValueOracle(1, 0),
    "GetValue byte-width cast mutation was not detected by the independent oracle");
bool missingGetValueCastRefused = false;
string missingGetValueCastDiagnostic = "";
try
{
    _ = BuildGetValueCandidate(MutateGetValueMethod(getHighCapturedText,
        declaration => declaration.Replace("(ushort)", "", StringComparison.Ordinal)),
        "GetValue", ".no-cast.cs");
}
catch (ArgumentException exception)
{
    missingGetValueCastRefused = true;
    missingGetValueCastDiagnostic = exception.Message;
}
Check(missingGetValueCastRefused && missingGetValueCastDiagnostic.Contains("CS0266", StringComparison.Ordinal),
    "Removing the ushort cast must be rejected by the captured-source compiler with CS0266");
Console.WriteLine("8080 GetValue(byte,byte) exact-source semantic candidate: full captured Csc source/reference set passed 65,536 independent C# input pairs; shift/OR/cast-width mutations detected, missing cast rejected with CS0266. Separate isolated renamed-method shape matched the same oracle domain. CandidateOnly/sourceRevision=NotEstablished; canonical HWIR and original Csc consumption remain NotRun.");

// Exact-source CandidateOnly selector-width matrix for the bounded switch
// statement profile. These are explicit test source bytes, not 8080 project
// members; full finite domains and independent C# execution check signed and
// unsigned narrow selector interpretation without production name dispatch.
const string switchSelectorSource = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static sbyte Signed8(sbyte value)
            {
                switch (value)
                {
                    case -128: return 15;
                    case -1: return -16;
                    case 127: return 63;
                    default: return value;
                }
            }
            public static short Signed16(short value)
            {
                switch (value)
                {
                    case -32768: return 1;
                    case -1: return -2;
                    case 32767: return 3;
                    default: return value;
                }
            }
            public static char Character(char value)
            {
                switch (value)
                {
                    case '\0': return '\u0011';
                    case 'A': return '\u1234';
                    case '\uffff': return '\u5678';
                    default: return value;
                }
            }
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
byte[] switchSelectorSourceBytes = Encoding.UTF8.GetBytes(switchSelectorSource);
string switchSelectorSourceSha256 = Sha(switchSelectorSourceBytes);
const string switchSelectorRepository = "urn:circuitweave:candidate-source:switch-selector-matrix";
const string switchSelectorAssembly = "CW_INT06_U4_SwitchSelectorMatrix";
const string switchSelectorPath = "candidate/SwitchSelectors.cs";
(PinnedRoslynCandidateInputs Inputs, HardwareBindingEntry Binding,
    PrototypeRoslynCandidateResult Candidate) BuildSwitchSelectorCandidate(
        string sourceText, string methodName, string parameterType, string returnType,
        int width, string signedness, string suffix = "")
{
    byte[] bytes = Encoding.UTF8.GetBytes(sourceText);
    string sourcePath = switchSelectorPath + suffix;
    var inputs = new PinnedRoslynCandidateInputs(sourcePath,
        switchSelectorAssembly + "_" + methodName, [(sourcePath, bytes, Sha(bytes))],
        [("refs/corelib.dll", coreBytes, Sha(coreBytes))], languageVersion: "15.0",
        outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(
        switchSelectorRepository, "NotEstablished", "CandidateSwitches.ExactSource",
        methodName, [parameterType], returnType);
    HardwareBindingEntry binding = new()
    {
        BindingId = "candidate-switch-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "candidate-switch-" + methodName,
            ModuleName = "candidate_switch_" + methodName.ToLowerInvariant(), ResultWidth = width,
            Signedness = signedness, Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(",", source.ParameterTypes) + "):" + source.ReturnType;
    PrototypeRoslynCandidateResult candidate = new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(pins, selector), binding);
    Check(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
          candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
          candidate.Extraction.CandidateDesign is not null,
        $"Bounded switch selector {methodName} did not admit as CandidateOnly: " +
        string.Join("; ", candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    return (inputs, binding, candidate);
}
var switchSelectorCompilation = CSharpCompilation.Create(
    "CW_INT06_U4_SwitchSelector_IndependentOracle",
    [CSharpSyntaxTree.ParseText(switchSelectorSource,
        new CSharpParseOptions(LanguageVersion.CSharp15), switchSelectorPath, Encoding.UTF8)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true,
        checkOverflow: false));
using MemoryStream switchSelectorOracleImage = new();
Check(switchSelectorCompilation.Emit(switchSelectorOracleImage).Success,
    "Exact-source switch selector C# oracle compilation failed");
Type switchSelectorOracleType = Assembly.Load(switchSelectorOracleImage.ToArray())
    .GetType("CandidateSwitches.ExactSource")!;
Func<sbyte, sbyte> signed8SwitchOracle = switchSelectorOracleType.GetMethod("Signed8")!
    .CreateDelegate<Func<sbyte, sbyte>>();
Func<short, short> signed16SwitchOracle = switchSelectorOracleType.GetMethod("Signed16")!
    .CreateDelegate<Func<short, short>>();
Func<char, char> characterSwitchOracle = switchSelectorOracleType.GetMethod("Character")!
    .CreateDelegate<Func<char, char>>();
Func<ushort, ushort> unsigned16SwitchOracle = switchSelectorOracleType.GetMethod("Unsigned16")!
    .CreateDelegate<Func<ushort, ushort>>();
var signed8Switch = BuildSwitchSelectorCandidate(switchSelectorSource, "Signed8",
    "System.SByte", "System.SByte", 8, "signed");
var signed16Switch = BuildSwitchSelectorCandidate(switchSelectorSource, "Signed16",
    "System.Int16", "System.Int16", 16, "signed");
var characterSwitch = BuildSwitchSelectorCandidate(switchSelectorSource, "Character",
    "System.Char", "System.Char", 16, "unsigned");
var unsigned16Switch = BuildSwitchSelectorCandidate(switchSelectorSource, "Unsigned16",
    "System.UInt16", "System.UInt16", 16, "unsigned");
int switchSelectorVectors = 0;
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
{
    sbyte switchInput8 = (sbyte)value;
    sbyte actual = unchecked((sbyte)(byte)Evaluate(signed8Switch.Candidate.Extraction.CandidateDesign!, switchInput8));
    Check(actual == signed8SwitchOracle(switchInput8), $"sbyte switch-selector oracle mismatch at {switchInput8}");
    switchSelectorVectors++;
}
for (int value = short.MinValue; value <= short.MaxValue; value++)
{
    short switchInput16 = (short)value;
    short actual = unchecked((short)(ushort)Evaluate(signed16Switch.Candidate.Extraction.CandidateDesign!, switchInput16));
    Check(actual == signed16SwitchOracle(switchInput16), $"short switch-selector oracle mismatch at {switchInput16}");
    switchSelectorVectors++;
}
for (int value = char.MinValue; value <= char.MaxValue; value++)
{
    char switchInputChar = (char)value;
    char actual = (char)(ushort)Evaluate(characterSwitch.Candidate.Extraction.CandidateDesign!, switchInputChar);
    Check(actual == characterSwitchOracle(switchInputChar), $"char switch-selector oracle mismatch at U+{(int)switchInputChar:X4}");
    switchSelectorVectors++;
}
for (int value = ushort.MinValue; value <= ushort.MaxValue; value++)
{
    ushort switchInputU16 = (ushort)value;
    ushort actual = (ushort)Evaluate(unsigned16Switch.Candidate.Extraction.CandidateDesign!, switchInputU16);
    Check(actual == unsigned16SwitchOracle(switchInputU16), $"ushort switch-selector oracle mismatch at 0x{switchInputU16:x4}");
    switchSelectorVectors++;
}
string signed8PositiveLabelMutation = switchSelectorSource.Replace(
    """case -1: return -16;""", """case 1: return -16;""", StringComparison.Ordinal);
var signed8Mutant = BuildSwitchSelectorCandidate(signed8PositiveLabelMutation, "Signed8",
    "System.SByte", "System.SByte", 8, "signed", ".negative-label-to-positive.cs");
Check(unchecked((sbyte)(byte)Evaluate(signed8Mutant.Candidate.Extraction.CandidateDesign!, (sbyte)-1)) !=
      signed8SwitchOracle(-1),
    "sbyte negative-case to positive-case mutation was not detected by the independent oracle");
string characterNarrowLabelMutation = switchSelectorSource.Replace(
    """case '\uffff': return '\u5678';""",
    """case '\u00ff': return '\u5678';""",
    StringComparison.Ordinal);
Check(characterNarrowLabelMutation != switchSelectorSource,
    "char max-case width mutation fixture did not change the exact source text");
var characterNarrowMutant = BuildSwitchSelectorCandidate(characterNarrowLabelMutation, "Character",
    "System.Char", "System.Char", 16, "unsigned", ".char-case-narrowed.cs");
Check((char)(ushort)Evaluate(characterNarrowMutant.Candidate.Extraction.CandidateDesign!, char.MaxValue) !=
      characterSwitchOracle(char.MaxValue),
    "char U+FFFF-to-U+00FF case-label mutation was not detected by the independent oracle");
string unsigned16NarrowLabelMutation = switchSelectorSource.Replace(
    "case 0x8000: return unchecked((ushort)(value + 1));",
    "case 0x0080: return unchecked((ushort)(value + 1));", StringComparison.Ordinal);
Check(unsigned16NarrowLabelMutation != switchSelectorSource,
    "ushort high-bit case-label width mutation fixture did not change the exact source text");
var unsigned16NarrowLabelMutant = BuildSwitchSelectorCandidate(unsigned16NarrowLabelMutation,
    "Unsigned16", "System.UInt16", "System.UInt16", 16, "unsigned", ".u16-case-narrowed.cs");
Check((ushort)Evaluate(unsigned16NarrowLabelMutant.Candidate.Extraction.CandidateDesign!, (ushort)0x8000) !=
      unsigned16SwitchOracle(0x8000),
    "ushort 0x8000-to-0x0080 case-label mutation was not detected by the independent oracle");
string unsigned16ArmMutation = switchSelectorSource.Replace(
    "case 0xffff: return 0xabcd;", "case 0xffff: return 0xabcc;", StringComparison.Ordinal);
Check(unsigned16ArmMutation != switchSelectorSource,
    "ushort switch return-arm mutation fixture did not change the exact source text");
var unsigned16ArmMutant = BuildSwitchSelectorCandidate(unsigned16ArmMutation,
    "Unsigned16", "System.UInt16", "System.UInt16", 16, "unsigned", ".u16-return-arm-mutant.cs");
Check((ushort)Evaluate(unsigned16ArmMutant.Candidate.Extraction.CandidateDesign!, ushort.MaxValue) !=
      unsigned16SwitchOracle(ushort.MaxValue),
    "ushort switch return-arm mutation was not detected by the independent oracle");
const string unsigned16MissingDefaultMutation = """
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
Check(Refuses("Unsigned16", unsigned16MissingDefaultMutation,
        ["System.UInt16"], "System.UInt16", 16).CandidateDesign is null,
    "A ushort switch statement without a final default arm must refuse");
Console.WriteLine($"Bounded switch selector CandidateOnly matrix: sbyte, short, char, and ushort full domains passed {switchSelectorVectors} exact-source C# oracle vectors; signed -1, char/u16 case-width and u16 return-arm mutations detected; missing ushort default refused; source SHA-256={switchSelectorSourceSha256}; canonical HWIR=NotRun.");

const string switchAssignedSelectorSource = """
    namespace CandidateSwitches
    {
        public static class ExactSource
        {
            public static sbyte Signed8(sbyte selector)
            {
                sbyte selected;
                switch (selector)
                {
                    case -128: selected = -8; break;
                    case -1: selected = unchecked((sbyte)(selector + 1)); break;
                    case 0: selected = 4; break;
                    default: selected = unchecked((sbyte)(selector - 3)); break;
                }
                return unchecked((sbyte)(selected ^ 0x55));
            }
            public static short Signed16(short selector)
            {
                short selected;
                switch (selector)
                {
                    case -32768: selected = -8; break;
                    case -1: selected = unchecked((short)(selector + 1)); break;
                    case 0: selected = 4; break;
                    case 32767: selected = 7; break;
                    default: selected = unchecked((short)(selector - 19)); break;
                }
                return unchecked((short)(selected ^ 0x5555));
            }
            public static char Character(char selector)
            {
                char selected;
                switch (selector)
                {
                    case '\0': selected = '\u0011'; break;
                    case '\u00ff': selected = '\u1234'; break;
                    case '\u8000': selected = '\u4321'; break;
                    case '\uffff': selected = '\u5678'; break;
                    default: selected = unchecked((char)(selector + 13)); break;
                }
                return unchecked((char)(selected ^ 0x55aa));
            }
        }
    }
    """;
byte[] switchAssignedSelectorBytes = Encoding.UTF8.GetBytes(switchAssignedSelectorSource);
string switchAssignedSelectorSha256 = Sha(switchAssignedSelectorBytes);
var switchAssignedSelectorCompilation = CSharpCompilation.Create(
    "CW_INT06_U4_SwitchAssignedSelector_IndependentOracle",
    [CSharpSyntaxTree.ParseText(switchAssignedSelectorSource,
        new CSharpParseOptions(LanguageVersion.CSharp15), switchSelectorPath, Encoding.UTF8)],
    [MetadataReference.CreateFromImage(coreBytes)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true,
        checkOverflow: false));
using MemoryStream switchAssignedSelectorOracleImage = new();
Check(switchAssignedSelectorCompilation.Emit(switchAssignedSelectorOracleImage).Success,
    "Exact-source switch-assigned selector C# oracle compilation failed");
Type switchAssignedSelectorOracleType = Assembly.Load(switchAssignedSelectorOracleImage.ToArray())
    .GetType("CandidateSwitches.ExactSource")!;
Func<sbyte, sbyte> switchAssignedSigned8Oracle = switchAssignedSelectorOracleType
    .GetMethod("Signed8")!.CreateDelegate<Func<sbyte, sbyte>>();
Func<short, short> switchAssignedSigned16Oracle = switchAssignedSelectorOracleType
    .GetMethod("Signed16")!.CreateDelegate<Func<short, short>>();
Func<char, char> switchAssignedCharacterOracle = switchAssignedSelectorOracleType
    .GetMethod("Character")!.CreateDelegate<Func<char, char>>();
var switchAssignedSigned8 = BuildSwitchSelectorCandidate(switchAssignedSelectorSource,
    "Signed8", "System.SByte", "System.SByte", 8, "signed", ".assigned-merge.cs");
var switchAssignedSigned16 = BuildSwitchSelectorCandidate(switchAssignedSelectorSource,
    "Signed16", "System.Int16", "System.Int16", 16, "signed", ".assigned-merge.cs");
var switchAssignedCharacter = BuildSwitchSelectorCandidate(switchAssignedSelectorSource,
    "Character", "System.Char", "System.Char", 16, "unsigned", ".assigned-merge.cs");
FailClosedHardwareIrValidator switchAssignedSelectorValidator = new();
foreach (HwDesign selectorDesign in new[]
         {
             switchAssignedSigned8.Candidate.Extraction.CandidateDesign!,
             switchAssignedSigned16.Candidate.Extraction.CandidateDesign!,
             switchAssignedCharacter.Candidate.Extraction.CandidateDesign!
         })
{
    HwValidationResult strictSelectorValidation = switchAssignedSelectorValidator.Validate(selectorDesign);
    Check(!strictSelectorValidation.Accepted && strictSelectorValidation.Validated is null &&
          strictSelectorValidation.Diagnostics.Any(diagnostic => diagnostic.Code == "HWI0301"),
        "CandidateOnly switch selector must retain the strict pinned-source refusal.");
    HwPrototypeValidationResult selectorValidation =
        switchAssignedSelectorValidator.ValidatePrototypeCandidate(selectorDesign);
    Check(selectorValidation.Accepted && selectorValidation.Validated is not null,
        "Signed/char switch-assigned CandidateOnly design must pass prototype validation.");
    Check(selectorValidation.Validated!.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        "Signed/char switch-assigned candidate must retain its unestablished commit gap.");
    PrototypeCandidatePayloadV1 payload =
        PrototypeCandidatePayloadV1Codec.Create(selectorValidation.Validated);
    byte[] selectorPayload = PrototypeCandidatePayloadV1Codec.Serialize(payload);
    var selectorRoundTrip = PrototypeCandidatePayloadV1Codec.Deserialize(selectorPayload);
    Check(selectorRoundTrip.Artifact.Status == "CandidateOnly" &&
          selectorRoundTrip.Candidate.ProvenanceGaps.SequenceEqual(
              selectorValidation.Validated.ProvenanceGaps, StringComparer.Ordinal) &&
          selectorPayload.AsSpan().SequenceEqual(
              PrototypeCandidatePayloadV1Codec.Serialize(selectorRoundTrip.Artifact)),
        "Signed/char switch-assigned CandidateOnly payload must retain provenance and round-trip byte-exactly.");
}
int switchAssignedSelectorVectors = 0;
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
{
    sbyte selector = (sbyte)value;
    sbyte actual = unchecked((sbyte)(byte)Evaluate(
        switchAssignedSigned8.Candidate.Extraction.CandidateDesign!, selector));
    Check(actual == switchAssignedSigned8Oracle(selector),
        $"sbyte switch-assigned selector oracle mismatch at {selector}.");
    switchAssignedSelectorVectors++;
}
for (int value = short.MinValue; value <= short.MaxValue; value++)
{
    short selector = (short)value;
    short actual = unchecked((short)(ushort)Evaluate(
        switchAssignedSigned16.Candidate.Extraction.CandidateDesign!, selector));
    Check(actual == switchAssignedSigned16Oracle(selector),
        $"short switch-assigned selector oracle mismatch at {selector}.");
    switchAssignedSelectorVectors++;
}
for (int value = char.MinValue; value <= char.MaxValue; value++)
{
    char selector = (char)value;
    char actual = (char)(ushort)Evaluate(
        switchAssignedCharacter.Candidate.Extraction.CandidateDesign!, selector);
    Check(actual == switchAssignedCharacterOracle(selector),
        $"char switch-assigned selector oracle mismatch at U+{(int)selector:X4}.");
    switchAssignedSelectorVectors++;
}
HwDesign switchAssignedSigned8Mutant = switchAssignedSigned8.Candidate.Extraction.CandidateDesign! with
{
    Modules = switchAssignedSigned8.Candidate.Extraction.CandidateDesign!.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode { Opcode: "mux" } mux
            ? mux with { Operands = [mux.Operands[0], mux.Operands[2], mux.Operands[1]] }
            : node).ToArray()
    }).ToArray()
};
Check(Enumerable.Range(sbyte.MinValue, 256).Select(value => (sbyte)value).Any(selector =>
        unchecked((sbyte)(byte)Evaluate(switchAssignedSigned8Mutant, selector)) !=
        switchAssignedSigned8Oracle(selector)),
    "Independent exact-source C# oracle detects a signed switch-assigned mux-arm mutation.");
string switchAssignedCharacterMutation = switchAssignedSelectorSource.Replace(
    "case '\\uffff': selected = '\\u5678'; break;",
    "case '\\u00fe': selected = '\\u5678'; break;", StringComparison.Ordinal);
Check(switchAssignedCharacterMutation != switchAssignedSelectorSource,
    "char switch-assigned width mutation fixture did not change exact source text.");
var switchAssignedCharacterMutant = BuildSwitchSelectorCandidate(switchAssignedCharacterMutation,
    "Character", "System.Char", "System.Char", 16, "unsigned",
    ".assigned-merge-char-case-narrowed.cs");
Check((char)(ushort)Evaluate(switchAssignedCharacterMutant.Candidate.Extraction.CandidateDesign!, char.MaxValue) !=
      switchAssignedCharacterOracle(char.MaxValue),
    "char U+FFFF-to-U+00FE assignment-case mutation was not detected.");
Console.WriteLine($"Bounded switch-assigned selector CandidateOnly matrix: sbyte, short, and char full domains passed {switchAssignedSelectorVectors} exact-source C# oracle vectors; signed mux and char-width mutations detected; source SHA-256={switchAssignedSelectorSha256}; strict HWI0301 and CandidateOnly payload round-trip checked.");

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
foreach (bool a in new[] { false, true })
foreach (bool b in new[] { false, true })
foreach (bool c in new[] { false, true })
{
    BigInteger aa = a ? BigInteger.One : BigInteger.Zero;
    BigInteger bb = b ? BigInteger.One : BigInteger.Zero;
    BigInteger cc = c ? BigInteger.One : BigInteger.Zero;
    Check((Evaluate(extras["NestedBoolean"].CandidateDesign!, aa, bb, cc) != BigInteger.Zero) ==
          (bool)Golden("NestedBoolean", a, b, c), "Nested Boolean short-circuit expression mismatch");
    vectors++;
}
HwDesign nestedBooleanDesign = nestedBooleanCanonicalValidation.Validated!.Design;
HwOperationNode[] nestedBooleanOps = nestedBooleanDesign.Modules.Single().Nodes
    .OfType<HwOperationNode>().Where(operation => operation.Opcode is "and" or "or").ToArray();
Check(nestedBooleanOps.Length >= 4, "Nested Boolean fixture did not lower all expected logical operators");
foreach (HwOperationNode target in nestedBooleanOps)
{
    HwDesign mutant = nestedBooleanDesign with
    {
        Modules = nestedBooleanDesign.Modules.Select(module => module with
        {
            Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == target.Id
                ? operation with { Opcode = operation.Opcode == "and" ? "or" : "and" }
                : node).ToArray()
        }).ToArray()
    };
    bool counterexample = false;
    foreach (bool a in new[] { false, true })
    foreach (bool b in new[] { false, true })
    foreach (bool c in new[] { false, true })
    {
        bool expected = (bool)Golden("NestedBoolean", a, b, c);
        bool actual = Evaluate(mutant, a ? BigInteger.One : BigInteger.Zero,
            b ? BigInteger.One : BigInteger.Zero, c ? BigInteger.One : BigInteger.Zero) != BigInteger.Zero;
        counterexample |= actual != expected;
    }
    Check(counterexample, "Independent Boolean oracle missed a one-node and/or mutation: " + target.Id);
}
Console.WriteLine($"S1 nested Boolean: all {nestedBooleanOps.Length} one-node and/or mutations detected by the independent C# truth-table oracle.");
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
Refuses("NestedLogicalAndWithEffect", "namespace GoldenShape { public static class Words { " +
    "public static bool NestedLogicalAndWithEffect(bool a, bool b) => a && (MayThrow() || b); " +
    "private static bool MayThrow() { throw new System.Exception(); } } }",
    ["System.Boolean", "System.Boolean"], "System.Boolean", 1);
foreach (string body in new[]
{
    "public static int Calls; public static int Divisor; public static bool Dynamic(bool value) => value && (++Calls + (1 / Divisor) > 0);",
    "public static int Calls; public static int Divisor; public static bool OppositeAnd() => true && (++Calls + (1 / Divisor) > 0);",
    "public static int Calls; public static int Divisor; public static bool OppositeOr() => false || (++Calls + (1 / Divisor) > 0);"
})
{
    string source = "namespace GoldenShape { public static class Words { " + body + " } }";
    string method = body.Contains("Dynamic", StringComparison.Ordinal) ? "Dynamic" :
        body.Contains("OppositeAnd", StringComparison.Ordinal) ? "OppositeAnd" : "OppositeOr";
    string[] parameters = method == "Dynamic" ? ["System.Boolean"] : [];
    Check(Refuses(method, source, parameters, "System.Boolean", 1).CandidateDesign is null,
        $"Dynamic/opposite-constant effectful short-circuit form {method} must refuse.");
}
string overDepthBoolean = "namespace GoldenShape { public static class Words { " +
    "public static bool OverDepthBoolean(bool a) => a && (" + new string('!', 65) + "a); } }";
Check(Refuses("OverDepthBoolean", overDepthBoolean, ["System.Boolean"], "System.Boolean", 1)
        .CandidateDesign is null,
    "Boolean purity recursion must refuse a tree beyond the 64-node depth bound");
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
return 0;
