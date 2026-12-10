using System.Security.Cryptography;
using CircuitWeave.ToolBridge.External;

static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

if (!OperatingSystem.IsLinux())
{
    Console.WriteLine("NotRun: requires Linux .NET runtime on the pinned WSL cgroup-v2 + bubblewrap host.");
    return 0;
}
if (args.Length != 11)
    throw new ArgumentException("usage: <profile> <profile-sha> <candidate.sv> <run-id> <request-sha> <source-sha> <symbol-sha> <output-root> <output-name> <iverilog-sha> <vvp-sha>");

byte[] profileBytes = File.ReadAllBytes(args[0]);
var profile = PrototypeLinuxRtlCandidateVerifierProfileV1.Read(profileBytes, args[1]);
byte[] candidate = File.ReadAllBytes(args[2]);
Check(args[7] == profile.CandidateOutputRoot, "output root differs from exact pinned profile");
byte[] requestShaBytes = Convert.FromHexString(args[4]);
Check(requestShaBytes.Length == 32, "invalid upstream request SHA");
byte[] sourceHash = Convert.FromHexString(args[5]);
byte[] symbolHash = Convert.FromHexString(args[6]);
Check(sourceHash.Length == 32 && symbolHash.Length == 32, "invalid source/symbol SHA");
var verifier = new PrototypeLinuxRtlCandidateVerifierV1();

PrototypeLinuxRtlCandidateVerificationRequestV1 Make(string run, byte[] rtl, string output) {
    var request = new PrototypeLinuxRtlCandidateVerificationRequestV1("Prototype", run, args[4], new string('0',64), args[5], args[6], rtl, output);
    return request with { InvocationSha256 = PrototypeLinuxRtlCandidateVerifierV1.ComputeInvocationSha256(request) };
}

string positiveOutput = Path.Combine(args[7], args[8]);
PrototypeLinuxRtlCandidateVerificationReceiptV1 receipt = await verifier.VerifyAsync(profileBytes, args[1], args[9], args[10], Make(args[3], candidate, positiveOutput));
Check(receipt.Qualification == "CandidateOnly" && receipt.EffectiveMode == "Prototype" && receipt.Result == "PASS-GETLOW-65536", "positive receipt status mismatch");
Check(File.ReadAllBytes(Path.Combine(positiveOutput, "candidate.sv")).SequenceEqual(candidate), "published RTL bytes changed");
byte[] successfulReceiptBytes = File.ReadAllBytes(Path.Combine(positiveOutput, "verification-receipt.json"));
Console.WriteLine($"Positive=PASS; CandidateRtlSha256={receipt.CandidateRtlSha256}; TestbenchSha256={receipt.TestbenchSha256}; Receipt={Path.Combine(positiveOutput, "verification-receipt.json")}");

string mutantText = System.Text.Encoding.UTF8.GetString(candidate);
Check(mutantText.Contains("value[7:0]", StringComparison.Ordinal), "exact candidate does not contain expected narrowed slice");
byte[] mutant = System.Text.Encoding.UTF8.GetBytes(mutantText.Replace("value[7:0]", "value[6:0]", StringComparison.Ordinal));
string mutantOutput = Path.Combine(args[7], args[8] + "-mutant");
bool mutantRejected = false;
try { _ = await verifier.VerifyAsync(profileBytes, args[1], args[9], args[10], Make(args[3] + "-mutant", mutant, mutantOutput)); }
catch (InvalidOperationException) { mutantRejected = true; }
Check(mutantRejected && !Directory.Exists(mutantOutput), "narrowed-slice mutation passed or published evidence");
Check(File.ReadAllBytes(Path.Combine(positiveOutput, "candidate.sv")).SequenceEqual(candidate), "failed mutation altered the previous successful RTL evidence");
Check(File.ReadAllBytes(Path.Combine(positiveOutput, "verification-receipt.json")).SequenceEqual(successfulReceiptBytes), "failed mutation altered or removed the previous successful receipt");
Console.WriteLine("Mutation=[7:0]->[6:0] REJECTED; Published=false; SourceToRtl=Unmapped; Qualification=CandidateOnly");
return 0;
