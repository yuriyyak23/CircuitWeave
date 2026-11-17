using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const string ModelCommit = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
const string StageFlowSha = "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e";
const string DependencySha = "ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f";
const string IssueLaneSha = "030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c";
const string PacketSha = "9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c";
const int RandomCases = 2048;

if (args.Length > 0 && args[0] == "--mutation-check")
{
    if (args.Length != 5) throw new ArgumentException("Usage: --mutation-check <StageFlow.cs> <DecodedBundleDescriptor.cs> <IssuePacketLane.cs> <BundleIssuePacket.cs>");
    string original = File.ReadAllText(args[1]);
    string changed = original.Replace("for (byte laneIndex = 4; laneIndex < 8; laneIndex++)", "for (byte laneIndex = 5; laneIndex < 8; laneIndex++)", StringComparison.Ordinal);
    if (changed == original) throw new InvalidDataException("Mutation target missing; refusal is inconclusive.");
    string temp = Path.Combine(Path.GetTempPath(), "issue-packet-nonscalar-mutated-" + Guid.NewGuid().ToString("N") + ".cs");
    try
    {
        File.WriteAllText(temp, changed, new UTF8Encoding(false));
        try { _ = LoadExactMethods(temp, args[2], args[3], args[4]); throw new InvalidDataException("Mutated StageFlow source was accepted."); }
        catch (InvalidDataException ex) when (ex.Message.Contains("pinned", StringComparison.OrdinalIgnoreCase))
        { Console.WriteLine("Mutation refusal PASS: modified lane scan failed the pinned input hash."); }
    }
    finally { File.Delete(temp); }
    return;
}

if (args.Length != 5) throw new ArgumentException("Usage: <StageFlow.cs> <DecodedBundleDescriptor.cs> <IssuePacketLane.cs> <BundleIssuePacket.cs> <vectors.jsonl>");
var loaded = LoadExactMethods(args[0], args[1], args[2], args[3]);
Assembly oracleAssembly = loaded.Assembly;
Type packetType = oracleAssembly.GetType("YAKSys_Hybrid_CPU.Core.BundleIssuePacket", true)!;
Type laneType = oracleAssembly.GetType("YAKSys_Hybrid_CPU.Core.IssuePacketLane", true)!;
Type microOpType = oracleAssembly.GetType("YAKSys_Hybrid_CPU.Core.MicroOp", true)!;
Type depType = oracleAssembly.GetType("YAKSys_Hybrid_CPU.Core.DecodedBundleDependencySummary", true)!;
Type capturedType = oracleAssembly.GetType("YAKSys_Hybrid_CPU.CapturedStageFlow", true)!;
MethodInfo resolve = capturedType.GetMethod("ResolveExecutableNonScalarPhysicalLaneMask", BindingFlags.NonPublic | BindingFlags.Static)!;
ConstructorInfo laneCtor = laneType.GetConstructor([typeof(byte), typeof(bool), typeof(byte), typeof(bool), microOpType])!;
ConstructorInfo packetCtor = packetType.GetConstructor([typeof(byte), laneType.MakeArrayType()])!;
ConstructorInfo depCtor = depType.GetConstructor([typeof(ulong), typeof(ulong), typeof(ulong), typeof(ulong), typeof(ulong), typeof(ulong), typeof(ulong), typeof(byte)])!;
PropertyInfo assistProperty = microOpType.GetProperty("IsAssist")!;

var vectors = new List<VectorCase>();
void Add(VectorCase vector) => vectors.Add(vector);

// Directed type/lane/occupancy cases, including the trap's stored physical-lane check.
string[] kinds = ["None", "Trap", "LoadStore", "MatrixTile", "Branch", "SysEvent", "StreamControl", "CSR", "VMX", "VConfig", "Other"];
for (byte scanLane = 4; scanLane < 8; scanLane++)
foreach (string kind in kinds)
foreach (bool assist in new[] { false, true })
{
    LaneFact[] lanes = EmptyLanes();
    lanes[scanLane - 4] = new LaneFact(scanLane, (byte)(scanLane + 1), true, false, kind, assist);
    Add(new VectorCase("directed-lane-kind", 0, true, 0, 0, 0, 0, 0, 0, 0, lanes));
    if (kind == "Trap")
    {
        lanes = EmptyLanes();
        lanes[scanLane - 4] = new LaneFact((byte)(scanLane == 7 ? 3 : scanLane + 1), 5, true, false, kind, assist);
        Add(new VectorCase("directed-trap-physical-lane-mismatch", 0, true, 0, 0, 0, 0, 0, 0, 0, lanes));
    }
}

// Explicit slot-pair witnesses exercise every triage matrix and both mask directions.
foreach ((string matrix, ulong value) in new[] {
    ("raw", 1UL << (5 * 8 + 1)), ("waw", 1UL << (1 * 8 + 5)),
    ("war", 1UL << (5 * 8 + 1)), ("control", 1UL << (1 * 8 + 5)),
    ("memory", 1UL << (5 * 8 + 1)), ("system", 1UL << (1 * 8 + 5)),
    ("pinned", 1UL << (5 * 8 + 1)) })
{
    LaneFact[] lanes = EligiblePair(1, 5);
    ulong raw = matrix == "raw" ? value : 0, waw = matrix == "waw" ? value : 0, war = matrix == "war" ? value : 0;
    ulong control = matrix == "control" ? value : 0, memory = matrix == "memory" ? value : 0;
    ulong system = matrix == "system" ? value : 0, pinned = matrix == "pinned" ? value : 0;
    Add(new VectorCase("directed-pair-" + matrix, (byte)(1 << 1), true, raw, waw, war, control, memory, system, pinned, lanes));
}
Add(new VectorCase("directed-absent-summary", 0xFF, false, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, EligiblePair(1, 5)));
Add(new VectorCase("directed-duplicate-source-slot", 0, true, 0, 0, 0, 0, 0, 0, 0, EligiblePair(2, 2)));
Add(new VectorCase("directed-slot-out-of-range", 0, true, 0, 0, 0, 0, 0, 0, 0, [
    new LaneFact(4, 255, true, false, "LoadStore", false), new LaneFact(5, 0, false, false, "LoadStore", false),
    new LaneFact(6, 0, false, false, "MatrixTile", false), new LaneFact(7, 0, false, false, "Branch", false)]));

// Cover every ordered distinct slot pair, every matrix, each matrix direction, and
// all four scalar-context combinations. The first two executable candidates also
// exercise the resolver's accepted-slot feedback path.
foreach (string matrix in new[] { "raw", "waw", "war", "control", "memory", "system", "pinned" })
for (byte first = 0; first < 8; first++)
for (byte peer = 0; peer < 8; peer++)
{
    if (first == peer) continue;
    for (int scalarContext = 0; scalarContext < 4; scalarContext++)
    for (int reverse = 0; reverse < 2; reverse++)
    {
        ulong matrixBits = 1UL << (reverse == 0 ? first * 8 + peer : peer * 8 + first);
        byte scalarMask = (byte)(((scalarContext & 1) != 0 ? 1 << first : 0) |
            ((scalarContext & 2) != 0 ? 1 << peer : 0));
        LaneFact[] lanes = EmptyLanes();
        lanes[0] = new LaneFact(4, first, true, false, "LoadStore", false);
        lanes[1] = new LaneFact(5, peer, true, false, "LoadStore", false);
        Add(new VectorCase("directed-complete-pair-" + matrix, scalarMask, true,
            matrix == "raw" ? matrixBits : 0,
            matrix == "waw" ? matrixBits : 0,
            matrix == "war" ? matrixBits : 0,
            matrix == "control" ? matrixBits : 0,
            matrix == "memory" ? matrixBits : 0,
            matrix == "system" ? matrixBits : 0,
            matrix == "pinned" ? matrixBits : 0, lanes));
    }
}

// Deterministic randomized sweep over every input family and all seven 8x8 matrices.
var random = new Random(0x6A17B2);
for (int caseIndex = 0; caseIndex < RandomCases; caseIndex++)
{
    LaneFact[] lanes = new LaneFact[4];
    for (int i = 0; i < 4; i++)
    {
        lanes[i] = new LaneFact((byte)random.Next(256), (byte)random.Next(256), random.Next(2) != 0,
            random.Next(2) != 0, kinds[random.Next(kinds.Length)], random.Next(2) != 0);
    }
    Add(new VectorCase("random", (byte)random.Next(256), random.Next(2) != 0,
        NextU64(random), NextU64(random), NextU64(random), NextU64(random), NextU64(random), NextU64(random), NextU64(random), lanes));
}

using var writer = new StreamWriter(args[4], false, new UTF8Encoding(false));
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
writer.WriteLine(JsonSerializer.Serialize(new
{
    schema = "circuitweave.issue-packet-nonscalar-materialization-oracle/v1",
    modelCommit = ModelCommit,
    sourceInputs = loaded.Hashes.Select((sha, index) => new { path = Path.GetFullPath(args[index]), sha256 = sha }).ToArray(),
    directedCases = vectors.Count - RandomCases,
    deterministicRandomCases = RandomCases,
    cases = vectors.Count,
    scope = "Exact extracted ResolveExecutableNonScalarPhysicalLaneMask, HasIssueLaneHazardAgainstSlotMask, IsExecutableNonScalarIssueLane and IsExecutableSystemSingletonIssueLaneMicroOp, plus exact DecodedBundleDependencySummary.QueryPairHazard/ClassifyPairHazard and BundleIssuePacket.GetPhysicalLane. Runtime object type classes are explicit minimal source-shaped stubs."
}, jsonOptions));

int emitted = 0;
foreach (VectorCase vector in vectors)
{
    Array laneArray = Array.CreateInstance(laneType, 8);
    for (int lane = 0; lane < 8; lane++)
    {
        LaneFact fact = lane is >= 4 and < 8 ? vector.Lanes[lane - 4] : LaneFact.Empty((byte)lane);
        object? microOp = CreateMicroOp(oracleAssembly, microOpType, assistProperty, fact.Kind, fact.IsAssist);
        laneArray.SetValue(laneCtor.Invoke([fact.PhysicalLaneIndex, fact.Occupied, fact.SlotIndex, fact.CountsScalar, microOp]), lane);
    }
    object packet = packetCtor.Invoke([vector.ScalarIssueMask, laneArray]);
    object? dependency = vector.SummaryPresent
        ? depCtor.Invoke([vector.Raw, vector.Waw, vector.War, vector.Control, vector.Memory, vector.System, vector.Pinned, (byte)0])
        : null;
    byte result = (byte)resolve.Invoke(null, [packet, dependency])!;
    writer.WriteLine(JsonSerializer.Serialize(new
    {
        id = emitted,
        vector.Kind,
        scalarIssueMask = vector.ScalarIssueMask,
        summaryPresent = vector.SummaryPresent,
        raw = vector.Raw.ToString("x16"), waw = vector.Waw.ToString("x16"), war = vector.War.ToString("x16"),
        control = vector.Control.ToString("x16"), memory = vector.Memory.ToString("x16"),
        system = vector.System.ToString("x16"), pinned = vector.Pinned.ToString("x16"),
        lanes = vector.Lanes,
        expectedPhysicalLaneMask = result
    }, jsonOptions));
    emitted++;
}
if (emitted != vectors.Count) throw new InvalidDataException("Oracle output count mismatch.");
Console.WriteLine($"Exact-source non-scalar eligibility oracle PASS: {emitted} cases ({vectors.Count - RandomCases} directed, {RandomCases} deterministic random); commit={ModelCommit}");

static LaneFact[] EmptyLanes() => [LaneFact.Empty(4), LaneFact.Empty(5), LaneFact.Empty(6), LaneFact.Empty(7)];
static LaneFact[] EligiblePair(byte first, byte second) => [
    new LaneFact(4, first, true, false, "LoadStore", false), new LaneFact(5, second, true, false, "LoadStore", false),
    LaneFact.Empty(6), LaneFact.Empty(7)];
static ulong NextU64(Random random) => ((ulong)(uint)random.NextInt64(0, 1L << 32) << 32) | (uint)random.NextInt64(0, 1L << 32);
static object? CreateMicroOp(Assembly assembly, Type baseType, PropertyInfo assistProperty, string kind, bool assist)
{
    if (kind == "None") return null;
    string typeName = kind switch
    {
        "Trap" => "TrapMicroOp", "LoadStore" => "LoadStoreMicroOp", "MatrixTile" => "MatrixTileMicroOp",
        "Branch" => "BranchMicroOp", "SysEvent" => "SysEventMicroOp", "StreamControl" => "StreamControlMicroOp",
        "CSR" => "CSRMicroOp", "VMX" => "VmxMicroOp", "VConfig" => "VConfigMicroOp", _ => "OtherMicroOp"
    };
    Type type = assembly.GetType("YAKSys_Hybrid_CPU.Core." + typeName, true)!;
    object instance = Activator.CreateInstance(type)!;
    assistProperty.SetValue(instance, assist);
    return instance;
}

static Loaded LoadExactMethods(string stagePath, string dependencyPath, string issueLanePath, string packetPath)
{
    string[] paths = [stagePath, dependencyPath, issueLanePath, packetPath];
    string[] expected = [StageFlowSha, DependencySha, IssueLaneSha, PacketSha];
    string[] actual = paths.Select(HashFile).ToArray();
    if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
        throw new InvalidDataException("Model input bytes differ from pinned hashes.");
    SyntaxNode Parse(string path)
    {
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();
        if (root.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidDataException("Pinned C# input has syntax errors.");
        return root;
    }
    SyntaxNode stageRoot = Parse(stagePath), dependencyRoot = Parse(dependencyPath), laneRoot = Parse(issueLanePath), packetRoot = Parse(packetPath);
    MethodDeclarationSyntax[] stageMethods = [
        Method(stageRoot, "ResolveExecutableNonScalarPhysicalLaneMask"),
        Method(stageRoot, "HasIssueLaneHazardAgainstSlotMask"),
        Method(stageRoot, "IsExecutableNonScalarIssueLane"),
        Method(stageRoot, "IsExecutableSystemSingletonIssueLaneMicroOp")
    ];
    MethodDeclarationSyntax[] dependencyMethods = [
        Method(dependencyRoot, "QueryPairHazard"), Method(dependencyRoot, "ClassifyPairHazard")
    ];
    EnumDeclarationSyntax triage = dependencyRoot.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "HazardTriageClass");
    EnumDeclarationSyntax effect = dependencyRoot.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "HazardEffectKind");
    StructDeclarationSyntax laneType = laneRoot.DescendantNodes().OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "IssuePacketLane");
    string[] laneProperties = ["PhysicalLaneIndex", "IsOccupied", "SlotIndex", "CountsTowardScalarProjection", "IsNonScalarSelection", "MicroOp"];
    PropertyDeclarationSyntax[] laneFacts = laneProperties.Select(name => laneType.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name)).ToArray();
    StructDeclarationSyntax packetType = packetRoot.DescendantNodes().OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "BundleIssuePacket");
    PropertyDeclarationSyntax[] packetProperties = new[] { "ScalarIssueMask", "Lane0", "Lane1", "Lane2", "Lane3", "Lane4", "Lane5", "Lane6", "Lane7" }
        .Select(name => packetType.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name)).ToArray();
    MethodDeclarationSyntax getLane = packetType.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "GetPhysicalLane");

    string generated = $$"""
        #nullable enable
        using System;
        using System.Runtime.CompilerServices;
        namespace YAKSys_Hybrid_CPU.Core
        {
            {{triage.ToFullString()}}
            {{effect.ToFullString()}}
            public class MicroOp { public bool IsAssist { get; set; } }
            public sealed class TrapMicroOp : MicroOp { }
            public sealed class LoadStoreMicroOp : MicroOp { }
            public sealed class MatrixTileMicroOp : MicroOp { }
            public sealed class BranchMicroOp : MicroOp { }
            public sealed class SysEventMicroOp : MicroOp { }
            public sealed class StreamControlMicroOp : MicroOp { }
            public sealed class CSRMicroOp : MicroOp { }
            public sealed class VmxMicroOp : MicroOp { }
            public sealed class VConfigMicroOp : MicroOp { }
            public sealed class OtherMicroOp : MicroOp { }
            public sealed class IssuePacketLane
            {
                {{string.Join("\n", laneFacts.Select(p => p.ToFullString()))}}
                public IssuePacketLane(byte physicalLaneIndex, bool occupied, byte slotIndex, bool countsScalar, MicroOp? microOp)
                { PhysicalLaneIndex=physicalLaneIndex; IsOccupied=occupied; SlotIndex=slotIndex; CountsTowardScalarProjection=countsScalar; MicroOp=microOp!; }
                public static IssuePacketLane CreateEmpty(byte lane) => new(lane, false, 0, false, null);
            }
            public sealed class BundleIssuePacket
            {
                {{string.Join("\n", packetProperties.Select(p => p.ToFullString()))}}
                public BundleIssuePacket(byte scalarIssueMask, IssuePacketLane[] lanes)
                { ScalarIssueMask=scalarIssueMask; Lane0=lanes[0]; Lane1=lanes[1]; Lane2=lanes[2]; Lane3=lanes[3]; Lane4=lanes[4]; Lane5=lanes[5]; Lane6=lanes[6]; Lane7=lanes[7]; }
                {{getLane.ToFullString()}}
            }
            public readonly struct DecodedBundleDependencySummary
            {
                public readonly ulong RawDependencyMask, WawDependencyMask, WarDependencyMask, ControlConflictMask, MemoryConflictMask;
                private readonly ulong _systemBarrierConflictMask, _pinnedLaneConflictMask;
                public readonly byte ScalarClusterEligibleMask;
                public DecodedBundleDependencySummary(ulong raw, ulong waw, ulong war, ulong control, ulong memory, ulong system, ulong pinned, byte scalar)
                { RawDependencyMask=raw; WawDependencyMask=waw; WarDependencyMask=war; ControlConflictMask=control; MemoryConflictMask=memory; _systemBarrierConflictMask=system; _pinnedLaneConflictMask=pinned; ScalarClusterEligibleMask=scalar; }
                {{string.Join("\n", dependencyMethods.Select(m => m.ToFullString()))}}
            }
        }
        namespace YAKSys_Hybrid_CPU
        {
            internal static class CapturedStageFlow
            {
                {{string.Join("\n", stageMethods.Select(m => m.ToFullString()))}}
            }
        }
        """;
    var parse = CSharpSyntaxTree.ParseText(generated, new CSharpParseOptions(LanguageVersion.Preview));
    MetadataReference[] refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    CSharpCompilation compilation = CSharpCompilation.Create("IssuePacketNonScalarExactSourceOracle", [parse], refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using var stream = new MemoryStream();
    EmitResult emit = compilation.Emit(stream);
    if (!emit.Success) throw new InvalidDataException("Exact-method Roslyn compile failed: " + string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    stream.Position = 0;
    return new Loaded(Assembly.Load(stream.ToArray()), actual);
}

static MethodDeclarationSyntax Method(SyntaxNode root, string name) => root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

sealed record LaneFact(byte PhysicalLaneIndex, byte SlotIndex, bool Occupied, bool CountsScalar, string Kind, bool IsAssist)
{
    public static LaneFact Empty(byte lane) => new(lane, 0, false, false, "None", false);
}
sealed record VectorCase(string Kind, byte ScalarIssueMask, bool SummaryPresent, ulong Raw, ulong Waw, ulong War, ulong Control, ulong Memory, ulong System, ulong Pinned, LaneFact[] Lanes);
sealed record Loaded(Assembly Assembly, string[] Hashes);
