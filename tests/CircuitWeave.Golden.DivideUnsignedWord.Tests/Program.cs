using System.Reflection;
using System.Runtime.Loader;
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

if (args.Length != 6)
    throw new ArgumentException("Expected <pinned-source.cs> <binding.json> <Golden-PE-vectors.txt> <oracle.json> <Golden-PE.dll> <output-directory>.");

byte[] source = File.ReadAllBytes(args[0]);
Require(Hash(source) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe",
    "Pinned Golden source bytes changed.");
byte[] vectorBytes = File.ReadAllBytes(args[2]);
Require(Hash(vectorBytes) == "a9c554baca896ac84e90798bec8e37bcb16ec310282a83e1759c127899c95e58",
    "Actual Golden PE vector bytes changed.");
using JsonDocument oracle = JsonDocument.Parse(File.ReadAllBytes(args[3]));
Require(oracle.RootElement.GetProperty("methodDef").GetString() == "0x06001838" &&
    oracle.RootElement.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
    oracle.RootElement.GetProperty("vectorCount").GetInt32() == 8501,
    "Pinned actual-PE oracle identity changed.");

byte[] peBytes = File.ReadAllBytes(args[4]);
Require(Hash(peBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0",
    "Pinned Golden PE bytes changed.");
Assembly golden = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[4]));
Require(golden.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72"),
    "Pinned Golden PE MVID changed.");
MethodInfo method = golden.GetType("YAKSys_Hybrid_CPU.Core.ScalarAluOps", true)!
    .GetMethod("DivideUnsignedWord", BindingFlags.NonPublic | BindingFlags.Static)!;
Require(method.MetadataToken == 0x06001838 && method.ReturnType == typeof(ulong) &&
    method.GetParameters().Select(p => p.ParameterType).SequenceEqual([typeof(ulong), typeof(ulong)]),
    "Pinned DivideUnsignedWord MethodDef identity/signature changed.");
Func<ulong, ulong, ulong> goldenDivide = method.CreateDelegate<Func<ulong, ulong, ulong>>();

HardwareBindingsManifest manifest = HardwareManifestCodec.LoadFile(args[1]);
HardwareBindingEntry binding = manifest.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.divideunsignedword.v1");
Require(binding.Status == HwBindingStatus.Proposed && binding.Evidence.Count == 0 &&
    binding.Source.ParameterTypes.SequenceEqual(["System.UInt64", "System.UInt64"]),
    "DivideUnsignedWord binding must remain Proposed and evidence-empty.");
GoldenAddWordCandidate candidate = new GoldenAddWordCandidateCompiler()
    .CompileDivideUnsignedWord(source, binding, manifest.Toolchain);
HwModule module = candidate.ValidatedHwir.Design.Modules.Single();
Require(module.Id == "scalar_divuw" && module.Origin?.Member == "DivideUnsignedWord" &&
    module.Ports.Single(p => p.Name == "op1").Type == new HwBitVectorType(64) &&
    module.Ports.Single(p => p.Name == "op2").Type == new HwBitVectorType(64),
    "Exact DivideUnsignedWord origin and port identity.");
Require(module.Nodes.OfType<HwOperationNode>().Select(x => x.Opcode)
    .SequenceEqual(["trunc", "trunc", "divuw32_divzero_ones", "bitcast", "sext", "bitcast"]),
    "Lowering must use only the exact total signed-32 DIVW opcode and source sign extension.");

Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(x => x.Id, StringComparer.Ordinal);
Dictionary<string, HwScalarValue> values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal);
HwBitVectorType u64 = new(64);
ulong Evaluate(ulong lhs, ulong rhs)
{
    values.Clear();
    values["op1"] = new HwScalarValue(u64, lhs);
    values["op2"] = new HwScalarValue(u64, rhs);
    foreach (HwOperationNode op in module.Nodes.OfType<HwOperationNode>())
    {
        HwScalarValue[] operands = op.Operands.Select(id => values[id]).ToArray();
        values[op.Id] = HwScalarReferenceEvaluator.Evaluate(op, operands);
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return (ulong)values[output.Value].Bits;
}

int count = 0;
foreach (string line in File.ReadLines(args[2]))
{
    ulong[] row = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => Convert.ToUInt64(x, 16)).ToArray();
    Require(row.Length == 3, $"Malformed vector row {count}.");
    ulong actualGolden = goldenDivide(row[0], row[1]);
    ulong actualCore = Evaluate(row[0], row[1]);
    Require(actualGolden == row[2], $"PE vector file disagrees with the loaded Golden method at row {count}.");
    Require(actualCore == row[2], $"Current Core HWIR mismatch at row {count}: expected {row[2]:x16}, got {actualCore:x16}.");
    count++;
}
Require(count == 8501, "Expected 8,501 actual Golden PE results.");

Refuses(() => new GoldenAddWordCandidateCompiler().CompileDivideUnsignedWord(source,
    binding with { Hardware = binding.Hardware with { SemanticId = "scalar.divuw.unqualified.v0" } },
    manifest.Toolchain), "HWG0602");
byte[] alteredSource = (byte[])source.Clone();
alteredSource[0] ^= 1;
Refuses(() => new GoldenAddWordCandidateCompiler().CompileDivideUnsignedWord(alteredSource,
    binding, manifest.Toolchain), "HWG0601");
HwModule invalidWidthModule = module with
{
    Nodes = module.Nodes.Select(node => node is HwOperationNode op && op.Opcode == "divuw32_divzero_ones"
        ? op with { ResultType = new HwBitVectorType(64) }
        : node).ToArray()
};
HwValidationResult invalidWidth = new ScalarCombinationalHardwareIrValidator().Validate(
    candidate.ValidatedHwir.Design with { Modules = [invalidWidthModule] });
Require(!invalidWidth.Accepted,
    "DIVW semantic opcode must refuse any width other than the exact 32-bit contract.");

string outDir = Path.GetFullPath(args[5]);
Directory.CreateDirectory(outDir);
string mlir = new ScalarCirctMlirLowerer().LowerToMlir(candidate.ValidatedHwir,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text;
File.WriteAllText(Path.Combine(outDir, "divuw.mlir"), mlir);
HwValidationResult canonical = new FailClosedHardwareIrValidator().Validate(candidate.ValidatedHwir.Design);
Require(canonical.Accepted && canonical.Validated is not null,
    "Canonical HWIR validator rejected DivideUnsignedWord: " + string.Join("; ", canonical.Diagnostics.Select(x => x.Code + ": " + x.Message)));
File.WriteAllBytes(Path.Combine(outDir, "divuw.hwir.canonical.json"),
    new CanonicalHwirSerializer().Serialize(canonical.Validated!));
Console.WriteLine($"PASS: DivideUnsignedWord pinned identity, refusal cases and {count} actual Golden PE outputs matched Core HWIR (CandidateOnly).");

