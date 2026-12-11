using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.ToolBridge.External;

static string Sha(ReadOnlySpan<byte> b) => Convert.ToHexStringLower(SHA256.HashData(b));
static void Require(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
if (args.Length != 4) throw new ArgumentException("usage: <candidate-root> <profile.json> <profile-sha256> <source-file-relative-path>");
string root = Path.GetFullPath(args[0]);
byte[] profileBytes = File.ReadAllBytes(args[1]);
Require(Sha(profileBytes) == args[2], "profile external SHA mismatch");
using JsonDocument pins = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "input", "input-pins.json")));
JsonElement p = pins.RootElement;
string runId = p.GetProperty("runId").GetString()!;
Require(runId == "20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f", "run id mismatch");
Require(p.GetProperty("qualification").GetString() == "CandidateOnly" &&
        p.GetProperty("requestedMode").GetString() == "Prototype" &&
        p.GetProperty("canonicalHwir").GetString() == "NotRun" &&
        p.GetProperty("strictValidation").GetString() == "Refused(HWI0301)" &&
        p.GetProperty("sourceRevision").GetString() == "NotEstablished" &&
        p.GetProperty("sourceToRtl").GetString() == "Unmapped" &&
        p.GetProperty("producerEffectiveMode").GetString() == "NotEstablished", "candidate status pins changed");
byte[] mlir = File.ReadAllBytes(Path.Combine(root, "input", "design.mlir"));
Require(Sha(mlir) == p.GetProperty("mlirSha256").GetString(), "MLIR SHA mismatch");
byte[] source = File.ReadAllBytes(Path.Combine(root, args[3]));
Require(Sha(source) == p.GetProperty("sourceFileSha256").GetString(), "frozen source SHA mismatch");
string output = Path.Combine(root, "rtl-emission");
Require(!Directory.Exists(output) && !File.Exists(output), "refusing to overwrite emitter output");
var request = new PrototypeLinuxRtlCandidateRequestV2("Prototype", runId,
    p.GetProperty("requestSha256").GetString()!, "", Sha(source),
    p.GetProperty("selectedSymbolSha256").GetString()!, mlir, output);
request = request with { InvocationSha256 = PrototypeLinuxRtlCandidateIsolationV2.ComputeInvocationSha256(request) };
PrototypeLinuxRtlCandidateReceiptV2 receipt = await new PrototypeLinuxRtlCandidateIsolationV2()
    .EmitAsync(profileBytes, args[2], request);
Require(receipt.Qualification == "CandidateOnly" && receipt.RequestedMode == "Prototype" &&
        receipt.EffectiveMode == "Prototype" && receipt.RunId == runId && receipt.ExitCode == 0 &&
        receipt.RequestSha256 == request.RequestSha256 && receipt.SourceSha256 == request.SourceSha256 &&
        receipt.SelectedSymbolSha256 == request.SelectedSymbolSha256 && receipt.MlirSha256 == Sha(mlir) &&
        receipt.CgroupCleanup == "PopulatedZeroAndRemoved" && receipt.Isolation == "cgroup-v2+bubblewrap" &&
        receipt.ProfileStatus == "Proposed", "emitter receipt failed request/mode/isolation checks");
byte[] rtl = File.ReadAllBytes(Path.Combine(output, "candidate.sv"));
Require(rtl.LongLength == receipt.OutputBytes && Sha(rtl) == receipt.OutputSha256, "RTL bytes differ from receipt");
File.WriteAllBytes(Path.Combine(output, "emission-receipt.json"), JsonSerializer.SerializeToUtf8Bytes(receipt, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS isolated Prototype CandidateOnly emission; request={request.RequestSha256}; MLIR={Sha(mlir)}; RTL={Sha(rtl)} bytes={rtl.Length}; profile={receipt.ProfileSha256}");
