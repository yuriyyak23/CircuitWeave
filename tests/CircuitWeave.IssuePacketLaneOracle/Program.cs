using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length > 0 && args[0] == "--create")
{
    IssuePacketCreateOracle.Run(args.Skip(1).ToArray());
    return;
}
if (args.Length != 4) throw new ArgumentException("Usage: <BundleIssuePacket.cs> <SlotClassDefinitions.cs> <SlotPlacementMetadata.cs> <vectors-output> OR --create <BundleIssuePacket.cs> <SlotClassDefinitions.cs> <SlotPlacementMetadata.cs> <ClusterIssuePreparation.cs> <vectors-output>");
var packetTree = CSharpSyntaxTree.ParseText(File.ReadAllText(args[0]));
var classTree = CSharpSyntaxTree.ParseText(File.ReadAllText(args[1]));
var placementTree = CSharpSyntaxTree.ParseText(File.ReadAllText(args[2]));
if (packetTree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error) || classTree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error) || placementTree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidDataException("Captured source syntax invalid.");
var packetNs = packetTree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
var classNs = classTree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
var placementNs = placementTree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
var declarations = new List<MemberDeclarationSyntax>
{
    classNs.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "SlotClass"),
    classNs.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "SlotPinningKind"),
    placementNs.Members.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "SlotPlacementMetadata"),
    classNs.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "SlotClassLaneMap")
};
var laneMethod = packetNs.Members.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "BundleIssuePacket")
    .Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "TryResolvePacketLane" &&
        m.ParameterList.Parameters[0].Type?.ToString() == "ScalarClusterIssueEntry");
var publicLaneMethod = laneMethod.WithModifiers(SyntaxFactory.TokenList(laneMethod.Modifiers.Select(t =>
    t.IsKind(SyntaxKind.PrivateKeyword) ? SyntaxFactory.Token(SyntaxKind.PublicKeyword).WithTriviaFrom(t) : t)));
var wrapper = @"
public sealed class ScheduledOperation { public int PhysicalLane; }
public sealed class PostStageBIssuedAttempt { public bool IsCurrent; public ScheduledOperation ScheduledOperation = new(); }
public struct AdmissionMetadata { public SlotPlacementMetadata Placement; }
public sealed class MicroOp { public AdmissionMetadata AdmissionMetadata; public PostStageBIssuedAttempt? PostStageBIssuedAttempt; }
public struct ScalarClusterIssueEntry { public MicroOp? MicroOp; }
public static class BundleMetadata { public const int BundleSlotCount = 8; }
public static class BundleIssuePacket {" + publicLaneMethod.ToFullString() + @" }
";
var programSource = "using System; using System.Numerics; using System.Runtime.CompilerServices; namespace YAKSys_Hybrid_CPU.Core {" +
    string.Join("\n", declarations.Select(d => d.ToFullString())) + wrapper + "}";
var compilation = CSharpCompilation.Create("CapturedIssuePacketLaneOracle", [CSharpSyntaxTree.ParseText(programSource)],
    ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));
using var pe = new MemoryStream();
var emit = compilation.Emit(pe);
if (!emit.Success) throw new InvalidDataException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
pe.Position = 0;
var asm = AssemblyLoadContext.Default.LoadFromStream(pe);
var ns = "YAKSys_Hybrid_CPU.Core.";
var microOpType = asm.GetType(ns + "MicroOp", true)!;
var entryType = asm.GetType(ns + "ScalarClusterIssueEntry", true)!;
var attemptType = asm.GetType(ns + "PostStageBIssuedAttempt", true)!;
var scheduledType = asm.GetType(ns + "ScheduledOperation", true)!;
var admissionType = asm.GetType(ns + "AdmissionMetadata", true)!;
var placementType = asm.GetType(ns + "SlotPlacementMetadata", true)!;
var slotEnum = asm.GetType(ns + "SlotClass", true)!;
var pinEnum = asm.GetType(ns + "SlotPinningKind", true)!;
var resolve = asm.GetType(ns + "BundleIssuePacket", true)!.GetMethod("TryResolvePacketLane", BindingFlags.Public | BindingFlags.Static)!;
var classCodes = Enum.GetValues(slotEnum).Cast<object>().Select(Convert.ToInt32).ToArray();
var rng = new Random(0x6946CCAB);
using var writer = new StreamWriter(args[3], false, new System.Text.UTF8Encoding(false));
for (int vector = 0; vector < 16000; vector++)
{
    bool issuedExists = rng.Next(2) != 0, isCurrent = rng.Next(2) != 0, hardPinned = rng.Next(2) != 0;
    int issuedLane = rng.Next(32) - 8, pinnedLane = rng.Next(16), slotClass = classCodes[rng.Next(classCodes.Length)];
    byte occupied = (byte)rng.Next(256);
    object placement = Activator.CreateInstance(placementType)!;
    placementType.GetField("RequiredSlotClass")!.SetValue(placement, Enum.ToObject(slotEnum, slotClass));
    placementType.GetField("PinningKind")!.SetValue(placement, Enum.ToObject(pinEnum, hardPinned ? 1 : 0));
    placementType.GetField("PinnedLaneId")!.SetValue(placement, (byte)pinnedLane);
    object admission = Activator.CreateInstance(admissionType)!;
    admissionType.GetField("Placement")!.SetValue(admission, placement);
    object microOp = Activator.CreateInstance(microOpType)!;
    microOpType.GetField("AdmissionMetadata")!.SetValue(microOp, admission);
    if (issuedExists)
    {
        object attempt = Activator.CreateInstance(attemptType)!;
        attemptType.GetField("IsCurrent")!.SetValue(attempt, isCurrent);
        object scheduled = Activator.CreateInstance(scheduledType)!;
        scheduledType.GetField("PhysicalLane")!.SetValue(scheduled, issuedLane);
        attemptType.GetField("ScheduledOperation")!.SetValue(attempt, scheduled);
        microOpType.GetField("PostStageBIssuedAttempt")!.SetValue(microOp, attempt);
    }
    object entry = Activator.CreateInstance(entryType)!;
    entryType.GetField("MicroOp")!.SetValue(entry, microOp);
    object?[] invokeArgs = [entry, occupied, byte.MaxValue];
    bool accepted = (bool)resolve.Invoke(null, invokeArgs)!;
    byte lane = (byte)invokeArgs[2]!;
    writer.WriteLine($"{(issuedExists?1:0)},{(isCurrent?1:0)},{unchecked((uint)issuedLane)},{(hardPinned?1:0)},{pinnedLane},{slotClass},{occupied}|{(accepted?1:0)},{lane}");
}
Console.WriteLine("Captured TryResolvePacketLane Roslyn oracle vectors=16000");
