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
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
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
        throw new InvalidOperationException("dotnet --version failed or returned an invalid SDK version: " + error);
    return output;
}

const string SourcePath = "candidate/BoundedPopCount16.cs";
const string Repository = "urn:circuitweave:candidate-source:bounded-popcount16";
const string TypeName = "CandidateBoundedPopCount16.Words";
const string AssemblyName = "CW_INT06_BoundedPopCount16";
const string Source = """
    namespace CandidateBoundedPopCount16
    {
        public static class Words
        {
            public static byte Loop0(byte seed, byte delta)
            {
                byte acc = seed;
                for (int i = 0; i < 0; i++) acc = unchecked((byte)(acc + delta + i));
                return acc;
            }

            public static byte Loop1(byte seed, byte delta)
            {
                byte acc = seed;
                for (int i = 0; i < 1; i++) acc = unchecked((byte)(acc + delta + i));
                return acc;
            }

            public static byte Loop16(byte seed, byte delta)
            {
                byte acc = seed;
                for (int i = 0; i < 16; i++) acc = unchecked((byte)(acc + delta + i));
                return acc;
            }

            public static byte PopCount8(byte value)
            {
                byte count = 0;
                for (int i = 0; i < 8; i++) count = unchecked((byte)(count + ((value >> i) & 1)));
                return count;
            }

            public static ushort PopCount16(ushort value)
            {
                ushort count = 0;
                for (int i = 0; i < 16; i++) count = unchecked((ushort)(count + ((value >> i) & 1)));
                return count;
            }

            public static ushort PopCount17U16(ushort value)
            {
                ushort count = 0;
                for (int i = 0; i < 17; i++) count = unchecked((ushort)(count + ((value >> i) & 1)));
                return count;
            }

            public static ushort PopCountRuntimeU16(int iterations, ushort value)
            {
                ushort count = 0;
                for (int i = 0; i < iterations; i++) count = unchecked((ushort)(count + ((value >> i) & 1)));
                return count;
            }

            public static ushort PopCountEffectfulU16(ushort value)
            {
                ushort count = 0;
                for (int i = 0; i < 16; i++) count = unchecked((ushort)(count + SideEffect((byte)((value >> i) & 1))));
                return count;
            }

            public static byte PopCount17(byte value)
            {
                byte count = 0;
                for (int i = 0; i < 17; i++) count = unchecked((byte)(count + ((value >> i) & 1)));
                return count;
            }

            public static byte PopCountRuntimeBound(int iterations, byte value)
            {
                byte count = 0;
                for (int i = 0; i < iterations; i++) count = unchecked((byte)(count + ((value >> i) & 1)));
                return count;
            }

            public static byte PopCountEffectful(byte value)
            {
                byte count = 0;
                for (int i = 0; i < 8; i++) count = unchecked((byte)(count + SideEffect((byte)((value >> i) & 1))));
                return count;
            }

            public static byte LoopPair0(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 0; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPair1(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 1; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPair16(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 16; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPairReturnExpression0(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 0; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state));
            }

            public static byte LoopPairReturnExpression1(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 1; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state));
            }

            public static byte LoopPairReturnExpression16(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 16; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state));
            }

            public static byte DescendingPairReturnExpression0(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state));
            }

            public static byte DescendingPairReturnExpression1(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 1; i > 0; i--) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state));
            }

            public static bool LoopBoolReturnExpression0(bool seed, bool carry)
            {
                bool acc = seed, state = carry;
                for (int i = 0; i < 0; i++) { acc = acc ^ state; state = state ^ acc; }
                return acc == state;
            }

            public static bool LoopBoolReturnExpression1(bool seed, bool carry)
            {
                bool acc = seed, state = carry;
                for (int i = 0; i < 1; i++) { acc = acc ^ state; state = state ^ acc; }
                return acc == state;
            }

            public static bool LoopBoolReturnExpression16(bool seed, bool carry)
            {
                bool acc = seed, state = carry;
                for (int i = 0; i < 16; i++) { acc = acc ^ state; state = state ^ acc; }
                return acc == state;
            }

            public static bool DescendingBoolReturnExpression0(bool seed, bool carry)
            {
                bool acc = seed, state = carry;
                for (int i = 0; i > 0; i--) { acc = acc ^ state; state = state ^ acc; }
                return acc == state;
            }

            public static bool DescendingBoolReturnExpression1(bool seed, bool carry)
            {
                bool acc = seed, state = carry;
                for (int i = 1; i > 0; i--) { acc = acc ^ state; state = state ^ acc; }
                return acc == state;
            }

            public static bool DescendingBoolReturnExpression16(bool seed, bool carry)
            {
                bool acc = seed, state = carry;
                for (int i = 16; i > 0; i--) { acc = acc ^ state; state = state ^ acc; }
                return acc == state;
            }

            public static byte LoopPairReturnExpressionParameter(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state + seed));
            }

            public static byte LoopPairReturnExpressionThirdLocal(byte seed, byte carry)
            {
                byte acc = seed, state = carry, spare = 1;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state + spare));
            }

            public static byte LoopPairReturnExpressionInduction(byte seed, byte carry)
            {
                byte acc = seed, state = carry, i = 0;
                for (int step = 0; step < 2; step++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc - state + i));
            }

            public static byte LoopPairReturnExpressionChecked(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return checked((byte)(acc + state));
            }

            public static byte LoopPairReturnExpressionFaulting(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc / state));
            }

            public static byte LoopPairReturnExpressionEffectful(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return unchecked((byte)(acc + SideEffect(state)));
            }

            public static byte LoopPair17(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 17; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPairRuntimeBound(int count, byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < count; i++) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPairWhile(byte seed, byte carry)
            {
                byte acc = seed, state = carry; int i = 0;
                while (i < 16) { acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); i++; }
                return acc;
            }

            public static byte LoopPairBreak(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 16; i++) { if (i == 2) break; acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPairThirdLocal(byte seed, byte carry)
            {
                byte acc = seed, state = carry, spare = 1;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); spare = unchecked((byte)(spare + i)); }
                return acc;
            }

            public static byte LoopPairWrongTarget(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); acc = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPairExtraStatement(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); acc = unchecked((byte)(acc + 1)); }
                return acc;
            }

            public static byte LoopPairChecked(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = checked((byte)(acc + state)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            private static byte pairEffectState;
            private static byte PairEffect(byte value) { pairEffectState++; return value; }
            public static byte LoopPairEffectful(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + PairEffect(state))); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte LoopPairFaulting(byte seed, byte carry)
            {
                byte acc = seed, state = carry;
                for (int i = 0; i < 2; i++) { acc = unchecked((byte)(acc + state / i)); state = unchecked((byte)(state ^ acc)); }
                return acc;
            }

            public static byte Loop17(byte seed, byte delta)
            {
                byte acc = seed;
                for (int i = 0; i < 17; i++) acc = unchecked((byte)(acc + delta + i));
                return acc;
            }

            public static byte LoopRuntimeBound(byte seed, byte delta, byte count)
            {
                byte acc = seed;
                for (int i = 0; i < count; i++) acc = unchecked((byte)(acc + delta + i));
                return acc;
            }

            public static byte LoopWhile(byte seed, byte delta)
            {
                byte acc = seed;
                int i = 0;
                while (i < 16) { acc = unchecked((byte)(acc + delta + i)); i++; }
                return acc;
            }

            public static byte LoopBreak(byte seed, byte delta)
            {
                byte acc = seed;
                for (int i = 0; i < 16; i++)
                {
                    if (i == 2) break;
                    acc = unchecked((byte)(acc + delta + i));
                }
                return acc;
            }

            private static byte state;
            private static byte SideEffect(byte value) { state++; return value; }

            public static byte LoopEffectful(byte seed, byte delta)
            {
                byte acc = seed;
                for (int i = 0; i < 16; i++) acc = unchecked((byte)(acc + SideEffect(delta) + i));
                return acc;
            }
        }
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
string sourceSha256 = Sha(sourceBytes);
string sdkVersion = DotnetSdkVersion();
var toolchain = new HwToolchainIdentity(sdkVersion, "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PinnedRoslynCandidateInputs Inputs(string sourceText = Source) => new(SourcePath, AssemblyName,
    [(SourcePath, Encoding.UTF8.GetBytes(sourceText), Sha(Encoding.UTF8.GetBytes(sourceText)))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
    languageVersion: "15.0", outputType: "Library");

PrototypeRoslynCandidateResult Extract(string method, string[] parameters)
    => ExtractFromSource(Source, method, parameters);

PrototypeRoslynCandidateResult ExtractFromSource(string sourceText, string method, string[] parameters)
    => ExtractTypedFromSource(sourceText, method, parameters, "System.Byte", 8, "unsigned");

PrototypeRoslynCandidateResult ExtractTyped(string method, string[] parameters, string returnType,
    int resultWidth, string signedness)
    => ExtractTypedFromSource(Source, method, parameters, returnType, resultWidth, signedness);

PrototypeRoslynCandidateResult ExtractTypedFromSource(string sourceText, string method, string[] parameters,
    string returnType, int resultWidth, string signedness)
{
    PinnedRoslynCandidateInputs inputs = Inputs(sourceText);
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        method, parameters, returnType);
    var binding = new HardwareBindingEntry
    {
        BindingId = "s2-static-loop-" + method.ToLowerInvariant(),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "bounded_static_loop",
            ModuleName = "bounded_static_loop_" + method.ToLowerInvariant(),
            ResultWidth = resultWidth, Signedness = signedness, Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + method + "(" + string.Join(',', parameters) + "):" + returnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

Func<byte, byte> CompileUnaryOracle(string methodName)
{
    string oracleSource = "namespace IndependentOracle { public static class PopCount { public static byte " + methodName +
        "(byte value) => unchecked((byte)System.Numerics.BitOperations.PopCount((uint)value)); } }";
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentUnaryOracle_BoundedLoop_" + methodName,
        [CSharpSyntaxTree.ParseText(oracleSource,
            new CSharpParseOptions(LanguageVersion.CSharp15), "oracle/PopCount.cs", Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent unary oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("IndependentOracle.PopCount")!;
    MethodInfo method = type.GetMethod(methodName, [typeof(byte)])
        ?? throw new InvalidOperationException("Exact unary oracle method was not found: " + methodName);
    return method.CreateDelegate<Func<byte, byte>>();
}

Func<ushort, ushort> CompileUShortUnaryOracle()
{
    string oracleSource = "namespace IndependentOracle { public static class UShortPopCountOracle { public static ushort PopCount16(ushort value) => (ushort)System.Numerics.BitOperations.PopCount((uint)value); } }";
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentUnaryOracle_BoundedPopCount16",
        [CSharpSyntaxTree.ParseText(oracleSource,
            new CSharpParseOptions(LanguageVersion.CSharp15), "oracle/PopCount16.cs", Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent ushort popcount oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("IndependentOracle.UShortPopCountOracle")!;
    MethodInfo method = type.GetMethod("PopCount16", [typeof(ushort)])
        ?? throw new InvalidOperationException("Exact ushort popcount oracle method was not found.");
    return method.CreateDelegate<Func<ushort, ushort>>();
}

Func<byte, byte, byte> CompileOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_BoundedLoop_" + methodName,
        [CSharpSyntaxTree.ParseText(Source,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent loop oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(byte), typeof(byte)])
        ?? throw new InvalidOperationException("Exact (byte, byte) oracle method was not found: " + methodName);
    return method.CreateDelegate<Func<byte, byte, byte>>();
}

Func<bool, bool, bool> CompileBoolOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentBoolOracle_BoundedLoop_" + methodName,
        [CSharpSyntaxTree.ParseText(Source,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent Boolean loop oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(bool), typeof(bool)])
        ?? throw new InvalidOperationException("Exact (bool, bool) oracle method was not found: " + methodName);
    return method.CreateDelegate<Func<bool, bool, bool>>();
}

BigInteger Evaluate(HwDesign design, byte seed, byte delta)
    => EvaluateBig(design, new BigInteger(seed), new BigInteger(delta));

BigInteger EvaluateBool(HwDesign design, bool seed, bool carry)
    => EvaluateBig(design, seed ? BigInteger.One : BigInteger.Zero, carry ? BigInteger.One : BigInteger.Zero);

BigInteger EvaluateBig(HwDesign design, BigInteger seed, BigInteger delta)
    => EvaluateDesign(design, seed, delta);

BigInteger EvaluateDesign(HwDesign design, params BigInteger[] inputs)
{
    HwModule module = design.Modules.Single();
    Dictionary<string, BigInteger> values = new(StringComparer.Ordinal);
    Dictionary<string, HwBitVectorType> valueTypes = new(StringComparer.Ordinal);
    HwPortContract[] ports = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    Require(ports.Length == inputs.Length, "Candidate input count differs from the evaluator arguments.");
    for (int i = 0; i < ports.Length; i++)
    {
        values.Add(ports[i].Name, inputs[i]);
        valueTypes.Add(ports[i].Name, ports[i].Type);
    }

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
                    "xor" => operands[0] ^ operands[1],
                    "and" => operands[0] & operands[1],
                    "or" => operands[0] | operands[1],
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "ne" => operands[0] != operands[1] ? BigInteger.One : BigInteger.Zero,
                    "not" => ~operands[0],
                    "sext" => SignExtend(operands[0], valueTypes[operation.Operands[0]].Width),
                    "ashr32_mask5" => SignExtend(operands[0], 32) >> (int)(operands[1] & 31),
                    "lshr32_mask5" => operands[0] >> (int)(operands[1] & 31),
                    "shl32_mask5" => operands[0] << (int)(operands[1] & 31),
                    "trunc" or "zext" or "bitcast" => operands[0],
                    _ => throw new InvalidOperationException("Unsupported bounded-loop HWIR opcode: " + operation.Opcode)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, value & mask);
                valueTypes.Add(operation.Id, operation.ResultType);
                break;
            }
        }
    }

    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[output.Value];
}

BigInteger SignExtend(BigInteger bits, int width)
{
    BigInteger signBit = BigInteger.One << (width - 1);
    BigInteger mask = (BigInteger.One << width) - BigInteger.One;
    bits &= mask;
    return (bits & signBit).IsZero ? bits : bits - (BigInteger.One << width);
}

PrototypeRoslynCandidateResult[] accepted = [Extract("Loop0", ["System.Byte", "System.Byte"]),
    Extract("Loop1", ["System.Byte", "System.Byte"]), Extract("Loop16", ["System.Byte", "System.Byte"])];
int oracleVectors = 0;
string[] methods = ["Loop0", "Loop1", "Loop16"];
FailClosedHardwareIrValidator validator = new();
for (int index = 0; index < accepted.Length; index++)
{
    PrototypeRoslynCandidateResult candidate = accepted[index];
    string methodName = methods[index];
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
        candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        candidate.Extraction.CandidateDesign is not null,
        methodName + " exact static-loop candidate refused: " + string.Join(" | ",
            candidate.Extraction.Admission.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));

    HwDesign design = candidate.Extraction.CandidateDesign!;
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" } &&
            validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        methodName + " candidate must pass fail-closed prototype validation and retain the commit gap.");
    HwPrototypeValidatedDesign validatedDesign = validation.Validated!;

    Func<byte, byte, byte> oracle = CompileOracle(methodName);
    for (int seed = byte.MinValue; seed <= byte.MaxValue; seed++)
    for (int delta = byte.MinValue; delta <= byte.MaxValue; delta++)
    {
        byte actual = (byte)Evaluate(design, (byte)seed, (byte)delta);
        byte expected = oracle((byte)seed, (byte)delta);
        Require(actual == expected,
            $"{methodName} independent C# oracle mismatch seed={seed}, delta={delta}: {actual} != {expected}.");
        oracleVectors++;
    }

    PrototypeCandidatePayloadV1 payload = PrototypeCandidatePayloadV1Codec.Create(validatedDesign);
    byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(payload);
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes);
    Require(payloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.CandidateDesignDigest == validatedDesign.CandidateDesignDigest,
        methodName + " CandidateOnly payload must round-trip byte-exactly.");

    HwValidationResult strict = validator.Validate(design);
    Require(!strict.Accepted && strict.Validated is null,
        methodName + " with NotEstablished source revision must not enter strict validation.");
}

HwDesign loop16Design = accepted[2].Extraction.CandidateDesign!;
HwModule loop16Module = loop16Design.Modules.Single();
string[] accumulatorVersions = loop16Module.Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "trunc" && node.ResultType.Width == 8).Select(node => node.Id).ToArray();
Require(accumulatorVersions.Length == 16, "Loop16 must emit exactly 16 byte accumulator versions.");
HwDesign offByOneMutant = loop16Design with
{
    Modules = loop16Design.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOutputDriveNode output && output.OutputPort == "result"
            ? output with { Value = accumulatorVersions[^2] }
            : node).ToArray()
    }).ToArray()
};
HwDesign wrongStepMutant = loop16Design with
{
    Modules = loop16Design.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant && constant.Type.Width == 32 &&
            Convert.ToUInt32(constant.BitPattern, 2) == 2
                ? constant with { BitPattern = Convert.ToString(3, 2).PadLeft(constant.Type.Width, '0') }
                : node).ToArray()
    }).ToArray()
};
HwDesign wrongInitialMutant = loop16Design with
{
    Modules = loop16Design.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwConstantNode constant && constant.Type.Width == 32 &&
            Convert.ToUInt32(constant.BitPattern, 2) == 0
                ? constant with { BitPattern = Convert.ToString(1, 2).PadLeft(constant.Type.Width, '0') }
                : node).ToArray()
    }).ToArray()
};
Func<byte, byte, byte> loop16Oracle = CompileOracle("Loop16");
bool Detects(HwDesign mutant) => Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256)
    .Any(delta => (byte)Evaluate(mutant, (byte)seed, (byte)delta) != loop16Oracle((byte)seed, (byte)delta)));
Require(Detects(offByOneMutant), "Independent oracle did not detect the one-iteration-short HWIR mutation.");
Require(Detects(wrongStepMutant), "Independent oracle did not detect the induction-step HWIR mutation.");
Require(Detects(wrongInitialMutant), "Independent oracle did not detect the induction-initial-value HWIR mutation.");

PrototypeRoslynCandidateResult[] pairAccepted = [Extract("LoopPair0", ["System.Byte", "System.Byte"]),
    Extract("LoopPair1", ["System.Byte", "System.Byte"]), Extract("LoopPair16", ["System.Byte", "System.Byte"])];
string[] pairMethods = ["LoopPair0", "LoopPair1", "LoopPair16"];
foreach (int index in Enumerable.Range(0, pairAccepted.Length))
{
    PrototypeRoslynCandidateResult candidate = pairAccepted[index];
    string methodName = pairMethods[index];
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
        candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted && candidate.Extraction.CandidateDesign is not null,
        methodName + " exact two-local recurrence candidate refused: " + string.Join(" | ",
            candidate.Extraction.Admission.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
    HwDesign design = candidate.Extraction.CandidateDesign!;
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" } &&
            validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        methodName + " recurrence must pass CandidateOnly validation with the commit provenance gap.");
    Func<byte, byte, byte> oracle = CompileOracle(methodName);
    for (int seed = 0; seed <= byte.MaxValue; seed++)
    for (int carry = 0; carry <= byte.MaxValue; carry++)
    {
        byte actual = (byte)Evaluate(design, (byte)seed, (byte)carry);
        byte expected = oracle((byte)seed, (byte)carry);
        Require(actual == expected, $"{methodName} independent C# oracle mismatch seed={seed}, carry={carry}: {actual} != {expected}.");
        oracleVectors++;
    }
    PrototypeCandidatePayloadV1 payload = PrototypeCandidatePayloadV1Codec.Create(validation.Validated!);
    byte[] bytes = PrototypeCandidatePayloadV1Codec.Serialize(payload);
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(bytes);
    Require(bytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.CandidateDesignDigest == validation.Validated!.CandidateDesignDigest,
        methodName + " CandidateOnly payload must round-trip byte-exactly.");
    Require(!validator.Validate(design).Accepted,
        methodName + " sourceRevision NotEstablished must remain ineligible for strict HWIR validation.");
}

HwDesign pair16Design = pairAccepted[2].Extraction.CandidateDesign!;
HwOperationNode[] pairAdds = pair16Design.Modules.Single().Nodes.OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode[] pairXors = pair16Design.Modules.Single().Nodes.OfType<HwOperationNode>().Where(node => node.Opcode == "xor").ToArray();
Require(pairXors.Length == 16 && pairAdds.Length >= 16, "LoopPair16 must retain two ordered updates per iteration.");
HwDesign pairFirstMutation = pair16Design with { Modules = pair16Design.Modules.Select(module => module with
{
    Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == pairAdds[^1].Id
        ? operation with { Opcode = "sub" } : node).ToArray()
}).ToArray() };
HwDesign pairSecondMutation = pair16Design with { Modules = pair16Design.Modules.Select(module => module with
{
    Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == pairXors[^2].Id
        ? operation with { Opcode = "or" } : node).ToArray()
}).ToArray() };
Func<byte, byte, byte> pairOracle = CompileOracle("LoopPair16");
bool PairMutationDetected(HwDesign mutant) => Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256)
    .Any(carry => (byte)Evaluate(mutant, (byte)seed, (byte)carry) != pairOracle((byte)seed, (byte)carry)));
Require(PairMutationDetected(pairFirstMutation), "Independent oracle did not detect first recurrence mutation.");
Require(PairMutationDetected(pairSecondMutation), "Independent oracle did not detect second recurrence mutation.");

string pairReordered = Source.Replace(
    "acc = unchecked((byte)(acc + state + i)); state = unchecked((byte)(state ^ acc));",
    "state = unchecked((byte)(state ^ acc)); acc = unchecked((byte)(acc + state + i));", StringComparison.Ordinal);
Require(pairReordered != Source, "Pair assignment-order mutation fixture was not applied.");
PrototypeRoslynCandidateResult reordered = ExtractFromSource(pairReordered, "LoopPair16", ["System.Byte", "System.Byte"]);
Require(reordered.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused && reordered.Extraction.CandidateDesign is null,
    "Reordered recurrence updates must be refused.");

foreach ((string method, string[] parameters) in new[]
{
    ("Loop17", new[] { "System.Byte", "System.Byte" }),
    ("LoopRuntimeBound", new[] { "System.Byte", "System.Byte", "System.Byte" }),
    ("LoopWhile", new[] { "System.Byte", "System.Byte" }),
    ("LoopBreak", new[] { "System.Byte", "System.Byte" }),
    ("LoopEffectful", new[] { "System.Byte", "System.Byte" })
    , ("LoopPair17", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairRuntimeBound", new[] { "System.Int32", "System.Byte", "System.Byte" })
    , ("LoopPairWhile", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairBreak", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairThirdLocal", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairWrongTarget", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairExtraStatement", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairChecked", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairFaulting", new[] { "System.Byte", "System.Byte" })
    , ("LoopPairEffectful", new[] { "System.Byte", "System.Byte" })
})
{
    PrototypeRoslynCandidateResult refused = Extract(method, parameters);
    Require(refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            refused.Extraction.CandidateDesign is null,
        "Unsupported loop form was admitted: " + method);
}

string[] bytePostExpressionMethods =
[
    "LoopPairReturnExpression0", "LoopPairReturnExpression1",
    "DescendingPairReturnExpression0", "DescendingPairReturnExpression1"
];
int postExpressionByteVectors = 0;
PrototypeRoslynCandidateResult[] bytePostExpressionCandidates = new PrototypeRoslynCandidateResult[bytePostExpressionMethods.Length];
for (int index = 0; index < bytePostExpressionMethods.Length; index++)
{
    string methodName = bytePostExpressionMethods[index];
    PrototypeRoslynCandidateResult candidate = Extract(methodName, ["System.Byte", "System.Byte"]);
    bytePostExpressionCandidates[index] = candidate;
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        methodName + " exact post-loop expression candidate refused: " + string.Join(" | ",
            candidate.Extraction.Admission.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
    HwDesign design = candidate.Extraction.CandidateDesign!;
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" } &&
            validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        methodName + " must pass CandidateOnly prototype validation and retain the commit gap.");
    Func<byte, byte, byte> oracle = CompileOracle(methodName);
    for (int seed = byte.MinValue; seed <= byte.MaxValue; seed++)
    for (int carry = byte.MinValue; carry <= byte.MaxValue; carry++)
    {
        byte actual = (byte)Evaluate(design, (byte)seed, (byte)carry);
        byte expected = oracle((byte)seed, (byte)carry);
        Require(actual == expected,
            $"{methodName} post-loop expression mismatch seed={seed}, carry={carry}: {actual} != {expected}.");
        postExpressionByteVectors++;
    }
    PrototypeCandidatePayloadV1 payload = PrototypeCandidatePayloadV1Codec.Create(validation.Validated!);
    byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(payload);
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes);
    Require(payloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.CandidateDesignDigest == validation.Validated!.CandidateDesignDigest,
        methodName + " CandidateOnly payload must round-trip byte-exactly.");
    Require(!validator.Validate(design).Accepted,
        methodName + " with sourceRevision NotEstablished must remain ineligible for strict HWIR validation.");
}

HwDesign byteExpressionDesign = bytePostExpressionCandidates[1].Extraction.CandidateDesign!;
HwOperationNode subtraction = byteExpressionDesign.Modules.Single().Nodes.OfType<HwOperationNode>()
    .Single(operation => operation.Opcode == "sub");
HwDesign swappedPostExpression = byteExpressionDesign with
{
    Modules = byteExpressionDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == subtraction.Id
            ? operation with { Operands = [operation.Operands[1], operation.Operands[0]] }
            : node).ToArray()
    }).ToArray()
};
Func<byte, byte, byte> byteExpressionOracle = CompileOracle("LoopPairReturnExpression1");
bool DetectsByteExpressionMutation(HwDesign mutant) => Enumerable.Range(0, 256).Any(seed => Enumerable.Range(0, 256)
    .Any(carry => (byte)Evaluate(mutant, (byte)seed, (byte)carry) != byteExpressionOracle((byte)seed, (byte)carry)));
Require(DetectsByteExpressionMutation(swappedPostExpression),
    "Independent oracle did not detect the post-loop byte subtraction operand-order mutation.");

string[] boolPostExpressionMethods =
[
    "LoopBoolReturnExpression0", "LoopBoolReturnExpression1", "LoopBoolReturnExpression16",
    "DescendingBoolReturnExpression0", "DescendingBoolReturnExpression1", "DescendingBoolReturnExpression16"
];
int postExpressionBooleanVectors = 0;
PrototypeRoslynCandidateResult[] boolPostExpressionCandidates = new PrototypeRoslynCandidateResult[boolPostExpressionMethods.Length];
for (int index = 0; index < boolPostExpressionMethods.Length; index++)
{
    string methodName = boolPostExpressionMethods[index];
    PrototypeRoslynCandidateResult candidate = ExtractTyped(methodName,
        ["System.Boolean", "System.Boolean"], "System.Boolean", 1, "unsigned");
    boolPostExpressionCandidates[index] = candidate;
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        methodName + " exact Boolean post-loop expression candidate refused: " + string.Join(" | ",
            candidate.Extraction.Admission.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
    HwDesign design = candidate.Extraction.CandidateDesign!;
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" } &&
            validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        methodName + " must pass CandidateOnly prototype validation and retain the commit gap.");
    Func<bool, bool, bool> oracle = CompileBoolOracle(methodName);
    for (int seed = 0; seed <= 1; seed++)
    for (int carry = 0; carry <= 1; carry++)
    {
        bool actual = !EvaluateBool(design, seed != 0, carry != 0).IsZero;
        bool expected = oracle(seed != 0, carry != 0);
        Require(actual == expected,
            $"{methodName} Boolean post-loop expression mismatch seed={seed}, carry={carry}: {actual} != {expected}.");
        postExpressionBooleanVectors++;
    }
    PrototypeCandidatePayloadV1 payload = PrototypeCandidatePayloadV1Codec.Create(validation.Validated!);
    byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(payload);
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes);
    Require(payloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.CandidateDesignDigest == validation.Validated!.CandidateDesignDigest,
        methodName + " CandidateOnly payload must round-trip byte-exactly.");
    Require(!validator.Validate(design).Accepted,
        methodName + " with sourceRevision NotEstablished must remain ineligible for strict HWIR validation.");
}

HwDesign boolExpressionDesign = boolPostExpressionCandidates[1].Extraction.CandidateDesign!;
HwOperationNode equality = boolExpressionDesign.Modules.Single().Nodes.OfType<HwOperationNode>()
    .Single(operation => operation.Opcode == "eq");
HwDesign wrongBooleanComparison = boolExpressionDesign with
{
    Modules = boolExpressionDesign.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == equality.Id
            ? operation with { Opcode = "ne" }
            : node).ToArray()
    }).ToArray()
};
Func<bool, bool, bool> boolExpressionOracle = CompileBoolOracle("LoopBoolReturnExpression1");
bool DetectsBooleanExpressionMutation(HwDesign mutant) => new[] { false, true }.Any(seed => new[] { false, true }
    .Any(carry => (!EvaluateBool(mutant, seed, carry).IsZero) != boolExpressionOracle(seed, carry)));
Require(DetectsBooleanExpressionMutation(wrongBooleanComparison),
    "Independent oracle did not detect the post-loop Boolean comparison mutation.");

foreach (string methodName in new[]
{
    "LoopPairReturnExpressionParameter", "LoopPairReturnExpressionThirdLocal",
    "LoopPairReturnExpressionInduction", "LoopPairReturnExpressionChecked",
    "LoopPairReturnExpressionFaulting", "LoopPairReturnExpressionEffectful"
})
{
    PrototypeRoslynCandidateResult refused = Extract(methodName, ["System.Byte", "System.Byte"]);
    Require(refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            refused.Extraction.CandidateDesign is null,
        "Unsupported post-loop expression form was admitted: " + methodName);
}
PrototypeRoslynCandidateResult oversizedByteExpression = Extract("LoopPairReturnExpression16",
    ["System.Byte", "System.Byte"]);
Require(oversizedByteExpression.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        oversizedByteExpression.Extraction.CandidateDesign is null &&
        oversizedByteExpression.Extraction.Admission.Diagnostics.Any(diagnostic => diagnostic.Code == "HWR0610"),
    "The byte N=16 post-loop expression must refuse at the established 256-node hardware limit (HWR0610).");

PrototypeRoslynCandidateResult popCountCandidate = ExtractTyped("PopCount8", ["System.Byte"],
    "System.Byte", 8, "unsigned");
Require(popCountCandidate.Status == "CandidateOnly" && popCountCandidate.SourceRevision == "NotEstablished" &&
        popCountCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        popCountCandidate.Extraction.CandidateDesign is not null,
    "The exact eight-iteration byte popcount candidate refused: " + string.Join(" | ",
        popCountCandidate.Extraction.Admission.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
HwDesign popCountDesign = popCountCandidate.Extraction.CandidateDesign!;
HwPrototypeValidationResult popCountValidation = validator.ValidatePrototypeCandidate(popCountDesign);
Require(popCountValidation.Accepted && popCountValidation.Validated is { Status: "CandidateOnly" } &&
        popCountValidation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
    "The popcount candidate must pass Prototype validation while retaining its commit gap.");
HwModule popCountModule = popCountDesign.Modules.Single();
HwPortContract[] popCountInputs = popCountModule.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
HwPortContract popCountOutput = popCountModule.Ports.Single(port => port.Direction == HwPortDirection.Output);
Require(popCountInputs.Length == 1 && popCountInputs[0].Type.Width == 8 &&
        popCountInputs[0].Type.Signedness == HwSignedness.Unsigned && popCountOutput.Type.Width == 8 &&
        popCountOutput.Type.Signedness == HwSignedness.Unsigned,
    "PopCount8 must preserve the declared unsigned u8 -> u8 interface.");
HwOperationNode[] popCountOperations = popCountModule.Nodes.OfType<HwOperationNode>().ToArray();
Require(popCountOperations.Count(operation => operation.Opcode is "ashr32_mask5" or "lshr32_mask5") == 8 &&
        popCountOperations.Count(operation => operation.Opcode == "and") == 8 &&
        popCountOperations.Count(operation => operation.Opcode == "trunc" && operation.ResultType.Width == 8) == 9,
    "PopCount8 must expose eight i32 shift/mask/truncate recurrence steps: " + string.Join(", ",
        popCountOperations.GroupBy(operation => operation.Opcode).Select(group => group.Key + "=" + group.Count())));
Func<byte, byte> popCountOracle = CompileUnaryOracle("PopCount8");
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte actual = (byte)EvaluateDesign(popCountDesign, new BigInteger(value));
    byte expected = popCountOracle((byte)value);
    Require(actual == expected,
        $"PopCount8 independent oracle mismatch value=0x{value:X2}: {actual} != {expected}.");
}
Require(Enumerable.Range(0, 8).All(bit => popCountOracle((byte)(1 << bit)) == 1) &&
        popCountOracle(byte.MinValue) == 0 && popCountOracle(byte.MaxValue) == 8,
    "The independent popcount oracle did not cover zero, all-ones, and every one-hot byte basis vector.");
PrototypeCandidatePayloadV1 popCountPayload = PrototypeCandidatePayloadV1Codec.Create(popCountValidation.Validated!);
byte[] popCountPayloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(popCountPayload);
var decodedPopCountPayload = PrototypeCandidatePayloadV1Codec.Deserialize(popCountPayloadBytes);
Require(popCountPayloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decodedPopCountPayload.Artifact)) &&
        decodedPopCountPayload.Candidate.CandidateDesignDigest == popCountValidation.Validated!.CandidateDesignDigest &&
        !validator.Validate(popCountDesign).Accepted,
    "PopCount8 must retain CandidateOnly payload byte-roundtrip and strict canonical refusal.");

bool DetectsPopCountSourceMutation(string from, string to)
{
    string mutatedSource = Source.Replace(from, to, StringComparison.Ordinal);
    Require(mutatedSource != Source, "Popcount source mutation token was not found: " + from);
    PrototypeRoslynCandidateResult mutatedCandidate = ExtractTypedFromSource(mutatedSource, "PopCount8",
        ["System.Byte"], "System.Byte", 8, "unsigned");
    Require(mutatedCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            mutatedCandidate.Extraction.CandidateDesign is not null,
        "A bounded popcount semantic mutation should remain lowerable for oracle comparison.");
    HwDesign mutatedDesign = mutatedCandidate.Extraction.CandidateDesign!;
    return Enumerable.Range(byte.MinValue, byte.MaxValue + 1).Any(value =>
        (byte)EvaluateDesign(mutatedDesign, new BigInteger(value)) != popCountOracle((byte)value));
}
Require(DetectsPopCountSourceMutation("value >> i", "value << i"),
    "Independent popcount oracle did not detect the wrong shift-direction mutation.");
Require(DetectsPopCountSourceMutation("& 1", "& 3"),
    "Independent popcount oracle did not detect the wrong mask mutation.");
Require(DetectsPopCountSourceMutation("i < 8", "i < 7"),
    "Independent popcount oracle did not detect the off-by-one loop-bound mutation.");

foreach ((string method, string[] parameters) in new[]
{
    ("PopCount17", new[] { "System.Byte" }),
    ("PopCountRuntimeBound", new[] { "System.Int32", "System.Byte" }),
    ("PopCountEffectful", new[] { "System.Byte" })
})
{
    PrototypeRoslynCandidateResult refused = ExtractTyped(method, parameters, "System.Byte", 8, "unsigned");
    Require(refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            refused.Extraction.CandidateDesign is null,
        "Unsupported popcount loop form was admitted: " + method);
}

PrototypeRoslynCandidateResult popCount16Candidate = ExtractTyped("PopCount16", ["System.UInt16"],
    "System.UInt16", 16, "unsigned");
Require(popCount16Candidate.Status == "CandidateOnly" &&
        popCount16Candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        popCount16Candidate.Extraction.CandidateDesign is not null,
    "The exact 16-iteration ushort popcount candidate refused: " + string.Join(" | ",
        popCount16Candidate.Extraction.Admission.Diagnostics.Select(diagnostic => diagnostic.Code + ":" + diagnostic.Message)));
HwDesign popCount16Design = popCount16Candidate.Extraction.CandidateDesign!;
HwPrototypeValidationResult popCount16Validation = validator.ValidatePrototypeCandidate(popCount16Design);
Require(popCount16Validation.Accepted && popCount16Validation.Validated is { Status: "CandidateOnly" } &&
        popCount16Validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
    "The u16 popcount candidate must retain its CandidateOnly provenance gap.");
HwModule popCount16Module = popCount16Design.Modules.Single();
HwPortContract[] popCount16Inputs = popCount16Module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
HwPortContract popCount16Output = popCount16Module.Ports.Single(port => port.Direction == HwPortDirection.Output);
Require(popCount16Inputs.Length == 1 && popCount16Inputs[0].Type.Width == 16 &&
        popCount16Inputs[0].Type.Signedness == HwSignedness.Unsigned && popCount16Output.Type.Width == 16 &&
        popCount16Output.Type.Signedness == HwSignedness.Unsigned,
    "PopCount16 must preserve the declared unsigned u16 -> u16 interface.");
HwOperationNode[] popCount16Operations = popCount16Module.Nodes.OfType<HwOperationNode>().ToArray();
Require(popCount16Operations.Count(operation => operation.Opcode is "ashr32_mask5" or "lshr32_mask5") == 16 &&
        popCount16Operations.Count(operation => operation.Opcode == "and") == 16 &&
        popCount16Operations.Count(operation => operation.Opcode == "trunc" && operation.ResultType.Width == 16) == 17,
    "PopCount16 must expose sixteen promoted i32 shift/mask/truncate recurrence steps: " + string.Join(", ",
        popCount16Operations.GroupBy(operation => operation.Opcode).Select(group => group.Key + "=" + group.Count())));
Func<ushort, ushort> popCount16Oracle = CompileUShortUnaryOracle();
for (int value = ushort.MinValue; value <= ushort.MaxValue; value++)
{
    ushort input = (ushort)value;
    ushort actual = (ushort)EvaluateDesign(popCount16Design, new BigInteger(input));
    ushort expected = popCount16Oracle(input);
    Require(actual == expected,
        $"PopCount16 independent oracle mismatch value=0x{value:X4}: {actual} != {expected}.");
}
Require(Enumerable.Range(0, 16).All(bit => popCount16Oracle((ushort)(1 << bit)) == 1) &&
        popCount16Oracle(ushort.MinValue) == 0 && popCount16Oracle(ushort.MaxValue) == 16,
    "The independent u16 popcount oracle missed zero, all-ones, or a one-hot basis input.");
PrototypeCandidatePayloadV1 popCount16Payload = PrototypeCandidatePayloadV1Codec.Create(popCount16Validation.Validated!);
byte[] popCount16PayloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(popCount16Payload);
var decodedPopCount16Payload = PrototypeCandidatePayloadV1Codec.Deserialize(popCount16PayloadBytes);
Require(popCount16PayloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decodedPopCount16Payload.Artifact)) &&
        decodedPopCount16Payload.Candidate.CandidateDesignDigest == popCount16Validation.Validated!.CandidateDesignDigest &&
        !validator.Validate(popCount16Design).Accepted,
    "PopCount16 must round-trip CandidateOnly payload bytes while strict canonical validation refuses.");

bool DetectsPopCount16Mutation(string from, string to)
{
    string mutatedSource = Source.Replace(from, to, StringComparison.Ordinal);
    Require(mutatedSource != Source, "The u16 popcount mutation anchor was absent: " + from);
    PrototypeRoslynCandidateResult mutatedCandidate = ExtractTypedFromSource(mutatedSource, "PopCount16",
        ["System.UInt16"], "System.UInt16", 16, "unsigned");
    Require(mutatedCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            mutatedCandidate.Extraction.CandidateDesign is not null,
        "A semantic u16 popcount mutation should remain lowerable for oracle comparison.");
    HwDesign mutant = mutatedCandidate.Extraction.CandidateDesign!;
    return Enumerable.Range(ushort.MinValue, ushort.MaxValue + 1).Any(value =>
        (ushort)EvaluateDesign(mutant, new BigInteger((ushort)value)) != popCount16Oracle((ushort)value));
}
Require(DetectsPopCount16Mutation("value >> i", "value << i"),
    "The u16 oracle did not detect a shift-direction mutation.");
Require(DetectsPopCount16Mutation("& 1", "& 3"),
    "The u16 oracle did not detect a mask mutation.");
Require(DetectsPopCount16Mutation("i < 16; i++) count = unchecked((ushort)",
        "i < 15; i++) count = unchecked((ushort)"),
    "The u16 oracle did not detect an off-by-one loop-bound mutation.");
foreach (string method in new[] { "PopCount17U16", "PopCountRuntimeU16", "PopCountEffectfulU16" })
{
    string[] parameters = method == "PopCountRuntimeU16" ? ["System.Int32", "System.UInt16"] : ["System.UInt16"];
    PrototypeRoslynCandidateResult refused = ExtractTyped(method, parameters, "System.UInt16", 16, "unsigned");
    Require(refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            refused.Extraction.CandidateDesign is null,
        "Unsupported u16 popcount loop form was admitted: " + method);
}

Console.WriteLine($"PASS S2 static scalar and two-local recurrence loops: {oracleVectors} independent C# vectors over literal bounds 0/1/16; scalar init/step/off-by-one and recurrence/order mutations covered; N=17/runtime/while/break/third-local/wrong-target/extra/checked/faulting/effectful forms refused; CandidateOnly validation and payload byte-roundtrip PASS; sourceRevision=NotEstablished; strict canonical HWIR/RTL=NotRun.");
Console.WriteLine("PASS S2 bounded byte popcount: 256 independent BitOperations.PopCount oracle values; zero/all-ones/one-hot basis covered; wrong shift, mask and loop-bound mutations detected; N=17/runtime-bound/effectful loops refused; unsigned u8/wrap/no-state or temporal effects; CandidateOnly only; canonical HWIR/RTL=NotRun.");
Console.WriteLine("PASS S2 bounded ushort popcount: 65,536 independent BitOperations.PopCount oracle values; zero/all-ones/all 16 one-hot inputs; shift, mask and off-by-one mutations detected; N=17/runtime-bound/effectful-update forms refused; unsigned u16, CandidateOnly only; canonical HWIR/RTL=NotRun.");
Console.WriteLine($"SDK={sdkVersion}; SOURCE_SHA256={sourceSha256}; exact source bytes={sourceBytes.Length}; design ids={string.Join(',', accepted.Concat(pairAccepted).Select(candidate => candidate.Extraction.CandidateDesign!.Modules[0].Id))}");
Console.WriteLine($"PASS S2 post-loop expression over two recurrences: {postExpressionByteVectors} byte + {postExpressionBooleanVectors} Boolean independent C# vectors; byte subtraction operand-order and Boolean equality mutations detected; parameter/third-local/outer-induction-local/checked/faulting/effectful expressions refused; CandidateOnly payload byte-round-trips PASS; strict canonical HWIR remains refused because sourceRevision=NotEstablished.");
