using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CircuitWeave.IP.External;
using CircuitWeave.IP.External.CsrGeneration;

var checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new Exception("EXT09 FAIL: " + name);
}
void Deny(string code, Action action)
{
    checks++;
    try { action(); }
    catch (CsrContractException error) when (error.Code == code) { return; }
    throw new Exception("EXT09 expected " + code);
}
static string Hash(byte[] bytes) => CsrContract.Sha256(bytes);
static string D(char c) => new(c, 64);

var map = new CsrRegisterMap("csr_demo", CsrBusProtocol.Apb4, CsrEndianness.Little,
    32, true,
    [
        new CsrRegister("CTRL", 0, 32, 0x01020304, CsrSoftwareAccess.ReadWrite),
        new CsrRegister("STATUS", 4, 32, 0x5a, CsrSoftwareAccess.ReadOnly),
        new CsrRegister("TRIGGER", 8, 32, 0, CsrSoftwareAccess.WriteOnly)
    ]);
var source = CsrContract.SystemRdlBytes(map);
var text = Encoding.UTF8.GetString(source);
Check(text.Contains("sw = rw;") && text.Contains("sw = r;") &&
    text.Contains("sw = w;") && text.Contains("reset = 32'h01020304;") &&
    text.Contains("CTRL @ 0x0000;") && text.Contains("STATUS @ 0x0004;"),
    "typed SystemRDL source semantics and explicit byte addresses");
Check(CsrContract.SystemRdlBytes(map with
    { Registers = map.Registers.Reverse().ToArray() }).SequenceEqual(source),
    "deterministic ordering and hash");
Check(Hash(source) != Hash(CsrContract.SystemRdlBytes(map with
    { Registers = [map.Registers[0] with { ResetValue = 0x01020305 }, ..map.Registers.Skip(1)] })),
    "source reset mutation changes pin");
Deny("EXT09_OVERLAP", () => CsrContract.Validate(map with { Registers =
    [map.Registers[0], map.Registers[1] with { ByteOffset = 0 }] }));
// SystemRDL reserved tokens must not reach a tool as malformed identifiers.
// Accellera SystemRDL 2.0 keywords (Table 2), reserved words (Annex D),
// and sample conservative built-in property-name restrictions.
foreach (var reserved in (
    "abstract accesstype addressingtype addrmap alias all bit boolean bothedge " +
    "compact component componentwidth constraint default encode enum external " +
    "false field fullalign hw inside internal level longint mem na negedge " +
    "nonsticky number onreadtype onwritetype posedge property r rclr ref reg " +
    "regalign regfile rset ruser rw rw1 signal string struct sw this true type " +
    "unsigned w w1 wclr woclr woset wot wr wset wuser wzc wzs wzt " +
    "alternate byte int precedencetype real shortint shortreal signed with within " +
    "name desc reset regwidth fieldwidth accesswidth alignment value onread onwrite " +
    "counter next").Split(' ', StringSplitOptions.RemoveEmptyEntries))
{
    Deny("EXT09_SPEC", () => CsrContract.Validate(map with { Name = reserved }));
    Deny("EXT09_SPEC", () => CsrContract.Validate(map with
    {
        Registers = [map.Registers[0] with { Name = reserved }, ..map.Registers.Skip(1)]
    }));
}

Deny("EXT09_OVERLAP", () => CsrContract.Validate(map with { Registers =
    [map.Registers[0] with { ByteOffset = 2 }] }));
Deny("EXT09_SEMANTICS", () => CsrContract.Validate(map with { Registers =
    [map.Registers[0] with { ResetValue = 0x1_0000_0000 }] }));
Deny("EXT09_SEMANTICS", () => CsrContract.Validate(map with { Registers =
    [map.Registers[0] with { Access = (CsrSoftwareAccess)99 }] }));
Deny("EXT09_SEMANTICS", () => CsrContract.Validate(map with { Registers =
    [map.Registers[0] with { WidthBits = 16 }] }));
Deny("EXT09_UNSUPPORTED", () => CsrContract.Validate(map with
    { Endian = CsrEndianness.Big }));
Deny("EXT09_UNSUPPORTED", () => CsrContract.Validate(map with
    { ByteEnables = false }));
Deny("EXT09_UNSUPPORTED", () => CsrContract.Validate(map with
    { Bus = (CsrBusProtocol)99 }));
Deny("EXT09_SPEC", () => CsrContract.Validate(map with
    { Registers = [map.Registers[0], map.Registers[0] with { Name = "ctrl", ByteOffset = 4 }] }));

// Manual expected bus trace: this test oracle does not import generated RTL.
var reference = new CsrSoftwareReference(map);
Check(reference.TryRead(0, out var reset) && reset == 0x01020304,
    "independent numeric reset expectation");
Check(reference.TryWrite(0, 0xdeadbeef, 0b0010) &&
    reference.TryRead(0, out var masked) && masked == 0x0102be04,
    "little-endian byte lane 1 replaces exactly 8 bits");
Check(reference.TryWrite(0, 0xffffffff, 0) &&
    reference.TryRead(0, out var unchanged) && unchanged == 0x0102be04,
    "zero byte strobes preserve state");
Check(!reference.TryWrite(4, 0, 0xf) &&
    reference.TryRead(4, out var ro) && ro == 0x5a, "RO policy");
Check(!reference.TryRead(8, out _) &&
    reference.TryWrite(8, 0x3456789a, 0xf), "WO policy");
Check(!reference.TryRead(12, out _) && !reference.TryWrite(12, 1, 0xf),
    "unmapped address is not a register");
reference.Reset();
Check(reference.TryRead(0, out var afterReset) && afterReset == 0x01020304,
    "reset restores original value");

// Not an executable and never invoked: a synthetic fully-qualified path on any OS.
var fixtureAbsolutePath = Path.GetFullPath("peakrdl-fixture-not-installed");
var pin = new CsrToolPin("peakrdl", "1.2.3", fixtureAbsolutePath,
    D('a'), D('b'));
// Synthetic test-only digest/version: NEVER a real approved executable pin.
ExternalRegisterGenerationRequest Request(CsrRegisterMap m) => new(
    Hash(CsrContract.SystemRdlBytes(m)), m.Bus == CsrBusProtocol.Apb4 ? "apb4" : "axi4-lite",
    D('c'), ["sv", "c-header", "html"])
{
    Specification = m,
    ToolPin = pin
};
var req = Request(map);
var missing = await new PeakRdlCsrAdapter().GenerateAsync(req, CancellationToken.None);
Check(missing.Status == CsrGenerationStatus.Unavailable &&
    missing.DiagnosticCode == "EXT09_TOOL_UNAVAILABLE" &&
    missing.RtlDigest is null, "no approved host => unavailable, never homebrew RTL");
var fixtureHost = new FixtureOnlyHost();
var adapter = new PeakRdlCsrAdapter(fixtureHost);
var output = await adapter.GenerateAsync(req, CancellationToken.None);
Check(output.Status == CsrGenerationStatus.Candidate &&
    output.DiagnosticCode == "EXT09_CANDIDATE_ONLY" &&
    output.CanonicalSourceSha256 == Hash(source) &&
    output.TargetSha256 == D('c') &&
    output.OutputSha256.Count == 4 && output.RtlDigest?.Length == 64,
    "mock receipts produce UNVERIFIED candidate only");
Check(fixtureHost.Count == 1 && fixtureHost.Plan is { } plan &&
    plan.Commands.Count == 3 && plan.TargetSha256 == D('c') &&
    Path.IsPathFullyQualified(pin.ExecutablePath) &&
    fixtureHost.Plan.InputSha256 == Hash(source) &&
    plan.Commands[0].Arguments.SequenceEqual(
        ["regblock", "input.rdl", "-o", "rtl", "--cpuif", "apb4-flat"]) &&
    plan.Commands[1].Arguments.SequenceEqual(
        ["c-header", "input.rdl", "-o", "include/csr.h"]) &&
    plan.Commands[2].Arguments.SequenceEqual(
        ["html", "input.rdl", "-o", "docs"]),
    "fixed PeakRDL command vectors; no shell or workspace args");

var recordedPlan = fixtureHost.Plan!;
var firstCommand = recordedPlan.Commands[0];
var baselineCommandDigest = CsrContract.CommandDigest(recordedPlan, firstCommand);
Check(baselineCommandDigest == CsrContract.CommandDigest(recordedPlan, firstCommand),
    "command fingerprint reproducible");
Check(baselineCommandDigest != CsrContract.CommandDigest(
    recordedPlan with { TargetSha256 = D('d') }, firstCommand),
    "command fingerprint binds target");
Check(baselineCommandDigest != CsrContract.CommandDigest(
    recordedPlan with { InputSha256 = D('d') }, firstCommand),
    "command fingerprint binds source");
Check(baselineCommandDigest != CsrContract.CommandDigest(
    recordedPlan, firstCommand with { Arguments = ["regblock", "modified.rdl"] }),
    "command fingerprint binds argv");
Check(baselineCommandDigest != CsrContract.CommandDigest(
    recordedPlan with { ExpectedOutputs = ["unknown-file.sv"] }, firstCommand),
    "command fingerprint binds expected file closure");
Check(baselineCommandDigest != CsrContract.CommandDigest(
    recordedPlan with { Pin = pin with { DependencyClosureSha256 = D('f') } },
    firstCommand), "command fingerprint binds runtime dependency closure");


async Task Reject(ExternalRegisterGenerationRequest r, string code)
{
    var result = await adapter.GenerateAsync(r, CancellationToken.None);
    Check(result.Status == CsrGenerationStatus.Rejected && result.DiagnosticCode == code &&
        result.RtlDigest is null, "reject " + code);
}
await Reject(req with { RegisterContractDigest = D('d') }, "EXT09_INPUT_PIN");
await Reject(req with
{
    Specification = map with
    {
        Registers = [map.Registers[0] with { ResetValue = 0x01020305 },
            ..map.Registers.Skip(1)]
    }
}, "EXT09_INPUT_PIN");
await Reject(req with
{
    Specification = map with
    {
        Registers = [map.Registers[0] with { Access = CsrSoftwareAccess.ReadOnly },
            ..map.Registers.Skip(1)]
    }
}, "EXT09_INPUT_PIN");
await Reject(req with
{
    Specification = map with
    {
        Registers = [map.Registers[0], map.Registers[1] with { ByteOffset = 0 }]
    }
}, "EXT09_OVERLAP");

await Reject(req with { BusProtocol = "apb3" }, "EXT09_INPUT_PIN");
await Reject(req with { TargetDigest = "not-a-sha" }, "EXT09_INPUT_PIN");
await Reject(req with { RequestedOutputFormats = ["sv", "sv", "html"] }, "EXT09_INPUT_PIN");
await Reject(req with { Specification = map with { Endian = CsrEndianness.Big } },
    "EXT09_UNSUPPORTED");
await Reject(req with { ToolPin = pin with { ExecutableSha256 = "latest" } },
    "EXT09_TOOL_PIN");
await Reject(req with { ToolPin = pin with { ExecutablePath = "peakrdl" } },
    "EXT09_TOOL_PIN");
var axi = map with { Bus = CsrBusProtocol.Axi4Lite };
var axiResult = await adapter.GenerateAsync(Request(axi), CancellationToken.None);
Check(axiResult.Status == CsrGenerationStatus.Candidate &&
    fixtureHost.Plan!.Commands[0].Arguments.Last() == "axi4-lite-flat",
    "exact alternate AXI4-Lite bus selection");

fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { ExitCode = 1 }, ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");

fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { CommandSha256 = D('9') },
        ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");
fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { CommandSha256 = result.Receipts[1].CommandSha256 },
        ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");
fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { InvocationSha256 = result.Receipts[1].InvocationSha256 },
        ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");

fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { OutputTruncated = true }, ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");
fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { ExecutableSha256 = D('0') }, ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");
fixtureHost.Change = result => result with { Receipts =
    [result.Receipts[0] with { DependencyClosureSha256 = D('0') },
        ..result.Receipts.Skip(1)] };
await Reject(req, "EXT09_TOOL_RESULT");
fixtureHost.Change = result => result with { Artifacts =
    [result.Artifacts[0] with { DeclaredSha256 = D('0') }, ..result.Artifacts.Skip(1)] };
await Reject(req, "EXT09_OUTPUT_HASH");
fixtureHost.Change = result => result with { Artifacts =
    [result.Artifacts[0] with { Bytes = Encoding.UTF8.GetBytes("stale") },
        ..result.Artifacts.Skip(1)] };
await Reject(req, "EXT09_OUTPUT_HASH");
fixtureHost.Change = result => result with { Artifacts = result.Artifacts.Skip(1).ToArray() };
await Reject(req, "EXT09_OUTPUT_HASH");
fixtureHost.Change = null;
fixtureHost.Available = false;
Check((await adapter.GenerateAsync(req, CancellationToken.None)).Status ==
    CsrGenerationStatus.Unavailable, "tool host missing => unavailable");
Console.WriteLine("EXT09 PASS: " + checks +
    " contract/negative/fixture-only checks. REAL PEAKRDL/SV SIMULATION NOT RUN.");

internal sealed class FixtureOnlyHost : IApprovedCsrToolHost
{
    public int Count { get; private set; }
    public CsrGenerationPlan? Plan { get; private set; }
    public bool Available { get; set; } = true;
    public Func<CsrApprovedHostResult, CsrApprovedHostResult>? Change { get; set; }

    public Task<CsrApprovedHostResult?> RunAsync(CsrGenerationPlan plan, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Count++;
        Plan = plan;
        if (!Available) return Task.FromResult<CsrApprovedHostResult?>(null);
        var receipts = plan.Commands.Select(c =>
            new CsrToolReceipt(c.Id, plan.Pin.ExecutableSha256,
                plan.Pin.DependencyClosureSha256, plan.Pin.Version,
                CsrContract.Sha256(Encoding.UTF8.GetBytes("synthetic-invocation:" + c.Id)),
                0, false)
            {
                CommandSha256 = CsrContract.CommandDigest(plan, c)
            }).ToArray();
        // Deliberately NON-RTL fixture output. Tests check pin/status/hash handling only.
        var artifacts = plan.ExpectedOutputs.Select(p =>
        {
            var bytes = Encoding.UTF8.GetBytes("synthetic-not-vendor-generated:" + p);
            return new CsrOutputArtifact(p, bytes, CsrContract.Sha256(bytes));
        }).ToArray();
        CsrApprovedHostResult result = new(receipts, artifacts);
        return Task.FromResult<CsrApprovedHostResult?>(Change is null ? result : Change(result));
    }
}
