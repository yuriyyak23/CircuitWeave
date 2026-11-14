using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Components;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.External.Acceptance;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;
using CircuitWeave.Visualization.Publishing;

static void Check(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException("EXT15 FAIL: " + what);
}
static string Sha(byte[] data) =>
    Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
static string ShaText(string text) => Sha(Encoding.UTF8.GetBytes(text));
static void Block(Ext15PreflightReport report, string code)
{
    Check(report.Disposition == Ext15PreflightDisposition.Blocked &&
        report.DiagnosticCode == code && !report.Accepted,
        "expected fail-closed " + code + ", received " + report);
}
static HwBuildCapabilities Caps() => new(false, false, false, 128);

// Independent, non-HybridCPU C# HwComponent. It is intentionally not a
// HybridCPU AddWord clone and has no fabricated source binding/evidence.
var ctx = new HwBuildContext(Caps());
var component = new ExternalMixer();
var module = component.Describe(ctx);
var toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105",
    "15", "hwp-components-structural-v1", "none");
var design = ctx.CreateCandidate(module, toolchain);
Check(design.TopModule == "ExternalMixer" && design.Modules.Count == 1 &&
    design.Modules[0].Ports.Count == 3 && design.Evidence.Count == 0,
    "real third-party typed module elaborated with exact ports and no evidence");
Check(new HardwareIrStructuralPreflight().Check(design).WellFormed,
    "owned structural preflight admits graph shape");

// Structural shape never creates Roslyn source closure or qualified HWIR.
var semantic = new ScalarCombinationalHardwareIrValidator().Validate(design);
Check(!semantic.Accepted && semantic.Validated is null,
    "unsigned component without owned source/provenance must fail semantic admission");
try
{
    _ = new HardwareElaborator().Elaborate(component, Caps());
    throw new InvalidOperationException("EXT15: unqualified elaboration falsely accepted.");
}
catch (HwElaborationException ex) when (ex.Code == HwElaborationCodes.SemanticRefused)
{
    // Expected: no source identity, Roslyn admission or binding authorization.
}

// The current HwComponent vocabulary cannot invent signed provenance for sext.
var unsupported = ctx.CreateModule("BadSignExtension");
var input = unsupported.Input<U8>("input");
try
{
    _ = Hw.SignExtend<U8, U16>(Hw.Read(input));
    throw new InvalidOperationException("EXT15: unqualified sign extension accepted.");
}
catch (HwElaborationException ex) when (ex.Code == HwElaborationCodes.UnsupportedConversion)
{
    // Expected: no silent zext/sext equivalence.
}

// The original EXT15 fixture fabricated HwValidatedDesign by hashing a
// Studio preview. That is not a canonical semantic digest. Instead revalidate
// the actual third-party typed graph under the existing scalar validator.
// This declared Origin is a test claim, NOT independently verified source
// closure, Binding authorization or an accepted C# -> HWIR translation.
var declaredOrigin = new HwSourceOrigin(
    "https://github.com/yuriyyak23/CircuitWeave", new string('a', 40),
    "tests/CircuitWeave.EXT15.EndToEnd/Program.cs",
    "CircuitWeave.EXT15.EndToEnd", "ExternalMixer", "Describe",
    ShaText("unqualified-external-mixer-test-symbol"), HwSourceRole.Primary);
var claimedDesign = design with
{
    Toolchain = new HwToolchainIdentity(toolchain.SdkVersion,
        toolchain.LanguageVersion, "hwp-scalar-v1", "circt-cli"),
    Modules = [module with { Origin = declaredOrigin }]
};
var checkedScalar = new ScalarCombinationalHardwareIrValidator().Validate(claimedDesign);
Check(checkedScalar.Accepted && checkedScalar.Validated is not null &&
    checkedScalar.Validated.CanonicalDigest.Length == 64,
    "real owned scalar semantic validator admits the bounded typed data fixture");
var validatedOnly = checkedScalar.Validated!;
var blockedStages = new[]
{
    new CompilationStageRecord(CompilationStage.HardwareIrValidation,
        CompilationStageStatus.NotRun, "No verified third-party source closure."),
    new CompilationStageRecord(CompilationStage.RtlEmission,
        CompilationStageStatus.NotRun, "CIRCT not installed or invoked."),
    new CompilationStageRecord(CompilationStage.IndependentVerification,
        CompilationStageStatus.NotRun, "Verilator/cocotb and SBY not invoked."),
    new CompilationStageRecord(CompilationStage.EvidencePromotion,
        CompilationStageStatus.NotRun, "Independent authority not invoked.")
};
var publication = new StudioCompilerPublicationRequest("ext15-external-mixer",
    "EXT15 ExternalMixer structural fixture", "ext15-structural",
    validatedOnly, new HwTargetDescription("portable", "generic", "none"),
    blockedStages);
var root = Path.Combine(Path.GetTempPath(), "cw-ext15-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var publisher = new StudioSnapshotPublisher();
    var first = await publisher.PublishAsync(publication, root);
    Check(first.Status == StudioPublicationStatus.Blocked &&
        Directory.Exists(first.SnapshotDirectory) &&
        File.Exists(first.StableManifestPath),
        "real immutable Studio snapshot is BLOCKED, not accepted or qualified");
    var buildState = File.ReadAllText(Path.Combine(first.SnapshotDirectory,
        "studio-build-state.json"));
    Check(buildState.Contains("blocked", StringComparison.OrdinalIgnoreCase) &&
        buildState.Contains("structural", StringComparison.OrdinalIgnoreCase),
        "Studio build state preserves blocked / structural-only scope");
    var second = await publisher.PublishAsync(publication, root);
    Check(second.ReusedSnapshot && second.SnapshotDigest == first.SnapshotDigest,
        "immutable snapshot replays byte-identically");
}
finally
{
    Directory.Delete(root, recursive: true);
}

// A synthetic candidate RESULT is a data-shape/mutation fixture only; it never
// supplies source/binding trust. Tests must not mistake its Accepted backend
// emission flag for real CIRCT or independently qualified proof.
const string sampleRtl =
    "module external_mixer(input logic [7:0] lhs, rhs, output logic [7:0] result);\n" +
    "  assign result = (lhs & rhs) + 8'd3;\nendmodule\n";
var rtl = new RtlSourceFile("rtl/external_mixer.sv", sampleRtl, ShaText(sampleRtl));
var rtlResult = new HardwareBackendResult(true, [rtl], [],
    "Fixture only; no CIRCT executable was invoked.");
var stages = Enum.GetValues<CompilationStage>().Select(stage =>
    new CompilationStageRecord(stage, stage is
        CompilationStage.BindingAuthorization or
        CompilationStage.IndependentVerification or
        CompilationStage.EvidencePromotion
        ? CompilationStageStatus.NotRun : CompilationStageStatus.Completed,
        "Synthetic candidate-only stage shape; NOT a tool log.")).ToArray();
var candidate = new HardwareCandidateResearchResult(HardwareCandidateStatus.Candidate,
    stages, [], rtlResult, validatedOnly);
var rtlSet = HardwareCompilationCoordinator.ComputeRtlSetDigest([rtl]);
Ext15PreflightReport Inspect(HardwareCandidateResearchResult? value,
    string? trust = Ext15CandidatePublicationPreflight.CandidateTrust,
    string? hw = null, string? rt = null) =>
    Ext15CandidatePublicationPreflight.Inspect(value, trust,
        hw ?? validatedOnly.CanonicalDigest, rt ?? rtlSet);
var research = Inspect(candidate);
Check(research.Disposition == Ext15PreflightDisposition.CandidateOnly &&
    research.DiagnosticCode == "CWEXT1500" && !research.Accepted &&
    research.RtlSetSha256 == rtlSet,
    "a complete data-shape candidate remains unqualified");

Block(Inspect(candidate, "unknown"), "CWEXT1501");
Block(Inspect(candidate, "accepted"), "CWEXT1501");
Block(Inspect(candidate, "providerProof"), "CWEXT1501");

// A forged preview digest and matching caller pin MUST be rejected even if
// stages are marked Completed. The actual source-origin-less DSL graph has
// never passed scalar semantic admission.
var forgedPreviewDigest = Sha(new StudioHwirPreviewSerializer().Serialize(design));
Block(Inspect(candidate with
{
    ValidatedDesign = new HwValidatedDesign(design, forgedPreviewDigest, [])
}, hw: forgedPreviewDigest), "CWEXT1510");

// A claim with an internally consistent fake canonical digest also fails:
// the actual scalar validator independently reconstructs the real digest.
var wrongClaim = ShaText("fake-but-64hex-claim");
Block(Inspect(candidate with
{
    ValidatedDesign = validatedOnly with { CanonicalDigest = wrongClaim }
}, hw: wrongClaim), "CWEXT1510");

// Content mutation without updating its advertised canonical digest refuses.
var sourceModule = claimedDesign.Modules.Single();
var badGraph = claimedDesign with
{
    Modules = [sourceModule with
    {
        Nodes = sourceModule.Nodes.Select(n =>
            n is HwOperationNode op && op.Opcode == "and"
                ? op with { Opcode = "unqualified_shift" } : n).ToArray()
    }]
};
Block(Inspect(candidate with
{
    ValidatedDesign = validatedOnly with { Design = badGraph }
}), "CWEXT1510");
Block(Inspect(candidate, hw: new string('f', 64)), "CWEXT1506");
Block(Inspect(candidate, rt: new string('a', 64)), "CWEXT1509");
Block(Inspect(candidate with { Status = HardwareCandidateStatus.Refused }), "CWEXT1503");
Block(Inspect(candidate with { Stages = stages[..^1] }), "CWEXT1505");
Block(Inspect(candidate with
{
    Stages = stages.Select(s => s.Stage == CompilationStage.IndependentVerification
        ? s with { Status = CompilationStageStatus.Completed } : s).ToArray()
}), "CWEXT1505");
Block(Inspect(candidate with
{
    Stages = stages.Select(s => s.Stage == CompilationStage.SourceAdmission
        ? s with { Status = (CompilationStageStatus)999 } : s).ToArray()
}), "CWEXT1505");
Block(Inspect(candidate with
{
    Diagnostics = [new HwDiagnostic("EXT15BAD", HwDiagnosticSeverity.Error, "failed")]
}), "CWEXT1504");
Block(Inspect(candidate with
{
    CandidateRtl = rtlResult with { Files = [] }
}), "CWEXT1508");
Block(Inspect(candidate with
{
    CandidateRtl = rtlResult with { Files = [rtl with { Content = sampleRtl + "// mutated" }] }
}), "CWEXT1508");
Block(Inspect(candidate with
{
    CandidateRtl = rtlResult with { Files = [rtl with { Path = "../escape.sv" }] }
}), "CWEXT1508");

// Rehashing mutated RTL can preserve candidate shape, NOT equivalence.
// Independently driven simulation and SBY are mandatory before acceptance.
var semanticMutation = sampleRtl.Replace("(lhs & rhs)", "(lhs | rhs)", StringComparison.Ordinal);
var changedRtl = rtl with { Content = semanticMutation, Sha256 = ShaText(semanticMutation) };
var mutated = candidate with
{
    CandidateRtl = rtlResult with { Files = [changedRtl] }
};
var changedSet = HardwareCompilationCoordinator.ComputeRtlSetDigest([changedRtl]);
var onlyCandidate = Inspect(mutated, rt: changedSet);
Check(onlyCandidate.Disposition == Ext15PreflightDisposition.CandidateOnly &&
    !onlyCandidate.Accepted && changedSet != rtlSet,
    "validly rehashed semantic RTL mutation must never become accepted");

// Even an apparently successful backend cannot make the acceptance-facing
// CIRCT backend return accepted RTL without the independent source/tool chain.
var noBackendPromotion = await new CirctCliBackend().EmitAsync(validatedOnly,
    new HardwareBackendOptions("circt-cli", "/unavailable-native-tool", "generic",
        new Dictionary<string, string>()));
Check(!noBackendPromotion.Accepted && noBackendPromotion.Files.Count == 0,
    "existing CIRCT acceptance-facing backend refuses without evidence");

Console.WriteLine("EXT15 SAFE-SCOPE PASS: non-HybridCPU HwComponent structural " +
    "candidate; real semantic refusal; immutable BLOCKED Studio snapshot; " +
    "revalidated semantic digest, candidate and trust negative tests.");
Console.WriteLine("EXT15 E2E NOT RUN: CW02/CW03/CW05/CW14 adapters are merged, " +
    "but verified source closure, native CIRCT+Verilator/cocotb+SBY executions " +
    "and independent authority are not available in this harness.");

sealed class ExternalMixer : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        Hw.Module(context, "ExternalMixer", builder =>
        {
            var lhs = builder.Input<U8>("lhs");
            var rhs = builder.Input<U8>("rhs");
            var result = builder.Output<U8>("result");
            var masked = Hw.And(Hw.Read(lhs), Hw.Read(rhs));
            builder.Assign(result, Hw.Add(masked, Hw.Const<U8>(builder, 3)));
        });
}
