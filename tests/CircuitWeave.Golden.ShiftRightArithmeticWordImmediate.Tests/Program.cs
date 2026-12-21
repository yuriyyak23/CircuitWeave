using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
static string Hash(ReadOnlySpan<byte> bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void Refuses(Action action, string code)
{
    try { action(); }
    catch (GoldenAddWordCandidateException ex) when (ex.Code == code) { return; }
    throw new InvalidOperationException($"Expected refusal {code}.");
}
if (args.Length != 5)
    throw new ArgumentException("Expected <pinned-source.cs> <base-manifest.json> <proposed-ShiftRightArithmeticWordImmediate-manifest.json> <Golden-PE-vectors.txt> <new-output-directory>.");
byte[] source = File.ReadAllBytes(args[0]);
Require(Hash(source) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe",
    "Pinned Golden source bytes changed.");
Require(Hash(File.ReadAllBytes(args[3])) == "6441381636dfb27c9fe0086ecaf273734d91cdfd8a67fe8adff624b4b2e8cbaa",
    "Golden PE vector bytes changed.");
HardwareBindingsManifest baseManifest = HardwareManifestCodec.LoadFile(args[1]);
HardwareBindingsManifest immediateManifest = HardwareManifestCodec.LoadFile(args[2]);
HardwareBindingEntry baseBinding = baseManifest.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1");
HardwareBindingEntry binding = immediateManifest.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.shiftrightarithmeticwordimmediate.v1");
Require(binding.Status == HwBindingStatus.Proposed && binding.Evidence.Count == 0 &&
    binding.Source.ParameterTypes.SequenceEqual(["System.UInt64", "System.Int64"]),
    "New mixed-signedness binding remains Proposed and evidence-empty.");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Revision = binding.Revision + 1 }, immediateManifest.Toolchain), "HWG0602");
GoldenAddWordCandidate candidate = new GoldenAddWordCandidateCompiler()
    .CompileShiftRightArithmeticWordImmediate(source, binding, immediateManifest.Toolchain);
HwModule module = candidate.ValidatedHwir.Design.Modules.Single();
Require(module.Id == "scalar_sraiw" && module.Origin?.Member == "ShiftRightArithmeticWordImmediate" &&
    module.Ports.Single(p => p.Name == "op2").Type == new HwBitVectorType(64, HwSignedness.Signed),
    "Method identity and mixed-signedness port contract.");
Require(module.Nodes.OfType<HwOperationNode>().Any(x => x.Opcode == "ashr32_mask5") &&
    module.Nodes.OfType<HwOperationNode>().Any(x => x.Opcode == "and") &&
    module.Nodes.OfType<HwOperationNode>().Any(x => x.Opcode == "sext"),
    "Lowering retains the explicit low-five-bit mask, 32-bit shift, and sign extension.");
HwOperationNode logicalShift = module.Nodes.OfType<HwOperationNode>().Single(x => x.Opcode == "ashr32_mask5");
HwScalarValue logicalShiftEdge = HwScalarReferenceEvaluator.Evaluate(logicalShift,
[
    new HwScalarValue(new HwBitVectorType(32), new BigInteger(0x80000000u)),
    new HwScalarValue(new HwBitVectorType(32), BigInteger.One)
]);
Require(logicalShiftEdge.Bits == new BigInteger(0xc0000000u),
    "Core's independent scalar evaluator preserves arithmetic right-shift semantics.");
HwScalarValue leftShiftEdge = HwScalarReferenceEvaluator.Evaluate(
    new HwOperationNode("fixture_shl", "shl32_mask5", ["lhs", "amount"], new HwBitVectorType(32)),
[
    new HwScalarValue(new HwBitVectorType(32), BigInteger.One),
    new HwScalarValue(new HwBitVectorType(32), new BigInteger(31))
]);
Require(leftShiftEdge.Bits == new BigInteger(0x80000000u),
    "Core's independent scalar evaluator preserves 32-bit masked left-shift semantics.");
Refuses(() => new GoldenAddWordCandidateCompiler()
    .CompileShiftRightArithmeticWordImmediate(source, baseBinding, immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Source = binding.Source with { ParameterTypes = ["System.UInt64", "System.UInt64"] } },
    immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Hardware = binding.Hardware with { Signedness = "unsigned" } },
    immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Policy = binding.Policy with { Target = "fpga" } },
    immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Policy = binding.Policy with { RequiredLadder = ["exact-identity"] } },
    immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Hardware = binding.Hardware with { Clock = "core_clk" } },
    immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { Implementation = binding.Implementation with { ProviderId = "foreign" } },
    immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileShiftRightArithmeticWordImmediate(source,
    binding with { BlockReason = "blocked" }, immediateManifest.Toolchain), "HWG0602");
byte[] altered = (byte[])source.Clone(); altered[0] ^= 1;
Refuses(() => new GoldenAddWordCandidateCompiler()
    .CompileShiftRightArithmeticWordImmediate(altered, binding, immediateManifest.Toolchain), "HWG0601");

Dictionary<string, HwOperationNode> nodes = module.Nodes.OfType<HwOperationNode>().ToDictionary(x => x.Id, StringComparer.Ordinal);
Dictionary<string, HwBitVectorType> types = module.Ports.ToDictionary(x => x.Name, x => x.Type, StringComparer.Ordinal);
Dictionary<string, BigInteger> values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;
ulong Evaluate(ulong lhs, ulong rhsBits)
{
    values.Clear(); values["op1"] = new BigInteger(lhs); values["op2"] = new BigInteger(rhsBits);
    foreach (HwConstantNode constant in module.Nodes.OfType<HwConstantNode>())
    {
        values[constant.Id] = new BigInteger(Convert.ToUInt64(constant.BitPattern, 2));
        types[constant.Id] = constant.Type;
    }
    foreach (HwOperationNode op in module.Nodes.OfType<HwOperationNode>())
    {
        BigInteger a = values[op.Operands[0]];
        BigInteger b = op.Operands.Count == 2 ? values[op.Operands[1]] : BigInteger.Zero;
        int inputWidth = types.TryGetValue(op.Operands[0], out HwBitVectorType? portType) && portType is not null
            ? portType.Width : nodes[op.Operands[0]].ResultType.Width;
        BigInteger result = op.Opcode switch
        {
            "trunc" or "bitcast" or "zext" => a,
            "add" => a + b,
            "and" => a & b,
            "ashr32_mask5" => ((a & (BigInteger.One << 31)) == 0 ? a : a - (BigInteger.One << 32)) >> (int)(b & 31),
            "sext" => (a & (BigInteger.One << (inputWidth - 1))) == 0
                ? a : a - (BigInteger.One << inputWidth),
            _ => throw new InvalidDataException("Unexpected HWIR opcode " + op.Opcode)
        };
        values[op.Id] = result & Mask(op.ResultType.Width);
        types[op.Id] = op.ResultType;
    }
    return (ulong)values[output.Value];
}
int checkedVectors = 0;
foreach (string line in File.ReadLines(args[3]))
{
    ulong[] row = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => Convert.ToUInt64(x, 16)).ToArray();
    if (row.Length != 3 || Evaluate(row[0], row[1]) != row[2])
        throw new InvalidDataException($"Actual Golden ShiftRightArithmeticWordImmediate PE vector mismatch at {checkedVectors}.");
    checkedVectors++;
}
Require(checkedVectors == 8362, "Expected 8,362 actual PE output vectors.");
string outDir = Path.GetFullPath(args[4]);
Directory.CreateDirectory(outDir);
HwValidationResult canonical = new FailClosedHardwareIrValidator().Validate(candidate.ValidatedHwir.Design);
Require(canonical.Accepted && canonical.Validated is not null, "Canonical HWIR validator rejected the candidate: " + string.Join("; ", canonical.Diagnostics.Select(x => x.Code + ": " + x.Message)));
HwValidatedDesign canonicalDesign = canonical.Validated ?? throw new InvalidDataException("Canonical HWIR is missing.");
byte[] hwir = new CanonicalHwirSerializer().Serialize(canonicalDesign);
HardwareMlirModule mlir = new ScalarCirctMlirLowerer().LowerToMlir(candidate.ValidatedHwir,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
File.WriteAllBytes(Path.Combine(outDir, "sraiw.hwir.canonical.json"), hwir);
File.WriteAllText(Path.Combine(outDir, "sraiw.mlir"), mlir.Text);
File.WriteAllText(Path.Combine(outDir, "candidate.json"), JsonSerializer.Serialize(new
{
    binding.BindingId, candidate.OriginalSourceSha256, candidate.OriginalGitBlobSha1,
    candidate.ProjectionSourceSha256, candidate.OwnedClosureSha256,
    candidate.SelectedSymbolSha256, candidate.ValidatedHwir.CanonicalDigest,
    mlir.ContentDigest, vectors = checkedVectors, sourceSha256 = Hash(source)
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS: ShiftRightArithmeticWordImmediate source/contract and {checkedVectors} actual Golden PE vectors match validated Core HWIR.");





