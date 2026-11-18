using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using HybridCPU.Compiler.HardwareBridge.Hwir;

const string activeHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
if (args.Length == 4 && args[0] == "--publish")
{
    await SelectedStoreRevalidationStudioPublisher.PublishAsync(args[1], args[2], args[3]);
    return;
}
if (args.Length == 6 && args[0] == "--publish-update")
{
    await SelectedStoreRevalidationStudioPublisher.PublishAsync(args[1], args[2], args[4], args[3], args[5]);
    return;
}
if (args.Length == 7 && args[0] == "--publish-update-store")
{
    await SelectedStoreRevalidationStudioPublisher.PublishAsync(args[1], args[2], args[4], args[3], args[5], args[6]);
    return;
}
if (args.Length != 2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1])) throw new ArgumentException("Expected absolute model root and new output directory.");
string modelInput = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
string artifactRoot = Path.Combine(Path.GetFullPath(Environment.CurrentDirectory), "artifacts", "processor-20261114");
if (!output.StartsWith(artifactRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Output must be new below Producer artifacts/processor-20261114.");
string modelRepo, modelRoot;
if (Path.GetFileName(modelInput).Equals("HybridCPU_ISE", StringComparison.OrdinalIgnoreCase))
{
    modelRoot = modelInput;
    modelRepo = Directory.GetParent(modelInput)?.FullName ?? throw new InvalidDataException("Model repo root missing.");
}
else if (Directory.Exists(Path.Combine(modelInput, "HybridCPU_ISE")))
{
    modelRepo = modelInput;
    modelRoot = Path.Combine(modelInput, "HybridCPU_ISE");
}
else throw new InvalidDataException("Model root must be the ISE repository or its HybridCPU_ISE project directory.");
string actualHead = (await Run("git", ["-C", modelRepo, "rev-parse", "HEAD"])).Trim();
if (actualHead != activeHead) throw new InvalidDataException("Model HEAD changed: " + actualHead);
byte[] memory = Read(BridgeHwirSelectedStoreRevalidation.MemoryPath), layout = Read(BridgeHwirSelectedStoreRevalidation.LayoutPath), retire = Read(BridgeHwirSelectedStoreRevalidation.RetirePath);
var tc = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign design = BridgeHwirSelectedStoreRevalidation.Compile(memory, layout, retire, tc);
byte[] hwir = new CanonicalHwirSerializer().Serialize(design);
byte[] mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>())).Text);
byte[] drift = (byte[])memory.Clone(); drift[0] ^= 1; bool driftRejected = false;
try { _ = BridgeHwirSelectedStoreRevalidation.Compile(drift, layout, retire, tc); } catch (InvalidDataException) { driftRejected = true; }
if (!driftRejected) throw new InvalidDataException("Source drift accepted.");
List<Case> cases = MakeCases(); byte[] vectors = JsonSerializer.SerializeToUtf8Bytes(cases.Select(ToJson).ToArray(), new JsonSerializerOptions { WriteIndented = true }); byte[] tb = Encoding.UTF8.GetBytes(MakeTestbench(cases));
Directory.CreateDirectory(output); WriteNew("selected-store-revalidation.hwir.json", hwir); WriteNew("selected-store-revalidation.mlir", mlir); WriteNew("selected-store-revalidation.vectors.json", vectors); WriteNew("selected-store-revalidation.tb.sv", tb); WriteNew("source-active-memory.cs", memory); WriteNew("source-active-layout.cs", layout); WriteNew("source-active-retire.cs", retire);
var receipt = new { schema="circuitweave.selected-store-revalidation-candidate/v1", status="SOURCE_BOUND_COMBINATIONAL_REVALIDATION_CANDIDATE", modelHead=actualHead, goldenCommit="6946ccab9d888f7dae0a4d8e18480f436138acd9", sources=new[]{new{path=BridgeHwirSelectedStoreRevalidation.MemoryPath,sha256=Sha(memory)},new{path=BridgeHwirSelectedStoreRevalidation.LayoutPath,sha256=Sha(layout)},new{path=BridgeHwirSelectedStoreRevalidation.RetirePath,sha256=Sha(retire)}}, hwir=new{path="selected-store-revalidation.hwir.json",sha256=Sha(hwir),canonicalDigest=design.CanonicalDigest}, mlir=new{path="selected-store-revalidation.mlir",sha256=Sha(mlir)}, vectorSet=new{path="selected-store-revalidation.vectors.json",sha256=Sha(vectors),count=cases.Count}, testbench=new{path="selected-store-revalidation.tb.sv",sha256=Sha(tb)}, toolchain=new{sdk=tc.SdkVersion,languageVersion=tc.LanguageVersion,hardwareLanguageProfile=tc.HardwareLanguageProfile,backend=tc.BackendId}, negativeSourceHashDriftRejected=driftRejected, scope=new[]{"combinational selected-layout revalidation only","no store publication or typed ticket terminalization","no physical RAM timing/ports/clock/reset","active-only; no selected-layout Golden parity"} };
WriteNew("candidate-provenance.json", JsonSerializer.SerializeToUtf8Bytes(receipt, new JsonSerializerOptions{WriteIndented=true})); Console.WriteLine(JsonSerializer.Serialize(new{receipt.status,count=cases.Count,output,design.CanonicalDigest,driftRejected}));

byte[] Read(string rel){string projectRelative=rel.StartsWith("HybridCPU_ISE/",StringComparison.Ordinal)?rel["HybridCPU_ISE/".Length..]:rel;return File.ReadAllBytes(Path.Combine(modelRoot,projectRelative.Replace('/',Path.DirectorySeparatorChar)));}
void WriteNew(string name,byte[] bytes){using var f=new FileStream(Path.Combine(output,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);f.Write(bytes);}
static string Sha(ReadOnlySpan<byte> b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
static async Task<string> Run(string exe,string[] argv){using var p=new System.Diagnostics.Process{StartInfo=new(exe){RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false}};foreach(var a in argv)p.StartInfo.ArgumentList.Add(a);p.Start();string o=await p.StandardOutput.ReadToEndAsync(),e=await p.StandardError.ReadToEndAsync();await p.WaitForExitAsync();if(p.ExitCode!=0)throw new InvalidOperationException(exe+" failed: "+e);return o;}

static List<Case> MakeCases(){const ulong max=ulong.MaxValue;var rows=new List<Case>();Layout one(ulong g,ulong p,ushort n)=>new(g,[new Seg(0,p,n)]);void Add(string name,bool ok,Layout a,Layout b,ulong size,bool bank,IReadOnlyList<bool>? auth=null){bool av=Valid(a,size),bv=Valid(b,size),valid=av&&bv,same=valid&&a.Generation==b.Generation&&a.Segments.SequenceEqual(b.Segments),allowedAuth=auth!=null&&auth.Take(a.Segments.Count).All(x=>x);rows.Add(new(name,ok,a.Generation,b.Generation,size,bank,a,b,auth??[],ok&&!valid,!ok,ok&&valid&&!same,ok&&valid&&same&&bank&&!allowedAuth,ok&&valid&&same&&(!bank||allowedAuth)));}
var s=one(1,0x100,4);Add("same-authorized",true,s,one(1,0x100,4),4,true,[true]);Add("same-domain-disabled",true,s,one(1,0x100,4),4,false,[false]);Add("domain-revoked",true,s,one(1,0x100,4),4,true,[false]);var split=new Layout(2,[new(0,0x100,2),new(2,0x200,2)]);Add("later-segment-domain-revoked",true,split,split,4,true,[true,false]);Add("generation-remap",true,s,one(2,0x100,4),4,true,[true]);Add("physical-remap",true,s,one(1,0x104,4),4,true,[true]);Add("ordered-remap",true,new(3,[new(0,0x100,2),new(2,0x200,2)]),new(3,[new(0,0x200,2),new(2,0x100,2)]),4,true,[true,true]);Add("count-remap",true,one(4,0x100,4),new(4,[new(0,0x100,2),new(2,0x200,2)]),4,true,[true]);Add("translation-failed",false,s,one(1,0x100,4),4,true,[true]);Add("translation-failed-with-no-layout",false,s,new(1,[]),4,true,[]);
foreach(ulong n in new ulong[]{1,2,4,8}){var segs=Enumerable.Range(0,(int)n).Select(i=>new Seg(i,(ulong)(0x1000+i*0x100),1)).ToArray();var l=new Layout(10+n,segs);Add("valid-size-"+n,true,l,l,n,true,Enumerable.Repeat(true,segs.Length).ToArray());}Add("max-address-valid",true,one(5,max-3,4),one(5,max-3,4),4,false);Add("overflow-captured",true,one(5,max-2,4),one(5,max-2,4),4,false);Add("overflow-current",true,one(5,0x100,4),one(5,max-2,4),4,false);Add("zero-length",true,one(5,0x100,0),one(5,0x100,0),4,false);Add("offset-gap",true,new(5,[new(1,0x100,4)]),new(5,[new(1,0x100,4)]),4,false);Add("incomplete-coverage",true,one(5,0x100,2),one(5,0x100,2),4,false);Add("overrun",true,one(5,0x100,8),one(5,0x100,8),4,false);Add("empty-layout",true,new(5,[]),new(5,[]),4,false);var nine=new Layout(5,Enumerable.Range(0,9).Select(i=>new Seg(i,(ulong)(0x200+i*16),1)).ToArray());Add("count-over-eight",true,nine,nine,8,false);Add("unsupported-size",true,one(5,0x100,3),one(5,0x100,3),3,false);Add("zero-size",true,one(5,0x100,1),one(5,0x100,1),0,false);Add("current-offset-gap",true,one(7,0x100,4),new(7,[new(1,0x100,4)]),4,false);Add("current-incomplete",true,one(7,0x100,4),one(7,0x100,2),4,false);
// Every hardware slot is exercised as a valid segment and with independent tuple-field changes.
var eightSegments = Enumerable.Range(0,8).Select(i => new Seg(i,(ulong)(0x3000+i*0x100),1)).ToArray();
var eightLayout = new Layout(30,eightSegments);
for (int i=0;i<8;i++) {
    Add($"slot-{i}-authorization-denied",true,eightLayout,eightLayout,8,true,Enumerable.Range(0,8).Select(j=>j!=i).ToArray());
    var offsetMutant=eightSegments.ToArray(); offsetMutant[i]=offsetMutant[i] with { Offset=offsetMutant[i].Offset+1 };
    Add($"slot-{i}-offset-mutant",true,eightLayout,new Layout(30,offsetMutant),8,false);
    var addressMutant=eightSegments.ToArray(); addressMutant[i]=addressMutant[i] with { Physical=addressMutant[i].Physical+0x40 };
    Add($"slot-{i}-address-mutant",true,eightLayout,new Layout(30,addressMutant),8,false);
    var lengthMutant=eightSegments.ToArray(); lengthMutant[i]=lengthMutant[i] with { Length=0 };
    Add($"slot-{i}-length-mutant",true,eightLayout,new Layout(30,lengthMutant),8,false);
}
for(int count=1;count<=8;count++) {
    int[] lengths=Enumerable.Repeat(8/count,count).ToArray(); for(int i=0;i<8%count;i++) lengths[i]++;
    int cursor=0; var segs=new List<Seg>(); for(int i=0;i<count;i++){segs.Add(new(cursor,(ulong)(0x5000+i*0x100),(ushort)lengths[i]));cursor+=lengths[i];}
    var l=new Layout((ulong)(40+count),segs); Add($"valid-count-{count}",true,l,l,8,true,Enumerable.Repeat(true,count).ToArray());
}
foreach(string side in new[]{"captured","current"}) {
    Layout Replace(Layout src,int slot,Seg value){var a=src.Segments.ToArray();a[slot]=value;return new(src.Generation,a);}
    var validTwo=new Layout(60,[new(0,0x7000,2),new(2,0x8000,2)]);
    Add($"{side}-zero-length",true,side=="captured"?Replace(validTwo,0,new(0,0x7000,0)):validTwo,side=="current"?Replace(validTwo,0,new(0,0x7000,0)):validTwo,4,false);
    Add($"{side}-non-contiguous",true,side=="captured"?Replace(validTwo,1,new(3,0x8000,2)):validTwo,side=="current"?Replace(validTwo,1,new(3,0x8000,2)):validTwo,4,false);
    Add($"{side}-incomplete-coverage",true,side=="captured"?one(61,0x9000,3):one(61,0x9000,4),side=="current"?one(61,0x9000,3):one(61,0x9000,4),4,false);
    Add($"{side}-over-coverage",true,side=="captured"?one(62,0xA000,5):one(62,0xA000,4),side=="current"?one(62,0xA000,5):one(62,0xA000,4),4,false);
    Add($"{side}-physical-overflow",true,side=="captured"?one(63,max-2,4):one(63,0xB000,4),side=="current"?one(63,max-2,4):one(63,0xB000,4),4,false);
}
var rng=new Random(20261117);
for(int trial=0;trial<32;trial++) {
    ulong size=new ulong[]{1,2,4,8}[rng.Next(4)]; int count=rng.Next(1,(int)size+1); int remain=(int)size,cursor=0; var segs=new List<Seg>();
    for(int i=0;i<count;i++){int slots=count-i;int len=i==count-1?remain:rng.Next(1,remain-slots+2);segs.Add(new(cursor,(ulong)rng.Next(0x10000,0x70000000),(ushort)len));cursor+=len;remain-=len;}
    var l=new Layout((ulong)(1000+trial),segs); var auth=Enumerable.Repeat(true,count).ToArray();Add($"random-{trial:D2}-valid",true,l,l,size,true,auth);
    var changed=segs.ToArray(); int pick=rng.Next(count); changed[pick]=changed[pick] with { Physical=changed[pick].Physical+0x1000 };
    Add($"random-{trial:D2}-remap",true,l,new Layout(l.Generation,changed),size,true,auth);
}
return rows;}
static bool Valid(Layout l,ulong size){if(size is not(1 or 2 or 4 or 8)||l.Segments.Count is <1 or >8)return false;ulong cursor=0;foreach(var s in l.Segments){if(s.Length==0||s.Offset<0||(ulong)s.Offset!=cursor||s.Length>size-cursor||s.Physical>ulong.MaxValue-((ulong)s.Length-1))return false;cursor+=s.Length;}return cursor==size;}
static object ToJson(Case c)=>new{name=c.Name,translationSucceeded=c.TranslationSucceeded,capturedGeneration=c.CapturedGeneration,currentGeneration=c.CurrentGeneration,accessSize=c.AccessSize,bankCheck=c.BankCheck,capturedSegments=c.Captured.Segments.Select(s=>new{offset=s.Offset,physical=s.Physical,length=s.Length}).ToArray(),currentSegments=c.Current.Segments.Select(s=>new{offset=s.Offset,physical=s.Physical,length=s.Length}).ToArray(),authorized=c.Authorized,expected=new{layoutFactsInvalid=c.LayoutFactsInvalid,translationFault=c.TranslationFault,remapped=c.Remapped,domainFault=c.DomainFault,allowed=c.Allowed}};
static string MakeTestbench(IReadOnlyList<Case> cases){var b=new StringBuilder();b.AppendLine("module tb;");b.AppendLine("reg translation_succeeded,bank_domain_check_enabled;reg [63:0] captured_generation_u64,current_generation_u64,store_access_size_u64,captured_segment_count_u64,current_segment_count_u64;");foreach(string side in new[]{"captured","current"})for(int i=0;i<8;i++)b.AppendLine($"reg [63:0] {side}_segment_{i}_logical_offset_u64,{side}_segment_{i}_physical_address_u64;reg [15:0] {side}_segment_{i}_length_u16;");for(int i=0;i<8;i++)b.AppendLine($"reg captured_segment_{i}_range_domain_authorized;");b.AppendLine("wire layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed;selected_store_revalidation dut(.*);integer checked;initial begin checked=0;");foreach(Case c in cases){b.AppendLine("// "+c.Name);b.AppendLine($"translation_succeeded=1'b{B(c.TranslationSucceeded)};bank_domain_check_enabled=1'b{B(c.BankCheck)};");b.AppendLine($"captured_generation_u64=64'd{c.CapturedGeneration};current_generation_u64=64'd{c.CurrentGeneration};store_access_size_u64=64'd{c.AccessSize};captured_segment_count_u64=64'd{c.Captured.Segments.Count};current_segment_count_u64=64'd{c.Current.Segments.Count};");for(int i=0;i<8;i++){Seg x=i<c.Captured.Segments.Count?c.Captured.Segments[i]:new(0,0,0),y=i<c.Current.Segments.Count?c.Current.Segments[i]:new(0,0,0);b.AppendLine($"captured_segment_{i}_logical_offset_u64=64'd{x.Offset};captured_segment_{i}_physical_address_u64=64'd{x.Physical};captured_segment_{i}_length_u16=16'd{x.Length};");b.AppendLine($"current_segment_{i}_logical_offset_u64=64'd{y.Offset};current_segment_{i}_physical_address_u64=64'd{y.Physical};current_segment_{i}_length_u16=16'd{y.Length};");b.AppendLine($"captured_segment_{i}_range_domain_authorized=1'b{B(i<c.Authorized.Count&&c.Authorized[i])};");}b.AppendLine("#1;");b.AppendLine($"if ({{layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed}} !== 5'b{B(c.LayoutFactsInvalid)}{B(c.TranslationFault)}{B(c.Remapped)}{B(c.DomainFault)}{B(c.Allowed)}) $fatal(1, \"{c.Name} got=%b%b%b%b%b\",layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed);");b.AppendLine("checked=checked+1;");}b.AppendLine("$display(\"PASS selected-store revalidation vectors=%0d\",checked);$finish;end endmodule");return b.ToString();}
static char B(bool x)=>x?'1':'0';
record Seg(int Offset,ulong Physical,ushort Length); record Layout(ulong Generation,IReadOnlyList<Seg> Segments);
record Case(string Name,bool TranslationSucceeded,ulong CapturedGeneration,ulong CurrentGeneration,ulong AccessSize,bool BankCheck,Layout Captured,Layout Current,IReadOnlyList<bool> Authorized,bool LayoutFactsInvalid,bool TranslationFault,bool Remapped,bool DomainFault,bool Allowed);
