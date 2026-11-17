using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length != 6) throw new ArgumentException("Usage: <StageFlow.cs> <Materialization.cs> <BundleIssuePacket.cs> <IssuePacketLane.cs> <DecodedBundleDescriptor.cs> <output-directory>");
string[] expectedHashes =
[
    "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e",
    "8d265200a0faabc52f7c5b62eea7fa04a938f9fe1b8f61326aa3bed83bc39328",
    "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c",
    "030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c",
    "ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f"
];
byte[][] sourceBytes = args.Take(5).Select(File.ReadAllBytes).ToArray();
string[] actualHashes = sourceBytes.Select(b => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant()).ToArray();
if (!actualHashes.SequenceEqual(expectedHashes, StringComparer.Ordinal)) throw new InvalidDataException("Captured Processor source bytes do not match pinned hashes.");
SyntaxNode[] roots = sourceBytes.Select(b => CSharpSyntaxTree.ParseText(new UTF8Encoding(false, true).GetString(b)).GetRoot()).ToArray();
if (roots.SelectMany(r => r.GetDiagnostics()).Any(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidDataException("Captured source contains syntax errors.");
MethodDeclarationSyntax FindMethod(SyntaxNode root, string name) => root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
PropertyDeclarationSyntax FindProperty(SyntaxNode root, string name) => root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name);
MethodDeclarationSyntax Public(MethodDeclarationSyntax m) => m.WithAttributeLists(default).WithModifiers(SyntaxFactory.TokenList(m.Modifiers.Select(t => t.IsKind(SyntaxKind.PrivateKeyword) || t.IsKind(SyntaxKind.InternalKeyword) ? SyntaxFactory.Token(SyntaxKind.PublicKeyword).WithTriviaFrom(t) : t)));
var consume = Public(FindMethod(roots[0], "ResolveConsumedDecodedBundleSlotMask"));
var should = Public(FindMethod(roots[1], "ShouldMaterializeIssuePacketLane"));
var getLane = Public(FindMethod(roots[2], "GetPhysicalLane"));
var isValid = FindProperty(roots[4], "IsValid");
var runtimeEmpty = Public(FindMethod(roots[4], "GetRuntimeExecutionIsEmptyOrNop"));
var occupied = FindProperty(roots[3], "IsOccupied");
var slotIndex = FindProperty(roots[3], "SlotIndex");
var program = @"
#nullable enable
using System;
using Core = YAKSys_Hybrid_CPU.Core;
namespace YAKSys_Hybrid_CPU.Core {
 public class MicroOp { }
 public sealed class NopMicroOp : MicroOp { }
 public readonly struct IssuePacketLane {
  public IssuePacketLane(bool occupied, byte slotIndex) { IsOccupied=occupied; SlotIndex=slotIndex; }
  " + occupied.ToFullString() + @"
  " + slotIndex.ToFullString() + @"
  public static IssuePacketLane CreateEmpty(byte lane) => new(false,0);
 }
 public readonly struct BundleIssuePacket {
  public IssuePacketLane Lane0 {get;} public IssuePacketLane Lane1 {get;} public IssuePacketLane Lane2 {get;} public IssuePacketLane Lane3 {get;}
  public IssuePacketLane Lane4 {get;} public IssuePacketLane Lane5 {get;} public IssuePacketLane Lane6 {get;} public IssuePacketLane Lane7 {get;}
  public BundleIssuePacket(IssuePacketLane[] l) { Lane0=l[0];Lane1=l[1];Lane2=l[2];Lane3=l[3];Lane4=l[4];Lane5=l[5];Lane6=l[6];Lane7=l[7]; }
  " + getLane.ToFullString() + @"
 }
 public readonly struct DecodedBundleSlotDescriptor {
  public MicroOp? MicroOp {get;}
  public DecodedBundleSlotDescriptor(MicroOp? op) { MicroOp=op; }
  " + isValid.ToFullString() + @"
  " + runtimeEmpty.ToFullString() + @"
 }
 public readonly struct DecodedBundleTransportFacts { public DecodedBundleSlotDescriptor[] Slots {get;} public DecodedBundleTransportFacts(DecodedBundleSlotDescriptor[] s){Slots=s;} }
}
namespace Captured {
 public sealed class StageFlow {
  private Core.DecodedBundleTransportFacts current;
  public StageFlow(Core.DecodedBundleTransportFacts facts) { current=facts; }
  private void ReadCurrentForegroundDecodedBundleTransportFacts(out Core.DecodedBundleTransportFacts facts) { facts=current; }
  " + should.ToFullString() + @"
  " + consume.ToFullString() + @"
 }
 public static class Oracle {
  public static byte Eval(byte exec, bool[] occupied, byte[] indexes, uint length, byte valid, byte empty) {
   var lanes=new Core.IssuePacketLane[8]; for(int i=0;i<8;i++) lanes[i]=new Core.IssuePacketLane(occupied[i],indexes[i]);
   var packet=new Core.BundleIssuePacket(lanes); var slots=new Core.DecodedBundleSlotDescriptor[checked((int)length)];
   for(int i=0;i<Math.Min(slots.Length,8);i++) { bool v=(valid&(1<<i))!=0, e=(empty&(1<<i))!=0; Core.MicroOp? op=!v?null:e?new Core.NopMicroOp():new Core.MicroOp(); slots[i]=new Core.DecodedBundleSlotDescriptor(op); }
   return new StageFlow(new Core.DecodedBundleTransportFacts(slots)).ResolveConsumedDecodedBundleSlotMask(packet,exec);
  }
 }
}";
var compilation = CSharpCompilation.Create("CapturedConsumedSlotOracle", [CSharpSyntaxTree.ParseText(program)],
    ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
using var pe = new MemoryStream(); var emitted = compilation.Emit(pe);
if (!emitted.Success) throw new InvalidDataException(string.Join(Environment.NewLine, emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
pe.Position=0; var assembly=AssemblyLoadContext.Default.LoadFromStream(pe); var eval=assembly.GetType("Captured.Oracle",true)!.GetMethod("Eval")!;
string output=Path.GetFullPath(args[5]); Directory.CreateDirectory(output); string jsonl=Path.Combine(output,"oracle.jsonl"), mem=Path.Combine(output,"vectors.mem");
var cases=new List<(byte Exec,bool[] Occ,byte[] Index,uint Length,byte Valid,byte Empty,string Label)>();
byte[] indices=[0,1,7,8,255,3,3,7];
foreach(uint len in new uint[]{0,1,7,8,9,256}) foreach(byte exec in new byte[]{0,0xF0,0xFF}) foreach(byte valid in new byte[]{0,1,0x81,0xFF}) {
 byte empty=(byte)~valid; // invalid descriptors are null and therefore empty
 cases.Add((exec,Enumerable.Range(0,8).Select(i=>i%2==0).ToArray(),indices,len,valid,empty,$"directed-l{len}-e{exec:x2}-v{valid:x2}"));
 cases.Add(((byte)0xFF,Enumerable.Repeat(true,8).ToArray(),indices,len,valid,(byte)(empty|valid),$"directed-nop-l{len}-v{valid:x2}"));
}
var rng=new Random(unchecked((int)0x6946CCAB));
for(int n=0;n<4096;n++) { byte valid=(byte)rng.Next(256); byte empty=(byte)(~valid | (byte)rng.Next(256)); uint len=(uint)new[]{0,1,2,7,8,9,256}[rng.Next(7)]; cases.Add(((byte)rng.Next(256),Enumerable.Range(0,8).Select(_=>rng.Next(2)!=0).ToArray(),Enumerable.Range(0,8).Select(_=>(byte)rng.Next(256)).ToArray(),len,valid,empty,$"random-{n}")); }
using var jw=new StreamWriter(jsonl,false,new UTF8Encoding(false)); using var mw=new StreamWriter(mem,false,new UTF8Encoding(false));
jw.WriteLine(JsonSerializer.Serialize(new {schema="captured-ResolveConsumedDecodedBundleSlotMask/v1",sourceHashes=actualHashes,scope="Exact extracted methods and runtime descriptor predicates over explicitly supplied packet and transport facts; no claim that facts share a live Processor cycle.",vectors=cases.Count}));
for(int n=0;n<cases.Count;n++) { var c=cases[n]; byte result=(byte)eval.Invoke(null,[c.Exec,c.Occ,c.Index,c.Length,c.Valid,c.Empty])!; BigInteger input=c.Exec; int bit=8;
 for(int i=0;i<8;i++){ if(c.Occ[i])input|=BigInteger.One<<bit;bit++; input|=(BigInteger)c.Index[i]<<bit;bit+=8; }
 input|=(BigInteger)c.Length<<80; input|=(BigInteger)c.Valid<<112; input|=(BigInteger)c.Empty<<120; BigInteger packed=((BigInteger)result<<128)|input;
 string hex=Convert.ToHexString(packed.ToByteArray(isUnsigned:true,isBigEndian:true)).ToLowerInvariant().PadLeft(34,'0'); if(hex.Length!=34) throw new InvalidDataException("Packed test vector exceeded 136 bits."); mw.WriteLine(hex); jw.WriteLine(JsonSerializer.Serialize(new {index=n,label=c.Label,input=hex[^32..],expected=result.ToString("x2")})); }
Console.WriteLine($"PASS exact-source consumed-slot oracle vectors={cases.Count}; method and descriptor members extracted from pinned Roslyn syntax.");
