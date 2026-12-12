using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");
V2Case source = LoadCase(fixtureRoot);
Require(CSharpHlsNodeBuildEvidenceV2Reader.TryRead(source.ObservationBytes, source.RootBytes.RunManifest,
    source.RootBytes.Project, source.RootBytes.ProjectAssets, source.RootBytes.TargetInputCapture,
    source.RootBytes.CscInputCapture, source.RootBytes.AnalyzerCrosswalk, source.RetainedBytes, source.Pins,
    out CSharpHlsNodeBuildEvidenceV2Result? accepted, out string error), "positive synthetic v2 fixture refused: " + error);
Require(accepted is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", CompileCount: 1,
    ReferenceCount: 1, AnalyzerCount: 1, AnalyzerConfigCount: 1, AdditionalFileCount: 1, PackageAssetCount: 1,
    PhaseCount: 5, Correlation: "PinnedResponseParsed;OrderedInputPathsMatched;RetainedBytesVerified" }, "positive result incomplete or promoted");
Require(accepted!.Limitations.Contains("CscConsumptionNotEstablished", StringComparison.Ordinal), "Csc consumption limitation missing");
Require(accepted.Limitations.Contains("AnalyzerRuntimeDependencyClosureNotEvaluated", StringComparison.Ordinal), "analyzer closure limitation missing");

ExpectRefusal("staged-byte-mutation", source, item => item.RetainedBytes["retained/compile/sample.cs"] = "mutated source bytes"u8.ToArray());
ExpectRefusal("compiler-path-mismatch", source, item => item.Observation["finalCompilerInputs"]!["compile"]![0]!["compilerPath"] = "C:\\fixture\\source\\Other.cs");
ExpectRefusal("response-path-mismatch", source, item => ReplaceArtifact(item, "retained/argv.json", "[\"/noconfig\",\"@C:\\\\fixture\\\\wrong.rsp\"]"u8.ToArray()));
ExpectRefusal("missing-retained-byte", source, item => item.RetainedBytes.Remove("retained/analyzers/Example.dll"));
ExpectRefusal("extra-retained-byte", source, item => item.RetainedBytes["retained/extra.bin"] = "extra"u8.ToArray());
ExpectRefusal("duplicate-input-path", source, item => item.Observation["finalCompilerInputs"]!["references"]!.AsArray().Add(item.Observation["finalCompilerInputs"]!["references"]![0]!.DeepClone()));
ExpectRefusal("unknown-parser", source, item => item.Observation["responseParser"] = "unknown/1.0");
ExpectRefusal("out-of-order-phase", source, item =>
{
    JsonArray phases = item.Observation["phases"]!.AsArray();
    JsonNode? held = phases[1]!.DeepClone(); phases[1] = phases[2]!.DeepClone(); phases[2] = held;
});
ExpectRefusal("qualification-promotion", source, item => item.Observation["qualification"] = "Engineering");
ExpectRefusal("admission-promotion", source, item => item.Observation["admission"] = "Admitted");
ExpectRefusal("unknown-contract-version", source, item => item.Observation["schema"] = "circuitweave.csharp-hls-node-build-evidence/v3");
V2Case pinnedUnknownVersion = Clone(source);
pinnedUnknownVersion.Observation["schema"] = "circuitweave.csharp-hls-node-build-evidence/v3";
pinnedUnknownVersion.ObservationBytesRefresh();
Require(pinnedUnknownVersion.ObservationBytes.Length == 4839 &&
    Sha(pinnedUnknownVersion.ObservationBytes) == "76d3449b14dbf383ee2a2868282a08faec9860d3d5d2f93b78b422a6b24e26d7",
    "The shared v3 unknown-contract mutation bytes drifted.");
Require(!TryRead(pinnedUnknownVersion, out _, out _), "The pinned v3 unknown-contract mutation was accepted.");
ExpectRefusal("nonzero-csc-exit", source, item => item.Observation["cscInvocation"]!["exitCode"] = 1);
ExpectRefusal("csc-argv-capture-mismatch", source, item => ReplaceCapture(item, "92511674500df89a1b4e4c591162a1c7dec7d1ea272ac7ea8c4f8dbb9ce16464", new string('0', 64)));
ExpectRefusal("csc-captured-path-mismatch", source, item => ReplaceCapture(item, "Sample One.cs", "Sample Two.cs"));
ExpectRefusal("csc-captured-row-sha-mismatch", source, item => ReplaceCapture(item, "3ba07263bda5311d06b8bfa4928fd1c3e1c9bb09fe7a2d9333dfebdaf0267e90", new string('0', 64)));
ExpectRefusal("csc-captured-row-length-mismatch", source, item => ReplaceCapture(item, "\"bytes\": 30", "\"bytes\": 31"));
ExpectRefusal("csc-defines-mismatch", source, item => ReplaceCapture(item, "TRACE", "TRACF"));

string rawJson = System.Text.Encoding.UTF8.GetString(source.ObservationBytes);
string duplicateJson = rawJson.Replace("\"nodeKey\": \"fixture-node/net11.0\"", "\"nodeKey\": \"fixture-node/net11.0\", \"nodeKey\": \"fixture-node/net11.0\"", StringComparison.Ordinal);
Require(!string.Equals(rawJson, duplicateJson, StringComparison.Ordinal), "duplicate property mutation did not apply");
V2Case duplicateProperty = Clone(source);
duplicateProperty.ObservationBytes = System.Text.Encoding.UTF8.GetBytes(duplicateJson);
Require(!TryRead(duplicateProperty, out _, out _), "duplicate JSON property accepted");

Console.WriteLine("NodeBuildEvidence v2 shared synthetic fixtures passed: positive fixture and 18 refusal mutations; unsupported contract versions, response/Csc-capture paths, bytes, argv pin, and defines correlate; result remains DiagnosticOnly/NotAdmitted; Csc consumption and analyzer dependency closure are NotEstablished.");

static V2Case LoadCase(string fixtureRoot)
{
    string positivePath = Path.Combine(fixtureRoot, "positive.synthetic-not-8080.json");
    byte[] observation = File.ReadAllBytes(positivePath);
    JsonObject root = JsonNode.Parse(observation)!.AsObject();
    JsonObject pinDoc = JsonNode.Parse(File.ReadAllBytes(Path.Combine(fixtureRoot, "external-pins.synthetic-not-8080.json")))!.AsObject();
    Require((string?)pinDoc["schema"] == "circuitweave.csharp-hls-node-build-evidence/v2-fixture-external-pins", "external pin fixture schema mismatch");
    JsonObject artifacts = pinDoc["artifacts"]!.AsObject();
    CSharpHlsNodeBuildEvidenceV2ArtifactPin Pin(string name) => artifacts[name]!.Deserialize<CSharpHlsNodeBuildEvidenceV2ArtifactPin>(JsonOptions())!;
    var pins = new CSharpHlsNodeBuildEvidenceV2Pins((string)pinDoc["runId"]!, (string)pinDoc["nodeKey"]!,
        Pin("runManifest"), Pin("project"), Pin("projectAssets"), Pin("targetInputCapture"), Pin("cscInputCapture"), Pin("analyzerCrosswalk"));
    byte[] ReadRoot(string name) => File.ReadAllBytes(Path.Combine(fixtureRoot, "roots", name));
    var roots = new RootBytes(ReadRoot("run-manifest.json"), ReadRoot("project.csproj"), ReadRoot("project-assets.json"),
        ReadRoot("target-input-capture.json"), ReadRoot("csc-input-capture.json"), ReadRoot("analyzer-crosswalk.json"));
    var retained = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
    foreach (JsonObject row in root["retainedArtifacts"]!.AsArray().Select(node => node!.AsObject()))
    {
        string path = (string)row["stagedPath"]!;
        string diskPath = Path.Combine(fixtureRoot, path.Replace('/', Path.DirectorySeparatorChar));
        retained.Add(path, File.ReadAllBytes(diskPath));
    }
    return new(observation, root, roots, retained, pins);
}

static V2Case Clone(V2Case source) => new(source.ObservationBytes.ToArray(), JsonNode.Parse(source.ObservationBytes)!.AsObject(),
    new(source.RootBytes.RunManifest.ToArray(), source.RootBytes.Project.ToArray(), source.RootBytes.ProjectAssets.ToArray(),
        source.RootBytes.TargetInputCapture.ToArray(), source.RootBytes.CscInputCapture.ToArray(), source.RootBytes.AnalyzerCrosswalk.ToArray()),
    source.RetainedBytes.ToDictionary(pair => pair.Key, pair => (ReadOnlyMemory<byte>)pair.Value.ToArray(), StringComparer.Ordinal), source.Pins);

static void ReplaceCapture(V2Case item, string oldValue, string newValue)
{
    string capture = System.Text.Encoding.UTF8.GetString(item.RootBytes.CscInputCapture);
    string updated = capture.Replace(oldValue, newValue, StringComparison.Ordinal);
    Require(!string.Equals(capture, updated, StringComparison.Ordinal), "capture mutation did not apply");
    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(updated);
    Require(bytes.Length == item.RootBytes.CscInputCapture.Length, "capture mutation changed byte length");
    bytes.CopyTo(item.RootBytes.CscInputCapture, 0);
    string digest = Sha(bytes);
    item.Pins = item.Pins with { CscInputCapture = new(digest, bytes.Length) };
    item.Observation["cscInputCapture"]!["sha256"] = digest;
    item.Observation["cscInputCapture"]!["byteLength"] = bytes.Length;
}

static void ReplaceArtifact(V2Case item, string stagedPath, byte[] bytes)
{
    item.RetainedBytes[stagedPath] = bytes;
    string sha = Sha(bytes);
    JsonObject retainedPin = item.Observation["retainedArtifacts"]!.AsArray().Select(node => node!.AsObject()).Single(row => (string)row["stagedPath"]! == stagedPath);
    retainedPin["sha256"] = sha;
    retainedPin["byteLength"] = bytes.Length;
    JsonObject invocationPin = stagedPath == (string)item.Observation["cscInvocation"]!["argvArtifact"]!["stagedPath"]!
        ? item.Observation["cscInvocation"]!["argvArtifact"]!.AsObject()
        : item.Observation["cscInvocation"]!["responseArtifact"]!.AsObject();
    invocationPin["sha256"] = sha;
    invocationPin["byteLength"] = bytes.Length;
    item.Observation = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(item.Observation))!.AsObject();
    item.ObservationBytesRefresh();
}

static void ExpectRefusal(string id, V2Case source, Action<V2Case> mutate)
{
    V2Case item = Clone(source);
    mutate(item);
    item.ObservationBytesRefresh();
    Require(!TryRead(item, out _, out _), "mutation accepted: " + id);
}

static bool TryRead(V2Case item, out CSharpHlsNodeBuildEvidenceV2Result? result, out string error) =>
    CSharpHlsNodeBuildEvidenceV2Reader.TryRead(item.ObservationBytes, item.RootBytes.RunManifest, item.RootBytes.Project,
        item.RootBytes.ProjectAssets, item.RootBytes.TargetInputCapture, item.RootBytes.CscInputCapture,
        item.RootBytes.AnalyzerCrosswalk, item.RetainedBytes, item.Pins, out result, out error);

static JsonSerializerOptions JsonOptions() => new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

sealed record RootBytes(byte[] RunManifest, byte[] Project, byte[] ProjectAssets, byte[] TargetInputCapture, byte[] CscInputCapture, byte[] AnalyzerCrosswalk);
sealed class V2Case(byte[] observationBytes, JsonObject observation, RootBytes rootBytes,
    Dictionary<string, ReadOnlyMemory<byte>> retainedBytes, CSharpHlsNodeBuildEvidenceV2Pins pins)
{
    public byte[] ObservationBytes { get; set; } = observationBytes;
    public JsonObject Observation { get; set; } = observation;
    public RootBytes RootBytes { get; } = rootBytes;
    public Dictionary<string, ReadOnlyMemory<byte>> RetainedBytes { get; } = retainedBytes;
    public CSharpHlsNodeBuildEvidenceV2Pins Pins { get; set; } = pins;
    public void ObservationBytesRefresh() => ObservationBytes = JsonSerializer.SerializeToUtf8Bytes(Observation);
}
