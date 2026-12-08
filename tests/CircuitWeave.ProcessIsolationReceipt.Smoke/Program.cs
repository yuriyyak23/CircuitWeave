using CircuitWeave.Cli;
using System.Security.Cryptography;

string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");
byte[] positive = File.ReadAllBytes(Path.Combine(fixtureRoot, "positive-candidate.json"));
string fixtureSha = Convert.ToHexStringLower(SHA256.HashData(positive));
if (fixtureSha != "f85065f031f71c25200965429a85c43e898f6490c26c9c7da38cbe636820904b")
    throw new InvalidOperationException("Shared Core/HB/Studio receipt fixture bytes drifted.");
var artifact = new CSharpHlsProcessIsolationArtifactPinV1("hwir", "hardwareIr", 3, new string('e', 64));
var pins = new CSharpHlsProcessIsolationReceiptPinsV1(
    "csharp-hls-produce-v1-" + new string('1', 64), "Prototype", "Prototype", new string('1', 64), new string('2', 64),
    new string('7', 64), "csharp-hls-produce-v1:" + new string('3', 64) + ":" + new string('4', 64), new string('3', 64), new string('4', 64),
    new string('5', 64), new string('6', 64), 4242, 134095968000000000, new string('8', 64), new string('9', 64),
    8, 536870912, 180000, new string('b', 64), new string('c', 64), [artifact]);
if (CSharpHlsProcessIsolationReceiptReaderV1.ComputeArtifactSetSha256([artifact]) != "3a84151845d357dcbab13aa779e4d963f6f65931190551aec6c7ff85a553f181")
    throw new InvalidOperationException("Artifact-set digest formula drifted.");
if (!CSharpHlsProcessIsolationReceiptReaderV1.TryRead(positive, pins, out var view, out string error) || view is null ||
    view.Disposition != "CandidateOnly" || view.Admission != "NotAdmitted" || view.Authentication != CSharpHlsProcessIsolationReceiptReaderV1.AuthenticationNotEstablished)
    throw new InvalidOperationException("Positive shared receipt fixture was refused: " + error);
foreach (string name in new[] { "unknown-version", "capability-enabled", "mode-mismatch", "process-id-mismatch", "timeout", "cleanup-failed", "artifact-hash-mismatch" })
{
    byte[] refusal = File.ReadAllBytes(Path.Combine(fixtureRoot, "compat-negative", name + ".json"));
    if (CSharpHlsProcessIsolationReceiptReaderV1.TryRead(refusal, pins, out _, out _))
        throw new InvalidOperationException("Refusal fixture was admitted: " + name);
}
if (CSharpHlsProcessIsolationReceiptReaderV1.TryRead(positive, pins with { ProcessId = 4243 }, out _, out _))
    throw new InvalidOperationException("Mismatched externally pinned process identity was admitted.");
Console.WriteLine("Core isolation receipt reader: shared positive fixture, seven refusals, external process pin mismatch, canonical artifact digest and CandidateOnly/NotAdmitted/authentication-not-established invariants passed.");
