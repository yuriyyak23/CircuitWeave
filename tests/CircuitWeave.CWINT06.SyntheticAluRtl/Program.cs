using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge.External;

if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Requires pinned Linux isolation.");
if (args.Length != 2 || !Guid.TryParseExact(args[1], "N", out _))
    throw new ArgumentException("Expected a frozen input directory and a fresh run GUID (N).");
const string top = "synthetic_selected_carry_alu";
const string profileSha = "bcb35f29c683958a23a943123eeb98a378ff0d8d6965d97c243bbb5ee1d7cdf2";
const string simulatorSha = "7ce2bf7d6489719dafe4bf0e9cd340670bd19e67d972159098d09a8cedabf6ae";
string id = "u4-alu-" + args[1];
static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));
static void Check(bool ok, string why)
{
    if (!ok) throw new InvalidDataException(why);
}
static byte[] Read(string path, int max, string? pin = null)
{
    using var file = File.OpenRead(path);
    Check(file.Length > 0 && file.Length <= max, "Length outside bounds: " + path);
    byte[] data = new byte[file.Length];
    file.ReadExactly(data);
    Check(file.ReadByte() == -1 && (pin == null || Sha(data) == pin), "Input changed: " + path);
    return data;
}
static object Pin(byte[] b) => new { bytes = b.Length, sha256 = Sha(b) };
static object Image(Assembly assembly) => Pin(Read(assembly.Location, 32 << 20));
byte[] Input(string name, string? pin = null) => Read(Path.Combine(args[0], name), 2 << 20, pin);
byte[] source = Input("alu-source.cs.txt", "60d674321dbe7b32d83818446ca2f8b457cbc4dc4a494e4f61cba182c500ee8c");
byte[] symbol = Input("alu-symbol.txt");
Check(Encoding.UTF8.GetString(symbol) == "M:Fixture.AddWithSelectedCarry(System.Byte,System.Byte,System.Boolean)",
    "Wrong owned symbol.");
byte[] hwir = Input("generic-diagnostic-roslyn-extracted-selected-carry-cfg.hwir.json",
    "95e65ea34bef0dc845cc5943487751a9f7427e9a8ec67d46462698730bb3a43e");
var serializer = new CanonicalHwirSerializer();
var validated = new FailClosedHardwareIrValidator().Validate(serializer.Deserialize(hwir)).Validated
    ?? throw new InvalidDataException("HWIR failed revalidation.");
Check(validated.CanonicalDigest == "d2cdd5e630d572113861654c269948215147d0ca40c5f9c660713813280a9d13" &&
    validated.Design.TopModule == top && validated.Design.Modules.Single().Origin?.IdentityDigest == Sha(source) &&
    serializer.Serialize(validated).AsSpan().SequenceEqual(hwir), "Stale HWIR.");
byte[] mlir = Input(top + ".mlir", "d9fc56f18e7dc693b273229c43cd6c323bcb89b33abd38fdd41b137efb35f464");
byte[] tb = Input("synthetic_alu_tb.sv", "ecac29337b9653dceca4a9d79083d3c24e1adb438383f0fa3c21a291ca3a9018");
byte[] vectors = Input("alu-vectors.hex");
AluVectors.Validate(vectors);
AluVectors.SelfTest(vectors);
byte[] profile = Read(Path.Combine(AppContext.BaseDirectory, "emitter.json"), 16384, profileSha);
byte[] simulator = Read(Path.Combine(AppContext.BaseDirectory, "simulator.json"), 16384, simulatorSha);
var emitter = PrototypeLinuxRtlCandidateProfileV2.Read(profile, profileSha);
var simulation = PrototypeLinuxRtlCandidateVerifierProfileV1.Read(simulator, simulatorSha);
string target = Path.Combine(emitter.CandidateOutputRoot, id);
byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(new
{
    scope = "SyntheticOnly", requestedMode = "Prototype", id, top,
    inputs = "a:u8,b:u8,choose_carry:u1", outputs = "result:u8,cy:u1,ac:u1,z:u1,s:u1,p:u1",
    source = Pin(source), symbol = Pin(symbol), canonicalHwir = Pin(hwir),
    validatorDigest = validated.CanonicalDigest, mlir = Pin(mlir), bench = Pin(tb), vectors = Pin(vectors),
    producer = Pin(Input("CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll")),
    runner = Image(Assembly.GetExecutingAssembly()), toolBridge = Image(typeof(PrototypeLinuxRtlCandidateIsolationV2).Assembly),
    profileSha, simulatorSha
});
var request = new PrototypeLinuxRtlCandidateRequestV2("Prototype", id, Sha(requestBytes), "",
    Sha(source), Sha(symbol), mlir, target);
request = request with { InvocationSha256 = PrototypeLinuxRtlCandidateIsolationV2.ComputeInvocationSha256(request) };
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
var receipt = await new PrototypeLinuxRtlCandidateIsolationV2().EmitAsync(profile, profileSha, request, timeout.Token);
Check(receipt.RequestedMode == "Prototype" && receipt.EffectiveMode == "Prototype" &&
    receipt.Qualification == "CandidateOnly" && receipt.ExitCode == 0 &&
    receipt.ProfileSha256 == profileSha && receipt.ProfileStatus == "Proposed" &&
    receipt.EmitterSha256 == emitter.EmitterSha256 && receipt.ToolchainPackageArchiveSha256 == emitter.PackageArchiveSha256 &&
    receipt.RunId == id && receipt.RequestSha256 == Sha(requestBytes) && receipt.InvocationSha256 == request.InvocationSha256 &&
    receipt.SourceSha256 == Sha(source) && receipt.SelectedSymbolSha256 == Sha(symbol) &&
    receipt.MlirSha256 == Sha(mlir) && receipt.MlirBytes == mlir.Length &&
    receipt.CgroupCleanup == "PopulatedZeroAndRemoved" && receipt.Isolation == "cgroup-v2+bubblewrap" &&
    receipt.OutputFile == "candidate.sv", "Emitter receipt mismatch.");
byte[] rtl = Read(Path.Combine(target, "candidate.sv"), 1 << 20, receipt.OutputSha256);
Check(rtl.Length == receipt.OutputBytes, "RTL length mismatch.");
Console.WriteLine($"SyntheticOnly emitted {id} RTL={Sha(rtl)} bytes={rtl.Length}");
