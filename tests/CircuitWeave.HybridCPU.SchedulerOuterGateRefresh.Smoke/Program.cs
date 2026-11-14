using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length is not (6 or 13))
{
    Console.Error.WriteLine("Usage: <SMT.cs> <Admission.cs> <MicroOpScheduler.cs> <IHardwareOccupancyInput.cs> <output-dir> <commit> [<SlotClassDefinitions.cs> <SlotClassCapacity.cs> <ReplayPhaseSubstrate.cs> <MicroOpScheduler.cs> <Admission.cs> <SMT.cs> <DeterministicLaneChooser.cs>]");
    return 2;
}

string[] sourcePaths = args[..4].Select(Path.GetFullPath).ToArray();
string output = Path.GetFullPath(args[4]);
string commit = args[5];
if (commit.Length != 40 || commit.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid source commit.");
Directory.CreateDirectory(output);
byte[][] sourceBytes = sourcePaths.Select(File.ReadAllBytes).ToArray();
string[] sourceHashes = sourceBytes.Select(Sha).ToArray();
string[] expectedHashes =
[
    "4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d",
    "6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25",
    "c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf",
    "fbf74223e62df20d1c74963925e063d25b00080deb5a3ffba15c2a008acc8e7d"
];
if (!sourceHashes.SequenceEqual(expectedHashes, StringComparer.Ordinal))
    throw new InvalidDataException("Selected active ISE bytes changed; refresh the audited source projection before use.");
ValidateSourceProjection(sourceBytes);

HwToolchainIdentity toolchain = new("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
HwValidatedDesign validated = BuildDesign(sourcePaths, sourceHashes, commit, toolchain);
byte[] hwir = new CanonicalHwirSerializer().Serialize(validated);
File.WriteAllBytes(Path.Combine(output, "scheduler-outer-gate-refresh.hwir.json"), hwir);
HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(validated,
    new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
File.WriteAllText(Path.Combine(output, "scheduler-outer-gate-refresh.mlir"), mlir.Text, new UTF8Encoding(false));

List<Scenario> scenarios = Model.BuildScenarios();
PortSpec[] inputs = PortLayout.Inputs;
PortSpec[] outputs = PortLayout.Outputs;
string vectorsPath = Path.Combine(output, "scheduler-outer-gate-vectors.hex");
using (StreamWriter writer = new(vectorsPath, false, new UTF8Encoding(false)))
{
    foreach (Scenario scenario in scenarios)
    {
        Outcome expected = Model.Evaluate(scenario);
        writer.Write(Helpers.Pack(inputs, scenario.ToMap()).ToString("x" + ((PortLayout.InputWidth + 3) / 4), System.Globalization.CultureInfo.InvariantCulture));
        writer.Write(' ');
        writer.WriteLine(Helpers.Pack(outputs, expected.ToMap()).ToString("x" + ((PortLayout.OutputWidth + 3) / 4), System.Globalization.CultureInfo.InvariantCulture));
    }
}
File.WriteAllText(Path.Combine(output, "scheduler-outer-gate-refresh.tb.sv"), Helpers.BuildTestbench(scenarios.Count), new UTF8Encoding(false));
object? classProjection = null;
if (args.Length == 13)
{
    string[] classPaths = args[6..13].Select(Path.GetFullPath).ToArray();
    byte[][] classBytes = classPaths.Select(File.ReadAllBytes).ToArray();
    string[] classHashes = classBytes.Select(Sha).ToArray();
    string[] expectedClassHashes =
    [
        "489edf25fe528393aba2e298c259e7929f59260430b4946ccea4c713065d9ff1",
        "54dcc1597997bab5fbea400c2f2ab61f2da750b29db5592e2048a05adc49ade1",
        "d65e7306e12ef18b9dd7171f6df796fa3cb1a6165a9835a5f6bb29dbbb66a1c8",
        "c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf",
        "6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25",
        "4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d",
        "7bb9602c10dc8dde50793cbe0c2f49f8cda7dd4779ba3f7757446be5894a4f28"
    ];
    if (!classHashes.SequenceEqual(expectedClassHashes, StringComparer.Ordinal))
        throw new InvalidDataException("Selected active class-admission ISE bytes changed; refresh the audited source projection before use.");
    ValidateClassSourceProjection(classBytes);
    ValidateLaneChooserSourceProjection(classBytes[6]);
    List<ClassScenario> classCases = ClassAdmissionModel.BuildCases();
    ClassAdmissionModel.AssertDirectedCases(classCases);
    string classVectorsPath = Path.Combine(output, "scheduler-class-admission-vectors.json");
    var classRows = classCases.Select((scenario, index) => new { caseIndex = index, input = scenario, expected = ClassAdmissionModel.Evaluate(scenario) }).ToArray();
    File.WriteAllText(classVectorsPath, JsonSerializer.Serialize(classRows, new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
    classProjection = new
    {
        schema = "circuitweave.hybridcpu-scheduler-class-admission/v1",
        status = "source-bounded-class-admission-reference-model",
        cases = classCases.Count,
        source = classPaths.Select((p, i) => new { path = p, sha256 = classHashes[i] }).ToArray(),
        sourceMemberIds = new[]
        {
            "YAKSys_Hybrid_CPU.Core.SlotClassLaneMap.GetLaneMask",
            "YAKSys_Hybrid_CPU.Core.SlotClassLaneMap.GetAliasedClasses",
            "YAKSys_Hybrid_CPU.Core.SlotClassCapacityState.HasFreeCapacity",
            "YAKSys_Hybrid_CPU.Core.SlotClassCapacityState.GetFreeCapacity",
            "YAKSys_Hybrid_CPU.Core.SlotClassCapacityState.IncrementOccupancy",
            "YAKSys_Hybrid_CPU.Core.ClassCapacityTemplate.IsCompatibleWith",
            "YAKSys_Hybrid_CPU.Core.TemplateBudget.GetRemaining",
            "YAKSys_Hybrid_CPU.Core.TemplateBudget.Decrement",
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.ClassTemplateAdmissionState.TryConsumeFastPathBudget",
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PrepareClassTemplateAdmissionState",
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryClassAdmission",
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt",
            "YAKSys_Hybrid_CPU.Core.DeterministicLaneChooser.SelectWithReplayHint",
            "YAKSys_Hybrid_CPU.Core.DeterministicLaneChooser.SelectLowestFree",
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryMaterializeLane"
        },
        vectorSha256 = Sha(File.ReadAllBytes(classVectorsPath)),
        independentOracle = new { implementation = "standalone class-capacity/template state transition model", cases = classCases.Count,
            directedCases = new[] { "failed legality consumes template fast-path budget without occupancy change", "accepted class injection exhausts live class capacity", "DMA/MatrixTile alias permits stage A but physical lane conflict blocks commit", "Branch/System alias blocks fallback capacity", "Unclassified bypasses class-capacity gate", "typed-slot disabled bypasses class state update", "template compatibility and domain/replay miss fall back to live capacity", "HardPinned uses exact lane", "ClassFlexible reuses an available replay lane hint", "opportunistic lane selection obeys stable donor mask" } },
        limitations = new[] { "Replay legality and outer-cap gates remain explicit per-attempt inputs.", "Lane selection is modeled and source-pinned, but is not composed into candidate HWIR/RTL and does not establish cycle-level replay state.", "Commit increments class and lane occupancy only in typed-slot mode, matching the active SMT typed path." }
    };
}
var receipt = new
{
    schema = "circuitweave.hybridcpu-scheduler-outer-gate-refresh/v1",
    status = "source-bounded-combinational-candidate",
    cases = scenarios.Count,
    source = sourcePaths.Select((p, i) => new { path = p, sha256 = sourceHashes[i] }).ToArray(),
    sourceMemberIds = new[]
    {
        "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt",
        "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.TryPassOuterCap",
        "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PrepareProjectedMemoryIssuePass",
        "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.InitializeProjectedOutstandingMemoryState",
        "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.ConsumeProjectedMemoryIssueStateIfNeeded",
        "YAKSys_Hybrid_CPU.Core.Memory.HardwareOccupancySnapshot128.GetMemoryBudgetForBank",
        "YAKSys_Hybrid_CPU.Core.Memory.HardwareOccupancySnapshot128.GetReadBudgetForBank",
        "YAKSys_Hybrid_CPU.Core.Memory.HardwareOccupancySnapshot128.GetWriteBudgetForBank"
    },
    candidate = new { validated.CanonicalDigest, sourceBoundHwirSha256 = Sha(hwir), mlirSha256 = Sha(Encoding.UTF8.GetBytes(mlir.Text)), vectorSha256 = Sha(File.ReadAllBytes(vectorsPath)), inputBits = PortLayout.InputWidth, outputBits = PortLayout.OutputWidth, outputCount = outputs.Length },
    independentOracle = new { implementation = "separate C# source-rule projection over explicit four-attempt inputs", rows = scenarios.Count, adversarialCases = new[] { "first accepted load reaches VT scoreboard capacity; third attempt rejected", "first accepted load consumes final issue budget; later memory attempt rejected", "non-memory acceptance holds all projected memory state", "reject holds all projected state", "same-bank store conflict after accepted store", "per-bank read budget exhaustion with global budget remaining", "out-of-range bank bypasses per-bank budget but consumes shared budget" } },
    classAdmissionProjection = classProjection,
    limitations = new[] { "No clock/reset/physical RAM timing is modeled.", "Candidate ordering and source ClassCapacity/legality/lane decisions remain explicit inputs.", "Bank-pending query and initial scoreboard/hardware occupancy are external snapshots.", "No full scheduler or Processor equivalence claim." }
};
File.WriteAllText(Path.Combine(output, "source-projection-receipt.json"), JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", modules = validated.Design.Modules.Count, nodes = validated.Design.Modules.Sum(m => m.Nodes.Count), inputBits = PortLayout.InputWidth, outputBits = PortLayout.OutputWidth, cases = scenarios.Count, canonicalHwirSha256 = validated.CanonicalDigest, outputs = output }));
return 0;

static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

static void ValidateSourceProjection(byte[][] bytes)
{
    string Decode(int i) => new UTF8Encoding(false, true).GetString(bytes[i]);
    SyntaxNode Parse(int i)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText(Decode(i)).GetRoot();
        if (root.ContainsDiagnostics) throw new InvalidDataException("Pinned C# source has syntax diagnostics.");
        return root;
    }
    static string Tokens(SyntaxNode node) => string.Join(" ", node.DescendantTokens().Select(t => t.ValueText));
    SyntaxNode smt = Parse(0);
    SyntaxNode admission = Parse(1);
    SyntaxNode scheduler = Parse(2);
    SyntaxNode occupancy = Parse(3);
    string outer = Tokens(admission.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "TryPassOuterCap"));
    string consume = Tokens(admission.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ConsumeProjectedMemoryIssueStateIfNeeded"));
    string initialize = Tokens(admission.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "InitializeProjectedOutstandingMemoryState"));
    string prepare = Tokens(admission.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "PrepareProjectedMemoryIssuePass"));
    string pack = Tokens(smt.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "PackBundleIntraCoreSmt"));
    string snapshot = Tokens(occupancy);
    string schedulerFields = Tokens(scheduler);
    string[] exactGateChecks = ["SuppressLsu", "HasProjectedOutstandingMemoryCapacity", "IsBankPendingForVT", "HasBundleLocalOutstandingStoreBankPending", "HasHardwareMemoryBudget", "SpeculationBudgetEnabled", "_speculationBudget <= 0"];
    if (exactGateChecks.Any(term => !outer.Contains(term, StringComparison.Ordinal))) throw new InvalidDataException("Outer gate source projection changed.");
    string[] exactStateUpdates = ["IncrementProjectedOutstandingMemoryCount", "_remainingHardwareMemoryIssueBudget --", "_remainingHardwareLoadIssueBudget --", "_remainingHardwareStoreIssueBudget --", "IncrementConsumedHardwareMemoryBudget", "IncrementConsumedHardwareLoadBudget", "IncrementConsumedHardwareStoreBudget", "MarkBundleLocalOutstandingStoreBank"];
    if (exactStateUpdates.Any(term => !consume.Contains(term, StringComparison.Ordinal))) throw new InvalidDataException("Projected state transition source changed.");
    if (!initialize.Contains("GetOutstandingMemoryCount", StringComparison.Ordinal) || !initialize.Contains("GetFreeSmtScoreboardSlotCount", StringComparison.Ordinal) || !initialize.Contains("SaturateScoreboardCount", StringComparison.Ordinal) ||
        !prepare.Contains("_hardwareOccupancySnapshot . MemoryIssueBudget", StringComparison.Ordinal) || !prepare.Contains("ReadIssueBudget", StringComparison.Ordinal) || !prepare.Contains("WriteIssueBudget", StringComparison.Ordinal))
        throw new InvalidDataException("Initial state source projection changed.");
    if (!pack.Contains("TryClassAdmission", StringComparison.Ordinal) || !pack.Contains("TryMaterializeLane", StringComparison.Ordinal) || !pack.Contains("RefreshSmtAfterMutation", StringComparison.Ordinal) || !pack.Contains("ConsumeProjectedMemoryIssueStateIfNeeded", StringComparison.Ordinal))
        throw new InvalidDataException("Admission and commit order source changed.");
    if (!snapshot.Contains("GetMemoryBudgetForBank", StringComparison.Ordinal) || !snapshot.Contains("GetReadBudgetForBank", StringComparison.Ordinal) || !snapshot.Contains("GetWriteBudgetForBank", StringComparison.Ordinal) ||
        !snapshot.Contains("bankBudgetAtLeastTwoMask", StringComparison.Ordinal) || !snapshot.Contains("bankBudgetAtLeastOneMask", StringComparison.Ordinal))
        throw new InvalidDataException("Snapshot bank budget source projection changed.");
    if (!schedulerFields.Contains("SCOREBOARD_SLOTS = 8", StringComparison.Ordinal) || !schedulerFields.Contains("SMT_WAYS = 4", StringComparison.Ordinal))
        throw new InvalidDataException("SMT width or scoreboard depth changed.");
}

static void ValidateClassSourceProjection(byte[][] bytes)
{
    SyntaxNode Parse(int i)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText(new UTF8Encoding(false, true).GetString(bytes[i])).GetRoot();
        if (root.ContainsDiagnostics) throw new InvalidDataException("Pinned class-admission C# source has syntax diagnostics.");
        return root;
    }
    static string Tokens(SyntaxNode node) => string.Join(" ", node.DescendantTokens().Select(t => t.ValueText));
    static string Method(SyntaxNode root, string name) => Tokens(root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name));
    SyntaxNode definitions = Parse(0), capacity = Parse(1), replay = Parse(2), scheduler = Parse(3), admission = Parse(4), smt = Parse(5);
    string laneMask = Method(definitions, "GetLaneMask"), aliases = Method(definitions, "GetAliasedClasses");
    string hasFree = Method(capacity, "HasFreeCapacity"), free = Method(capacity, "GetFreeCapacity");
    string increment = Method(capacity, "IncrementOccupancy"), initialize = Method(capacity, "InitializeFromLaneMap");
    string compatible = Method(replay, "IsCompatibleWith"), remaining = Method(replay, "GetRemaining"), decrement = Method(replay, "Decrement");
    string fastPath = Tokens(scheduler.DescendantNodes().OfType<StructDeclarationSyntax>().Single(t => t.Identifier.ValueText == "ClassTemplateAdmissionState")
        .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "TryConsumeFastPathBudget"));
    string prepare = Method(scheduler, "PrepareClassTemplateAdmissionState");
    string capture = Method(scheduler, "CaptureClassTemplate");
    string admissionMethod = Method(admission, "TryClassAdmission");
    string materialize = Method(admission, "TryMaterializeLane");
    string pack = Method(smt, "PackBundleIntraCoreSmt");
    string laneTokens = Tokens(definitions.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "SlotClass"));
    string[] required = ["AluClass = 0", "LsuClass = 1", "DmaStreamClass = 2", "BranchControl = 3", "SystemSingleton = 4", "MatrixTileStreamClass = 5", "Unclassified = 7"];
    if (required.Any(token => !laneTokens.Contains(token, StringComparison.Ordinal)) ||
        !laneMask.Contains("AluMask", StringComparison.Ordinal) || !laneMask.Contains("MatrixTileStreamMask", StringComparison.Ordinal) ||
        !laneMask.Contains("BranchMask", StringComparison.Ordinal) || !aliases.Contains("DmaStreamClass", StringComparison.Ordinal) ||
        !aliases.Contains("MatrixTileStreamClass", StringComparison.Ordinal) || !aliases.Contains("BranchControl", StringComparison.Ordinal) ||
        !aliases.Contains("SystemSingleton", StringComparison.Ordinal))
        throw new InvalidDataException("Slot-class numeric IDs, masks, or alias map changed.");
    string[] capacityTerms = ["GetFreeCapacity", "free <= 0", "GetAliasedClasses", "GetOccupied", "aliasedOccupied > 0"];
    if (capacityTerms.Any(term => !hasFree.Contains(term, StringComparison.Ordinal)) ||
        !free.Contains("AluTotal - AluOccupied", StringComparison.Ordinal) ||
        !increment.Contains("MatrixTileStreamOccupied ++", StringComparison.Ordinal) ||
        !initialize.Contains("GetClassCapacity", StringComparison.Ordinal))
        throw new InvalidDataException("Class capacity or alias-aware fallback changed.");
    if (!compatible.Contains("GetFreeCapacity", StringComparison.Ordinal) || !compatible.Contains("AluFree", StringComparison.Ordinal) ||
        !remaining.Contains("_matrixTileStreamRemaining", StringComparison.Ordinal) ||
        !decrement.Contains("_matrixTileStreamRemaining --", StringComparison.Ordinal) ||
        !fastPath.Contains("_templateBudget . Decrement", StringComparison.Ordinal) ||
        !prepare.Contains("_classTemplateValid", StringComparison.Ordinal) || !prepare.Contains("_currentReplayPhase . IsActive", StringComparison.Ordinal) ||
        !prepare.Contains("_classCapacityTemplate . IsCompatibleWith", StringComparison.Ordinal) ||
        !capture.Contains("new ClassCapacityTemplate ( _classCapacity )", StringComparison.Ordinal))
        throw new InvalidDataException("Class template initialization, compatibility, or mutable budget changed.");
    int budgetConsumeAt = admissionMethod.IndexOf("TryConsumeFastPathBudget", StringComparison.Ordinal);
    int legalityAt = admissionMethod.IndexOf("EvaluateSmtLegality", StringComparison.Ordinal);
    int outerAt = admissionMethod.IndexOf("TryPassOuterCap", StringComparison.Ordinal);
    int classFreeAt = admissionMethod.IndexOf("HasFreeCapacity", StringComparison.Ordinal);
    if (budgetConsumeAt < 0 || legalityAt <= budgetConsumeAt || outerAt <= legalityAt || classFreeAt <= budgetConsumeAt)
        throw new InvalidDataException("Class A1 / fallback / legality / outer gate order changed.");
    int classAdmissionAt = pack.IndexOf("TryClassAdmission", StringComparison.Ordinal);
    int laneAt = pack.IndexOf("TryMaterializeLane", StringComparison.Ordinal);
    int occupancyAt = pack.IndexOf("IncrementOccupancy", StringComparison.Ordinal);
    if (classAdmissionAt < 0 || laneAt <= classAdmissionAt || occupancyAt <= laneAt ||
        !pack.Contains("TypedSlotEnabled", StringComparison.Ordinal) || !pack.Contains("CaptureClassTemplate", StringComparison.Ordinal))
        throw new InvalidDataException("SMT admission, lane, commit occupancy, or template capture order changed.");
    string[] laneTerms = ["HardPinned", "LaneId . TryCreate", "PinnedLaneId", "bundleOccupancy", "permittedLanes", "GetLaneMask", "StableDonorMask", "SelectWithReplayHint"];
    if (laneTerms.Any(term => !materialize.Contains(term, StringComparison.Ordinal)))
        throw new InvalidDataException("Lane materialization source projection changed.");
}

static void ValidateLaneChooserSourceProjection(byte[] bytes)
{
    SyntaxNode root = CSharpSyntaxTree.ParseText(new UTF8Encoding(false, true).GetString(bytes)).GetRoot();
    if (root.ContainsDiagnostics) throw new InvalidDataException("Pinned lane-chooser source has syntax diagnostics.");
    static string Tokens(SyntaxNode node) => string.Join(" ", node.DescendantTokens().Select(t => t.ValueText));
    string lowest = Tokens(root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "SelectLowestFree"));
    string replay = Tokens(root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "SelectWithReplayHint"));
    if (!lowest.Contains("TrailingZeroCount", StringComparison.Ordinal) || !lowest.Contains("freeLanes == 0", StringComparison.Ordinal) ||
        !replay.Contains("replayActive", StringComparison.Ordinal) || !replay.Contains("previousLane", StringComparison.Ordinal) ||
        !replay.Contains("freeLanes == 0", StringComparison.Ordinal) || !replay.Contains("TrailingZeroCount", StringComparison.Ordinal))
        throw new InvalidDataException("Replay-aware deterministic lane selection source projection changed.");
}

static HwValidatedDesign BuildDesign(string[] paths, string[] hashes, string commit, HwToolchainIdentity toolchain)
{
    Graph g = new();
    HwBitVectorType u1 = new(1), u2 = new(2), u4 = new(4), u5 = new(5), u8 = new(8), u16 = new(16), u32 = new(32), u64 = new(64);
    string id = Sha(Encoding.UTF8.GetBytes(string.Join('|', hashes)));
    MethodDeclarationSyntax packMethod = CSharpSyntaxTree.ParseText(File.ReadAllText(paths[0], new UTF8Encoding(false, true))).GetRoot()
        .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "PackBundleIntraCoreSmt");
    FileLinePositionSpan packSpan = packMethod.Identifier.GetLocation().GetLineSpan();
    HwSourceOrigin origin = new("HybridCPU-v2", commit, "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs", "HybridCPU_ISE", "YAKSys_Hybrid_CPU.Core.MicroOpScheduler", "PackBundleIntraCoreSmt", id, HwSourceRole.Primary, packSpan.StartLinePosition.Line + 1, packSpan.StartLinePosition.Character + 1);
    void P(string name, HwPortDirection direction, HwBitVectorType type) => g.Ports.Add(new(name, direction, type));
    P("suppress_lsu", HwPortDirection.Input, u1); P("spec_enabled", HwPortDirection.Input, u1); P("spec_budget_zero", HwPortDirection.Input, u1); P("owner_valid", HwPortDirection.Input, u1); P("owner_vt", HwPortDirection.Input, u2);
    for (int vt = 0; vt < 4; vt++) { P($"live_count{vt}", HwPortDirection.Input, u4); P($"free_slots{vt}", HwPortDirection.Input, u4); }
    P("memory_issue_budget", HwPortDirection.Input, u8); P("read_issue_budget", HwPortDirection.Input, u8); P("write_issue_budget", HwPortDirection.Input, u8);
    foreach (string n in new[] { "mem_one_mask", "mem_two_mask", "read_one_mask", "read_two_mask", "write_one_mask", "write_two_mask" }) P(n, HwPortDirection.Input, u16);
    for (int seed = 0; seed < 8; seed++)
    {
        foreach (string n in new[] { "present", "is_loadstore", "is_load", "is_store" }) P($"seed{seed}_{n}", HwPortDirection.Input, u1);
        P($"seed{seed}_vt", HwPortDirection.Input, u2); P($"seed{seed}_bank", HwPortDirection.Input, u32);
    }
    for (int c = 0; c < 4; c++)
    {
        foreach (string n in new[] { "present", "is_memory", "is_loadstore", "is_load", "is_store", "bank_nonnegative", "bank_pending", "class_capacity_ok", "legality_allowed", "lane_available" }) P($"c{c}_{n}", HwPortDirection.Input, u1);
        P($"c{c}_vt", HwPortDirection.Input, u2); P($"c{c}_bank", HwPortDirection.Input, u32);
    }
    for (int c = 0; c < 4; c++)
    {
        P($"c{c}_outer_allowed", HwPortDirection.Output, u1); P($"c{c}_reject_scoreboard", HwPortDirection.Output, u1);
        P($"c{c}_reject_bank_pending", HwPortDirection.Output, u1); P($"c{c}_reject_hardware_budget", HwPortDirection.Output, u1);
        P($"c{c}_reject_speculation_budget", HwPortDirection.Output, u1); P($"c{c}_duplicate_vt", HwPortDirection.Output, u1); P($"c{c}_accepted", HwPortDirection.Output, u1);
    }
    for (int vt = 0; vt < 4; vt++) P($"final_projected_count{vt}", HwPortDirection.Output, u4);
    P("final_memory_issue_budget", HwPortDirection.Output, u8); P("final_read_issue_budget", HwPortDirection.Output, u8); P("final_write_issue_budget", HwPortDirection.Output, u8); P("final_store_bank_mask", HwPortDirection.Output, u16);

    string Const(string stem, HwBitVectorType t, ulong value) => g.Const(stem + "_" + t.Width + "_" + value.ToString("x"), t, value, origin);
    string zero1 = Const("zero", u1, 0), one1 = Const("one", u1, 1), zero2 = Const("zero", u2, 0), one2 = Const("one", u2, 1), two2 = Const("two", u2, 2), three2 = Const("three", u2, 3);
    string zero4 = Const("zero", u4, 0), one4 = Const("one", u4, 1), eight4 = Const("eight", u4, 8), zero5 = Const("zero", u5, 0), eight5 = Const("eight", u5, 8);
    string zero8 = Const("zero", u8, 0), one8 = Const("one", u8, 1), zero16 = Const("zero", u16, 0);
    string one32 = Const("one", u32, 1), two32 = Const("two", u32, 2), three32 = Const("three", u32, 3), allOnes32 = Const("all_ones", u32, uint.MaxValue), sixteen32 = Const("sixteen", u32, 16);
    string Not(string stem, string x) => g.Op(stem, "xor", [x, one1], u1, origin);
    string And(string stem, string a, string b) => g.Op(stem, "and", [a, b], u1, origin);
    string Or(string stem, string a, string b) => g.Op(stem, "or", [a, b], u1, origin);
    string Eq(string stem, string a, string b, HwBitVectorType t) => g.Op(stem, "eq", [a, b], u1, origin);
    string Ult(string stem, string a, string b, HwBitVectorType t)
    {
        string left = a, right = b;
        if (t.Width != 64)
        {
            left = g.Op(stem + "_lhs_zext", "zext", [a], u64, origin);
            right = g.Op(stem + "_rhs_zext", "zext", [b], u64, origin);
        }
        return g.Op(stem, "ult64", [left, right], u1, origin);
    }
    string Mux(string stem, string sel, string yes, string no, HwBitVectorType t) => g.Mux(stem, sel, yes, no, t, origin);
    string OrMany(string stem, IEnumerable<string> terms)
    {
        string[] array = terms.ToArray(); if (array.Length == 0) return zero1;
        string value = array[0]; for (int i = 1; i < array.Length; i++) value = g.Op($"{stem}_{i}", "or", [value, array[i]], u1, origin); return value;
    }
    string SelectVT(string stem, string[] values, string vtSignal, HwBitVectorType type)
    {
        string selected = values[0];
        for (int vt = 1; vt < 4; vt++) selected = Mux($"{stem}_sel{vt}", Eq($"{stem}_eq{vt}", vtSignal, Const("vt", u2, (ulong)vt), u2), values[vt], selected, type);
        return selected;
    }
    string DynamicMaskBit(string stem, string mask, string bank)
    {
        string wide = g.Op(stem + "_wide", "zext", [mask], u32, origin);
        string shifted = g.Op(stem + "_shifted", "lshr32_mask5", [wide, bank], u32, origin);
        string bit = g.Op(stem + "_bit", "and", [shifted, one32], u32, origin);
        return Not(stem + "_is_set", Eq(stem + "_zero", bit, Const("zero", u32, 0), u32));
    }
    string BudgetFromMasks(string stem, string oneMask, string twoMask, string bank)
    {
        string two = DynamicMaskBit(stem + "_two", twoMask, bank), one = DynamicMaskBit(stem + "_one", oneMask, bank);
        return Mux(stem + "_budget", two, two2, Mux(stem + "_one_budget", one, one2, zero2, u2), u2);
    }
    string ConsumedFromPacked(string stem, string packed, string bank)
    {
        string shift = g.Op(stem + "_shift", "mul", [bank, two32], u32, origin);
        string shifted = g.Op(stem + "_shifted", "lshr32_mask5", [packed, shift], u32, origin);
        string field = g.Op(stem + "_field", "and", [shifted, three32], u32, origin);
        return g.Op(stem + "_trunc", "trunc", [field], u2, origin);
    }
    string IncrementPacked(string stem, string packed, string bank, string bankValid, string consume)
    {
        string shift = g.Op(stem + "_shift", "mul", [bank, two32], u32, origin);
        string shifted = g.Op(stem + "_old_shifted", "lshr32_mask5", [packed, shift], u32, origin);
        string field = g.Op(stem + "_old_field", "and", [shifted, three32], u32, origin);
        string below3 = Ult(stem + "_below3", field, three32, u32);
        string inc = g.Op(stem + "_increment", "add", [field, one32], u32, origin);
        string fieldMask = g.Op(stem + "_field_mask", "shl32_mask5", [three32, shift], u32, origin);
        string clearMask = g.Op(stem + "_clear_mask", "xor", [allOnes32, fieldMask], u32, origin);
        string cleared = g.Op(stem + "_cleared", "and", [packed, clearMask], u32, origin);
        string newField = g.Op(stem + "_new_field", "shl32_mask5", [inc, shift], u32, origin);
        string combined = g.Op(stem + "_combined", "or", [cleared, newField], u32, origin);
        string update = And(stem + "_update", consume, And(stem + "_valid", bankValid, below3));
        return Mux(stem + "_next", update, combined, packed, u32);
    }
    string[] currentCounts = new string[4], capacities = new string[4];
    for (int vt = 0; vt < 4; vt++)
    {
        string count = $"live_count{vt}", free = $"free_slots{vt}";
        string countGe8 = Not($"init_count_ge8_{vt}", Ult($"init_count_lt8_{vt}", count, eight4, u4));
        currentCounts[vt] = Mux($"initial_count_{vt}", countGe8, eight4, count, u4);
        string count5 = g.Op($"init_count_zext_{vt}", "zext", [count], u5, origin);
        string free5 = g.Op($"init_free_zext_{vt}", "zext", [free], u5, origin);
        string sum = g.Op($"init_capacity_sum_{vt}", "add", [count5, free5], u5, origin);
        string sumLt8 = Ult($"init_capacity_lt8_{vt}", sum, eight5, u5);
        string sum4 = g.Op($"init_capacity_trunc_{vt}", "trunc", [sum], u4, origin);
        capacities[vt] = Mux($"initial_capacity_{vt}", sumLt8, sum4, eight4, u4);
    }
    string memConsumed = Const("mem_consumed", u32, 0), readConsumed = Const("read_consumed", u32, 0), writeConsumed = Const("write_consumed", u32, 0);
    string currentMemIssue = "memory_issue_budget", currentReadIssue = "read_issue_budget", currentWriteIssue = "write_issue_budget", currentStoreMask = zero16;
    for (int seed = 0; seed < 8; seed++)
    {
        string sp = $"seed{seed}_", bank = sp + "bank", vt = sp + "vt";
        string consume = And(sp + "consume_loadstore", sp + "present", sp + "is_loadstore");
        string totalAvail = Not(sp + "total_available", Eq(sp + "total_zero", currentMemIssue, zero8, u8));
        currentMemIssue = Mux(sp + "total_next", And(sp + "total_dec", consume, totalAvail), g.Op(sp + "total_sub", "sub", [currentMemIssue, one8], u8, origin), currentMemIssue, u8);
        string readAvail = Not(sp + "read_available", Eq(sp + "read_zero", currentReadIssue, zero8, u8));
        currentReadIssue = Mux(sp + "read_next", And(sp + "read_dec", consume, And(sp + "is_load_dec", sp + "is_load", readAvail)), g.Op(sp + "read_sub", "sub", [currentReadIssue, one8], u8, origin), currentReadIssue, u8);
        string writeAvail = Not(sp + "write_available", Eq(sp + "write_zero", currentWriteIssue, zero8, u8));
        currentWriteIssue = Mux(sp + "write_next", And(sp + "write_dec", consume, And(sp + "is_store_dec", sp + "is_store", writeAvail)), g.Op(sp + "write_sub", "sub", [currentWriteIssue, one8], u8, origin), currentWriteIssue, u8);
        string bankInRange = Ult(sp + "bank_lt16", bank, sixteen32, u32);
        memConsumed = IncrementPacked(sp + "mem_consumed", memConsumed, bank, bankInRange, consume);
        readConsumed = IncrementPacked(sp + "read_consumed", readConsumed, bank, bankInRange, And(sp + "read_consume", consume, sp + "is_load"));
        writeConsumed = IncrementPacked(sp + "write_consumed", writeConsumed, bank, bankInRange, And(sp + "write_consume", consume, sp + "is_store"));
        string storeCommit = And(sp + "store_commit", consume, sp + "is_store");
        string onehotWide = g.Op(sp + "store_onehot_wide", "shl32_mask5", [one32, bank], u32, origin);
        string onehot = g.Op(sp + "store_onehot", "trunc", [onehotWide], u16, origin);
        currentStoreMask = Mux(sp + "store_mask_next", And(sp + "store_mask_update", storeCommit, bankInRange), g.Op(sp + "store_mask_or", "or", [currentStoreMask, onehot], u16, origin), currentStoreMask, u16);
        for (int v = 0; v < 4; v++)
        {
            string match = Eq(sp + $"vt{v}_match", vt, Const("vt", u2, (ulong)v), u2);
            string update = And(sp + $"vt{v}_update", consume, match);
            string below8 = Ult(sp + $"vt{v}_below8", currentCounts[v], eight4, u4);
            string increment = g.Op(sp + $"vt{v}_inc", "add", [currentCounts[v], one4], u4, origin);
            currentCounts[v] = Mux(sp + $"vt{v}_next", And(sp + $"vt{v}_inc_gate", update, below8), increment, currentCounts[v], u4);
        }
    }
    string[] duplicateInputs = new string[4];

    for (int c = 0; c < 4; c++)
    {
        string pre = $"c{c}_", vt = pre + "vt", bank = pre + "bank", memory = pre + "is_memory", loadStore = pre + "is_loadstore", isLoad = pre + "is_load", isStore = pre + "is_store";
        string bankInRange = Ult(pre + "bank_lt16", bank, sixteen32, u32);
        string countNow = SelectVT(pre + "count", currentCounts, vt, u4), capacity = SelectVT(pre + "capacity", capacities, vt, u4);
        string hasCapacity = Ult(pre + "has_capacity", countNow, capacity, u4);
        string suppress = And(pre + "suppressed", "suppress_lsu", memory);
        string scoreboardReject = Or(pre + "scoreboard_reject", suppress, And(pre + "capacity_reject", memory, Not(pre + "no_capacity", hasCapacity)));
        string bankPendingReject = And(pre + "bank_pending_reject", memory, And(pre + "bank_nonnegative_gate", pre + "bank_nonnegative", pre + "bank_pending"));
        string selectedStorePending = DynamicMaskBit(pre + "store_pending_selected", currentStoreMask, bank);
        string localStoreReject = And(pre + "store_local_reject", isStore, And(pre + "bank_nonnegative_local", pre + "bank_nonnegative", And(pre + "bank_valid_local", bankInRange, selectedStorePending)));
        string bankReject = Or(pre + "bank_reject", bankPendingReject, localStoreReject);

        string selectedMemBudget = BudgetFromMasks(pre + "mem_budget_select", "mem_one_mask", "mem_two_mask", bank);
        string selectedMemConsumed = ConsumedFromPacked(pre + "mem_consumed_select", memConsumed, bank);
        string memBankAvailable = Ult(pre + "mem_bank_avail", selectedMemConsumed, selectedMemBudget, u2);
        string memBankPass = Mux(pre + "mem_bank_gate", bankInRange, memBankAvailable, one1, u1);
        string totalAvailable = Not(pre + "total_budget_avail", Eq(pre + "total_budget_zero", currentMemIssue, zero8, u8));
        string sharedPass = And(pre + "shared_budget_pass", totalAvailable, memBankPass);

        string selectedReadBudget = BudgetFromMasks(pre + "read_budget_select", "read_one_mask", "read_two_mask", bank);
        string selectedReadConsumed = ConsumedFromPacked(pre + "read_consumed_select", readConsumed, bank);
        string readBankAvailable = Ult(pre + "read_bank_avail", selectedReadConsumed, selectedReadBudget, u2);
        string readBankPass = Mux(pre + "read_bank_gate", bankInRange, readBankAvailable, one1, u1);
        string readGlobalPass = Not(pre + "read_global_avail", Eq(pre + "read_global_zero", currentReadIssue, zero8, u8));
        string readPass = And(pre + "read_pass", readGlobalPass, readBankPass);

        string selectedWriteBudget = BudgetFromMasks(pre + "write_budget_select", "write_one_mask", "write_two_mask", bank);
        string selectedWriteConsumed = ConsumedFromPacked(pre + "write_consumed_select", writeConsumed, bank);
        string writeBankAvailable = Ult(pre + "write_bank_avail", selectedWriteConsumed, selectedWriteBudget, u2);
        string writeBankPass = Mux(pre + "write_bank_gate", bankInRange, writeBankAvailable, one1, u1);
        string writeGlobalPass = Not(pre + "write_global_avail", Eq(pre + "write_global_zero", currentWriteIssue, zero8, u8));
        string writePass = And(pre + "write_pass", writeGlobalPass, writeBankPass);
        string directionPass = Mux(pre + "direction", isLoad, readPass, Mux(pre + "direction_store", isStore, writePass, one1, u1), u1);
        string hardwarePass = Mux(pre + "not_loadstore", loadStore, And(pre + "memory_budget_all", sharedPass, directionPass), one1, u1);
        string hardwareReject = And(pre + "hardware_reject", loadStore, Not(pre + "hardware_fail", hardwarePass));

        string ownerEqual = Eq(pre + "owner_equal", vt, "owner_vt", u2);
        string isCrossThread = And(pre + "cross_thread", "owner_valid", Not(pre + "owner_diff", ownerEqual));
        string speculative = And(pre + "speculative_memory", memory, And(pre + "spec_enabled_gate", "spec_enabled", And(pre + "cross_thread_gate", isCrossThread, "spec_budget_zero")));
        string anyReject = OrMany(pre + "any_reject", [scoreboardReject, bankReject, hardwareReject, speculative]);
        string outerAllowed = Not(pre + "outer_allowed_value", anyReject);

        string priorSame = c == 0 ? zero1 : OrMany(pre + "duplicate_or", Enumerable.Range(0, c).Select(prev => And(pre + $"duplicate_match{prev}", duplicateInputs[prev], Eq(pre + $"same_vt{prev}", vt, $"c{prev}_vt", u2))));
        string classAndLegal = And(pre + "class_legal", pre + "class_capacity_ok", pre + "legality_allowed");
        string stageA = And(pre + "stage_a", pre + "present", And(pre + "not_duplicate", Not(pre + "duplicate_not", priorSame), And(pre + "class_legal_gate", classAndLegal, And(pre + "outer_gate", outerAllowed, pre + "lane_available"))));
        string accepted = stageA;
        duplicateInputs[c] = accepted;
        g.Drive(pre + "drive_outer_allowed", pre + "outer_allowed", outerAllowed, u1, origin);
        g.Drive(pre + "drive_reject_scoreboard", pre + "reject_scoreboard", scoreboardReject, u1, origin);
        g.Drive(pre + "drive_reject_bank", pre + "reject_bank_pending", bankReject, u1, origin);
        g.Drive(pre + "drive_reject_hardware", pre + "reject_hardware_budget", hardwareReject, u1, origin);
        g.Drive(pre + "drive_reject_spec", pre + "reject_speculation_budget", speculative, u1, origin);
        g.Drive(pre + "drive_duplicate", pre + "duplicate_vt", priorSame, u1, origin);
        g.Drive(pre + "drive_accepted", pre + "accepted", accepted, u1, origin);

        string consumeLs = And(pre + "consume_loadstore", accepted, loadStore);
        string decrementTotal = And(pre + "decrement_total", consumeLs, totalAvailable);
        currentMemIssue = Mux(pre + "next_total_issue", decrementTotal, g.Op(pre + "total_sub", "sub", [currentMemIssue, one8], u8, origin), currentMemIssue, u8);
        string decrementRead = And(pre + "decrement_read", consumeLs, And(pre + "decrement_is_load", isLoad, readGlobalPass));
        currentReadIssue = Mux(pre + "next_read_issue", decrementRead, g.Op(pre + "read_sub", "sub", [currentReadIssue, one8], u8, origin), currentReadIssue, u8);
        string decrementWrite = And(pre + "decrement_write", consumeLs, And(pre + "decrement_is_store", isStore, writeGlobalPass));
        currentWriteIssue = Mux(pre + "next_write_issue", decrementWrite, g.Op(pre + "write_sub", "sub", [currentWriteIssue, one8], u8, origin), currentWriteIssue, u8);

        memConsumed = IncrementPacked(pre + "mem_consumed", memConsumed, bank, bankInRange, consumeLs);
        readConsumed = IncrementPacked(pre + "read_consumed", readConsumed, bank, bankInRange, And(pre + "read_consume", consumeLs, isLoad));
        writeConsumed = IncrementPacked(pre + "write_consumed", writeConsumed, bank, bankInRange, And(pre + "write_consume", consumeLs, isStore));

        string storeCommit = And(pre + "store_commit", consumeLs, isStore);
        string onehotWide = g.Op(pre + "store_onehot_wide", "shl32_mask5", [one32, bank], u32, origin);
        string onehot = g.Op(pre + "store_onehot", "trunc", [onehotWide], u16, origin);
        currentStoreMask = Mux(pre + "store_mask_next", And(pre + "store_mask_update", storeCommit, bankInRange), g.Op(pre + "store_mask_or", "or", [currentStoreMask, onehot], u16, origin), currentStoreMask, u16);

        for (int v = 0; v < 4; v++)
        {
            string isVt = Eq(pre + $"vt{v}_match", vt, Const("vt", u2, (ulong)v), u2);
            string update = And(pre + $"vt{v}_update", consumeLs, isVt);
            string underEight = Ult(pre + $"vt{v}_under8", currentCounts[v], eight4, u4);
            string increment = g.Op(pre + $"vt{v}_inc", "add", [currentCounts[v], one4], u4, origin);
            currentCounts[v] = Mux(pre + $"vt{v}_next_count", And(pre + $"vt{v}_inc_gate", update, underEight), increment, currentCounts[v], u4);
        }
    }

    for (int vt = 0; vt < 4; vt++) g.Drive($"drive_final_count{vt}", $"final_projected_count{vt}", currentCounts[vt], u4, origin);
    g.Drive("drive_final_memory_issue_budget", "final_memory_issue_budget", currentMemIssue, u8, origin);
    g.Drive("drive_final_read_issue_budget", "final_read_issue_budget", currentReadIssue, u8, origin);
    g.Drive("drive_final_write_issue_budget", "final_write_issue_budget", currentWriteIssue, u8, origin);
    g.Drive("drive_final_store_bank_mask", "final_store_bank_mask", currentStoreMask, u16, origin);
    HwModule top = new("smt_outer_gate_refresh_projection", "smt_outer_gate_refresh_projection", g.Ports, g.Nodes, [],
        new HwHardwareContract("scheduler.smt-outer-gate-refresh.unqualified.v1", HwModuleKind.Combinational, g.Ports, new HwTimingContract(0, 1)), origin);
    string[] portNames = g.Ports.Select(p => p.Name).ToArray();
    string[] collisions = g.Nodes.Select(n => n.Id).Where(id => portNames.Contains(id, StringComparer.Ordinal)).ToArray();
    string[] duplicateIds = g.Nodes.GroupBy(n => n.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
    if (collisions.Length > 0 || duplicateIds.Length > 0) throw new InvalidDataException("Graph ID collisions: ports=" + string.Join(",", collisions) + "; duplicates=" + string.Join(",", duplicateIds));
    HwDesign design = new("hwir/v0.1", top.Id, [top], toolchain, []);
    HwValidationResult result = new FailClosedHardwareIrValidator().Validate(design);
    return result.Validated ?? throw new InvalidDataException("Outer gate HWIR refused: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
}

sealed class Graph
{
    private readonly Dictionary<(int Width, ulong Value), string> _constants = [];
    public List<HwPortContract> Ports { get; } = [];
    public List<HwNode> Nodes { get; } = [];
    public string Const(string id, HwBitVectorType type, ulong value, HwSourceOrigin origin)
    {
        if (_constants.TryGetValue((type.Width, value), out string? prior)) return prior;
        string name = "const_" + type.Width + "_" + value.ToString("x");
        string bits = Convert.ToString(unchecked((long)value), 2);
        if (bits.Length > type.Width) bits = bits[^type.Width..];
        bits = bits.PadLeft(type.Width, '0');
        Nodes.Add(new HwConstantNode(name, type, bits, origin)); _constants[(type.Width, value)] = name; return name;
    }
    public string Op(string id, string opcode, IReadOnlyList<string> operands, HwBitVectorType type, HwSourceOrigin origin)
    { Nodes.Add(new HwOperationNode(id, opcode, operands, type, Origin: origin)); return id; }
    public string Mux(string id, string condition, string whenTrue, string whenFalse, HwBitVectorType type, HwSourceOrigin origin)
    { Nodes.Add(new HwMuxNode(id, condition, whenTrue, whenFalse, type, origin)); return id; }
    public void Drive(string id, string output, string value, HwBitVectorType type, HwSourceOrigin origin)
    { Nodes.Add(new HwOutputDriveNode(id, output, value, origin)); }
    public void Alias(string id, string from) { Nodes.Add(new HwWireNode(id, new HwBitVectorType(1))); Nodes.Add(new HwOutputDriveNode(id + "_driver", id, from)); }
}

sealed record PortSpec(string Name, int Width);

static class PortLayout
{
    public static PortSpec[] Inputs { get; } = BuildInputs();
    public static PortSpec[] Outputs { get; } = BuildOutputs();
    public static int InputWidth => Inputs.Sum(p => p.Width);
    public static int OutputWidth => Outputs.Sum(p => p.Width);
    static PortSpec[] BuildInputs()
    {
        List<PortSpec> p = [new("suppress_lsu",1),new("spec_enabled",1),new("spec_budget_zero",1),new("owner_valid",1),new("owner_vt",2)];
        for(int v=0;v<4;v++){p.Add(new($"live_count{v}",4));p.Add(new($"free_slots{v}",4));}
        p.Add(new("memory_issue_budget",8));p.Add(new("read_issue_budget",8));p.Add(new("write_issue_budget",8));
        foreach(string n in new[]{"mem_one_mask","mem_two_mask","read_one_mask","read_two_mask","write_one_mask","write_two_mask"})p.Add(new(n,16));
        for(int s=0;s<8;s++){foreach(string n in new[]{"present","is_loadstore","is_load","is_store"})p.Add(new($"seed{s}_{n}",1));p.Add(new($"seed{s}_vt",2));p.Add(new($"seed{s}_bank",32));}
        for(int c=0;c<4;c++){foreach(string n in new[]{"present","is_memory","is_loadstore","is_load","is_store","bank_nonnegative","bank_pending","class_capacity_ok","legality_allowed","lane_available"})p.Add(new($"c{c}_{n}",1));p.Add(new($"c{c}_vt",2));p.Add(new($"c{c}_bank",32));}
        return p.ToArray();
    }
    static PortSpec[] BuildOutputs()
    {
        List<PortSpec> p=[];for(int c=0;c<4;c++){foreach(string n in new[]{"outer_allowed","reject_scoreboard","reject_bank_pending","reject_hardware_budget","reject_speculation_budget","duplicate_vt","accepted"})p.Add(new($"c{c}_{n}",1));}
        for(int v=0;v<4;v++)p.Add(new($"final_projected_count{v}",4));p.Add(new("final_memory_issue_budget",8));p.Add(new("final_read_issue_budget",8));p.Add(new("final_write_issue_budget",8));p.Add(new("final_store_bank_mask",16));return p.ToArray();
    }
}

static class Helpers
{
    public static string BuildTestbench(int cases)
    {
        List<string> declarations = [], connections = [];
        int offset = 0;
        declarations.Add($"  reg [{PortLayout.InputWidth-1}:0] packed_in;");
        foreach (PortSpec port in PortLayout.Inputs)
        {
            int hi = offset + port.Width - 1;
            connections.Add($".{port.Name}(packed_in[{hi}:{offset}])"); offset += port.Width;
        }
        foreach (PortSpec port in PortLayout.Outputs) declarations.Add($"  wire [{port.Width-1}:0] {port.Name};");
        connections.AddRange(PortLayout.Outputs.Select(p => $".{p.Name}({p.Name})"));
        string actual = "{" + string.Join(",", PortLayout.Outputs.Reverse().Select(p => p.Name)) + "}";
        return "`timescale 1ns/1ps\nmodule tb;\n" + string.Join("\n", declarations) + $"\n  reg [{PortLayout.OutputWidth-1}:0] expected_out;\n  integer fd, rc, seen=0;\n  reg [1023:0] vector_path;\n  smt_outer_gate_refresh_projection dut({string.Join(",", connections)});\n  initial begin\n    if (!$value$plusargs(\"vectors=%s\",vector_path)) $fatal(1,\"missing vectors\");\n    fd=$fopen(vector_path,\"r\"); if (!fd) $fatal(1,\"cannot open vectors\");\n    while (!$feof(fd)) begin\n      rc=$fscanf(fd,\"%h %h\\n\",packed_in,expected_out);\n      if (rc==2) begin #1; if ({actual} !== expected_out) $fatal(1,\"mismatch row=%0d\",seen); seen=seen+1; end\n      else if(rc!=-1) $fatal(1,\"bad vector row\");\n    end\n    $fclose(fd); if(seen!={cases}) $fatal(1,\"row count %0d\",seen);\n    $display(\"PASS %0d four-attempt outer-gate state vectors\",seen); $finish;\n  end\nendmodule\n";
    }

    public static BigInteger Pack(PortSpec[] ports, Dictionary<string, ulong> values)
    {
        BigInteger result = BigInteger.Zero; int bit = 0;
        foreach (PortSpec port in ports) { if (!values.TryGetValue(port.Name, out ulong value)) throw new InvalidDataException("Missing vector field " + port.Name); result |= new BigInteger(value) << bit; bit += port.Width; }
        return result;
    }
}
