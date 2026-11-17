using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Visualization;
using HybridCPU.Compiler.HardwareBridge.Hwir;

if (args.Length == 4 && args[0] == "--publish")
{
    await MemoryConflictStudioPublisher.PublishAsync(args[1], args[2], args[3]);
    return;
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void WriteNew(string path, byte[] bytes)
{
    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    stream.Write(bytes);
}

if (args.Length != 2 || args.Any(path => !Path.IsPathFullyQualified(path)))
    throw new ArgumentException("Expected absolute ISE source root and new artifact output directory.");
string sourceRoot = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string artifactsRoot = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "artifacts", "processor-20261114"));
if (!output.StartsWith(artifactsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Candidate output must be inside Producer artifacts/processor-20261114.");
if (Directory.Exists(output) || File.Exists(output))
    throw new InvalidDataException("Candidate output path must be new and immutable.");

string sourcePath = Path.Combine(sourceRoot, "CloseToHSL", "Core", "Legality", "BundleLegalityAnalyzer.cs");
byte[] source = File.ReadAllBytes(sourcePath);
HwToolchainIdentity toolchain = new("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign candidate = BridgeHwirCoarseMemoryConflict.Compile(source, toolchain);
byte[] hwir = new CanonicalHwirSerializer().Serialize(candidate);
byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer()
    .LowerToMlir(candidate, new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>())).Text);

int[] intents = [int.MinValue, -2, -1, 0, 1, 7, int.MaxValue];
var vectors = new List<object>();
var calls = new StringBuilder();
int vectorCount = 0;
foreach (bool leftMemory in new[] { false, true })
foreach (bool rightMemory in new[] { false, true })
foreach (int left in intents)
foreach (int right in intents)
{
    bool expected = leftMemory && rightMemory && (left < 0 || right < 0 || left == right);
    vectors.Add(new { leftMemory, rightMemory, leftBankIntent = left, rightBankIntent = right, expectedConflict = expected });
    static string Hex(int value) => $"64'h{unchecked((ulong)(long)value):X16}";
    calls.Append("check(")
        .Append(leftMemory ? "1'b1" : "1'b0").Append(',')
        .Append(rightMemory ? "1'b1" : "1'b0").Append(',')
        .Append(Hex(left)).Append(',').Append(Hex(right)).Append(',')
        .Append(expected ? "1'b1" : "1'b0").AppendLine(");");
    vectorCount++;
}

string tb = $$"""
module tb;
  reg left_is_memory, right_is_memory;
  reg signed [63:0] left_bank_intent_sext64, right_bank_intent_sext64;
  wire memory_pair_conflict;
  integer checked;
  coarse_memory_conflict_pair dut(
    .left_is_memory(left_is_memory), .right_is_memory(right_is_memory),
    .left_bank_intent_sext64(left_bank_intent_sext64),
    .right_bank_intent_sext64(right_bank_intent_sext64),
    .memory_pair_conflict(memory_pair_conflict));
  task automatic check(input reg lm, input reg rm, input signed [63:0] lb,
                      input signed [63:0] rb, input reg expected);
    begin
      left_is_memory=lm; right_is_memory=rm;
      left_bank_intent_sext64=lb; right_bank_intent_sext64=rb;
      #1;
      if (memory_pair_conflict !== expected)
        $fatal(1, "Mismatch lm=%b rm=%b lb=%0d rb=%0d got=%b expected=%b",
               lm,rm,lb,rb,memory_pair_conflict,expected);
      checked=checked+1;
    end
  endtask
  initial begin
    checked=0;
{{calls.ToString().TrimEnd()}}
    $display("PASS vectors=%0d", checked);
    $finish;
  end
endmodule
""";

Directory.CreateDirectory(output);
byte[] tbBytes = Encoding.UTF8.GetBytes(tb);
byte[] vectorsBytes = JsonSerializer.SerializeToUtf8Bytes(vectors, new JsonSerializerOptions { WriteIndented = true });
WriteNew(Path.Combine(output, "coarse-memory-conflict.hwir.json"), hwir);
WriteNew(Path.Combine(output, "coarse-memory-conflict.mlir"), mlir);
WriteNew(Path.Combine(output, "coarse-memory-conflict.tb.sv"), tbBytes);
WriteNew(Path.Combine(output, "source-BundleLegalityAnalyzer.cs"), source);
WriteNew(Path.Combine(output, "vectors.json"), vectorsBytes);
var provenance = new
{
    schema = "circuitweave.coarse-memory-conflict-candidate/v1",
    status = "SOURCE_BOUND_COMBINATIONAL_CLASSIFIER",
    modelHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
    goldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9",
    goldenParity = "not claimed; this new source gate has no pinned Golden behavioral comparison",
    source = new { path = BridgeHwirCoarseMemoryConflict.SourceRelativePath, sha256 = Sha(source), gitBlobId = candidate.Design.Modules.Single().Origin!.Commit },
    hwir = new { path = "coarse-memory-conflict.hwir.json", sha256 = Sha(hwir), digest = candidate.CanonicalDigest, modules = candidate.Design.Modules.Select(module => new { module.Id, ports = module.Ports.Count, nodes = module.Nodes.Count }).ToArray() },
    mlir = new { path = "coarse-memory-conflict.mlir", sha256 = Sha(mlir) },
    testbench = new { path = "coarse-memory-conflict.tb.sv", sha256 = Sha(tbBytes) },
    vectors = new { path = "vectors.json", sha256 = Sha(vectorsBytes), count = vectorCount, unknownIntent = -1, testedSignedIntEdges = new[] { int.MinValue, -2, -1, 0, 1, 7, int.MaxValue } },
    toolchain = new { sdk = toolchain.SdkVersion, languageVersion = toolchain.LanguageVersion, profile = toolchain.HardwareLanguageProfile, backend = toolchain.BackendId },
    limitations = new[] { "Classifier only; no address-generation, bank-geometry equation, execution-stage refinement, memory effect, arbitration, latency, clock/reset/stall, or paired-owner acceptance." }
};
byte[] provenanceBytes = JsonSerializer.SerializeToUtf8Bytes(provenance, new JsonSerializerOptions { WriteIndented = true });
WriteNew(Path.Combine(output, "candidate-provenance.json"), provenanceBytes);
Console.WriteLine(JsonSerializer.Serialize(new { status = provenance.status, vectors = vectorCount, output, hwirSha256 = Sha(hwir), mlirSha256 = Sha(mlir) }));
