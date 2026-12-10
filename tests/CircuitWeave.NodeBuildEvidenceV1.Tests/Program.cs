using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "positive.synthetic-not-8080.json");
JsonObject fixture = JsonNode.Parse(File.ReadAllBytes(fixturePath))!.AsObject();
Case positive = Make(fixture);
Require(Read(positive, out CSharpHlsNodeBuildEvidenceV1Result? accepted, out string error), "positive synthetic fixture refused: " + error);
Require(accepted is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", PhaseCount: 5, CompileCount: 1, ReferenceCount: 1 }, "positive result was promoted or incomplete");
Require(accepted!.Limitations.Contains("FinalCompilerInputsNotCorrelatedToCscCapture", StringComparison.Ordinal), "result omitted Csc input correlation limitation");
Require(accepted.Limitations.Contains("FinalCompilerInputRowBytesNotVerified", StringComparison.Ordinal), "result omitted input-row byte verification limitation");

Case reorderedResolvers = Make(fixture, root =>
{
    JsonArray phases = root["phases"]!.AsArray();
    JsonNode? held = phases[1]!.DeepClone(); phases[1] = phases[2]!.DeepClone(); phases[2] = held;
    phases[1]! ["sequence"] = 2; phases[2]!["sequence"] = 3;
});
Require(Read(reorderedResolvers, out _, out error), "reverse resolver order refused: " + error);

ExpectRefusal("unknown schema", fixture, root => root["schema"] = "circuitweave.csharp-hls-node-build-evidence/v2");
ExpectRefusal("unknown phase", fixture, root => root["phases"]![1]!["name"] = "ResolveMystery");
ExpectRefusal("duplicate phase", fixture, root => root["phases"]![2]!["name"] = "ProjectEvaluated");
ExpectRefusal("missing phase", fixture, root => root["phases"]!.AsArray().RemoveAt(2));
ExpectRefusal("out-of-order phase", fixture, root =>
{
    JsonArray phases = root["phases"]!.AsArray(); JsonNode? held = phases[1]!.DeepClone(); phases[1] = phases[2]!.DeepClone(); phases[2] = held;
});
ExpectRefusal("incomplete compile", fixture, root => root["finalCompilerInputs"]!["compile"] = new JsonArray());
ExpectRefusal("incomplete references", fixture, root => root["finalCompilerInputs"]!["references"] = new JsonArray());
ExpectRefusal("run mismatch", fixture, root => root["runId"] = "other-run");
ExpectRefusal("node mismatch", fixture, root => root["nodeKey"] = "other-node");
ExpectRefusal("project pin mismatch", fixture, root => root["project"]!["sha256"] = new string('0', 64));
ExpectRefusal("assets pin mismatch", fixture, root => root["projectAssets"]!["byteLength"] = 999);
ExpectRefusal("target pin mismatch", fixture, root => root["targetInputCapture"]!["sha256"] = new string('0', 64));
ExpectRefusal("Csc input pin mismatch", fixture, root => root["cscInputCapture"]!["sha256"] = new string('0', 64));
ExpectRefusal("response pin mismatch", fixture, root => root["cscInvocation"]!["response"]!["sha256"] = new string('0', 64));
ExpectRefusal("qualification promotion", fixture, root => root["qualification"] = "Engineering");
ExpectRefusal("admission promotion", fixture, root => root["admission"] = "Admitted");
ExpectRefusal("unknown property", fixture, root => root["unexpected"] = true);
ExpectRefusal("missing compiler options", fixture, root => root["finalCompilerInputs"]!["compilerOptions"] = new JsonObject());

Case badRunEnvelopePin = Make(fixture, root => root["runManifest"]!["sha256"] = new string('0', 64));
Require(!Read(badRunEnvelopePin, out _, out _), "run manifest envelope pin mismatch accepted");
Case badRunBytesPin = Make(fixture) with { Pins = Make(fixture).Pins with { RunManifestSha256 = new string('0', 64) } };
Require(!Read(badRunBytesPin, out _, out _), "run manifest expected pin mismatch accepted");
Case mutatedRunManifest = Make(fixture) with { Run = "mutated-run-manifest"u8.ToArray() };
Require(!Read(mutatedRunManifest, out _, out _), "run manifest byte mutation accepted");
Case badProjectBytes = Make(fixture) with { Project = "mutated-project-bytes"u8.ToArray() };
Require(!Read(badProjectBytes, out _, out _), "project byte mutation accepted");
byte[] duplicateProperty = Make(fixture).Observation;
string duplicateJson = System.Text.Encoding.UTF8.GetString(duplicateProperty).Replace("\"nodeKey\":\"fixture-node/net11.0\"", "\"nodeKey\":\"fixture-node/net11.0\",\"nodeKey\":\"fixture-node/net11.0\"", StringComparison.Ordinal);
Require(!Read(Make(fixture) with { Observation = System.Text.Encoding.UTF8.GetBytes(duplicateJson) }, out _, out _), "duplicate property accepted");
ExpectRawRefusal("duplicate globals map key", fixture, "\"Configuration\":\"Debug\"", "\"Configuration\":\"Debug\",\"Configuration\":\"Release\"");
ExpectRawRefusal("duplicate compilerOptions map key", fixture, "\"Nullable\":\"enable\"", "\"Nullable\":\"enable\",\"Nullable\":\"disable\"");

Case mutatedResponse = Make(fixture) with { Response = "mutated-response-bytes"u8.ToArray() };
Require(!Read(mutatedResponse, out _, out _), "response byte mutation was accepted");
Console.WriteLine("NodeBuildEvidence v1 diagnostic reader fixtures passed; result limitation: " + accepted.Limitations);

static Case Make(JsonObject source, Action<JsonObject>? mutate = null)
{
    JsonObject root = source.DeepClone().AsObject();
    byte[] run = "synthetic-run-manifest"u8.ToArray(), project = "synthetic-project-bytes"u8.ToArray(), assets = "synthetic-assets-bytes"u8.ToArray();
    byte[] target = "synthetic-target-input"u8.ToArray(), csc = "synthetic-csc-input"u8.ToArray(), response = "synthetic-csc-response"u8.ToArray();
    Set(root, "project", project); Set(root, "projectAssets", assets); Set(root, "targetInputCapture", target); Set(root, "cscInputCapture", csc);
    Set(root, "runManifest", run); Set(root["cscInvocation"]!.AsObject(), "response", response);
    mutate?.Invoke(root);
    byte[] observation = JsonSerializer.SerializeToUtf8Bytes(root);
    return new(observation, run, project, assets, target, csc, response,
        new("synthetic-not-8080-fixture-run-v1", "fixture-node/net11.0", Sha(run), run.Length, Sha(project), project.Length,
            Sha(assets), assets.Length, Sha(target), target.Length, Sha(csc), csc.Length, Sha(response), response.Length));
}
static void Set(JsonObject parent, string name, byte[] bytes) { parent[name]!["sha256"] = Sha(bytes); parent[name]!["byteLength"] = bytes.Length; }
static bool Read(Case c, out CSharpHlsNodeBuildEvidenceV1Result? result, out string error) => CSharpHlsNodeBuildEvidenceV1Reader.TryRead(
    c.Observation, c.Run, c.Project, c.Assets, c.Target, c.Csc, c.Response, c.Pins, out result, out error);
static void ExpectRefusal(string label, JsonObject fixture, Action<JsonObject> mutate) => Require(!Read(Make(fixture, mutate), out _, out _), label + " accepted");
static void ExpectRawRefusal(string label, JsonObject fixture, string find, string replacement)
{
    Case source = Make(fixture);
    string json = System.Text.Encoding.UTF8.GetString(source.Observation);
    string mutated = json.Replace(find, replacement, StringComparison.Ordinal);
    Require(!string.Equals(json, mutated, StringComparison.Ordinal), label + " fixture mutation did not apply");
    Require(!Read(source with { Observation = System.Text.Encoding.UTF8.GetBytes(mutated) }, out _, out _), label + " accepted");
}
static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
sealed record Case(byte[] Observation, byte[] Run, byte[] Project, byte[] Assets, byte[] Target, byte[] Csc, byte[] Response, CSharpHlsNodeBuildEvidenceV1Pins Pins);
