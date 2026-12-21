using System.Numerics;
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
if (args.Length != 7)
    throw new ArgumentException("Expected <pinned-source.cs> <base-manifest.json> <proposed-AddWordImmediate-manifest.json> <Golden-PE-vectors.txt> <oracle.json> <Golden-PE.dll> <new-output-directory>.");
byte[] source = File.ReadAllBytes(args[0]);
Require(Hash(source) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe",
    "Pinned Golden source bytes changed.");
Require(Hash(File.ReadAllBytes(args[3])) == "e6db8057a1f284b797ba7cfb5d92bf3ae33a3af087acb31255e4faa178d9b199",
    "Golden PE vector bytes changed.");
using JsonDocument oracle = JsonDocument.Parse(File.ReadAllBytes(args[4]));
Require(oracle.RootElement.GetProperty("method").GetString() == "AddWordImmediate" &&
    oracle.RootElement.GetProperty("token").GetString() == "0x06001833" &&
    oracle.RootElement.GetProperty("mvid").GetGuid() == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72") &&
    oracle.RootElement.GetProperty("count").GetInt32() == 8292 &&
    oracle.RootElement.GetProperty("peSha256").GetString() == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0",
    "Pinned actual-PE oracle identity changed.");
byte[] peBytes = File.ReadAllBytes(args[5]);
Require(Hash(peBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0",
    "Pinned Golden PE bytes changed.");
Assembly golden = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[5]));
Require(golden.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72"),
    "Pinned Golden PE MVID changed.");
MethodInfo method = golden.GetType("YAKSys_Hybrid_CPU.Core.ScalarAluOps", true)!
    .GetMethod("AddWordImmediate", BindingFlags.NonPublic | BindingFlags.Static)!;
Require(method.MetadataToken == 0x06001833 && method.ReturnType == typeof(ulong) &&
    method.GetParameters().Select(p => p.ParameterType).SequenceEqual([typeof(ulong), typeof(long)]),
    "Pinned AddWordImmediate MethodDef identity/signature changed.");
Func<ulong, long, ulong> goldenAddImmediate = method.CreateDelegate<Func<ulong, long, ulong>>();
HardwareBindingsManifest baseManifest = HardwareManifestCodec.LoadFile(args[1]);
HardwareBindingsManifest immediateManifest = HardwareManifestCodec.LoadFile(args[2]);
HardwareBindingEntry baseBinding = baseManifest.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1");
HardwareBindingEntry binding = immediateManifest.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addwordimmediate.v1");
Require(binding.Status == HwBindingStatus.Proposed && binding.Evidence.Count == 0 &&
    binding.Source.ParameterTypes.SequenceEqual(["System.UInt64", "System.Int64"]),
    "New mixed-signedness binding remains Proposed and evidence-empty.");
GoldenAddWordCandidate candidate = new GoldenAddWordCandidateCompiler()
    .CompileAddWordImmediate(source, binding, immediateManifest.Toolchain);
HwModule module = candidate.ValidatedHwir.Design.Modules.Single();
Require(module.Id == "scalar_addiw" && module.Origin?.Member == "AddWordImmediate" &&
    module.Ports.Single(p => p.Name == "op2").Type == new HwBitVectorType(64, HwSignedness.Signed),
    "Method identity and mixed-signedness port contract.");
Require(module.Nodes.OfType<HwOperationNode>().Select(x => x.Opcode)
    .SequenceEqual(["trunc", "trunc", "add", "bitcast", "sext", "bitcast"]),
    "Lowering truncates both inputs to uint32 before wrapping addition and sign extension.");
Refuses(() => new GoldenAddWordCandidateCompiler()
    .CompileAddWordImmediate(source, baseBinding, immediateManifest.Toolchain), "HWG0602");
Refuses(() => new GoldenAddWordCandidateCompiler().CompileAddWordImmediate(source,
    binding with { Source = binding.Source with { ParameterTypes = ["System.UInt64", "System.UInt64"] } },
    immediateManifest.Toolchain), "HWG0602");
byte[] altered = (byte[])source.Clone(); altered[0] ^= 1;
Refuses(() => new GoldenAddWordCandidateCompiler()
    .CompileAddWordImmediate(altered, binding, immediateManifest.Toolchain), "HWG0601");

Dictionary<string, HwOperationNode> nodes = module.Nodes.OfType<HwOperationNode>().ToDictionary(x => x.Id, StringComparer.Ordinal);
Dictionary<string, HwBitVectorType> types = module.Ports.ToDictionary(x => x.Name, x => x.Type, StringComparer.Ordinal);
Dictionary<string, BigInteger> values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
BigInteger Mask(int width) => (BigInteger.One << width) - BigInteger.One;
ulong Evaluate(ulong lhs, ulong rhsBits)
{
    values.Clear(); values["op1"] = new BigInteger(lhs); values["op2"] = new BigInteger(rhsBits);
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
    if (row.Length != 3)
        throw new InvalidDataException($"Malformed Golden PE vector at {checkedVectors}.");
    ulong actualPe = goldenAddImmediate(row[0], unchecked((long)row[1]));
    if (actualPe != row[2] || Evaluate(row[0], row[1]) != actualPe)
        throw new InvalidDataException($"Pinned PE/Core HWIR AddWordImmediate mismatch at {checkedVectors}: vector={row[2]:x16}, PE={actualPe:x16}.");
    checkedVectors++;
}
Require(checkedVectors == 8292, "Expected 8,292 actual PE output vectors.");
string outDir = Path.GetFullPath(args[6]);
Directory.CreateDirectory(outDir);
HwValidationResult canonical = new FailClosedHardwareIrValidator().Validate(candidate.ValidatedHwir.Design);
Require(canonical.Accepted && canonical.Validated is not null, "Canonical HWIR validator rejected the candidate: " + string.Join("; ", canonical.Diagnostics.Select(x => x.Code + ": " + x.Message)));
HwValidatedDesign canonicalDesign = canonical.Validated ?? throw new InvalidDataException("Canonical HWIR is missing.");
byte[] hwir = new CanonicalHwirSerializer().Serialize(canonicalDesign);
HardwareMlirModule mlir = new ScalarCirctMlirLowerer().LowerToMlir(candidate.ValidatedHwir,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
File.WriteAllBytes(Path.Combine(outDir, "addiw.hwir.canonical.json"), hwir);
File.WriteAllText(Path.Combine(outDir, "addiw.mlir"), mlir.Text);
File.WriteAllText(Path.Combine(outDir, "candidate.json"), JsonSerializer.Serialize(new
{
    binding.BindingId, candidate.OriginalSourceSha256, candidate.OriginalGitBlobSha1,
    candidate.ProjectionSourceSha256, candidate.OwnedClosureSha256,
    candidate.SelectedSymbolSha256, candidate.ValidatedHwir.CanonicalDigest,
    mlir.ContentDigest, vectors = checkedVectors, sourceSha256 = Hash(source)
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS: pinned AddWordImmediate PE MethodDef 0x06001833 invoked for {checkedVectors} actual vectors; every PE result matches validated current Core HWIR.");


