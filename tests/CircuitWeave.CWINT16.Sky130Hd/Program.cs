using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Orchestration.External;

int checks = 0;
void Check(bool condition, string label)
{
    checks++;
    if (!condition) throw new InvalidOperationException("CW-INT16 fixture FAIL: " + label);
    Console.WriteLine("PASS data-only gate: " + label);
}

static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string FakeSha(char c) => new(c, 64);
static ExternalTargetToolPin Tool(string id) =>
    new(id, "fixture-not-installed-1", "/opt/approved-tools/" + id, FakeSha('d'));

static ExternalTargetFlowDescriptor Descriptor() => new(
    ExternalTargetFlowKind.Sky130HdStaReadOnly, "sky130:sky130_fd_sc_hd",
    "top", "clk", 10m, new Dictionary<string, byte[]>
    {
        ["netlist"] = Bytes(
            "module top(input clk, input a, input b, output y);\n" +
            "sky130_fd_sc_hd__and2_1 u1 (.A(a), .B(b), .X(y)); endmodule\n"),
        ["constraints"] = Bytes("create_clock -name clk -period 10 [get_ports {clk}]\n"),
        ["liberty"] = Bytes("library (\"sky130_fd_sc_hd__tt_025C_1v80\") {\n" +
            "cell (\"sky130_fd_sc_hd__and2_1\") { }\n}\n")
    }, [Tool("opensta"), Tool("openroad")]);

static Sky130HdPinnedCollateral Collateral(string role, string contents) =>
    new(role, Bytes(contents), Sha(Bytes(contents)), new string('a', 40),
        Sky130HdPhysicalPreflight.NominalCorner, "Apache-2.0");

static Sky130HdPhysicalProfile Profile(ExternalTargetFlowDescriptor descriptor)
{
    Sky130HdPinnedCollateral[] files =
    [
        Collateral("cells-lef", "MACRO sky130_fd_sc_hd__and2_1\nEND sky130_fd_sc_hd__and2_1\n"),
        Collateral("cells-spice", "* synthetic cell spice data\n"),
        Collateral("drc-deck", "# synthetic DRC deck; NEVER execute\n"),
        Collateral("liberty", Encoding.UTF8.GetString(descriptor.Inputs["liberty"])),
        Collateral("lvs-deck", "# synthetic LVS deck; NEVER execute\n"),
        Collateral("pdk-license", "synthetic LICENSE fixture, not legal evidence\n"),
        Collateral("rc-corner", "# synthetic RC corner; NEVER execute\n"),
        Collateral("tech-lef", "VERSION 5.8 ;\nLAYER met1\nTYPE ROUTING ;\nEND met1\n")
    ];
    return new Sky130HdPhysicalProfile(
        new string('a', 40), "Apache-2.0",
        files.Single(f => f.Role == "pdk-license").Sha256,
        Sky130HdPhysicalPreflight.NominalCorner, 1.80m, 25m,
        FakeSha('a'), FakeSha('b'), files,
        [Tool("magic"), Tool("netgen"), Tool("openroad"), Tool("opensta"), Tool("yosys")]);
}

static ExternalTargetImplementationRequest Request(
    ExternalTargetFlowDescriptor descriptor, Sky130HdPhysicalProfile? profile)
{
    return new ExternalTargetImplementationRequest(
        ExternalTargetDescriptorAdapter.ComputeDescriptorDigest(descriptor),
        Sha(descriptor.Inputs["netlist"]), Sha(descriptor.Inputs["constraints"]),
        Sha(descriptor.Inputs["liberty"]))
    { Descriptor = descriptor, Sky130HdProfile = profile };
}

static Sky130HdPhysicalProfile AlterFile(Sky130HdPhysicalProfile profile,
    string role, string content, bool staleHash = false)
{
    Sky130HdPinnedCollateral[] newFiles = profile.Collateral.Select(file =>
        file.Role == role ? file with
        {
            Bytes = Bytes(content),
            Sha256 = staleHash ? file.Sha256 : Sha(Bytes(content))
        } : file).ToArray();
    return profile with { Collateral = newFiles };
}

static Sky130HdRawArtifact Artifact(string role, string contents) =>
    new(role, Bytes(contents), Sha(Bytes(contents)));

static Sky130HdPhysicalReportBundle Bundle(string digest)
{
    Sky130HdRawArtifact[] artifacts =
    [
        Artifact("area", "Area um2: 1200.5\n"),
        Artifact("cts-def", "VERSION 5.8 ;\nDESIGN top ;\n"),
        Artifact("drc", "Total DRC errors: 0\n"),
        Artifact("extracted-spef", "*SPEF \"IEEE 1481-1998\"\n"),
        Artifact("floorplan-def", "VERSION 5.8 ;\nDESIGN top ;\n"),
        Artifact("lvs", "Total LVS mismatches: 0\n"),
        Artifact("placed-def", "VERSION 5.8 ;\nDESIGN top ;\n"),
        Artifact("power", "Power mW: 0.2\n"),
        Artifact("routed-def", "VERSION 5.8 ;\nDESIGN top ;\n"),
        Artifact("sta-hold", "worst slack: 0.08\nUnconstrained endpoints: 0\n"),
        Artifact("sta-setup", "worst slack: 0.42\nUnconstrained endpoints: 0\n"),
        Artifact("synth-netlist", "module top; endmodule\n"),
        Artifact("tool-audit", "synthetic fixture - no native invoked\n")
    ];
    return new Sky130HdPhysicalReportBundle(digest, artifacts,
        FakeSha('c'), 0.42m, 0.08m, 0, 0);
}

static Sky130HdPhysicalReportBundle AlterReport(
    Sky130HdPhysicalReportBundle old, string role, string content, bool staleHash = false) =>
    old with
    {
        Artifacts = old.Artifacts.Select(a => a.Role == role ?
            a with { Bytes = Bytes(content),
                Sha256 = staleHash ? a.Sha256 : Sha(Bytes(content)) } : a).ToArray()
    };

var descriptor = Descriptor();
var profile = Profile(descriptor);
var request = Request(descriptor, profile);
string netlistBefore = Sha(descriptor.Inputs["netlist"]);
var plan = Sky130HdPhysicalPreflight.Plan(request);
Check(plan.AcceptedAsData && plan.DiagnosticCode == "CW-INT16-DATA-ONLY" &&
    plan.Digest is { Length: 64 } && !plan.NativeExecutionApproved &&
    !plan.IsPhysicalSignoff, "valid nominal profile accepts DATA only");
Check(Sky130HdPhysicalPreflight.HasConsistentDigest(plan) &&
    Sky130HdPhysicalPreflight.Plan(request).Digest == plan.Digest,
    "deterministic plan digest and integrity");
Check(!Sky130HdPhysicalPreflight.HasConsistentDigest(plan with { VoltageVolts = 1.60m }) &&
    !Sky130HdPhysicalPreflight.HasConsistentDigest(plan with { Corner = "ss_100C_1v60" }) &&
    !Sky130HdPhysicalPreflight.HasConsistentDigest(plan with { AcceptedRtlDigest = FakeSha('f') }),
    "plan PVT/source mutation rejected");

void RejectProfile(Sky130HdPhysicalProfile changed, string diagnostic, string label)
{
    var denied = Sky130HdPhysicalPreflight.Plan(Request(descriptor, changed));
    Check(!denied.AcceptedAsData && denied.DiagnosticCode == diagnostic &&
        denied.Digest is null, label);
}
RejectProfile(profile with { Corner = "ss_100C_1v60" },
    "CW-INT16-PDK-IDENTITY", "wrong Sky130 corner");
RejectProfile(profile with { VoltageVolts = 1.60m },
    "CW-INT16-PDK-IDENTITY", "wrong voltage vs TT Liberty");
RejectProfile(profile with { PdkRevision = new string('b', 40) },
    "CW-INT16-COLLATERAL-PIN", "mixed PDK release rejected");
RejectProfile(AlterFile(profile, "tech-lef", "VERSION 5.8 ;\n", true),
    "CW-INT16-COLLATERAL-PIN", "stale tech LEF digest rejected");
RejectProfile(AlterFile(profile, "cells-lef", "MACRO sky130_fd_sc_hd__or2_1\n"),
    "CW-INT16-CELL-SET", "cell not found in pinned LEF rejected");
RejectProfile(AlterFile(profile, "liberty", "library (not_sky130) { }\n"),
    "CW-INT16-PDK-IDENTITY", "wrong Liberty vs EXT12 pin rejected");
RejectProfile(profile with { ToolPins = profile.ToolPins.Take(4).ToArray() },
    "CW-INT16-TOOL-PIN", "missing native tool pin blocked");
RejectProfile(profile with
{
    ToolPins = profile.ToolPins.Select(t => t.Id == "magic" ?
        t with { ExecutablePath = "/opt/../magic" } : t).ToArray()
}, "CW-INT16-TOOL-PIN", "traversal native path rejected");
RejectProfile(profile with
{
    ToolPins = profile.ToolPins.Select(t => t.Id == "opensta" ?
        t with { Sha256 = FakeSha('e') } : t).ToArray()
}, "CW-INT16-TOOL-PIN", "stale EXT12 OpenSTA pin rejected");
RejectProfile(profile with { LicenseTextSha256 = FakeSha('e') },
    "CW-INT16-PDK-IDENTITY", "license byte digest mismatch");

var badClock = descriptor.Inputs.ToDictionary(x => x.Key, x => x.Value.ToArray());
badClock["constraints"] = Bytes("create_clock -name clk -period 9 [get_ports {clk}]\n");
var staleConstraints = request with { Descriptor = descriptor with { Inputs = badClock } };
Check(!Sky130HdPhysicalPreflight.Plan(staleConstraints).AcceptedAsData,
    "stale SDC rejected by existing EXT12 gate");
Check(!Sky130HdPhysicalPreflight.Plan(Request(
    descriptor with { Part = "iCE40HX8K-CT256" }, profile)).AcceptedAsData,
    "FPGA target cannot inherit ASIC profile");

var provider = new DescriptorOnlyTargetImplementationProvider();
var observation = await provider.ImplementAsync(request, CancellationToken.None);
Check(observation.Status == ExternalTargetImplementationStatus.NotRun &&
    observation.DiagnosticCode == "CW-INT16-ISOLATION-NOT-APPROVED" &&
    !observation.IsQualifiedPpa && observation.PhysicalDatabaseDigest is null,
    "existing target SPI refuses unapproved native flow");
Check((await provider.ImplementAsync(Request(descriptor, null),
    CancellationToken.None)).DiagnosticCode == "CW-EXT12-NATIVE-RUNNER-NOT-APPROVED",
    "EXT12 ASIC consumer remains compatible without physical profile");

var raw = Bundle(plan.Digest!);
var inspected = ExternalTargetReportImporter.InspectSky130Hd(plan, raw);
Check(inspected.Receipt.Status == ExternalTargetImplementationStatus.ReportOnly &&
    inspected.Receipt.DiagnosticCode == "CW-INT16-REPORT-UNATTESTED" &&
    inspected.Signoff.Status == ExternalTargetImplementationStatus.Blocked &&
    !inspected.Signoff.IsPhysicalSignoff && !inspected.Signoff.IsTapeoutReady &&
    inspected.Receipt.PhysicalDatabaseDigest == raw.Artifacts.Single(
        a => a.Role == "routed-def").Sha256,
    "synthetic good report remains unauthenticated; SIGNOFF BLOCKED");

void RejectBundle(Sky130HdPhysicalReportBundle changed, string code, string label)
{
    var output = ExternalTargetReportImporter.InspectSky130Hd(plan, changed);
    Check(output.Receipt.Status == ExternalTargetImplementationStatus.Blocked &&
        output.Receipt.DiagnosticCode == code && !output.Signoff.IsTapeoutReady,
        label);
}
RejectBundle(raw with { ProfilePlanDigest = FakeSha('e') },
    "CW-INT16-REPORT-STALE", "stale physical report source plan");
RejectBundle(raw with { InvocationDigest = "" },
    "CW-INT16-REPORT-STALE", "missing invocation digest");
RejectBundle(raw with { Artifacts = raw.Artifacts.Where(a => a.Role != "extracted-spef").ToArray() },
    "CW-INT16-REPORT-STALE", "missing SPEF parasitics");
RejectBundle(AlterReport(raw, "extracted-spef", "no spef\n"),
    "CW-INT16-PARASITICS-OR-DB", "invalid SPEF parser shape");
RejectBundle(raw with { ClaimedSetupWnsNs = 10m },
    "CW-INT16-WNS-MISMATCH", "claimed WNS mismatches report");
RejectBundle(AlterReport(raw, "sta-hold",
    "worst slack: 0.08\nUnconstrained endpoints: 1\n"),
    "CW-INT16-UNCONSTRAINED", "unconstrained endpoints fail");
RejectBundle(AlterReport(raw, "sta-setup",
    "worst slack: -0.01\nUnconstrained endpoints: 0\n") with
    { ClaimedSetupWnsNs = -0.01m },
    "CW-INT16-TIMING-FAIL", "negative setup WNS fails");
RejectBundle(AlterReport(raw, "drc", "Total DRC errors: 3\n"),
    "CW-INT16-DRC-LVS", "DRC errors cannot be caller-approved");
RejectBundle(AlterReport(raw, "lvs", "Total LVS mismatches: 1\n"),
    "CW-INT16-DRC-LVS", "LVS failures cannot be caller-approved");
RejectBundle(AlterReport(raw, "routed-def", "DESIGN swapped ;\n", true),
    "CW-INT16-REPORT-STALE", "post-run routed database mutation");
RejectBundle(AlterReport(raw, "area", "Area um2: -1\n"),
    "CW-INT16-PPA-INCOMPLETE", "invalid area rejected");
Check(ExternalTargetReportImporter.InspectSky130Hd(plan, null).Receipt.Status ==
    ExternalTargetImplementationStatus.NotRun, "missing native reports => NotRun");
Check(ExternalTargetReportImporter.InspectSky130Hd(
    plan with { Digest = FakeSha('0') }, raw).Receipt.DiagnosticCode ==
    "CW-INT16-PLAN-MUTATED", "forged public plan rejected");
using var canceled = new CancellationTokenSource();
canceled.Cancel();
bool cancelPropagated = false;
try { await provider.ImplementAsync(request, canceled.Token); }
catch (OperationCanceledException) { cancelPropagated = true; }
Check(cancelPropagated, "cancellation propagated without native start");
Check(Sha(descriptor.Inputs["netlist"]) == netlistBefore,
    "fixture source bytes unchanged before/after");

checks += StageChainSmoke.Run(ExternalTargetDescriptorAdapter.Plan(request), plan, raw);

Console.WriteLine($"CW-INT16 CONTRACT SMOKE: {checks} data-only assertions completed; " +
    "native synth/P&R/STA/DRC/LVS NOT RUN; Golden source NOT MOUNTED; ASIC signoff BLOCKED.");
