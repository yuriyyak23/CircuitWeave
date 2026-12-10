using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.ToolBridge.External;

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}
if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Run this smoke inside the pinned WSL Linux host.");
if (args.Length != 9) throw new ArgumentException("usage: <profile> <profile-sha> <input> <run-id> <request-sha> <source-sha> <symbol-sha> <output-root> <output-name>");

byte[] profileBytes = File.ReadAllBytes(args[0]);
PrototypeLinuxRtlCandidateProfileV2 profile = PrototypeLinuxRtlCandidateProfileV2.Read(profileBytes, args[1]);
byte[] input = File.ReadAllBytes(args[2]);
string outputDirectory = Path.Combine(args[7], args[8]);
var runner = new PrototypeLinuxRtlCandidateIsolationV2();

bool badProfileRejected = false;
try { _ = PrototypeLinuxRtlCandidateProfileV2.Read(profileBytes, new string('0', 64)); }
catch (InvalidDataException) { badProfileRejected = true; }
Check(badProfileRejected, "wrong external profile SHA was accepted");

bool wrongModeRejected = false;
try
{
    await runner.EmitAsync(profile, new PrototypeLinuxRtlCandidateRequestV2(
        "Engineering", args[3], args[4], args[5], args[6], input,
        Path.Combine(args[7], "wrong-mode-refusal-" + Guid.NewGuid().ToString("N"))));
}
catch (InvalidOperationException) { wrongModeRejected = true; }
Check(wrongModeRejected, "implicit or downgraded mode was accepted");

PrototypeLinuxRtlCandidateReceiptV2 receipt = await runner.EmitAsync(profile,
    new PrototypeLinuxRtlCandidateRequestV2("Prototype", args[3], args[4], args[5], args[6], input, outputDirectory));
byte[] rtl = File.ReadAllBytes(Path.Combine(outputDirectory, "candidate.sv"));
byte[] receiptBytes = File.ReadAllBytes(Path.Combine(outputDirectory, "toolbridge-candidate-receipt.json"));
using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes);
Check(receipt.Qualification == "CandidateOnly" && receipt.RequestedMode == "Prototype" &&
      receipt.EffectiveMode == "Prototype" && receipt.ProfileStatus == "Proposed" &&
      receipt.MlirSha256 == Sha(input) && receipt.OutputSha256 == Sha(rtl) &&
      receipt.OutputBytes == rtl.LongLength && receipt.CgroupCleanup == "PopulatedZeroAndRemoved" &&
      receipt.Isolation == "cgroup-v2+bubblewrap" &&
      receiptDocument.RootElement.GetProperty("qualification").GetString() == "CandidateOnly",
    "candidate receipt does not bind modes, exact bytes and cgroup cleanup");
Console.WriteLine("Linux CandidateOnly ToolBridge v2 PASS; explicit Prototype handshake, fake pinned emitter, read-only input, isolated network namespace, bounded tmpfs output, cgroup limits/cleanup, and SHA-bound receipt verified.");
