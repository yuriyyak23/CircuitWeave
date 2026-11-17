using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class IssuePacketCreateOracle
{
    public static void Run(string[] args)
    {
        if (args.Length != 6) throw new ArgumentException("Usage: --create <BundleIssuePacket.cs> <SlotClassDefinitions.cs> <SlotPlacementMetadata.cs> <ClusterIssuePreparation.cs> <ClusterIssueIntent.cs> <vectors-output>");
        var packet = CSharpSyntaxTree.ParseText(File.ReadAllText(args[0])).GetRoot();
        var classes = CSharpSyntaxTree.ParseText(File.ReadAllText(args[1])).GetRoot();
        var placements = CSharpSyntaxTree.ParseText(File.ReadAllText(args[2])).GetRoot();
        var preparation = CSharpSyntaxTree.ParseText(File.ReadAllText(args[3])).GetRoot();
        var intent = CSharpSyntaxTree.ParseText(File.ReadAllText(args[4])).GetRoot();
        foreach (var root in new[] { packet, classes, placements, preparation, intent })
            if (root.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidDataException("Captured source syntax invalid.");
        string[] expectedHashes = [
            "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c",
            "489edf25fe528393aba2e298c259e7929f59260430b4946ccea4c713065d9ff1",
            "06cac68870c46136250bfdc4c5b195c6f569d7113d7c5d10bfbc41d5b0797f19",
            "28349db7aa7df0d16747099ed952f742adb59b195f7a21ae3c3826b7052d1557",
            "9ce089b7aabba6c9872a7320c5890cac6da414255046c780250e0e4808732667"];
        string[] sourcePaths = [args[0], args[1], args[2], args[3], args[4]];
        string[] actualHashes = sourcePaths.Select(p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant()).ToArray();
        if (!actualHashes.SequenceEqual(expectedHashes, StringComparer.Ordinal)) throw new InvalidDataException("Create oracle input bytes are not the pinned captured model inputs.");
        const string modelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";

        var packetType = packet.DescendantNodes().OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "BundleIssuePacket");
        MethodDeclarationSyntax Method(string name, Func<MethodDeclarationSyntax, bool>? extra = null) => packetType.Members.OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == name && (extra?.Invoke(m) ?? true));
        var methods = new[]
        {
            Method("Create"),
            Method("TryAssignToPacket", m => m.ParameterList.Parameters[0].Type?.ToString() == "ScalarClusterIssueEntry"),
            Method("TryAssignToPacket", m => m.ParameterList.Parameters[0].Type?.ToString() == "DecodedBundleSlotDescriptor"),
            Method("TryResolvePacketLane", m => m.ParameterList.Parameters[0].Type?.ToString() == "ScalarClusterIssueEntry"),
            Method("TryResolvePacketLane", m => m.ParameterList.Parameters[0].Type?.ToString() == "DecodedBundleSlotDescriptor"),
            Method("SetLane")
        };
        var activeMethods = methods.Select(m => m.WithModifiers(SyntaxFactory.TokenList(m.Modifiers.Select(t =>
            t.IsKind(SyntaxKind.PrivateKeyword) || t.IsKind(SyntaxKind.InternalKeyword)
                ? SyntaxFactory.Token(SyntaxKind.PublicKeyword).WithTriviaFrom(t) : t))));

        var slotNs = classes.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
        var placeNs = placements.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
        var prepNs = preparation.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
        var sourceDeclarations = new MemberDeclarationSyntax[]
        {
            slotNs.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "SlotClass"),
            slotNs.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "SlotPinningKind"),
            placeNs.Members.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "SlotPlacementMetadata"),
            slotNs.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "SlotClassLaneMap"),
            prepNs.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "DecodeMode")
        };
        string stub = @"
public enum RuntimeClusterAdmissionExecutionMode : byte { Empty = 0 }
public static class BundleMetadata { public const int BundleSlotCount = 8; }
public sealed class ScheduledOperation { public int PhysicalLane; }
public sealed class PostStageBIssuedAttempt { public bool IsCurrent; public ScheduledOperation ScheduledOperation = new(); }
public struct AdmissionMetadata { public SlotPlacementMetadata Placement; }
public sealed class MicroOp { public AdmissionMetadata AdmissionMetadata; public PostStageBIssuedAttempt? PostStageBIssuedAttempt; }
public struct ScalarClusterIssueEntry { public byte SlotIndex; public MicroOp? MicroOp; public ScalarClusterIssueEntry(byte slot, MicroOp op) { SlotIndex=slot; MicroOp=op; } }
public struct DecodedBundleSlotDescriptor {
 public byte SlotIndex; public bool IsValid; public SlotPlacementMetadata Placement; public MicroOp? MicroOp;
 public SlotPlacementMetadata GetRuntimeAdmissionPlacement() => Placement;
 public DecodedBundleSlotDescriptor(byte slot, bool valid, SlotPlacementMetadata placement) { SlotIndex=slot; IsValid=valid; Placement=placement; MicroOp=null; }
}
public sealed class ScalarClusterIssueGroup { public ScalarClusterIssueEntry[] Entries = Array.Empty<ScalarClusterIssueEntry>(); }
public sealed class ClusterIssuePreparation { public ScalarClusterIssueGroup ScalarClusterGroup = new(); }
public struct RuntimeClusterAdmissionCandidateView {
 public ulong PC; public DecodeMode DecodeMode; public byte ValidNonEmptyMask, ScalarCandidateMask, PreparedScalarMask, RefinedPreparedScalarMask;
 public int AdvisoryScalarIssueWidth, RefinedAdvisoryScalarIssueWidth; public bool ShouldConsiderClusterAdmission;
}
public struct RuntimeClusterAdmissionDecisionDraft {
 public byte ScalarIssueMask, AuxiliaryReservationMask; public RuntimeClusterAdmissionExecutionMode ExecutionMode;
 public bool ShouldProbeClusterPath, UsesIssuePacketAsExecutionSource, RetainsReferenceSequentialPath;
}
public struct IssuePacketLane {
 public byte PhysicalLaneIndex, SlotIndex; public bool IsAssigned, CountsTowardScalarProjection;
 public static IssuePacketLane CreateEmpty(byte lane) => new() { PhysicalLaneIndex=lane };
 public static IssuePacketLane Create(byte lane, ScalarClusterIssueEntry e) => new() { PhysicalLaneIndex=lane, SlotIndex=e.SlotIndex, IsAssigned=true, CountsTowardScalarProjection=true };
 public static IssuePacketLane Create(byte lane, DecodedBundleSlotDescriptor s, bool countsTowardScalarProjection) => new() { PhysicalLaneIndex=lane, SlotIndex=s.SlotIndex, IsAssigned=true, CountsTowardScalarProjection=countsTowardScalarProjection };
}
public struct BundleIssueFallbackInfo { public static BundleIssueFallbackInfo Create(RuntimeClusterAdmissionCandidateView c, RuntimeClusterAdmissionDecisionDraft d) => new(); }
public readonly struct BundleIssuePacket {
 public readonly byte SelectedSlotMask, UnmappedSelectedSlotMask; public readonly IssuePacketLane Lane0, Lane1, Lane2, Lane3, Lane4, Lane5, Lane6, Lane7;
 public BundleIssuePacket(ulong pc, DecodeMode dm, byte valid, byte candidates, byte issues, byte selected, byte unmapped, byte prepared, byte refined, int width, int refinedWidth, RuntimeClusterAdmissionExecutionMode mode, bool probe, bool use, bool retain, IssuePacketLane lane0, IssuePacketLane lane1, IssuePacketLane lane2, IssuePacketLane lane3, IssuePacketLane lane4, IssuePacketLane lane5, IssuePacketLane lane6, IssuePacketLane lane7, BundleIssueFallbackInfo fallback) { SelectedSlotMask=selected; UnmappedSelectedSlotMask=unmapped; Lane0=lane0; Lane1=lane1; Lane2=lane2; Lane3=lane3; Lane4=lane4; Lane5=lane5; Lane6=lane6; Lane7=lane7; }
}
public static class BundleIssuePacketMethods {
" + string.Join("\n", activeMethods.Select(m => m.ToFullString())) + @"
}
";
        string program = "using System; using System.Collections.Generic; using System.Linq; using System.Numerics; using System.Runtime.CompilerServices; namespace YAKSys_Hybrid_CPU.Core {" +
            string.Join("\n", sourceDeclarations.Select(d => d.ToFullString())) + stub + "}";
        var compilation = CSharpCompilation.Create("CapturedIssuePacketCreateOracle", [CSharpSyntaxTree.ParseText(program)],
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var pe = new MemoryStream(); var emit = compilation.Emit(pe);
        if (!emit.Success) throw new InvalidDataException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        pe.Position=0; var asm=AssemblyLoadContext.Default.LoadFromStream(pe); const string n="YAKSys_Hybrid_CPU.Core.";
        Type T(string name)=>asm.GetType(n+name,true)!;
        object New(string name)=>Activator.CreateInstance(T(name))!;
        void Set(object target,string name,object? value)=>T(target.GetType().Name).GetField(name)!.SetValue(target,value);
        object Place(byte cls, byte pinKind=0, byte pin=0) { var p=New("SlotPlacementMetadata"); Set(p,"RequiredSlotClass",Enum.ToObject(T("SlotClass"),cls)); Set(p,"PinningKind",Enum.ToObject(T("SlotPinningKind"),pinKind)); Set(p,"PinnedLaneId",pin); return p; }
        object Micro(byte cls, byte pinKind=0, byte pin=0, int? issuedLane=null, bool current=true) { var m=New("MicroOp"); var a=New("AdmissionMetadata"); Set(a,"Placement",Place(cls,pinKind,pin)); Set(m,"AdmissionMetadata",a); if(issuedLane.HasValue){var x=New("PostStageBIssuedAttempt");Set(x,"IsCurrent",current);var s=New("ScheduledOperation");Set(s,"PhysicalLane",issuedLane.Value);Set(x,"ScheduledOperation",s);Set(m,"PostStageBIssuedAttempt",x);}return m; }
        object Entry(byte slot,object micro) { var e=New("ScalarClusterIssueEntry");Set(e,"SlotIndex",slot);Set(e,"MicroOp",micro);return e; }
        object Descriptor(byte slot, byte cls, byte pinKind=0, byte pin=0, bool valid=true) { var d=New("DecodedBundleSlotDescriptor");Set(d,"SlotIndex",slot);Set(d,"IsValid",valid);Set(d,"Placement",Place(cls,pinKind,pin));return d; }
        object Candidate() { var c=New("RuntimeClusterAdmissionCandidateView");Set(c,"PC",(ulong)0);Set(c,"DecodeMode",Enum.ToObject(T("DecodeMode"),1));Set(c,"ValidNonEmptyMask",(byte)255);Set(c,"ScalarCandidateMask",(byte)255);Set(c,"PreparedScalarMask",(byte)255);Set(c,"RefinedPreparedScalarMask",(byte)255);Set(c,"AdvisoryScalarIssueWidth",4);Set(c,"RefinedAdvisoryScalarIssueWidth",4);Set(c,"ShouldConsiderClusterAdmission",true);return c; }
        object Draft(byte scalar, byte aux) { var d=New("RuntimeClusterAdmissionDecisionDraft");Set(d,"ScalarIssueMask",scalar);Set(d,"AuxiliaryReservationMask",aux);Set(d,"ExecutionMode",Enum.ToObject(T("RuntimeClusterAdmissionExecutionMode"),0));Set(d,"ShouldProbeClusterPath",true);Set(d,"UsesIssuePacketAsExecutionSource",true);Set(d,"RetainsReferenceSequentialPath",false);return d; }
        object RunCase(object[] entries, byte scalar, byte aux, object[] descriptors) { var cp=New("ClusterIssuePreparation");var group=New("ScalarClusterIssueGroup");var arr=Array.CreateInstance(T("ScalarClusterIssueEntry"),entries.Length);for(int i=0;i<entries.Length;i++)arr.SetValue(entries[i],i);Set(group,"Entries",arr);Set(cp,"ScalarClusterGroup",group);var list=Array.CreateInstance(T("DecodedBundleSlotDescriptor"),descriptors.Length);for(int i=0;i<descriptors.Length;i++)list.SetValue(descriptors[i],i);var method=T("BundleIssuePacketMethods").GetMethod("Create")!;return method.Invoke(null,[cp,list,Candidate(),Draft(scalar,aux)])!; }
        object[] slots=Enumerable.Range(0,8).Select(i=>Descriptor((byte)i,0)).ToArray();
        var slotClassCodes=Enum.GetValues(T("SlotClass")).Cast<object>().Select(Convert.ToByte).ToArray();
        var rng=new Random(0x6946CCAB); var results=new List<object>();
        using var writer=new StreamWriter(args[5],false,new System.Text.UTF8Encoding(false));
        writer.WriteLine(JsonSerializer.Serialize(new { schema="circuitweave.bundle-issue-packet-create-oracle/v1", modelCommit, sources=sourcePaths.Select((p,i)=>new { path=Path.GetFullPath(p), sha256=actualHashes[i] }).ToArray(), caseCount=1028, directedCases=4, randomSeed="0x6946CCAB", scope="Exact extracted Create/assignment/resolver/SetLane bodies; minimal input and packet-constructor stubs; outputs are physical lane to slot map, selected and unmapped masks." }));
        void Emit(string name, byte[] entrySlots, byte[] classesForEntries, bool[] hardPins, byte[] pinnedLanes, bool[] hasAttempts, bool[] attemptCurrent, int[] attemptLanes, byte scalarMask, byte auxMask, byte[] auxClasses, bool[] auxHardPins, byte[] auxPinnedLanes, bool[] auxValid)
        {
            var entries=entrySlots.Select((slot,i)=>Entry(slot,Micro(classesForEntries[i],hardPins[i]? (byte)1:(byte)0,pinnedLanes[i],hasAttempts[i]?attemptLanes[i]:null,attemptCurrent[i]))).ToArray();
            var descriptors=Enumerable.Range(0,8).Select(i=>Descriptor((byte)i,auxClasses[i],auxHardPins[i]?(byte)1:(byte)0,auxPinnedLanes[i],auxValid[i])).ToArray();
            object result=RunCase(entries,scalarMask,auxMask,descriptors);
            byte unmapped=(byte)T("BundleIssuePacket").GetField("UnmappedSelectedSlotMask")!.GetValue(result)!;
            byte selected=(byte)T("BundleIssuePacket").GetField("SelectedSlotMask")!.GetValue(result)!;
            var lanes=Enumerable.Range(0,8).Select(i=>T("BundleIssuePacket").GetField("Lane"+i)!.GetValue(result)!).ToArray();
            int[] laneSlots=lanes.Select(l=>(bool)T("IssuePacketLane").GetField("IsAssigned")!.GetValue(l)!?(int)(byte)T("IssuePacketLane").GetField("SlotIndex")!.GetValue(l)!:-1).ToArray();
            bool[] laneScalar=lanes.Select(l=>(bool)T("IssuePacketLane").GetField("IsAssigned")!.GetValue(l)! && (bool)T("IssuePacketLane").GetField("CountsTowardScalarProjection")!.GetValue(l)!).ToArray();
            writer.WriteLine(JsonSerializer.Serialize(new { name, inputs=new { entryCount=entrySlots.Length, entrySlots=entrySlots.Select(v=>(int)v).ToArray(), scalarClasses=classesForEntries.Select(v=>(int)v).ToArray(), scalarHardPinned=hardPins, scalarPinnedLanes=pinnedLanes.Select(v=>(int)v).ToArray(), attemptPresent=hasAttempts, attemptCurrent, attemptLanes, scalarMask=(int)scalarMask, auxMask=(int)auxMask, auxClasses=auxClasses.Select(v=>(int)v).ToArray(), auxHardPinned=auxHardPins, auxPinnedLanes=auxPinnedLanes.Select(v=>(int)v).ToArray(), auxValid }, outputs=new { selectedMask=(int)selected, unmappedMask=(int)unmapped, laneSlots, laneScalar } }));
        }
        byte[] auxCls=Enumerable.Repeat((byte)0,8).ToArray(), auxPins= new byte[8]; bool[] auxHp=new bool[8], auxOk=Enumerable.Repeat(true,8).ToArray();
        Emit("issued-prepass-priority",[0,1],[0,0],[false,false],[0,0],[false,true],[true,true],[0,0],3,0,auxCls,auxHp,auxPins,auxOk);
        Emit("stale-issued-unmapped",[0],[0],[false],[0],[true],[false],[0],1,0,auxCls,auxHp,auxPins,auxOk);
        var conflictHp=(bool[])auxHp.Clone(); conflictHp[0]=true; var conflictPin=(byte[])auxPins.Clone(); conflictPin[0]=0;
        Emit("scalar-before-aux-conflict",[0],[0],[false],[0],[true],[true],[0],1,1,auxCls,conflictHp,conflictPin,auxOk);
        var dmaClasses=(byte[])auxCls.Clone(); dmaClasses[2]=2; dmaClasses[7]=2;
        Emit("aux-index-order-conflict",[],[],[],[],[],[],[],0,(byte)((1<<2)|(1<<7)),dmaClasses,auxHp,auxPins,auxOk);
        for(int caseIndex=0;caseIndex<1024;caseIndex++)
        {
            int count=rng.Next(0,5); var order=Enumerable.Range(0,8).OrderBy(_=>rng.Next()).Take(count).Select(x=>(byte)x).ToArray();
            var ecls=Enumerable.Range(0,count).Select(_=>slotClassCodes[rng.Next(slotClassCodes.Length)]).ToArray();
            var ehp=Enumerable.Range(0,count).Select(_=>rng.Next(2)!=0).ToArray();var epin=Enumerable.Range(0,count).Select(_=>(byte)rng.Next(10)).ToArray();
            var eat=Enumerable.Range(0,count).Select(_=>rng.Next(2)!=0).ToArray();var ecur=Enumerable.Range(0,count).Select(_=>rng.Next(2)!=0).ToArray();var elane=Enumerable.Range(0,count).Select(_=>rng.Next(-2,10)).ToArray();
            byte selectedMask=0;foreach(byte slot in order)if(rng.Next(2)!=0)selectedMask|=(byte)(1<<slot);
            var dcls=Enumerable.Range(0,8).Select(_=>slotClassCodes[rng.Next(slotClassCodes.Length)]).ToArray();var dhp=Enumerable.Range(0,8).Select(_=>rng.Next(2)!=0).ToArray();var dpin=Enumerable.Range(0,8).Select(_=>(byte)rng.Next(10)).ToArray();var dvalid=Enumerable.Range(0,8).Select(_=>rng.Next(5)!=0).ToArray();
            Emit("random-"+caseIndex,order,ecls,ehp,epin,eat,ecur,elane,selectedMask,(byte)rng.Next(256),dcls,dhp,dpin,dvalid);
        }
        Console.WriteLine("Captured BundleIssuePacket.Create Roslyn oracle directed_cases=4 random_cases=1024");
    }
}
