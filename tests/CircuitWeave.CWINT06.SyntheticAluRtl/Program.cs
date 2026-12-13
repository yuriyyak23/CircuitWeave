using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge.External;

if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Requires pinned Linux isolation.");
if (args.Length != 4 || !Guid.TryParseExact(args[1], "N", out _))
    throw new ArgumentException("Expected a frozen input directory and a fresh run GUID (N), producer and fixture SHA-256.");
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
byte[] tb = Input("synthetic_alu_tb.sv", "5cf4ecfee6c925a7804e81301da2ada26affc802dcfc3f871e37a38bb13a6c70");
byte[] vectors = Input("alu-vectors.hex");
AluVectors.Validate(vectors);
AluVectors.SelfTest(vectors);
byte[] profile = Read(Path.Combine(AppContext.BaseDirectory, "emitter.json"), 16384, profileSha);
byte[] simulator = Read(Path.Combine(AppContext.BaseDirectory, "simulator.json"), 16384, simulatorSha);
var emitter = PrototypeLinuxRtlCandidateProfileV2.Read(profile, profileSha);
var simulation = PrototypeLinuxRtlCandidateVerifierProfileV1.Read(simulator, simulatorSha);
string target = Path.Combine(emitter.CandidateOutputRoot, id);
Check(emitter.CandidateOutputRoot == simulation.CandidateOutputRoot &&
    emitter.BubblewrapSha256 == simulation.BubblewrapSha256 && emitter.LauncherSha256 == simulation.LauncherSha256,
    "Conflicting toolchain isolation settings.");
byte[] producer = Input("CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll", args[2]);
byte[] fixture = Input("fixture.dll", args[3]);
byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(new
{
    scope = "SyntheticOnly", requestedMode = "Prototype", id, top,
    inputs = "a:u8,b:u8,choose_carry:u1", outputs = "result:u8,cy:u1,ac:u1,z:u1,s:u1,p:u1",
    source = Pin(source), symbol = Pin(symbol), canonicalHwir = Pin(hwir),
    validatorDigest = validated.CanonicalDigest, mlir = Pin(mlir), bench = Pin(tb), vectors = Pin(vectors),
    producer = Pin(producer), fixture = Pin(fixture),
    runtime = Environment.Version.ToString(), validator = Image(typeof(CanonicalHwirSerializer).Assembly),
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

// Pin the first isolated export before trusting the follow-up replay; no arbitrary SV is executed.
Check(Sha(rtl) == "27e8525b81d98d2c0d1c957714485936537ab7695963cd0081b031012d65caa3", "CIRCT replay drift.");
string text = new UTF8Encoding(false, true).GetString(rtl);
AluPortInventory.Validate(text);
AluPortInventory.SelfTest(text);
const string equation = "assign cy = $signed(_GEN_0) > 32'shFF;";
Check(text.Split(equation).Length == 2, "Expected exactly one CY expression.");
string changed = text.Replace(equation, "assign cy = $signed(_GEN_0) <= 32'shFF;", StringComparison.Ordinal);
AluPortInventory.Validate(changed);
byte[] mutant = Encoding.UTF8.GetBytes(changed);
Check(text.Split("assign ac =").Length == 2, "Expected exactly one AC expression.");
string swapped = text.Replace("assign cy =", "assign temp_out =").Replace("assign ac =", "assign cy =")
    .Replace("assign temp_out =", "assign ac =");
AluPortInventory.Validate(swapped);
byte[] swap = Encoding.UTF8.GetBytes(swapped);
const string marker = "PASS-SYNTHETIC-ALU-131072";
var results = new Dictionary<string, byte[]>(StringComparer.Ordinal)
{
    ["runner.dll"] = Read(Assembly.GetExecutingAssembly().Location, 32 << 20),
    ["validator.dll"] = Read(typeof(CanonicalHwirSerializer).Assembly.Location, 32 << 20),
    ["toolBridge.dll"] = Read(typeof(PrototypeLinuxRtlCandidateIsolationV2).Assembly.Location, 32 << 20),
    ["producer.dll"] = producer, ["fixture.dll"] = fixture,
    ["request.json"] = requestBytes, ["candidate.sv"] = rtl, ["mutant.sv"] = mutant, ["swap.sv"] = swap,
    ["alu-vectors.hex"] = vectors, ["synthetic_alu_tb.sv"] = tb,
    ["emitter.json"] = profile, ["simulator.json"] = simulator,
    ["toolbridge-candidate-receipt.json"] = Read(Path.Combine(target, "toolbridge-candidate-receipt.json"), 16384),
    ["alu-source.cs.txt"] = source, ["alu-symbol.txt"] = symbol, ["design.mlir"] = mlir, ["canonical.hwir.json"] = hwir
};
var emitted = JsonSerializer.Deserialize<PrototypeLinuxRtlCandidateReceiptV2>(
    results["toolbridge-candidate-receipt.json"], new JsonSerializerOptions(JsonSerializerDefaults.Web));
Check(JsonSerializer.Serialize(emitted) == JsonSerializer.Serialize(receipt), "On-disk receipt differs.");
// Both preflight refusals must occur before any simulator launch.
try
{
    await PrototypeLinuxRtlCandidateVerifierV1.RunSyntheticAluAsync(simulator, simulatorSha, rtl, tb,
        vectors, new CancellationToken(true));
    throw new InvalidDataException("A cancelled simulation was accepted.");
}
catch (OperationCanceledException) { }
try
{
    await PrototypeLinuxRtlCandidateVerifierV1.RunSyntheticAluAsync(simulator, new string('0', 64), rtl, tb,
        vectors, timeout.Token);
    throw new InvalidDataException("Stale simulator profile pin accepted.");
}
catch (InvalidOperationException ex) when (ex.Message.Contains("profile exact bytes or external SHA pin invalid")) { }
var runs = new List<object>();
foreach (var (name, dut, mismatch) in new[]
{
    ("positive", rtl, ""),
    ("mutant", mutant, "Mismatch at 0 expected=0005 got=0015"),
    ("swap", swap, "Mismatch at 31 expected=0208 got=0210")
})
{
    var (compile, sim) = await PrototypeLinuxRtlCandidateVerifierV1.RunSyntheticAluAsync(
        simulator, simulatorSha, dut, tb, vectors, timeout.Token);
    Console.WriteLine($"{name} compile={compile.ExitCode} simulate={sim.ExitCode} {sim.StandardOutput} {sim.StandardError}");
    Check(compile.Succeeded && compile.StandardError.Length == 0 && compile.StandardOutput.Length == 0 &&
          !sim.OutputTruncated && sim.StandardError.Length == 0, "Unexpected simulation diagnostics.");
    if (mismatch.Length != 0)
        Check(sim.ExitCode == 1 && sim.StandardOutput ==
            $"FATAL: /input/testbench.sv:22: {mismatch}\n       Time: {(name == "swap" ? 32 : 1)}  Scope: synthetic_alu_tb.$ivl_for_loop0\n",
            $"{name} did not fail at the expected vector.");
    else
        Check(sim.Succeeded && sim.StandardOutput == marker + "\n/input/testbench.sv:26: $finish called at 131072 (1s)\n",
            "Full 131072-vector simulation did not pass.");
    results[name + ".stdout"] = Encoding.UTF8.GetBytes(sim.StandardOutput);
    results[name + ".stderr"] = Encoding.UTF8.GetBytes(sim.StandardError);
    runs.Add(new { name, dut = Pin(dut), compileExit = compile.ExitCode, simulationExit = sim.ExitCode,
        stdout = Pin(results[name + ".stdout"]), stderr = Pin(results[name + ".stderr"]),
        cgroupCleanup = "PopulatedZeroAndRemoved", isolation = "cgroup-v2+bubblewrap" });
}
var summary = new
{
    scope = "SyntheticOnly", qualification = "CandidateOnly", admission = "NotAdmitted",
    requestedMode = "Prototype", effectiveMode = receipt.EffectiveMode, id, top,
    requestSha256 = receipt.RequestSha256, invocationSha256 = receipt.InvocationSha256,
    validatorDigest = validated.CanonicalDigest, sourceToRtl = "Unmapped", actualOpsAdc = "NotEstablished",
    icarusSha256 = simulation.IcarusSha256, vvpSha256 = simulation.VvpSha256, vectors = 131072,
    abi = "Validated", cancellation = "RefusedBeforeLaunch", staleSimulatorPin = "RefusedBeforeLaunch",
    mutations = new[] { "InvertedCarry", "SwappedCarryAuxCarry" }, runs,
    inventory = results.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => Pin(kv.Value))
};
byte[] report = JsonSerializer.SerializeToUtf8Bytes(summary, new JsonSerializerOptions { WriteIndented = true });
Check(report.Length < 16384, "Oversized diagnostic report.");
results["run.json"] = report;
string stage = target + ".staging";
Check(!Directory.Exists(stage) && !Directory.Exists(target + ".verified"), "Refusing to overwrite.");
Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
try
{
    foreach (var (name, data) in results)
    {
        string path = Path.Combine(stage, name);
        File.WriteAllBytes(path, data);
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(data), "Staged bytes changed.");
    }
    timeout.Token.ThrowIfCancellationRequested();
    Directory.Move(stage, target + ".verified");
}
finally
{
    if (Directory.Exists(stage)) Directory.Delete(stage, true);
}
Console.WriteLine($"PASS {id} request={Sha(requestBytes)} report={Sha(report)}");
