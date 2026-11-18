using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using HybridCPU.Compiler.HardwareBridge.Hwir;

static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void WriteNew(string path, byte[] bytes) { using var f = new FileStream(path, FileMode.CreateNew); f.Write(bytes); }
if (args.Length == 4 && args[0] == "--publish")
{
    await LegacyDeferredStorePrevalidationStudioPublisher.PublishAsync(args[1], args[2], args[3]);
    return;
}
if (args.Length != 3 || args.Any(x => !Path.IsPathFullyQualified(x))) throw new ArgumentException("Expected model root, raw-Golden root and new output directory.");
string model = Path.GetFullPath(args[0]), golden = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
string artifactRoot = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "artifacts", "processor-20261114"));
if (!output.StartsWith(artifactRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Output must be new and below processor artifacts.");
string relRetire = Path.Combine("CloseToHSL", "Core", "Pipeline", "Retire", "Evidence", "CPU_Core.PipelineExecution.Retire.cs");
string relMemory = Path.Combine("CloseToHSL", "Core", "Pipeline", "Stages", "Memory", "CPU_Core.PipelineExecution.Memory.cs");
byte[] ar = File.ReadAllBytes(Path.Combine(model, relRetire)), am = File.ReadAllBytes(Path.Combine(model, relMemory));
byte[] gr = File.ReadAllBytes(Path.Combine(golden, "source", "HybridCPU_ISE", relRetire)), gm = File.ReadAllBytes(Path.Combine(golden, "source", "HybridCPU_ISE", relMemory));
var tc = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
var design = BridgeHwirLegacyDeferredStorePrevalidation.Compile(ar, gr, am, gm, tc);
byte[] hwir = new CanonicalHwirSerializer().Serialize(design);
byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>())).Text);
var vectors = new List<object>(); var calls = new StringBuilder(); int n = 0;
ulong[] sizes = [0,1,2,3,4,7,8,9]; ulong[] lengths = [0,1,2,3,4,7,8,9,16]; ulong[] addresses = [0,1,3,7,8,ulong.MaxValue-7,ulong.MaxValue-3,ulong.MaxValue];
void Add(int lane,int effect,int selected,int occupied,int deferred,int memop,int load,ulong size,ulong len,ulong addr) {
 bool applicable = effect==1 && selected==0; ulong normalized=size==0?8:size; bool carrier=lane<8 && occupied==1 && deferred==1 && memop==1 && load==0;
 bool payload=(size is 0 or 1 or 2 or 4 or 8) && len>=normalized && addr<=len-normalized;
 bool pass=applicable && carrier && payload; bool reject=applicable && !pass; bool outScope=effect==1 && selected==1;
 vectors.Add(new {lane,effect,selected,occupied,deferred,memop,load,size,len,addr,pass,reject,outScope});
 calls.Append("check(4'd").Append(lane).Append(",1'b").Append(effect).Append(",1'b").Append(selected).Append(",1'b").Append(occupied).Append(",1'b").Append(deferred).Append(",1'b").Append(memop).Append(",1'b").Append(load).Append(",64'd").Append(size).Append(",64'd").Append(len).Append(",64'd").Append(addr).Append(",1'b").Append(pass?'1':'0').Append(",1'b").Append(reject?'1':'0').Append(",1'b").Append(outScope?'1':'0').AppendLine(");"); n++;
}
foreach(int lane in Enumerable.Range(0,10)) Add(lane,1,0,1,1,1,0,4,16,0);
foreach(int effect in new[]{0,1}) foreach(int selected in new[]{0,1}) foreach(int occupied in new[]{0,1}) foreach(int deferred in new[]{0,1}) foreach(int memop in new[]{0,1}) foreach(int load in new[]{0,1}) Add(0,effect,selected,occupied,deferred,memop,load,4,16,0);
foreach(ulong size in sizes) foreach(ulong len in lengths) foreach(ulong addr in addresses) Add(0,1,0,1,1,1,0,size,len,addr);
string tb=$$"""
module tb;
 reg deferred_store_effect,selected_layout_present; reg [3:0] lane_index_u4; reg lane_occupied,lane_defers_store,lane_is_memory_op,lane_is_load; reg [63:0] memory_access_size_u64,memory_address_u64,main_memory_length_u64; wire prevalidation_pass,prevalidation_reject,selected_layout_out_of_scope; integer checked;
 legacy_deferred_store_prevalidation dut(.*);
 task automatic check(input reg [3:0] l, input reg e, input reg s, input reg o, input reg d, input reg m, input reg ld, input reg [63:0] z, input reg [63:0] len, input reg [63:0] a, input reg ep, input reg er, input reg eo); begin lane_index_u4=l;deferred_store_effect=e;selected_layout_present=s;lane_occupied=o;lane_defers_store=d;lane_is_memory_op=m;lane_is_load=ld;memory_access_size_u64=z;memory_address_u64=a;main_memory_length_u64=len;#1; if({prevalidation_pass,prevalidation_reject,selected_layout_out_of_scope}!=={ep,er,eo}) $fatal(1,"vector %0d mismatch got %b%b%b expected %b%b%b",checked,prevalidation_pass,prevalidation_reject,selected_layout_out_of_scope,ep,er,eo);checked=checked+1;end endtask
 initial begin checked=0;
{{calls.ToString().TrimEnd()}}
 $display("PASS legacy deferred store prevalidation vectors=%0d",checked);$finish;end
endmodule
""";
Directory.CreateDirectory(output); byte[] tbBytes=Encoding.UTF8.GetBytes(tb); byte[] vectorBytes=JsonSerializer.SerializeToUtf8Bytes(vectors,new JsonSerializerOptions{WriteIndented=true});
WriteNew(Path.Combine(output,"legacy-deferred-store-prevalidation.hwir.json"),hwir);WriteNew(Path.Combine(output,"legacy-deferred-store-prevalidation.mlir"),mlir);WriteNew(Path.Combine(output,"legacy-deferred-store-prevalidation.vectors.json"),vectorBytes);WriteNew(Path.Combine(output,"legacy-deferred-store-prevalidation.tb.sv"),tbBytes);WriteNew(Path.Combine(output,"source-active-retire.cs"),ar);WriteNew(Path.Combine(output,"source-golden-retire.cs"),gr);WriteNew(Path.Combine(output,"source-active-memory.cs"),am);WriteNew(Path.Combine(output,"source-golden-memory.cs"),gm);
var receipt=new {schema="circuitweave.legacy-deferred-store-prevalidation-candidate/v1",status="SOURCE_BOUND_COMBINATIONAL_STRUCTURAL_CANDIDATE",goldenCommit="6946ccab9d888f7dae0a4d8e18480f436138acd9",source=new {activeRetireSha256=Sha(ar),goldenRetireSha256=Sha(gr),activeMemorySha256=Sha(am),goldenMemorySha256=Sha(gm)},hwirSha256=Sha(hwir),canonicalDigest=design.CanonicalDigest,mlirSha256=Sha(mlir),vectorsSha256=Sha(vectorBytes),testbenchSha256=Sha(tbBytes),vectorCount=n,toolchain=new {sdk=tc.SdkVersion,language=tc.LanguageVersion,profile=tc.HardwareLanguageProfile,backend=tc.BackendId},limits=new[]{"legacy no-selected-layout branch only","no store write/publication","no typed attempt identity","no physical RAM ports, latency, collisions, clock or reset","combinational source projection only"}};
byte[] receiptBytes=JsonSerializer.SerializeToUtf8Bytes(receipt,new JsonSerializerOptions{WriteIndented=true});WriteNew(Path.Combine(output,"candidate-provenance.json"),receiptBytes);Console.WriteLine(JsonSerializer.Serialize(new{status=receipt.status,vectorCount=n,output,hwirSha256=Sha(hwir),mlirSha256=Sha(mlir),canonicalDigest=design.CanonicalDigest}));
