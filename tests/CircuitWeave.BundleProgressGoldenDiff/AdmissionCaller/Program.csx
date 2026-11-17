using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length != 5) throw new ArgumentException("<current-stageflow> <current-descriptor> <pinned-golden-stageflow> <golden-manifest> <output-dir>");
const string goldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
string[] paths = args.Take(3).ToArray();
string[] expectedHashes = [
    "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e",
    "ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f",
    "4d47239849e7eb98f741f61665535c2d51583bb86b01bad362b28dcb69cd4144"];
byte[][] sourceBytes = paths.Select(File.ReadAllBytes).ToArray();
string[] sourceHashes = sourceBytes.Select(b => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant()).ToArray();
if (!sourceHashes.SequenceEqual(expectedHashes, StringComparer.Ordinal)) throw new InvalidDataException("Current or pinned Golden source hash mismatch.");
using JsonDocument goldenManifest = JsonDocument.Parse(File.ReadAllBytes(args[3]));
if (goldenManifest.RootElement.GetProperty("commit").GetString() != goldenCommit) throw new InvalidDataException("Golden source manifest is not pinned commit.");
string manifestGoldenHash = goldenManifest.RootElement.GetProperty("files").EnumerateArray().Single(x => x.GetProperty("capturedFile").GetString() == "StageFlow.cs").GetProperty("sha256").GetString()!;
if (manifestGoldenHash != sourceHashes[2]) throw new InvalidDataException("Golden StageFlow input does not match captured source manifest.");

SyntaxNode[] roots = sourceBytes.Select(b => CSharpSyntaxTree.ParseText(new UTF8Encoding(false, true).GetString(b)).GetRoot()).ToArray();
if (roots.Any(r => r.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))) throw new InvalidDataException("Source syntax errors.");
MethodDeclarationSyntax FindMethod(SyntaxNode r, string name) => r.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
var currentCommit = FindMethod(roots[0], "CommitPreparedDecodeAdmission");
var currentReject = FindMethod(roots[0], "RejectStaleDecodePreparation");

// Preserve the exact preparation if, final commit-gate local/lock, and stale-reject return.
var prepareIf = roots[0].DescendantNodes().OfType<IfStatementSyntax>().Single(i =>
    i.Condition.ToString().Replace(" ", "").StartsWith("!TryPrepareForegroundScalarIssue(", StringComparison.Ordinal));
var callerBlock = (BlockSyntax)prepareIf.Parent!;
var callerStatements = callerBlock.Statements;
int prepIndex = callerStatements.IndexOf(prepareIf);
int memoryIndex = Enumerable.Range(prepIndex + 1, callerStatements.Count - prepIndex - 1)
    .Single(i => callerStatements[i] is LocalDeclarationStatementSyntax l && l.Declaration.Variables.Any(v => v.Identifier.ValueText == "admissionMemory"));
int lockIndex = memoryIndex + 1;
if (callerStatements[lockIndex] is not LockStatementSyntax) throw new InvalidDataException("Expected final InstructionFetchCommitGate lock after admission memory.");
int rejectIndex = Enumerable.Range(lockIndex + 1, callerStatements.Count - lockIndex - 1)
    .Single(i => callerStatements[i] is ReturnStatementSyntax ret && ret.Expression?.ToString().Contains("RejectStaleDecodePreparation", StringComparison.Ordinal) == true);
string currentOuterBranch = string.Concat(callerStatements.Skip(prepIndex).Take(rejectIndex - prepIndex + 1).Select(s => s.ToFullString()));

// Golden's inline admitted fragment is the narrowest block containing both pipeID.Valid=true and Issued return.
var goldenDispatch = roots[2].DescendantNodes().OfType<IfStatementSyntax>().Single(i => i.Condition.ToString().Replace(" ", "").StartsWith("consumedCount>1", StringComparison.Ordinal));
var goldenMethod = goldenDispatch.Ancestors().OfType<MethodDeclarationSyntax>().First();
bool IsValidSet(StatementSyntax s) => s is ExpressionStatementSyntax e && e.Expression.ToString().Replace(" ", "") == "pipeID.Valid=true";
bool IsIssuedReturn(StatementSyntax s) => s is ReturnStatementSyntax r && r.Expression?.ToString().Contains("DecodeStageResult.Issued", StringComparison.Ordinal) == true;
var goldenBlock = goldenMethod.DescendantNodes().OfType<BlockSyntax>()
    .Where(b => b.DescendantNodes().Contains(goldenDispatch) && b.Statements.Any(IsValidSet) && b.Statements.Any(IsIssuedReturn))
    .OrderBy(b => b.Span.Length).First();
int goldenStart = goldenBlock.Statements.IndexOf(goldenBlock.Statements.First(IsValidSet));
int goldenEnd = Enumerable.Range(goldenStart, goldenBlock.Statements.Count - goldenStart).Single(i => IsIssuedReturn(goldenBlock.Statements[i]));
string goldenInlineBranch = string.Concat(goldenBlock.Statements.Skip(goldenStart).Take(goldenEnd - goldenStart + 1).Select(s => s.ToFullString()));

// The active progress state type is exact source; only neighboring pipeline/service calls are stubs.
var progressState = roots[1].DescendantNodes().OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "BundleProgressState");
string generated = BuildGenerated(progressState.ToFullString(), currentCommit.ToFullString(), currentReject.ToFullString(), currentOuterBranch, goldenInlineBranch);
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
var compilation = CSharpCompilation.Create("AdmissionCallerExactSource", [CSharpSyntaxTree.ParseText(generated)], references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
using var pe = new MemoryStream();
var emit = compilation.Emit(pe);
if (!emit.Success) throw new InvalidDataException(string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
pe.Position = 0;
var assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(pe);
var runnerType = assembly.GetType("AdmissionHarness.Runner")!;
int[] Invoke(bool golden, bool prepare, bool current, bool preserve, bool usesPacket, bool immutable, int count, int laneMode) {
    object runner = Activator.CreateInstance(runnerType, [prepare, current, preserve, usesPacket, immutable, count, laneMode, 0x37UL])!;
    var method = runnerType.GetMethod(golden ? "RunGoldenInline" : "RunCurrentOuter")!;
    object result = method.Invoke(runner, [0x1000UL])!;
    return (int[])runnerType.GetMethod("Snapshot")!.Invoke(runner, [result])!;
}

var rows = new List<object>();
int admittedCases = 0, admittedDifferences = 0, admittedRawDifferences = 0, prepareRejects = 0, ordinaryStalls = 0, staleCases = 0, mutableSourceCaptured = 0, fenceCaptured = 0, ineligibleFenceSuppressed = 0;
int[] counts = [0, 1, 3];
for (int laneMode = 0; laneMode < 3; laneMode++)
foreach (int count in counts)
foreach (bool immutable in new[] { false, true }) {
    int[] current = Invoke(false, true, true, false, true, immutable, count, laneMode);
    int[] golden = Invoke(true, true, true, false, true, immutable, count, laneMode);
    admittedCases++;
    bool rawDifferent = !current.SequenceEqual(golden);
    bool different = Enumerable.Range(0, current.Length).Any(i => i is < 13 or > 14 && current[i] != golden[i]);
    if (rawDifferent) admittedRawDifferences++;
    if (different) admittedDifferences++;
    if (current[10] != 0) mutableSourceCaptured++;
    if (current[12] != 0) fenceCaptured++;
    if (laneMode == 2 && current[12] == 0) ineligibleFenceSuppressed++;
    rows.Add(new { kind = "admitted-current-vs-golden-inline", preparedCount = count, translationOwnerImmutable = immutable, laneCase = new[] { "eligible-fence", "eligible-non-fence", "ineligible-fence" }[laneMode], current, golden, differing = different, rawVectorDifferentIncludingPreparationInstrumentation = rawDifferent });
}
foreach (bool usesPacket in new[] { false, true }) {
    int[] v = Invoke(false, false, true, false, usesPacket, false, 1, 0);
    if (usesPacket
        ? (v[0] != 0 || v[2] != 0 || v[3] != 0 || v[15] != 1 || v[16] != 1 || v[17] != 1)
        : (v[0] != 1 || v[2] != 0 || v[3] != 1 || v[15] != 0 || v[16] != 0 || v[17] != 0))
        throw new InvalidDataException($"Preparation-failure branch effects mismatch; usesPacket={usesPacket}: {string.Join(',', v)}");
    if (usesPacket) prepareRejects++; else ordinaryStalls++;
    rows.Add(new { kind = "prepare-failure-current-only", usesIssuePacketAsExecutionSource = usesPacket, current = v });
}
foreach (bool preserve in new[] { false, true }) {
    int[] v = Invoke(false, true, false, preserve, true, false, 1, 0);
    staleCases++;
    if (v[0] != 0 || v[2] != 0 || v[3] != 0 || v[15] != 1 || v[16] != 1 || v[17] != 1 || (preserve ? (v[18] != 0 || v[19] != 1) : (v[18] != 1 || v[19] != 0)))
        throw new InvalidDataException($"Final stale-currentness rejection effects did not match preserve={preserve}: {string.Join(',', v)}");
    rows.Add(new { kind = "final-currentness-failure-current-only", preserveAdmissionProgress = preserve, current = v });
}
if (admittedCases != 18 || admittedDifferences != 12 || admittedRawDifferences != 18 || prepareRejects != 1 || ordinaryStalls != 1 || staleCases != 2 || mutableSourceCaptured != 9 || fenceCaptured != 6 || ineligibleFenceSuppressed != 6)
    throw new InvalidDataException($"Unexpected observed matrix: admitted={admittedCases}/{admittedDifferences} semantic ({admittedRawDifferences} raw), mutable={mutableSourceCaptured}, fences={fenceCaptured}, ineligible={ineligibleFenceSuppressed}");

string output = Path.GetFullPath(args[4]);
if (Directory.Exists(output) || File.Exists(output)) throw new IOException("ArtifactDirectory must not exist; output is immutable.");
Directory.CreateDirectory(output);
var report = new {
    schema = "circuitweave.processor-admission-caller-current-golden/v1",
    status = "PASS_EXACT_EXTRACTED_CALLER_AND_ADMITTED_FRAGMENT_DIFFERENTIAL_NOT_EQUIVALENCE",
    goldenCommit,
    sourceHashes = new { currentStageFlow = sourceHashes[0], currentDecodedBundleDescriptor = sourceHashes[1], pinnedGoldenStageFlow = sourceHashes[2] },
    sourceFragments = new { currentCommitMethod = currentCommit.ToFullString(), currentRejectMethod = currentReject.ToFullString(), exactCurrentOuterAdmissionBranch = currentOuterBranch, exactGoldenAdmittedInlineFragment = goldenInlineBranch },
    coverage = new { admittedCases, admittedSemanticDifferences = admittedDifferences, admittedRawDifferencesIncludingPreparationCallCounter = admittedRawDifferences, prepareFailureCases = 2, prepareRejects, ordinaryStalls, finalCurrentnessFailureCases = staleCases, stalePreserveCases = 1, staleResetCases = 1, mutableSourceCapturedCases = mutableSourceCaptured, perLaneFenceContinuationCases = fenceCaptured, ineligibleFenceSuppressedCases = ineligibleFenceSuppressed, packetCounts = counts, translationOwners = new[] { "mutable mapping", "immutable mapping" }, fenceCases = new[] { "eligible FENCE.I lane", "eligible non-FENCE.I lane", "ineligible FENCE.I lane" } },
    vectors = rows,
    syntheticStubs = new[] { "TryPrepareForegroundScalarIssue and final context-currentness result are injected booleans; no memory mutation is synthesized.", "ResolveConsumedSlotCount returns the injected 0/1/3 count; packet, resolver, scalar-count and transport facts are not joined by PC.", "AdvanceBundleSlot and AdvanceBundleSlotByConsumedCount are narrow cursor/progress stubs that call the exact current BundleProgressState ConsumeSlot equation; they are not extracted StageFlow helpers.", "ShouldMaterializeIssuePacketLane uses an explicit injected eligibility bitmask.", "Pipe, memory epoch, preparation discard, admission reset, VLIW invalidation and derived-plan cleanup are countable stubs; state changes are observable software effects only." },
    scope = "Exact Roslyn-extracted current CommitPreparedDecodeAdmission and RejectStaleDecodePreparation methods plus exact outer preparation/final-gate branch are compiled. Exact pinned-Golden inline admitted statements from pipeID.Valid=true through DecodeStageResult.Issued are compiled. Results cover branch and narrow stub effects, not whole StageFlow, same-cycle runtime object identity, clock/reset/stall RTL or independent hardware equivalence.",
    lineageGap = "Current pipeID.MutableSource captures BundleSerial, but the admission handoff/issue packet does not carry BundleSerial/StateEpoch/StateVersion and later transport facts are not compared to the captured source object. This harness intentionally supplies independent values and does not claim a live transaction join."
};
File.WriteAllText(Path.Combine(output, "admission-caller-diff.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS exact caller/admitted-fragment vectors={rows.Count}; admitted cases={admittedCases}; admitted differences={admittedDifferences}; stale rejection cases={staleCases}");

static string BuildGenerated(string progressState, string commitMethod, string rejectMethod, string outerBranch, string goldenInline) => $$"""
using System;
using System.Linq;
using System.Collections.Generic;
namespace AdmissionHarness {
  using Core;
  public sealed class CanonicalDecodeContext { }
  public sealed class ArchContextState { }
  public sealed class MainMemoryArea { public object? InstructionFetchCommitGate = new object(); public long ReplayRelevantMutationEpoch = 7; }
  public enum PipelineStallKind { DataHazard }
  public enum DecodeStageDiagnosticsKind { DataDependency, NoInput }
  public sealed class DecodeStageResult {
    public int Kind { get; private init; } public int IssuedSlots { get; private init; } public ulong Pc { get; private init; }
    public static DecodeStageResult Issued(ulong pc, byte slots) => new() { Kind = 2, IssuedSlots = slots, Pc = pc };
    public static DecodeStageResult NoProgress(ulong pc, DecodeStageDiagnosticsKind d) => new() { Kind = 0, Pc = pc };
    public static DecodeStageResult Stall(ulong pc, PipelineStallKind s, bool f, int n, DecodeStageDiagnosticsKind d) => new() { Kind = 1, Pc = pc };
  }
  public sealed class PipeIf {
    public bool Valid = true; public ulong PC = 0x1000; public CanonicalDecodeContext? DecodeContext = new(); public ArchContextState? ArchitecturalContextOwner = new(); public int OwnerVirtualThreadId = 2;
    public void Clear() { Valid = false; }
  }
  public sealed class PipeId {
    public bool Valid; public Core.MicroOp? MicroOp; public byte SlotIndex; public int OpCode; public ulong PC; public Core.Pipeline.FenceSourceContinuation? MutableSource;
    public void Clear() { Valid = false; MutableSource = null; }
  }
  public sealed class TranslationOwner { public bool HasImmutableInstructionMapping; }
  public sealed class DecisionDraft { public bool UsesIssuePacketAsExecutionSource; }
  public struct PipeControl { public int MultiSlotDecodeAdvanceCount; }
  namespace Core {
    public enum ReplayPhaseInvalidationReason { CertificateMutation }
    public enum SystemEventKind { Other, FenceI }
    public abstract class MicroOp { }
    public sealed class MicroOpImpl : MicroOp { }
    public sealed class SysEventMicroOp : MicroOp { public SystemEventKind EventKind; public Pipeline.FenceSourceContinuation? FenceSourceContinuation; }
    public sealed class PhysicalLane { public MicroOp? MicroOp; }
    public sealed class BundleIssuePacket {
      private readonly MicroOp?[] lanes = new MicroOp?[8]; public int PreparedScalarLaneCount { get; }
      public BundleIssuePacket(int count, int laneMode) { PreparedScalarLaneCount = count; if (laneMode == 0 || laneMode == 2) lanes[2] = new SysEventMicroOp { EventKind = SystemEventKind.FenceI }; else lanes[2] = new MicroOpImpl(); }
      public PhysicalLane GetPhysicalLane(byte lane) => new() { MicroOp = lanes[lane] };
    }
    public readonly struct DecodedBundleTransportFacts { public byte ValidNonEmptyMask { get; } public DecodedBundleTransportFacts(byte m) { ValidNonEmptyMask = m; } }
    public readonly struct DecodedBundleRuntimeState { public DecodedBundleTransportFacts TransportFacts { get; } public ulong BundleSerial { get; } public DecodedBundleRuntimeState(byte m, ulong s) { TransportFacts = new(m); BundleSerial = s; } }
    public sealed class RuntimeClusterAdmissionHandoff { public BundleIssuePacket IssuePacket { get; set; } = new(0, 0); public object? DependencySummary { get; set; } }
    {{progressState}}
    namespace Pipeline {
      public sealed class FenceSourceContinuation {
        internal BundleProgressState Progress { get; } public CanonicalDecodeContext? Context { get; } public ArchContextState? Owner { get; } public int Vt { get; } public byte ValidMask { get; } public ulong BundleSerial { get; }
        internal FenceSourceContinuation(BundleProgressState p, CanonicalDecodeContext? c, ArchContextState? o, int vt) { Progress = p; Context = c; Owner = o; Vt = vt; }
        internal FenceSourceContinuation(BundleProgressState p, CanonicalDecodeContext? c, ArchContextState? o, int vt, byte mask, ulong serial) : this(p,c,o,vt) { ValidMask = mask; BundleSerial = serial; }
      }
    }
  }
  public sealed class Runner {
    public PipeIf pipeIF = new(); public PipeId pipeID = new(); public TranslationOwner CpuInstructionTranslationOwner = new();
    public DecisionDraft pipeIDAdmissionDecisionDraft = new(); public Core.RuntimeClusterAdmissionHandoff pipeIDAdmissionHandoff = new(); public PipeControl pipeCtrl;
    internal Core.BundleProgressState decodedBundleProgressState; public byte pipelineBundleSlot; public bool bundleDecodedAndPacked = true;
    private readonly bool prepareSucceeds, contextCurrent, preserveProgress; private readonly int preparedCount, laneMode; private readonly byte eligibleLaneMask; private readonly byte nonScalarMask = 0x80; private readonly ulong sourceSerial;
    private readonly MainMemoryArea memory = new(); private readonly object packetWorkingEntries = new(), executionBundleSlots = new(); private readonly byte initialMask = 0xff;
    public int RejectCalls, PrepareCalls, DiscardCalls, ResetAdmissionCalls, InvalidateCalls, ResetCarrierCalls, ClearPlanCalls, SingleAdvanceCalls, BulkAdvanceCalls; private long _observedReplayRelevantMemoryEpoch;
    public Runner(bool prep, bool current, bool preserve, bool usesPacket, bool immutable, int count, int lane, ulong serial) {
      prepareSucceeds=prep; contextCurrent=current; preserveProgress=preserve; preparedCount=count; laneMode=lane; sourceSerial=serial; eligibleLaneMask=(byte)(lane==2?0:0x04);
      pipeIDAdmissionDecisionDraft.UsesIssuePacketAsExecutionSource=usesPacket; CpuInstructionTranslationOwner.HasImmutableInstructionMapping=immutable;
      pipeIDAdmissionHandoff.IssuePacket=new Core.BundleIssuePacket(count,lane); pipeIDAdmissionHandoff.DependencySummary=new object();
      decodedBundleProgressState=Core.BundleProgressState.CreateForCursor(0x1000,initialMask,1); pipelineBundleSlot=1;
    }
    private bool TryPrepareForegroundScalarIssue(ulong pc, object entries, object slots) { PrepareCalls++; return prepareSucceeds; }
    private bool IsFetchedDecodeContextCurrent() => contextCurrent;
    private MainMemoryArea GetBoundMainMemory() => memory;
    private bool PreserveProgressForSourceRefresh() => preserveProgress;
    private void DiscardUnpublishedDecodePreparation() { DiscardCalls++; }
    private void ResetDecodeAdmissionStateForBundle(ulong pc) { ResetAdmissionCalls++; }
    private void InvalidateAllVliwFetchState(Core.ReplayPhaseInvalidationReason reason) { InvalidateCalls++; }
    private void ResetCurrentDecodedBundleSlotCarrierState(ulong pc) { ResetCarrierCalls++; decodedBundleProgressState=Core.BundleProgressState.CreateEmpty(pc); pipelineBundleSlot=8; }
    private void ClearCurrentDerivedIssuePlan(ulong pc) { ClearPlanCalls++; }
    private void ReadCurrentDecodedBundleRuntimeState(out Core.DecodedBundleRuntimeState s) => s=new Core.DecodedBundleRuntimeState(0x35,sourceSerial);
    private byte ResolveExecutableNonScalarPhysicalLaneMask(Core.BundleIssuePacket packet, object? summary) => nonScalarMask;
    private int ResolveConsumedSlotCount(Core.BundleIssuePacket packet, byte mask) => preparedCount;
    private bool ShouldMaterializeIssuePacketLane(Core.BundleIssuePacket packet, byte lane, byte nonScalar) => (eligibleLaneMask & (1 << lane)) != 0;
    private void AdvanceBundleSlot() { SingleAdvanceCalls++; ConsumeOne(); }
    private void AdvanceBundleSlotByConsumedCount(Core.BundleIssuePacket packet, byte mask) { BulkAdvanceCalls++; for (int i=0;i<Math.Max(1,preparedCount);i++) ConsumeOne(); }
    private void ConsumeOne() { if (pipelineBundleSlot < 8) decodedBundleProgressState=decodedBundleProgressState.ConsumeSlot(pipelineBundleSlot); pipelineBundleSlot=decodedBundleProgressState.NextSlotIndex; }
    public DecodeStageResult RunCurrentOuter(ulong currentBundlePc = 0x1000) {
      {{outerBranch}}
    }
    public DecodeStageResult RunGoldenInline(ulong currentBundlePc = 0x1000) {
      {{goldenInline}}
    }
    public int[] Snapshot(DecodeStageResult result) => new[] { result.Kind, result.IssuedSlots, pipeID.Valid?1:0, pipeIF.Valid?1:0, pipeCtrl.MultiSlotDecodeAdvanceCount, (int)pipelineBundleSlot, (int)decodedBundleProgressState.RemainingMask, (int)decodedBundleProgressState.NextSlotIndex, (int)decodedBundleProgressState.ConsumedMask, (int)result.Pc, pipeID.MutableSource is null?0:1, pipeID.MutableSource is null?0:checked((int)pipeID.MutableSource.BundleSerial), pipeIDAdmissionHandoff.IssuePacket.GetPhysicalLane(2).MicroOp is Core.SysEventMicroOp fence && fence.FenceSourceContinuation is not null?1:0, RejectCalls, PrepareCalls, DiscardCalls, ResetAdmissionCalls, InvalidateCalls, ResetCarrierCalls, ClearPlanCalls, SingleAdvanceCalls, BulkAdvanceCalls, checked((int)memory.ReplayRelevantMutationEpoch) };
    {{commitMethod}}
    {{rejectMethod}}
  }
}
""";
