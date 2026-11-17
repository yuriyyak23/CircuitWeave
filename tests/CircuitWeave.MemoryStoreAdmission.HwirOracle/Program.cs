using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using HybridCPU.Compiler.HardwareBridge.Hwir;

if (args.Length == 4 && args[0] == "--publish")
{
    await SingleLaneStoreAdmissionStudioPublisher.PublishAsync(args[1], args[2], args[3]);
    return;
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void WriteNew(string path, byte[] bytes)
{
    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    stream.Write(bytes);
}

if (args.Length != 2 || args.Any(path => !Path.IsPathFullyQualified(path)))
    throw new ArgumentException("Expected absolute model root and new candidate output directory.");
string modelRoot = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string artifactRoot = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "artifacts", "processor-20261114"));
if (!output.StartsWith(artifactRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
    Directory.Exists(output) || File.Exists(output))
    throw new InvalidDataException("Candidate output must be a new directory below Producer artifacts/processor-20261114.");

string sourcePath = Path.Combine(modelRoot, "CloseToHSL", "Memory", "Timing", "MemoryCycleController.cs");
byte[] source = File.ReadAllBytes(sourcePath);
HwToolchainIdentity toolchain = new("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign candidate = BridgeHwirSingleLaneStoreAdmission.Compile(source, toolchain);
byte[] hwir = new CanonicalHwirSerializer().Serialize(candidate);
byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer()
    .LowerToMlir(candidate, new HardwareBackendOptions("circt-cli", string.Empty, null, new Dictionary<string, string>())).Text);

static bool ValidSize(ulong size) => size is 1 or 2 or 4 or 8;
var vectors = new List<object>();
var calls = new StringBuilder();
int count = 0;
foreach (ulong size in new ulong[] { 0, 1, 2, 3, 4, 7, 8, 9 })
foreach (ulong dataLength in new ulong[] { 0, 1, 2, 3, 4, 8, 9 })
foreach (ulong outstanding in new ulong[] { 0, 7, 8, 9 })
{
    bool valid = ValidSize(size) && dataLength >= size;
    bool expectedAccepted = valid && outstanding < 8;
    bool expectedBackpressured = valid && outstanding >= 8;
    bool expectedRejected = !valid;
    vectors.Add(new { size, dataLength, outstanding, expectedAccepted, expectedBackpressured, expectedRejected });
    calls.Append("check(64'd").Append(size).Append(",64'd").Append(dataLength).Append(",64'd")
        .Append(outstanding).Append(",1'b").Append(expectedAccepted ? '1' : '0')
        .Append(",1'b").Append(expectedBackpressured ? '1' : '0')
        .Append(",1'b").Append(expectedRejected ? '1' : '0').AppendLine(");");
    count++;
}

string testbench = $$"""
module tb;
  reg [63:0] size_u64, data_length_u64, outstanding_single_lane_stores_u64;
  wire accepted, backpressured, rejected, request_id_valid;
  integer checked;
  single_lane_scalar_store_admission dut(.*);
  task automatic check(input reg [63:0] s, input reg [63:0] d, input reg [63:0] o,
                      input reg ea, input reg eb, input reg er);
    begin
      size_u64=s; data_length_u64=d; outstanding_single_lane_stores_u64=o; #1;
      if ({accepted,backpressured,rejected,request_id_valid} !== {ea,eb,er,ea})
        $fatal(1,"Mismatch size=%0d data=%0d outstanding=%0d got=%b%b%b%b expected=%b%b%b%b",
          s,d,o,accepted,backpressured,rejected,request_id_valid,ea,eb,er,ea);
      checked=checked+1;
    end
  endtask
  initial begin
    checked=0;
{{calls.ToString().TrimEnd()}}
    $display("PASS single-lane store admission vectors=%0d",checked);
    $finish;
  end
endmodule
""";

Directory.CreateDirectory(output);
byte[] hwirBytes = hwir;
byte[] mlirBytes = mlir;
byte[] vectorBytes = JsonSerializer.SerializeToUtf8Bytes(vectors, new JsonSerializerOptions { WriteIndented = true });
byte[] tbBytes = Encoding.UTF8.GetBytes(testbench);
WriteNew(Path.Combine(output, "single-lane-store-admission.hwir.json"), hwirBytes);
WriteNew(Path.Combine(output, "single-lane-store-admission.mlir"), mlirBytes);
WriteNew(Path.Combine(output, "single-lane-store-admission.vectors.json"), vectorBytes);
WriteNew(Path.Combine(output, "single-lane-store-admission.tb.sv"), tbBytes);
WriteNew(Path.Combine(output, "source-MemoryCycleController.cs"), source);
var provenance = new
{
    schema = "circuitweave.single-lane-store-admission-candidate/v1",
    status = "SOURCE_BOUND_COMBINATIONAL_ADMISSION_CANDIDATE",
    modelHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
    goldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9",
    source = new { path = BridgeHwirSingleLaneStoreAdmission.SourceRelativePath, sha256 = Sha(source) },
    hwir = new { path = "single-lane-store-admission.hwir.json", sha256 = Sha(hwirBytes), canonicalDigest = candidate.CanonicalDigest },
    mlir = new { path = "single-lane-store-admission.mlir", sha256 = Sha(mlirBytes) },
    vectors = new { path = "single-lane-store-admission.vectors.json", sha256 = Sha(vectorBytes), count },
    testbench = new { path = "single-lane-store-admission.tb.sv", sha256 = Sha(tbBytes) },
    toolchain = new { sdk = toolchain.SdkVersion, languageVersion = toolchain.LanguageVersion, profile = toolchain.HardwareLanguageProfile, backend = toolchain.BackendId },
    limitations = new[] { "no request-ID allocator", "no persistent queue/cancel implementation", "no store service or completion timing", "no physical RAM/clock/reset contract", "combinational admission decision only" }
};
byte[] provenanceBytes = JsonSerializer.SerializeToUtf8Bytes(provenance, new JsonSerializerOptions { WriteIndented = true });
WriteNew(Path.Combine(output, "candidate-provenance.json"), provenanceBytes);
Console.WriteLine(JsonSerializer.Serialize(new { status = provenance.status, vectors = count, output, hwirSha256 = Sha(hwirBytes), mlirSha256 = Sha(mlirBytes) }));
