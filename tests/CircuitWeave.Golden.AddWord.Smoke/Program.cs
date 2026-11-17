using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Contracts;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Orchestration;
using HybridCPU.Compiler.HardwareBridge.Hwir;
using CircuitWeave.Cli;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static void Require(bool condition, string explanation)
{
    if (!condition) throw new InvalidOperationException(explanation);
}
static void Refuses(Action work, string code)
{
    try { work(); }
    catch (GoldenAddWordCandidateException ex)
    {
        Require(ex.Code == code, $"Expected {code}; received {ex.Code}: {ex.Message}");
        return;
    }
    throw new InvalidOperationException($"Expected {code} refusal");
}
if (args is ["--inventory-input-identity-test"]) { InventoryInputIdentityTest.Run(); return; }
if(args.Length==4 && args[0]=="--fairness-update-vectors")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");var output=Path.GetFullPath(args[3]);var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar;if(!output.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Output must be in TEMP.");for(var d=new DirectoryInfo(Path.GetDirectoryName(output)!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output unsupported.");
    static SyntaxNode ParseFairness(string path){var t=CSharpSyntaxTree.ParseText(File.ReadAllText(path,new UTF8Encoding(false,true)));if(t.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error))throw new InvalidDataException("Invalid source syntax.");return t.GetRoot();}
    var admissionRoot=ParseFairness(args[1]);var owner=admissionRoot.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="MicroOpScheduler"&&c.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Single().Name.ToString()=="YAKSys_Hybrid_CPU.Core");var update=owner.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="AccumulateFairnessCredits");
    var schedulerRoot=ParseFairness(args[2]);var nomination=schedulerRoot.DescendantNodes().OfType<StructDeclarationSyntax>().Single(s=>s.Identifier.ValueText=="SmtNominationState");var ready=nomination.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="IsReadyCandidate");
    var source="using System; using System.Runtime.CompilerServices; public sealed class CapturedFairness { const int SMT_WAYS=4; const int FAIRNESS_CREDIT_CAP=16; readonly int[] _fairnessCredits; long FairnessStarvationEvents; public CapturedFairness(int[] credits) { _fairnessCredits=credits; } private readonly struct SmtNominationState { public SmtNominationState(byte ready) { ReadyMask=ready; } public byte ReadyMask {get;} "+ready.ToFullString()+" } public long Run(int owner,byte mask,bool[] injected) { AccumulateFairnessCredits(new SmtNominationState(mask),owner,injected); return FairnessStarvationEvents; } "+update.ToFullString()+" }";
    var references=((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")??throw new InvalidDataException("Runtime references missing")).Split(Path.PathSeparator).Select(p=>MetadataReference.CreateFromFile(p));var compilation=CSharpCompilation.Create("CapturedFairness_"+Guid.NewGuid().ToString("N"),[CSharpSyntaxTree.ParseText(source)],references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,optimizationLevel:OptimizationLevel.Release,checkOverflow:false));using var buffer=new MemoryStream();var emit=compilation.Emit(buffer);if(!emit.Success)throw new InvalidDataException("Captured fairness compile failed: "+string.Join("; ",emit.Diagnostics));var loadedAssembly=AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(buffer.ToArray()));var modelType=loadedAssembly.GetType("CapturedFairness")!;var execute=modelType.GetMethod("Run")!;
    var random=new Random(391120);int[] boundaries=[int.MinValue,-1,0,1,14,15,16,17,int.MaxValue];using var writer=new StreamWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));for(int i=0;i<20000;i++){int vtOwner=i%7-1;bool enabled=(i&1)!=0;byte flags=(byte)random.Next(256);int[] credits=Enumerable.Range(0,4).Select(v=>i%4<2 ? boundaries[(i/2+v)%boundaries.Length] : unchecked((int)random.NextInt64(0,1L<<32))).ToArray();int[] result=(int[])credits.Clone();long delta=0;if(enabled){var instance=Activator.CreateInstance(modelType,[result])!;bool[] injected=Enumerable.Range(0,4).Select(v=>(flags&(1<<(v+4)))!=0).ToArray();delta=(long)execute.Invoke(instance,[vtOwner,(byte)(flags&15),injected])!;}string Hex(int x)=>unchecked((uint)x).ToString("x8");writer.WriteLine(string.Join(" ",new[]{Hex(vtOwner),enabled?"1":"0",flags.ToString("x2"),Hex(credits[0]),Hex(credits[1]),Hex(credits[2]),Hex(credits[3]),Hex(result[0]),Hex(result[1]),Hex(result[2]),Hex(result[3]),delta.ToString("x")}));}Console.WriteLine("20000 captured fairness method observations: "+output);return;
}
if(args.Length==4 && args[0] is "--credit-ranking-audit" or "--credit-ranking-vectors")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");
    var output=Path.GetFullPath(args[3]);var tempRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar;
    if(!output.StartsWith(tempRoot,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Audit output must be in TEMP.");
    for(var d=new DirectoryInfo(Path.GetDirectoryName(output)!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output path unsupported.");
    var admission=File.ReadAllBytes(args[1]);var smt=File.ReadAllBytes(args[2]);
    SyntaxNode ParseAudit(byte[] bytes){var tree=CSharpSyntaxTree.ParseText(new UTF8Encoding(false,true).GetString(bytes));Require(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"Audit source syntax");return tree.GetRoot();}
    var admRoot=ParseAudit(admission);var cls=admRoot.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="MicroOpScheduler"&&c.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Single().Name.ToString()=="YAKSys_Hybrid_CPU.Core");
    var ranking=cls.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="GetCreditRankedOrder");
    var smtRoot=ParseAudit(smt);var smtOwner=smtRoot.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="MicroOpScheduler"&&c.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Single().Name.ToString()=="YAKSys_Hybrid_CPU.Core");
    var packing=smtOwner.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="PackBundleIntraCoreSmt"&&m.ParameterList.Parameters.Count==5);
    var variable=packing.DescendantNodes().OfType<LocalDeclarationStatementSyntax>().Single(x=>x.Declaration.Variables.Any(v=>v.Identifier.ValueText=="vtOrder"));
    Require(variable.Declaration.Variables.Single().Initializer?.Value.ToString()=="stackalloc int[SMT_WAYS]","VT order is stack allocated");
    var branch=packing.DescendantNodes().OfType<IfStatementSyntax>().Single(x=>x.Condition.ToString()=="CreditFairnessEnabled" && x.Statement.ToString().Contains("GetCreditRankedOrder",StringComparison.Ordinal));
    Require(branch.Statement.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Count()==1&&branch.Statement.ToString().Contains("GetCreditRankedOrder(ownerVirtualThreadId, vtOrder)",StringComparison.Ordinal),"Credit ranking call shape");
    var body=packing.Body??throw new InvalidDataException("Packing body missing");var declIndex=body.Statements.IndexOf(variable);var branchIndex=body.Statements.IndexOf(branch);Require(declIndex>=0&&branchIndex>declIndex,"Ranking in packing body");
    Require(!body.Statements.Skip(declIndex+1).Take(branchIndex-declIndex-1).Any(s=>s.DescendantTokens().Any(t=>t.ValueText=="vtOrder")),"No VT order initialization before credit ranking");
    var legacyMethod=cls.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="GetRankedVirtualThread");
    var source="using System; using System.Runtime.CompilerServices; public sealed class CapturedRanking { const int SMT_WAYS=4; readonly int[] _fairnessCredits; public CapturedRanking(int[] credits) { _fairnessCredits=credits; } public int[] Run(int owner,int[] result) { GetCreditRankedOrder(owner,result); return result; } public int Legacy(int index,bool force) => GetRankedVirtualThread(index,force); "+ranking.ToFullString()+legacyMethod.ToFullString()+" }";
    var references=((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")??throw new InvalidDataException("Runtime references missing")).Split(Path.PathSeparator).Select(p=>MetadataReference.CreateFromFile(p));
    var compilation=CSharpCompilation.Create("CapturedRankingAudit_"+Guid.NewGuid().ToString("N"),[CSharpSyntaxTree.ParseText(source)],references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,optimizationLevel:OptimizationLevel.Release));
    using var stream=new MemoryStream();var emit=compilation.Emit(stream);if(!emit.Success)throw new InvalidDataException("Captured ranking compile failed: "+string.Join("; ",emit.Diagnostics));
    var auditAssembly=AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(stream.ToArray()));var auditType=auditAssembly.GetType("CapturedRanking")!;var run=auditType.GetMethod("Run")!;int cases=0, duplicateTailCases=0;
    for(int owner=0;owner<4;owner++) for(int packed=0;packed<256;packed++) foreach(int tail in new[]{-1,0,1,2,3,int.MaxValue})
    {
        int[] credits=Enumerable.Range(0,4).Select(v=>(packed>>(2*v))&3).ToArray();var instance=Activator.CreateInstance(auditType,[credits])!;int[] data=[91,92,93,tail];run.Invoke(instance,[owner,data]);
        var expected=Enumerable.Range(0,4).Where(v=>v!=owner).OrderByDescending(v=>credits[v]).ThenBy(v=>v).ToArray();
        Require(data.Take(3).SequenceEqual(expected)&&data[3]==tail,"Captured method ranking or untouched tail differs");
        if(tail>=0&&tail<4&&tail!=owner&&data.Take(3).Contains(tail))duplicateTailCases++;cases++;
    }
    if(args[0]=="--credit-ranking-vectors")
    {
        var random=new Random(713201); var legacy=auditType.GetMethod("Legacy")!;
        using var writer=new StreamWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
        for(int i=0;i<12000;i++){
            int owner=i%7-1; int[] credits=Enumerable.Range(0,4).Select(v=>i%9==0 ? int.MinValue : i%9==1 ? int.MaxValue : unchecked((int)random.NextInt64(0,1L<<32))).ToArray();
            int tail=i%5 switch{0=>-1,1=>0,2=>1,3=>4,_=>int.MaxValue}; bool fairness=(i&1)!=0; ulong cycle=i%3==0 ? (ulong)(i*64) : (ulong)(i*64+1); int ready=random.Next(8);
            var instance=Activator.CreateInstance(auditType,[credits])!;int[] ranked=[17,18,19,tail]; if(fairness)run.Invoke(instance,[owner,ranked]); else for(int k=0;k<4;k++)ranked[k]=(int)legacy.Invoke(instance,[k,cycle%64==0&&ready!=0])!;
            string Hex(long x)=>unchecked((uint)x).ToString("x8");writer.WriteLine(string.Join(" ",new[]{Hex(owner),Hex(credits[0]),Hex(credits[1]),Hex(credits[2]),Hex(credits[3]),Hex(tail),fairness?"1":"0",cycle.ToString("x16"),ready.ToString("x"),Hex(ranked[0]),Hex(ranked[1]),Hex(ranked[2]),Hex(ranked[3])}));
        }
        Console.WriteLine("12000 exact captured ranking method observations: "+output);return;
    }
    static string AuditHash(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    var result=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.credit-ranking-audit/v1",status="source-fragment-observation",admissionSha256=AuditHash(admission),smtSha256=AuditHash(smt),cases,duplicateTailCases,observation="For owner 0..3 the method writes only ranked[0..2]; ranked[3] remains caller-provided. The caller uses stackalloc and reads four positions. No assumption is made about observed runtime stack contents.",limitation="The audit invokes the captured source method on initialized arrays, not a complete scheduler cycle or a claim about runtime stack contents."}));
    using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(result);
    Console.WriteLine($"Credit ranking audit PASS: {cases} cases, {duplicateTailCases} duplicate-tail cases; {output}");return;
}
if(args.Length==6 && args[0]=="--bank-pressure-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");
    var tempRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar;
    foreach(var path in args.Skip(4).Take(2)){var full=Path.GetFullPath(path);if(!full.StartsWith(tempRoot,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Outputs must be inside TEMP.");for(var d=new DirectoryInfo(Path.GetDirectoryName(full)!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output path unsupported.");}
    var inputs=args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();static string BankHash(byte[] x)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(x)).ToLowerInvariant();
    var identity=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");const string head="1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
    HwValidatedDesign BuildBank(byte[][] files)=>BridgeHwirBankPressure.Compile(files[0],files[1],files[2],files.Select(BankHash).ToArray(),head,identity);
    var design=BuildBank(inputs);
    foreach(var mutation in new[]{(1,"OutstandingLoad = 2","OutstandingLoad = 3"),(2,"score++;","score--;" )}){var copy=inputs.ToArray();copy[mutation.Item1]=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(copy[mutation.Item1]).Replace(mutation.Item2,mutation.Item3,StringComparison.Ordinal));Require(!copy[mutation.Item1].AsSpan().SequenceEqual(inputs[mutation.Item1]),"Bank-pressure mutation changes source");try{BuildBank(copy);throw new InvalidOperationException("Changed bank pressure source accepted");}catch(InvalidDataException){}}
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);using(var f=new FileStream(args[4],FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(mlir);
    CompilationStageRecord[] stages=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Combinational scoreboard snapshot projection."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not run RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"Candidate only."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.bank-pressure-candidate/v1",status="unqualified",sourceInputs=inputs.Select((b,i)=>new{path=Path.GetFullPath(args[i+1]),sha256=BankHash(b)}),scope="32 externally supplied scoreboard entries; no scoreboard state or scheduler timing."}));
    var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,BankHash(mlir)),new("bank-pressure-candidate",StudioArtifactKind.CandidateRunProvenance,"bank-pressure-candidate.json",note,BankHash(note))};
    var request=new StudioCompilerPublicationRequest("hybridcpu-smt-bank-pressure","SMT bank pressure (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),stages,Supplements:supplements,SourceDigest:BankHash(inputs[2]));Directory.CreateDirectory(args[5]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[5]);Console.WriteLine("Bank pressure candidate: "+publication.StableManifestPath);return;
}
if(args.Length is 6 or 7 && args[0]=="--pressure-order-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");
    var tempRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar;
    foreach(var path in args.Skip(4).Take(2)){var full=Path.GetFullPath(path);if(!full.StartsWith(tempRoot,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Outputs must be inside TEMP.");for(var d=new DirectoryInfo(Path.GetDirectoryName(full)!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output path unsupported.");}
    var inputs=args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();string HashPressure(byte[] x)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(x)).ToLowerInvariant();
    var identity=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");const string head="1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
    HwValidatedDesign Build(byte[] source)=>BridgeHwirPressureOrder.Compile(source,inputs[1],inputs[2],[HashPressure(source),HashPressure(inputs[1]),HashPressure(inputs[2])],head,identity);
    var design=Build(inputs[0]);var mutant=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(inputs[0]).Replace("legalPressure[j] < legalPressure[i]","legalPressure[j] <= legalPressure[i]",StringComparison.Ordinal));Require(!mutant.AsSpan().SequenceEqual(inputs[0]),"sort comparison mutation changes source");try{Build(mutant);throw new InvalidOperationException("Changed pressure comparison accepted");}catch(InvalidDataException){}
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);using(var f=new FileStream(args[4],FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(mlir);
    CompilationStageRecord[] stages=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Syntax-anchored source fragment."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Four collected candidates, bounded pressure."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not run RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"Candidate only."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.pressure-order-candidate/v1",status="unqualified",sourceInputs=inputs.Select((b,i)=>new{path=Path.GetFullPath(args[i+1]),sha256=HashPressure(b)}),scope="Four pre-collected candidates; pressure 0..32; exchange sort may reorder equal keys; no nomination or stateful scheduling."}));
    var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HashPressure(mlir)),new("pressure-order-candidate",StudioArtifactKind.CandidateRunProvenance,"pressure-order-candidate.json",note,HashPressure(note))};
    if(args.Length==7){var run=new DirectoryInfo(args[6]);for(var d=run;d is not null;d=d.Parent)if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run directory.");byte[] ReadPressure(string name,long limit){var f=new FileInfo(Path.Combine(run.FullName,name));if(!f.Exists||f.Length is < 1||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadPressure("receipt.json",65536);using var receiptDoc=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=receiptDoc.RootElement;var rtl=ReadPressure("sort.sv",2_000_000);var vectors=ReadPressure("vectors.txt",2_000_000);var tb=ReadPressure("tb.sv",100_000);var oracle=ReadPressure("Program.cs",100_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.pressure-order-run/v1"||receipt.GetProperty("cases").GetInt32()!=6250||receipt.GetProperty("mlirSha256").GetString()!=HashPressure(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HashPressure(rtl)||receipt.GetProperty("vectorsSha256").GetString()!=HashPressure(vectors)||receipt.GetProperty("testbenchSha256").GetString()!=HashPressure(tb)||receipt.GetProperty("oracleSha256").GetString()!=HashPressure(oracle)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(inputs.Select(HashPressure)))throw new InvalidDataException("Pressure-order run identities differ.");
        var evidence=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-pressure-run/v1",status="unattested-candidate",scope="Caller-provided hashes match; publisher did not execute or attest this source-fragment comparison.",receipt=receipt.Clone()}));var vectorJson=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.pressure-order-vectors/v1",vectors=new UTF8Encoding(false,true).GetString(vectors),testbench=new UTF8Encoding(false,true).GetString(tb),oracle=new UTF8Encoding(false,true).GetString(oracle)}));supplements.Add(new("pressure-candidate-rtl",StudioArtifactKind.SystemVerilog,"pressure-candidate.sv",rtl,HashPressure(rtl)));supplements.Add(new("pressure-run-receipt",StudioArtifactKind.CandidateRunProvenance,"pressure-run-receipt.json",evidence,HashPressure(evidence)));supplements.Add(new("pressure-run-vectors",StudioArtifactKind.CandidateRunProvenance,"pressure-run-vectors.json",vectorJson,HashPressure(vectorJson)));}
    var request=new StudioCompilerPublicationRequest("hybridcpu-smt-pressure-order","SMT pressure ordering (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),stages,Supplements:supplements,SourceDigest:HashPressure(inputs[0]));Directory.CreateDirectory(args[5]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[5]);Console.WriteLine("Pressure candidate: "+publication.StableManifestPath);return;
}
if (((args.Length == 10 || args.Length == 12) && args[0] == "--admission-decision-mlir") || ((args.Length is >= 10 and <= 14 or 16) && args[0] == "--two-admission-mlir") || ((args.Length is 10 or 11 or 12 or 13 or 14 or 16) && args[0] == "--four-admission-mlir") || ((args.Length is 10 or 12) && args[0] is "--ordered-admission-mlir" or "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir"))
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");var temp=Path.GetFullPath(Path.GetTempPath());foreach(var output in args.Skip(8).Take(2)){if(!Path.GetFullPath(output).StartsWith(temp,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Outputs must be in TEMP.");for(var d=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(output))!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output ancestor unsupported.");}
    bool useSemanticShards=args.Length==16 && Directory.Exists(args[14]);
    var sources=args.Skip(1).Take(7).Select(File.ReadAllBytes).ToArray();static string HD(byte[] b)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();var toolchain=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");const string commit="1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
    if(args.Length<12||!Directory.Exists(args[11]))throw new InvalidDataException("Admission projections require a captured-source inventory directory at argument 11.");
    var capturedRoot=Path.GetFullPath(args[11]);var capturedReport=Path.Combine(capturedRoot,"hybridcpu-debug-member-dependencies-v3.json");
    string? CapturedCscCrosscheck(string root){var path=Path.GetFullPath(Path.Combine(root,"..","..","exact-target-compilation-v1","csc-argv-crosscheck.json"));return File.Exists(path)?path:null;}
    var capturedCscCrosscheck=CapturedCscCrosscheck(capturedRoot);
    var capturedInventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(capturedRoot,"hybridcpu-debug-source-coverage-index-v40.json")),capturedReport,Path.Combine(capturedRoot,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(capturedRoot,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(capturedRoot,"hybridcpu-debug-msbuild-import-graph-v1.json"),capturedCscCrosscheck);
    var capturedBundle=InventoryEvidenceValidator.CreateCapturedSources(capturedInventory,capturedReport);using var capturedDocument=System.Text.Json.JsonDocument.Parse(capturedBundle);using var capturedInventoryDocument=System.Text.Json.JsonDocument.Parse(capturedInventory);
    var capturedIdentityByPath=capturedInventoryDocument.RootElement.GetProperty("capturedSourceFiles").EnumerateArray().ToDictionary(x=>x.GetProperty("path").GetString()!,StringComparer.OrdinalIgnoreCase);
    for(int i=0;i<sources.Length;i++){string path=Path.GetFullPath(args[i+1]);if(!capturedIdentityByPath.TryGetValue(path,out var identity)||identity.GetProperty("sha256").GetString()!=HD(sources[i])||identity.GetProperty("length").GetInt64()!=sources[i].LongLength)throw new InvalidDataException("Inventory does not capture current admission input: "+path);}
    var modelSourceInputs=new List<object>();
    byte[] CapturedModelSource(string relative)
    {
        string suffix=relative.Replace('\\','/');var matches=capturedDocument.RootElement.GetProperty("files").EnumerateArray().Where(x=>x.GetProperty("path").GetString()!.Replace('\\','/').EndsWith("/HybridCPU_ISE/"+suffix,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(matches.Length!=1)throw new InvalidDataException("Expected exactly one captured model source: "+relative);
        var entry=matches[0];var path=entry.GetProperty("path").GetString()!;var bytes=entry.GetProperty("bytes").GetBytesFromBase64();
        if(!capturedIdentityByPath.TryGetValue(path,out var identity)||identity.GetProperty("length").GetInt64()!=bytes.LongLength||identity.GetProperty("sha256").GetString()!=HD(bytes))throw new InvalidDataException("Captured model source identity differs: "+relative);
        var live=new FileInfo(path);if(!live.Exists||(live.Attributes&FileAttributes.ReparsePoint)!=0||live.Length!=bytes.Length)throw new InvalidDataException("Captured model source is missing or linked: "+relative);using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant()!=HD(bytes))throw new InvalidDataException("Captured model source is stale: "+relative);
        modelSourceInputs.Add(new{path=Path.GetFullPath(path),length=bytes.LongLength,sha256=HD(bytes)});
        return bytes;
    }
    var guardSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Safety\SafetyVerifier.SmtLegality.cs");var guardsSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Safety\SafetyVerifier.Guards.cs");
    var certificateSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Certificates\BundleResourceCertificate4Way.cs");var admissionMetadata=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Metadata\MicroOpAdmissionMetadata.cs");
    var scoreboardSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Scheduling\Scoreboard\MicroOpScheduler.Scoreboard.cs");var infrastructureSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Scheduling\MicroOpScheduler.Infrastructure.cs");
    var loadStoreSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\MicroOps\Memory\MicroOp.LoadStore.cs");var atomicSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\MicroOps\Types\MicroOp.Misc.cs");var occupancySource=CapturedModelSource(@"CloseToHSL\Core\Memory\IHardwareOccupancyInput.cs");
    var assistSource=CapturedModelSource(@"CloseToHSL\Core\Pipeline\Assist\Runtime\MicroOpScheduler.Assist.cs");
    var a=BridgeHwirClassAdmission.Compile(sources[1],sources[2],sources[3],[HD(sources[1]),HD(sources[2]),HD(sources[3])],commit,toolchain);var cap=BridgeHwirClassCapacity.Compile(sources[4],sources[3],[HD(sources[4]),HD(sources[3])],commit,toolchain);var stageA=BridgeHwirClassCapacity.AttachToStageA(a,cap);
    var stageB=BridgeHwirLaneMaterialization.Compile(sources[1],sources[5],sources[3],sources[6],[HD(sources[1]),HD(sources[5]),HD(sources[3]),HD(sources[6])],commit,toolchain);
    var guardPlane=BridgeHwirSmtLegalityGuardPlane.Compile(guardSource,guardsSource,toolchain);var certificatePredicate=BridgeHwirSmtCertificatePredicate.Compile(certificateSource,admissionMetadata,toolchain);
    var outerGate=BridgeHwirSmtOuterGate.Compile(sources[1],sources[3],scoreboardSource,infrastructureSource,loadStoreSource,atomicSource,occupancySource,sources[2],[HD(sources[1]),HD(sources[3]),HD(scoreboardSource),HD(infrastructureSource),HD(loadStoreSource),HD(atomicSource),HD(occupancySource),HD(sources[2])],commit,toolchain);
    var design=BridgeHwirAdmissionDecision.Compile(sources[0],HD(sources[0]),stageA,stageB,guardPlane,certificatePredicate,outerGate,commit,sources[4],HD(sources[4]));
    if(args[0] is "--two-admission-mlir" or "--four-admission-mlir" or "--ordered-admission-mlir" or "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir")
    {
        var one=design; bool four=args[0] is "--four-admission-mlir" or "--ordered-admission-mlir" or "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir";
        HwValidatedDesign CompileOrdered(byte[] source)=>four?BridgeHwirTwoCandidateAdmission.CompileFour(source,sources[2],sources[4],sources[3],[HD(source),HD(sources[2])],one,commit,args[0] is "--nomination-repeat-mlir" or "--attempt-gates-mlir"):BridgeHwirTwoCandidateAdmission.Compile(source,sources[2],[HD(source),HD(sources[2])],one,commit);
        design=CompileOrdered(sources[0]);
        var originalSmtText=Encoding.UTF8.GetString(sources[0]);
        void RejectMutation(string before,string after,string description)
        {
            var changed=Encoding.UTF8.GetBytes(originalSmtText.Replace(before,after,StringComparison.Ordinal));
            Require(!changed.AsSpan().SequenceEqual(sources[0]),description+" mutation changes source");
            try{CompileOrdered(changed);}
            catch(InvalidDataException){return;}
            throw new InvalidOperationException(description+" mutation was accepted");
        }
        RejectMutation("bundleOccupancy |= (byte)(1 << lane);","bundleOccupancy &= (byte)(1 << lane);","occupancy update");
        RejectMutation("candidate.Placement.PinningKind == SlotPinningKind.ClassFlexible","candidate.Placement.PinningKind != SlotPinningKind.ClassFlexible","replay guard");
        RejectMutation("result[lane] = candidate;","if (candidate.IsMemoryOp) continue; result[lane] = candidate;","inserted early exit");
        RejectMutation("if (candidate == null) continue;","if (candidate == null) continue; if (candidate.IsMemoryOp) continue;","inserted iteration gate");
        RejectMutation("SmtInjectionsCount++;\r\n                    realInjectedCount++;","realInjectedCount++;\r\n                    SmtInjectionsCount++;","update ordering");
        if(four){var wrongWidth=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[2]).Replace("SMT_WAYS = 4;","SMT_WAYS = 2;",StringComparison.Ordinal));Require(!wrongWidth.AsSpan().SequenceEqual(sources[2]),"SMT width mutation changes source");try{BridgeHwirTwoCandidateAdmission.CompileFour(sources[0],wrongWidth,sources[4],sources[3],[HD(sources[0]),HD(wrongWidth)],one,commit);throw new InvalidOperationException("Changed SMT width accepted");}catch(InvalidDataException){}}
        var formatted=Encoding.UTF8.GetBytes(originalSmtText.Replace("result[lane] = candidate;","result [ lane ] = candidate ;",StringComparison.Ordinal));
        Require(!formatted.AsSpan().SequenceEqual(sources[0]),"formatting mutation changes source");
        _=CompileOrdered(formatted);
    }
    if(args[0] is "--ordered-admission-mlir" or "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir"){var ordering=BridgeHwirPressureOrder.Compile(sources[0],sources[2],sources[1],[HD(sources[0]),HD(sources[2]),HD(sources[1])],commit,toolchain);design=BridgeHwirOrderedAdmission.Compile(ordering,design,guardPlane,perAttemptGates:args[0]=="--attempt-gates-mlir");}
    if(args[0] is "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir"){var score=BridgeHwirBankPressure.Compile(sources[0],sources[2],sources[1],[HD(sources[0]),HD(sources[2]),HD(sources[1])],commit,toolchain);design=BridgeHwirBankPressure.AttachToOrderedAdmission(sources[0],sources[2],sources[1],commit,score,design);}
    if(args[0] is "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir")
    {
        var scored=design;
        design=BridgeHwirCandidateCollection.Compile(sources[0],sources[2],sources[1],commit,scored);
        var changed=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("legalVts[legalCount] = vt;", "legalVts[legalCount] = 0;", StringComparison.Ordinal));
        Require(!changed.AsSpan().SequenceEqual(sources[0]),"Collection mutation changes source");
        try{BridgeHwirCandidateCollection.Compile(changed,sources[2],sources[1],commit,scored);throw new InvalidOperationException("Changed collection source accepted");}catch(InvalidDataException){}
    }
    if(args[0] is "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir")
    {
        var collected=design;design=BridgeHwirSmtRanking.Compile(sources[0],sources[2],sources[1],assistSource,commit,collected,includeCollectedHierarchy:true);
        var changed=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[1]).Replace("_fairnessCredits[b] > _fairnessCredits[a]", "_fairnessCredits[b] < _fairnessCredits[a]", StringComparison.Ordinal));
        Require(!changed.AsSpan().SequenceEqual(sources[1]),"Ranking mutation changes source");
        try{BridgeHwirSmtRanking.Compile(sources[0],sources[2],changed,assistSource,commit,collected,includeCollectedHierarchy:true);throw new InvalidOperationException("Changed ranking source accepted");}catch(InvalidDataException){}
        var changedConsumer=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("int vt = vtOrder[i];", "int vt = vtOrder[i] + 1;", StringComparison.Ordinal));
        Require(!changedConsumer.AsSpan().SequenceEqual(sources[0]),"Rank consumer mutation changes source");
        try{BridgeHwirSmtRanking.Compile(changedConsumer,sources[2],sources[1],assistSource,commit,collected,includeCollectedHierarchy:true);throw new InvalidOperationException("Changed rank consumer accepted");}catch(InvalidDataException){}
    }
    if(args[0] is "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir") design=BridgeHwirFairnessUpdate.Compile(sources[0],sources[2],sources[1],commit,design,args[0] is "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir",args[0] is "--nomination-repeat-mlir" or "--attempt-gates-mlir");
    var alteredCapacity=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[4]).Replace("AluOccupied++;", "AluOccupied--;",StringComparison.Ordinal));Require(!alteredCapacity.AsSpan().SequenceEqual(sources[4]),"occupancy mutation changes source");
    try{BridgeHwirAdmissionDecision.Compile(sources[0],HD(sources[0]),stageA,stageB,guardPlane,certificatePredicate,outerGate,commit,alteredCapacity,HD(alteredCapacity));throw new InvalidOperationException("Changed capacity increment accepted");}catch(InvalidDataException){}
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);using(var file=new FileStream(args[8],FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection and external gate inputs."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,args[0]=="--attempt-gates-mlir" ? "Per-attempt external legality and outer gates after sorting; no internal gate refresh." : args[0]=="--nomination-repeat-mlir" ? "VT-aware admission suppresses repeats after commit; legality and other state remain external." : args[0]=="--nomination-admission-mlir" ? "Typed candidate commits update nomination flags and fairness, with duplicate VT guarded; external legality and state." : args[0]=="--fairness-admission-mlir" ? "External post-admission flags and combinational fairness credit next-state with ranked admission." : args[0]=="--ranked-admission-mlir" ? "Credit/TDM ranking, candidate collection and admission; unwritten credit tail and state external." : args[0]=="--collected-admission-mlir" ? "Ranked ready-candidate collection, scoreboard pressure and admission; external ranking and state." : args[0]=="--scored-admission-mlir" ? "Scoreboard pressure, ordering and four candidate projections; external scoreboard snapshot and gates." : args[0]=="--ordered-admission-mlir" ? "Pressure ordering and four candidate projections; external gates and state." : args[0]=="--four-admission-mlir" ? "Four ordered candidate projections with presence; external gates and state." : args[0]=="--two-admission-mlir" ? "Two ordered candidate projections; external gates and state." : "One candidate A/B decision only."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No stateful scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.admission-decision-candidate/v1",status="unqualified",sourceInputs=sources.Select((b,i)=>new{path=Path.GetFullPath(args[i+1]),length=b.LongLength,sha256=HD(b)}).Concat(modelSourceInputs).ToArray(),scope=args[0]=="--attempt-gates-mlir" ? "Per-attempt external legality and outer gates after sorting; no internal gate refresh." : args[0]=="--nomination-repeat-mlir" ? "VT-aware admission suppresses repeats after commit; legality and other state remain external." : args[0]=="--nomination-admission-mlir" ? "Typed candidate commits update nomination flags and fairness, with duplicate VT guarded; external legality and state." : args[0]=="--fairness-admission-mlir" ? "External post-admission flags and combinational fairness credit next-state with ranked admission." : args[0]=="--ranked-admission-mlir" ? "Credit/TDM ranking with explicit unwritten stack tail, candidate collection, scoreboard pressure, sorting and admission. Legality and other state remain external; repeated attempts do not refresh gates." : args[0]=="--collected-admission-mlir" ? "Ranked ready non-owner candidate collection accepts repeated and out-of-range 32-bit rank values; bank extraction, scoreboard snapshot pressure, sorting and Stage A/B projections are combinational. Caller supplies ranking, scoreboard snapshot, legality and outer gates per VT and owns state and side effects; repeated VT decisions do not refresh external gates between attempts." : args[0]=="--scored-admission-mlir" ? "Scoreboard snapshot pressure and sorting of a pre-collected prefix of up to four candidates followed by Stage A/B projections; caller owns candidate collection, refreshed legality, outer gates, registers and other scheduler side effects." : args[0]=="--ordered-admission-mlir" ? "Pressure sorting of a pre-collected prefix of up to four candidates and Stage A/B projections with forwarded state; caller supplies bounded pressures, externally refreshed legality and outer gates and owns registers and other scheduler side effects." : args[0]=="--four-admission-mlir" ? "Four ordered candidate Stage A/B projections with presence, forwarded occupancy, capacity, budgets, count and replay lanes; caller supplies externally refreshed legality and outer gates and owns registers, other scheduler side effects and candidate ordering." : args[0]=="--two-admission-mlir" ? "Two ordered candidate Stage A/B projections and forwarded occupancy, capacity, budgets, count and replay lanes; caller supplies externally refreshed legality and outer gates and owns registers, other scheduler side effects and iteration." : "One candidate Stage A/B decision and occupancy/capacity next values; caller owns iteration and registers; legality and outer gates are external."}));var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HD(mlir)),new("admission-candidate",StudioArtifactKind.CandidateRunProvenance,"admission-candidate.json",note,HD(note))};
    if(args.Length==12 && args[0]=="--admission-decision-mlir"){string run=Path.GetFullPath(args[10]);if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run directory.");byte[] ReadRun(string name,long limit){var f=new FileInfo(Path.Combine(run,name));if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadRun("receipt.json",65536);using var document=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=document.RootElement;var rtl=ReadRun("admission.sv",4_000_000);var wave=ReadRun("admission.vcd",32_000_000);var vectors=ReadRun("vectors.txt",8_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.admission-decision-windows-run/v1"||receipt.GetProperty("cases").GetInt32()!=12000||receipt.GetProperty("mlirSha256").GetString()!=HD(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HD(rtl)||receipt.GetProperty("waveformSha256").GetString()!=HD(wave)||receipt.GetProperty("vectorsSha256").GetString()!=HD(vectors)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HD)))throw new InvalidDataException("Admission run identities differ.");var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest comparison.",receipt=receipt.Clone()}));supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HD(rtl)));supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HD(wave)));supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HD(imported)));
        var eng=Path.GetFullPath(args[11]);var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");var cscPath=CapturedCscCrosscheck(eng);var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"),cscPath);var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath);var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json"));InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HD(inventory)));supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HD(sourceBundle)));supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HD(dependencies)));if(cscPath is not null){var cscBytes=File.ReadAllBytes(cscPath);supplements.Add(new("captured-csc-argv-crosscheck",StudioArtifactKind.CandidateRunProvenance,"csc-argv-crosscheck.json",cscBytes,HD(cscBytes)));}}
    if(args.Length==12 && (args[0] is "--ordered-admission-mlir" or "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir") && Directory.Exists(args[11]))
    {
        var eng=Path.GetFullPath(args[11]); var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");
        var cscPath=CapturedCscCrosscheck(eng);var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"),cscPath);
        using(var index=System.Text.Json.JsonDocument.Parse(inventory)) { var identities=index.RootElement.GetProperty("capturedSourceFiles").EnumerateArray().ToDictionary(x=>x.GetProperty("path").GetString()!,StringComparer.OrdinalIgnoreCase); for(int i=0;i<sources.Length;i++){var path=Path.GetFullPath(args[i+1]);if(!identities.TryGetValue(path,out var identity)||identity.GetProperty("sha256").GetString()!=HD(sources[i]))throw new InvalidDataException("Inventory does not capture current projection input: "+path);} }
        var capture=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath); var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json")); InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HD(inventory))); supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",capture,HD(capture))); supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HD(dependencies)));if(cscPath is not null){var cscBytes=File.ReadAllBytes(cscPath);supplements.Add(new("captured-csc-argv-crosscheck",StudioArtifactKind.CandidateRunProvenance,"csc-argv-crosscheck.json",cscBytes,HD(cscBytes)));}
    }
    if(args.Length>=11 && args[0]=="--two-admission-mlir"){string run=Path.GetFullPath(args[10]);if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid two-candidate run directory.");
        byte[] ReadEvidence(string name,long limit){var f=new FileInfo(Path.Combine(run,name));if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid two-candidate run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadEvidence("receipt.json",65536);using var doc=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=doc.RootElement;var rtl=ReadEvidence("two.sv",4_000_000);var vectors=ReadEvidence("model-directed.jsonl",32_000_000);var testbench=ReadEvidence("model-directed_tb.sv",1_000_000);var sourceRecord=ReadEvidence("copied-source-sha256.json",4_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.two-admission-model-run/v1"||receipt.GetProperty("cases").GetInt32()!=12000||receipt.GetProperty("mlirSha256").GetString()!=HD(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HD(rtl)||receipt.GetProperty("observationsSha256").GetString()!=HD(vectors)||receipt.GetProperty("testbenchSha256").GetString()!=HD(testbench)||receipt.GetProperty("sourceRecordSha256").GetString()!=HD(sourceRecord)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HD)))throw new InvalidDataException("Two-candidate run identities differ.");
        var lines=new UTF8Encoding(false,true).GetString(vectors).Replace("\r\n","\n",StringComparison.Ordinal).TrimEnd('\n').Split('\n');if(lines.Length!=12000||lines.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Two-candidate observations are incomplete.");
        var observationJson=Encoding.UTF8.GetBytes("["+string.Join(",",lines)+"]");using(var parsed=System.Text.Json.JsonDocument.Parse(observationJson))if(parsed.RootElement.GetArrayLength()!=12000)throw new InvalidDataException("Invalid two-candidate observations.");
        var testbenchJson=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.testbench-source/v1",sha256=HD(testbench),text=new UTF8Encoding(false,true).GetString(testbench)}));
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-two-admission-model-run/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest the model comparison. Full scheduler and timing are outside scope.",receipt=receipt.Clone()}));
        supplements.Add(new("two-candidate-rtl",StudioArtifactKind.SystemVerilog,"two-candidate.sv",rtl,HD(rtl)));if(!useSemanticShards)supplements.Add(new("two-candidate-model-observations",StudioArtifactKind.CandidateRunProvenance,"two-candidate-model.json",observationJson,HD(observationJson)));supplements.Add(new("two-candidate-model-testbench",StudioArtifactKind.CandidateRunProvenance,"two-candidate-model-testbench.json",testbenchJson,HD(testbenchJson)));supplements.Add(new("two-candidate-source-record",StudioArtifactKind.CandidateRunProvenance,"two-candidate-source-record.json",sourceRecord,HD(sourceRecord)));supplements.Add(new("two-candidate-model-receipt",StudioArtifactKind.CandidateRunProvenance,"two-candidate-model-receipt.json",imported,HD(imported)));}
    if(args.Length>=11 && args[0]=="--four-admission-mlir"){
        var run=new DirectoryInfo(args[10]);for(var d=run;d is not null;d=d.Parent)if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid or linked four-candidate run directory.");
        byte[] ReadFour(string name,long limit){var f=new FileInfo(Path.Combine(run.FullName,name));if(!f.Exists||f.Length is < 1||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid four-candidate artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadFour("receipt.json",65536);using var doc=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=doc.RootElement;var rtl=ReadFour("four.sv",4_000_000);var vectors=ReadFour("model.jsonl",32_000_000);var testbench=ReadFour("model_tb.sv",1_000_000);var sourceRecord=ReadFour("copied-source-sha256.json",4_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.four-admission-model-run/v1"||receipt.GetProperty("cases").GetInt32()!=12000||receipt.GetProperty("mlirSha256").GetString()!=HD(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HD(rtl)||receipt.GetProperty("observationsSha256").GetString()!=HD(vectors)||receipt.GetProperty("testbenchSha256").GetString()!=HD(testbench)||receipt.GetProperty("sourceRecordSha256").GetString()!=HD(sourceRecord)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HD)))throw new InvalidDataException("Four-candidate run identities differ.");
        var lines=new UTF8Encoding(false,true).GetString(vectors).Replace("\r\n","\n",StringComparison.Ordinal).TrimEnd('\n').Split('\n');if(lines.Length!=12000||lines.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Four-candidate observations are incomplete.");var observations=Encoding.UTF8.GetBytes("["+string.Join(",",lines)+"]");using(var parsed=System.Text.Json.JsonDocument.Parse(observations))if(parsed.RootElement.GetArrayLength()!=12000)throw new InvalidDataException("Invalid four-candidate observations.");
        var testbenchJson=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.testbench-source/v1",sha256=HD(testbench),text=new UTF8Encoding(false,true).GetString(testbench)}));var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-four-admission-model-run/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest the model comparison. Full scheduler and timing are outside scope.",receipt=receipt.Clone()}));
        supplements.Add(new("four-candidate-rtl",StudioArtifactKind.SystemVerilog,"four-candidate.sv",rtl,HD(rtl)));supplements.Add(new("four-candidate-model-observations",StudioArtifactKind.CandidateRunProvenance,"four-candidate-model.json",observations,HD(observations)));supplements.Add(new("four-candidate-model-testbench",StudioArtifactKind.CandidateRunProvenance,"four-candidate-model-testbench.json",testbenchJson,HD(testbenchJson)));supplements.Add(new("four-candidate-source-record",StudioArtifactKind.CandidateRunProvenance,"four-candidate-source-record.json",sourceRecord,HD(sourceRecord)));supplements.Add(new("four-candidate-model-receipt",StudioArtifactKind.CandidateRunProvenance,"four-candidate-model-receipt.json",imported,HD(imported)));}
    if(args.Length>=12 && (args[0] is "--two-admission-mlir" or "--four-admission-mlir" or "--ordered-admission-mlir" or "--scored-admission-mlir" or "--collected-admission-mlir" or "--ranked-admission-mlir" or "--fairness-admission-mlir" or "--nomination-admission-mlir" or "--nomination-repeat-mlir" or "--attempt-gates-mlir") && !Directory.Exists(args[11])){
        var manifestPath=Path.GetFullPath(args[11]);var info=new FileInfo(manifestPath);if(!info.Exists||info.Length>4_194_304||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid source inventory manifest.");
        var root=Path.GetDirectoryName(manifestPath)!;for(var d=new DirectoryInfo(root);d is not null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked inventory path unsupported.");
        using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(manifestPath));var inventoryManifest=doc.RootElement;if(inventoryManifest.GetProperty("schemaVersion").GetString()!="cwstudio.project/v1")throw new InvalidDataException("Unsupported source inventory manifest.");
        byte[] Artifact(string id){var matches=inventoryManifest.GetProperty("artifacts").EnumerateArray().Where(x=>x.GetProperty("id").GetString()==id).ToArray();if(matches.Length!=1)throw new InvalidDataException("Missing or duplicate inventory artifact: "+id);var item=matches[0];var relative=item.GetProperty("relativePath").GetString()!;if(Path.IsPathFullyQualified(relative)||relative.Split('/','\\').Any(x=>x is "" or "." or ".."))throw new InvalidDataException("Invalid inventory artifact path.");var path=Path.GetFullPath(Path.Combine(root,relative));if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Inventory artifact escaped root.");for(var f=new FileInfo(path);f is not null;){if(!f.Exists||(f.Attributes&FileAttributes.ReparsePoint)!=0||f.Length>32L*1024*1024||f.Length!=item.GetProperty("byteLength").GetInt64())throw new InvalidDataException("Invalid inventory artifact identity.");break;}for(var d=new DirectoryInfo(Path.GetDirectoryName(path)!);d is not null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked inventory artifact path unsupported.");var bytes=File.ReadAllBytes(path);if(!string.Equals(HD(bytes),item.GetProperty("sha256").GetString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Inventory artifact hash differs.");return bytes;}
        var inventory=Artifact("source-inventory");var importedCaptureBytes=Artifact("captured-sources");var dependencies=Artifact("source-dependencies");using var inv=System.Text.Json.JsonDocument.Parse(inventory);using var captureDocument=System.Text.Json.JsonDocument.Parse(importedCaptureBytes);if(captureDocument.RootElement.GetProperty("schema").GetString()!="circuitweave.captured-sources/v1"||captureDocument.RootElement.GetProperty("inventorySha256").GetString()!=HD(inventory))throw new InvalidDataException("Captured source inventory identity differs.");
        var files=inv.RootElement.GetProperty("capturedSourceFiles").EnumerateArray().ToArray();if(files.Length>20_000)throw new InvalidDataException("Too many captured sources.");var identities=files.ToDictionary(f=>f.GetProperty("path").GetString()!,StringComparer.OrdinalIgnoreCase);var entries=captureDocument.RootElement.GetProperty("files").EnumerateArray().ToArray();if(entries.Length!=files.Length)throw new InvalidDataException("Captured source count differs.");var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var captureEntry in entries){var path=captureEntry.GetProperty("path").GetString()!;if(!Path.IsPathFullyQualified(path)||!seen.Add(path)||!identities.TryGetValue(path,out var identity))throw new InvalidDataException("Unexpected captured source.");var data=captureEntry.GetProperty("bytes").GetBytesFromBase64();if(data.Length>2*1024*1024||data.LongLength!=identity.GetProperty("length").GetInt64()||HD(data)!=identity.GetProperty("sha256").GetString())throw new InvalidDataException("Captured source bytes differ: "+path);
            var live=new FileInfo(path);if(!live.Exists||(live.Attributes&FileAttributes.ReparsePoint)!=0||live.Length!=data.Length)throw new InvalidDataException("Inventory source is missing, linked or changed: "+path);for(var d=live.Directory;d is not null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked inventory source path unsupported: "+path);using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant()!=HD(data))throw new InvalidDataException("Inventory source is stale: "+path);}
        for(int i=0;i<sources.Length;i++){var path=Path.GetFullPath(args[i+1]);if(!identities.TryGetValue(path,out var identity)||identity.GetProperty("sha256").GetString()!=HD(sources[i]))throw new InvalidDataException("Inventory does not capture current projection input: "+path);}
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HD(inventory)));if(!useSemanticShards){supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",importedCaptureBytes,HD(importedCaptureBytes)));supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HD(dependencies)));}
        if(args.Length>=13){var auditFile=new FileInfo(args[12]);if(!auditFile.Exists||auditFile.Length is < 1 or > 4*1024*1024||(auditFile.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid evaluated graph audit.");for(var d=auditFile.Directory;d is not null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked evaluated graph audit path unsupported.");var auditBytes=File.ReadAllBytes(auditFile.FullName);using var audit=System.Text.Json.JsonDocument.Parse(auditBytes);var auditRoot=audit.RootElement;if(auditRoot.GetProperty("schema").GetString()!="hardwarebridge.evaluated-project-graph/v2"||auditRoot.GetProperty("inventoryAudit").GetProperty("inventorySha256").GetString()!=HD(inventory)||!string.Equals(auditRoot.GetProperty("root").GetString(),inv.RootElement.GetProperty("project").GetString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Evaluated graph and inventory identities differ.");var importedAudit=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-evaluated-graph/v1",status="unattested-candidate",scope="Caller-provided graph identity matches the imported inventory; publisher did not execute or attest the evaluation.",graphSha256=HD(auditBytes),graph=auditRoot.Clone()}));supplements.Add(new("evaluated-graph-audit",StudioArtifactKind.CandidateRunProvenance,"evaluated-graph-audit.json",importedAudit,HD(importedAudit)));
            if(args.Length>=14){var compilerFile=new FileInfo(args[13]);if(!compilerFile.Exists||compilerFile.Length is < 1 or > 4*1024*1024||(compilerFile.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid isolated compiler audit.");for(var d=compilerFile.Directory;d is not null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked compiler audit path unsupported.");var compilerBytes=File.ReadAllBytes(compilerFile.FullName);using var compiler=System.Text.Json.JsonDocument.Parse(compilerBytes);if(compiler.RootElement.GetProperty("schema").GetString()!="hardwarebridge.isolated-csc-audit/v1"||compiler.RootElement.GetProperty("graphSha256").GetString()!=HD(auditBytes))throw new InvalidDataException("Compiler audit and evaluated graph identities differ.");var importedCompiler=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-isolated-csc-audit/v1",status="unattested-candidate",scope="Caller-provided compiler audit cites this graph; publisher did not execute or attest the build.",auditSha256=HD(compilerBytes),audit=compiler.RootElement.Clone()}));supplements.Add(new("isolated-csc-audit",StudioArtifactKind.CandidateRunProvenance,"isolated-csc-audit.json",importedCompiler,HD(importedCompiler)));if(args.Length==16)supplements.AddRange(useSemanticShards ? ImportedSemanticArtifacts.Load(args[14],args[15],HD(inventory),HD(auditBytes),HD(compilerBytes)) : ImportedSemanticArtifacts.LoadCompact(args[14],args[15],HD(inventory),HD(auditBytes),HD(compilerBytes)));}}}
    var request=new StudioCompilerPublicationRequest(args[0]=="--attempt-gates-mlir" ? "hybridcpu-smt-attempt-gates" : args[0]=="--nomination-repeat-mlir" ? "hybridcpu-smt-nomination-repeat" : args[0]=="--nomination-admission-mlir" ? "hybridcpu-smt-nomination-admission" : args[0]=="--fairness-admission-mlir" ? "hybridcpu-smt-fairness-admission" : args[0]=="--ranked-admission-mlir" ? "hybridcpu-smt-ranked-admission" : args[0]=="--collected-admission-mlir" ? "hybridcpu-smt-collected-admission" : args[0]=="--scored-admission-mlir" ? "hybridcpu-smt-scored-admission" : args[0]=="--ordered-admission-mlir" ? "hybridcpu-smt-ordered-admission" : args[0]=="--four-admission-mlir" ? "hybridcpu-smt-four-admission" : args[0]=="--two-admission-mlir" ? "hybridcpu-smt-two-admission" : "hybridcpu-smt-admission-decision",args[0]=="--attempt-gates-mlir" ? "SMT per-attempt gates (candidate)" : args[0]=="--nomination-repeat-mlir" ? "SMT nomination repeat (candidate)" : args[0]=="--nomination-admission-mlir" ? "SMT nomination admission (candidate)" : args[0]=="--fairness-admission-mlir" ? "SMT fairness admission (candidate)" : args[0]=="--ranked-admission-mlir" ? "SMT ranked admission (candidate)" : args[0]=="--collected-admission-mlir" ? "SMT collected admission (candidate)" : args[0]=="--scored-admission-mlir" ? "SMT scored admission (candidate)" : args[0]=="--ordered-admission-mlir" ? "SMT ordered admission (candidate)" : args[0]=="--four-admission-mlir" ? "SMT four candidate admission (candidate)" : args[0]=="--two-admission-mlir" ? "SMT two candidate admission (candidate)" : "SMT candidate admission (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HD(sources[0]));Directory.CreateDirectory(args[9]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[9]);Console.WriteLine("Admission candidate: "+publication.StableManifestPath);return;
}
if ((args.Length == 5 || args.Length == 7) && args[0] == "--class-capacity-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");var temp=Path.GetFullPath(Path.GetTempPath());
    foreach(var output in args.Skip(3).Take(2)){if(!Path.GetFullPath(output).StartsWith(temp,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Outputs must be in TEMP.");for(var d=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(output))!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output ancestor unsupported.");}
    var sources=args.Skip(1).Take(2).Select(File.ReadAllBytes).ToArray();static string HC(byte[] b)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();var toolchain=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");
    var design=BridgeHwirClassCapacity.Compile(sources[0],sources[1],sources.Select(HC).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);
    var mutant=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("free - aliasedOccupied > 0","free - aliasedOccupied >= 0",StringComparison.Ordinal));Require(!mutant.AsSpan().SequenceEqual(sources[0]),"capacity mutation changes source");var changed=sources.ToArray();changed[0]=mutant;
    try{BridgeHwirClassCapacity.Compile(changed[0],changed[1],changed.Select(HC).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);throw new InvalidOperationException("Changed alias guard accepted");}catch(InvalidDataException){}
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);using(var file=new FileStream(args[3],FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Alias-aware class capacity query candidate."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.class-capacity-candidate/v1",status="unqualified",sourceInputs=sources.Select((b,i)=>new{path=Path.GetFullPath(args[i+1]),sha256=HC(b)}).ToArray(),scope="Capacity query only; counters and scheduler state are external."}));
    var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HC(mlir)),new("class-capacity-candidate",StudioArtifactKind.CandidateRunProvenance,"class-capacity-candidate.json",note,HC(note))};
    if(args.Length==7){string run=Path.GetFullPath(args[5]);if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run directory.");byte[] ReadRun(string name,long limit){var f=new FileInfo(Path.Combine(run,name));if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadRun("receipt.json",65536);using var document=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=document.RootElement;var rtl=ReadRun("capacity.sv",2_000_000);var wave=ReadRun("capacity.vcd",32_000_000);var vectors=ReadRun("vectors.txt",8_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.class-capacity-windows-run/v1"||receipt.GetProperty("cases").GetInt32()!=20000||receipt.GetProperty("mlirSha256").GetString()!=HC(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HC(rtl)||receipt.GetProperty("waveformSha256").GetString()!=HC(wave)||receipt.GetProperty("vectorsSha256").GetString()!=HC(vectors)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HC)))throw new InvalidDataException("Capacity run identities differ.");
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest comparison.",receipt=receipt.Clone()}));supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HC(rtl)));supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HC(wave)));supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HC(imported)));
        var eng=Path.GetFullPath(args[6]);var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath);var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json"));InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HC(inventory)));supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HC(sourceBundle)));supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HC(dependencies)));}
    var request=new StudioCompilerPublicationRequest("hybridcpu-class-capacity","Class capacity (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HC(sources[0]));Directory.CreateDirectory(args[4]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[4]);Console.WriteLine("Class capacity candidate: "+publication.StableManifestPath);return;
}
if ((args.Length == 7 || args.Length == 9) && args[0] == "--stage-a-capacity-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");var temp=Path.GetFullPath(Path.GetTempPath());foreach(var output in args.Skip(5).Take(2)){if(!Path.GetFullPath(output).StartsWith(temp,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Outputs must be in TEMP.");for(var d=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(output))!);d is not null;d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output ancestor unsupported.");}
    var sources=args.Skip(1).Take(4).Select(File.ReadAllBytes).ToArray();static string HAC(byte[] b)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();var toolchain=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");
    var a=BridgeHwirClassAdmission.Compile(sources[0],sources[1],sources[2],sources.Take(3).Select(HAC).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);var cap=BridgeHwirClassCapacity.Compile(sources[3],sources[2],[HAC(sources[3]),HAC(sources[2])],"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);var design=BridgeHwirClassCapacity.AttachToStageA(a,cap);
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);using(var file=new FileStream(args[5],FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection and external gate inputs."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Stage A control and alias-aware capacity candidate."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No stateful scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.stage-a-capacity-candidate/v1",status="unqualified",sourceInputs=sources.Select((b,i)=>new{path=Path.GetFullPath(args[i+1]),sha256=HAC(b)}).ToArray(),scope="Stage A control and alias-aware capacity query; capacity state, legality, outer gates and sequential state are external."}));var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HAC(mlir)),new("stage-a-capacity-candidate",StudioArtifactKind.CandidateRunProvenance,"stage-a-capacity-candidate.json",note,HAC(note))};
    if(args.Length==9){string run=Path.GetFullPath(args[7]);if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run directory.");byte[] ReadRun(string name,long limit){var f=new FileInfo(Path.Combine(run,name));if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadRun("receipt.json",65536);using var document=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=document.RootElement;var rtl=ReadRun("stage-a-capacity.sv",2_000_000);var wave=ReadRun("stage-a-capacity.vcd",32_000_000);var vectors=ReadRun("vectors.txt",8_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.stage-a-capacity-windows-run/v1"||receipt.GetProperty("cases").GetInt32()!=12000||receipt.GetProperty("mlirSha256").GetString()!=HAC(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HAC(rtl)||receipt.GetProperty("waveformSha256").GetString()!=HAC(wave)||receipt.GetProperty("vectorsSha256").GetString()!=HAC(vectors)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HAC)))throw new InvalidDataException("Stage A capacity run identities differ.");var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest comparison.",receipt=receipt.Clone()}));supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HAC(rtl)));supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HAC(wave)));supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HAC(imported)));
        var eng=Path.GetFullPath(args[8]);var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath);var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json"));InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HAC(inventory)));supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HAC(sourceBundle)));supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HAC(dependencies)));}
    var request=new StudioCompilerPublicationRequest("hybridcpu-stage-a-capacity","Stage A capacity (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HAC(sources[0]));Directory.CreateDirectory(args[6]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[6]);Console.WriteLine("Stage A capacity candidate: "+publication.StableManifestPath);return;
}
if ((args.Length == 6 || args.Length == 8) && args[0] == "--stage-a-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p)))throw new InvalidDataException("Absolute paths required.");
    var temp=Path.GetFullPath(Path.GetTempPath());if(!Path.GetFullPath(args[4]).StartsWith(temp,StringComparison.OrdinalIgnoreCase)||!Path.GetFullPath(args[5]).StartsWith(temp,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Outputs must be in TEMP.");
    foreach(var output in args.Skip(4).Take(2))for(var dir=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(output))!);dir is not null;dir=dir.Parent)if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked output ancestor unsupported.");
    var sources=args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();static string HA(byte[] b)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var toolchain=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");var design=BridgeHwirClassAdmission.Compile(sources[0],sources[1],sources[2],sources.Select(HA).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);
    var mutant=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("if (!legalityDecision.IsAllowed)","if (legalityDecision.IsAllowed)",StringComparison.Ordinal));Require(!mutant.AsSpan().SequenceEqual(sources[0]),"Stage A mutation changes source");
    var changed=sources.ToArray();changed[0]=mutant;try{BridgeHwirClassAdmission.Compile(changed[0],changed[1],changed[2],changed.Select(HA).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);throw new InvalidOperationException("Changed Stage A legality accepted");}catch(InvalidDataException){}
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);using(var file=new FileStream(args[4],FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection and external gate inputs."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Stage A control ordering candidate."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No stateful scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.stage-a-control-candidate/v1",status="unqualified",sourceInputs=sources.Select((b,i)=>new{path=Path.GetFullPath(args[i+1]),sha256=HA(b)}).ToArray(),scope="Stage A gate ordering and scalar template budget only; capacity, legality and outer-cap decisions are externally supplied."}));
    var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HA(mlir)),new("stage-a-candidate",StudioArtifactKind.CandidateRunProvenance,"stage-a-candidate.json",note,HA(note))};
    if(args.Length==8)
    {
        string run=Path.GetFullPath(args[6]);if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run directory.");
        byte[] ReadRun(string name,long limit){var f=new FileInfo(Path.Combine(run,name));if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadRun("receipt.json",65536);using var document=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=document.RootElement;var rtl=ReadRun("stage-a.sv",2_000_000);var wave=ReadRun("stage-a.vcd",32_000_000);var vectors=ReadRun("vectors.txt",8_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.stage-a-control-windows-run/v1"||receipt.GetProperty("cases").GetInt32()!=12000||receipt.GetProperty("mlirSha256").GetString()!=HA(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HA(rtl)||receipt.GetProperty("waveformSha256").GetString()!=HA(wave)||receipt.GetProperty("vectorsSha256").GetString()!=HA(vectors)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HA)))throw new InvalidDataException("Stage A run identities differ.");
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest comparison.",receipt=receipt.Clone()}));
        supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HA(rtl)));supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HA(wave)));supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HA(imported)));
        var eng=Path.GetFullPath(args[7]);var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath);var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json"));InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HA(inventory)));supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HA(sourceBundle)));supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HA(dependencies)));
    }
    var request=new StudioCompilerPublicationRequest("hybridcpu-stage-a-control","Stage A control (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HA(sources[0]));Directory.CreateDirectory(args[5]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[5]);Console.WriteLine("Stage A control candidate: "+publication.StableManifestPath);return;
}
if ((args.Length == 7 || args.Length == 9) && args[0] == "--stage-b-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    var temp=Path.GetFullPath(Path.GetTempPath()); if(!Path.GetFullPath(args[5]).StartsWith(temp,StringComparison.OrdinalIgnoreCase)||!Path.GetFullPath(args[6]).StartsWith(temp,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Outputs must be in TEMP.");
    foreach(var outputPath in args.Skip(5).Take(2)) for(var dir=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);dir is not null;dir=dir.Parent) if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked output ancestor unsupported.");
    var sources=args.Skip(1).Take(4).Select(File.ReadAllBytes).ToArray(); static string HB(byte[] b)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var toolchain=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");
    var design=BridgeHwirLaneMaterialization.Compile(sources[0],sources[1],sources[2],sources[3],sources.Select(HB).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);
    var mutant=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("(permittedLanes & (1 << lane)) == 0","(permittedLanes & (1 << lane)) != 0",StringComparison.Ordinal)); Require(!mutant.AsSpan().SequenceEqual(sources[0]),"Stage B mutation changes source");
    var mutated=sources.ToArray(); mutated[0]=mutant;
    try { BridgeHwirLaneMaterialization.Compile(mutated[0],mutated[1],mutated[2],mutated[3],mutated.Select(HB).ToArray(),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain); throw new InvalidOperationException("Changed Stage B permitted mask accepted"); } catch(InvalidDataException) { }
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);
    using(var file=new FileStream(args[5],FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection and external state inputs."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Class-admitted Stage B combinational candidate."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No stateful scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.stage-b-candidate/v1",status="unqualified",sourceInputs=sources.Select((b,i)=>new {path=Path.GetFullPath(args[i+1]),sha256=HB(b)}).ToArray(),scope="Class-admitted Stage B selection; replay state and previous lane are external inputs; telemetry and Stage A not implemented." }));
    var supplements=new List<StudioSupplementArtifact>{new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HB(mlir)),new("stage-b-candidate",StudioArtifactKind.CandidateRunProvenance,"stage-b-candidate.json",note,HB(note))};
    if(args.Length==9)
    {
        string run=Path.GetFullPath(args[7]); if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run directory.");
        byte[] ReadRun(string name,long limit){var f=new FileInfo(Path.Combine(run,name));if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid run artifact: "+name);return File.ReadAllBytes(f.FullName);}
        var receiptBytes=ReadRun("receipt.json",65536);using var document=System.Text.Json.JsonDocument.Parse(receiptBytes);var receipt=document.RootElement;
        var rtl=ReadRun("stage-b.sv",2_000_000);var wave=ReadRun("stage-b.vcd",32_000_000);var vectors=ReadRun("vectors.txt",8_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.stage-b-windows-run/v1"||receipt.GetProperty("cases").GetInt32()!=20000||receipt.GetProperty("mlirSha256").GetString()!=HB(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HB(rtl)||receipt.GetProperty("waveformSha256").GetString()!=HB(wave)||receipt.GetProperty("vectorsSha256").GetString()!=HB(vectors)||!receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HB))) throw new InvalidDataException("Stage B run identities differ.");
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new {schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest comparison.",receipt=receipt.Clone()}));
        supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HB(rtl)));supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HB(wave)));supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HB(imported)));
        var eng=Path.GetFullPath(args[8]);var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath);var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json"));InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HB(inventory)));supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HB(sourceBundle)));supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HB(dependencies)));
    }
    var request=new StudioCompilerPublicationRequest("hybridcpu-stage-b","Stage B lane materialization (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HB(sources[0]));Directory.CreateDirectory(args[6]);var publication=await new StudioSnapshotPublisher().PublishAsync(request,args[6]);Console.WriteLine("Stage B candidate: "+publication.StableManifestPath);return;
}
if ((args.Length == 4 || args.Length == 6) && args[0] == "--lane-chooser-mlir")
{
    if(args.Skip(1).Any(p=>!Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    var temp=Path.GetFullPath(Path.GetTempPath()); if(!Path.GetFullPath(args[2]).StartsWith(temp,StringComparison.OrdinalIgnoreCase)||!Path.GetFullPath(args[3]).StartsWith(temp,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Outputs must be in TEMP.");
    foreach(var outputPath in args.Skip(2).Take(2)) for(var dir=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);dir is not null;dir=dir.Parent) if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked output ancestor unsupported.");
    var source=File.ReadAllBytes(args[1]); static string HLane(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    var toolchain=new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli");
    var design=BridgeHwirLaneChooser.Compile(source,HLane(source),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);
    var mutant=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(source).Replace("previousLane < 8", "previousLane < 7",StringComparison.Ordinal)); Require(!mutant.AsSpan().SequenceEqual(source),"lane chooser mutation changes source");
    try { BridgeHwirLaneChooser.Compile(mutant,HLane(mutant),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain); throw new InvalidOperationException("Changed replay guard accepted"); } catch(InvalidDataException) { }
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);
    using(var file=new FileStream(args[2],FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection only."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Replay-aware lane chooser candidate."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.lane-chooser-candidate/v1",status="unqualified",sourcePath=Path.GetFullPath(args[1]),sourceSha256=HLane(source),scope="Free-mask selection and replay hint only; no stage admission, hardware state or complete scheduler." }));
    var supplements=new List<StudioSupplementArtifact> { new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HLane(mlir)),new("lane-chooser-candidate",StudioArtifactKind.CandidateRunProvenance,"lane-chooser-candidate.json",note,HLane(note)) };
    if(args.Length==6)
    {
        string run=Path.GetFullPath(args[4]); if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run directory.");
        byte[] ReadRun(string name,long limit) { var f=new FileInfo(Path.Combine(run,name)); if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run artifact: "+name); return File.ReadAllBytes(f.FullName); }
        var receiptBytes=ReadRun("receipt.json",65536); using var document=System.Text.Json.JsonDocument.Parse(receiptBytes); var receipt=document.RootElement;
        var rtl=ReadRun("lane.sv",1_000_000); var wave=ReadRun("lane.vcd",8_000_000); var vectors=ReadRun("vectors.txt",1_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.lane-chooser-windows-run/v1"||receipt.GetProperty("cases").GetInt32()!=7168||receipt.GetProperty("sourceSha256").GetString()!=HLane(source)||
           receipt.GetProperty("mlirSha256").GetString()!=HLane(mlir)||receipt.GetProperty("rtlSha256").GetString()!=HLane(rtl)||receipt.GetProperty("waveformSha256").GetString()!=HLane(wave)||receipt.GetProperty("vectorsSha256").GetString()!=HLane(vectors)) throw new InvalidDataException("Lane chooser run identities differ.");
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest the comparison.",receipt=receipt.Clone() }));
        supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HLane(rtl))); supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HLane(wave))); supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HLane(imported)));
        var eng=Path.GetFullPath(args[5]); var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");
        var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));
        var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath); var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json")); InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HLane(inventory))); supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HLane(sourceBundle))); supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HLane(dependencies)));
    }
    var request=new StudioCompilerPublicationRequest("hybridcpu-replay-lane-chooser","Replay lane chooser (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HLane(source));
    Directory.CreateDirectory(args[3]); var published=await new StudioSnapshotPublisher().PublishAsync(request,args[3]); Console.WriteLine("Lane chooser candidate: "+published.StableManifestPath); return;
}
if ((args.Length == 4 || args.Length == 6) && args[0] == "--slot-class-mask-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    var temp = Path.GetFullPath(Path.GetTempPath());
    if (!Path.GetFullPath(args[2]).StartsWith(temp,StringComparison.OrdinalIgnoreCase) || !Path.GetFullPath(args[3]).StartsWith(temp,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Outputs must be in TEMP.");
    foreach (var outputPath in args.Skip(2).Take(2)) for (var dir = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(outputPath))!); dir is not null; dir = dir.Parent)
        if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor unsupported.");
    var source=File.ReadAllBytes(args[1]); static string H(byte[] b)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var design=BridgeHwirSlotClassMask.Compile(source,H(source),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli"));
    var mutant=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(source).Replace("SlotClass.AluClass        => AluMask", "SlotClass.AluClass        => UnknownMask", StringComparison.Ordinal));
    Require(!mutant.AsSpan().SequenceEqual(source),"slot class mutation changes source");
    try { BridgeHwirSlotClassMask.Compile(mutant,H(mutant),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli")); throw new InvalidOperationException("Changed lane mask binding accepted"); } catch(InvalidDataException) { }
    var mlir=Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);
    using(var file=new FileStream(args[2],FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(mlir);
    CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source syntax projection only."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Static class-to-lane mask candidate."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No scheduler verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.slot-class-mask-candidate/v1",status="unqualified",sourcePath=Path.GetFullPath(args[1]),sourceSha256=H(source),scope="Static lane eligibility only; no scheduler, arbitration, pinning, timing or RTL proof." }));
    var supplements=new List<StudioSupplementArtifact> { new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,H(mlir)),new("slot-class-mask-candidate",StudioArtifactKind.CandidateRunProvenance,"slot-class-mask-candidate.json",note,H(note)) };
    if(args.Length==6)
    {
        string run=Path.GetFullPath(args[4]); if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run directory.");
        byte[] ReadRun(string name,long limit) { var f=new FileInfo(Path.Combine(run,name)); if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run artifact: "+name); return File.ReadAllBytes(f.FullName); }
        var receiptBytes=ReadRun("receipt.json",65536); using var document=System.Text.Json.JsonDocument.Parse(receiptBytes); var receipt=document.RootElement;
        var rtl=ReadRun("mask.sv",1_000_000); var wave=ReadRun("mask.vcd",4_000_000); var vectors=ReadRun("vectors.txt",100_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.slot-class-mask-windows-run/v1" || receipt.GetProperty("cases").GetInt32()!=256 || receipt.GetProperty("sourceSha256").GetString()!=H(source) ||
            receipt.GetProperty("mlirSha256").GetString()!=H(mlir) || receipt.GetProperty("rtlSha256").GetString()!=H(rtl) || receipt.GetProperty("waveformSha256").GetString()!=H(wave) || receipt.GetProperty("vectorsSha256").GetString()!=H(vectors)) throw new InvalidDataException("Slot class run identities differ.");
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest the comparison.",receipt=receipt.Clone() }));
        supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,H(rtl))); supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,H(wave))); supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,H(imported)));
        var eng=Path.GetFullPath(args[5]); var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");
        var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));
        var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath); var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json")); InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,H(inventory))); supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,H(sourceBundle))); supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,H(dependencies)));
    }
    var request=new StudioCompilerPublicationRequest("hybridcpu-slot-class-mask","Slot class lane mask (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:H(source));
    Directory.CreateDirectory(args[3]); var published=await new StudioSnapshotPublisher().PublishAsync(request,args[3]); Console.WriteLine("Slot class mask candidate: "+published.StableManifestPath); return;
}
if (args.Length == 3 && args[0] == "--typed-slot-facts-mlir")
{
    if (!Path.IsPathFullyQualified(args[1]) || !Path.IsPathFullyQualified(args[2])) throw new InvalidDataException("Absolute paths required.");
    var source = File.ReadAllBytes(args[1]);
    static string TypedHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var design = BridgeHwirTypedSlotFacts.Compile(source, TypedHash(source), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"));
    var mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    using var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write, FileShare.None); output.Write(mlir); return;
}
if (args.Length == 7 && args[0] == "--typed-slot-facts-publish")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    static string TypedPublishHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    byte[] source = File.ReadAllBytes(args[1]);
    var design = BridgeHwirTypedSlotFacts.Compile(source, TypedPublishHash(source), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"));
    string runDirectory = Path.GetFullPath(args[2]);
    if (!Directory.Exists(runDirectory) || (File.GetAttributes(runDirectory) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid typed-slot run directory.");
    byte[] ReadTypedRun(string name, long limit) { var f = new FileInfo(Path.Combine(runDirectory, name)); if (!f.Exists || f.Length is < 1 || f.Length > limit || (f.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Missing or invalid typed-slot artifact: " + name); return File.ReadAllBytes(f.FullName); }
    var receiptBytes = ReadTypedRun("run-receipt.json", 1_000_000); using var receiptDoc = System.Text.Json.JsonDocument.Parse(receiptBytes); var receipt = receiptDoc.RootElement;
    if (receipt.GetProperty("schema").GetString() != "circuitweave.typed-slot-facts-rtl-run/v1" || receipt.GetProperty("status").GetString() != "PASS" || receipt.GetProperty("modelHead").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" || receipt.GetProperty("goldenCommit").GetString() != "6946ccab9d888f7dae0a4d8e18480f436138acd9" || receipt.GetProperty("source").GetProperty("sha256").GetString() != TypedPublishHash(source) || receipt.GetProperty("simulation").GetProperty("comparedVectors").GetInt32() != 12002 || receipt.GetProperty("simulation").GetProperty("errors").GetInt32() != 0) throw new InvalidDataException("Typed-slot run receipt does not match the selected source or expected verification scope.");
    byte[] mlir = ReadTypedRun("typed-slot.mlir", 2_000_000), rtl = ReadTypedRun("typed-slot.sv", 4_000_000), vectors = ReadTypedRun("oracle-vectors.txt", 32_000_000), testbench = ReadTypedRun("tb.sv", 32_000_000), simulationLog = ReadTypedRun("simulation.log", 1_000_000);
    foreach (var item in new[] { ("typed-slot.mlir", mlir), ("typed-slot.sv", rtl), ("oracle-vectors.txt", vectors), ("tb.sv", testbench), ("simulation.log", simulationLog) }) if (receipt.GetProperty("artifacts").GetProperty(item.Item1).GetProperty("sha256").GetString() != TypedPublishHash(item.Item2) || receipt.GetProperty("artifacts").GetProperty(item.Item1).GetProperty("byteLength").GetInt64() != item.Item2.LongLength) throw new InvalidDataException("Typed-slot receipt artifact identity differs: " + item.Item1);
    byte[] expectedMlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    if (!mlir.AsSpan().SequenceEqual(expectedMlir)) throw new InvalidDataException("Typed-slot MLIR does not match selected source bytes.");
    byte[] inventory = File.ReadAllBytes(args[4]), typedCaptured = File.ReadAllBytes(args[5]), dependencies = File.ReadAllBytes(args[6]);
    using (var inv = System.Text.Json.JsonDocument.Parse(inventory))
    {
        string sourcePath = Path.GetFullPath(args[1]);
        var record = inv.RootElement.GetProperty("capturedSourceFiles").EnumerateArray().SingleOrDefault(x => string.Equals(x.GetProperty("path").GetString(), sourcePath, StringComparison.OrdinalIgnoreCase));
        if (record.ValueKind == System.Text.Json.JsonValueKind.Undefined || record.GetProperty("sha256").GetString() != TypedPublishHash(source) || record.GetProperty("length").GetInt64() != source.LongLength) throw new InvalidDataException("Selected typed-slot source is not exactly present in the captured inventory.");
    }
    var report = new CompilationStageRecord[] { new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Source-bound Roslyn projection; adapter inputs remain external."), new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Typed slot bundle facts HWIR candidate."), new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "firtool RTL artifact imported with run receipt."), new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "12,002 source-oracle vectors passed in Icarus; no Golden CPU equivalence."), new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "Candidate only; no Verified claim.") };
    var provenance = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema = "circuitweave.typed-slot-facts-candidate/v1", status = "StructuralOnly", scope = receipt.GetProperty("scope").GetString(), sourcePath = Path.GetFullPath(args[1]), sourceSha256 = TypedPublishHash(source), runReceiptSha256 = TypedPublishHash(receiptBytes) }));
    var supplements = new List<StudioSupplementArtifact> { new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlir, TypedPublishHash(mlir)), new("typed-slot-rtl", StudioArtifactKind.SystemVerilog, "typed-slot.sv", rtl, TypedPublishHash(rtl)), new("typed-slot-oracle-vectors", StudioArtifactKind.CandidateRunProvenance, "typed-slot-oracle-vectors.txt", vectors, TypedPublishHash(vectors)), new("typed-slot-testbench", StudioArtifactKind.CandidateRunProvenance, "typed-slot-testbench.sv", testbench, TypedPublishHash(testbench)), new("typed-slot-simulation-log", StudioArtifactKind.CandidateRunProvenance, "typed-slot-simulation.log", simulationLog, TypedPublishHash(simulationLog)), new("typed-slot-run-receipt", StudioArtifactKind.CandidateRunProvenance, "typed-slot-run-receipt.json", receiptBytes, TypedPublishHash(receiptBytes)), new("typed-slot-candidate", StudioArtifactKind.CandidateRunProvenance, "typed-slot-candidate.json", provenance, TypedPublishHash(provenance)), new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, TypedPublishHash(inventory)), new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", typedCaptured, TypedPublishHash(typedCaptured)), new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, TypedPublishHash(dependencies)) };
    var request = new StudioCompilerPublicationRequest("hybridcpu-typed-slot-facts", "HybridCPU typed VLIW slot facts (candidate)", design.CanonicalDigest, design, new HwTargetDescription("portable", "generic", "circt"), report, Supplements: supplements, SourceDigest: TypedPublishHash(source));
    Directory.CreateDirectory(args[3]); var published = await new StudioSnapshotPublisher().PublishAsync(request, args[3]); Console.WriteLine("Typed-slot facts candidate: " + published.StableManifestPath); return;
}
if (args.Length == 13 && args[0] == "--consumed-decoded-bundle-slot-mask-publish")
{
    if (args.Skip(1).Take(5).Concat(args.Skip(6)).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    static string ConsumedPublishHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var publishInputs = args.Skip(1).Take(5).Select(File.ReadAllBytes).ToArray();
    const string publishModelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
    var publishToolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var publishDesign = BridgeHwirConsumedDecodedBundleSlotMask.Compile(publishInputs, publishModelCommit, publishToolchain);
    byte[] consumedInventoryBytes = File.ReadAllBytes(args[8]); byte[] consumedCapturedBytes = File.ReadAllBytes(args[9]); byte[] consumedDependencyBytes = File.ReadAllBytes(args[10]);
    using var consumedInventoryDocument = System.Text.Json.JsonDocument.Parse(consumedInventoryBytes);
    using var consumedCaptureDocument = System.Text.Json.JsonDocument.Parse(consumedCapturedBytes);
    var inventoryFiles = consumedInventoryDocument.RootElement.GetProperty("capturedSourceFiles").EnumerateArray()
        .ToDictionary(e => e.GetProperty("path").GetString()!, e => (Hash: e.GetProperty("sha256").GetString()!, Length: e.GetProperty("length").GetInt64()), StringComparer.OrdinalIgnoreCase);
    var capturedFiles = consumedCaptureDocument.RootElement.GetProperty("files").EnumerateArray()
        .ToDictionary(e => e.GetProperty("path").GetString()!, e => e.GetProperty("bytes").GetBytesFromBase64(), StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i < publishInputs.Length; i++)
    {
        string hash = ConsumedPublishHash(publishInputs[i]);
        string sourcePath = Path.GetFullPath(args[i + 1]);
        if (!inventoryFiles.TryGetValue(sourcePath, out var inventoryRecord) || inventoryRecord.Hash != hash || inventoryRecord.Length != publishInputs[i].LongLength ||
            !capturedFiles.TryGetValue(sourcePath, out byte[]? capturedSource) || ConsumedPublishHash(capturedSource) != hash)
            throw new InvalidDataException("Pinned source bytes are not represented in attached source inventory/capture: " + hash);
    }
    var supplement = new List<StudioSupplementArtifact>();
    void AddConsumedSupplement(string id, StudioArtifactKind kind, string fileName, byte[] bytes) =>
        supplement.Add(new(id, kind, fileName, bytes, ConsumedPublishHash(bytes)));
    AddConsumedSupplement("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", consumedInventoryBytes);
    AddConsumedSupplement("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", consumedCapturedBytes);
    AddConsumedSupplement("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", consumedDependencyBytes);
    AddConsumedSupplement("consumed-slots-rtl", StudioArtifactKind.SystemVerilog, "consumed-slots.sv", File.ReadAllBytes(args[11]));
    AddConsumedSupplement("consumed-slots-receipt", StudioArtifactKind.CandidateRunProvenance, "simulation-receipt.json", File.ReadAllBytes(args[12]));
    AddConsumedSupplement("consumed-slots-oracle", StudioArtifactKind.CandidateRunProvenance, "oracle.jsonl", File.ReadAllBytes(Path.Combine(args[6], "oracle.jsonl")));
    AddConsumedSupplement("consumed-slots-vectors", StudioArtifactKind.CandidateRunProvenance, "oracle-vectors.mem", File.ReadAllBytes(Path.Combine(args[6], "oracle-vectors.mem")));
    var stages = new CompilationStageRecord[]
    {
        new(CompilationStage.BindingAuthorization, CompilationStageStatus.NotRun, "No source binding authorization was performed."),
        new(CompilationStage.SymbolResolution, CompilationStageStatus.NotRun, "Pinned Roslyn member extraction is research evidence, not Producer symbol authorization."),
        new(CompilationStage.SourceAdmission, CompilationStageStatus.NotRun, "Runtime packet/transport fact identity is not admitted."),
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Bounded consumed-slot HWIR passed the structural validator."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT-generated RTL is attached; this stage does not assert C# equivalence."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "4240 bounded-input Roslyn/Icarus comparisons; runtime identity and Golden comparison are outside this evidence."),
        new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "StructuralOnly candidate; no proof promotion.")
    };
    byte[] sourceDigestBytes = System.Security.Cryptography.SHA256.HashData(publishInputs.SelectMany(b => b).ToArray());
    string sourceDigest = Convert.ToHexString(sourceDigestBytes).ToLowerInvariant();
    var request = new StudioCompilerPublicationRequest("hybridcpu-consumed-decoded-bundle-slots-v1",
        "Consumed decoded-bundle slots (bounded candidate)", publishDesign.CanonicalDigest, publishDesign,
        new HwTargetDescription("portable", "generic", "circt-cli-1.163.0"), stages,
        Supplements: supplement, SourceDigest: sourceDigest);
    Directory.CreateDirectory(Path.GetFullPath(args[7]));
    var result = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[7]));
    Console.WriteLine($"Consumed-slot Studio candidate published: {result.StableManifestPath}; snapshot={result.SnapshotDigest}; status={result.Status}");
    return;
}
if (args.Length == 9 && args[0] == "--consumed-decoded-bundle-slot-mask-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    static string ConsumedSlotHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var inputs = args.Skip(1).Take(5).Select(File.ReadAllBytes).ToArray();
    const string modelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var design = BridgeHwirConsumedDecodedBundleSlotMask.Compile(inputs, modelCommit, toolchain);
    var canonical = new CanonicalHwirSerializer().Serialize(design);
    var mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,
        new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    using (var hwirOut = new FileStream(args[6], FileMode.CreateNew, FileAccess.Write, FileShare.None)) hwirOut.Write(canonical);
    using (var mlirOut = new FileStream(args[7], FileMode.CreateNew, FileAccess.Write, FileShare.None)) mlirOut.Write(mlir);
    string[] consumedSlotNames = ["StageFlow", "Materialization", "BundleIssuePacket", "IssuePacketLane", "DecodedBundleDescriptor"];
    var consumedSlotManifestLines = new List<string> { "modelCommit=" + modelCommit };
    consumedSlotManifestLines.AddRange(inputs.Select((b, i) => $"{consumedSlotNames[i]}={Path.GetFullPath(args[i + 1])}|{ConsumedSlotHash(b)}"));
    string consumedSlotManifest = string.Join(Environment.NewLine, consumedSlotManifestLines);
    using (var hashOut = new FileStream(args[8], FileMode.CreateNew, FileAccess.Write, FileShare.None))
    using (var writer = new StreamWriter(hashOut, new UTF8Encoding(false))) writer.Write(consumedSlotManifest);
    Console.WriteLine($"Consumed decoded-bundle slot-mask HWIR validated: {design.CanonicalDigest}; modules={design.Design.Modules.Count}; nodes={design.Design.Modules.Sum(m => m.Nodes.Count)}; instances={design.Design.Modules.Sum(m => m.Instances.Count)}");
    return;
}
if (args.Length == 5 && args[0] == "--issue-packet-lane-resolution-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p)) || !Path.GetFullPath(args[4]).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Absolute source paths and TEMP output required.");
    var inputs = args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();
    static string IssueLaneHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var design = BridgeHwirIssuePacketLaneResolution.Compile(inputs[0], inputs[1], inputs[2], inputs.Select(IssueLaneHash).ToArray(), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"));
    var mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    using var output = new FileStream(args[4], FileMode.CreateNew, FileAccess.Write, FileShare.None); output.Write(mlir); return;
}
if (args.Length == 6 && args[0] == "--issue-packet-lane-publish")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    static string PublishHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var sourceBytes = args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();
    var artifactRoot = Path.GetFullPath(args[4]);
    if (!Directory.Exists(artifactRoot) || (File.GetAttributes(artifactRoot) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Issue-packet candidate artifact directory missing or linked.");
    byte[] ReadArtifact(string name, long max) { var path = Path.Combine(artifactRoot, name); var info = new FileInfo(path); if (!info.Exists || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Missing or invalid candidate artifact: " + name); return File.ReadAllBytes(path); }
    var mlirBytes = ReadArtifact("issue-packet-lane.mlir", 4_000_000);
    var rtlBytes = ReadArtifact("issue-packet-lane.sv", 4_000_000);
    var tbBytes = ReadArtifact("tb.sv", 20_000_000);
    var oracleBytes = ReadArtifact("oracle-vectors.txt", 4_000_000);
    var receiptBytes = ReadArtifact("run-receipt.json", 65_536);
    using var receiptDoc = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetString(receiptBytes).TrimStart('\uFEFF'));
    var runReceipt = receiptDoc.RootElement;
    if (runReceipt.GetProperty("schema").GetString() != "circuitweave.issue-packet-lane-resolution-run/v1" || runReceipt.GetProperty("status").GetString() != "pass" ||
        runReceipt.GetProperty("modelCommit").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" || runReceipt.GetProperty("oracle").GetProperty("vectors").GetInt32() != 16000 ||
        runReceipt.GetProperty("oracle").GetProperty("sha256").GetString() != PublishHash(oracleBytes) || runReceipt.GetProperty("hwirMlirSha256").GetString() != PublishHash(mlirBytes) ||
        runReceipt.GetProperty("rtlSha256").GetString() != PublishHash(rtlBytes) || runReceipt.GetProperty("testbenchSha256").GetString() != PublishHash(tbBytes) ||
        !runReceipt.GetProperty("modelInputs").EnumerateArray().Select((x, i) => x.GetProperty("sha256").GetString() == PublishHash(sourceBytes[i])).All(x => x))
        throw new InvalidDataException("Candidate run receipt does not bind current inputs and outputs.");
    var issueLaneDesign = BridgeHwirIssuePacketLaneResolution.Compile(sourceBytes[0], sourceBytes[1], sourceBytes[2], sourceBytes.Select(PublishHash).ToArray(), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"));
    var regenerated = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(issueLaneDesign, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    if (!regenerated.AsSpan().SequenceEqual(mlirBytes)) throw new InvalidDataException("Published MLIR differs from source-bound HWIR lowering.");
    CompilationStageRecord[] stages = [
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Scalar BundleIssuePacket.TryResolvePacketLane source-bounded HWIR candidate validated."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT emitted RTL; exact artifact hash bound by run receipt."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "16,000 exact-source scalar resolver observations compared with candidate RTL in Icarus; no whole-packet or Processor equivalence claim.")];
    var sourceDigest = PublishHash(Encoding.UTF8.GetBytes(string.Join("\n", sourceBytes.Select(PublishHash))));
    var supplements = new List<StudioSupplementArtifact>
    {
        new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, PublishHash(mlirBytes)),
        new("issue-packet-lane-rtl", StudioArtifactKind.SystemVerilog, "issue-packet-lane.sv", rtlBytes, PublishHash(rtlBytes)),
        new("issue-packet-lane-oracle", StudioArtifactKind.CandidateRunProvenance, "issue-packet-lane-run.json", receiptBytes, PublishHash(receiptBytes)),
        new("issue-packet-lane-vectors", StudioArtifactKind.CandidateRunProvenance, "issue-packet-lane-oracle-vectors.txt", oracleBytes, PublishHash(oracleBytes))
    };
    var request = new StudioCompilerPublicationRequest("hybridcpu-issue-packet-lane-resolution", "Issue packet scalar lane resolution (candidate)", issueLaneDesign.CanonicalDigest, issueLaneDesign,
        new HwTargetDescription("portable", "generic", "circt"), stages, Supplements: supplements, SourceDigest: sourceDigest);
    Directory.CreateDirectory(args[5]);
    var publication = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[5]));
    Console.WriteLine("Issue-packet lane candidate: " + publication.StableManifestPath);
    Console.WriteLine("Published stable manifest.");
    return;
}
if (args.Length == 23 && args[0] == "--issue-packet-create-materialization-publish")
{
    if (args.Skip(1).Take(12).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute source paths required.");
    static string CompositionHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var sourceBytes = args.Skip(1).Take(12).Select(File.ReadAllBytes).ToArray();
    static byte[] ReadBoundedEvidence(string path, long max)
    {
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException("Absolute evidence path required.");
        var f = new FileInfo(path);
        if (!f.Exists || f.Length > max || (f.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Missing, linked, or oversized source evidence: " + path);
        return File.ReadAllBytes(f.FullName);
    }
    var sourceInventoryBytes = ReadBoundedEvidence(args[15], 32L * 1024 * 1024);
    var capturedSourcesBytes = ReadBoundedEvidence(args[16], 32L * 1024 * 1024);
    var sourceDependenciesBytes = ReadBoundedEvidence(args[17], 32L * 1024 * 1024);
    var cscCrosscheckBytes = ReadBoundedEvidence(args[18], 8L * 1024 * 1024);
    var cscEvidenceIndexBytes = ReadBoundedEvidence(args[19], 8L * 1024 * 1024);
    var cscBuildManifestBytes = ReadBoundedEvidence(args[20], 2L * 1024 * 1024);
    var cscReceiptBytes = ReadBoundedEvidence(args[21], 128L * 1024);
    var cscCommandBytes = ReadBoundedEvidence(args[22], 512L * 1024);
    using var sourceInventoryDoc = System.Text.Json.JsonDocument.Parse(sourceInventoryBytes);
    using var capturedSourcesDoc = System.Text.Json.JsonDocument.Parse(capturedSourcesBytes);
    using var sourceDependenciesDoc = System.Text.Json.JsonDocument.Parse(sourceDependenciesBytes);
    using var cscCrosscheckDoc = System.Text.Json.JsonDocument.Parse(cscCrosscheckBytes);
    using var cscEvidenceIndexDoc = System.Text.Json.JsonDocument.Parse(cscEvidenceIndexBytes);
    using var cscBuildManifestDoc = System.Text.Json.JsonDocument.Parse(cscBuildManifestBytes);
    using var cscReceiptDoc = System.Text.Json.JsonDocument.Parse(cscReceiptBytes);
    var sourceInventory = sourceInventoryDoc.RootElement;
    var capturedSources = capturedSourcesDoc.RootElement;
    var sourceDependencies = sourceDependenciesDoc.RootElement;
    var cscCrosscheck = cscCrosscheckDoc.RootElement;
    var cscEvidenceIndex = cscEvidenceIndexDoc.RootElement;
    var cscBuildManifest = cscBuildManifestDoc.RootElement;
    var cscReceipt = cscReceiptDoc.RootElement;
    string inventorySha = CompositionHash(sourceInventoryBytes);
    const string expectedInventoryProject = @"C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\HybridCPU_ISE.csproj";
    if (sourceInventory.GetProperty("schema").GetString() != "circuitweave.source-coverage-index/v1" ||
        sourceInventory.GetProperty("disposition").GetString() != "incomplete-unqualified" ||
        sourceInventory.GetProperty("project").GetString() != expectedInventoryProject ||
        capturedSources.GetProperty("schema").GetString() != "circuitweave.captured-sources/v1" ||
        capturedSources.GetProperty("inventorySha256").GetString() != inventorySha ||
        sourceDependencies.GetProperty("schema").GetString() != "circuitweave.source-dependency-index/v1" ||
        sourceDependencies.GetProperty("semanticReportSha256").GetString() != sourceInventory.GetProperty("semanticReportSha256").GetString())
        throw new InvalidDataException("Source inventory, captures, or dependency sidecar are not a matching pinned evidence set.");
    string cscCrosscheckSha = CompositionHash(cscCrosscheckBytes);
    string cscEvidenceIndexSha = CompositionHash(cscEvidenceIndexBytes);
    string cscBuildManifestSha = CompositionHash(cscBuildManifestBytes);
    string cscCommandSha = CompositionHash(cscCommandBytes);
    if (cscCrosscheck.GetProperty("schema").GetString() != "circuitweave.captured-csc-argv-crosscheck/v1" ||
        cscCrosscheck.GetProperty("result").GetString() != "PASS" ||
        cscCrosscheck.GetProperty("evidenceIndexSha256").GetString() != cscEvidenceIndexSha ||
        cscCrosscheck.GetProperty("buildOutputManifestSha256").GetString() != cscBuildManifestSha ||
        cscCrosscheck.GetProperty("cscCommandSha256").GetString() != cscCommandSha ||
        cscCrosscheck.GetProperty("rootSourcesMatchedToCsc").GetBoolean() != true ||
        cscCrosscheck.GetProperty("currentRootSourceByteHashesMatched").GetInt32() != 1135 ||
        cscCrosscheck.GetProperty("rootCapturedSourceCount").GetInt32() != 1135 ||
        cscCrosscheck.GetProperty("csharpSourceArgumentCount").GetInt32() != 1136 ||
        cscCrosscheck.GetProperty("additionalGeneratedSourceCount").GetInt32() != 1 ||
        cscCrosscheck.GetProperty("defines").GetString() != "TRACE;TESTING;DEBUG" ||
        cscEvidenceIndex.GetProperty("schema").GetString() != "circuitweave.hybridcpu-exact-target-compilation-evidence/v1" ||
        cscEvidenceIndex.GetProperty("result").GetString() != "PASS" ||
        cscEvidenceIndex.GetProperty("targetProject").GetString() != expectedInventoryProject ||
        cscEvidenceIndex.GetProperty("sourceHead").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" ||
        cscEvidenceIndex.GetProperty("sdk").GetString() != "11.0.100" ||
        cscEvidenceIndex.GetProperty("msbuild").GetString() != "18.12.2.53018" ||
        cscEvidenceIndex.GetProperty("configuration").GetString() != "Debug" ||
        cscEvidenceIndex.GetProperty("restoreExitCode").GetInt32() != 0 ||
        cscEvidenceIndex.GetProperty("buildExitCode").GetInt32() != 0 ||
        cscReceipt.GetProperty("schema").GetString() != "hwir.ise-exact-target-csc-build/v1" ||
        cscReceipt.GetProperty("result").GetString() != "PASS" ||
        cscReceipt.GetProperty("sourceHead").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" ||
        cscReceipt.GetProperty("sdk").GetString() != "11.0.100" ||
        cscReceipt.GetProperty("configuration").GetString() != "Debug" ||
        cscReceipt.GetProperty("restoreExitCode").GetInt32() != 0 || cscReceipt.GetProperty("buildExitCode").GetInt32() != 0 ||
        cscReceipt.GetProperty("allBuildOutputsManifestSha256").GetString() != cscBuildManifestSha ||
        cscReceipt.GetProperty("cscCommandLineSha256").GetString() != cscCommandSha ||
        cscBuildManifest.GetProperty("schema").GetString() != "hwir.ise-exact-build-output-manifest/v1" ||
        cscBuildManifest.GetProperty("fileCount").GetInt32() != 151)
        throw new InvalidDataException("Captured Debug Csc closure or its exact build evidence does not validate.");
    var inventoryProjectRoot = Path.GetDirectoryName(expectedInventoryProject)!;
    string rootPrefix = Path.GetFullPath(inventoryProjectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    var inventoryFiles = sourceInventory.GetProperty("capturedSourceFiles").EnumerateArray().ToDictionary(
        x => Path.GetFullPath(x.GetProperty("path").GetString()!), StringComparer.OrdinalIgnoreCase);
    var inventoryRootFiles = inventoryFiles.Keys.Where(p => p.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var generatedCscPaths = cscCrosscheck.GetProperty("additionalGeneratedSources").EnumerateArray()
        .Select(x => Path.GetFullPath(x.GetString()!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var cscRootFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var cscSourceRows = cscCrosscheck.GetProperty("sources").EnumerateArray().ToArray();
    if (cscSourceRows.Length != 1136 || generatedCscPaths.Count != 1)
        throw new InvalidDataException("Exact Csc input list has an unexpected source count.");
    foreach (var cscSource in cscSourceRows)
    {
        string path = Path.GetFullPath(cscSource.GetProperty("path").GetString()!);
        if (generatedCscPaths.Contains(path)) continue;
        if (!path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) || !cscRootFiles.Add(path) ||
            !inventoryFiles.TryGetValue(path, out var inventoryIdentity) ||
            inventoryIdentity.GetProperty("sha256").GetString() != cscSource.GetProperty("sha256").GetString() ||
            inventoryIdentity.GetProperty("length").GetInt64() != cscSource.GetProperty("length").GetInt64())
            throw new InvalidDataException("An exact Debug Csc root input differs from captured inventory bytes: " + path);
    }
    if (cscRootFiles.Count != 1135 || !cscRootFiles.IsSubsetOf(inventoryRootFiles) || inventoryRootFiles.Count < cscRootFiles.Count)
        throw new InvalidDataException("Exact Debug Csc source set is not fully present in the captured project-root source inventory.");
    int capturedRootSourcesNotPassedToCsc = inventoryRootFiles.Count - cscRootFiles.Count;
    static bool EvidenceIndexBinds(System.Text.Json.JsonElement evidence, string name, byte[] bytes, string sha)
    {
        foreach (var item in evidence.GetProperty("copiedItems").EnumerateArray())
            if (string.Equals(item.GetProperty("path").GetString(), name, StringComparison.OrdinalIgnoreCase))
                return item.GetProperty("bytes").GetInt64() == bytes.LongLength && item.GetProperty("sha256").GetString() == sha;
        return false;
    }
    if (!EvidenceIndexBinds(cscEvidenceIndex, "exact-target-csc-receipt.json", cscReceiptBytes, CompositionHash(cscReceiptBytes)) ||
        !EvidenceIndexBinds(cscEvidenceIndex, "root-csc-command.txt", cscCommandBytes, cscCommandSha) ||
        !EvidenceIndexBinds(cscEvidenceIndex, "build-output-manifest.json", cscBuildManifestBytes, cscBuildManifestSha))
        throw new InvalidDataException("Exact Csc evidence index does not bind its receipt, command, and build output manifest.");
    var capturedFiles = capturedSources.GetProperty("files").EnumerateArray().ToArray();
    if (capturedFiles.Length != inventoryFiles.Count)
        throw new InvalidDataException("Captured source count differs from its inventory.");
    var capturedFilePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var file in capturedFiles)
    {
        string path = file.GetProperty("path").GetString() ?? throw new InvalidDataException("Captured source path missing.");
        byte[] bytes = file.GetProperty("bytes").GetBytesFromBase64();
        if (!capturedFilePaths.Add(path) || !inventoryFiles.TryGetValue(path, out var identity) ||
            identity.GetProperty("sha256").GetString() != CompositionHash(bytes) ||
            identity.GetProperty("length").GetInt64() != bytes.LongLength)
            throw new InvalidDataException("Captured source bytes differ from their inventory identity: " + path);
    }
    var generatedIdentities = sourceInventory.GetProperty("generatedSourceFiles").EnumerateArray().ToDictionary(
        x => x.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);
    var capturedGenerated = capturedSources.GetProperty("generatedFiles").EnumerateArray().ToArray();
    if (capturedGenerated.Length != generatedIdentities.Count)
        throw new InvalidDataException("Captured generated source count differs from its inventory.");
    foreach (var file in capturedGenerated)
    {
        string path = file.GetProperty("path").GetString() ?? throw new InvalidDataException("Generated source path missing.");
        byte[] bytes = file.GetProperty("bytes").GetBytesFromBase64();
        if (!generatedIdentities.TryGetValue(path, out var identity) ||
            identity.GetProperty("sha256").GetString() != CompositionHash(bytes) ||
            identity.GetProperty("length").GetInt64() != bytes.LongLength)
            throw new InvalidDataException("Generated source bytes differ from their inventory identity: " + path);
    }
    for (int i = 0; i < sourceBytes.Length; i++)
    {
        string path = Path.GetFullPath(args[i + 1]);
        if (!inventoryFiles.TryGetValue(path, out var identity) || identity.GetProperty("sha256").GetString() != CompositionHash(sourceBytes[i]) ||
            identity.GetProperty("length").GetInt64() != sourceBytes[i].LongLength)
            throw new InvalidDataException("Composition source is not bound by the attached Processor inventory: " + path);
    }
    string[] createExpected = [
        "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c",
        "9ce089b7aabba6c9872a7320c5890cac6da414255046c780250e0e4808732667",
        "28349db7aa7df0d16747099ed952f742adb59b195f7a21ae3c3826b7052d1557",
        "489edf25fe528393aba2e298c259e7929f59260430b4946ccea4c713065d9ff1",
        "06cac68870c46136250bfdc4c5b195c6f569d7113d7c5d10bfbc41d5b0797f19",
        "3337b0187d2345b7bc40f8c2dd7732c5757696c2a91028353bd15dbf53e6cbe4",
        "ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f"
    ];
    string[] materializationExpected = [
        "8d265200a0faabc52f7c5b62eea7fa04a938f9fe1b8f61326aa3bed83bc39328",
        "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c",
        "030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c"
    ];
    string[] resolverExpected = [
        "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e",
        "ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f",
        "030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c",
        "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c"
    ];
    if (!sourceBytes.Take(7).Select(CompositionHash).SequenceEqual(createExpected, StringComparer.Ordinal) ||
        !sourceBytes.Skip(7).Take(3).Select(CompositionHash).SequenceEqual(materializationExpected, StringComparer.Ordinal) ||
        !new[] { sourceBytes[10], sourceBytes[11], sourceBytes[9], sourceBytes[8] }.Select(CompositionHash).SequenceEqual(resolverExpected, StringComparer.Ordinal))
        throw new InvalidDataException("Composition source snapshot differs from pinned model bytes.");
    string artifactRoot = Path.GetFullPath(args[13]);
    if (!Directory.Exists(artifactRoot) || (File.GetAttributes(artifactRoot) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Composition artifact directory missing or linked.");
    byte[] ReadCompositionArtifact(string name, long max) { var f = new FileInfo(Path.Combine(artifactRoot, name)); if (!f.Exists || f.Length > max || (f.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Missing or invalid composition artifact: " + name); return File.ReadAllBytes(f.FullName); }
    var mlirBytes = ReadCompositionArtifact("composition.mlir", 12_000_000);
    var hwirBytes = ReadCompositionArtifact("composition.hwir.json", 12_000_000);
    var rtlBytes = ReadCompositionArtifact("composition.sv", 16_000_000);
    var tbBytes = ReadCompositionArtifact("composition_tb.sv", 4_000_000);
    var oracleBytes = ReadCompositionArtifact("oracle.jsonl", 16_000_000);
    var vectorBytes = ReadCompositionArtifact("composition-oracle-vectors.mem", 8_000_000);
    var receiptBytes = ReadCompositionArtifact("simulation-receipt.json", 65_536);
    var sourceHashesBytes = ReadCompositionArtifact("source-hashes.txt", 65_536);
    var createOracleBytes = ReadCompositionArtifact("create-oracle.jsonl", 8_000_000);
    string[] createSourceNames = [
        "Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs", "Legality/ClusterIssueIntent.cs",
        "Decoder/ClusterIssuePreparation.cs", "Pipeline/Scheduling/SlotLegality/SlotClassDefinitions.cs",
        "Pipeline/Scheduling/SlotPlacementMetadata.cs", "Pipeline/Metadata/BundleMetadata.cs", "Decoder/DecodedBundleDescriptor.cs"
    ];
    string[] materializationSourceNames = [
        "Pipeline/ExecutionFlow/Materialization/CPU_Core.PipelineExecution.Materialization.cs",
        "Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs", "Pipeline/Core/RuntimeClusterAdmissionPreparation.IssuePacketLane.cs"
    ];
    string[] resolverSourceNames = [
        "Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs", "Decoder/DecodedBundleDescriptor.cs",
        "Pipeline/Core/RuntimeClusterAdmissionPreparation.IssuePacketLane.cs", "Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs"
    ];
    byte[] expectedSourceHashes = Encoding.UTF8.GetBytes(string.Join(Environment.NewLine,
        ["commit=1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
            .. sourceBytes.Take(7).Select((b, i) => $"create[{i}]={createSourceNames[i]}|{CompositionHash(b)}"),
            .. sourceBytes.Skip(7).Take(3).Select((b, i) => $"materialization[{i}]={materializationSourceNames[i]}|{CompositionHash(b)}"),
            .. new[] { sourceBytes[10], sourceBytes[11], sourceBytes[9], sourceBytes[8] }.Select((b, i) => $"resolver[{i}]={resolverSourceNames[i]}|{CompositionHash(b)}")]) );
    if (!sourceHashesBytes.AsSpan().SequenceEqual(expectedSourceHashes))
        throw new InvalidDataException("Composition source hash manifest does not bind all 14 positional model inputs.");
    using var receiptDoc = System.Text.Json.JsonDocument.Parse(receiptBytes);
    var receipt = receiptDoc.RootElement;
    if (receipt.GetProperty("schema").GetString() != "circuitweave.issue-packet-nonscalar-resolver-simulation/v1" ||
        receipt.GetProperty("simulation").GetString() != "PASS" || receipt.GetProperty("oracleCases").GetInt32() != 5290 ||
        !receipt.GetProperty("compositionSimulation").GetString()!.StartsWith("PASS:", StringComparison.Ordinal) ||
        receipt.GetProperty("zeroOutputMutation").GetString() != "DETECTED" ||
        receipt.GetProperty("modelCommit").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" ||
        receipt.GetProperty("artifacts").GetProperty("composition.sv").GetString() != CompositionHash(rtlBytes) ||
        receipt.GetProperty("artifacts").GetProperty("composition.mlir").GetString() != CompositionHash(mlirBytes) ||
        receipt.GetProperty("artifacts").GetProperty("composition.hwir.json").GetString() != CompositionHash(hwirBytes) ||
        receipt.GetProperty("artifacts").GetProperty("composition_tb.sv").GetString() != CompositionHash(tbBytes) ||
        receipt.GetProperty("artifacts").GetProperty("oracle.jsonl").GetString() != CompositionHash(oracleBytes) ||
        receipt.GetProperty("artifacts").GetProperty("composition-oracle-vectors.mem").GetString() != CompositionHash(vectorBytes))
        throw new InvalidDataException("Composition simulation receipt does not bind candidate artifacts.");
    if (receipt.GetProperty("artifacts").GetProperty("create-oracle.jsonl").GetString() != CompositionHash(createOracleBytes))
        throw new InvalidDataException("Composition simulation receipt does not bind the independent Create oracle rows.");
    if (receipt.GetProperty("compositionVectors").GetInt32() != 4008 ||
        receipt.GetProperty("compositionDifferentSlotAndLaneMaskCases").GetInt32() != 3746 ||
        !receipt.GetProperty("compositionSimulation").GetString()!.Contains("slot-domain scalar mask", StringComparison.Ordinal) ||
        !receipt.GetProperty("compositionSimulation").GetString()!.Contains("physical-lane occupancy", StringComparison.Ordinal))
        throw new InvalidDataException("Composition receipt lacks corrected slot/lane domain and directed mismatch coverage.");
    using (var createOracleDoc = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetString(createOracleBytes).Split('\n', 2)[0].TrimEnd('\r')))
    {
        var createOracleHeader = createOracleDoc.RootElement;
        if (createOracleHeader.GetProperty("schema").GetString() != "circuitweave.bundle-issue-packet-create-oracle/v1" ||
            createOracleHeader.GetProperty("modelCommit").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" ||
            !createOracleHeader.GetProperty("sources").EnumerateArray().Select(x => x.GetProperty("sha256").GetString())
                .SequenceEqual(new[] { createExpected[0], createExpected[3], createExpected[4], createExpected[2], createExpected[1] }, StringComparer.Ordinal))
            throw new InvalidDataException("Composition Create oracle header differs from the pinned source inputs.");
    }
    if (Encoding.UTF8.GetString(oracleBytes).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length != 5291)
        throw new InvalidDataException("The source oracle does not contain exactly 5290 rows plus a header.");
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var design = BridgeHwirIssuePacketMaterializationComposition.Compile(sourceBytes[0], sourceBytes[1], sourceBytes[2], sourceBytes[3], sourceBytes[4], sourceBytes[5], sourceBytes[6], sourceBytes[7], sourceBytes[0], sourceBytes[9], sourceBytes[10], sourceBytes[11], createExpected, materializationExpected, resolverExpected, "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain);
    var regeneratedHwir = new CanonicalHwirSerializer().Serialize(design);
    if (!regeneratedHwir.AsSpan().SequenceEqual(hwirBytes)) throw new InvalidDataException("Composition canonical HWIR differs from current pinned source lowering.");
    var regeneratedMlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    if (!regeneratedMlir.AsSpan().SequenceEqual(mlirBytes)) throw new InvalidDataException("Composition MLIR differs from current source-bound HWIR lowering.");
    CompilationStageRecord[] stages = [
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Source-pinned Create allocation, executable non-scalar hazard resolution and eight materialization eligibility instances validate as a six-module HWIR hierarchy."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT emitted resolver and integrated hierarchical SystemVerilog; exact bytes are receipt-bound."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "5,290 exact-source resolver rows and 4,008 integrated rows passed Icarus/VVP, including 3,746 rows where shared scalar slot mask differs from Create physical assigned-lane mask. Create outputs are checked separately; occupancy gates all eight eligibility instances. Runtime packet-fact identity and Golden equivalence remain unproven."),
        new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "Candidate only; not Verified against Golden.")];
    var sourceDigest = CompositionHash(Encoding.UTF8.GetBytes(string.Join("\n", sourceBytes.Select(CompositionHash))));
    var note = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema = "circuitweave.issue-packet-create-materialization-composition-candidate/v3", status = "unqualified", modelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", sourceInputs = sourceBytes.Select((b, i) => new { path = Path.GetFullPath(args[i + 1]), sha256 = CompositionHash(b) }).ToArray(), cscConfiguration = "Debug", cscSourceClosure = "PASS: 1135 project-root sources plus one generated source; all 1135 root byte identities match captured inventory", capturedRootSourcesNotPassedToCsc, cscCrosscheckSha256 = cscCrosscheckSha, cscEvidenceIndexSha256 = cscEvidenceIndexSha, cscBuildManifestSha256 = cscBuildManifestSha, cscReceiptSha256 = CompositionHash(cscReceiptBytes), cscCommandSha256 = cscCommandSha, sourceInventorySha256 = inventorySha, sourceInventoryDisposition = "semantic inventory remains incomplete-unqualified; exact Debug root Csc source closure is separately crosschecked; hardware roles remain unclassified", capturedSourcesSha256 = CompositionHash(capturedSourcesBytes), sourceDependenciesSha256 = CompositionHash(sourceDependenciesBytes), oracleCases = 5290, compositionSimulation = "PASS; Create and resolver share the slot-domain scalar mask; physical assigned-lane mask is separate and gates materialization; mismatch masks are included", scope = "Bounded combinational Create, exact-source non-scalar resolver projection and materialization eligibility. Input fact relationship remains compositional; no runtime identity, Golden equivalence, stateful timing or full Processor proof." }));
    var supplements = new List<StudioSupplementArtifact> {
        new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, CompositionHash(mlirBytes)),
        new("composition-hwir", StudioArtifactKind.CandidateRunProvenance, "composition.hwir.json", hwirBytes, CompositionHash(hwirBytes)),
        new("composition-rtl", StudioArtifactKind.SystemVerilog, "composition.sv", rtlBytes, CompositionHash(rtlBytes)),
        new("composition-testbench", StudioArtifactKind.CandidateRunProvenance, "composition-testbench.sv", tbBytes, CompositionHash(tbBytes)),
        new("composition-oracle", StudioArtifactKind.CandidateRunProvenance, "oracle.jsonl", oracleBytes, CompositionHash(oracleBytes)),
        new("composition-oracle-vectors", StudioArtifactKind.CandidateRunProvenance, "composition-oracle-vectors.mem", vectorBytes, CompositionHash(vectorBytes)),
        new("composition-run-receipt", StudioArtifactKind.CandidateRunProvenance, "simulation-receipt.json", receiptBytes, CompositionHash(receiptBytes)),
        new("composition-source-hashes", StudioArtifactKind.CandidateRunProvenance, "source-hashes.txt", sourceHashesBytes, CompositionHash(sourceHashesBytes)),
        new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", sourceInventoryBytes, CompositionHash(sourceInventoryBytes)),
        new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedSourcesBytes, CompositionHash(capturedSourcesBytes)),
        new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", sourceDependenciesBytes, CompositionHash(sourceDependenciesBytes)),
        new("exact-csc-crosscheck", StudioArtifactKind.CandidateRunProvenance, "csc-argv-crosscheck.json", cscCrosscheckBytes, cscCrosscheckSha),
        new("exact-csc-evidence-index", StudioArtifactKind.CandidateRunProvenance, "csc-evidence-index.json", cscEvidenceIndexBytes, cscEvidenceIndexSha),
        new("exact-csc-build-manifest", StudioArtifactKind.CandidateRunProvenance, "csc-build-output-manifest.json", cscBuildManifestBytes, cscBuildManifestSha),
        new("exact-csc-receipt", StudioArtifactKind.CandidateRunProvenance, "exact-target-csc-receipt.json", cscReceiptBytes, CompositionHash(cscReceiptBytes)),
        new("exact-csc-command", StudioArtifactKind.CandidateRunProvenance, "root-csc-command.txt", cscCommandBytes, cscCommandSha),
        new("composition-candidate", StudioArtifactKind.CandidateRunProvenance, "composition-candidate.json", note, CompositionHash(note))
    };
    var request = new StudioCompilerPublicationRequest("hybridcpu-issue-packet-create-materialization-composition-v2", "Issue packet Create, hazard resolver and materialization (candidate)", design.CanonicalDigest, design, new HwTargetDescription("portable", "generic", "circt"), stages, Supplements: supplements, SourceDigest: sourceDigest);
    Directory.CreateDirectory(args[14]);
    var publication = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[14]));
    Console.WriteLine("Issue-packet Create/materialization composition candidate: " + publication.StableManifestPath);
    return;
}
if (args.Length == 6 && args[0] == "--issue-packet-materialization-publish")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    static string MaterializeHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var sourceBytes = args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();
    string[] expected = [
        "8d265200a0faabc52f7c5b62eea7fa04a938f9fe1b8f61326aa3bed83bc39328",
        "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c",
        "030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c"
    ];
    if (!sourceBytes.Select(MaterializeHash).SequenceEqual(expected, StringComparer.Ordinal))
        throw new InvalidDataException("Materialization candidate source bytes differ from pinned model.");
    string artifactRoot = Path.GetFullPath(args[4]);
    if (!Directory.Exists(artifactRoot) || (File.GetAttributes(artifactRoot) & FileAttributes.ReparsePoint) != 0)
        throw new InvalidDataException("Materialization candidate artifact directory missing or linked.");
    byte[] ReadMatArtifact(string name, long max)
    {
        string path = Path.Combine(artifactRoot, name); var info = new FileInfo(path);
        if (!info.Exists || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Missing or invalid materialization artifact: " + name);
        return File.ReadAllBytes(path);
    }
    var mlirBytes = ReadMatArtifact("materialization-eligibility.mlir", 1_000_000);
    var rtlBytes = ReadMatArtifact("issue-packet-materialization.sv", 2_000_000);
    var tbBytes = ReadMatArtifact("tb.sv", 4_000_000);
    var oracleBytes = ReadMatArtifact("oracle.jsonl", 16_000_000);
    var receiptBytes = ReadMatArtifact("run-receipt.json", 65_536);
    using var receiptDoc = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetString(receiptBytes).TrimStart('\uFEFF'));
    var receipt = receiptDoc.RootElement;
    if (receipt.GetProperty("schema").GetString() != "circuitweave.issue-packet-materialization-rtl-comparison/v1" ||
        receipt.GetProperty("status").GetString() != "PASS_EXHAUSTIVE_EXACT_SOURCE_ORACLE_VS_CIRCT_RTL" ||
        receipt.GetProperty("modelCommit").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" ||
        receipt.GetProperty("cases").GetInt32() != 131072 || receipt.GetProperty("mismatches").GetInt32() != 0 ||
        receipt.GetProperty("inputs").GetProperty("oracleJsonlSha256").GetString() != MaterializeHash(oracleBytes) ||
        receipt.GetProperty("inputs").GetProperty("mlirSha256").GetString() != MaterializeHash(mlirBytes) ||
        receipt.GetProperty("outputs").GetProperty("systemVerilogSha256").GetString() != MaterializeHash(rtlBytes) ||
        receipt.GetProperty("outputs").GetProperty("testbenchSha256").GetString() != MaterializeHash(tbBytes) ||
        !new HashSet<string>(receipt.GetProperty("oracleSources").EnumerateArray().Select(x => x.GetString() ?? ""), StringComparer.Ordinal)
            .SetEquals(expected))
        throw new InvalidDataException("Materialization run receipt does not bind candidate artifacts.");
    var design = BridgeHwirIssuePacketMaterializationEligibility.Compile(sourceBytes[0], sourceBytes[1], sourceBytes[2],
        expected, "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
        new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"));
    var regenerated = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,
        new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    if (!regenerated.AsSpan().SequenceEqual(mlirBytes)) throw new InvalidDataException("Materialization MLIR differs from source-bound HWIR lowering.");
    CompilationStageRecord[] matStages = [
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Source-bounded ShouldMaterializeIssuePacketLane predicate validated."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT emitted eligibility RTL; immutable receipt binds exact bytes."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "131,072 exhaustive exact-source observations compared with emitted RTL; this does not verify execute state or Processor behavior.")];
    var sourceDigest = MaterializeHash(Encoding.UTF8.GetBytes(string.Join("\n", sourceBytes.Select(MaterializeHash))));
    var supplements = new List<StudioSupplementArtifact>
    {
        new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, MaterializeHash(mlirBytes)),
        new("materialization-eligibility-rtl", StudioArtifactKind.SystemVerilog, "issue-packet-materialization.sv", rtlBytes, MaterializeHash(rtlBytes)),
        new("materialization-run-receipt", StudioArtifactKind.CandidateRunProvenance, "materialization-run.json", receiptBytes, MaterializeHash(receiptBytes)),
        new("materialization-oracle-vectors", StudioArtifactKind.CandidateRunProvenance, "oracle.jsonl", oracleBytes, MaterializeHash(oracleBytes)),
        new("materialization-testbench", StudioArtifactKind.CandidateRunProvenance, "materialization-testbench.sv", tbBytes, MaterializeHash(tbBytes))
    };
    var request = new StudioCompilerPublicationRequest("hybridcpu-issue-packet-materialization-eligibility",
        "Issue packet lane materialization eligibility (candidate)", design.CanonicalDigest, design,
        new HwTargetDescription("portable", "generic", "circt"), matStages, Supplements: supplements, SourceDigest: sourceDigest);
    Directory.CreateDirectory(args[5]);
    var publication = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[5]));
    Console.WriteLine("Issue-packet materialization eligibility candidate: " + publication.StableManifestPath);
    Console.WriteLine("Published stable manifest.");
    return;
}
if (args.Length == 10 && args[0] == "--issue-packet-create-publish")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    static string CreateHash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var sourceBytes = args.Skip(1).Take(7).Select(File.ReadAllBytes).ToArray();
    var artifactRoot = Path.GetFullPath(args[8]);
    if (!Directory.Exists(artifactRoot) || (File.GetAttributes(artifactRoot) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Create candidate artifact directory missing or linked.");
    byte[] ReadCreateArtifact(string name, long max) { var path = Path.Combine(artifactRoot, name); var info = new FileInfo(path); if (!info.Exists || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Missing or invalid Create artifact: " + name); return File.ReadAllBytes(path); }
    var mlirBytes = ReadCreateArtifact("issue-packet-create.mlir", 12_000_000);
    var rtlBytes = ReadCreateArtifact("issue-packet-create.sv", 16_000_000);
    var tbBytes = ReadCreateArtifact("tb.sv", 32_000_000);
    var oracleBytes = ReadCreateArtifact("oracle-vectors.jsonl", 8_000_000);
    var receiptBytes = ReadCreateArtifact("run-receipt.json", 65_536);
    using var receiptDoc = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetString(receiptBytes).TrimStart('\uFEFF'));
    var receipt = receiptDoc.RootElement;
    if (receipt.GetProperty("schema").GetString() != "circuitweave.bundle-issue-packet-create-run/v1" || receipt.GetProperty("status").GetString() != "pass" ||
        receipt.GetProperty("modelCommit").GetString() != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f" || receipt.GetProperty("oracleCases").GetInt32() != 1028 ||
        receipt.GetProperty("oracleSha256").GetString() != CreateHash(oracleBytes) || receipt.GetProperty("mlirSha256").GetString() != CreateHash(mlirBytes) ||
        receipt.GetProperty("rtlSha256").GetString() != CreateHash(rtlBytes) || receipt.GetProperty("testbenchSha256").GetString() != CreateHash(tbBytes) ||
        !receipt.GetProperty("modelInputs").EnumerateArray().Select((x, i) => x.GetProperty("sha256").GetString() == CreateHash(sourceBytes[i])).All(x => x))
        throw new InvalidDataException("Create candidate receipt does not bind current source and output bytes.");
    var createDesign = BridgeHwirIssuePacketCreateAllocation.Compile(sourceBytes[0], sourceBytes[1], sourceBytes[2], sourceBytes[3], sourceBytes[4], sourceBytes[5], sourceBytes[6],
        sourceBytes.Select(CreateHash).ToArray(), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"));
    var regeneratedMlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(createDesign, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>())).Text);
    if (!regeneratedMlir.AsSpan().SequenceEqual(mlirBytes)) throw new InvalidDataException("Published Create MLIR differs from current source-bounded HWIR lowering.");
    CompilationStageRecord[] createStages = [
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Source-bounded BundleIssuePacket.Create lane/slot allocation projection validated."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT emitted allocation RTL; artifact hashes bound by run receipt."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "1,028 exact extracted Create allocation observations compared with RTL in Icarus; packet payload, execution handoff and Processor equivalence are outside scope.")];
    var sourceDigest = CreateHash(Encoding.UTF8.GetBytes(string.Join("\n", sourceBytes.Select(CreateHash))));
    var supplements = new List<StudioSupplementArtifact>
    {
        new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, CreateHash(mlirBytes)),
        new("issue-packet-create-rtl", StudioArtifactKind.SystemVerilog, "issue-packet-create.sv", rtlBytes, CreateHash(rtlBytes)),
        new("issue-packet-create-oracle", StudioArtifactKind.CandidateRunProvenance, "issue-packet-create-run.json", receiptBytes, CreateHash(receiptBytes)),
        new("issue-packet-create-vectors", StudioArtifactKind.CandidateRunProvenance, "issue-packet-create-oracle-vectors.jsonl", oracleBytes, CreateHash(oracleBytes))
    };
    var request = new StudioCompilerPublicationRequest("hybridcpu-issue-packet-create-allocation", "Issue packet Create allocation (candidate)", createDesign.CanonicalDigest, createDesign,
        new HwTargetDescription("portable", "generic", "circt"), createStages, Supplements: supplements, SourceDigest: sourceDigest);
    Directory.CreateDirectory(args[9]);
    var publication = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[9]));
    Console.WriteLine("Issue-packet Create allocation candidate: " + publication.StableManifestPath);
    Console.WriteLine("Published stable manifest.");
    return;
}
if ((args.Length == 8 || args.Length == 10) && args[0] == "--opcode-bundle-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    foreach (var outputPath in args.Skip(6).Take(2))
    {
        var output = Path.GetFullPath(outputPath);
        foreach (var name in new[] { "HybridCPU ISE", "HybridCPU Compilers" })
        {
            var root = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name));
            if (output.Equals(root, StringComparison.OrdinalIgnoreCase) || output.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Protected output path.");
        }
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(output)!); dir is not null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor unsupported.");
    }
    var sources = args.Skip(1).Take(5).Select(File.ReadAllBytes).ToArray();
    static string HashCombined(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var bundle = BridgeHwirRawSlot.CompileBundle(sources[0],sources[1],sources[2],HashCombined(sources[0]),HashCombined(sources[1]),HashCombined(sources[2]),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);
    var lookup = BridgeHwirOpcodeLookup.Compile(sources[0],sources[3],sources[4],HashCombined(sources[0]),HashCombined(sources[3]),HashCombined(sources[4]),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",toolchain);
    var design = BridgeHwirOpcodeLookup.AttachToRawBundle(bundle,lookup);
    var top = design.Design.Modules.Single(m => m.Id == design.Design.TopModule);
    var excessPorts = top.Ports.Concat(Enumerable.Range(0, 161 - top.Ports.Count).Select(i => new HwPortContract("extra_bound_" + i, HwPortDirection.Input, new HwBitVectorType(1)))).ToArray();
    var oversizedTop = top with { Ports = excessPorts, Contract = top.Contract! with { Ports = excessPorts } };
    var oversized = design.Design with { Modules = design.Design.Modules.Select(m => m.Id == top.Id ? oversizedTop : m).ToArray() };
    Require(!new FailClosedHardwareIrValidator().Validate(oversized).Accepted, "161-port design refused by bounded validator");
    var mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);
    using (var file = new FileStream(args[6], FileMode.CreateNew, FileAccess.Write, FileShare.None)) file.Write(mlir);
    CompilationStageRecord[] report = [new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Source projections; complete compilation closure not established."),
        new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Raw bundle, empty prefix and per-slot opcode outcome only."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"Publisher does not execute RTL tools."),
        new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No independent CPU verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.opcode-bundle-candidate/v1",status="unqualified",
        sourceInputs=sources.Select((bytes,i)=>new { path=Path.GetFullPath(args[i+1]),sha256=HashCombined(bytes) }).ToArray(),scope="Raw fields and opcode outcome; occupied legality and descriptor contents remain unqualified." }));
    var supplements=new List<StudioSupplementArtifact> { new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",mlir,HashCombined(mlir)),new("opcode-bundle-candidate",StudioArtifactKind.CandidateRunProvenance,"opcode-bundle-candidate.json",note,HashCombined(note)) };
    if(args.Length==10)
    {
        string run=Path.GetFullPath(args[8]); if(!Directory.Exists(run)||(File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run directory.");
        byte[] ReadRun(string name,long limit) { var f=new FileInfo(Path.Combine(run,name)); if(!f.Exists||f.Length>limit||(f.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run artifact: "+name); return File.ReadAllBytes(f.FullName); }
        var receiptBytes=ReadRun("receipt.json",65536); using var document=System.Text.Json.JsonDocument.Parse(receiptBytes); var receipt=document.RootElement;
        var rtl=ReadRun("bundle.sv",8_000_000); var wave=ReadRun("bundle.vcd",32_000_000); var vectors=ReadRun("vectors.txt",4_000_000);
        if(receipt.GetProperty("schema").GetString()!="circuitweave.opcode-bundle-windows-run/v1" || receipt.GetProperty("cases").GetInt32()!=65536 ||
           receipt.GetProperty("mlirSha256").GetString()!=HashCombined(mlir) || receipt.GetProperty("rtlSha256").GetString()!=HashCombined(rtl) ||
           receipt.GetProperty("waveformSha256").GetString()!=HashCombined(wave) || receipt.GetProperty("vectorsSha256").GetString()!=HashCombined(vectors) ||
           !receipt.GetProperty("sourceHashes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(sources.Select(HashCombined))) throw new InvalidDataException("Combined run identities differ.");
        var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.imported-windows-candidate/v1",status="unattested-candidate",scope="Caller-supplied hashes match; publisher did not execute or attest the comparison.",receipt=receipt.Clone() }));
        supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HashCombined(rtl))); supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HashCombined(wave))); supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HashCombined(imported)));
        var eng=Path.GetFullPath(args[9]); var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");
        var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));
        var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath); var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json")); InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HashCombined(inventory))); supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HashCombined(sourceBundle))); supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HashCombined(dependencies)));
    }
    var request=new StudioCompilerPublicationRequest("hybridcpu-opcode-bundle","Opcode bundle projection (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:HashCombined(sources[0]));
    Directory.CreateDirectory(args[7]); var publication=await new StudioSnapshotPublisher().PublishAsync(request,Path.GetFullPath(args[7])); Console.WriteLine("Opcode bundle candidate: "+publication.StableManifestPath); return;
}
if ((args.Length == 6 || args.Length == 8) && args[0] == "--opcode-outcome-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    foreach (var outputPath in args.Skip(4).Take(2))
    {
        var output = Path.GetFullPath(outputPath);
        foreach (var name in new[] { "HybridCPU ISE", "HybridCPU Compilers" })
        {
            var root = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name));
            if (output.Equals(root, StringComparison.OrdinalIgnoreCase) || output.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Protected output path.");
        }
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(output)!); dir is not null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor unsupported.");
    }
    var sources = args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();
    static string HashOpcode(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var design = BridgeHwirOpcodeLookup.Compile(sources[0], sources[1], sources[2], HashOpcode(sources[0]), HashOpcode(sources[1]), HashOpcode(sources[2]), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain);
    var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("slot.Opcode == 0", "slot.Opcode == 1", StringComparison.Ordinal));
    Require(!changed.AsSpan().SequenceEqual(sources[0]), "opcode mutation changes source");
    try { BridgeHwirOpcodeLookup.Compile(changed, sources[1], sources[2], HashOpcode(changed), HashOpcode(sources[1]), HashOpcode(sources[2]), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain); throw new InvalidOperationException("Changed opcode branch accepted"); }
    catch (InvalidDataException) { }
    var changedReturn = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("has no generated ISA descriptor.\");\r\n        return false;", "has no generated ISA descriptor.\");\r\n        return true;", StringComparison.Ordinal));
    if (changedReturn.AsSpan().SequenceEqual(sources[0])) changedReturn = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("has no generated ISA descriptor.\");\n        return false;", "has no generated ISA descriptor.\");\n        return true;", StringComparison.Ordinal));
    Require(!changedReturn.AsSpan().SequenceEqual(sources[0]), "opcode return mutation changes source");
    try { BridgeHwirOpcodeLookup.Compile(changedReturn, sources[1], sources[2], HashOpcode(changedReturn), HashOpcode(sources[1]), HashOpcode(sources[2]), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain); throw new InvalidOperationException("Changed opcode return accepted"); }
    catch (InvalidDataException) { }
    var changedPolicy = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[1]).Replace("StaticPolicies.TryGetValue(policyId,", "StaticPolicies.TryGetValue(\"OtherPolicy\",", StringComparison.Ordinal));
    Require(!changedPolicy.AsSpan().SequenceEqual(sources[1]), "opcode policy mutation changes source");
    try { BridgeHwirOpcodeLookup.Compile(sources[0], changedPolicy, sources[2], HashOpcode(sources[0]), HashOpcode(changedPolicy), HashOpcode(sources[2]), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain); throw new InvalidOperationException("Changed policy binding accepted"); }
    catch (InvalidDataException) { }
    var mlir = Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>())).Text);
    using (var file = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None)) file.Write(mlir);
    CompilationStageRecord[] report = [new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Catalog syntax projection; full semantic binding unqualified."),
        new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Opcode outcome candidate only."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"No RTL emitted by publisher."),
        new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No independent CPU verification."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
    var note = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.opcode-outcome-candidate/v1", status="unqualified", sourceHashes=sources.Select(HashOpcode).ToArray(),
        scope="Outcome classification only; descriptor payload and downstream legality not elaborated." }));
    var supplements = new List<StudioSupplementArtifact> { new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlir, HashOpcode(mlir)),
        new("opcode-outcome-candidate", StudioArtifactKind.CandidateRunProvenance, "opcode-outcome-candidate.json", note, HashOpcode(note)) };
    if (args.Length == 8)
    {
        string run = Path.GetFullPath(args[6]);
        if (!Directory.Exists(run) || (File.GetAttributes(run) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid candidate run directory.");
        byte[] ReadRun(string name, long limit) { var f = new FileInfo(Path.Combine(run, name)); if (!f.Exists || f.Length > limit || (f.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid run artifact: " + name); return File.ReadAllBytes(f.FullName); }
        var receiptBytes = ReadRun("receipt.json", 65536); using var receiptDoc = System.Text.Json.JsonDocument.Parse(receiptBytes); var receipt = receiptDoc.RootElement;
        var rtl = ReadRun("opcode.sv", 4_000_000); var wave = ReadRun("opcode.vcd", 32_000_000); var vectors = ReadRun("vectors.txt", 4_000_000);
        if (receipt.GetProperty("schema").GetString() != "circuitweave.opcode-outcome-windows-run/v1" || receipt.GetProperty("cases").GetInt32() != 65536 ||
            receipt.GetProperty("mlirSha256").GetString() != HashOpcode(mlir) || receipt.GetProperty("rtlSha256").GetString() != HashOpcode(rtl) ||
            receipt.GetProperty("waveformSha256").GetString() != HashOpcode(wave) || receipt.GetProperty("vectorsSha256").GetString() != HashOpcode(vectors) ||
            !receipt.GetProperty("sourceHashes").EnumerateArray().Select(x => x.GetString()).SequenceEqual(sources.Select(HashOpcode)))
            throw new InvalidDataException("Opcode run receipt differs from supplied artifacts.");
        var imported = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.imported-windows-candidate/v1", status="unattested-candidate", scope="Caller-supplied hashes match; publisher did not execute or attest the tools or equivalence.", receipt=receipt.Clone() }));
        supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,HashOpcode(rtl)));
        supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,HashOpcode(wave)));
        supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,HashOpcode(imported)));
        var eng = Path.GetFullPath(args[7]); var reportPath = Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");
        var inventory = InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));
        var sourceBundle = InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath);
        var dependencies = File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json")); InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
        supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,HashOpcode(inventory)));
        supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,HashOpcode(sourceBundle)));
        supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,HashOpcode(dependencies)));
    }
    var request = new StudioCompilerPublicationRequest("hybridcpu-opcode-outcome", "Opcode outcome projection (candidate)", design.CanonicalDigest, design,
        new HwTargetDescription("portable","generic","circt"), report, Supplements:supplements, SourceDigest:HashOpcode(sources[0]));
    Directory.CreateDirectory(args[5]);
    var publication = await new StudioSnapshotPublisher().PublishAsync(request, Path.GetFullPath(args[5]));
    Console.WriteLine("Opcode outcome candidate: " + publication.StableManifestPath); return;
}
if (args.Length == 3 && args[0] == "--empty-guard-vectors")
{
    if (!Path.IsPathFullyQualified(args[1]) || !Path.IsPathFullyQualified(args[2])) throw new InvalidDataException("Absolute paths required.");
    var outputPath=Path.GetFullPath(args[2]);
    foreach (var name in new[] { "HybridCPU ISE", "HybridCPU Compilers" }) { var root=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),name)); if (outputPath.Equals(root,StringComparison.OrdinalIgnoreCase) || outputPath.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Protected output path."); }
    for(var dir=new DirectoryInfo(Path.GetDirectoryName(outputPath)!);dir is not null;dir=dir.Parent) if(dir.Exists && (dir.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked output ancestor unsupported.");
    var rootNode=CSharpSyntaxTree.ParseText(File.ReadAllText(args[1])).GetRoot();
    var decoderType=rootNode.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="DeclarativeDecoderPipeline");
    var emptyMethod=decoderType.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="TryDecodeEmptySlot");
    var branches=emptyMethod.Body!.Statements.OfType<IfStatementSyntax>().Take(2).ToArray();
    Require(branches.Length==2 && branches[0].Statement.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(m=>m.ToString()=="DecodeFailureCode.BundleShape") && branches[1].Statement.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(m=>m.ToString()=="DecodeFailureCode.Sideband"),"source failure branch identities");
    var code="using System; public struct Slot { public ulong Word0, Word1, Word2, Word3; } public struct Metadata { public object? DmaStreamComputeDescriptor, AcceleratorCommandDescriptor; } public static class EmptyGuardOracle { public static int Run(ulong[] words, bool dma, bool accelerator) { var slot=new Slot { Word0=words[0],Word1=words[1],Word2=words[2],Word3=words[3] }; var slotMetadata=new Metadata { DmaStreamComputeDescriptor=dma ? new object() : null, AcceleratorCommandDescriptor=accelerator ? new object() : null }; if ("+branches[0].Condition.ToFullString()+") return 1; if ("+branches[1].Condition.ToFullString()+") return 2; return 0; } }";
    var refs=((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries).Select(p=>MetadataReference.CreateFromFile(p));
    var compilation=CSharpCompilation.Create("EmptyGuardOracle",[CSharpSyntaxTree.ParseText(code,new CSharpParseOptions(LanguageVersion.Preview))],refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image=new MemoryStream(); var emit=compilation.Emit(image); Require(emit.Success,"Empty guard oracle compile: "+string.Join("; ",emit.Diagnostics)); image.Position=0;
    var oracle=AssemblyLoadContext.Default.LoadFromStream(image).GetType("EmptyGuardOracle")!.GetMethod("Run")!;
    using var writer=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    for(var carrier=0;carrier<5;carrier++) for(var flags=0;flags<4;flags++) { var words=new ulong[4]; if(carrier>0) words[carrier-1]=1; var result=(int)oracle.Invoke(null,[words,(flags&1)!=0,(flags&2)!=0])!; writer.WriteLine(string.Join(" ",words.Select(w=>w.ToString("x16")))+$" {(flags&1):x1} {((flags>>1)&1):x1} {result:x1}"); }
    Console.WriteLine("Empty-slot source guard projection emitted 20 vectors; descriptor objects reduced to presence."); return;
}
if (args.Length == 5 && args[0] is "--raw-slot-vectors" or "--raw-bundle-vectors")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    var outputPath = Path.GetFullPath(args[4]);
    foreach (var name in new[] { "HybridCPU ISE", "HybridCPU Compilers" })
    {
        var protectedRoot = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name));
        if (outputPath.Equals(protectedRoot, StringComparison.OrdinalIgnoreCase) || outputPath.StartsWith(Path.TrimEndingDirectorySeparator(protectedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Protected output path.");
    }
    for (var dir = new DirectoryInfo(Path.GetDirectoryName(outputPath)!); dir is not null; dir = dir.Parent)
        if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor unsupported.");
    var stageRoot = CSharpSyntaxTree.ParseText(File.ReadAllText(args[1])).GetRoot();
    var layoutRoot = CSharpSyntaxTree.ParseText(File.ReadAllText(args[2])).GetRoot();
    var metaRoot = CSharpSyntaxTree.ParseText(File.ReadAllText(args[3])).GetRoot();
    var raw = stageRoot.DescendantNodes().OfType<RecordDeclarationSyntax>().Single(x => x.Identifier.ValueText == "RawSlot");
    var read = stageRoot.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x => x.Identifier.ValueText == "RawSlotReader").Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == "Read");
    var bundleMode = args[0] == "--raw-bundle-vectors";
    var bundleClasses = bundleMode ? string.Concat(stageRoot.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(x => x.Identifier.ValueText is "RawBundle" or "RawBundleReader").Select(x => x.ToFullString())) : "";
    var carrier = layoutRoot.DescendantNodes().OfType<StructDeclarationSyntax>().Single(x => x.Identifier.ValueText == "VLIW_Instruction");
    var fields = carrier.Members.OfType<FieldDeclarationSyntax>().Where(x => x.Declaration.Variables.Any(v => new[] { "word0", "word1", "word2", "word3" }.Contains(v.Identifier.ValueText)));
    var properties = carrier.Members.OfType<PropertyDeclarationSyntax>().Where(x => new[] { "Word0", "Word1", "Word2", "Word3", "OpCode" }.Contains(x.Identifier.ValueText));
    var count = metaRoot.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(x => x.Declaration.Variables.Any(v => v.Identifier.ValueText == "BundleSlotCount"));
    var wrapper = bundleMode ? "public static class BundleOracle { public static ulong[] Run(ulong[] words, int length) { var input = new VLIW_Instruction[length]; for(int i=0;i<length;i++) { input[i].Word0=words[i*4]; input[i].Word1=words[i*4+1]; input[i].Word2=words[i*4+2]; input[i].Word3=words[i*4+3]; } var bundle=RawBundleReader.Read(input); var output=new ulong[40]; for(int i=0;i<8;i++) { var s=bundle.Slots[i]; output[i*5]=s.Opcode; output[i*5+1]=s.Word0; output[i*5+2]=s.Word1; output[i*5+3]=s.Word2; output[i*5+4]=s.Word3; } return output; } }" : "";
    var projection = "using System; using System.Collections.Immutable; using HybridCPU_ISE.Arch; using YAKSys_Hybrid_CPU.Core; namespace HybridCPU_ISE.Arch { public struct VLIW_Instruction { " +
        string.Concat(fields.Select(x => x.ToFullString())) + string.Concat(properties.Select(x => x.ToFullString())) + " } } namespace YAKSys_Hybrid_CPU.Core { public class BundleMetadata { " + count.ToFullString() + " } } namespace YAKSys_Hybrid_CPU.Core.Decoder { " + raw.ToFullString() + " public static class RawSlotReader { " + read.ToFullString() + " } " + bundleClasses + wrapper + " }";
    var references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(p => MetadataReference.CreateFromFile(p));
    var compilation = CSharpCompilation.Create("RawSlotOracle", [CSharpSyntaxTree.ParseText(projection, new CSharpParseOptions(LanguageVersion.Preview))], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var image = new MemoryStream(); var emitted = compilation.Emit(image);
    Require(emitted.Success, "Raw-slot source oracle compile: " + string.Join("; ", emitted.Diagnostics));
    image.Position = 0; var assembly = AssemblyLoadContext.Default.LoadFromStream(image);
    if (bundleMode)
    {
        var oracle = assembly.GetType("YAKSys_Hybrid_CPU.Core.Decoder.BundleOracle")!.GetMethod("Run")!;
        var bundleRandom = new Random(912733);
        using var outputBundle = new StreamWriter(new FileStream(args[4],FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
        foreach (var length in new[] { 0,1,7,8,9,12 }) for (var i=0;i<128;i++)
        {
            var input=new ulong[Math.Max(8,length)*4]; for(var n=0;n<input.Length;n++) { var bytes=new byte[8]; bundleRandom.NextBytes(bytes); input[n]=System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes); }
            if (length == 8) { var emptySlot=i%8; input[emptySlot*4] &= 0x0000ffffffffffffUL; if ((i/8)%2==0) for(var n=0;n<4;n++) input[emptySlot*4+n]=0; }
            bool valid=true; ulong[] result;
            try { result=(ulong[])oracle.Invoke(null,[input,length])!; }
            catch(TargetInvocationException e) when(e.InnerException is ArgumentException) { valid=false; result=new ulong[40]; }
            outputBundle.WriteLine(length.ToString("x8")+" "+string.Join(" ",input.Take(32).Select(v=>v.ToString("x16")))+" "+(valid?"1":"0")+" "+string.Join(" ",result.Select(v=>v.ToString("x16"))));
        }
        Console.WriteLine("Raw-bundle source AST oracle emitted 768 vectors; invalid outputs unspecified."); return;
    }
    var carrierType = assembly.GetType("HybridCPU_ISE.Arch.VLIW_Instruction")!;
    var method = assembly.GetType("YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader")!.GetMethod("Read")!;
    var random = new Random(17931); var data = new byte[32]; var indices = new[] { 0,1,2,3,4,5,6,7,8,9,-1,int.MinValue };
    using var output = new StreamWriter(new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
    foreach (var index in indices) for (var i = 0; i < 256; i++)
    {
        random.NextBytes(data); var words = Enumerable.Range(0,4).Select(n => System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(n*8,8))).ToArray();
        var value = Activator.CreateInstance(carrierType)!;
        for (var n = 0; n < 4; n++) carrierType.GetProperty("Word" + n)!.SetValue(value, words[n]);
        object? result = null; bool valid = true;
        try { result = method.Invoke(null, [value,index]); }
        catch (TargetInvocationException e) when (e.InnerException is ArgumentOutOfRangeException) { valid = false; }
        ushort opcode = valid ? (ushort)result!.GetType().GetProperty("Opcode")!.GetValue(result)! : (ushort)0;
        var observed = valid ? Enumerable.Range(0,4).Select(n => (ulong)result!.GetType().GetProperty("Word" + n)!.GetValue(result)!).ToArray() : new ulong[4];
        output.WriteLine($"{unchecked((uint)index):x8} {words[0]:x16} {words[1]:x16} {words[2]:x16} {words[3]:x16} {(valid ? 1 : 0):x1} {opcode:x4} {observed[0]:x16} {observed[1]:x16} {observed[2]:x16} {observed[3]:x16}");
    }
    Console.WriteLine("Raw-slot source AST oracle emitted 3072 vectors; invalid calls record exception only.");
    return;
}
if ((args.Length == 5 || args.Length == 6 || args.Length == 7 || args.Length == 8) && args[0] is "--raw-bundle-hwir" or "--raw-bundle-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    var output=Path.GetFullPath(args[4]);
    foreach (var name in new[] { "HybridCPU ISE", "HybridCPU Compilers" }) { var root=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),name)); if (output.Equals(root,StringComparison.OrdinalIgnoreCase) || output.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Protected output path."); }
    for (var dir=new DirectoryInfo(Path.GetDirectoryName(output)!);dir is not null;dir=dir.Parent) if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked output ancestor unsupported.");
    if (args.Length>=6) {
        var destination=Path.GetFullPath(args[5]);
        foreach (var name in new[] { "HybridCPU ISE", "HybridCPU Compilers" }) { var root=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),name)); if (destination.Equals(root,StringComparison.OrdinalIgnoreCase) || destination.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Protected publication path."); }
        for (var dir=new DirectoryInfo(destination);dir is not null;dir=dir.Parent) if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked publication ancestor unsupported.");
    }
    var sources=args.Skip(1).Take(3).Select(File.ReadAllBytes).ToArray();
    static string DigestBundle(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var design=BridgeHwirRawSlot.CompileBundle(sources[0],sources[1],sources[2],DigestBundle(sources[0]),DigestBundle(sources[1]),DigestBundle(sources[2]),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli"));
    Require(design.Design.Modules.Single(m=>m.Id=="raw_bundle_projection").Instances.Count==25,"eight raw-slot readers and classifiers plus empty-prefix instance");
    var changed=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sources[0]).Replace("slotIndex < bundle.Length", "slotIndex <= bundle.Length", StringComparison.Ordinal));
    Require(!changed.AsSpan().SequenceEqual(sources[0]),"bundle mutation changes source");
    try { BridgeHwirRawSlot.CompileBundle(changed,sources[1],sources[2],DigestBundle(changed),DigestBundle(sources[1]),DigestBundle(sources[2]),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli")); throw new InvalidOperationException("Changed bundle loop accepted"); }
    catch (InvalidDataException) { }
    foreach (var (before, after) in new[] {
        ("slot.Word0 != 0 || slot.Word1 != 0", "slot.Word0 != 0 && slot.Word1 != 0"),
        ("slotMetadata.DmaStreamComputeDescriptor is not null ||", "slotMetadata.DmaStreamComputeDescriptor is not null &&"),
        ("canonicalSlots.Add(emptySlot);", "canonicalSlots.Add(emptySlot); break;"),
        ("DecodeFailureCode.BundleShape,\r\n                slot.SlotIndex,\r\n                \"empty-slot\"", "DecodeFailureCode.Sideband,\r\n                slot.SlotIndex,\r\n                \"empty-slot\"") })
    {
        var sourceText=Encoding.UTF8.GetString(sources[0]);
        var matchText=before.Replace("\r\n",sourceText.Contains("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n",StringComparison.Ordinal);
        var replacement=after.Replace("\r\n",sourceText.Contains("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n",StringComparison.Ordinal);
        var mutation=Encoding.UTF8.GetBytes(sourceText.Replace(matchText,replacement,StringComparison.Ordinal));
        Require(!mutation.AsSpan().SequenceEqual(sources[0]),"empty guard mutation changes source");
        try { BridgeHwirRawSlot.CompileBundle(mutation,sources[1],sources[2],DigestBundle(mutation),DigestBundle(sources[1]),DigestBundle(sources[2]),"1bfe41a49cf11c80fa6c6aee87accb54b78b331f",new HwToolchainIdentity("11.0.100","15.0","hwp-hwir-comb-v1","circt-cli")); throw new InvalidOperationException("Changed empty guard accepted"); }
        catch (InvalidDataException) { }
    }
    var outputBytes = args[0] == "--raw-bundle-hwir" ? new CanonicalHwirSerializer().Serialize(design) :
        Encoding.UTF8.GetBytes(new HierarchicalCirctMlirLowerer().LowerToMlir(design,new HardwareBackendOptions("circt-cli","",null,new Dictionary<string,string>())).Text);
    using (var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(outputBytes);
    if (args.Length>=6)
    {
        if (args[0]!="--raw-bundle-mlir") throw new InvalidDataException("Publication requires MLIR.");
        var workspace=Path.GetFullPath(args[5]); Directory.CreateDirectory(workspace);
        CompilationStageRecord[] report=[new(CompilationStage.SymbolResolution,CompilationStageStatus.NotRun,"Exact source syntax checked; full semantic closure not established."),new(CompilationStage.HardwareIrValidation,CompilationStageStatus.Completed,"Eight-slot combinational projection; valid is an unqualified exception adaptation."),new(CompilationStage.RtlEmission,CompilationStageStatus.NotRun,"No RTL emitted by publisher."),new(CompilationStage.IndependentVerification,CompilationStageStatus.NotRun,"No independent bundle equivalence."),new(CompilationStage.EvidencePromotion,CompilationStageStatus.NotRun,"Candidate only.")];
        var note=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.raw-bundle-candidate/v1",status="unqualified",sourceHashes=sources.Select(DigestBundle).ToArray(),scope="Caller-supplied bytes; eight-slot structural candidate; valid is not a qualified exception mapping." }));
        var supplements=new List<StudioSupplementArtifact> { new("hierarchy-mlir",StudioArtifactKind.Mlir,"hierarchy.mlir",outputBytes,DigestBundle(outputBytes)),new("raw-bundle-candidate",StudioArtifactKind.CandidateRunProvenance,"raw-bundle-candidate.json",note,DigestBundle(note)) };
        if(args.Length>=7)
        {
            var run=Path.GetFullPath(args[6]); if(!Directory.Exists(run) || (File.GetAttributes(run)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid bundle run directory.");
            byte[] ReadRun(string name,int max) { var info=new FileInfo(Path.Combine(run,name)); if(!info.Exists || info.Length>max || (info.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Invalid run artifact: "+name); return File.ReadAllBytes(info.FullName); }
            var receiptBytes=ReadRun("receipt.json",65536); using var receiptDoc=System.Text.Json.JsonDocument.Parse(receiptBytes); var receipt=receiptDoc.RootElement;
            var rtl=ReadRun("bundle.sv",1048576); var vectors=ReadRun("vectors.txt",16777216); var wave=ReadRun("bundle.vcd",16777216);
            var hashes=receipt.GetProperty("sources").EnumerateArray().Select(x=>x.GetProperty("sha256").GetString()).ToArray();
            if(receipt.GetProperty("schema").GetString()!="circuitweave.raw-bundle-windows-run/v1" || receipt.GetProperty("status").GetString()!="finite-candidate" || receipt.GetProperty("cases").GetInt32()!=768 || !hashes.SequenceEqual(sources.Select(DigestBundle)) || receipt.GetProperty("mlirSha256").GetString()!=DigestBundle(outputBytes) || receipt.GetProperty("rtlSha256").GetString()!=DigestBundle(rtl) || receipt.GetProperty("vectorsSha256").GetString()!=DigestBundle(vectors) || receipt.GetProperty("waveformSha256").GetString()!=DigestBundle(wave)) throw new InvalidDataException("Raw-bundle run identity differs.");
            var imported=Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema="circuitweave.imported-windows-candidate/v1", status="unattested-candidate", scope="Caller-supplied hashes match; publisher did not execute or attest the tools or equivalence.", receipt=receipt.Clone() }));
            supplements.Add(new("windows-candidate-rtl",StudioArtifactKind.SystemVerilog,"candidate.sv",rtl,DigestBundle(rtl))); supplements.Add(new("windows-candidate-waveform",StudioArtifactKind.VcdWaveform,"candidate.vcd",wave,DigestBundle(wave))); supplements.Add(new("windows-candidate-receipt",StudioArtifactKind.CandidateRunProvenance,"candidate-receipt.json",imported,DigestBundle(imported)));
        }
        if(args.Length==8)
        {
            var eng=Path.GetFullPath(args[7]); var reportPath=Path.Combine(eng,"hybridcpu-debug-member-dependencies-v3.json");
            var inventory=InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-source-coverage-index-v40.json")),reportPath,Path.Combine(eng,"hybridcpu-debug-source-bytes-v3.json"),Path.Combine(eng,"hybridcpu-debug-project-graph-v3.json"),Path.Combine(eng,"hybridcpu-debug-msbuild-import-graph-v1.json"));
            var sourceBundle=InventoryEvidenceValidator.CreateCapturedSources(inventory,reportPath); var dependencies=File.ReadAllBytes(Path.Combine(eng,"hybridcpu-debug-dependency-index-v2.json")); InventoryEvidenceValidator.ValidateDependencies(dependencies,reportPath);
            supplements.Add(new("source-inventory",StudioArtifactKind.SourceInventory,"source-inventory.json",inventory,DigestBundle(inventory))); supplements.Add(new("captured-sources",StudioArtifactKind.CapturedSources,"captured-sources.json",sourceBundle,DigestBundle(sourceBundle))); supplements.Add(new("source-dependencies",StudioArtifactKind.SourceDependencies,"source-dependencies.json",dependencies,DigestBundle(dependencies)));
        }
        var request=new StudioCompilerPublicationRequest("hybridcpu-raw-bundle-projection","Raw bundle projection (candidate)",design.CanonicalDigest,design,new HwTargetDescription("portable","generic","circt"),report,Supplements:supplements,SourceDigest:DigestBundle(sources[0]));
        var publication=await new StudioSnapshotPublisher().PublishAsync(request,workspace); Console.WriteLine("Bundle candidate publication: "+publication.StableManifestPath);
    }
    Console.WriteLine("Eight-slot raw bundle candidate validated; no decoder or exception proof."); return;
}
if ((args.Length == 5 || args.Length == 6 || args.Length == 7 || args.Length == 8) && args[0] == "--raw-slot-mlir")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p))) throw new InvalidDataException("Absolute paths required.");
    var protectedRoots = new[] { "HybridCPU ISE", "HybridCPU Compilers" }.Select(name => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name))).ToArray();
    foreach (var output in args.Skip(4).Take(args.Length >= 7 ? 2 : args.Length - 4))
    {
        var full = Path.GetFullPath(output);
        if (protectedRoots.Any(root => full.Equals(root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Output inside protected source trees forbidden.");
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(full)!); dir is not null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor unsupported.");
    }
    var stages = File.ReadAllBytes(args[1]); var layout = File.ReadAllBytes(args[2]); var metadata = File.ReadAllBytes(args[3]);
    static string HashRaw(byte[] value) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(value)).ToLowerInvariant();
    var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var design = BridgeHwirRawSlot.Compile(stages, layout, metadata, HashRaw(stages), HashRaw(layout), HashRaw(metadata), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain);
    var mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
    using (var output = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None))
    using (var writer = new StreamWriter(output, new UTF8Encoding(false))) writer.Write(mlir.Text);
    var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(layout).Replace("(word0 >> 48) & 0xFFFF", "(word0 >> 47) & 0xFFFF", StringComparison.Ordinal));
    Require(!mutant.AsSpan().SequenceEqual(layout), "raw slot mutant changes source");
    try { BridgeHwirRawSlot.Compile(stages, mutant, metadata, HashRaw(stages), HashRaw(mutant), HashRaw(metadata), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain); throw new InvalidOperationException("Changed opcode getter accepted"); }
    catch (InvalidDataException) { }
    var typeMutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(layout).Replace("public ulong Word1", "public uint Word1", StringComparison.Ordinal));
    Require(!typeMutant.AsSpan().SequenceEqual(layout), "raw slot type mutant changes source");
    try { BridgeHwirRawSlot.Compile(stages, typeMutant, metadata, HashRaw(stages), HashRaw(typeMutant), HashRaw(metadata), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", toolchain); throw new InvalidOperationException("Changed word property type accepted"); }
    catch (InvalidDataException) { }
    if (args.Length >= 6)
    {
        var workspace = Path.GetFullPath(args[5]);
        for (var dir = new DirectoryInfo(workspace); dir is not null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output directory unsupported.");
        Directory.CreateDirectory(workspace);
        var bytes = Encoding.UTF8.GetBytes(mlir.Text);
        CompilationStageRecord[] stagesReport = [new(CompilationStage.SymbolResolution, CompilationStageStatus.NotRun, "Source syntax projected; full semantic binding not established."),
            new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Raw-slot combinational projection only; valid is a candidate representation of an exception."),
            new(CompilationStage.RtlEmission, CompilationStageStatus.NotRun, "RTL not emitted by publisher."),
            new(CompilationStage.IndependentVerification, CompilationStageStatus.NotRun, "No independent source or decoder proof."),
            new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "Candidate only.")];
        var note = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema = "circuitweave.raw-slot-candidate/v1", status = "unqualified", stagesSha256 = HashRaw(stages), layoutSha256 = HashRaw(layout), metadataSha256 = HashRaw(metadata), scope = "Caller-supplied source bytes; syntax projection only; valid is not a qualified exception mapping." }));
        var supplements = new List<StudioSupplementArtifact> { new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", bytes, HashRaw(bytes)), new("raw-slot-candidate", StudioArtifactKind.CandidateRunProvenance, "raw-slot-candidate.json", note, HashRaw(note)) };
        if (args.Length >= 7)
        {
            var run = Path.GetFullPath(args[6]);
            if (!Directory.Exists(run) || (File.GetAttributes(run) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid candidate run directory.");
            byte[] ReadRun(string name, int max) { var path = Path.Combine(run, name); var info = new FileInfo(path); if (!info.Exists || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid run artifact: " + name); return File.ReadAllBytes(path); }
            var receiptBytes = ReadRun("receipt.json", 65536); using var receiptDoc = System.Text.Json.JsonDocument.Parse(receiptBytes);
            var receipt = receiptDoc.RootElement; var rtl = ReadRun("candidate.sv", 1048576); var vectors = ReadRun("vectors.txt", 16777216); var waveform = ReadRun("candidate.vcd", 16777216);
            var sourceHashes = receipt.GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("sha256").GetString()).ToArray();
            if (receipt.GetProperty("schema").GetString() != "circuitweave.raw-slot-windows-run/v1" || receipt.GetProperty("status").GetString() != "finite-candidate" || receipt.GetProperty("cases").GetInt32() != 3072 ||
                !sourceHashes.SequenceEqual(new[] { HashRaw(stages), HashRaw(layout), HashRaw(metadata) }) || receipt.GetProperty("mlirSha256").GetString() != HashRaw(bytes) ||
                receipt.GetProperty("rtlSha256").GetString() != HashRaw(rtl) || receipt.GetProperty("vectorsSha256").GetString() != HashRaw(vectors) || receipt.GetProperty("waveformSha256").GetString() != HashRaw(waveform))
                throw new InvalidDataException("Raw-slot candidate run identity differs.");
            var imported = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { schema = "circuitweave.imported-windows-candidate/v1", status = "unattested-candidate", scope = "Caller-supplied receipt and hashes match; publisher did not execute or attest RTL, tools or equivalence.", receipt = receipt.Clone() }));
            supplements.Add(new("windows-candidate-rtl", StudioArtifactKind.SystemVerilog, "candidate.sv", rtl, HashRaw(rtl)));
            supplements.Add(new("windows-candidate-waveform", StudioArtifactKind.VcdWaveform, "candidate.vcd", waveform, HashRaw(waveform)));
            supplements.Add(new("windows-candidate-receipt", StudioArtifactKind.CandidateRunProvenance, "candidate-receipt.json", imported, HashRaw(imported)));
        }
        if (args.Length == 8)
        {
            var eng = Path.GetFullPath(args[7]);
            var report = Path.Combine(eng, "hybridcpu-debug-member-dependencies-v3.json");
            var inventory = InventoryEvidenceValidator.ValidateAndAnnotate(File.ReadAllBytes(Path.Combine(eng, "hybridcpu-debug-source-coverage-index-v40.json")), report,
                Path.Combine(eng, "hybridcpu-debug-source-bytes-v3.json"), Path.Combine(eng, "hybridcpu-debug-project-graph-v3.json"), Path.Combine(eng, "hybridcpu-debug-msbuild-import-graph-v1.json"));
            var sourceBundle = InventoryEvidenceValidator.CreateCapturedSources(inventory, report);
            var dependencies = File.ReadAllBytes(Path.Combine(eng, "hybridcpu-debug-dependency-index-v2.json"));
            InventoryEvidenceValidator.ValidateDependencies(dependencies, report);
            supplements.Add(new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, HashRaw(inventory)));
            supplements.Add(new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", sourceBundle, HashRaw(sourceBundle)));
            supplements.Add(new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, HashRaw(dependencies)));
        }
        var request = new StudioCompilerPublicationRequest("hybridcpu-raw-slot-projection", "Raw slot projection (candidate)", design.CanonicalDigest, design,
            new HwTargetDescription("portable", "generic", "circt"), stagesReport,
            Supplements: supplements, SourceDigest: HashRaw(stages));
        var publication = await new StudioSnapshotPublisher().PublishAsync(request, workspace);
        Console.WriteLine("Candidate publication: " + publication.StableManifestPath);
    }
    Console.WriteLine("Raw slot candidate HWIR and changed getter refusal PASS; no full decoder proof.");
    return;
}
if ((args.Length == 4 || args.Length == 5) && args[0] == "--scheduler-call-publish")
{
    if (args.Skip(1).Any(p => !Path.IsPathFullyQualified(p)) || !Directory.Exists(args[3])) throw new ArgumentException("Absolute source and existing output paths required.");
    var outputPath = Path.GetFullPath(args[3]);
    foreach (var protectedRoot in new[] { Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "HybridCPU ISE")),
                                          Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "HybridCPU Compilers")) })
        if (outputPath.Equals(protectedRoot, StringComparison.OrdinalIgnoreCase) || outputPath.StartsWith(Path.TrimEndingDirectorySeparator(protectedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Output inside protected source trees is forbidden.");
    for (var dir = new DirectoryInfo(outputPath); dir is not null; dir = dir.Parent)
        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor is unsupported.");
    var schedulerBytes = File.ReadAllBytes(args[1]); var methodBytes = File.ReadAllBytes(args[2]);
    var prefixCandidate = BridgeHwirSchedulerCounterCall.Compile(schedulerBytes, methodBytes,
        "c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf", "4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d",
        "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"), false);
    var mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(prefixCandidate.Design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
    var mlirBytes = Encoding.UTF8.GetBytes(mlir.Text);
    var supplements = new List<StudioSupplementArtifact> { new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, mlir.ContentDigest) };
    if (args.Length == 5)
    {
        if (!Path.IsPathFullyQualified(args[4])) throw new InvalidDataException("Candidate directory must be absolute.");
        var run = new DirectoryInfo(args[4]);
        if (!run.Exists || (run.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Candidate directory missing or linked.");
        byte[] ReadBounded(string name, int maximum)
        {
            var info = new FileInfo(Path.Combine(run.FullName, name));
            if (!info.Exists || info.Length is < 1 || info.Length > maximum || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Candidate file missing, linked or oversized: " + name);
            return File.ReadAllBytes(info.FullName);
        }
        static string Digest(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        var receiptBytes = ReadBounded("receipt.json", 65536); using var receiptDoc = System.Text.Json.JsonDocument.Parse(receiptBytes);
        var report = receiptDoc.RootElement; var rtl = ReadBounded("prefix.sv", 1048576); var vectors = ReadBounded("vectors.txt", 16777216);
        if (report.GetProperty("schema").GetString() != "circuitweave.scheduler-prefix-source-oracle/v1" || report.GetProperty("status").GetString() != "finite-candidate" ||
            report.GetProperty("cases").GetInt32() != 32768 || report.GetProperty("schedulerSha256").GetString() != prefixCandidate.SchedulerSha256 ||
            report.GetProperty("methodSha256").GetString() != prefixCandidate.MethodSha256 || report.GetProperty("mlirSha256").GetString() != mlir.ContentDigest ||
            report.GetProperty("rtlSha256").GetString() != Digest(rtl) || report.GetProperty("vectorsSha256").GetString() != Digest(vectors) ||
            report.GetProperty("evaluatedProperties").GetProperty("CheckForOverflowUnderflow").GetString() != "false")
            throw new InvalidDataException("Candidate receipt, source, MLIR or RTL identity differs.");
        if (report.TryGetProperty("waveformSha256", out var waveformHash))
        {
            var waveform = ReadBounded("prefix.vcd", 16 * 1024 * 1024);
            if (waveformHash.ValueKind != System.Text.Json.JsonValueKind.String || waveformHash.GetString() != Digest(waveform))
                throw new InvalidDataException("Candidate waveform identity differs.");
            supplements.Add(new("windows-candidate-waveform", StudioArtifactKind.VcdWaveform, "candidate.vcd", waveform, Digest(waveform)));
        }
        var note = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.imported-windows-candidate/v1", status = "unattested-candidate",
            scope = "Caller-supplied receipt and hashes match; publisher did not execute or attest MSBuild, simulation, RTL or equivalence.", receipt = report.Clone() });
        supplements.Add(new("windows-candidate-rtl", StudioArtifactKind.SystemVerilog, "candidate.sv", rtl, Digest(rtl)));
        supplements.Add(new("windows-candidate-receipt", StudioArtifactKind.CandidateRunProvenance, "candidate-receipt.json", note, Digest(note)));
    }
    CompilationStageRecord[] stages = [new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Captured call-prefix projection; project overflow mode supplied as unchecked."),
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Combinational prefix only; no scheduler cycle contract."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.NotRun, "No RTL included."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.NotRun, "No independent cycle or full-method proof."),
        new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "No evidence promotion.")];
    var request = new StudioCompilerPublicationRequest("scheduler-call-prefix", "Scheduler call prefix (not clocked)", prefixCandidate.Design.CanonicalDigest,
        prefixCandidate.Design, new HwTargetDescription("portable", "generic", "circt"), stages,
        Supplements: supplements,
        SourceDigest: prefixCandidate.MethodSha256);
    var receipt = await new StudioSnapshotPublisher().PublishAsync(request, args[3]);
    Console.WriteLine("Candidate-only source call prefix: " + receipt.StableManifestPath + "; unchecked setting supplied, no clock/reset/stall qualification.");
    return;
}
if (args.Length == 4 && args[0] == "--scheduler-cycle-rtl")
{
    var scheduler = File.ReadAllBytes(args[1]); var method = File.ReadAllBytes(args[2]);
    var tool = new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-init-enable-v1", "candidate");
    var schedulerCandidate = BridgeHwirSchedulerCycleCounter.Compile(scheduler, method,
        "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false);
    Require(schedulerCandidate.SmtWays == 4 && schedulerCandidate.TdmPeriod == 64, "scheduler source parameters");
    var rtl = new ClockedRegisterSystemVerilogEmitter().Emit(schedulerCandidate.Design);
    using var output = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    output.Write(Encoding.UTF8.GetBytes(rtl));
    Console.WriteLine("Source-bound scheduler counter HWIR validated and RTL emitted; call edge maps one invocation attempt, guard maps null/eight-slot check, no runtime reset.");
    return;
}
if (args.Length == 6 && args[0] == "--scheduler-tdm-rtl")
{
    var scheduler = File.ReadAllBytes(args[1]); var method = File.ReadAllBytes(args[2]); var admission = File.ReadAllBytes(args[3]); var eligibility = File.ReadAllBytes(args[4]);
    var tool = new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-init-enable-v1", "candidate");
    var schedulerTdm = BridgeHwirSchedulerTdmPhase.Compile(scheduler, method, admission, eligibility,
        "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false);
    Require(schedulerTdm.SmtWays == 4 && schedulerTdm.TdmPeriod == 64, "scheduler TDM source parameters");
    var tdmModule = schedulerTdm.Design.Design.Modules.Single();
    var bypassNodes = tdmModule.Nodes.Select(node => node is HwOutputDriveNode drive && drive.OutputPort == "force_tdm"
        ? drive with { Value = "background_ready" } : node).ToArray();
    var bypass = new FailClosedHardwareIrValidator().Validate(schedulerTdm.Design.Design with
        { Modules = [tdmModule with { Nodes = bypassNodes }] });
    Require(!bypass.Accepted, "clocked TDM output bypassing registered counter is refused");
    var changedAdmission = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(admission)
        .Replace("((scanIndex + 1) % SMT_WAYS)", "((scanIndex + 2) % SMT_WAYS)", StringComparison.Ordinal));
    Require(!changedAdmission.AsSpan().SequenceEqual(admission), "legacy rank mutation changes source bytes");
    try
    {
        BridgeHwirSchedulerTdmPhase.Compile(scheduler, method, changedAdmission, eligibility,
            "1bfe41a49cf11c80fa6c6b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d", tool, false);
        throw new InvalidOperationException("Changed legacy rank formula was accepted.");
    }
    catch (InvalidDataException) { }
    var changedScheduler = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(scheduler)
        .Replace("(ReadyMask & 0b1110) != 0", "(ReadyMask & 0b1100) != 0", StringComparison.Ordinal));
    Require(!changedScheduler.AsSpan().SequenceEqual(scheduler), "background ready-mask mutation changes source bytes");
    try
    {
        BridgeHwirSchedulerTdmPhase.Compile(changedScheduler, method, admission, eligibility,
            "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false);
        throw new InvalidOperationException("Changed background eligibility predicate was accepted.");
    }
    catch (InvalidDataException) { }
    var rtl = new ClockedRegisterSystemVerilogEmitter().Emit(schedulerTdm.Design);
    using var output = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    output.Write(Encoding.UTF8.GetBytes(rtl));
    Console.WriteLine("Source-bound TDM, four-way eligibility normalization, port valid/non-null mask, and legacy rank formula validated; RTL emitted.");
    return;
}
if (args.Length == 8 && args[0] == "--scheduler-tdm-publish")
{
    var scheduler = File.ReadAllBytes(args[1]); var method = File.ReadAllBytes(args[2]); var admission = File.ReadAllBytes(args[3]); var eligibility = File.ReadAllBytes(args[4]);
    var tool = new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-init-enable-phase-output-v1", "candidate");
    var schedulerTdm = BridgeHwirSchedulerTdmPhase.Compile(scheduler, method, admission, eligibility,
        "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false);
    var rtl = new ClockedRegisterSystemVerilogEmitter().Emit(schedulerTdm.Design);
    if (!Path.IsPathFullyQualified(args[5]) || !Path.IsPathFullyQualified(args[6]))
        throw new InvalidDataException("Candidate and publication paths must be absolute.");
    var runDirectory = new DirectoryInfo(args[5]);
    if (!runDirectory.Exists || (runDirectory.Attributes & FileAttributes.ReparsePoint) != 0)
        throw new InvalidDataException("Simulated candidate directory is missing or linked.");
    byte[] ReadRunFile(string name, int maximum)
    {
        var info = new FileInfo(Path.Combine(runDirectory.FullName, name));
        if (!info.Exists || info.Length is < 1 || info.Length > maximum || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Candidate evidence is missing, linked, or oversized: " + name);
        return File.ReadAllBytes(info.FullName);
    }
    static string Digest(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    var emittedRtl = ReadRunFile("scheduler_tdm.sv", 1048576);
    var testbench = ReadRunFile("tb_scheduler_tdm_ranks.sv", 1048576);
    var simulationLog = ReadRunFile("simulation.log", 65536);
    var simulationMatch = System.Text.RegularExpressions.Regex.Match(Encoding.UTF8.GetString(simulationLog),
        @"scheduler TDM ranks PASS attempts=1028 accepted=736 phase=(\d+) forced=(\d+) legacy rotate=(\d+) final=736");
    if (!emittedRtl.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(rtl)) ||
        !simulationMatch.Success)
        throw new InvalidDataException("Candidate RTL differs from the source-bound emission or simulation result.");
    int phaseHits = int.Parse(simulationMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    int forcedHits = int.Parse(simulationMatch.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
    int legacyRotateHits = int.Parse(simulationMatch.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
    var evidence = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.scheduler-tdm-rank-candidate-evidence/v1",
        status = "candidate-structural-only",
        scope = schedulerTdm.Scope,
        schedulerSha256 = schedulerTdm.SchedulerSha256,
        methodSha256 = schedulerTdm.MethodSha256,
        admissionSha256 = schedulerTdm.AdmissionSha256,
        eligibilitySha256 = schedulerTdm.EligibilitySha256,
        hwirSha256 = schedulerTdm.Design.CanonicalDigest,
        rtlSha256 = Digest(emittedRtl),
        dynamicGateInputs = new[] { "pipelined_fsp_enabled: phase decode is false when enabled because SCHED1/SCHED2 both return", "boundary_guard_blocked: current legality decision, recomputed upstream per call", "smt_port_valid_mask & smt_port_nonnull_mask: per-VT ready port predicate", "eligible_virtual_thread_mask & 0x0f: four-way runnable normalization; visible-ready intersection and background bits derived in HWIR" },
        testbenchSha256 = Digest(testbench),
        simulationLogSha256 = Digest(simulationLog),
        legacyRanks = new[] { "forceTdm=0: [0,1,2,3]", "forceTdm=1: [1,2,3,0]", "selected only in CreditFairnessEnabled=false branch" },
        simulation = new { tool = "Icarus Verilog 12.0", attempts = 1028, acceptedCalls = 736, phaseHits, forcedHits, legacyRotateHits, finalCount = 736 },
        notice = "Pipeline/boundary decisions and three raw port/runnable masks are explicit per-call inputs; ready-port, normalized eligibility, visible-ready, and background predicate are derived in HWIR. Simulation proves this explicit-input model only, not runtime signal wiring, source-to-RTL, or Processor equivalence."
    });
    var supplements = new List<StudioSupplementArtifact>
    {
        new("scheduler-tdm-systemverilog", StudioArtifactKind.SystemVerilog, "scheduler-tdm.sv", emittedRtl, Digest(emittedRtl)),
        new("scheduler-tdm-testbench", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-testbench.sv", testbench, Digest(testbench)),
        new("scheduler-tdm-simulation-log", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-simulation.log", simulationLog, Digest(simulationLog)),
        new("scheduler-tdm-evidence", StudioArtifactKind.CandidateRunProvenance, "scheduler-tdm-evidence.json", evidence, Digest(evidence))
    };
    if (!Path.IsPathFullyQualified(args[7])) throw new InvalidDataException("Full source inventory manifest path must be absolute.");
    var inventoryManifest = new FileInfo(args[7]);
    if (!inventoryManifest.Exists || (inventoryManifest.Attributes & FileAttributes.ReparsePoint) != 0)
        throw new InvalidDataException("Full source inventory manifest is missing or linked.");
    using (var inventoryDocument = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(inventoryManifest.FullName)))
    {
        var inventoryRoot = inventoryManifest.Directory!.FullName;
        var rootPrefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inventoryRoot)) + Path.DirectorySeparatorChar;
        var requiredKinds = new HashSet<string>(StringComparer.Ordinal) { "sourceInventory", "capturedSources", "sourceDependencies" };
        foreach (var artifact in inventoryDocument.RootElement.GetProperty("artifacts").EnumerateArray())
        {
            string kindName = artifact.GetProperty("kind").GetString() ?? "";
            if (!requiredKinds.Remove(kindName)) continue;
            string relative = artifact.GetProperty("relativePath").GetString() ?? "";
            if (Path.IsPathFullyQualified(relative) || relative.Split('/', '\\').Any(part => part is "" or "." or ".."))
                throw new InvalidDataException("Unsafe full-inventory artifact path.");
            string fullPath = Path.GetFullPath(Path.Combine(inventoryRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Inventory artifact escaped its snapshot.");
            var sourceFile = new FileInfo(fullPath);
            if (!sourceFile.Exists || sourceFile.Length is < 1 or > 32 * 1024 * 1024 || (sourceFile.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Full-inventory artifact is missing, linked, or oversized.");
            byte[] payload = File.ReadAllBytes(fullPath);
            if (Digest(payload) != artifact.GetProperty("sha256").GetString()) throw new InvalidDataException("Full-inventory artifact hash is stale.");
            if (!Enum.TryParse<StudioArtifactKind>(kindName, true, out var artifactKind)) throw new InvalidDataException("Unknown full-inventory artifact kind.");
            supplements.Add(new("processor-" + kindName, artifactKind, Path.GetFileName(fullPath), payload, Digest(payload)));
        }
        if (requiredKinds.Count != 0) throw new InvalidDataException("Full source inventory manifest lacks required artifacts: " + string.Join(",", requiredKinds));
    }
    CompilationStageRecord[] stages =
    [
        new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Pinned scheduler, admission, and eligibility bytes; source predicates checked."),
        new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Source-bound post-increment TDM phase HWIR accepted."),
        new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "Candidate SystemVerilog emitted from validated HWIR."),
        new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "Icarus reference simulation passed for phase plus explicit visible-ready mask model; mask construction and C# equivalence are not claimed.")
    ];
    Directory.CreateDirectory(args[6]);
    var request = new StudioCompilerPublicationRequest("hybridcpu-scheduler-tdm-legacy-rank", "Scheduler TDM legacy rank (candidate)",
        schedulerTdm.Design.CanonicalDigest, schedulerTdm.Design, new HwTargetDescription("portable", "generic", "circt"),
        stages, Supplements: supplements, SourceDigest: schedulerTdm.MethodSha256);
    var receipt = await new StudioSnapshotPublisher().PublishAsync(request, args[6]);
    Console.WriteLine("Scheduler TDM candidate published: " + receipt.StableManifestPath + "; status=" + receipt.Status + "; no Verified promotion.");
    return;
}
if (args.Length == 4 && args[0] == "--scheduler-call-hwir")
{
    var scheduler = File.ReadAllBytes(args[1]); var method = File.ReadAllBytes(args[2]);
    static string Hash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var tool = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
    var schedulerCandidate = BridgeHwirSchedulerCounterCall.Compile(scheduler, method, Hash(scheduler), Hash(method),
        "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false);
    Require(schedulerCandidate.Design.Design.Modules.Single().Id == "scheduler_counter_call_prefix", "scheduler call projection validated");
    foreach (var (before, after) in new[] { ("bundle.Count != 8", "bundle.Count != 7"), ("GlobalCycleCounter++;", "GlobalCycleCounter--;"), ("bundle == null ||", "bundle == null &&") })
    {
        var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(method).Replace(before, after, StringComparison.Ordinal));
        Require(!mutant.AsSpan().SequenceEqual(method), "scheduler mutant changes source");
        try { BridgeHwirSchedulerCounterCall.Compile(scheduler, mutant, Hash(scheduler), Hash(mutant), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false); throw new InvalidOperationException("scheduler mutant accepted"); }
        catch (InvalidDataException) { }
    }
    var changedField = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(scheduler).Replace("public ulong GlobalCycleCounter = 0;", "public static ulong GlobalCycleCounter = 0;", StringComparison.Ordinal));
    Require(!changedField.AsSpan().SequenceEqual(scheduler), "field mutant changes source");
    try { BridgeHwirSchedulerCounterCall.Compile(changedField, method, Hash(changedField), Hash(method), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false); throw new InvalidOperationException("static counter accepted"); }
    catch (InvalidDataException) { }
    try { BridgeHwirSchedulerCounterCall.Compile(scheduler, method, new string('0', 64), Hash(method), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, false); throw new InvalidOperationException("stale scheduler accepted"); }
    catch (InvalidDataException) { }
    try { BridgeHwirSchedulerCounterCall.Compile(scheduler, method, Hash(scheduler), Hash(method), "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", tool, true); throw new InvalidOperationException("checked overflow accepted"); }
    catch (InvalidDataException) { }
    var mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(schedulerCandidate.Design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
    using var output = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    output.Write(Encoding.UTF8.GetBytes(mlir.Text));
    Console.WriteLine("Scheduler call prefix HWIR candidate validated; no clock/reset/stall or scheduler equivalence.");
    return;
}
if ((args.Length == 2 && args[0] == "--scheduler-counter-source") || (args.Length == 3 && args[0] == "--scheduler-counter-vectors"))
{
    var bytes = File.ReadAllBytes(args[1]);
    Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant() ==
        "4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d", "scheduler source bytes differ from selected capture");
    var tree = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(bytes));
    var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(m => m.Identifier.ValueText == "PackBundleIntraCoreSmt" && m.ParameterList.Parameters.Count == 5);
    Require(method.Body?.Statements is [IfStatementSyntax guard, ExpressionStatementSyntax increment, ..] &&
        guard.Condition.NormalizeWhitespace().ToFullString() == "bundle == null || bundle.Count != 8" &&
        guard.Statement is ReturnStatementSyntax && increment.Expression is PostfixUnaryExpressionSyntax post &&
        post.IsKind(SyntaxKind.PostIncrementExpression) && post.Operand.ToString() == "GlobalCycleCounter",
        "captured scheduler guard or increment shape changed");
    var guardNode = (IfStatementSyntax)method.Body!.Statements[0];
    var guardProjection = guardNode.WithStatement(SyntaxFactory.ReturnStatement());
    var projection = "using System.Collections.Generic; public sealed class CounterProjection { public ulong GlobalCycleCounter = 0; " +
        "public void Step(IReadOnlyList<object> bundle) { " + guardProjection.ToFullString() + method.Body.Statements[1].ToFullString() + " } }";
    var compilation = CSharpCompilation.Create("CounterSourceProjection", [CSharpSyntaxTree.ParseText(projection)],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location), MetadataReference.CreateFromFile(typeof(IReadOnlyList<>).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
    using var image = new MemoryStream();
    var result = compilation.Emit(image);
    Require(result.Success, "counter projection compilation: " + string.Join("; ", result.Diagnostics));
    image.Position = 0;
    var projectedType = AssemblyLoadContext.Default.LoadFromStream(image).GetType("CounterProjection")!;
    var instance = Activator.CreateInstance(projectedType)!;
    var field = projectedType.GetField("GlobalCycleCounter")!;
    var step = projectedType.GetMethod("Step")!;
    foreach (var input in new object?[] { null, Array.Empty<object>(), new object[7], new object[9] })
    {
        field.SetValue(instance, 5UL); step.Invoke(instance, [input]);
        Require((ulong)field.GetValue(instance)! == 5UL, "invalid bundle must not increment");
    }
    field.SetValue(instance, ulong.MaxValue); step.Invoke(instance, [new object[8]]);
    Require((ulong)field.GetValue(instance)! == 0UL, "unchecked counter wraps for valid bundle");
    step.Invoke(instance, [new object[8]]); step.Invoke(instance, [new object[8]]);
    Require((ulong)field.GetValue(instance)! == 2UL, "each valid call increments once");
    if (args.Length == 3)
    {
        if (!Path.IsPathFullyQualified(args[2])) throw new ArgumentException("Vector path must be absolute.");
        using var writer = new StreamWriter(new FileStream(args[2], FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
        var random = new Random(318702); var randomBytes = new byte[8]; var cases = 0;
        for (var present = 0; present < 2; present++)
        for (var count = 0; count < 16; count++)
        for (var i = 0; i < 1024; i++)
        {
            random.NextBytes(randomBytes);
            ulong before = i switch { 0 => 0, 1 => ulong.MaxValue, 2 => ulong.MaxValue - 1, 3 => 1UL << 63,
                _ => System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(randomBytes) };
            object? bundle = present == 0 ? null : new object[count];
            field.SetValue(instance, before); step.Invoke(instance, [bundle]);
            var after = (ulong)field.GetValue(instance)!;
            writer.WriteLine($"{present:x} {count:x8} {before:x16} {after:x16}"); cases++;
        }
        Require(cases == 32768, "source projection emitted expected vector count");
        Console.WriteLine($"Source AST call-prefix projection emitted {cases} vectors.");
    }
    Console.WriteLine("Captured scheduler guard projection PASS: invalid lengths hold, valid calls increment, unchecked overflow wraps; no clock/reset/stall RTL contract.");
    return;
}
if ((args.Length is 3 or 6 && args[0] == "--dispatch-observation") || (args.Length == 4 && args[0] is "--dispatch-mlir" or "--dispatch-vectors" or "--dispatch-extended-mlir" or "--dispatch-extended-vectors" or "--dispatch-shifts-mlir" or "--dispatch-shifts-vectors" or "--dispatch-extensions-mlir" or "--dispatch-extensions-vectors" or "--dispatch-narrow-mlir" or "--dispatch-narrow-vectors" or "--dispatch-address-mlir" or "--dispatch-address-vectors" or "--dispatch-logic-mlir" or "--dispatch-logic-vectors" or "--dispatch-immediate-mlir" or "--dispatch-immediate-vectors" or "--dispatch-divrem-mlir" or "--dispatch-divrem-vectors" or "--dispatch-carryless-mlir" or "--dispatch-carryless-vectors" or "--dispatch-highmul-mlir" or "--dispatch-highmul-vectors" or "--dispatch-widedivrem-mlir" or "--dispatch-widedivrem-vectors" or "--dispatch-signedrem-mlir" or "--dispatch-signedrem-vectors"))
{
    var signedRemMode = args[0].StartsWith("--dispatch-signedrem-", StringComparison.Ordinal);
    var wideDivRemMode = signedRemMode || args[0].StartsWith("--dispatch-widedivrem-", StringComparison.Ordinal);
    var highMultiplyMode = wideDivRemMode || args[0].StartsWith("--dispatch-highmul-", StringComparison.Ordinal);
    var carrylessMode = highMultiplyMode || args[0].StartsWith("--dispatch-carryless-", StringComparison.Ordinal);
    var wordDivRemMode = carrylessMode || args[0].StartsWith("--dispatch-divrem-", StringComparison.Ordinal);
    var immediateMode = wordDivRemMode || args[0].StartsWith("--dispatch-immediate-", StringComparison.Ordinal);
    var logic = immediateMode || args[0].StartsWith("--dispatch-logic-", StringComparison.Ordinal);
    var address = logic || args[0].StartsWith("--dispatch-address-", StringComparison.Ordinal);
    var narrow = address || args[0].StartsWith("--dispatch-narrow-", StringComparison.Ordinal);
    var extensions = narrow || args[0].StartsWith("--dispatch-extensions-", StringComparison.Ordinal);
    var shifts = extensions || args[0].StartsWith("--dispatch-shifts-", StringComparison.Ordinal);
    var extended = shifts || args[0].StartsWith("--dispatch-extended-", StringComparison.Ordinal);
    var aluBytes = File.ReadAllBytes(args[1]); var enumBytes = File.ReadAllBytes(args[2]);
    static string Hash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
    var observed = new BridgeHwirAddWordCompiler().ObserveCapturedDispatch(aluBytes, enumBytes,
        args.Length == 6 ? args[3] : Hash(aluBytes), args.Length == 6 ? args[4] : Hash(enumBytes));
    Require(observed.Arms.Select(a => (a.EnumMember, a.Opcode, a.TargetMethod)).SequenceEqual(
        new[] { ("ADDW", (ushort)302, "AddWord"), ("SUBW", (ushort)303, "SubWord"), ("MULW", (ushort)310, "MultiplyWord") }),
        "selected source switch arms resolve against enum constants");
    if (extended) observed = ScalarWordDispatchReader.Read(aluBytes, enumBytes, Hash(aluBytes), Hash(enumBytes), true, shifts, extensions, narrow, address, logic, immediateMode, wordDivRemMode, carrylessMode, highMultiplyMode, wideDivRemMode, signedRemMode);
    var bindings = HardwareManifestCodec.LoadFile("samples/HybridCPU/bindings.v0.2.json");
    var selected = bindings.Bindings.Single(x => x.BindingId == "hybridcpu.scalar.addword.v1");
    var partial = BridgeHwirWordDispatch.Compile(aluBytes, enumBytes, Hash(aluBytes), Hash(enumBytes),
        "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", selected, bindings.Toolchain, extended, shifts, extensions, narrow, address, logic, immediateMode, wordDivRemMode, carrylessMode, highMultiplyMode, wideDivRemMode, signedRemMode);
        Require(partial.Design.Design.Modules.Count == (signedRemMode ? 81 : wideDivRemMode ? 80 : highMultiplyMode ? 77 : carrylessMode ? 74 : wordDivRemMode ? 71 : immediateMode ? 67 : logic ? 24 : address ? 19 : narrow ? 12 : extensions ? 9 : shifts ? 7 : 4) && partial.Design.Design.Modules.Single(x => x.Id == partial.Design.Design.TopModule).Instances.Count == (signedRemMode ? 80 : wideDivRemMode ? 79 : highMultiplyMode ? 76 : carrylessMode ? 73 : wordDivRemMode ? 70 : immediateMode ? 66 : logic ? 23 : address ? 18 : narrow ? 11 : extensions ? 8 : shifts ? 6 : 3),
        "partial dispatcher connects its source-derived modules");
    if (shifts)
        foreach (var (moduleId, method) in new[] { ("scalar_sllw", "ShiftLeftWord"), ("scalar_srlw", "ShiftRightLogicalWord"), ("scalar_sraw", "ShiftRightArithmeticWord") })
            Require(partial.Design.Design.Modules.Single(m => m.Id == moduleId).Origin?.Member == method,
                "shift module retains source method identity");
    var mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(partial.Design,
        new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
    Require(mlir.Text.Contains("hw.module @scalar_word_dispatch_partial", StringComparison.Ordinal) &&
        mlir.Text.Contains("hw.instance \"mul_instance\" @scalar_mulw", StringComparison.Ordinal), "partial dispatcher emits hierarchical MLIR");
    ulong EvalWordDivRem(string moduleId, ulong op1, ulong op2)
    {
        var module = partial.Design.Design.Modules.Single(m => m.Id == moduleId);
        var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal) { ["op1"] = op1, ["op2"] = op2 };
        foreach (var node in module.Nodes)
        {
            if (node is HwConstantNode constant) values[node.Id] = constant.BitPattern.Aggregate(BigInteger.Zero, (value, bit) => (value << 1) | (bit == '1' ? BigInteger.One : BigInteger.Zero));
            else if (node is HwOperationNode operation)
            {
                var a = values[operation.Operands[0]]; var b = operation.Operands.Count > 1 ? values[operation.Operands[1]] : BigInteger.Zero;
                var value = operation.Opcode switch
                {
                    "add" => a + b, "sub" => a - b, "and" => a & b, "or" => a | b, "xor" => a ^ b,
                    "eq" => a == b ? BigInteger.One : BigInteger.Zero, "ult64" => a < b ? BigInteger.One : BigInteger.Zero,
                    "shl64_mask6" => a << (int)(b & 63), "lshr64_mask6" => a >> (int)(b & 63),
                    "trunc" or "zext" or "bitcast" => a,
                    "sext" => (a & (BigInteger.One << (operation.Operands.Count == 1 ? 31 : 63))) == 0 ? a : a - (BigInteger.One << (operation.Operands.Count == 1 ? 32 : 64)),
                    _ => throw new InvalidOperationException("Unknown DIVW HWIR operation " + operation.Opcode)
                };
                values[node.Id] = value & ((BigInteger.One << operation.ResultType.Width) - 1);
            }
            else if (node is HwMuxNode mux) values[mux.Id] = values[mux.Condition] != 0 ? values[mux.WhenTrue] : values[mux.WhenFalse];
        }
        var drive = module.Nodes.OfType<HwOutputDriveNode>().Single(); return (ulong)values[drive.Value];
    }
    if (args[0] is "--dispatch-mlir" or "--dispatch-extended-mlir" or "--dispatch-shifts-mlir" or "--dispatch-extensions-mlir" or "--dispatch-narrow-mlir" or "--dispatch-address-mlir" or "--dispatch-logic-mlir" or "--dispatch-immediate-mlir" or "--dispatch-divrem-mlir" or "--dispatch-carryless-mlir" or "--dispatch-highmul-mlir" or "--dispatch-widedivrem-mlir" or "--dispatch-signedrem-mlir")
    {
        if (!Path.IsPathFullyQualified(args[3])) throw new ArgumentException("MLIR output path must be absolute.");
        using var target = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var data = Encoding.UTF8.GetBytes(mlir.Text); target.Write(data);
    }
    if (args[0] is "--dispatch-vectors" or "--dispatch-extended-vectors" or "--dispatch-shifts-vectors" or "--dispatch-extensions-vectors" or "--dispatch-narrow-vectors" or "--dispatch-address-vectors" or "--dispatch-logic-vectors" or "--dispatch-immediate-vectors" or "--dispatch-divrem-vectors" or "--dispatch-carryless-vectors" or "--dispatch-highmul-vectors" or "--dispatch-widedivrem-vectors" or "--dispatch-signedrem-vectors")
    {
        if (!Path.IsPathFullyQualified(args[3])) throw new ArgumentException("Vector output path must be absolute.");
        var originalTree = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(aluBytes));
        var originalClass = originalTree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "ScalarAluOps");
        var originalCompute = originalClass.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Compute");
        var originalSwitch = originalCompute.DescendantNodes().OfType<SwitchStatementSyntax>().Single();
        var selectedSections = originalSwitch.Sections.Where(s => s.Labels.OfType<CaseSwitchLabelSyntax>().Any(l =>
            (l.Value is MemberAccessExpressionSyntax member && observed.Arms.Any(a => a.EnumMember == member.Name.Identifier.ValueText)) ||
            (l.Value is CastExpressionSyntax cast && cast.Expression is LiteralExpressionSyntax { Token.Value: 52 } && observed.Arms.Any(a => a.EnumMember == "(InstructionsEnum)52")))).ToList();
        Require(selectedSections.Count == (signedRemMode ? 86 : wideDivRemMode ? 85 : highMultiplyMode ? 82 : carrylessMode ? 79 : wordDivRemMode ? 76 : immediateMode ? 72 : logic ? 29 : address ? 24 : narrow ? 17 : extensions ? 14 : shifts ? 12 : extended ? 9 : 3), "source Compute has all selected sections");
        selectedSections.Add(SyntaxFactory.SwitchSection().WithLabels(SyntaxFactory.SingletonList<SwitchLabelSyntax>(SyntaxFactory.DefaultSwitchLabel()))
            .WithStatements(SyntaxFactory.SingletonList<StatementSyntax>(SyntaxFactory.ParseStatement("throw new System.InvalidOperationException();"))));
        var computeProjection = originalCompute.WithBody(immediateMode
            ? SyntaxFactory.Block(originalCompute.Body!.Statements.OfType<LocalDeclarationStatementSyntax>().Single(s => s.Declaration.Variables.Any(v => v.Identifier.ValueText == "signedImmediate")), originalSwitch.WithSections(SyntaxFactory.List(selectedSections)))
            : SyntaxFactory.Block(originalSwitch.WithSections(SyntaxFactory.List(selectedSections))));
        var methods = originalClass.Members.OfType<MethodDeclarationSyntax>().Where(m =>
            m.Identifier.ValueText is "AddWord" or "SubWord" or "MultiplyWord" or "SignExtendWord" ||
            (shifts && m.Identifier.ValueText is "ShiftLeftWord" or "ShiftRightLogicalWord" or "ShiftRightArithmeticWord") ||
            (extensions && m.Identifier.ValueText is "SignExtendWordFromScalar" or "ZeroExtendWordFromScalar") ||
            (narrow && m.Identifier.ValueText is "SignExtendByteFromScalar" or "SignExtendHalfFromScalar" or "ZeroExtendHalfFromScalar") ||
            (address && m.Identifier.ValueText is "ShiftLeftOneAdd" or "ShiftLeftTwoAdd" or "ShiftLeftThreeAdd" or "AddUnsignedWord" or "ShiftLeftOneAddUnsignedWord" or "ShiftLeftTwoAddUnsignedWord" or "ShiftLeftThreeAddUnsignedWord") ||
            (logic && m.Identifier.ValueText is "ConditionalZeroIfEqualZero" or "ConditionalZeroIfNotEqualZero" or "AndNot64" or "OrNot64" or "Xnor64") ||
            (immediateMode && m.Identifier.ValueText is "AddWordImmediate" or "ShiftLeftUnsignedWordImmediate" or "ShiftLeftWordImmediate" or "ShiftRightLogicalWordImmediate" or "ShiftRightArithmeticWordImmediate" or "BitSet64" or "BitClear64" or "BitInvert64" or "BitExtract64" or "MinSigned64" or "MaxSigned64" or "MinUnsigned64" or "MaxUnsigned64" or "RotateLeft64" or "RotateRight64" or "CountLeadingZeros64" or "CountTrailingZeros64" or "CountPopulation64" or "ReverseBytes64" or "ReverseBitsInEachByte64") ||
            (wordDivRemMode && m.Identifier.ValueText is "DivideWord" or "DivideUnsignedWord" or "RemainderWord" or "RemainderUnsignedWord") ||
            (carrylessMode && m.Identifier.ValueText is "CarryLessMultiplyLow64" or "CarryLessMultiplyHigh64" or "CarryLessMultiplyReverse64" or "CarryLessMultiplyWindow64")).ToList();
        Require(methods.Count == (carrylessMode ? 52 : wordDivRemMode ? 48 : immediateMode ? 44 : logic ? 24 : address ? 19 : narrow ? 12 : extensions ? 9 : shifts ? 7 : 4), "source-owned methods selected for oracle");
        var enumDecl = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(enumBytes)).GetRoot().DescendantNodes()
            .OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "InstructionsEnum");
        var projectionText = "using System; namespace YAKSys_Hybrid_CPU { public partial struct Processor { public partial class CPU_Core { " +
            enumDecl.ToFullString() + " } } } namespace YAKSys_Hybrid_CPU.Core { public static class ScalarAluOps { " +
            (shifts ? originalClass.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "WordShiftAmountMask")).ToFullString() : "") +
            (immediateMode ? originalClass.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "ShiftAmountMask")).ToFullString() : "") +
            string.Concat(methods.Select(m => m.ToFullString())) + computeProjection.ToFullString() + " } }";
        var oracleCompilation = CSharpCompilation.Create("IndependentPartialComputeOracle", [CSharpSyntaxTree.ParseText(projectionText)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false));
        using var image = new MemoryStream();
        var emitted = oracleCompilation.Emit(image);
        Require(emitted.Success, "source AST oracle compilation: " + string.Join("; ", emitted.Diagnostics));
        image.Position = 0;
        var oracle = AssemblyLoadContext.Default.LoadFromStream(image).GetType("YAKSys_Hybrid_CPU.Core.ScalarAluOps")!
            .GetMethod("Compute", BindingFlags.Public | BindingFlags.Static)!;
        if (wideDivRemMode)
        {
            ulong Eval(ushort opcode, ulong a, ulong b) => (ulong)oracle.Invoke(null, [((uint)opcode), a, b, 0UL, 0UL])!;
            Require(Eval(observed.Arms.Single(a => a.EnumMember == "DIV").Opcode, ulong.MaxValue, 0) == 0UL,
                "Compute DIV retains its distinct zero-divisor result rather than DIVU or dispatcher semantics");
            Require(Eval(observed.Arms.Single(a => a.EnumMember == "DIVU").Opcode, 7UL, 0) == ulong.MaxValue,
                "Compute DIVU zero-divisor result is all ones");
            Require(Eval(observed.Arms.Single(a => a.EnumMember == "REMU").Opcode, 0x8000000000000000UL, 0) == 0x8000000000000000UL,
                "Compute REMU zero-divisor result is the original dividend");
            Require(signedRemMode ? observed.Arms.Any(a => a.EnumMember == "REM" && a.TargetMethod == "wide:REM") : !observed.Arms.Any(a => a.EnumMember == "REM"),
                "signed REM admission follows the opt-in exception sideband mode");
        }
        if (signedRemMode)
        {
            var remOpcode = observed.Arms.Single(a => a.EnumMember == "REM").Opcode;
            try { _ = oracle.Invoke(null, [((uint)remOpcode), 0x8000000000000000UL, ulong.MaxValue, 0UL, 0UL]); throw new InvalidOperationException("source REM overflow pair did not throw"); }
            catch (TargetInvocationException ex) when (ex.InnerException is OverflowException) { }
        }
        using var writer = new StreamWriter(new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
        var dispatchRng = new Random(190311); var cases = 0;
        var edgeValues = wideDivRemMode ? new ulong[] { 0, 1, 2, 3, 0xffffffff, 0x100000000, 0x7fffffffffffffff, 0x8000000000000000, 0x8000000000000001, ulong.MaxValue - 1, ulong.MaxValue - 2, ulong.MaxValue } : narrow ? new ulong[] { 0, 1, 0x7f, 0x80, 0x7fff, 0x8000, 0x7fffffff, 0x80000000, 0xffffffff, 0x100000000, ulong.MaxValue, 0x8000000000000000 } :
            new ulong[] { 0, 1, 0x7fffffff, 0x80000000, 0xffffffff, 0x100000000, ulong.MaxValue, 0x8000000000000000 };
        ulong[] pcEdges = [0, 4, 0x1000, 0x7ffffffffffffffc, 0x8000000000000000, ulong.MaxValue - 3];
        void Write(ulong a, ulong b, ulong pc)
        {
            foreach (var arm in observed.Arms)
            foreach (var high in new uint[] { 0, 0x12340000 })
            {
                uint opcode = (uint)arm.Opcode | high;
                ulong imm = immediateMode ? ~b : 0UL;
                ulong expected; bool fatalExpected = false;
                try { expected = (ulong)oracle.Invoke(null, [opcode, a, b, imm, pc])!; }
                catch (TargetInvocationException ex) when (signedRemMode && ex.InnerException is OverflowException) { expected = 0; fatalExpected = true; }
                if (wordDivRemMode && arm.EnumMember is "DIVW" or "DIVUW" or "REMW" or "REMUW")
                {
                    var hwName = "scalar_" + arm.EnumMember.ToLowerInvariant();
                    var hwValue = EvalWordDivRem(hwName, a, b);
                    Require(hwValue == expected, $"word div/rem HWIR model vs independent source AST oracle mismatch: {arm.EnumMember} {a:x16} {b:x16}; HWIR={hwValue:x16}; source={expected:x16}");
                }
                if (signedRemMode) writer.WriteLine($"{opcode:x8} {a:x16} {b:x16} {imm:x16} {pc:x16} {expected:x16} {(fatalExpected ? 1 : 0):x2} {(fatalExpected ? 7 : 0):x2}");
                else if (immediateMode) writer.WriteLine($"{opcode:x8} {a:x16} {b:x16} {imm:x16} {pc:x16} {expected:x16}");
                else writer.WriteLine($"{opcode:x8} {a:x16} {b:x16} {expected:x16}");
                cases++;
            }
        }
        var edgeIndex = 0;
        foreach (var a in edgeValues) foreach (var b in edgeValues) Write(a,b,pcEdges[edgeIndex++ % pcEdges.Length]);
        var randomBytes = new byte[24];
        var operandSignPatterns = new HashSet<int>();
        for (var i=0;i<(immediateMode ? 2048 : narrow ? 4096 : 8192);i++)
        {
            dispatchRng.NextBytes(randomBytes);
            ulong a = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(randomBytes.AsSpan(0, 8));
            ulong b = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(randomBytes.AsSpan(8, 8));
            ulong pc = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(randomBytes.AsSpan(16, 8));
            operandSignPatterns.Add((int)((a >> 63) * 2 + (b >> 63)));
            Write(a, b, pc);
        }
        Require(operandSignPatterns.Count == 4, "random operand pairs cover all high-bit combinations");
        Console.WriteLine($"Independent source-AST partial Compute oracle emitted {cases} supported vectors.");
    }
    if (immediateMode)
    {
        var baseArms = partial.Observation.Arms.Where(a => a.TargetMethod is "ShiftLeft64Immediate" or "ShiftRightLogical64Immediate" or "ShiftRightArithmetic64" or "CompareLessSigned64" or "CompareLessUnsigned64" or "base:ADDI" or "base:ANDI" or "base:ORI" or "base:XORI" or "base:SLTI" or "base:SLTIU" or "base:SLLI" or "base:SRLI" or "base:SRAI" or "base:LUI" or "base:AUIPC" or "base:NOT").ToArray();
        Require(baseArms.Select(a => (a.EnumMember, a.TargetMethod)).OrderBy(x => x.EnumMember, StringComparer.Ordinal).SequenceEqual(
            new[] { ("ADDI", "base:ADDI"), ("ANDI", "base:ANDI"), ("AUIPC", "base:AUIPC"), ("LUI", "base:LUI"), ("ORI", "base:ORI"), ("SLTI", "base:SLTI"), ("SLTIU", "base:SLTIU"), ("SLL", "ShiftLeft64Immediate"), ("SLLI", "base:SLLI"), ("SLT", "CompareLessSigned64"), ("SLTU", "CompareLessUnsigned64"), ("SRA", "ShiftRightArithmetic64"), ("SRAI", "base:SRAI"), ("SRL", "ShiftRightLogical64Immediate"), ("SRLI", "base:SRLI"), ("XORI", "base:XORI"), ("(InstructionsEnum)52", "base:NOT") }.OrderBy(x => x.Item1, StringComparer.Ordinal)),
            "sixteen named and one numeric base ALU arms bind to exact source cases");
        Require(baseArms.All(a => a.MethodLine is null && a.MethodColumn is null), "inline Compute arms retain Compute origin without a fabricated helper location");
        var countArms = partial.Observation.Arms.Where(a => a.EnumMember is "CLZ" or "CTZ" or "CPOP").ToArray();
        Require(countArms.Select(a => (a.EnumMember, a.TargetMethod)).OrderBy(a => a.EnumMember, StringComparer.Ordinal).SequenceEqual(
            new[] { ("CLZ", "CountLeadingZeros64"), ("CTZ", "CountTrailingZeros64"), ("CPOP", "CountPopulation64") }.OrderBy(a => a.Item1, StringComparer.Ordinal)) &&
            countArms.All(a => a.MethodLine is > 0 && a.MethodColumn is > 0), "count operations retain helper symbol and source coordinates");
        var reverseArms = partial.Observation.Arms.Where(a => a.EnumMember is "REV8" or "BREV8").ToArray();
        Require(reverseArms.Select(a => (a.EnumMember, a.TargetMethod)).OrderBy(a => a.EnumMember, StringComparer.Ordinal).SequenceEqual(
            new[] { ("REV8", "ReverseBytes64"), ("BREV8", "ReverseBitsInEachByte64") }.OrderBy(a => a.Item1, StringComparer.Ordinal)) &&
            reverseArms.All(a => a.MethodLine is > 0 && a.MethodColumn is > 0), "reverse operations retain helper source coordinates");
        var rawNot = partial.Observation.Arms.Single(a => a.EnumMember == "(InstructionsEnum)52");
        Require(rawNot.Opcode == 52 && rawNot.TargetMethod == "base:NOT" && rawNot.MethodLine is null && rawNot.MethodColumn is null,
            "NOT retains numeric case 52 with no fabricated enum or helper origin");
        var wordImmediateArms = partial.Observation.Arms.Where(a => a.EnumMember is "ADDIW" or "SLLIW" or "SRLIW" or "SRAIW").ToArray();
        Require(wordImmediateArms.Select(a => (a.EnumMember, a.TargetMethod)).OrderBy(x => x.EnumMember, StringComparer.Ordinal).SequenceEqual(
            new[] { ("ADDIW", "AddWordImmediate"), ("SLLIW", "ShiftLeftWordImmediate"), ("SRLIW", "ShiftRightLogicalWordImmediate"), ("SRAIW", "ShiftRightArithmeticWordImmediate") }.OrderBy(x => x.Item1, StringComparer.Ordinal)) &&
            wordImmediateArms.All(a => a.MethodLine is > 0 && a.MethodColumn is > 0),
            "word-immediate arms bind to source helper bodies and coordinates");
        var rotateArms = partial.Observation.Arms.Where(a => a.EnumMember is "ROL" or "ROR" or "ROLI" or "RORI").ToArray();
        Require(rotateArms.Select(a => (a.EnumMember, a.TargetMethod)).OrderBy(x => x.EnumMember, StringComparer.Ordinal).SequenceEqual(
            new[] { ("ROL", "RotateLeft64"), ("ROR", "RotateRight64"), ("ROLI", "RotateLeft64"), ("RORI", "RotateRight64") }.OrderBy(x => x.Item1, StringComparer.Ordinal)) &&
            rotateArms.All(a => a.MethodLine is > 0 && a.MethodColumn is > 0),
            "four rotate arms bind to source helpers with captured helper coordinates");
        var leaf = partial.Design.Design.Modules.Single(m => m.Id == "scalar_slli_uw");
        Require(leaf.Origin?.Member == "ShiftLeftUnsignedWordImmediate" && leaf.Ports.Any(p => p.Name == "immediate"), "immediate source and input retained");
        foreach (var replacement in new[] { ("return ShiftLeftUnsignedWordImmediate(op1, immediate);", "return ShiftLeftUnsignedWordImmediate(op1, op2);"),
            ("ShiftAmountMask = 0x3F", "ShiftAmountMask = 0x3E"),
            ("unchecked(ZeroExtendWordFromScalar(op1) << (int)(immediate & ShiftAmountMask))", "unchecked(op1 << (int)(immediate & ShiftAmountMask))"),
            ("long signedImmediate = unchecked((long)immediate);", "long signedImmediate = unchecked((long)op2);"),
            ("return ShiftRightLogicalWordImmediate(op1, signedImmediate);", "return ShiftRightArithmeticWordImmediate(op1, signedImmediate);"),
            ("uint shifted = (uint)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask);", "uint shifted = (uint)op1 << (int)((ulong)signedImmediate & WordShiftAmountMask);"),
            ("return BitSet64(op1, immediate);", "return BitSet64(op1, op2);"),
            ("op1 & ~(1UL << (int)(op2 & ShiftAmountMask))", "op1 | ~(1UL << (int)(op2 & ShiftAmountMask))"),
            ("return BitExtract64(op1, immediate);", "return BitExtract64(op1, op2);"),
            ("(op1 >> (int)(op2 & ShiftAmountMask)) & 1UL", "(op1 >> (int)(op2 & ShiftAmountMask)) | 1UL"),
            ("unchecked((long)op1) <= unchecked((long)op2) ? op1 : op2", "op1 <= op2 ? op1 : op2"),
            ("return MaxUnsigned64(op1, op2);", "return MinUnsigned64(op1, op2);"),
            ("return op1 << (int)(immediate & ShiftAmountMask);", "return op1 << (int)(op2 & ShiftAmountMask);"),
            ("return op1 >> (int)(immediate & ShiftAmountMask);", "return op1 << (int)(immediate & ShiftAmountMask);"),
            ("return (ulong)((long)op1 >> (int)(op2 & ShiftAmountMask));", "return (ulong)((long)op1 >> (int)(immediate & ShiftAmountMask));"),
            ("return (long)op1 < (long)op2 ? 1UL : 0UL;", "return op1 < op2 ? 1UL : 0UL;"),
            ("return op1 < op2 ? 1UL : 0UL;", "return op1 <= op2 ? 1UL : 0UL;"),
            ("return RotateLeft64(op1, immediate);", "return RotateLeft64(op1, op2);"),
            ("return RotateRight64(op1, immediate);", "return RotateRight64(op1, op2);"),
            ("return amount == 0", "return amount != 0"),
            ("(op1 << amount) | (op1 >> (64 - amount))", "(op1 >> amount) | (op1 << (64 - amount))"),
            ("return op1 + immediate;", "return op1 + op2;"),
            ("return op1 & immediate;", "return op1 & op2;"),
            ("return op1 | immediate;", "return op1 & immediate;"),
            ("return op1 ^ immediate;", "return op1 | immediate;"),
            ("return (long)op1 < signedImmediate ? 1UL : 0UL;", "return (long)op1 >= signedImmediate ? 1UL : 0UL;"),
            ("return op1 < immediate ? 1UL : 0UL;", "return (long)op1 < signedImmediate ? 1UL : 0UL;"),
            ("return op1 << (int)(immediate & ShiftAmountMask);", "return op1 << (int)(op2 & ShiftAmountMask);"),
            ("return op1 >> (int)(immediate & ShiftAmountMask);", "return op1 >> (int)(op2 & ShiftAmountMask);"),
            ("return (ulong)((long)op1 >> (int)(immediate & ShiftAmountMask));", "return op1 >> (int)(immediate & ShiftAmountMask);"),
            ("return (ulong)(signedImmediate << 12);", "return (ulong)(immediate << 12);"),
            ("return (ulong)(signedImmediate << 12);", "return (ulong)(signedImmediate << 13);"),
            ("return instructionPc + (ulong)(signedImmediate << 12);", "return op1 + (ulong)(signedImmediate << 12);"),
            ("return instructionPc + (ulong)(signedImmediate << 12);", "return instructionPc + (ulong)(immediate << 12);"),
            ("return instructionPc + (ulong)(signedImmediate << 12);", "return instructionPc + (ulong)(signedImmediate << 13);"),
            ("return CountLeadingZeros64(op1);", "return CountLeadingZeros64(op2);"),
            ("return CountTrailingZeros64(op1);", "return CountTrailingZeros64(op2);"),
            ("return CountPopulation64(op1);", "return CountPopulation64(op2);"),
            ("BitOperations.LeadingZeroCount(op1)", "BitOperations.TrailingZeroCount(op1)"),
            ("op1 == 0\n                ? 64UL", "op1 == 0\n                ? 63UL"),
            ("BitOperations.PopCount(op1)", "BitOperations.LeadingZeroCount(op1)"),
            ("return ReverseBytes64(op1);", "return ReverseBitsInEachByte64(op1);"),
            ("return ReverseBitsInEachByte64(op1);", "return ReverseBytes64(op1);"),
            ("0x0000_0000_0000_00FFUL", "0x0000_0000_0000_00FEUL"),
            ("0x5555_5555_5555_5555UL", "0x5555_5555_5555_5554UL"),
            ("case (Processor.CPU_Core.InstructionsEnum)52:", "case (Processor.CPU_Core.InstructionsEnum)53:"),
            ("return ~op1;", "return ~op2;"),
            ("case Processor.CPU_Core.InstructionsEnum.SLLI:\n                    return op1 << (int)(immediate & ShiftAmountMask);", "case Processor.CPU_Core.InstructionsEnum.SLLI:\n                    return op1 << (int)(immediate & 62UL);"),
            ("case Processor.CPU_Core.InstructionsEnum.SLLI:\n                    return op1 << (int)(immediate & ShiftAmountMask);", "case Processor.CPU_Core.InstructionsEnum.SLLI:\n                    return op1 << (int)(op2 & ShiftAmountMask);"),
            ("case Processor.CPU_Core.InstructionsEnum.SRLI:\n                    return op1 >> (int)(immediate & ShiftAmountMask);", "case Processor.CPU_Core.InstructionsEnum.SRLI:\n                    return op1 >> (int)(op2 & ShiftAmountMask);"),
            ("case Processor.CPU_Core.InstructionsEnum.SRAI:\n                    return (ulong)((long)op1 >> (int)(immediate & ShiftAmountMask));", "case Processor.CPU_Core.InstructionsEnum.SRAI:\n                    return (ulong)(op1 >> (int)(immediate & ShiftAmountMask));"),
            ("return AddWordImmediate(op1, signedImmediate);", "return AddWordImmediate(op1, immediate);"),
            ("uint sum = unchecked((uint)op1 + (uint)signedImmediate);", "uint sum = unchecked((uint)op1 + (uint)immediate);"),
            ("return ShiftLeftWordImmediate(op1, signedImmediate);", "return ShiftRightLogicalWordImmediate(op1, signedImmediate);"),
            ("uint shifted = unchecked((uint)op1 << (int)((ulong)signedImmediate & WordShiftAmountMask));", "uint shifted = unchecked((uint)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask));"),
            ("uint shifted = (uint)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask);", "uint shifted = (uint)op1 << (int)((ulong)signedImmediate & WordShiftAmountMask);"),
            ("int shifted = (int)(uint)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask);", "int shifted = (int)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask);") })
        {
            var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(aluBytes).Replace(replacement.Item1, replacement.Item2, StringComparison.Ordinal));
            Require(!mutant.AsSpan().SequenceEqual(aluBytes), "immediate mutant changes source");
            try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, true, true, true, true, true, true); throw new InvalidOperationException("wrong immediate or base ALU semantics accepted"); }
            catch (InvalidDataException) { }
        }
    }
    if (logic)
    {
        foreach (var (logicModule, method) in new[] { ("scalar_czero_eqz", "ConditionalZeroIfEqualZero"), ("scalar_czero_nez", "ConditionalZeroIfNotEqualZero"), ("scalar_andn", "AndNot64"), ("scalar_orn", "OrNot64"), ("scalar_xnor", "Xnor64") })
            Require(partial.Design.Design.Modules.Single(m => m.Id == logicModule).Origin?.Member == method, "logic operation source identity");
        foreach (var replacement in new[] { ("op2 == 0 ? 0UL : op1", "op2 != 0 ? 0UL : op1"), ("op1 & ~op2", "op1 | ~op2"), ("~(op1 ^ op2)", "op1 ^ op2") })
        {
            var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(aluBytes).Replace(replacement.Item1, replacement.Item2, StringComparison.Ordinal));
            Require(!mutant.AsSpan().SequenceEqual(aluBytes), "logic mutant changes source");
            try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, true, true, true, true, true); throw new InvalidOperationException("wrong logic operation accepted"); }
            catch (InvalidDataException) { }
        }
    }
    if (address)
    {
        foreach (var (addressModule, method) in new[] { ("scalar_sh1add", "ShiftLeftOneAdd"), ("scalar_sh2add", "ShiftLeftTwoAdd"), ("scalar_sh3add", "ShiftLeftThreeAdd"), ("scalar_add_uw", "AddUnsignedWord"), ("scalar_sh1add_uw", "ShiftLeftOneAddUnsignedWord"), ("scalar_sh2add_uw", "ShiftLeftTwoAddUnsignedWord"), ("scalar_sh3add_uw", "ShiftLeftThreeAddUnsignedWord") })
            Require(partial.Design.Design.Modules.Single(m => m.Id == addressModule).Origin?.Member == method, "address operation source identity");
        foreach (var replacement in new[] { ("return ShiftLeftOneAdd(op1, op2);", "return ShiftLeftTwoAdd(op1, op2);"),
            ("unchecked((op1 << 1) + op2)", "unchecked((op1 << 2) + op2)"),
            ("unchecked((ZeroExtendWordFromScalar(op1) << 1) + op2)", "unchecked((op1 << 1) + op2)") })
        {
            var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(aluBytes).Replace(replacement.Item1, replacement.Item2, StringComparison.Ordinal));
            Require(!mutant.AsSpan().SequenceEqual(aluBytes), "address mutant changes source");
            try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, true, true, true, true); throw new InvalidOperationException("wrong address operation accepted"); }
            catch (InvalidDataException) { }
        }
    }
    if (narrow)
    {
        try { BridgeHwirWordDispatch.Compile(aluBytes, enumBytes, Hash(aluBytes), Hash(enumBytes),
            "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", selected, bindings.Toolchain, false, false, false, true);
            throw new InvalidOperationException("narrow dispatch without prerequisites accepted"); }
        catch (InvalidDataException) { }
    }
    if (narrow)
    {
        foreach (var (moduleId, method) in new[] { ("scalar_sext_b", "SignExtendByteFromScalar"), ("scalar_sext_h", "SignExtendHalfFromScalar"), ("scalar_zext_h", "ZeroExtendHalfFromScalar") })
            Require(partial.Design.Design.Modules.Single(m => m.Id == moduleId).Origin?.Member == method, "narrow extension origin");
        foreach (var replacement in new[] {
            ("return SignExtendByteFromScalar(op1);", "return SignExtendHalfFromScalar(op1);"),
            ("unchecked((ulong)(long)(sbyte)(byte)op1)", "unchecked((byte)op1)") })
        {
            var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(aluBytes).Replace(replacement.Item1, replacement.Item2, StringComparison.Ordinal));
            Require(!mutant.AsSpan().SequenceEqual(aluBytes), "narrow mutant changes source");
            try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, true, true, true); throw new InvalidOperationException("wrong narrow extension accepted"); }
            catch (InvalidDataException) { }
        }
    }
    if (extensions)
    {
        foreach (var (moduleId, method) in new[] { ("scalar_sext_w", "SignExtendWordFromScalar"), ("scalar_zext_w", "ZeroExtendWordFromScalar") })
            Require(partial.Design.Design.Modules.Single(m => m.Id == moduleId).Origin?.Member == method, "extension module retains source method identity");
        foreach (var text in new[] {
            Encoding.UTF8.GetString(aluBytes).Replace("return SignExtendWordFromScalar(op1);", "return ZeroExtendWordFromScalar(op1);", StringComparison.Ordinal),
            Encoding.UTF8.GetString(aluBytes).Replace("SignExtendWord(unchecked((uint)op1));", "unchecked((uint)op1);", StringComparison.Ordinal) })
        {
            var mutant = Encoding.UTF8.GetBytes(text);
            Require(!mutant.AsSpan().SequenceEqual(aluBytes), "extension mutant changes source");
            try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, true, true); throw new InvalidOperationException("wrong extension accepted"); }
            catch (InvalidDataException) { }
        }
    }
    try { ScalarWordDispatchReader.Read(aluBytes, enumBytes, new string('0', 64), Hash(enumBytes)); throw new InvalidOperationException("stale ALU accepted"); }
    catch (InvalidDataException) { }
    if (args.Length == 6)
    {
        if (!Path.IsPathFullyQualified(args[5])) throw new ArgumentException("Observation output must be absolute.");
        using var output = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None);
        System.Text.Json.JsonSerializer.Serialize(output, new { schema = "hardwarebridge.scalar-dispatch-observation/v1",
            disposition = "source-only-unqualified", aluPath = Path.GetFullPath(args[1]), enumPath = Path.GetFullPath(args[2]),
            observation = observed, scope = "Three source switch arms only; no hardware elaboration or independent equivalence." });
    }
    var changedText = Encoding.UTF8.GetString(aluBytes).Replace("return AddWord(op1, op2);", "return SubWord(op1, op2);", StringComparison.Ordinal);
    var changed = Encoding.UTF8.GetBytes(changedText);
    Require(!changed.AsSpan().SequenceEqual(aluBytes), "mutant case must change input");
    try { ScalarWordDispatchReader.Read(changed, enumBytes, Hash(changed), Hash(enumBytes)); throw new InvalidOperationException("wrong case target accepted"); }
    catch (InvalidDataException) { }
    if (extended)
    {
        var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(aluBytes).Replace("return op1 + op2;", "return op1 - op2;", StringComparison.Ordinal));
        Require(!mutant.AsSpan().SequenceEqual(aluBytes), "direct operation mutant changes source");
        try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true); throw new InvalidOperationException("wrong direct operation accepted"); }
        catch (InvalidDataException) { }
    }
    if (shifts)
    {
        foreach (var mutantText in new[] {
            Encoding.UTF8.GetString(aluBytes).Replace("WordShiftAmountMask = 0x1F", "WordShiftAmountMask = 0x1E", StringComparison.Ordinal),
            Encoding.UTF8.GetString(aluBytes).Replace("(uint)op1 >> (int)(op2 & WordShiftAmountMask)", "(uint)op1 << (int)(op2 & WordShiftAmountMask)", StringComparison.Ordinal),
            Encoding.UTF8.GetString(aluBytes).Replace("unchecked((ulong)(long)(int)word)", "unchecked((ulong)word)", StringComparison.Ordinal) })
        {
            var mutant = Encoding.UTF8.GetBytes(mutantText);
            Require(!mutant.AsSpan().SequenceEqual(aluBytes), "shift mutant changes source");
            try { ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, true); throw new InvalidOperationException("shift mutant accepted"); }
            catch (InvalidDataException) { }
        }
    }
    if (wideDivRemMode)
    {
        var selectedWide = observed.Arms.Where(a => a.TargetMethod.StartsWith("wide:", StringComparison.Ordinal)).Select(a => a.EnumMember).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Require(selectedWide.SequenceEqual((signedRemMode ? new[] { "DIV", "DIVU", "REM", "REMU" } : new[] { "DIV", "DIVU", "REMU" }).OrderBy(x => x, StringComparer.Ordinal)),
            "wide div/rem slice contains only the opt-in source-bounded opcode set");
        var mutant = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(aluBytes).Replace(
            "return op2 != 0 ? op1 / op2 : 0;", "return op2 != 0 ? op1 / op2 : ulong.MaxValue;", StringComparison.Ordinal));
        Require(!mutant.AsSpan().SequenceEqual(aluBytes), "DIV zero-result mutant changes source");
        try
        {
            ScalarWordDispatchReader.Read(mutant, enumBytes, Hash(mutant), Hash(enumBytes), true, shifts, extensions, narrow, address, logic, immediateMode, wordDivRemMode, carrylessMode, highMultiplyMode, true);
            throw new InvalidOperationException("DIV dispatcher-style zero result was accepted as captured Compute semantics");
        }
        catch (InvalidDataException) { }
    }
    Console.WriteLine("Captured Compute opcode arms resolved semantically: ADDW=302, SUBW=303, MULW=310; uint opcode truncates to ushort. Source observation only.");
    return;
}
if (args.Length is not (2 or 4 or 5 or 6 or 7))
    throw new ArgumentException("Expected <pinned-Golden-ScalarAluOps.cs> <CircuitWeave-manifest.json> [<captured-working-source> <base-commit> [<new-add-vector-file> [<new-sub-vector-file>]]]");
var original = File.ReadAllBytes(args[0]);
var manifest = HardwareManifestCodec.LoadFile(args[1]);
var entry = manifest.Bindings.Single(b => b.BindingId == "hybridcpu.scalar.addword.v1");
var pipeline = new GoldenAddWordCandidateCompiler();
var direct = pipeline.Compile(original, entry, manifest.Toolchain);
var bridge = new BridgeHwirAddWordCompiler();
var bridged = bridge.Compile(original, entry, manifest.Toolchain);
var candidate = bridged.Candidate;
var replay = bridge.Compile(original, entry, manifest.Toolchain).Candidate;
Require(bridged.SourceSnapshot.HasConsistentDigest() &&
    bridged.SourceSnapshot.Documents.Single().Sha256.Equals(candidate.OriginalSourceSha256, StringComparison.OrdinalIgnoreCase) &&
    bridged.SourceSnapshot.Roots.Select(r => r.MethodName).SequenceEqual(["AddWord", "SignExtendWord"]) &&
    bridged.MetadataSha256 == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(typeof(object).Assembly.Location))).ToLowerInvariant() &&
    candidate.ValidatedHwir.CanonicalDigest == direct.ValidatedHwir.CanonicalDigest,
    "Bridge capture and runtime metadata bind the real validated frontend result");
Require(candidate.OriginalGitBlobSha1 == GoldenAddWordCandidateCompiler.GoldenBlobSha1,
    "Exact Git blob identity");
Require(candidate.OriginalSourceSha256.Length == 64 &&
    candidate.OwnedClosureSha256.Length == 64 &&
    candidate.SelectedSymbolSha256.Length == 64, "Source/closure/symbol SHA-256");
Require(candidate.ValidatedHwir.CanonicalDigest == replay.ValidatedHwir.CanonicalDigest &&
    candidate.OwnedClosureSha256 == replay.OwnedClosureSha256, "Byte-stable candidate replay");
// A checkout may have different exact bytes (e.g. CRLF) while the method is unchanged.
var capturedBytes = args.Length >= 4 ? File.ReadAllBytes(args[2]) :
    Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original).Replace("\n", "\r\n", StringComparison.Ordinal));
var capturedSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(capturedBytes)).ToLowerInvariant();
var baseCommit = args.Length >= 4 ? args[3] : new string('1', 40);
var capturedBinding = entry with { Source = entry.Source with { Commit = baseCommit } };
var captured = bridge.CompileCapturedWord(capturedBytes, capturedBinding, manifest.Toolchain, false, baseCommit, capturedSha);
var capturedModule = captured.Candidate.ValidatedHwir.Design.Modules.Single();
Require(captured.Candidate.OriginalSourceSha256 == capturedSha && capturedModule.Origin?.Commit == baseCommit &&
    captured.SourceSnapshot.LanguageHostMode == "roslyn-captured-working-tree" &&
    captured.SourceSnapshot.Documents.Single().Sha256.Equals(capturedSha, StringComparison.OrdinalIgnoreCase),
    "exact captured bytes and base HEAD remain distinct from pinned Golden provenance");
if (!capturedBytes.AsSpan().SequenceEqual(original))
    Refuses(() => bridge.Compile(capturedBytes, entry, manifest.Toolchain), "HWG0601");
Refuses(() => bridge.CompileCapturedWord(capturedBytes, capturedBinding, manifest.Toolchain, false, baseCommit, new string('0', 64)), "HWG0601");
Refuses(() => bridge.CompileCapturedWord(capturedBytes, entry, manifest.Toolchain, false, baseCommit, capturedSha), "HWG0602");

var subBinding = entry with
{
    BindingId = "hybridcpu.scalar.subword.v1",
    Source = entry.Source with { Member = "SubWord" },
    Hardware = entry.Hardware with { ModuleName = "scalar_subw", SemanticId = "scalar.subw.signextend32.wrap.v1" }
};
var sub = bridge.CompileSubWord(original, subBinding, manifest.Toolchain);
var capturedSubBinding = subBinding with { Source = subBinding.Source with { Commit = baseCommit } };
var capturedSub = bridge.CompileCapturedWord(capturedBytes, capturedSubBinding, manifest.Toolchain, true, baseCommit, capturedSha);
var capturedSubModule = capturedSub.Candidate.ValidatedHwir.Design.Modules.Single();
Require(capturedSub.Candidate.OriginalSourceSha256 == capturedSha && capturedSubModule.Origin?.Member == "SubWord" &&
    capturedSubModule.Origin?.Commit == baseCommit, "captured SubWord source identity");
Refuses(() => bridge.CompileCapturedWord(capturedBytes, capturedSubBinding, manifest.Toolchain, true, baseCommit, new string('0', 64)), "HWG0601");
var subModule = sub.Candidate.ValidatedHwir.Design.Modules.Single();
Require(sub.SourceSnapshot.HasConsistentDigest() && sub.SourceSnapshot.Roots[0].MethodName == "SubWord" &&
    subModule.Id == "scalar_subw" && subModule.Origin?.Member == "SubWord" &&
    subModule.Nodes.OfType<HwOperationNode>().Select(x => x.Opcode).SequenceEqual(["trunc", "trunc", "sub", "bitcast", "sext", "bitcast"]),
    "SubWord bridge, source identity and subtraction operation");
Refuses(() => bridge.CompileSubWord(original, entry, manifest.Toolchain), "HWG0602");
Refuses(() => bridge.CompileSubWord(original, subBinding with { Hardware = subBinding.Hardware with { SemanticId = "scalar.addw.signextend32.wrap.v1" } }, manifest.Toolchain), "HWG0602");

var multiplyBinding = entry with
{
    BindingId = "hybridcpu.scalar.multiplyword.v1",
    Source = entry.Source with { Member = "MultiplyWord" },
    Hardware = entry.Hardware with { ModuleName = "scalar_mulw", SemanticId = "scalar.mulw.signextend32.wrap.v1" }
};
var multiply = bridge.CompileMultiplyWord(original, multiplyBinding, manifest.Toolchain);
var capturedMultiplyBinding = multiplyBinding with { Source = multiplyBinding.Source with { Commit = baseCommit } };
var capturedMultiply = bridge.CompileCapturedMultiplyWord(capturedBytes, capturedMultiplyBinding, manifest.Toolchain, baseCommit, capturedSha);
var multiplyModule = multiply.Candidate.ValidatedHwir.Design.Modules.Single();
var capturedMultiplyModule = capturedMultiply.Candidate.ValidatedHwir.Design.Modules.Single();
Require(multiply.SourceSnapshot.HasConsistentDigest() && multiply.SourceSnapshot.Roots[0].MethodName == "MultiplyWord" &&
    multiplyModule.Id == "scalar_mulw" && multiplyModule.Origin?.Member == "MultiplyWord" &&
    multiplyModule.Nodes.OfType<HwOperationNode>().Count(x => x.Opcode == "mul") == 1 &&
    capturedMultiply.Candidate.OriginalSourceSha256 == capturedSha && capturedMultiplyModule.Origin?.Commit == baseCommit,
    "MultiplyWord bridge and captured source identity");
Refuses(() => bridge.CompileMultiplyWord(original, entry, manifest.Toolchain), "HWG0602");
Refuses(() => bridge.CompileCapturedMultiplyWord(capturedBytes, capturedMultiplyBinding, manifest.Toolchain, baseCommit, new string('0', 64)), "HWG0601");

var module = candidate.ValidatedHwir.Design.Modules.Single();
Require(module.Nodes.OfType<HwOutputDriveNode>().Count() == 1, "exact output driver");
var ops = module.Nodes.OfType<HwOperationNode>().ToArray();
Require(ops.Select(x => x.Opcode).SequenceEqual(
    ["trunc","trunc","add","bitcast","sext","bitcast"]),
    "Actual Roslyn AddWord/SignExtendWord operations preserve exact cast structure");
Require(module.Origin!.Commit == GoldenAddWordCandidateCompiler.GoldenCommit,
    "source origin commit pinned");
Require(module.Origin.Assembly == GoldenAddWordCandidateCompiler.ProjectionAssembly,
    "do not mislabel projected assembly as original Golden PE");

var alteredBytes = (byte[])original.Clone();
alteredBytes[original.Length / 2] ^= 0x01;
Refuses(() => pipeline.Compile(alteredBytes, entry, manifest.Toolchain), "HWG0601");
Refuses(() => bridge.Compile(alteredBytes, entry, manifest.Toolchain), "HWG0601");
var invalidUtf8 = (byte[])original.Clone(); invalidUtf8[0] = 0xff;
Refuses(() => bridge.Compile(invalidUtf8, entry, manifest.Toolchain), "HWG0601");
Refuses(() => pipeline.Compile(original, entry with { Status = HwBindingStatus.Verified },
    manifest.Toolchain), "HWG0602");
Refuses(() => pipeline.Compile(original, entry with
{
    Source = entry.Source with { Commit = new string('f', 40) }
}, manifest.Toolchain), "HWG0602");
Refuses(() => pipeline.Compile(original, entry with
{
    Hardware = entry.Hardware with { Overflow = "checked" }
}, manifest.Toolchain), "HWG0602");
Refuses(() => pipeline.Compile(original, entry with
{
    Source = entry.Source with { ParameterTypes = ["System.UInt32", "System.UInt64"] }
}, manifest.Toolchain), "HWG0602");

// Compile exactly the two unmodified original method ASTs as a separate C# oracle.
// This projection is NOT the full Golden CPU assembly. No CPU-dependent stubs.
var originalSyntax = CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(original),
    path: GoldenAddWordCandidateCompiler.GoldenPath);
var originalRoot = originalSyntax.GetCompilationUnitRoot();
var ns = originalRoot.Members.OfType<NamespaceDeclarationSyntax>().Single(x =>
    x.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
var type = ns.Members.OfType<ClassDeclarationSyntax>().Single(x =>
    x.Identifier.ValueText == "ScalarAluOps");
var addWord = type.Members.OfType<MethodDeclarationSyntax>().Single(x =>
    x.Identifier.ValueText == "AddWord");
var subWord = type.Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == "SubWord");
var multiplyWord = type.Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == "MultiplyWord");
var extension = type.Members.OfType<MethodDeclarationSyntax>().Single(x =>
    x.Identifier.ValueText == "SignExtendWord");
var projected = originalRoot.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(
    ns.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(
        type.WithMembers(SyntaxFactory.List<MemberDeclarationSyntax>([addWord,subWord,multiplyWord,extension]))))));
var emittedCompilation = CSharpCompilation.Create(
    "GoldenAddWordIndependentOracle",
    [CSharpSyntaxTree.Create(projected)],
    [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
        optimizationLevel: OptimizationLevel.Release, checkOverflow: false));
using var binary = new MemoryStream();
var emission = emittedCompilation.Emit(binary);
Require(emission.Success, "Original Golden selected C# AST does not emit: " +
    string.Join(", ", emission.Diagnostics));
binary.Position = 0;
var actualAssembly = AssemblyLoadContext.Default.LoadFromStream(binary);
var runtimeMethod = actualAssembly.GetType(GoldenAddWordCandidateCompiler.GoldenType)!
    .GetMethod("AddWord", BindingFlags.Static | BindingFlags.NonPublic)!;
var subMethod = actualAssembly.GetType(GoldenAddWordCandidateCompiler.GoldenType)!
    .GetMethod("SubWord", BindingFlags.Static | BindingFlags.NonPublic)!;
var multiplyMethod = actualAssembly.GetType(GoldenAddWordCandidateCompiler.GoldenType)!
    .GetMethod("MultiplyWord", BindingFlags.Static | BindingFlags.NonPublic)!;

static BigInteger Mask(int bits) => (BigInteger.One << bits) - BigInteger.One;
ulong EvalCandidate(HwModule module, ulong op1, ulong op2)
{
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal)
    {
        ["op1"] = new BigInteger(op1),
        ["op2"] = new BigInteger(op2)
    };
    foreach (var op in module.Nodes.OfType<HwOperationNode>())
    {
        var a = values[op.Operands[0]];
        BigInteger b = op.Operands.Count == 2 ? values[op.Operands[1]] : BigInteger.Zero;
        var output = op.Opcode switch
        {
            "add" => a + b,
            "sub" => a - b,
            "mul" => a * b,
            "trunc" or "bitcast" or "zext" => a,
            "sext" => (a & (BigInteger.One << 31)) == BigInteger.Zero
                ? a : a - (BigInteger.One << 32),
            _ => throw new InvalidOperationException("Unqualified scalar opcode")
        };
        values[op.Id] = output & Mask(op.ResultType.Width);
    }
    var driver = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return (ulong)values[driver.Value];
}

var edges = new ulong[] {0,1,2,0x7fffffff,0x80000000,0xffffffff,
    0x100000000,0xffffffffffffffff,0x8000000000000000,0xffffffff00000000};
var checkedPairs = 0;
using var vectorWriter = args.Length >= 5 ? new StreamWriter(new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)) : null;
using var subVectorWriter = args.Length >= 6 ? new StreamWriter(new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)) : null;
using var multiplyVectorWriter = args.Length == 7 ? new StreamWriter(new FileStream(args[6], FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)) : null;
void Compare(ulong a, ulong b)
{
    var oracle = (ulong)runtimeMethod.Invoke(null, [a,b])!;
    var actual = EvalCandidate(module,a,b);
    Require(actual == oracle, $"Pinned C# oracle vs lowered HWIR mismatch: {a:x16}, {b:x16}");
    Require(EvalCandidate(capturedModule, a, b) == oracle, $"Captured working-source HWIR mismatch: {a:x16}, {b:x16}");
    var expectedSub = (ulong)subMethod.Invoke(null, [a, b])!;
    Require(EvalCandidate(subModule, a, b) == expectedSub, $"Pinned C# SubWord vs HWIR mismatch: {a:x16}, {b:x16}");
    Require(EvalCandidate(capturedSubModule, a, b) == expectedSub, $"Captured SubWord vs Golden C# mismatch: {a:x16}, {b:x16}");
    var expectedMultiply = (ulong)multiplyMethod.Invoke(null, [a, b])!;
    Require(EvalCandidate(multiplyModule, a, b) == expectedMultiply, $"Pinned C# MultiplyWord vs HWIR mismatch: {a:x16}, {b:x16}");
    Require(EvalCandidate(capturedMultiplyModule, a, b) == expectedMultiply, $"Captured MultiplyWord vs Golden C# mismatch: {a:x16}, {b:x16}");
    vectorWriter?.WriteLine($"{a:x16} {b:x16} {oracle:x16}");
    subVectorWriter?.WriteLine($"{a:x16} {b:x16} {expectedSub:x16}");
    multiplyVectorWriter?.WriteLine($"{a:x16} {b:x16} {expectedMultiply:x16}");
    checkedPairs++;
}
foreach (var a in edges)
foreach (var b in edges)
    Compare(a,b);
var rng = new Random(10241110);
for (var i=0;i<8192;i++)
    Compare(unchecked((ulong)rng.NextInt64()), unchecked((ulong)rng.NextInt64()));
Console.WriteLine($"HardwareBridge -> Golden AddWord Roslyn closure/effects -> validated HWIR PASS; " +
    $"{checkedPairs} C# oracle vs HWIR vectors per operation (Golden and captured AddWord/SubWord/MultiplyWord); no CIRCT/RTL/formal proof.");

