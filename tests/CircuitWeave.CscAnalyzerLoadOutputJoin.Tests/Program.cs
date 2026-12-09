using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

if (args.Length != 1) throw new ArgumentException("Pass the exact 8080 run directory.");
string runDir = Path.GetFullPath(args[0]);
string manifestPath = Path.Combine(runDir, "run-manifest.json");
string inputsPath = Path.Combine(runDir, "csc-inputs", "csc-input-capture.json");
string argvPath = Path.Combine(runDir, "csc-argv.json");
string launchPath = Path.Combine(runDir, "csc-launch-observation.json");
string responsePath = Path.Combine(runDir, "csc-launch-response.rsp");
string loadPath = Path.Combine(runDir, "csc-managed-assembly-load-observation.json");
string outputPath = Path.Combine(runDir, "csc-generated-output-capture.receipt.json");
byte[] manifest = File.ReadAllBytes(manifestPath);
byte[] inputs = File.ReadAllBytes(inputsPath);
byte[] argv = File.ReadAllBytes(argvPath);
byte[] launch = File.ReadAllBytes(launchPath);
byte[] response = File.ReadAllBytes(responsePath);
byte[] load = File.ReadAllBytes(loadPath);
byte[] output = File.ReadAllBytes(outputPath);
using JsonDocument inputDoc = JsonDocument.Parse(inputs);
Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
foreach (JsonElement row in inputDoc.RootElement.GetProperty("analyzers").EnumerateArray())
{
    string relative = row.GetProperty("Path").GetString()!;
    string imagePath = Path.GetFullPath(Path.Combine(runDir, "csc-inputs", relative.Replace('/', Path.DirectorySeparatorChar)));
    string root = Path.GetFullPath(Path.Combine(runDir, "csc-inputs")) + Path.DirectorySeparatorChar;
    if (!imagePath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Analyzer path escaped run input root.");
    images.Add(relative, File.ReadAllBytes(imagePath));
}

var expected = new CSharpHlsAnalyzerLoadOutputJoinExpectedPinsV1(
    "20261208T135056703Z-3108c7684ad5480b90d37dff18d60730",
    "4d74ac7a5fb30224ed8e72a811ffc9e740d94930bf8602e5c325d790986ded01", 6025,
    "c54fe6c272888df020bee50269374af8cf45cb05d0c427c4631fb52232a3c557", 39000,
    "2b6678116b78a00a39d24c68fe5dda9a4c9f5862d487092be0af9aaabd03f78c", 41557,
    "3551c2325b7b25cf21bad9d0d732523b26905d374302f7b445d557d2c583c4f7", 991,
    "8effbe34c3b6e0375dca3048ab3a7e01b47b3e6ed46e0fd28c710626a3affff4", 38435,
    "c3e969de8b4186a634d73ef3fe9436f2f855b81079c0f376af28ba3dabbf7c1d", 411186,
    "5ed0cb273c955ebd335b21ec7df1a603c5150c466599d1daad3288b024ccfdd4", 1339,
    67412);

Require(CSharpHlsAnalyzerLoadOutputJoinDiagnosticReaderV1.TryRead(manifest, inputs, argv, launch, response, load, output, images, expected,
    out CSharpHlsAnalyzerLoadOutputJoinDiagnosticResultV1? result, out string error), "exact run rejected: " + error);
Require(result is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", AnalyzerInputCount: 10, LoadedAnalyzerImageCount: 10 }, "exact join result mismatch");
Require(result!.LoadedAnalyzerImages.Select(x => x.CscRelativePath).Distinct(StringComparer.Ordinal).Count() == 10, "duplicate analyzer paths in join");
Require(result.ClaimLimits.Contains("GeneratorCallbackObservation=NotEstablished", StringComparison.Ordinal) &&
        result.ClaimLimits.Contains("AcceptedZeroOutput=NotEstablished", StringComparison.Ordinal), "claim limits missing");

ExpectRefusal("wrong pid", manifest, inputs, argv, launch, response, load, output, images, expected with { CscProcessId = 67413 });
ExpectRefusal("changed analyzer bytes", manifest, inputs, argv, launch, response, load, output, MutateOneImage(images), expected);
ExpectRefusal("truncated observation", manifest, inputs, argv, launch, response, load.AsSpan(0, load.Length / 2).ToArray(), output, images, expected);
ExpectRefusal("changed pinned artifact", manifest, inputs, argv, launch, response, Flip(load), output, images, expected);
ExpectRefusal("changed response pin", manifest, inputs, argv, launch, Flip(response), load, output, images, expected);
ExpectRefusal("missing analyzer byte", manifest, inputs, argv, launch, response, load, output, images.Where(x => x.Key != images.Keys.First()).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal), expected);
ExpectRefusal("unknown run-manifest field", AddRunProperty(manifest, ",\"unexpected\":0"), inputs, argv, launch, response, load, output, images,
    expected with { RunManifestSha256 = Sha(AddRunProperty(manifest, ",\"unexpected\":0")), RunManifestByteLength = AddRunProperty(manifest, ",\"unexpected\":0").Length });
ExpectRefusal("duplicate run-manifest field", AddRunProperty(manifest, ",\"runId\":\"duplicate\""), inputs, argv, launch, response, load, output, images,
    expected with { RunManifestSha256 = Sha(AddRunProperty(manifest, ",\"runId\":\"duplicate\"")), RunManifestByteLength = AddRunProperty(manifest, ",\"runId\":\"duplicate\"").Length });

byte[] wrongChildOutput = MutateReceipt(output, "childPid", 67413);
ExpectReceiptMutationRefusal("wrong output child pid", wrongChildOutput);
byte[] failedChildOutput = MutateReceipt(output, "childExitCode", 1);
ExpectReceiptMutationRefusal("failed output child", failedChildOutput);

string reportPath = Path.GetFullPath(Path.Combine("TempEnv", "csc-analyzer-load-output-join-exact-20261208.json"));
Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(result, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllBytes(reportPath, reportBytes);
Console.WriteLine($"Report {reportPath} {reportBytes.Length} bytes SHA-256={Sha(reportBytes)}");

Console.WriteLine($"PASS exact run diagnostic join: {result.LoadedAnalyzerImageCount}/{result.AnalyzerInputCount} analyzer image hashes matched Csc Assembly.Location observations; callback/accepted-zero-output remain NotEstablished");

static Dictionary<string, ReadOnlyMemory<byte>> MutateOneImage(Dictionary<string, ReadOnlyMemory<byte>> source)
{
    var changed = new Dictionary<string, ReadOnlyMemory<byte>>(source, StringComparer.Ordinal);
    string key = changed.Keys.First();
    changed[key] = Flip(changed[key].ToArray());
    return changed;
}
static byte[] AddRunProperty(byte[] json, string addition)
{
    string text = Encoding.UTF8.GetString(json);
    int last = text.LastIndexOf('}');
    if (last < 0) throw new InvalidDataException("Malformed test input.");
    return Encoding.UTF8.GetBytes(text.Insert(last, addition));
}
static byte[] Flip(byte[] bytes) { byte[] copy = bytes.ToArray(); copy[^1] ^= 0x01; return copy; }
static byte[] MutateReceipt(byte[] bytes, string property, int value)
{
    JsonNode root = JsonNode.Parse(bytes)!;
    root[property] = value;
    return JsonSerializer.SerializeToUtf8Bytes(root);
}
void ExpectReceiptMutationRefusal(string label, byte[] mutatedOutput)
{
    JsonNode root = JsonNode.Parse(manifest)!;
    string outputSha = Sha(mutatedOutput);
    root["generatedOutputCapture"]!["receipt"]!["sha256"] = outputSha;
    root["generatedOutputCapture"]!["attemptedReceipt"]!["sha256"] = outputSha;
    byte[] mutatedRun = JsonSerializer.SerializeToUtf8Bytes(root);
    var mutatedPins = expected with
    {
        RunManifestSha256 = Sha(mutatedRun), RunManifestByteLength = mutatedRun.Length,
        OutputReceiptSha256 = outputSha, OutputReceiptByteLength = mutatedOutput.Length
    };
    ExpectRefusal(label, mutatedRun, inputs, argv, launch, response, load, mutatedOutput, images, mutatedPins);
}
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void ExpectRefusal(string label, byte[] run, byte[] csc, byte[] argv, byte[] launch, byte[] response, byte[] load, byte[] output,
    IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images, CSharpHlsAnalyzerLoadOutputJoinExpectedPinsV1 expected)
{
    if (CSharpHlsAnalyzerLoadOutputJoinDiagnosticReaderV1.TryRead(run, csc, argv, launch, response, load, output, images, expected, out _, out _))
        throw new InvalidOperationException("Expected refusal: " + label);
}
static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
