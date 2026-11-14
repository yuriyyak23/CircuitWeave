// SPDX-License-Identifier: GPL-3.0-only
// EXT13 synthetic data-only tests. This SV was NOT emitted by ROHD, and no RTL simulator runs here.
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using CircuitWeave.Frontend.Roslyn.External;
using CircuitWeave.Frontend.Roslyn.External.Ecosystems;

static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Check(bool ok, string message)
{
    if (!ok) throw new Exception("EXT13 check failed: " + message);
}
static void Refuses(string code, Action action)
{
    try { action(); }
    catch (RohdOfflineRefusalException ex)
    {
        Check(ex.Code == code, $"Expected {code}; got {ex.Code}");
        return;
    }
    throw new Exception("Expected " + code + " refusal.");
}

const string DartSource = """
import 'package:rohd/rohd.dart';
// Illustrative API usage only: Dart is NOT executed by this smoke test.
class And2 extends Module {
  And2(Logic a, Logic b) : super(name: 'And2') {
    final aa = addInput('a', a);
    final bb = addInput('b', b);
    final y = addOutput('y');
    y <= aa & bb;
  }
}
""";
const string IllustrativeSv = """
module And2(input logic a, input logic b, output logic y);
  assign y = a & b;
endmodule
""";
const string Notice = """
BSD 3-Clause License
Copyright (C) 2021-2026 Intel Corporation
Synthetic test attribution; not a vendored third-party source distribution.
""";
var dart = B(DartSource);
var sv = B(IllustrativeSv);
var notice = B(Notice);
string Map(string srcDigest, string hdlDigest, int sourceLine = 8, int hdlLine = 2) =>
    System.Text.Json.JsonSerializer.Serialize(new {
        schema = "cw-ext13-origin-map/v1", source = "And2.dart", hdl = "And2.sv",
        sourceSha256 = srcDigest, hdlSha256 = hdlDigest,
        entries = new[] { new { sourceLine, hdlLine } }
    });
const string Diagnostics = """{"schema":"cw-ext13-diagnostics/v1","messages":[]}""";
var map = B(Map(Hash(dart), Hash(sv)));
var diag = B(Diagnostics);
// Independent literal digest for this *illustrative* fixture, NOT a ROHD-produced file.
Check(Hash(sv) == "f22da1ca1318755cdb5832d9c74859d7ee405fc4b78f04bd625e04a609ebd0a5",
    "fixed synthetic SV bytes drifted");
var files = new RohdOfflineSubmission(dart, sv, map, diag, notice);
var pins = new RohdOfflinePins(Hash(dart), Hash(sv), Hash(map), Hash(diag),
    Hash(notice), RohdOfflinePolicy.UpstreamCommit,
    RohdOfflinePolicy.PackageVersion, RohdOfflinePolicy.LicenseSpdx);
var shape = new RohdAnd2Shape("a", "b", "y", 1, false, 0, 0,
    false, false, false, 0, "bitwise-and");
var source = new AlternateHardwareSource("ROHD", RohdOfflinePolicy.LanguageVersion, pins.SourceSha256,
    "And2", RohdOfflinePolicy.MappingProfile);
RohdOfflineCandidateFrontend Front(RohdOfflinePins p, RohdOfflineSubmission s,
    RohdAnd2Shape sh) => new(p,s,sh);
AlternateHardwareHdlCandidate Export(RohdOfflineCandidateFrontend f,
    AlternateHardwareSource s) => f.ExportHdlCandidateAsync(s, CancellationToken.None)
    .GetAwaiter().GetResult();

var frontend = Front(pins, files, shape);
var first = Export(frontend, source);
var second = Export(frontend, source);
Check(first == second, "deterministic replay");
Check(first.HdlFormat == "SystemVerilog" &&
    first.HdlArtifactDigest == pins.SystemVerilogSha256 &&
    first.OriginMapDigest == pins.OriginMapSha256 &&
    first.DiagnosticDigest == pins.DiagnosticsSha256, "pinned candidate identity");
var copied = frontend.CopyUntrustedSystemVerilog();
Check(copied.SequenceEqual(sv), "raw candidate forwarded unchanged");
copied[0] ^= 0xff;
Check(frontend.CopyUntrustedSystemVerilog().SequenceEqual(sv), "copy-out isolation");
Check(frontend.CopyUntrustedOriginMapJson().SequenceEqual(map) &&
    frontend.CopyUntrustedDiagnosticsJson().SequenceEqual(diag),
    "sidecar copy-out");
sv[0] ^= 0xff;
dart[0] ^= 0xff;
map[0] ^= 0xff;
diag[0] ^= 0xff;
notice[0] ^= 0xff;
Check(Export(frontend, source) == first, "copy-in isolation");

var fresh = B(IllustrativeSv);
RohdOfflineSubmission With(byte[]? d = null, byte[]? h = null, byte[]? m = null,
    byte[]? g = null, byte[]? n = null) =>
    new(d ?? B(DartSource), h ?? fresh, m ?? B(Map(pins.SourceSha256,pins.SystemVerilogSha256)),
        g ?? B(Diagnostics), n ?? B(Notice));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins, With(h:B(IllustrativeSv.Replace("a & b", "a | b"))),shape),source));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins, With(d:B(DartSource+"\n// mutant")),shape),source));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins, With(g:B(Diagnostics+" ")),shape),source));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins, With(n:B(Notice+"bad")),shape),source));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins, With(m:B(Map(pins.SourceSha256,pins.SystemVerilogSha256)+" ")),shape),source));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins,With(),shape),source with { SourceSetDigest = new string('0',64) }));
Refuses(RohdRefusalCodes.DigestMismatch, () =>
    Export(Front(pins with { SystemVerilogSha256 = new string('f',64) },With(),shape),source));
Refuses(RohdRefusalCodes.UnsupportedLanguage, () =>
    Export(Front(pins,With(),shape),source with { Ecosystem="SME" }));
Refuses(RohdRefusalCodes.UnsupportedLanguage, () =>
    Export(Front(pins,With(),shape),source with { LanguageVersion="Dart" }));
Refuses(RohdRefusalCodes.UnsupportedLanguage, () =>
    Export(Front(pins,With(),shape),source with { LanguageVersion="Dart/3.7.0" }));
Refuses(RohdRefusalCodes.UnsupportedLanguage, () =>
    Export(Front(pins,With(),shape),source with { MappingProfileId="unknown" }));
Refuses(RohdRefusalCodes.UnsupportedLanguage, () =>
    Export(Front(pins,With(),shape),source with { TopComponent="../And2" }));
Refuses(RohdRefusalCodes.LicenseRefused, () =>
    Export(Front(pins with { LicenseSpdx="GPL-3.0-only" },With(),shape),source));
Refuses(RohdRefusalCodes.UnpinnedProducer, () =>
    Export(Front(pins with { PackageVersion="0.6.11" },With(),shape),source));
Refuses(RohdRefusalCodes.UnpinnedProducer, () =>
    Export(Front(pins with { UpstreamCommit=new string('a',40) },With(),shape),source));
foreach (var mutation in new[]
{
    shape with { Width=2 },
    shape with { Signed=true },
    shape with { PackedDimensions=1 },
    shape with { UnpackedDimensions=1 },
    shape with { HasClock=true },
    shape with { HasReset=true },
    shape with { AllowsXz=true },
    shape with { LatencyCycles=1 },
    shape with { Operation="bitwise-or" },
    shape with { InputA="x" }
})
    Refuses(RohdRefusalCodes.UnsupportedShape,
        () => Export(Front(pins,With(),mutation),source));

void RefuseMap(string json)
{
    var bytes = B(json);
    var p = pins with { OriginMapSha256 = Hash(bytes) };
    Refuses(RohdRefusalCodes.InvalidMap,
        () => Export(Front(p, With(m:bytes),shape),source));
}
RefuseMap("{}");
RefuseMap("{broken");
RefuseMap(Map(pins.SourceSha256, new string('a',64)));
RefuseMap(Map(pins.SourceSha256, pins.SystemVerilogSha256).Replace("And2.dart","../evil.dart"));
RefuseMap(Map(pins.SourceSha256, pins.SystemVerilogSha256).Replace("\"sourceLine\":8","\"sourceLine\":0"));
RefuseMap(Map(pins.SourceSha256, pins.SystemVerilogSha256).Replace("\"hdlLine\":2","\"hdlLine\":\"2\""));
RefuseMap(Map(pins.SourceSha256, pins.SystemVerilogSha256).Replace("\"schema\":","\"schema\":\"duplicate\",\"schema\":"));
RefuseMap(Map(pins.SourceSha256, pins.SystemVerilogSha256).Replace("\"sourceLine\":8","\"sourceLine\":999999"));
RefuseMap(Map(pins.SourceSha256, pins.SystemVerilogSha256).Replace("\"hdlLine\":2","\"hdlLine\":99"));
void RefuseDiag(string json)
{
    var bytes = B(json);
    Refuses(RohdRefusalCodes.InvalidDiagnostics,
        () => Export(Front(pins with { DiagnosticsSha256=Hash(bytes) },
            With(g:bytes),shape),source));
}
RefuseDiag("{bad");
RefuseDiag("""{"schema":"cw-ext13-diagnostics/v1","messages":["warning"]}""");
RefuseDiag("""{"schema":"cw-ext13-diagnostics/v1","messages":[],"status":"passed"}""");
RefuseDiag("""{"schema":"cw-ext13-diagnostics/v1","schema":"cw-ext13-diagnostics/v1","messages":[]}""");
Refuses(RohdRefusalCodes.InvalidInput, () => Front(pins, With(h:[]), shape));
Refuses(RohdRefusalCodes.InvalidInput,
    () => Front(pins, With(d:new byte[256*1024+1]), shape));
using (var canceled = new CancellationTokenSource())
{
    canceled.Cancel();
    try
    {
        frontend.ExportHdlCandidateAsync(source, canceled.Token).GetAwaiter().GetResult();
        throw new Exception("Expected cancellation.");
    }
    catch (OperationCanceledException) { }
}

// An attacker can self-repin an HDL semantic mutation. The *narrow textual
// fixture gate* must now refuse it even when all caller-supplied hashes agree.
// No such text gate proves the fidelity of a separately generated ROHD file.
void RefuseRepinnedHdl(string text)
{
    var bytes = B(text);
    var mm = B(Map(pins.SourceSha256, Hash(bytes)));
    var trusted = pins with { SystemVerilogSha256=Hash(bytes),
        OriginMapSha256=Hash(mm) };
    Refuses(RohdRefusalCodes.InvalidHdl,
        () => Export(Front(trusted, With(h:bytes,m:mm),shape),source));
}
RefuseRepinnedHdl(IllustrativeSv.Replace("a & b", "a | b"));
RefuseRepinnedHdl(IllustrativeSv.Replace("a & b", "1'bx"));
RefuseRepinnedHdl(IllustrativeSv.Replace("assign y = a & b;", "always_ff @(posedge a) y <= b;"));
RefuseRepinnedHdl(IllustrativeSv.Replace("endmodule", "endmodule\nmodule Trojan; endmodule"));
RefuseRepinnedHdl(IllustrativeSv.Replace("endmodule", "`define BAD 1\nendmodule"));
RefuseRepinnedHdl(IllustrativeSv.Replace("assign y", "/*hidden*/assign y"));
RefuseRepinnedHdl(IllustrativeSv.Replace("input logic a", "input logic [1:0] a"));
RefuseRepinnedHdl(IllustrativeSv.Replace("output logic y", "output wire y"));
RefuseRepinnedHdl(IllustrativeSv.Replace("assign y", "assign z"));
RefuseRepinnedHdl(IllustrativeSv.Replace("endmodule", "endmodule\u0000"));

var validWhitespace = B("  module And2 ( input logic a, input logic b, output logic y );\r\n assign y=a&b;\r\nendmodule  ");
var whitespaceMap = B(Map(pins.SourceSha256, Hash(validWhitespace)));
var whitespacePins = pins with { SystemVerilogSha256=Hash(validWhitespace),
    OriginMapSha256=Hash(whitespaceMap) };
Check(Export(Front(whitespacePins, With(h:validWhitespace,m:whitespaceMap),shape),source)
    .HdlArtifactDigest == Hash(validWhitespace),
    "only ASCII whitespace variation is allowed by fixture gate");

var invalidUtf8 = new byte[] { 0xC3, 0x28 };
var invalidMap = B(Map(Hash(invalidUtf8), pins.SystemVerilogSha256));
var invalidPins = pins with { SourceSha256=Hash(invalidUtf8),
    OriginMapSha256=Hash(invalidMap) };
Refuses(RohdRefusalCodes.InvalidHdl,
    () => Export(Front(invalidPins,With(d:invalidUtf8,m:invalidMap),shape),
        source with { SourceSetDigest=Hash(invalidUtf8) }));

// Deliberately arbitrary, self-repinned *source* passes byte/profile checks.
// This demonstrates absence of C#/Dart-source-to-RTL equivalence authority.
var arbitraryDart = B("void main() { throw StateError('not hardware'); }");
var arbitraryMap = B(Map(Hash(arbitraryDart), pins.SystemVerilogSha256, sourceLine:1));
var arbitraryPins = pins with { SourceSha256=Hash(arbitraryDart),
    OriginMapSha256=Hash(arbitraryMap) };
var sourceOnlyCandidate = Export(Front(arbitraryPins,
    With(d:arbitraryDart,m:arbitraryMap),shape),
    source with { SourceSetDigest=Hash(arbitraryDart) });
Check(sourceOnlyCandidate.HdlArtifactDigest == pins.SystemVerilogSha256,
    "arbitrary repinned Dart is only candidate; never equivalent or verified");

// Only a *synthetic* four-vector golden function sanity check, not actual RTL comparison.
var vectorCount = 0;
for (int a=0; a<=1; a++)
for (int b=0; b<=1; b++)
{
    Check((a & b) == ((a==1 && b==1) ? 1 : 0), "independent AND truth table");
    if ((a | b) != (a & b)) vectorCount++;
}
Check(vectorCount == 2, "OR mutation differs in two input vectors");
Console.WriteLine("EXT13 PASS: 1 fixture-profile candidate replay, defensive copies, digest/language/HDL-shape/map/diagnostic refusals, synthetic AND/OR truth-table mutation.");
Console.WriteLine("NOT RUN: Dart/ROHD generation, real RTL lint/simulation, ToolBridge EDA, independent golden equivalence.");
