using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const string ModelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
const string MaterializationSha = "8d265200a0faabc52f7c5b62eea7fa04a938f9fe1b8f61326aa3bed83bc39328";
const string PacketSha = "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c";
const string IssuePacketLaneSha = "030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c";

if (args.Length > 0 && args[0] == "--mutation-check")
{
    if (args.Length != 4) throw new ArgumentException("Usage: --mutation-check <Materialization.cs> <BundleIssuePacket.cs> <IssuePacketLane.cs>");
    var bytes = File.ReadAllBytes(args[1]);
    string original = System.Text.Encoding.UTF8.GetString(bytes);
    string changed = original.Replace("if (laneIndex < 4)", "if (laneIndex <= 4)", StringComparison.Ordinal);
    if (changed == original) throw new InvalidDataException("Mutation target not found; negative check is inconclusive.");
    string temp = Path.Combine(Path.GetTempPath(), "issue-packet-materialization-mutated-" + Guid.NewGuid().ToString("N") + ".cs");
    try
    {
        File.WriteAllText(temp, changed, new System.Text.UTF8Encoding(false));
        try { _ = LoadExactMethod(args[1], temp, args[3]); throw new InvalidDataException("Mutated source was not refused."); }
        catch (InvalidDataException ex) when (ex.Message.Contains("pinned", StringComparison.OrdinalIgnoreCase))
        { Console.WriteLine("Mutation refusal PASS: changed method input hash rejected."); }
    }
    finally { File.Delete(temp); }
    return;
}

if (args.Length != 4) throw new ArgumentException("Usage: <Materialization.cs> <BundleIssuePacket.cs> <IssuePacketLane.cs> <vectors.jsonl>");
var compiled = LoadExactMethod(args[0], args[1], args[2]);
var method = compiled.Assembly.GetType("YAKSys_Hybrid_CPU.CapturedMaterialization", true)!
    .GetMethod("ShouldMaterializeIssuePacketLane", BindingFlags.Public | BindingFlags.Static)!;
var packetType = compiled.Assembly.GetType("YAKSys_Hybrid_CPU.Core.BundleIssuePacket", true)!;
var laneType = packetType.GetNestedType("IssuePacketLane", BindingFlags.Public)!;
var packetConstructor = packetType.GetConstructor([typeof(bool)])!;
var packetArg = new object?[] { null, (byte)0, (byte)0 };
string[] paths = [Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), Path.GetFullPath(args[2])];
using var writer = new StreamWriter(args[3], false, new System.Text.UTF8Encoding(false));
writer.WriteLine(JsonSerializer.Serialize(new
{
    schema = "circuitweave.issue-packet-materialization-oracle/v1",
    modelCommit = ModelCommit,
    sources = new[]
    {
        new { path = paths[0], sha256 = MaterializationSha },
        new { path = paths[1], sha256 = PacketSha },
        new { path = paths[2], sha256 = IssuePacketLaneSha }
    },
    cases = 256 * 2 * 256,
    scope = "Exact extracted ShouldMaterializeIssuePacketLane body; minimal BundleIssuePacket/IssuePacketLane stubs; all byte laneIndex, occupied, and executable mask combinations."
}));
int count = 0;
for (int laneIndex = 0; laneIndex <= byte.MaxValue; laneIndex++)
for (int occupied = 0; occupied <= 1; occupied++)
for (int mask = 0; mask <= byte.MaxValue; mask++)
{
    packetArg[0] = packetConstructor.Invoke([occupied != 0]);
    packetArg[1] = (byte)laneIndex;
    packetArg[2] = (byte)mask;
    bool actual = (bool)method.Invoke(null, packetArg)!;
    bool expected = laneIndex < 4 ? occupied != 0 : ((mask & (1 << laneIndex)) != 0);
    if (actual != expected) throw new InvalidDataException($"Oracle contract mismatch at lane={laneIndex}, occupied={occupied}, mask={mask}.");
    writer.WriteLine(JsonSerializer.Serialize(new { laneIndex, occupied = occupied != 0, executableMask = mask, materialize = actual }));
    count++;
}
if (count != 131072) throw new InvalidDataException($"Expected 131072 exhaustive vectors; got {count}.");
Console.WriteLine($"Exact-source ShouldMaterializeIssuePacketLane exhaustive oracle PASS vectors={count}; model={ModelCommit}");

static (Assembly Assembly, string[] Hashes) LoadExactMethod(string materializationPath, string packetPath, string lanePath)
{
    string[] paths = [materializationPath, packetPath, lanePath];
    string[] expected = [MaterializationSha, PacketSha, IssuePacketLaneSha];
    string[] actual = paths.Select(p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant()).ToArray();
    if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
        throw new InvalidDataException("Input source bytes do not match pinned model hashes.");
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(materializationPath));
    var packetTree = CSharpSyntaxTree.ParseText(File.ReadAllText(packetPath));
    if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error) ||
        packetTree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
        throw new InvalidDataException("Pinned source syntax has errors.");
    var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
        .Single(m => m.Identifier.ValueText == "ShouldMaterializeIssuePacketLane");
    if (method.ParameterList.Parameters.Count != 3 || method.Modifiers.Any(SyntaxKind.AsyncKeyword))
        throw new InvalidDataException("Unexpected exact-method signature.");
    var exposed = method.WithModifiers(SyntaxFactory.TokenList(method.Modifiers.Select(t =>
        t.IsKind(SyntaxKind.PrivateKeyword) ? SyntaxFactory.Token(SyntaxKind.PublicKeyword).WithTriviaFrom(t) : t)));
    var packetNs = packetTree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>()
        .Single(n => n.Name.ToString() == "YAKSys_Hybrid_CPU.Core");
    var packetStruct = packetNs.Members.OfType<StructDeclarationSyntax>()
        .Single(s => s.Identifier.ValueText == "BundleIssuePacket");
    if (!packetStruct.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == "GetPhysicalLane"))
        throw new InvalidDataException("Pinned BundleIssuePacket source no longer defines GetPhysicalLane.");
    var laneTree = CSharpSyntaxTree.ParseText(File.ReadAllText(lanePath));
    var laneStruct = laneTree.GetRoot().DescendantNodes().OfType<StructDeclarationSyntax>()
        .Single(s => s.Identifier.ValueText == "IssuePacketLane");
    var occupiedProperty = laneStruct.Members.OfType<PropertyDeclarationSyntax>()
        .Single(p => p.Identifier.ValueText == "IsOccupied");
    string source = @"
using System.Runtime.CompilerServices;
namespace YAKSys_Hybrid_CPU.Core {
 public struct BundleIssuePacket {
 public struct IssuePacketLane {
   public IssuePacketLane(bool occupied) { IsOccupied=occupied; }
" + occupiedProperty.WithModifiers(SyntaxFactory.TokenList(occupiedProperty.Modifiers.Select(t =>
        t.IsKind(SyntaxKind.PublicKeyword) ? SyntaxFactory.Token(SyntaxKind.PublicKeyword).WithTriviaFrom(t) : t))).ToFullString() + @"
 }
   private readonly bool occupied;
   public BundleIssuePacket(bool value) { occupied=value; }
   public IssuePacketLane GetPhysicalLane(byte laneIndex) => new(occupied);
 }
}
namespace YAKSys_Hybrid_CPU {
 public static class CapturedMaterialization {
" + exposed.ToFullString() + @"
 }
}";
    var compilation = CSharpCompilation.Create("ExactIssuePacketMaterializationOracle",
        [CSharpSyntaxTree.ParseText(source)],
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var pe = new MemoryStream();
    var emit = compilation.Emit(pe);
    if (!emit.Success) throw new InvalidDataException(string.Join(Environment.NewLine, emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    pe.Position = 0;
    return (AssemblyLoadContext.Default.LoadFromStream(pe), actual);
}
