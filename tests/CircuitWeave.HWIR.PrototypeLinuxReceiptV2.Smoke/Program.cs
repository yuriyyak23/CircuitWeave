using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.HWIR;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static byte[] Mutate(byte[] receipt, string property, JsonNode? value)
{
    JsonObject root = JsonNode.Parse(receipt)!.AsObject();
    root[property] = value?.DeepClone();
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

static void Refuse(byte[] bytes, PrototypeLinuxRtlCandidateReceiptExpectedPinsV2 pins, string label)
{
    PrototypeLinuxRtlCandidateReceiptReadResultV2 result = PrototypeLinuxRtlCandidateReceiptReaderV2.Read(bytes, pins);
    Check(!result.StructuralBindingMatched && result.Disposition is null &&
          result.Admission == "NotAdmitted" && !result.AuthenticationEstablished &&
          result.Receipt is null && result.Code == PrototypeLinuxRtlCandidateReceiptReaderV2.RefusalCode,
        $"reader did not fail closed for {label}");
}

var fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
var expectedFiles = new Dictionary<string, (int Bytes, string Sha256)>(StringComparer.Ordinal)
{
    ["candidate.sv"] = (97, "13b79ec329100beea71cf163f1f46c2f7f64be9af0b7c4de5af63e840a783b59"),
    ["expected-pins.json"] = (1627, "a039508b93e23e9829c696cd7cbbc6947cacfacca12a2058d8831c58735eef76"),
    ["input.mlir"] = (108, "517067ef2c8e3b13589fabca504520ec86036a9480229f03e0ef94a321a44154"),
    ["mutations.json"] = (1751, "a045eac067996731538eff4164964c8ed77810a13d69c59de04cb244e517ba79"),
    ["positive.json"] = (1935, "ca681660af00306327a6261cd06d773a9a700183357ad978cde63f0c3a5f2b1e"),
    ["fixture-manifest.json"] = (1833, "5634853744d79f6ebada3b6e35bdf6d4e49bec0c3dfb8361514da18549b469a8")
};
string[] actualFiles = Directory.EnumerateFiles(fixtureDirectory).Select(Path.GetFileName)
    .Order(StringComparer.Ordinal).ToArray()!;
Check(actualFiles.SequenceEqual(expectedFiles.Keys.Order(StringComparer.Ordinal)),
    "canonical fixture directory entry set changed");
foreach ((string name, (int expectedLength, string expectedSha)) in expectedFiles)
{
    byte[] data = File.ReadAllBytes(Path.Combine(fixtureDirectory, name));
    Check(data.Length == expectedLength && Sha(data) == expectedSha, $"fixture pin mismatch: {name}");
}

byte[] fixture = File.ReadAllBytes(Path.Combine(fixtureDirectory, "positive.json"));
using JsonDocument receiptDocument = JsonDocument.Parse(fixture);
JsonElement root = receiptDocument.RootElement;
string Value(string name) => root.GetProperty(name).GetString()!;
long Number(string name) => root.GetProperty(name).GetInt64();
string[] gaps = [
    "SyntheticOnly_Not8080Evidence",
    "ToolchainAndHostProvenanceNotEstablished",
    "NoRTLExecutionOrPublicationEvidence"
];

// These pins are separately authored here, rather than copied from the raw receipt at runtime.
var pins = new PrototypeLinuxRtlCandidateReceiptExpectedPinsV2(
    "fixture-linux-emitter-receipt-v2",
    "1111111111111111111111111111111111111111111111111111111111111111",
    "2222222222222222222222222222222222222222222222222222222222222222",
    "3333333333333333333333333333333333333333333333333333333333333333",
    "4444444444444444444444444444444444444444444444444444444444444444",
    "517067ef2c8e3b13589fabca504520ec86036a9480229f03e0ef94a321a44154", 108,
    "5555555555555555555555555555555555555555555555555555555555555555",
    "6666666666666666666666666666666666666666666666666666666666666666",
    "7777777777777777777777777777777777777777777777777777777777777777",
    "8888888888888888888888888888888888888888888888888888888888888888",
    "13b79ec329100beea71cf163f1f46c2f7f64be9af0b7c4de5af63e840a783b59", 97,
    "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
    "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
    "/sys/fs/cgroup/cw.slice/fixture-linux-emitter-receipt-v2/job-0123456789abcdef0123456789abcdef",
    "100000 100000", "67108864", "16", "0",
    "9999999999999999999999999999999999999999999999999999999999999999", gaps);

Check(Value("runId") == pins.RunId && Value("requestSha256") == pins.RequestSha256 &&
      Value("invocationSha256") == pins.InvocationSha256 && Value("sourceSha256") == pins.SourceSha256 &&
      Value("selectedSymbolSha256") == pins.SelectedSymbolSha256 && Value("mlirSha256") == pins.MlirSha256 &&
      Number("mlirBytes") == pins.MlirBytes && Value("toolchainPackageArchiveSha256") == pins.ToolchainPackageArchiveSha256 &&
      Value("emitterSha256") == pins.EmitterSha256 && Value("bubblewrapSha256") == pins.BubblewrapSha256 &&
      Value("launcherSha256") == pins.LauncherSha256 && Value("outputSha256") == pins.OutputSha256 &&
      Number("outputBytes") == pins.OutputBytes && Value("stdoutSha256") == pins.StdoutSha256 &&
      Value("stderrSha256") == pins.StderrSha256 && Value("cgroupPath") == pins.CgroupPath &&
      Value("cpuMax") == pins.CpuMax && Value("memoryMax") == pins.MemoryMax && Value("pidsMax") == pins.PidsMax &&
      Value("memorySwapMax") == pins.MemorySwapMax && Value("profileSha256") == pins.ProfileSha256,
    "expected pins do not independently match the frozen fixture");

byte[] inputMlir = File.ReadAllBytes(Path.Combine(fixtureDirectory, "input.mlir"));
byte[] output = File.ReadAllBytes(Path.Combine(fixtureDirectory, "candidate.sv"));
Check(inputMlir.Length == pins.MlirBytes && Sha(inputMlir) == pins.MlirSha256 &&
      output.LongLength == pins.OutputBytes && Sha(output) == pins.OutputSha256,
    "fixture receipt byte pins do not match separate MLIR/output files");

var schemaPath = Path.Combine(AppContext.BaseDirectory, "Schemas", "linux-rtl-candidate-receipt.v2.schema.json");
byte[] schemaBytes = File.ReadAllBytes(schemaPath);
Check(Sha(schemaBytes) == "984e4c8b2b7ef36d1728fbf10957782fb3bd3943e17913ef562b0fa8aa6d87fe",
    "pinned raw receipt schema changed");
using (JsonDocument schemaDocument = JsonDocument.Parse(schemaBytes))
    Check(schemaDocument.RootElement.GetProperty("properties").GetProperty("cgroupPath")
        .GetProperty("maxLength").GetInt32() == 4096,
        "pinned schema cgroupPath maximum differs from the Core reader bound");
using (JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixtureDirectory, "fixture-manifest.json"))))
{
    Check(manifest.RootElement.GetProperty("fixtureScope").GetString() == "SyntheticOnly_Not8080Evidence" &&
          manifest.RootElement.GetProperty("admission").GetString() == "DiagnosticOnly" &&
          manifest.RootElement.GetProperty("disposition").GetString()!.Contains("No emitter run", StringComparison.Ordinal),
        "fixture manifest does not preserve its synthetic-only status");
    JsonElement files = manifest.RootElement.GetProperty("exactInventory").GetProperty("files");
    var listed = files.EnumerateArray().Select(file => (
        Path: file.GetProperty("path").GetString()!,
        Bytes: file.GetProperty("bytes").GetInt32(),
        Sha256: file.GetProperty("sha256").GetString()!)).OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();
    var expectedListed = expectedFiles.Where(pair => pair.Key != "fixture-manifest.json")
        .Select(pair => (Path: pair.Key, Bytes: pair.Value.Bytes, Sha256: pair.Value.Sha256))
        .OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();
    Check(listed.SequenceEqual(expectedListed), "fixture manifest inventory differs from the frozen files");
}
using (JsonDocument expectedPinsFixture = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixtureDirectory, "expected-pins.json"))))
{
    Check(expectedPinsFixture.RootElement.GetProperty("fixtureScope").GetString() == "SyntheticOnly_Not8080Evidence" &&
          expectedPinsFixture.RootElement.GetProperty("admission").GetString() == "DiagnosticOnly" &&
          expectedPinsFixture.RootElement.GetProperty("readerSchemaSha256").GetString() == Sha(schemaBytes),
        "external pins fixture scope or reader-schema pin differs");
}

PrototypeLinuxRtlCandidateReceiptReadResultV2 positive = PrototypeLinuxRtlCandidateReceiptReaderV2.Read(fixture, pins);
Check(positive.StructuralBindingMatched && positive.Disposition == "CandidateOnly" &&
      positive.Admission == "NotAdmitted" && !positive.AuthenticationEstablished &&
      positive.Code is null && positive.Receipt is { ExitCode: 0, OutputFile: "candidate.sv" },
    "positive synthetic receipt result flags or parsed fields differ");

const string cgroupPrefix = "/sys/fs/cgroup/cw.slice/";
string CgroupPathOfLength(int length)
{
    Check(length >= cgroupPrefix.Length, "cgroup path boundary length is shorter than its fixed prefix");
    return cgroupPrefix + new string('a', length - cgroupPrefix.Length);
}

void AcceptCgroupPathLength(int length)
{
    string path = CgroupPathOfLength(length);
    PrototypeLinuxRtlCandidateReceiptExpectedPinsV2 pathPins = pins with { CgroupPath = path };
    PrototypeLinuxRtlCandidateReceiptReadResultV2 result = PrototypeLinuxRtlCandidateReceiptReaderV2.Read(
        Mutate(fixture, "cgroupPath", JsonValue.Create(path)), pathPins);
    Check(result.StructuralBindingMatched && result.Disposition == "CandidateOnly" &&
          result.Admission == "NotAdmitted" && !result.AuthenticationEstablished &&
          result.Receipt?.CgroupPath == path && result.Code is null,
        $"valid pinned cgroup path of length {length} was not accepted structurally");
}

AcceptCgroupPathLength(1025);
AcceptCgroupPathLength(4096);
string oversizedCgroupPath = CgroupPathOfLength(4097);
PrototypeLinuxRtlCandidateReceiptReadResultV2 oversizedCgroupResult = PrototypeLinuxRtlCandidateReceiptReaderV2.Read(
    Mutate(fixture, "cgroupPath", JsonValue.Create(oversizedCgroupPath)),
    pins with { CgroupPath = CgroupPathOfLength(4096) });
Check(!oversizedCgroupResult.StructuralBindingMatched && oversizedCgroupResult.Disposition is null &&
      oversizedCgroupResult.Admission == "NotAdmitted" && !oversizedCgroupResult.AuthenticationEstablished &&
      oversizedCgroupResult.Receipt is null &&
      oversizedCgroupResult.Code == PrototypeLinuxRtlCandidateReceiptReaderV2.RefusalCode &&
      oversizedCgroupResult.Reason == "Cgroup path is not a bounded absolute cgroup path.",
    "cgroup path of length 4097 did not refuse at the Core reader length boundary");

using (JsonDocument corpus = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixtureDirectory, "mutations.json"))))
{
    JsonElement cases = corpus.RootElement.GetProperty("cases");
    foreach (JsonElement testCase in cases.EnumerateArray())
    {
        string id = testCase.GetProperty("id").GetString()!;
        string pointer = testCase.GetProperty("path").GetString()!;
        string property = pointer.TrimStart('/');
        JsonObject mutated = JsonNode.Parse(fixture)!.AsObject();
        if (testCase.TryGetProperty("operation", out JsonElement operation) && operation.GetString() == "remove")
            mutated.Remove(property);
        else
            mutated[property] = JsonNode.Parse(testCase.GetProperty("value").GetRawText());
        Refuse(JsonSerializer.SerializeToUtf8Bytes(mutated), pins, id);
    }
    Check(cases.GetArrayLength() == 18, "canonical mutation corpus case count changed");
}

// Every dynamic field independently pinned by ExpectedPinsV2 must reject a valid-shape substitution.
var dynamicMutations = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
{
    ["runId"] = JsonValue.Create("different-run"),
    ["requestSha256"] = JsonValue.Create(new string('a', 64)),
    ["invocationSha256"] = JsonValue.Create(new string('a', 64)),
    ["sourceSha256"] = JsonValue.Create(new string('a', 64)),
    ["selectedSymbolSha256"] = JsonValue.Create(new string('a', 64)),
    ["mlirSha256"] = JsonValue.Create(new string('a', 64)),
    ["mlirBytes"] = JsonValue.Create(109),
    ["toolchainPackageArchiveSha256"] = JsonValue.Create(new string('a', 64)),
    ["emitterSha256"] = JsonValue.Create(new string('a', 64)),
    ["bubblewrapSha256"] = JsonValue.Create(new string('a', 64)),
    ["launcherSha256"] = JsonValue.Create(new string('a', 64)),
    ["outputSha256"] = JsonValue.Create(new string('a', 64)),
    ["outputBytes"] = JsonValue.Create(98),
    ["stdoutSha256"] = JsonValue.Create(new string('a', 64)),
    ["stderrSha256"] = JsonValue.Create(new string('a', 64)),
    ["cgroupPath"] = JsonValue.Create(pins.CgroupPath + "-changed"),
    ["cpuMax"] = JsonValue.Create("99000 100000"),
    ["memoryMax"] = JsonValue.Create("67108865"),
    ["pidsMax"] = JsonValue.Create("17"),
    ["memorySwapMax"] = JsonValue.Create("1"),
    ["profileSha256"] = JsonValue.Create(new string('a', 64)),
    ["provenanceGaps"] = new JsonArray(gaps.Select(gap => JsonValue.Create(gap + "-changed")).ToArray())
};
foreach ((string field, JsonNode? replacement) in dynamicMutations)
    Refuse(Mutate(fixture, field, replacement), pins, "independent dynamic pin " + field);
Check(dynamicMutations.Count == 22, "all dynamic expected-pin fields must be covered");

string fixtureText = Encoding.UTF8.GetString(fixture);
byte[] duplicateProperty = Encoding.UTF8.GetBytes(fixtureText.Insert(1, "\"schema\":\"circuitweave.linux-rtl-candidate-receipt/v2\","));
Refuse(duplicateProperty, pins, "duplicate root key");
byte[] tooLarge = [.. fixture, .. Enumerable.Repeat((byte)' ', 64 * 1024 + 1)];
Refuse(tooLarge, pins, "receipt size bound");
JsonObject deep = JsonNode.Parse(fixture)!.AsObject();
deep["provenanceGaps"] = JsonNode.Parse("[[[[[[[[[\"x\"]]]]]]]]]");
Refuse(JsonSerializer.SerializeToUtf8Bytes(deep), pins, "JSON depth bound");
JsonObject mlirOver = JsonNode.Parse(fixture)!.AsObject();
mlirOver["mlirBytes"] = 4 * 1024 * 1024 + 1;
Refuse(JsonSerializer.SerializeToUtf8Bytes(mlirOver), pins, "profile maximum input bound");
JsonObject outputOver = JsonNode.Parse(fixture)!.AsObject();
outputOver["outputBytes"] = 16 * 1024 * 1024 + 1;
Refuse(JsonSerializer.SerializeToUtf8Bytes(outputOver), pins, "profile maximum output bound");
JsonObject tooManyGaps = JsonNode.Parse(fixture)!.AsObject();
tooManyGaps["provenanceGaps"] = new JsonArray(Enumerable.Range(0, 17).Select(index => JsonValue.Create("gap-" + index)).ToArray());
Refuse(JsonSerializer.SerializeToUtf8Bytes(tooManyGaps), pins, "provenance count bound");
JsonObject duplicateGap = JsonNode.Parse(fixture)!.AsObject();
duplicateGap["provenanceGaps"] = new JsonArray("repeat", "repeat");
Refuse(JsonSerializer.SerializeToUtf8Bytes(duplicateGap), pins, "duplicate provenance gap");
JsonObject longGap = JsonNode.Parse(fixture)!.AsObject();
longGap["provenanceGaps"] = new JsonArray(new string('x', 257));
Refuse(JsonSerializer.SerializeToUtf8Bytes(longGap), pins, "provenance character bound");
foreach ((string field, string replacement) in new[]
         {
             ("cpuMax", "100001 100000"),
             ("memoryMax", "2147483649"),
             ("pidsMax", "129"),
             ("memorySwapMax", "1"),
             ("cgroupPath", "/sys/fs/cgroup/other/job-1"),
             ("cpuMax", new string('1', 65)),
             ("memoryMax", "67108864\n")
         })
    Refuse(Mutate(fixture, field, JsonValue.Create(replacement)), pins, "resource/cgroup bound " + field);

Console.WriteLine("Linux raw Prototype emitter receipt v2 reader smoke PASS: pinned synthetic receipt, exact fixture inventory, canonical mutation corpus, all dynamic pins, structural bounds and fail-closed CandidateOnly disposition.");
