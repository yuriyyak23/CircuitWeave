using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static string SdkVersion()
{
    using var process = new System.Diagnostics.Process
    {
        StartInfo = new System.Diagnostics.ProcessStartInfo("dotnet", "--version")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        }
    };
    Require(process.Start(), "dotnet --version did not start.");
    string output = process.StandardOutput.ReadToEnd().Trim();
    string error = process.StandardError.ReadToEnd().Trim();
    process.WaitForExit(10_000);
    Require(process.ExitCode == 0 && output == "11.0.101",
        $"This fixture requires SDK 11.0.101, got '{output}'; {error}");
    return output;
}

const string SourcePath = "candidate/UInt64Pair.cs";
const string Repository = "urn:circuitweave:candidate-source:bounded-loop-u64-pair";
const string TypeName = "CandidateBoundedLoop.UInt64Pair";
const string AssemblyName = "CW_INT06_BoundedLoop_UInt64Pair";
const string Source = """
    namespace CandidateBoundedLoop
    {
        public static class UInt64Pair
        {
            public static ulong ReturnAcc0(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 0; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return acc;
            }

            public static ulong ReturnAcc1(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 1; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return acc;
            }

            public static ulong ReturnAcc16(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 16; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return acc;
            }

            public static ulong ReturnState0(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 0; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return state;
            }

            public static ulong ReturnState1(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 1; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return state;
            }

            public static ulong ReturnState16(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 16; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return state;
            }

            public static ulong ReturnAccChecked16(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 16; i++)
                {
                    checked { acc = acc + state; }
                    state = unchecked(state ^ acc);
                }
                return acc;
            }

            public static ulong ReturnAccRuntimeBound(int count, ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < count; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                }
                return acc;
            }

            public static ulong ReturnAccThirdLocal16(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry, spare = 1;
                for (int i = 0; i < 16; i++)
                {
                    acc = unchecked(acc + state);
                    state = unchecked(state ^ acc);
                    spare = unchecked(spare + (ulong)i);
                }
                return acc;
            }

            private static ulong touched;
            private static ulong SideEffect(ulong value) { touched++; return value; }

            public static ulong ReturnAccEffectful16(ulong seed, ulong carry)
            {
                ulong acc = seed, state = carry;
                for (int i = 0; i < 16; i++)
                {
                    acc = unchecked(acc + SideEffect(state));
                    state = unchecked(state ^ acc);
                }
                return acc;
            }
        }
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
string sdk = SdkVersion();
string roslynVersion = typeof(CSharpCompilation).Assembly.GetName().Version!.ToString();
var toolchain = new HwToolchainIdentity(sdk, "15.0", "hwp-scalar-v1", "circt", roslynVersion);

PinnedRoslynCandidateInputs Inputs(string sourceText = Source)
{
    byte[] bytes = Encoding.UTF8.GetBytes(sourceText);
    return new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, bytes, Sha(bytes))],
        [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
}

PrototypeRoslynCandidateResult Extract(string sourceText, string method, string returnType = "System.UInt64",
    string[]? parameters = null)
{
    parameters ??= ["System.UInt64", "System.UInt64"];
    PinnedRoslynCandidateInputs inputs = Inputs(sourceText);
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        method, parameters, returnType);
    var binding = new HardwareBindingEntry
    {
        BindingId = "s2-u64-pair-" + method.ToLowerInvariant(),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "bounded_static_loop_u64_pair",
            ModuleName = "bounded_static_loop_u64_pair_" + method.ToLowerInvariant(),
            ResultWidth = 64, Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = TypeName + "." + method + "(" + string.Join(',', parameters) + "):" + returnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

Func<ulong, ulong, ulong> CompileOracle(string methodName)
{
    CSharpCompilation compilation = CSharpCompilation.Create("IndependentOracle_BoundedLoop_UInt64Pair_" + methodName,
        [CSharpSyntaxTree.ParseText(Source,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using MemoryStream image = new();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent loop oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(TypeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(ulong), typeof(ulong)])
        ?? throw new InvalidOperationException("Exact (ulong, ulong) oracle method was not found: " + methodName);
    return method.CreateDelegate<Func<ulong, ulong, ulong>>();
}

BigInteger ReadBits(string bits)
{
    BigInteger value = BigInteger.Zero;
    foreach (char bit in bits)
    {
        value <<= 1;
        if (bit == '1') value += BigInteger.One;
        else if (bit != '0') throw new InvalidDataException("Invalid binary constant.");
    }
    return value;
}

BigInteger Evaluate(HwDesign design, ulong seed, ulong carry)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        [module.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Type.Width == 64 && port.Name.Contains("seed", StringComparison.OrdinalIgnoreCase)).Name] = seed,
        [module.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Type.Width == 64 && !port.Name.Contains("seed", StringComparison.OrdinalIgnoreCase)).Name] = carry
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, ReadBits(constant.BitPattern));
                break;
            case HwOperationNode operation:
            {
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger value = operation.Opcode switch
                {
                    "add" when operands.Length == 2 => operands[0] + operands[1],
                    "sub" when operands.Length == 2 => operands[0] - operands[1],
                    "xor" when operands.Length == 2 => operands[0] ^ operands[1],
                    "or" when operands.Length == 2 => operands[0] | operands[1],
                    "and" when operands.Length == 2 => operands[0] & operands[1],
                    "trunc" or "zext" or "bitcast" when operands.Length == 1 => operands[0],
                    _ => throw new InvalidOperationException("Unexpected u64 recurrence opcode/arity: " + operation.Opcode + "/" + operands.Length)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, value & mask);
                break;
            }
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[output.Value];
}

string[] positiveMethods = ["ReturnAcc0", "ReturnAcc1", "ReturnAcc16", "ReturnState0", "ReturnState1", "ReturnState16"];
FailClosedHardwareIrValidator validator = new();
Dictionary<string, HwDesign> designs = new(StringComparer.Ordinal);
int checkedVectors = 0;
ulong[] edgeSeeds = [0UL, 1UL, 2UL, ulong.MaxValue - 1, ulong.MaxValue, 1UL << 63, (1UL << 63) - 1];

foreach (string method in positiveMethods)
{
    PrototypeRoslynCandidateResult candidate = Extract(Source, method);
    Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
            candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            candidate.Extraction.CandidateDesign is not null,
        method + " exact u64 pair recurrence was refused: " + string.Join(" | ", candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
    HwDesign design = candidate.Extraction.CandidateDesign!;
    HwModule module = design.Modules.Single();
    HwPortContract[] inputs = module.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    HwPortContract output = module.Ports.Single(port => port.Direction == HwPortDirection.Output);
    Require(inputs.Length == 2 && inputs.All(port => port.Type == new HwBitVectorType(64, HwSignedness.Unsigned)) &&
            output.Type == new HwBitVectorType(64, HwSignedness.Unsigned),
        method + " must preserve unsigned u64/u64 to u64 ports.");
    Require(module.Nodes.OfType<HwRegisterNode>().Any() == false &&
            module.Nodes.All(node => node is not (HwMemoryNode or HwChannelNode or HwAssertionNode)) &&
            module.Instances.Count == 0 && module.Nodes.OfType<HwOperationNode>().All(operation => operation.Faults == HwFaultSemantics.None),
        method + " must remain pure, combinational, stateless, memoryless and fault-free.");
    HwPrototypeValidationResult validation = validator.ValidatePrototypeCandidate(design);
    Require(validation.Accepted && validation.Validated is { Status: "CandidateOnly" } &&
            validation.Validated.ProvenanceGaps.Contains("git-commit", StringComparer.Ordinal),
        method + " must validate CandidateOnly and retain provenance gap.");
    designs.Add(method, design);
    Func<ulong, ulong, ulong> oracle = CompileOracle(method);
    foreach (ulong seed in edgeSeeds)
    foreach (ulong carry in edgeSeeds)
    {
        ulong actual = (ulong)Evaluate(design, seed, carry);
        ulong expected = oracle(seed, carry);
        Require(actual == expected, $"{method} boundary mismatch seed={seed:x16} carry={carry:x16}: {actual:x16} != {expected:x16}");
        checkedVectors++;
    }
    var random = new Random(0x64A11 + Array.IndexOf(positiveMethods, method));
    for (int index = 0; index < 2048; index++)
    {
        byte[] bytes = new byte[16];
        random.NextBytes(bytes);
        ulong seed = BitConverter.ToUInt64(bytes, 0);
        ulong carry = BitConverter.ToUInt64(bytes, 8);
        Require((ulong)Evaluate(design, seed, carry) == oracle(seed, carry),
            $"{method} deterministic vector mismatch at {index}.");
        checkedVectors++;
    }
    byte[] payloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(
        PrototypeCandidatePayloadV1Codec.Create(validation.Validated!));
    var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payloadBytes);
    Require(payloadBytes.AsSpan().SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact)) &&
            decoded.Candidate.Status == "CandidateOnly" &&
            decoded.Candidate.CandidateDesignDigest == validation.Validated!.CandidateDesignDigest,
        method + " CandidateOnly payload must round-trip byte-exactly.");
    Require(!validator.Validate(design).Accepted,
        method + " NotEstablished source revision must remain ineligible for strict HWIR.");
}

Func<ulong, ulong, ulong> mutationOracle = CompileOracle("ReturnAcc16");
HwDesign pair16 = designs["ReturnAcc16"];
HwOperationNode[] adds = pair16.Modules.Single().Nodes.OfType<HwOperationNode>().Where(node => node.Opcode == "add").ToArray();
HwOperationNode[] xors = pair16.Modules.Single().Nodes.OfType<HwOperationNode>().Where(node => node.Opcode == "xor").ToArray();
Require(adds.Length == 16 && xors.Length == 16, "ReturnAcc16 must preserve two ordered updates for each of 16 unrolled iterations.");

HwDesign wrongAdd = MutateOperation(pair16, adds[^1].Id, node => node with { Opcode = "sub" });
HwDesign oldAccumulatorRead = MutateOperation(pair16, xors[0].Id, node => node with
{
    Operands = [node.Operands[0], InputByPort(pair16, "seed")]
});

bool Detects(HwDesign mutant, Func<ulong, ulong, ulong> oracle) => edgeSeeds.Any(seed => edgeSeeds.Any(carry =>
    (ulong)Evaluate(mutant, seed, carry) != oracle(seed, carry))) || Enumerable.Range(0, 256).Any(index =>
    (ulong)Evaluate(mutant, unchecked(0xd6e8feb86659fd93UL * (ulong)(index + 1)),
        unchecked(0xa5a3564e27f8862bUL * (ulong)(index + 7))) !=
    oracle(unchecked(0xd6e8feb86659fd93UL * (ulong)(index + 1)), unchecked(0xa5a3564e27f8862bUL * (ulong)(index + 7))));

Require(Detects(wrongAdd, mutationOracle), "Independent C# oracle did not detect the final addition-to-subtraction mutation.");
Require(Detects(oldAccumulatorRead, mutationOracle), "Independent C# oracle did not detect the second update reading the old accumulator.");

string[] sourceLines = Source.Split('\n');
int accUpdateLine = Array.FindIndex(sourceLines, line => line.Trim() == "acc = unchecked(acc + state);");
Require(accUpdateLine >= 0 && accUpdateLine + 1 < sourceLines.Length &&
        sourceLines[accUpdateLine + 1].Trim() == "state = unchecked(state ^ acc);",
    "Could not locate exact adjacent recurrence update statements.");
string reordered = Source.Replace(sourceLines[accUpdateLine] + "\n" + sourceLines[accUpdateLine + 1],
    sourceLines[accUpdateLine + 1] + "\n" + sourceLines[accUpdateLine], StringComparison.Ordinal);
Require(reordered != Source, "Ordered-update source mutation did not apply.");
PrototypeRoslynCandidateResult reorderedCandidate = Extract(reordered, "ReturnAcc16");
Require(reorderedCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        reorderedCandidate.Extraction.CandidateDesign is null,
    "Source with recurrence assignments reordered must refuse the exact profile.");

foreach ((string method, string[] parameters) in new[]
{
    ("ReturnAccChecked16", new[] { "System.UInt64", "System.UInt64" }),
    ("ReturnAccRuntimeBound", new[] { "System.Int32", "System.UInt64", "System.UInt64" }),
    ("ReturnAccThirdLocal16", new[] { "System.UInt64", "System.UInt64" }),
    ("ReturnAccEffectful16", new[] { "System.UInt64", "System.UInt64" })
})
{
    PrototypeRoslynCandidateResult refused = Extract(Source, method, parameters: parameters);
    Require(refused.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused && refused.Extraction.CandidateDesign is null,
        method + " unsupported checked/runtime-bound/third-local/effectful form was admitted.");
}

Console.WriteLine($"PASS S2 ordered u64 recurrence pair: {positiveMethods.Length} exact Roslyn methods (acc/state return, N=0/1/16) matched separate C# oracle for {checkedVectors} boundary/deterministic vectors; modulo-2^64 wrap, old-accumulator and update-order mutations detected/refused; checked/runtime-bound/third-local/effectful forms refused; CandidateOnly payload byte-roundtrip PASS; sourceRevision=NotEstablished; strict canonical HWIR/RTL=NotRun.");

static HwDesign MutateOperation(HwDesign design, string id, Func<HwOperationNode, HwOperationNode> mutate) =>
    design with { Modules = design.Modules.Select(module => module with
    {
        Nodes = module.Nodes.Select(node => node is HwOperationNode operation && operation.Id == id ? mutate(operation) : node).ToArray()
    }).ToArray() };

static string InputByPort(HwDesign design, string semanticName)
{
    HwPortContract[] ports = design.Modules.Single().Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
    return ports.Single(port => port.Name.Contains(semanticName, StringComparison.OrdinalIgnoreCase)).Name;
}
