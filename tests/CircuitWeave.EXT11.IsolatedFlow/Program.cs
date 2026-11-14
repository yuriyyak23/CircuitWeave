// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Orchestration.External.IsolatedFlows;

static void Check(bool condition, string label)
{
    if (!condition) throw new Exception("EXT11 failed: " + label);
}
static string Sha(string s) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
static string Edam(string file = "rtl/top.sv", string type = "systemVerilogSource") =>
    "{\"name\":\"fixture\",\"toplevel\":[\"top\"],\"files\":[{\"name\":\"" +
    file + "\",\"file_type\":\"" + type + "\"}]}";
static EdamReadOnlyLock Lock(string json) => new(
    "fixture-flow", Sha(json),
    [new EdamFilePin("rtl/top.sv", new string('a', 64))],
    [new EdamDependencyPin("vendor.core", new string('b', 64))],
    new EdamArtifactPin("fusesoc", "2.4.1", new string('c', 64)),
    new EdamArtifactPin("edalize", "0.6.1", new string('d', 64)));
static OfflineEdamFlowPlanner Planner(string json, EdamReadOnlyLock? pin = null) =>
    new(Encoding.UTF8.GetBytes(json), pin ?? Lock(json));
static void Refused(Action operation, string code, string label)
{
    try
    {
        operation();
        throw new Exception("EXT11 accepted dangerous case: " + label);
    }
    catch (EdamPlanRefusalException e)
    {
        Check(e.Code == code, label + " unexpected refusal code " + e.Code);
    }
}
static async Task RefusedAsync(Func<Task> operation, string code, string label)
{
    try
    {
        await operation();
        throw new Exception("EXT11 accepted dangerous async case: " + label);
    }
    catch (EdamPlanRefusalException e)
    {
        Check(e.Code == code, label + " unexpected refusal code " + e.Code);
    }
}

var source = Edam();
var mutable = Encoding.UTF8.GetBytes(source);
var planner = new OfflineEdamFlowPlanner(mutable, Lock(source));
mutable[0] = 0; // Mutating caller-owned EDAM after admission cannot change the frozen plan.
var first = await planner.PlanAsync(Sha(source), CancellationToken.None);
var second = await planner.PlanAsync(Sha(source), CancellationToken.None);
var snapshot = await planner.DescribeAsync(Sha(source));
Check(first == second && first.GeneratedPlanDigest is { Length: 64 } &&
    first.InputSetDigest == snapshot.LockDigest &&
    first.RequiresNestedProcessIsolation, "frozen plan identity and execution risk");
Check(first.RequiredCapabilityIds.Contains("edam.read-only/v1") &&
    first.PlannedArtifactRoles.All(x => x.StartsWith("unqualified.", StringComparison.Ordinal)),
    "no accepted RTL/evidence capability");
Check(snapshot.Sources.Count == 1 &&
    snapshot.Sources[0].Path == "rtl/top.sv" &&
    snapshot.Sources[0].Sha256 == new string('a', 64) &&
    snapshot.Dependencies.Count == 1 && snapshot.TopLevel == "top",
    "read-only EDAM filelist and dependency pins");
Check(planner.DescribeAsync(Sha(source)).Result.FlowPlan.GeneratedPlanDigest ==
    first.GeneratedPlanDigest, "deterministic replay");
// EDAM specifies toplevel as an array. Keep the scoped adapter explicitly
// single-top and fail closed on multi-top flows rather than dropping a module.
Refused(() => Planner(source.Replace("\"toplevel\":[\"top\"]",
        "\"toplevel\":\"top\"")),
    Ext11RefusalCodes.InvalidEdam, "legacy scalar toplevel is not EDAM");
Refused(() => Planner(source.Replace("\"toplevel\":[\"top\"]",
        "\"toplevel\":[]")),
    Ext11RefusalCodes.InvalidEdam, "zero top levels");
Refused(() => Planner(source.Replace("\"toplevel\":[\"top\"]",
        "\"toplevel\":[\"top\",\"other\"]")),
    Ext11RefusalCodes.InvalidEdam, "multiple top levels");
Refused(() => Planner(source.Replace("\"toplevel\":[\"top\"]",
        "\"toplevel\":[null]")),
    Ext11RefusalCodes.InvalidEdam, "null top-level element");
Refused(() => Planner(source.Replace("\"toplevel\":[\"top\"]",
        "\"toplevel\":[\"../secret\"]")),
    Ext11RefusalCodes.InvalidEdam, "unsafe top-level element");
var independent = Planner(source);
Check((await independent.PlanAsync(Sha(source), CancellationToken.None)).GeneratedPlanDigest ==
    first.GeneratedPlanDigest, "same EDAM and lock in a distinct planner");
var changedPin = Lock(source) with
{
    Files = [new EdamFilePin("rtl/top.sv", new string('f', 64))]
};
Check((await Planner(source, changedPin).PlanAsync(Sha(source), CancellationToken.None))
    .GeneratedPlanDigest != first.GeneratedPlanDigest, "different file pin changes plan digest");
// A separate valid Verilog/VHDL source may be inspected without execution.
foreach (var (path, type) in new[]
{
    ("rtl/top.v", "verilogSource"),
    ("rtl/top.vhd", "vhdlSource"),
    ("rtl/top.vhdl", "vhdlSource")
})
{
    var edam = Edam(path, type);
    var testLock = Lock(edam) with
    {
        Files = [new EdamFilePin(path, new string('a', 64))]
    };
    Check((await Planner(edam, testLock).DescribeAsync(Sha(edam)))
        .Sources.Single().FileType == type, "supported source suffix " + path);
}
Refused(() => planner.PlanAsync(new string('f', 64), CancellationToken.None)
        .GetAwaiter().GetResult(),
    Ext11RefusalCodes.MissingLock, "wrong requested digest");
Refused(() => Planner(source, Lock(source) with { EdamSha256 = new string('0', 64) }),
    Ext11RefusalCodes.MissingLock, "modified EDAM content lock");
Refused(() => Planner(source, Lock(source) with
    { Files = [new EdamFilePin("rtl/other.sv", new string('a', 64))] }),
    Ext11RefusalCodes.MissingLock, "missing source file pin");
Refused(() => Planner(source, Lock(source) with
    { Files = [new EdamFilePin("rtl/top.sv", new string('0', 64)),
               new EdamFilePin("RTL/TOP.SV", new string('1', 64))] }),
    Ext11RefusalCodes.MissingLock, "case-aliased pin");
Refused(() => Planner(source, Lock(source) with
    { Dependencies = [new EdamDependencyPin("vendor.core", new string('b', 64)),
                      new EdamDependencyPin("VENDOR.CORE", new string('a', 64))] }),
    Ext11RefusalCodes.MissingLock, "case-aliased dependency");
Refused(() => Planner(source, Lock(source) with
    { Edalize = new EdamArtifactPin("edalize", "latest", new string('d', 64)) }),
    Ext11RefusalCodes.MissingLock, "floating version");
Refused(() => Planner(source, Lock(source) with
    { FuseSoc = new EdamArtifactPin("fusesoc", "2.4.1", "wrong") }),
    Ext11RefusalCodes.MissingLock, "foreign or wrong executable pin");
Refused(() => Planner(source, Lock(source) with
    { Edalize = new EdamArtifactPin("arbitrary-python", "0.6.1", new string('d', 64)) }),
    Ext11RefusalCodes.MissingLock, "unregistered provider identity");

// Unknown fields are dangerous even if an otherwise safe filelist is present.
void UnsafeField(string suffix, string label) =>
    Refused(() => Planner(source[..^1] + suffix + "}"),
        Ext11RefusalCodes.UnsupportedRisk, label);
UnsafeField(",\"hooks\":{\"pre_build\":[\"sh nested.sh\"]}", "nested script hook");
UnsafeField(",\"scripts\":[\"./nested.sh\"]", "nested executable script");
UnsafeField(",\"executable\":\"/usr/bin/foreign-tool\"", "foreign binary");
UnsafeField(",\"tool_options\":{\"make\":{\"jobs\":2}}", "opaque tool options");
UnsafeField(",\"downloads\":[\"https://example.invalid/tool\"]", "network download");
UnsafeField(",\"environment\":{\"HOME\":\"/workspace/secrets\"}", "workspace secrets");
UnsafeField(",\"parameters\":{\"PATH\":\"/untrusted\"}", "implicit PATH");
UnsafeField(",\"network\":true", "network-enabled manifest");
Refused(() => Planner(source.Replace("\"name\":\"fixture\"", "\"name\":\"fixture\",\"name\":\"evil\"")),
    Ext11RefusalCodes.InvalidEdam, "duplicate JSON object key");
Refused(() => Planner(source.Replace("\"files\":[", "\"files\":[],\"files\":[")),
    Ext11RefusalCodes.InvalidEdam, "duplicate files key");
Refused(() => Planner("garbage"), Ext11RefusalCodes.InvalidEdam, "invalid JSON");
Refused(() => Planner(Edam("rtl/run.sh", "user")), Ext11RefusalCodes.UnsupportedRisk,
    "unknown file type that can hold executable code");
// File type labels alone are not sufficient: a script or mismatched HDL suffix
// must never be silently called a source-file candidate.
foreach (var (path, type) in new[]
{
    ("rtl/run.sh", "systemVerilogSource"),
    ("rtl/download.py", "verilogSource"),
    ("rtl/config.tcl", "vhdlSource"),
    ("rtl/design.v", "systemVerilogSource"),
    ("rtl/design.sv", "verilogSource"),
    ("rtl/design.sv", "vhdlSource"),
    ("rtl/include.svh", "systemVerilogSource"),
    ("rtl/DESIGN.SV", "systemVerilogSource")
})
    Refused(() => Planner(Edam(path, type)), Ext11RefusalCodes.UnsupportedRisk,
        "file type/extension spoofing " + path);

// Every filesystem path is a relative, safe representation, not an opened mount.
foreach (var badPath in new[]
{
    "../secret.sv", "/etc/passwd", "rtl/../../secret.sv", "rtl\\top.sv",
    "C:/Windows/tool.exe", ".ssh/id_rsa", "rtl//top.sv",
    "rtl/./top.sv", "https://example.invalid/a.sv", "rtl/top.sv;sh",
    "rtl/CON.sv", "rtl/AuX.sv", "rtl/COM1.sv", "LPT9/rtl/top.sv",
    "rtl/name./top.sv", "rtl/name.", "rtl/NUL.vhd"
})
{
    Refused(() => Planner(Edam(badPath)), Ext11RefusalCodes.UnsafePath,
        "path escape " + badPath);
}
Refused(() => Planner(source, Lock(source) with
    { Files = [new EdamFilePin("../secrets", new string('a', 64))] }),
    Ext11RefusalCodes.UnsafePath, "lock path escape");
Refused(() => Planner(source, Lock(source) with
    { Files = Array.Empty<EdamFilePin>() }),
    Ext11RefusalCodes.Limit, "empty lock closure");
Refused(() => Planner(new string('a', 65_537), Lock(source)),
    Ext11RefusalCodes.Limit, "oversize EDAM");
Refused(() => Planner(source.Replace("\"name\":\"rtl/top.sv\"",
        "\"name\":\"rtl/top.sv\",\"extra\":\"sh script\"")),
    Ext11RefusalCodes.UnsupportedRisk, "unknown nested file property");

// Pins are assertions: a caller cannot turn them into a trusted native execution step.
var goodPolicy = ProposedEdaSandboxPolicy.RestrictedDefault;
Check(goodPolicy.Review().Count == 0, "restricted proposal has no textual policy violations");
void BadPolicy(ProposedEdaSandboxPolicy p, string label) =>
    Check(p.Review().Count != 0, "undetected policy defect: " + label);
BadPolicy(goodPolicy with { InputMount = "/workspace" }, "unexpected input mount");
BadPolicy(goodPolicy with { OutputMount = "/secrets" }, "unexpected output mount");
BadPolicy(goodPolicy with { NetworkDenied = false }, "network enabled");
BadPolicy(goodPolicy with { HostSecretsDenied = false }, "HOME/secrets mount");
BadPolicy(goodPolicy with { ImplicitPathDenied = false }, "implicit PATH");
BadPolicy(goodPolicy with { KillEntireProcessTree = false }, "orphaned child");
BadPolicy(goodPolicy with { MaxDescendants = 10000 }, "process explosion");
BadPolicy(goodPolicy with { MaxOutputBytes = long.MaxValue }, "unbounded generated output");
BadPolicy(goodPolicy with { Timeout = TimeSpan.FromDays(1) }, "unbounded timeout");

var executor = new RefusingIsolatedEdaFlowExecutor();
await RefusedAsync(() => executor.ExecuteAsync(first, "approved-by-user", goodPolicy),
    Ext11RefusalCodes.NoSandbox, "explicit approval still cannot launch");
await RefusedAsync(() => executor.ExecuteAsync(first, null,
        goodPolicy with { NetworkDenied = false }),
    Ext11RefusalCodes.NoSandbox, "bad sandbox still cannot launch");
await RefusedAsync(() => executor.ExecuteAsync(null, "approved", null),
    Ext11RefusalCodes.NoSandbox, "null execution plan cannot launch");
using var canceled = new CancellationTokenSource();
canceled.Cancel();
try
{
    await planner.PlanAsync(Sha(source), canceled.Token);
    throw new Exception("EXT11 planning ignored cancellation");
}
catch (OperationCanceledException) { }
try
{
    await executor.ExecuteAsync(first, "approved", goodPolicy, canceled.Token);
    throw new Exception("EXT11 execution ignored cancellation");
}
catch (OperationCanceledException) { }

Console.WriteLine("EXT11 PASS: bounded read-only EDAM, strict pins, negative fixtures,");
Console.WriteLine("deterministic unqualified plan, cancellation, and unconditional execution refusal.");
Console.WriteLine("NO EDA INVOCATIONS, NO SANDBOX CLAIM, NO VERIFICATION AUTHORITY.");
