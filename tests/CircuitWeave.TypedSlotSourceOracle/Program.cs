using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length != 2) throw new ArgumentException("Usage: <captured SlotClassDefinitions.cs> <oracle vectors output>");
var sourceBytes = File.ReadAllBytes(args[0]);
var tree = CSharpSyntaxTree.ParseText(System.Text.Encoding.UTF8.GetString(sourceBytes));
if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidDataException("Captured source syntax invalid.");
var root = tree.GetRoot();
var ns = root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
var declarations = new List<MemberDeclarationSyntax>();
foreach (var enumName in new[] { "SlotClass", "SlotPinningKind" })
    declarations.Add(ns.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == enumName));
declarations.Add(ns.Members.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "TypedSlotBundleFacts"));
var programSource = "using System; using System.Numerics; using System.Runtime.CompilerServices; namespace YAKSys_Hybrid_CPU.Core {" +
    string.Join("\n", declarations.Select(d => d.ToFullString())) + @"
public struct SlotPlacementMetadata { public SlotClass RequiredSlotClass {get;set;} public SlotPinningKind PinningKind {get;set;} }
public sealed class MicroOp { public SlotPlacementMetadata Placement {get;set;} }
}";
var compilation = CSharpCompilation.Create("CapturedTypedSlotOracle", [CSharpSyntaxTree.ParseText(programSource)],
    ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));
using var pe = new MemoryStream();
var emit = compilation.Emit(pe);
if (!emit.Success) throw new InvalidDataException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
pe.Position = 0;
var asm = AssemblyLoadContext.Default.LoadFromStream(pe);
var type = asm.GetType("YAKSys_Hybrid_CPU.Core.TypedSlotBundleFacts", true)!;
var microOpType = asm.GetType("YAKSys_Hybrid_CPU.Core.MicroOp", true)!;
var placementType = asm.GetType("YAKSys_Hybrid_CPU.Core.SlotPlacementMetadata", true)!;
var slotEnum = asm.GetType("YAKSys_Hybrid_CPU.Core.SlotClass", true)!;
var pinEnum = asm.GetType("YAKSys_Hybrid_CPU.Core.SlotPinningKind", true)!;
var method = type.GetMethod("FromBundle", BindingFlags.Public | BindingFlags.Static)!;
var fields = new[] { "Slot0Class", "Slot1Class", "Slot2Class", "Slot3Class", "Slot4Class", "Slot5Class", "Slot6Class", "Slot7Class", "PinningKindMask", "FlexibleOpCount", "PinnedOpCount", "AluCount", "LsuCount", "DmaStreamCount", "MatrixTileStreamCount", "BranchControlCount", "SystemSingletonCount" };
var rng = new Random(0x6946CCAB);
var classCodes = new byte[] { 0, 1, 2, 3, 4, 5, 7 };
using var writer = new StreamWriter(args[1], false, new System.Text.UTF8Encoding(false));
for (int vector = 0; vector < 12002; vector++)
{
    int length = vector switch { 0 => 0, 1 => 3, 2 => 8, _ => rng.Next(0, 9) };
    int width = vector switch { 1 => 8, 2 => 8, 3 => 0, 4 => -1, _ => 8 };
    int[] classes = Enumerable.Range(0, 8).Select(_ => (int)classCodes[rng.Next(classCodes.Length)]).ToArray();
    bool[] occupied = new bool[8]; bool[] pinned = new bool[8];
    var bundle = Array.CreateInstance(microOpType, length);
    for (int i = 0; i < length; i++)
    {
        occupied[i] = i < width && rng.Next(2) == 1;
        if (!occupied[i]) continue;
        pinned[i] = rng.Next(2) == 1;
        var op = Activator.CreateInstance(microOpType)!;
        var placement = Activator.CreateInstance(placementType)!;
        placementType.GetProperty("RequiredSlotClass")!.SetValue(placement, Enum.ToObject(slotEnum, classes[i]));
        placementType.GetProperty("PinningKind")!.SetValue(placement, Enum.ToObject(pinEnum, pinned[i] ? 1 : 0));
        microOpType.GetProperty("Placement")!.SetValue(op, placement);
        bundle.SetValue(op, i);
    }
    var facts = method.Invoke(null, [bundle, width])!;
    var inputs = string.Join(";", Enumerable.Range(0, 8).Select(i => $"{(occupied[i]?1:0)},{classes[i]},{(pinned[i]?1:0)}"));
    var outputs = string.Join(",", fields.Select(f => Convert.ToInt32(type.GetProperty(f)!.GetValue(facts))));
    writer.WriteLine(inputs + "|" + outputs);
}
Console.WriteLine("Captured FromBundle Roslyn oracle vectors=12002");
