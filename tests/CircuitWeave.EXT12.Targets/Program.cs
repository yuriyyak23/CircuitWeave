using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Orchestration.External;

var checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new InvalidOperationException("EXT12 FAIL " + name);
    Console.WriteLine("PASS " + name);
}
static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
static string Sha(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string FakeHash(char digit) => new(digit, 64);
static ExternalTargetToolPin Pin(string id) =>
    new(id, "synthetic-fixture-1", "/opt/approved-tools/" + id, FakeHash('a'));

static ExternalTargetImplementationRequest Bind(ExternalTargetFlowDescriptor descriptor)
{
    var inputs = descriptor.Inputs;
    return new ExternalTargetImplementationRequest(
        ExternalTargetDescriptorAdapter.ComputeDescriptorDigest(descriptor),
        Sha(inputs["netlist"]), Sha(inputs["constraints"]),
        inputs.TryGetValue("liberty", out var liberty) ? Sha(liberty) : null)
    { Descriptor = descriptor };
}

static ExternalTargetFlowDescriptor Fpga() => new(
    ExternalTargetFlowKind.Ice40Hx8kCt256,
    "iCE40HX8K-CT256", "top", "clk", 10m,
    new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["rtl"] = Bytes("module top(input clk, output led); assign led = clk; endmodule\n"),
        ["netlist"] = Bytes("{\"creator\":\"synthetic only\", \"modules\":{}}\n"),
        ["constraints"] = Bytes("set_io clk 21\nset_io led 23\n")
    }, [Pin("yosys"), Pin("nextpnr-ice40")]);

static ExternalTargetFlowDescriptor Asic() => new(
    ExternalTargetFlowKind.Sky130HdStaReadOnly,
    "sky130:sky130_fd_sc_hd", "top", "clk", 10m,
    new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["netlist"] = Bytes("module top(input clk, output q); assign q = clk; endmodule\n"),
        ["constraints"] = Bytes("create_clock -name clk -period 10 [get_ports {clk}]\n"),
        ["liberty"] = Bytes("library (\"sky130_fd_sc_hd__tt_025C_1v80\") { }\n")
    }, [Pin("opensta"), Pin("openroad")]);

static ExternalTargetFlowDescriptor ChangeInput(
    ExternalTargetFlowDescriptor old, string role, string text)
{
    var copy = old.Inputs.ToDictionary(x => x.Key, x => x.Value.ToArray(),
        StringComparer.Ordinal);
    if (text == "") copy.Remove(role);
    else copy[role] = Bytes(text);
    return old with { Inputs = copy };
}
void Deny(ExternalTargetImplementationRequest request, string code, string name)
{
    var plan = ExternalTargetDescriptorAdapter.Plan(request);
    Check(!plan.DescriptorAccepted && plan.DiagnosticCode == code &&
        plan.Steps.Count == 0 && plan.PlanDigest is null, name);
}
var fpga = Fpga();
var fpgaRequest = Bind(fpga);
var fpgaPlan = ExternalTargetDescriptorAdapter.Plan(fpgaRequest);
Check(fpgaPlan.DescriptorAccepted && fpgaPlan.DiagnosticCode == "CW-EXT12-PLAN-DATA-ONLY" &&
    fpgaPlan.Part == fpga.Part && fpgaPlan.PlanDigest is { Length: 64 } &&
    fpgaPlan.Steps.Count == 2, "fpga-qualified-descriptor-data-only");
Check(fpgaPlan.Steps[0].ToolId == "yosys" &&
    fpgaPlan.Steps[1].ToolId == "nextpnr-ice40" &&
    fpgaPlan.Steps[1].Arguments.Contains("--freq") &&
    fpgaPlan.Steps[1].Arguments.Contains("100") &&
    fpgaPlan.Steps.All(s => !s.Arguments.Any(a => a.Contains("flash",
        StringComparison.OrdinalIgnoreCase) || a.Contains("program",
        StringComparison.OrdinalIgnoreCase))),
    "fixed-nextpnr-exact-part-clock-no-programming");
Check(fpgaPlan.TopModule == "top" && fpgaPlan.ClockPort == "clk" &&
    fpgaPlan.ClockPeriodNs == 10m &&
    fpgaPlan.RtlDigest == Sha(fpga.Inputs["rtl"]) &&
    fpgaPlan.NetlistDigest == fpgaRequest.NetlistDigest &&
    fpgaPlan.ConstraintDigest == fpgaRequest.ConstraintDigest &&
    fpgaPlan.TechnologyLibraryDigest is null &&
    fpgaPlan.ProposedToolPins.Count == 2 &&
    fpgaPlan.ProposedToolPins.All(pin => pin.Version == "synthetic-fixture-1"),
    "explicit-frozen-part-clock-input-and-tool-metadata");
Check(ExternalTargetDescriptorAdapter.Plan(fpgaRequest).PlanDigest == fpgaPlan.PlanDigest &&
    ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(fpgaPlan),
    "deterministic-plan-replay-and-consistency");
Check(!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(fpgaPlan with
    { ClockPeriodNs = 2m }), "forged-clock-metadata-rejected");
Check(!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(fpgaPlan with
    { RtlDigest = FakeHash('0') }), "forged-rtl-metadata-rejected");
Check(!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(fpgaPlan with
    { NetlistDigest = FakeHash('0') }), "forged-netlist-metadata-rejected");
Check(!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(fpgaPlan with
    { ProposedToolPins = [Pin("yosys"), Pin("nextpnr-ice40") with
        { ExecutablePath = "/opt/approved-tools/other" }] }),
    "forged-binary-path-in-plan-rejected");
Check(!ExternalTargetDescriptorAdapter.HasConsistentPlanDigest(fpgaPlan with
    { Steps = fpgaPlan.Steps.Reverse().ToArray() }), "reordered-steps-rejected");

var provider = new DescriptorOnlyTargetImplementationProvider();
var obs = await provider.ImplementAsync(fpgaRequest, CancellationToken.None);
Check(obs.Status == ExternalTargetImplementationStatus.NotRun &&
    obs.DiagnosticCode == "CW-EXT12-NATIVE-RUNNER-NOT-APPROVED" &&
    obs.TimingReportDigest is null && obs.PlacedNetlistDigest is null &&
    !obs.IsQualifiedPpa, "unapproved-native-runner-not-run-no-ppa");

Deny(Bind(fpga with { Part = "iCE40UP5K-SG48" }),
    "CW-EXT12-PART", "unsupported-fpga-part");
Deny(Bind(ChangeInput(fpga, "constraints", "set_io led 23\n")),
    "CW-EXT12-CLOCK", "missing-clock-pin-constraint");
Deny(Bind(ChangeInput(fpga, "constraints", "set_io clk 21\nset_io clk 22\n")),
    "CW-EXT12-CLOCK", "duplicate-clock-pin");
Deny(Bind(ChangeInput(fpga, "constraints", "set_io clk 21\nexec wget bad.example\n")),
    "CW-EXT12-CLOCK", "pcf-command-injection-refused");
Deny(Bind(fpga with { ClockPeriodNs = 7m }),
    "CW-EXT12-CLOCK", "nonrepresentable-integer-mhz");
Deny(Bind(fpga with { TopModule = "top\n" }),
    "CW-EXT12-CLOCK", "newline-in-top-module-refused");
Deny(Bind(fpga with { ClockPort = "clk\n" }),
    "CW-EXT12-CLOCK", "newline-in-clock-name-refused");
Deny(fpgaRequest with { NetlistDigest = FakeHash('0') },
    "CW-EXT12-INPUT-DIGEST", "stale-netlist-bytes");
Deny(fpgaRequest with { TargetDescriptorDigest = FakeHash('0') },
    "CW-EXT12-DESCRIPTOR-DIGEST", "stale-descriptor-hash");
Deny(Bind(fpga with { ToolPins = [Pin("yosys"),
    Pin("nextpnr-ice40") with { ExecutablePath = "/opt/../tmp/tool" }] }),
    "CW-EXT12-TOOL-PIN", "untrusted-noncanonical-pin-path");
Deny(Bind(fpga with { ToolPins = [Pin("yosys"),
    Pin("nextpnr-ice40") with { Sha256 = "not-a-hash" }] }),
    "CW-EXT12-TOOL-PIN", "invalid-binary-digest");
Deny(fpgaRequest with { Descriptor = fpga with { ToolPins = [Pin("yosys"),
    Pin("nextpnr-ice40") with { Version = null! }] } },
    "CW-EXT12-TOOL-PIN", "null-tool-version-returns-blocked-not-exception");
Deny(Bind(fpga with { ToolPins = [Pin("yosys"),
    Pin("nextpnr-ice40") with { Version = "1.0\n" }] }),
    "CW-EXT12-TOOL-PIN", "newline-in-tool-version-refused");
Deny(Bind(fpga with { ToolPins = [Pin("yosys"),
    Pin("nextpnr-ice40") with { ExecutablePath = "/opt/tools/nextpnr;touch" }] }),
    "CW-EXT12-TOOL-PIN", "shell-metacharacter-in-executable-path-blocked");
Deny(Bind(fpga with { ToolPins = [Pin("yosys"),
    Pin("nextpnr-ice40") with { ExecutablePath = "/opt/tools/néxtpnr" }] }),
    "CW-EXT12-TOOL-PIN", "non-ascii-native-path-blocked");

var asic = Asic();
var asicRequest = Bind(asic);
var asicPlan = ExternalTargetDescriptorAdapter.Plan(asicRequest);
Check(asicPlan.DescriptorAccepted && asicPlan.Steps.Count == 2 &&
    asicPlan.Part == "sky130:sky130_fd_sc_hd" &&
    asicPlan.Steps.Any(x => x.ToolId == "opensta" &&
        x.GeneratedScript!.Contains("report_worst_slack", StringComparison.Ordinal)) &&
    asicPlan.Steps.Any(x => x.ToolId == "openroad" &&
        x.GeneratedScript!.Contains("read_liberty", StringComparison.Ordinal)),
    "asic-library-bound-readonly-report-plan");
Check(asicPlan.TechnologyLibraryDigest == asicRequest.TechnologyLibraryDigest &&
    asicPlan.RtlDigest is null &&
    asicPlan.NetlistDigest == asicRequest.NetlistDigest &&
    asicPlan.ConstraintDigest == asicRequest.ConstraintDigest &&
    asicPlan.ClockPeriodNs == 10m,
    "asic-explicit-library-corner-input-identity");
var asicObs = await provider.ImplementAsync(asicRequest, CancellationToken.None);
Check(asicObs.Status == ExternalTargetImplementationStatus.NotRun &&
    !asicObs.IsQualifiedPpa, "asic-no-signoff-or-native-assertion");
Deny(Bind(ChangeInput(asic, "liberty", "")),
    "CW-EXT12-LIBRARY", "missing-liberty");
Deny(asicRequest with { TechnologyLibraryDigest = FakeHash('0') },
    "CW-EXT12-LIBRARY", "stale-liberty");
Deny(Bind(ChangeInput(asic, "constraints",
    "create_clock -name clk -period 10 [get_ports {clk}]\nexec curl bad.example\n")),
    "CW-EXT12-CLOCK", "sdc-tcl-injection-refused");
Deny(Bind(asic with { Part = "unknown-fab" }),
    "CW-EXT12-PART", "unsupported-asic-pdk");
Deny(Bind(ChangeInput(asic, "liberty", "not a liberty library\n")),
    "CW-EXT12-LIBRARY", "invalid-liberty-shape");
Deny(Bind(ChangeInput(asic, "liberty", "library (unrelated_cells) { }\n")),
    "CW-EXT12-LIBRARY", "wrong-liberty-library-refused");
Deny(Bind(ChangeInput(asic, "liberty",
    "library (\"sky130_fd_sc_hd__ss_100C_1v60\") { }\n")),
    "CW-EXT12-LIBRARY", "wrong-liberty-pvt-corner-refused");
Deny(Bind(ChangeInput(asic, "liberty",
    "// library (\"sky130_fd_sc_hd__tt_025C_1v80\") { }\n")),
    "CW-EXT12-LIBRARY", "comment-only-liberty-header-refused");

var report = Bytes("synthetic timing only; NOT produced by OpenSTA/nextpnr\n");
ExternalTargetTimingReading Reading(decimal? slack = 0.5m, bool complete = true,
    int unconstrained = 0) =>
    new(fpgaPlan.PlanDigest!, Sha(report), report.ToArray(), slack, complete,
        unconstrained, FakeHash('b'));

var inspected = ExternalTargetReportImporter.Inspect(fpgaPlan, Reading());
Check(inspected.Status == ExternalTargetImplementationStatus.ReportOnly &&
    inspected.DiagnosticCode == "CW-EXT12-REPORT-UNATTESTED" &&
    inspected.TimingReportDigest == Sha(report) &&
    inspected.AreaReportDigest is null && !inspected.IsQualifiedPpa,
    "positive-synthetic-report-never-accepted-as-ppa");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan, Reading(-0.01m)).DiagnosticCode ==
    "CW-EXT12-TIMING-FAIL", "negative-slack-blocked");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan, Reading(null)).DiagnosticCode ==
    "CW-EXT12-TIMING-INCOMPLETE", "missing-slack-blocked");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan, Reading(0.5m, false)).Status ==
    ExternalTargetImplementationStatus.Blocked, "incomplete-timing-blocked");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan, Reading(0.5m, true, 1)).Status ==
    ExternalTargetImplementationStatus.Blocked, "unconstrained-path-blocked");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan, null).Status ==
    ExternalTargetImplementationStatus.NotRun, "missing-timing-report-not-run");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan,
    Reading() with { PlanDigest = FakeHash('0') }).DiagnosticCode ==
    "CW-EXT12-STALE-REPORT", "stale-plan-report-rejected");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan,
    Reading() with { ReportBytes = Bytes("tampered report") }).DiagnosticCode ==
    "CW-EXT12-STALE-REPORT", "stale-report-bytes-rejected");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan with { ClockPeriodNs = 2m },
    Reading()).DiagnosticCode == "CW-EXT12-PLAN-INVALID",
    "timing-import-rejects-tampered-clock-plan");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan with
    { Steps = fpgaPlan.Steps.Reverse().ToArray() },
    Reading()).DiagnosticCode == "CW-EXT12-PLAN-INVALID",
    "timing-import-rejects-tampered-argv-plan");
Check(ExternalTargetReportImporter.Inspect(fpgaPlan,
    Reading() with { ToolInvocationDigest = "missing" }).Status ==
    ExternalTargetImplementationStatus.Blocked, "missing-tool-identity-rejected");

// Caller mutation must not alter an already returned plan fingerprint.
var original = fpgaPlan.PlanDigest;
fpga.Inputs["netlist"][0] ^= 1;
Check(fpgaPlan.PlanDigest == original &&
    ExternalTargetDescriptorAdapter.Plan(fpgaRequest).DiagnosticCode ==
    "CW-EXT12-INPUT-DIGEST", "mutable-input-replay-does-not-reuse-old-plan");
var immutableSteps = false;
try
{
    ((IList<ExternalTargetPlannedInvocation>)fpgaPlan.Steps)[0] = fpgaPlan.Steps[0];
}
catch (NotSupportedException) { immutableSteps = true; }
Check(immutableSteps, "plan-steps-not-mutable");

using var canceled = new CancellationTokenSource();
canceled.Cancel();
var canceledRefused = false;
try { await provider.ImplementAsync(asicRequest, canceled.Token); }
catch (OperationCanceledException) { canceledRefused = true; }
Check(canceledRefused, "cancellation-propagated");

Console.WriteLine($"EXT12 SMOKE PASS ({checks} checks): data-only, zero EDA invocations, zero PPA certification.");
