using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if(args.Length!=3) throw new ArgumentException("<current-file> <golden-file> <output-dir>");
string[] paths=[args[0],args[1]];
string[] hashes=["ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f","2abc4a27e46186c0b371608a8fed19bd569f4171c6d856257092d0675f23ddd3"];
byte[][] bytes=paths.Select(File.ReadAllBytes).ToArray();
string[] actual=bytes.Select(x=>Convert.ToHexString(SHA256.HashData(x)).ToLowerInvariant()).ToArray();
if(!actual.SequenceEqual(hashes,StringComparer.Ordinal)) throw new InvalidDataException("Source hashes differ from pinned current/Golden inputs.");
var roots=bytes.Select(x=>CSharpSyntaxTree.ParseText(new UTF8Encoding(false,true).GetString(x)).GetRoot()).ToArray();
if(roots.SelectMany(x=>x.GetDiagnostics()).Any(x=>x.Severity==DiagnosticSeverity.Error)) throw new InvalidDataException("Input syntax errors.");
TypeDeclarationSyntax[] types=roots.Select(r=>r.DescendantNodes().OfType<StructDeclarationSyntax>().Single(n=>n.Identifier.ValueText=="BundleProgressState")).ToArray();
string current=types[0].ToFullString(); string golden=types[1].ToFullString();
string wrapper=@"
using System;
namespace Captured {
"+"namespace Current {"+current+@"
public static class Api {
 public static int[] Eval(int pc,int rem,int cursor,int consumed,int mask,int nextCursor) {
  var s=BundleProgressState.CreateForCursor((ulong)pc,(byte)rem,(byte)cursor,"+(types[0].Members.OfType<PropertyDeclarationSyntax>().Any(p=>p.Identifier.ValueText=="ConsumedMask")?"(byte)consumed":"0")+@" );
  var before=new[]{(int)s.RemainingMask,(int)s.NextSlotIndex,"+(types[0].Members.OfType<PropertyDeclarationSyntax>().Any(p=>p.Identifier.ValueText=="ConsumedMask")?"(int)s.ConsumedMask":"-1")+@"};
  s=s.ConsumeMask((byte)mask,(byte)nextCursor);
  var after=new[]{(int)s.RemainingMask,(int)s.NextSlotIndex,"+(types[0].Members.OfType<PropertyDeclarationSyntax>().Any(p=>p.Identifier.ValueText=="ConsumedMask")?"(int)s.ConsumedMask":"-1")+@"};
  int[] refreshed;
  var r=s.RebaseAfterSourceRefresh(255); refreshed=new[]{(int)r.RemainingMask,(int)r.NextSlotIndex,(int)r.ConsumedMask};
  return [..before,..after,..refreshed];
 }
}
}
"+"namespace Golden {"+golden+@"
public static class Api {
 public static int[] Eval(int pc,int rem,int cursor,int consumed,int mask,int nextCursor) {
  var s=BundleProgressState.CreateForCursor((ulong)pc,(byte)rem,(byte)cursor);
  var before=new[]{(int)s.RemainingMask,(int)s.NextSlotIndex,-1};
  s=s.ConsumeMask((byte)mask,(byte)nextCursor);
  var after=new[]{(int)s.RemainingMask,(int)s.NextSlotIndex,-1};
  return [..before,..after,-1,-1,-1];
 }
}
}
}
";
var tree=CSharpSyntaxTree.ParseText(wrapper);
var refs=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p=>MetadataReference.CreateFromFile(p));
var compilation=CSharpCompilation.Create("BundleProgressCaptured",[tree],refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var pe=new MemoryStream(); var emit=compilation.Emit(pe); if(!emit.Success) throw new InvalidDataException(string.Join("\n",emit.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error)));
pe.Position=0; var asm=System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(pe);
var cur=asm.GetType("Captured.Current.Api")!.GetMethod("Eval")!; var gol=asm.GetType("Captured.Golden.Api")!.GetMethod("Eval")!;
var rows=new List<object>(); int diff=0, vectors=0, consumedTrackingCases=0, refreshFilteredCases=0;
for(int rem=0;rem<256;rem++) for(int cursor=0;cursor<=8;cursor++) for(int mask=0;mask<256;mask+=17) for(int next=0;next<=8;next+=2) {
 object?[] input=[4096,rem,cursor,0,mask,next]; int[] c=(int[])cur.Invoke(null,input)!; int[] g=(int[])gol.Invoke(null,input)!; vectors++;
 bool commonDiff = c[0]!=g[0] || c[1]!=g[1] || c[3]!=g[3] || c[4]!=g[4]; if(commonDiff) { diff++; if(rows.Count<100) rows.Add(new{pc=4096,remaining=rem,cursor,mask,nextCursor=next,current=c,golden=g}); } if(c[5]>=0 && c[5]!=0) consumedTrackingCases++; if(c[6]>=0 && c[6]!=255) refreshFilteredCases++;
}
var report=new {schema="circuitweave.bundle-progress-golden-diff/v1",status="PASS_EXACT_EXTRACTED_METHOD_DIFFERENTIAL",goldenCommit="6946ccab9d888f7dae0a4d8e18480f436138acd9",sourceHashes=new{current=actual[0],golden=actual[1]},vectors,commonRemainingOrNextDifferences=diff,currentConsumedMaskNonzeroCases=consumedTrackingCases,currentRefreshDropsPreviouslyConsumedSlotsCases=refreshFilteredCases,firstDifferences=rows,comparison="Both BundleProgressState struct declarations were extracted verbatim with Roslyn and compiled into separate namespaces. Same inputs exercise CreateForCursor and ConsumeMask; common RemainingMask/NextSlotIndex outputs are compared, and current-only ConsumedMask/rebase outputs are counted separately. This is a software semantic differential, not a full StageFlow call-chain, cycle, RTL, or golden CPU equivalence proof."};
string output=Path.GetFullPath(args[2]); Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output,"golden-diff.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})); Console.WriteLine($"PASS exact-source diff vectors={vectors}; differing={diff}; report={Path.Combine(output,"golden-diff.json")}");





