using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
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
            public static uint ShiftLeft32(uint value, int count) => value << count;
            public static int ShiftSigned32(int value, int count) =>
                SignedShiftHelper(value, count);
            private static int SignedShiftHelper(int value, int count) => value >> count;
            public static ulong ShiftUnsigned64(ulong value, int count) => value >> count;
            public static long ShiftSigned64(long value, int count) => value << count;
            public static int Not32(int value) => ~value;
            public static long Negate64(long value) => unchecked(-value);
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
    string selector = Selector(binding.Source.Member,
        binding.Source.ParameterTypes.ToArray(), binding.Source.ReturnType);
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
    ("ShiftUnsigned64", ["System.UInt64", "System.Int32"], "System.UInt64", 64, "unsigned"),
    ("ShiftSigned64", ["System.Int64", "System.Int32"], "System.Int64", 64, "signed"),
    ("Not32", ["System.Int32"], "System.Int32", 32, "signed"),
    ("Negate64", ["System.Int64"], "System.Int64", 64, "signed"),
    ("ConditionalZeroIfEqualZero", ["System.UInt64", "System.UInt64"], "System.UInt64", 64, "unsigned")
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
uint[] edges = [0u, 1u, 2u, 7u, 0x80000000u, 0xffffffffu, 0x7fffffffu, 0x5a5a5a5au];
int vectors = 0;
foreach (uint a in edges)
foreach (uint b in edges)
{
    Check((uint)Evaluate(addition.CandidateDesign!, a, b) ==
        (uint)Golden("AddWord", a, b), "Golden AddWord differential mismatch");
    Check((uint)Evaluate(subtraction.CandidateDesign!, a, b) ==
        (uint)Golden("SubWord", a, b), "Golden SubWord differential mismatch");
    vectors += 2;
}
foreach (uint x in edges)
{
    Check((ulong)Evaluate(signExtension.CandidateDesign!, x) ==
        (ulong)Golden("SignExtendWord", x), "Signed extension changed bit pattern");
    vectors++;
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
    long signed = unchecked((long)u);
    Check((ulong)Evaluate(extras["ShiftUnsigned64"].CandidateDesign!, u, count) ==
        (ulong)Golden("ShiftUnsigned64", u, count),
        "C# masked UInt64 logical right shift mismatch");
    Check((ulong)Evaluate(extras["ShiftSigned64"].CandidateDesign!, signed, count) ==
        unchecked((ulong)(long)Golden("ShiftSigned64", signed, count)),
        "C# masked Int64 left shift mismatch");
    vectors += 2;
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
foreach (var spec in extraSpecs)
{
    HardwareBindingEntry b = Binding(input, spec.Name, spec.Parameters,
        spec.ReturnType, spec.Width, spec.Sign);
    Check(extras[spec.Name].Admission.TypedBodyDigest ==
        Extract(input, b, pins).Admission.TypedBodyDigest,
        "Generic shift/unary canonical digest not stable: " + spec.Name);
}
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

// Negative semantics: reject checked negation, promoted/narrowing shifts and
// unsupported unsigned-right-shift operator (no qualified HWIR semantics).
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static int Run(int a) => checked(-a); } }",
    ["System.Int32"], "System.Int32", 32);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static long Run(short a, int b) => a << b; } }",
    ["System.Int16", "System.Int32"], "System.Int64", 64);
Refuses("Run", "namespace GoldenShape { public static class Words { " +
    "public static uint Run(uint a, int b) => a >>> b; } }",
    ["System.UInt32", "System.Int32"], "System.UInt32", 32);

// The caller buffer is never modified or consulted after capture.
Check(immutableDigest.SequenceEqual(SHA256.HashData(initial)), "Golden-shaped source bytes were written");
initial[0] ^= 1;
Check(Extract(input, add, pins).Admission.TypedBodyDigest == addition.Admission.TypedBodyDigest,
    "Mutable caller array changed frozen source behavior");
Console.WriteLine("CW-INT-06 test-only Golden-shaped IL differential: " + vectors +
    " vectors PASS; mutation detection PASS; refusal/replay PASS; no native/RTL qualification");
Console.WriteLine("CANDIDATE ADD HWIR SHA256=" + addition.Admission.TypedBodyDigest);
Console.WriteLine("CANDIDATE SUB HWIR SHA256=" + subtraction.Admission.TypedBodyDigest);
Console.WriteLine("CANDIDATE SEXT HWIR SHA256=" + signExtension.Admission.TypedBodyDigest);
foreach (var spec in extraSpecs)
    Console.WriteLine("CANDIDATE " + spec.Name + " HWIR SHA256=" +
        extras[spec.Name].Admission.TypedBodyDigest);
Console.WriteLine("SOURCE TEST BYTES SHA256=" + Convert.ToHexString(immutableDigest).ToLowerInvariant());
