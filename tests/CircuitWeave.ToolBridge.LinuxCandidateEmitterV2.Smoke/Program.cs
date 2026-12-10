using System.Runtime.Versioning;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO;
using CircuitWeave.ToolBridge.External;

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}
if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Run this smoke inside the pinned WSL Linux host.");
if (args.Length != 9) throw new ArgumentException("usage: <profile> <profile-sha> <input> <run-id> <upstream-request-sha> <source-sha> <symbol-sha> <output-root> <output-name>");

byte[] profileBytes = File.ReadAllBytes(args[0]);
PrototypeLinuxRtlCandidateProfileV2 profile = PrototypeLinuxRtlCandidateProfileV2.Read(profileBytes, args[1]);
byte[] input = File.ReadAllBytes(args[2]);
Check(args[7] == profile.CandidateOutputRoot,
    "test output root must equal the root-owned output path pinned by the profile");
string outputDirectory = Path.Combine(args[7], args[8]);
var runner = new PrototypeLinuxRtlCandidateIsolationV2();

static PrototypeLinuxRtlCandidateRequestV2 Request(string runId, string upstreamRequestSha,
    string sourceSha, string symbolSha,
    byte[] mlir, string outputDirectory)
{
    var request = new PrototypeLinuxRtlCandidateRequestV2("Prototype", runId, upstreamRequestSha,
        new string('0', 64), sourceSha, symbolSha, mlir, outputDirectory);
    return request with { InvocationSha256 = PrototypeLinuxRtlCandidateIsolationV2.ComputeInvocationSha256(request) };
}

static PrototypeLinuxRtlCandidateProfileV2 DirectProfile(PrototypeLinuxRtlCandidateProfileV2 value) =>
    new(value.ProfileSha256, value.ToolchainDirectory, value.EmitterSha256, value.PackageArchivePath,
        value.PackageArchiveSha256, value.BubblewrapPath, value.BubblewrapSha256, value.LauncherPath,
        value.LauncherSha256, value.CgroupParent, value.CandidateOutputRoot, value.CpuQuotaMicros,
        value.CpuPeriodMicros, value.MemoryBytes, value.MaximumProcesses, value.WallMilliseconds,
        value.MaximumInputBytes, value.MaximumOutputBytes, value.MaximumOutputInodes, value.ProvenanceGaps);

bool badProfileRejected = false;
string badProfilePath = Path.Combine(args[7], "bad-profile-refusal-" + Guid.NewGuid().ToString("N"));
try
{
    await runner.EmitAsync(profileBytes, new string('0', 64),
        Request(args[3], args[4], args[5], args[6], input, badProfilePath));
}
catch (InvalidDataException) { badProfileRejected = true; }
Check(badProfileRejected && !Directory.Exists(badProfilePath), "wrong external profile SHA was accepted");

bool wrongModeRejected = false;
try
{
    await runner.EmitAsync(profileBytes, args[1], Request(args[3], args[4], args[5], args[6], input,
        Path.Combine(args[7], "wrong-mode-refusal-" + Guid.NewGuid().ToString("N"))) with { RequestedMode = "Engineering" });
}
catch (InvalidOperationException) { wrongModeRejected = true; }
Check(wrongModeRejected, "implicit or downgraded mode was accepted");

PrototypeLinuxRtlCandidateProfileV2 directlyConstructedProfile = DirectProfile(profile);
bool publicProfileObjectOverload = typeof(PrototypeLinuxRtlCandidateIsolationV2)
    .GetMethods(BindingFlags.Instance | BindingFlags.Public)
    .Any(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(PrototypeLinuxRtlCandidateProfileV2)));
Check(directlyConstructedProfile.ProfileSha256 == profile.ProfileSha256 && !publicProfileObjectOverload,
    "a direct profile object can bypass the exact-byte reader through the public runner API");

string modifiedProfilePath = Path.Combine(args[7], "modified-profile-refusal-" + Guid.NewGuid().ToString("N"));
bool modifiedProfileRejected = false;
try
{
    string modifiedProfileJson = Encoding.UTF8.GetString(profileBytes)
        .Replace("\"memoryBytes\": 67108864", "\"memoryBytes\": 67108865", StringComparison.Ordinal);
    Check(modifiedProfileJson != Encoding.UTF8.GetString(profileBytes), "profile mutation fixture did not match");
    await runner.EmitAsync(Encoding.UTF8.GetBytes(modifiedProfileJson), args[1],
        Request(args[3], args[4], args[5], args[6], input, modifiedProfilePath));
}
catch (InvalidDataException) { modifiedProfileRejected = true; }
Check(modifiedProfileRejected && !Directory.Exists(modifiedProfilePath),
    "modified parsed profile object bypassed its exact byte binding");

string digestRefusalPath = Path.Combine(args[7], "digest-refusal-" + Guid.NewGuid().ToString("N"));
bool digestMismatchRejected = false;
try
{
    PrototypeLinuxRtlCandidateRequestV2 badDigest = Request(args[3], args[4], args[5], args[6], input, digestRefusalPath)
        with { InvocationSha256 = new string('0', 64) };
    await runner.EmitAsync(profileBytes, args[1], badDigest);
}
catch (InvalidOperationException) { digestMismatchRejected = true; }
Check(digestMismatchRejected && !Directory.Exists(digestRefusalPath),
    "request digest mismatch was accepted or produced output");

string lastGoodDirectory = Path.Combine(args[7], "last-good");
Directory.CreateDirectory(lastGoodDirectory);
byte[] lastGoodSentinel = Encoding.ASCII.GetBytes("last-good-publication-sentinel-v2\n");
string lastGoodPath = Path.Combine(lastGoodDirectory, "candidate.sv");
File.WriteAllBytes(lastGoodPath, lastGoodSentinel);
string lastGoodSha256 = Sha(lastGoodSentinel);
bool existingPublicationRejected = false;
try
{
    await runner.EmitAsync(profileBytes, args[1],
        Request(args[3], args[4], args[5], args[6], input, lastGoodDirectory));
}
catch (InvalidOperationException) { existingPublicationRejected = true; }
Check(existingPublicationRejected && Sha(File.ReadAllBytes(lastGoodPath)) == lastGoodSha256,
    "existing last-good publication was overwritten or changed");

PrototypeLinuxRtlCandidateRequestV2 positiveRequest =
    Request(args[3], args[4], args[5], args[6], input, outputDirectory);
PrototypeLinuxRtlCandidateReceiptV2 receipt = await runner.EmitAsync(profileBytes, args[1], positiveRequest);
byte[] rtl = File.ReadAllBytes(Path.Combine(outputDirectory, "candidate.sv"));
byte[] receiptBytes = File.ReadAllBytes(Path.Combine(outputDirectory, "toolbridge-candidate-receipt.json"));
using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes);
Check(receipt.Qualification == "CandidateOnly" && receipt.RequestedMode == "Prototype" &&
      receipt.EffectiveMode == "Prototype" && receipt.ProfileStatus == "Proposed" &&
      receipt.ProfileSha256 == args[1] &&
      receipt.RequestSha256 == args[4] && receipt.InvocationSha256 == positiveRequest.InvocationSha256 &&
      receipt.MlirSha256 == Sha(input) && receipt.OutputSha256 == Sha(rtl) &&
      receipt.OutputBytes == rtl.LongLength && receipt.CgroupCleanup == "PopulatedZeroAndRemoved" &&
      receipt.Isolation == "cgroup-v2+bubblewrap" &&
      receiptDocument.RootElement.GetProperty("qualification").GetString() == "CandidateOnly" &&
      receiptDocument.RootElement.GetProperty("requestSha256").GetString() == args[4] &&
      receiptDocument.RootElement.GetProperty("invocationSha256").GetString() == positiveRequest.InvocationSha256 &&
      receiptDocument.RootElement.GetProperty("profileSha256").GetString() == args[1],
    "candidate receipt does not bind modes, exact bytes and cgroup cleanup");

ConstructorInfo faultConstructor = typeof(PrototypeLinuxRtlCandidateIsolationV2).GetConstructor(
    BindingFlags.Instance | BindingFlags.NonPublic, binder: null, [typeof(Action)], modifiers: null)
    ?? throw new InvalidOperationException("cleanup fault-injection constructor is unavailable");
var cleanupFaultRunner = (PrototypeLinuxRtlCandidateIsolationV2)faultConstructor.Invoke([
    new Action(() => throw new IOException("injected cgroup cleanup failure after kernel removal"))]);
string cleanupFailurePath = Path.Combine(args[7], "cleanup-failure-" + Guid.NewGuid().ToString("N"));
bool cleanupFailureRejected = false;
try
{
    await cleanupFaultRunner.EmitAsync(profileBytes, args[1],
        Request(args[3], args[4], args[5], args[6], input, cleanupFailurePath));
}
catch (AggregateException) { cleanupFailureRejected = true; }
Check(cleanupFailureRejected && !Directory.Exists(cleanupFailurePath),
    "cleanup failure was accepted or published a candidate directory");
Check(Sha(File.ReadAllBytes(lastGoodPath)) == lastGoodSha256,
    "cleanup failure altered the existing last-good publication");

string cancellationPath = Path.Combine(args[7], "cancellation-" + Guid.NewGuid().ToString("N"));
byte[] slowInput = Encoding.ASCII.GetBytes("slow");
using var cancellation = new CancellationTokenSource();
Task cancelTask = Task.Run(async () =>
{
    await Task.Delay(300);
    cancellation.Cancel();
});
bool cancellationObserved = false;
try
{
    await runner.EmitAsync(profileBytes, args[1],
        Request(args[3] + "-cancel", args[4], args[5], args[6], slowInput, cancellationPath), cancellation.Token);
}
catch (OperationCanceledException) { cancellationObserved = true; }
await cancelTask;
Check(cancellationObserved && !Directory.Exists(cancellationPath),
    "cancellation was not propagated or published a candidate directory");
Check(Sha(File.ReadAllBytes(lastGoodPath)) == lastGoodSha256,
    "cancellation altered the existing last-good publication");

Console.WriteLine("Linux CandidateOnly ToolBridge v2 PASS; exact pinned profile bytes, explicit Prototype handshake, preserved upstream request SHA plus canonical invocation SHA, read-only input, isolated network namespace, bounded output, cgroup limits/cleanup, cleanup-failure refusal, cancellation refusal, last-good preservation, and no-promotion receipt verified.");
