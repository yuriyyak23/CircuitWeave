using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Backend.Circt;
internal static class StatefulRamMilestoneChecks
{
public static async Task Run()
{
using var temporary = new Workspace();
const string source = """
public sealed class Accumulator
{
    public int Value;
    public int Count;
    public void Update(int x, int gain)
    {
        unchecked { Value += x * gain; Count++; }
    }
}
public static class Kernel
{
    public static int Step(Accumulator a, Accumulator b, byte[] x, byte[] y)
    {
        for (int i = 0; i < 8; i++)
        {
            if ((i & 1) == 0) a.Update(x[i], 3);
            else b.Update(y[i], 5);
            x[i] = unchecked((byte)a.Value);
            y[i] = unchecked((byte)b.Value);
        }
        return unchecked(a.Value + b.Value + a.Count + b.Count);
    }
}
""";
static string Pin(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
var bytes=Encoding.UTF8.GetBytes(source);
var runtime=Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("DirectKernel",
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source)],
    [Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
    new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
using var dll=new MemoryStream();
if(!runtime.Emit(dll).Success) throw new InvalidDataException();
var image=System.Reflection.Assembly.Load(dll.ToArray());
var acc=image.GetType("Accumulator")!;
var meta=File.ReadAllBytes(typeof(object).Assembly.Location);
var inputs=new PinnedRoslynCandidateInputs("Kernel.cs","Kernel",[("Kernel.cs",bytes,Pin(bytes))],[("ref.dll",meta,Pin(meta))]);
var binding=inputs.DescribeSource("diagnostic-fixture","0123456789abcdef0123456789abcdef01234567","Kernel","Step",
    ["Accumulator","Accumulator","byte[]","byte[]"],"System.Int32");
var fields=ImmutableSortedDictionary<string,int>.Empty.Add("Value",int.MaxValue-1).Add("Count",2);
using var work=new BoundedManagedWorkScheduler(1);
var compiler=new HardwareCompiler(Pin(bytes),Pin(bytes),new BoundedRoslynHardwareFrontend(inputs),work,new ClockedRegisterSystemVerilogEmitter().Emit);
foreach (var id in new[]{"b","a"})
{
var request=new HardwareMemoryBirRequest(binding,"ram","ram-step","clk","read_data",new byte[]{1,2,3,4,5,6,7,8},
    new Dictionary<int,ReadOnlyMemory<byte>>{[3]=new byte[]{2,3,4,5,6,7,8,9}},HardwareMemoryAliasing.Disjoint,
    new("11.0.101","15.0",HwClockedProfiles.BoundedRam1R1W,"fixture","1.0"))
    {Receivers=[new(0,"a",fields),new(1,id,id=="a"?fields:fields.SetItem("Value",-7))]};
var store=new CompilerStageStore(Directory.CreateDirectory(Path.Combine(temporary.Root.FullName,id)).FullName);
var first=Activator.CreateInstance(acc)!;
var second=id=="a"?first:Activator.CreateInstance(acc)!;
acc.GetField("Count")!.SetValue(first,2);
acc.GetField("Value")!.SetValue(first,int.MaxValue-1);
if(id!="a"){acc.GetField("Count")!.SetValue(second,2);acc.GetField("Value")!.SetValue(second,-7);}
var x=request.InitialBytes.ToArray();var y=request.AdditionalImages[3].ToArray();
var expected=(int)image.GetType("Kernel")!.GetMethod("Step")!.Invoke(null,[first,second,x,y])!;
var common=await compiler.CompileMemoryBirAsync(request,store,stopAfter:CompilerStep.Bir);
Console.WriteLine("BIR "+common.BirSha256+" "+string.Join(" / ",common.Validation.Diagnostics.Select(d=>d.Message)));
if(common.BirCheckpointSha256 is not {} pin) throw new Exception("no BIR");
var rows=await compiler.CompileRamVariantsAsync(request,store,pin,emitRtl:true,search:new(1,2,1,2));
var roots=rows.SelectMany(row=>new[]{row.ArchitectureCheckpointSha256,row.HwirCheckpointSha256}).Append(pin).ToArray();
var reopened=new CompilerStageStore(Path.Combine(temporary.Root.FullName,id)){WorkspaceCheckpoints=_=>roots};
var recompiler=new HardwareCompiler(Pin(bytes),Pin(bytes),new BoundedRoslynHardwareFrontend(inputs),work,new ClockedRegisterSystemVerilogEmitter().Emit);
var saved=await recompiler.CompileMemoryBirAsync(request,reopened,temporalUnit:"mul3");
if(saved.CheckpointSha256!=rows.Single(r=>r.Selection=="mul3").HwirCheckpointSha256) throw new Exception("resume");
Console.WriteLine($"Fresh {compiler.MemoryMetrics} {store.Metrics} Resume {recompiler.MemoryMetrics} {reopened.Metrics}");
foreach(var row in rows){
var trace=new RamHwirTrace(row.Candidate!);
trace.RisingEdge(true,false,[]);
do
{
    var held = trace.Reference;
    trace.RisingEdge(false,false,[]);
    if (!ReferenceEquals(held,trace.Reference)) throw new Exception("Disabled edge changed the reference state.");
    trace.RisingEdge(false,true,[]);
} while(!trace.Reference.Logical.OutValid);
var snapshot=trace.Reference.Logical;
if (expected!=unchecked((int)snapshot.ResultBits) || !snapshot.Banks.Values.Any(bank=>bank.Elements.SequenceEqual(x)) ||
    !snapshot.Banks.Values.Any(bank=>bank.Elements.SequenceEqual(y))) throw new Exception("C# return or memory mismatch");
foreach(var (key,obj) in new[]{("a",first),(id,second)})
foreach(var field in acc.GetFields())
if (unchecked((int)snapshot.CommittedFields["object:"+key+"."+field.Name])!=(int)field.GetValue(obj)!) throw new Exception("field mismatch");
Console.WriteLine($"{id} {row.Selection} result={unchecked((int)snapshot.ResultBits)} edges={trace.Reference.EnabledEdges} fields={string.Join(",",snapshot.CommittedFields)} banks={string.Join("/",snapshot.Banks.Select(b=>string.Join(",",b.Value.Elements)))}");
}
}
}
private sealed class Workspace : IDisposable
{
    internal DirectoryInfo Root { get; } = Directory.CreateTempSubdirectory("cw-receiver-");
    public void Dispose() => Root.Delete(true);
}
}
