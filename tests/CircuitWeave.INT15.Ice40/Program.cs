// SPDX-License-Identifier: GPL-3.0-only
// CW-INT-15 structural preflight assertions ONLY. These fixtures are not accepted
// RTL evidence; no real Yosys/nextpnr execution or timing signoff is claimed.
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.External;
using CircuitWeave.Verification;

int checks = 0;
void Check(bool condition, string title)
{
    if (!condition) throw new InvalidOperationException("CW-INT-15 FAIL: " + title);
    checks++;
    Console.WriteLine("PASS (preflight-only) " + title);
}
static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);
static string Hash(byte[] data) =>
    Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
static string H(char c) => new(c, 64);
static ExternalTargetToolPin Pin(string id) =>
    new(id, "fixture-not-installed", "/opt/unapproved/" + id, H('a'));

const string rtl = "module top(input clk, output led); assign led = clk; endmodule\n";
const string json = "{\"modules\":{\"top\":{\"ports\":{\"clk\":{\"direction\":\"input\",\"bits\":[2]},\"led\":{\"direction\":\"output\",\"bits\":[3]}}}}}";
const string pcf = "set_io clk B8\nset_io led A8\n";
ExternalTargetFlowDescriptor Descriptor(string rtlSource = rtl, string expectedNetlist = json,
    string pinFile = pcf) => new(
        ExternalTargetFlowKind.Ice40Hx8kCt256, "iCE40HX8K-CT256",
        "top", "clk", 10m,
        new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["rtl"] = Utf8(rtlSource),
            ["netlist"] = Utf8(expectedNetlist),
            ["constraints"] = Utf8(pinFile)
        },
        [Pin("yosys"), Pin("nextpnr-ice40")]);

static ExternalTargetImplementationRequest Request(ExternalTargetFlowDescriptor descriptor) =>
    new(ExternalTargetDescriptorAdapter.ComputeDescriptorDigest(descriptor),
        Hash(descriptor.Inputs["netlist"]), Hash(descriptor.Inputs["constraints"]), null)
    { Descriptor = descriptor };

static HardwareCompilationResult FixtureCompilation(string source = rtl, bool promoted = true,
    bool ladderPassed = true, bool candidateEmitted = true) =>
    new(promoted,
        Enum.GetValues<CompilationStage>().Select(stage =>
            new CompilationStageRecord(stage, CompilationStageStatus.Completed,
                "synthetic preflight fixture; not actual evidence")).ToArray(),
        [],
        new HardwareBackendResult(candidateEmitted,
            [new RtlSourceFile("top.sv", source, Hash(Utf8(source)))], [], "fixture"),
        new VerificationLadderResult("synthetic-only",
            ladderPassed ? VerificationDisposition.Passed : VerificationDisposition.NotRun,
            [], []));

var descriptor = Descriptor();
var request = Request(descriptor);
var compilation = FixtureCompilation();
var provider = new Ice40Hx8kTargetImplementationProvider(compilation);
var good = await provider.ImplementAsync(request, CancellationToken.None);
Check(good.Status == ExternalTargetImplementationStatus.NotRun &&
    good.DiagnosticCode == "CW-INT15-ISOLATION-NOT-APPROVED" &&
    good.Ice40Preflight is not null && !good.IsQualifiedPpa,
    "eligible-structural-inputs-still-not-run");
Check(good.TimingReportDigest is null && good.AreaReportDigest is null &&
    good.PlacedNetlistDigest is null && good.PhysicalDatabaseDigest is null &&
    good.ToolInvocationDigest is null, "no-native-output-or-invocation-fabricated");
var snapshot = good.Ice40Preflight!;
Check(snapshot.FileList.Count == 3 &&
    snapshot.FileList.Select(x => x.Role).SequenceEqual(["rtl", "netlist", "constraints"]) &&
    snapshot.FileList.Select(x => x.RelativePath).SequenceEqual(
        ["inputs/design.sv", "inputs/expected-synth.json", "inputs/pins.pcf"]),
    "fixed-ordered-data-only-filelist");
Check(snapshot.FileList[0].Sha256 == Hash(Utf8(rtl)) &&
    snapshot.FileList[1].Sha256 == Hash(Utf8(json)) &&
    snapshot.FileList[2].Sha256 == Hash(Utf8(pcf)) &&
    snapshot.AcceptedRtlSetDigest is { Length: 64 } &&
    snapshot.FileListDigest is { Length: 64 } &&
    snapshot.PortCoverageDigest is { Length: 64 }, "exact-frozen-input-hashes");
var second = await provider.ImplementAsync(request, CancellationToken.None);
Check(second.Ice40Preflight?.FileListDigest == snapshot.FileListDigest &&
    second.Ice40Preflight?.PortCoverageDigest == snapshot.PortCoverageDigest,
    "deterministic-repeated-preflight");

async Task Denies(ExternalTargetImplementationRequest r, HardwareCompilationResult? c,
    string code, string title)
{
    var result = await new Ice40Hx8kTargetImplementationProvider(c)
        .ImplementAsync(r, CancellationToken.None);
    Check(result.Status == ExternalTargetImplementationStatus.Blocked &&
        result.DiagnosticCode == code && result.Ice40Preflight is null &&
        !result.IsQualifiedPpa, title);
}
await Denies(request, null, "CW-INT15-RTL-NOT-ACCEPTED", "null-accepted-result");
await Denies(request, FixtureCompilation(promoted: false),
    "CW-INT15-RTL-NOT-ACCEPTED", "research-candidate-not-accepted");
await Denies(request, FixtureCompilation(ladderPassed: false),
    "CW-INT15-RTL-NOT-ACCEPTED", "missing-independent-ladder-disposition");
await Denies(request, FixtureCompilation(candidateEmitted: false),
    "CW-INT15-RTL-NOT-ACCEPTED", "backend-refused-candidate");
await Denies(request, FixtureCompilation(source: rtl + "// mutation\n"),
    "CW-INT15-RTL-DRIFT", "accepted-rtl-bytes-drift-after-freeze");
await Denies(Request(descriptor with { Part = "iCE40UP5K-SG48" }), compilation,
    "CW-EXT12-PART", "wrong-fpga-part-and-package");
await Denies(Request(Descriptor(pinFile: "set_io clk B8\n")), compilation,
    "CW-INT15-PCF-COVERAGE", "stale-missing-led-pcf-pin");
await Denies(Request(Descriptor(pinFile: "set_io clk B8\nset_io led B8\n")),
    compilation, "CW-EXT12-CLOCK", "duplicate-package-pad-refused");
await Denies(Request(Descriptor(pinFile: pcf + "set_io extra C8\n")),
    compilation, "CW-INT15-PCF-COVERAGE", "extra-unmatched-pcf-port");
await Denies(Request(Descriptor(expectedNetlist:
    "{\"modules\":{\"top\":{\"ports\":{\"clk\":{\"direction\":\"input\",\"bits\":[2]},\"led\":{\"direction\":\"output\",\"bits\":[3,4]}}}}}")),
    compilation, "CW-INT15-PORT-CONTRACT", "unqualified-vector-pinout-blocked");
await Denies(Request(Descriptor(expectedNetlist: "{\"modules\":{}}")),
    compilation, "CW-INT15-PORT-CONTRACT", "wrong-netlist-top-missing");
await Denies(Request(Descriptor(pinFile: "set_io clk B8\nset_io led A8\n"
    .Replace("led", "ld", StringComparison.Ordinal))), compilation,
    "CW-INT15-PCF-COVERAGE", "substituted-pcf-port");
await Denies(request with { NetlistDigest = H('0') }, compilation,
    "CW-EXT12-INPUT-DIGEST", "changed-expected-netlist-after-freeze");
await Denies(Request(descriptor with
    { ToolPins = [Pin("yosys"), Pin("nextpnr-ice40") with { Sha256 = "bad" }] }),
    compilation, "CW-EXT12-TOOL-PIN", "malformed-tool-pin-refused");
var substituted = await new Ice40Hx8kTargetImplementationProvider(compilation)
    .ImplementAsync(Request(descriptor with
    { ToolPins = [Pin("yosys") with { Sha256 = H('f') }, Pin("nextpnr-ice40")] }),
        CancellationToken.None);
Check(substituted.Status == ExternalTargetImplementationStatus.NotRun &&
    substituted.ToolInvocationDigest is null,
    "self-consistent-substituted-tool-pin-never-executes");

var plan = ExternalTargetDescriptorAdapter.Plan(request);
byte[] fakeTiming = Utf8("synthetic nextpnr timing; NO native provenance\n");
var fakeReading = new ExternalTargetTimingReading(plan.PlanDigest!, Hash(fakeTiming),
    fakeTiming, 1m, true, 0, H('e'));
Check(ExternalTargetReportImporter.Inspect(plan, fakeReading).Status ==
    ExternalTargetImplementationStatus.ReportOnly,
    "unattested-positive-slack-remains-report-only");
Check(ExternalTargetReportImporter.Inspect(plan,
    fakeReading with { WorstSlackNs = -1m }).Status ==
    ExternalTargetImplementationStatus.Blocked, "negative-slack-refused");
Check(ExternalTargetReportImporter.Inspect(plan,
    fakeReading with { UnconstrainedPathCount = 1 }).Status ==
    ExternalTargetImplementationStatus.Blocked, "unconstrained-timing-refused");
Check(ExternalTargetReportImporter.Inspect(plan,
    fakeReading with { ReportBytes = Utf8("substituted") }).DiagnosticCode ==
    "CW-EXT12-STALE-REPORT", "substituted-report-bytes-refused");


// CW-INT-15 extension: independent structural cross-check of self-supplied raw
// nextpnr JSON, routed ASC and exact mapped Yosys bytes. Test-only fixtures
// cannot prove native execution, independent equivalence or pinout qualification.
static string NextpnrJson(decimal achieved = 125m, decimal constraint = 100m) =>
    System.Text.Json.JsonSerializer.Serialize(new
    {
        utilization = new Dictionary<string, object>
        {
            ["ICESTORM_LC"] = new { used = 13, available = 7680 }
        },
        fmax = new Dictionary<string, object>
        {
            ["clk"] = new { achieved, constraint }
        }
    });
const string asc = ".device 8k\n.comment synthetic-only\n.io_tile 1 2\n";

Ice40RawReportBundle Bundle(string timing, string ascBytes = asc, string netlist = json,
    string invocation = "") =>
    new(fpgaPlan.PlanDigest!, snapshot.FileListDigest, snapshot.AcceptedRtlSetDigest,
        invocation == "" ? H('f') : invocation,
        [
            new Ice40RawArtifact("nextpnr-report", Utf8(timing), Hash(Utf8(timing))),
            new Ice40RawArtifact("placed-asc", Utf8(ascBytes), Hash(Utf8(ascBytes))),
            new Ice40RawArtifact("synth-netlist", Utf8(netlist), Hash(Utf8(netlist)))
        ]);
ExternalTargetImplementationObservation Import(Ice40RawReportBundle? raw) =>
    Ice40RawReportImporter.Inspect(request, compilation, raw);
void RawDeny(Ice40RawReportBundle raw, string diagnostic, string title)
{
    var observed = Import(raw);
    Check(observed.Status == ExternalTargetImplementationStatus.Blocked &&
        observed.DiagnosticCode == diagnostic &&
        observed.Ice40RawReport is null &&
        observed.ToolInvocationDigest is null &&
        !observed.IsQualifiedPpa, title);
}
string happyReport = NextpnrJson();
var happyBundle = Bundle(happyReport);
var raw = Import(happyBundle);
Check(raw.Status == ExternalTargetImplementationStatus.ReportOnly &&
    raw.DiagnosticCode == "CW-INT15-REPORT-UNATTESTED" &&
    raw.Ice40RawReport is { IsIndependentlyQualified: false } &&
    raw.Ice40RawReport.TrustState == "ReportOnly" &&
    raw.Ice40RawReport.AchievedFmaxMhz == 125m &&
    raw.Ice40RawReport.RequiredFmaxMhz == 100m &&
    !raw.IsQualifiedPpa, "bounded-native-shaped-output-is-report-only");
Check(raw.TimingReportDigest == Hash(Utf8(happyReport)) &&
    raw.AreaReportDigest == Hash(Utf8(happyReport)) &&
    raw.PhysicalDatabaseDigest == Hash(Utf8(asc)) &&
    raw.PlacedNetlistDigest is null &&
    raw.Ice40RawReport?.Artifacts.Count == 3 &&
    raw.Ice40RawReport.ReceiptDigest.Length == 64,
    "bounded-output-digests-are-actual-input-byte-hashes-not-independent");
Check(Import(happyBundle).Ice40RawReport?.ReceiptDigest ==
    raw.Ice40RawReport!.ReceiptDigest, "deterministic-raw-bundle-replay");
Check(Import(null).Status == ExternalTargetImplementationStatus.NotRun &&
    Import(null).TimingReportDigest is null, "missing-native-bundle-not-run");
RawDeny(happyBundle with { PlanDigest = H('0') },
    "CW-INT15-REPORT-STALE", "wrong-plan-provenance-refused");
RawDeny(happyBundle with { FileListDigest = H('0') },
    "CW-INT15-REPORT-STALE", "stale-input-filelist-refused");
RawDeny(happyBundle with { AcceptedRtlSetDigest = H('0') },
    "CW-INT15-REPORT-STALE", "stale-accepted-rtl-set-refused");
RawDeny(happyBundle with { ToolInvocationDigest = "bad" },
    "CW-INT15-REPORT-STALE", "invalid-claim-of-tool-audit-refused");
RawDeny(happyBundle with { Artifacts = happyBundle.Artifacts.Take(2).ToArray() },
    "CW-INT15-REPORT-STALE", "missing-asc-netlist-role-refused");
RawDeny(happyBundle with { Artifacts =
    [happyBundle.Artifacts[0], happyBundle.Artifacts[1], happyBundle.Artifacts[1]] },
    "CW-INT15-REPORT-STALE", "duplicate-output-role-refused");
RawDeny(happyBundle with { Artifacts =
    [happyBundle.Artifacts[0] with { Bytes = Utf8("tampered") },
     happyBundle.Artifacts[1], happyBundle.Artifacts[2]] },
    "CW-INT15-REPORT-STALE", "substituted-timing-report-bytes-refused");
RawDeny(Bundle(happyReport, netlist: "{\"modules\":{}}"),
    "CW-INT15-NETLIST-MISMATCH", "synthesized-netlist-not-equal-to-expected-pinned-bytes");
RawDeny(Bundle(happyReport, ascBytes: ".device 5k\n"),
    "CW-INT15-ASC-INCOMPLETE", "wrong-asc-device-refused");
RawDeny(Bundle(NextpnrJson(80m)),
    "CW-INT15-TIMING-FAIL", "native-shaped-negative-slack-refused");
RawDeny(Bundle(NextpnrJson(125m, 99m)),
    "CW-INT15-TIMING-CONSTRAINT", "wrong-clock-frequency-constraint-refused");
RawDeny(Bundle(happyReport.Replace("\"clk\"", "\"unexpected_clk\"", StringComparison.Ordinal)),
    "CW-INT15-TIMING-INCOMPLETE", "other-clock-domain-not-covered");
RawDeny(Bundle("{\"fmax\":{\"clk\":{\"achieved\":125,\"constraint\":100}},\"utilization\":{\"ICESTORM_LC\":{\"used\":2,\"available\":1}}}"),
    "CW-INT15-TIMING-INCOMPLETE", "impossible-device-utilization-refused");
RawDeny(Bundle("{\"fmax\":{\"clk\":{\"achieved\":125,\"achieved\":50,\"constraint\":100}},\"utilization\":{\"ICESTORM_LC\":{\"used\":1,\"available\":7680}}}"),
    "CW-INT15-TIMING-INCOMPLETE", "duplicate-json-metric-mutation-refused");
RawDeny(Bundle("{\"fmax\":{},\"utilization\":{}}"),
    "CW-INT15-TIMING-INCOMPLETE", "unconstrained-clock-report-refused");
var fakeInvocation = Import(Bundle(happyReport, invocation: H('b')));
Check(fakeInvocation.Status == ExternalTargetImplementationStatus.ReportOnly &&
    !fakeInvocation.IsQualifiedPpa && fakeInvocation.Ice40RawReport?.IsIndependentlyQualified == false,
    "forged-consistent-tool-invocation-never-promoted");
bool rawListReadonly = false;
try
{
    ((IList<Ice40FileIdentity>)raw.Ice40RawReport!.Artifacts)[0] =
        raw.Ice40RawReport.Artifacts[0];
}
catch (NotSupportedException) { rawListReadonly = true; }
Check(rawListReadonly, "raw-output-filelist-not-mutable");
using (var rawCancellation = new CancellationTokenSource())
{
    rawCancellation.Cancel();
    try
    {
        Ice40RawReportImporter.Inspect(request, compilation, happyBundle, rawCancellation.Token);
        Check(false, "raw-cancellation-must-throw");
    }
    catch (OperationCanceledException)
    {
        Check(true, "raw-cancellation-propagated");
    }
}

var frozenDigest = snapshot.FileListDigest;
descriptor.Inputs["rtl"][0] ^= 1;
Check(snapshot.FileListDigest == frozenDigest, "preflight-input-identity-frozen");
await Denies(request, compilation, "CW-EXT12-DESCRIPTOR-DIGEST",
    "subsequent-mutated-source-rejected");

bool immutable = false;
try { ((IList<Ice40FileIdentity>)snapshot.FileList)[0] = snapshot.FileList[0]; }
catch (NotSupportedException) { immutable = true; }
Check(immutable, "filelist-readonly");
using var canceled = new CancellationTokenSource();
canceled.Cancel();
try
{
    await provider.ImplementAsync(request, canceled.Token);
    Check(false, "cancellation-must-throw");
}
catch (OperationCanceledException)
{
    Check(true, "cancellation-propagates-before-preflight");
}

Console.WriteLine($"CW-INT-15 preflight fixture checks PASS ({checks}); " +
    "native synthesis/P&R/STA NOT RUN; qualified physical signoff BLOCKED.");
