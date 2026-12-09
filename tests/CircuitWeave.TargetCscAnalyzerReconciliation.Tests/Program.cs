using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

if (args.Length != 2) throw new ArgumentException("Pass the exact 8080 run directory and a new report output path.");
string runDirectory = Path.GetFullPath(args[0]);
string reportPath = Path.GetFullPath(args[1]);
string runId = "20261208T135056703Z-3108c7684ad5480b90d37dff18d60730";
string verificationDirectory = Path.GetFullPath(Path.Combine(runDirectory, "..", "..", "capture-verifications", runId));

byte[] manifest = ReadRunArtifact(runDirectory, "run-manifest.json", 2 * 1024 * 1024);
byte[] capture = ReadRunArtifact(runDirectory, "sdk-project-capture.json", 32 * 1024 * 1024);
byte[] assets = ReadRunArtifact(runDirectory, "project.assets.json", 32 * 1024 * 1024);
byte[] cscInputs = ReadRunArtifact(runDirectory, "csc-inputs/csc-input-capture.json", 2 * 1024 * 1024);
byte[] inventory = ReadRunArtifact(verificationDirectory, "target-resolved-analyzer-inventory-v1.json", 256 * 1024);

var pins = new CSharpHlsTargetCscAnalyzerReconciliationPinsV1(
    runId,
    "4d74ac7a5fb30224ed8e72a811ffc9e740d94930bf8602e5c325d790986ded01", 6025,
    "158d1c7e31ed761a57529c2d2d6cbf618a972a3683c1ea801214683e0b3c3954", 23122413,
    "87974875dcbc9f293832d7b6fa2f75c6c683e28bfe7fba54288ffa18ca00e5a8", 31162,
    "c54fe6c272888df020bee50269374af8cf45cb05d0c427c4631fb52232a3c557", 39000,
    "b77bbc06a838124a3dba462568d9e260ee2e255d850ce63465c5c34dad82b03c", 3667);

using JsonDocument inputDoc = JsonDocument.Parse(cscInputs);
Dictionary<string, ReadOnlyMemory<byte>> analyzerImages = new(StringComparer.Ordinal);
foreach (JsonElement row in inputDoc.RootElement.GetProperty("analyzers").EnumerateArray())
{
    string relative = row.GetProperty("Path").GetString()!;
    analyzerImages.Add(relative, ReadAnalyzer(runDirectory, relative, row.GetProperty("bytes").GetInt32()));
}

Require(CSharpHlsTargetCscAnalyzerReconciliationDiagnosticReaderV1.TryRead(
        manifest, capture, assets, cscInputs, inventory, analyzerImages, pins,
        out CSharpHlsTargetCscAnalyzerReconciliationResultV1? result, out string error),
    "exact run rejected: " + error);
Require(result is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", CscAnalyzerRootCount: 10, TargetAnalyzerRowCount: 11,
    CscRootsWithByteMatches: 10, CoreCompileRequested: false, CscRequested: false, CscConsumption: "NotEstablished" },
    "exact-run reconciliation scope/result mismatch");
Require(result!.Rows.Select(row => row.CscRelativePath).Distinct(StringComparer.Ordinal).Count() == 10,
    "duplicate Csc input paths in reconciliation");
var logging = result.Rows.Single(row => row.CscRelativePath.EndsWith("Microsoft.Extensions.Logging.Generators.dll", StringComparison.Ordinal));
Require(logging.TargetHashMatchCount == 2 && logging.TargetSuffixPathMatchCount == 1,
    "same-byte targeting-pack/NuGet duplicate must remain explicitly ambiguous by hash and distinguishable by path suffix");
Require(result.Rows.All(row => row.TargetHashMatchCount > 0), "a Csc row lacks a byte match in target inventory");

ExpectRefusal("wrong run", manifest, capture, assets, cscInputs, inventory, analyzerImages, pins with { RunId = "wrong-run" });
ExpectRefusal("changed analyzer bytes", manifest, capture, assets, cscInputs, inventory, MutateOneImage(analyzerImages), pins);
ExpectRefusal("missing analyzer bytes", manifest, capture, assets, cscInputs, inventory,
    analyzerImages.Where(x => x.Key != analyzerImages.Keys.First()).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal), pins);
ExpectRefusal("changed project assets", manifest, capture, Flip(assets), cscInputs, inventory, analyzerImages, pins);
ExpectRefusal("changed project capture", manifest, Flip(capture), assets, cscInputs, inventory, analyzerImages, pins);
ExpectRefusal("changed Csc input capture", manifest, capture, assets, Flip(cscInputs), inventory, analyzerImages, pins);
ExpectRefusal("changed inventory bytes", manifest, capture, assets, cscInputs, Flip(inventory), analyzerImages, pins);

byte[] unknownInventory = AddTopProperty(inventory, ",\"unrecognized\":true");
ExpectRefusal("unknown inventory field", manifest, capture, assets, cscInputs, unknownInventory, analyzerImages,
    pins with { TargetInventorySha256 = Sha(unknownInventory), TargetInventoryByteLength = unknownInventory.Length });
byte[] unknownTargetRow = AddUnknownArrayRowProperty(inventory, "analyzers", "unexpectedTargetField");
ExpectRefusal("unknown target analyzer row field", manifest, capture, assets, cscInputs, unknownTargetRow, analyzerImages,
    pins with { TargetInventorySha256 = Sha(unknownTargetRow), TargetInventoryByteLength = unknownTargetRow.Length });
byte[] duplicateInventory = AddTopProperty(inventory, ",\"cscRequested\":false");
ExpectRefusal("duplicate inventory field", manifest, capture, assets, cscInputs, duplicateInventory, analyzerImages,
    pins with { TargetInventorySha256 = Sha(duplicateInventory), TargetInventoryByteLength = duplicateInventory.Length });
byte[] wrongInventoryRun = ReplaceTopString(inventory, "runId", "some-other-run");
ExpectRefusal("inventory wrong run", manifest, capture, assets, cscInputs, wrongInventoryRun, analyzerImages,
    pins with { TargetInventorySha256 = Sha(wrongInventoryRun), TargetInventoryByteLength = wrongInventoryRun.Length });
byte[] coreCompileInventory = ReplaceTopBoolean(inventory, "coreCompileRequested", false, true);
ExpectRefusal("inventory claims CoreCompile", manifest, capture, assets, cscInputs, coreCompileInventory, analyzerImages,
    pins with { TargetInventorySha256 = Sha(coreCompileInventory), TargetInventoryByteLength = coreCompileInventory.Length });
byte[] cscInventory = ReplaceTopBoolean(inventory, "cscRequested", false, true);
ExpectRefusal("inventory claims Csc", manifest, capture, assets, cscInputs, cscInventory, analyzerImages,
    pins with { TargetInventorySha256 = Sha(cscInventory), TargetInventoryByteLength = cscInventory.Length });
byte[] unknownCscRow = AddUnknownArrayRowProperty(cscInputs, "analyzers", "unexpectedCscField");
string unknownCscSha = Sha(unknownCscRow);
byte[] manifestWithUnknownCsc = ReplaceArtifactSha(manifest, "cscInputs", unknownCscSha);
string manifestWithUnknownCscSha = Sha(manifestWithUnknownCsc);
byte[] inventoryWithUnknownCsc = ReplaceTopString(inventory, "runManifestSha256", manifestWithUnknownCscSha);
ExpectRefusal("unknown Csc analyzer row field", manifestWithUnknownCsc, capture, assets, unknownCscRow, inventoryWithUnknownCsc, analyzerImages,
    pins with
    {
        RunManifestSha256 = manifestWithUnknownCscSha,
        RunManifestByteLength = manifestWithUnknownCsc.Length,
        CscInputCaptureSha256 = unknownCscSha,
        CscInputCaptureByteLength = unknownCscRow.Length,
        TargetInventorySha256 = Sha(inventoryWithUnknownCsc),
        TargetInventoryByteLength = inventoryWithUnknownCsc.Length
    });

Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(result, new JsonSerializerOptions { WriteIndented = true });
using (FileStream output = new(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
{
    output.Write(reportBytes);
    output.Flush(flushToDisk: true);
}
Console.WriteLine($"PASS target/Csc analyzer diagnostic reconciliation: roots={result.CscAnalyzerRootCount}/{result.CscAnalyzerRootCount} have SHA+length matches, unique={result.CscRootsWithUniqueByteMatches}, suffixPath={result.CscRootsWithSuffixPathMatches}; CoreCompile/Csc not requested; report={reportPath}; bytes={reportBytes.Length}; sha256={Sha(reportBytes)}");

static byte[] ReadRunArtifact(string root, string relative, int limit)
{
    string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    string fullPath = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
    if (!fullPath.StartsWith(fullRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        throw new InvalidDataException("Run artifact path escaped its root.");
    RejectReparsePath(fullRoot, fullPath);
    using FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    if (stream.Length is < 2 || stream.Length > limit) throw new InvalidDataException("Run artifact size is outside bounds.");
    byte[] bytes = new byte[checked((int)stream.Length)];
    stream.ReadExactly(bytes);
    if (stream.ReadByte() != -1) throw new InvalidDataException("Run artifact grew during read.");
    return bytes;
}

static ReadOnlyMemory<byte> ReadAnalyzer(string runDirectory, string relative, int expectedLength)
{
    if (expectedLength is < 1 or > CSharpHlsTargetCscAnalyzerReconciliationDiagnosticReaderV1.MaximumAnalyzerBytes)
        throw new InvalidDataException("Csc analyzer length is outside bound.");
    string root = Path.GetFullPath(Path.Combine(runDirectory, "csc-inputs")).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    string normalized = relative.Replace('/', Path.DirectorySeparatorChar);
    string fullPath = Path.GetFullPath(Path.Combine(root, normalized));
    if (!fullPath.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        throw new InvalidDataException("Csc analyzer path escaped the captured input root.");
    RejectReparsePath(root, fullPath);
    using FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    if (stream.Length != expectedLength) throw new InvalidDataException("Csc analyzer length changed.");
    byte[] bytes = new byte[expectedLength];
    stream.ReadExactly(bytes);
    if (stream.ReadByte() != -1) throw new InvalidDataException("Csc analyzer grew during read.");
    return bytes;
}

static void RejectReparsePath(string root, string file)
{
    DirectoryInfo rootInfo = new(root.TrimEnd(Path.DirectorySeparatorChar));
    if ((rootInfo.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Input root is a reparse point.");
    string relative = Path.GetRelativePath(root, file);
    string current = root.TrimEnd(Path.DirectorySeparatorChar);
    string[] parts = relative.Split(Path.DirectorySeparatorChar);
    for (int i = 0; i < parts.Length; i++)
    {
        current = Path.Combine(current, parts[i]);
        FileAttributes attributes = File.GetAttributes(current);
        if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Input path includes a reparse point.");
        if (i < parts.Length - 1 && (attributes & FileAttributes.Directory) == 0) throw new InvalidDataException("Input path has a non-directory parent.");
    }
}

static Dictionary<string, ReadOnlyMemory<byte>> MutateOneImage(Dictionary<string, ReadOnlyMemory<byte>> source)
{
    Dictionary<string, ReadOnlyMemory<byte>> copy = new(source, StringComparer.Ordinal);
    string key = copy.Keys.First();
    copy[key] = Flip(copy[key].ToArray());
    return copy;
}

static byte[] AddTopProperty(byte[] json, string addition)
{
    string text = Encoding.UTF8.GetString(json);
    int last = text.LastIndexOf('}');
    if (last < 0) throw new InvalidDataException("Malformed test JSON.");
    return Encoding.UTF8.GetBytes(text.Insert(last, addition));
}

static byte[] AddUnknownArrayRowProperty(byte[] json, string arrayProperty, string propertyName)
{
    JsonObject root = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("Malformed test JSON.");
    JsonArray rows = root[arrayProperty]?.AsArray() ?? throw new InvalidDataException("Missing test row array.");
    JsonObject row = rows[0]?.AsObject() ?? throw new InvalidDataException("Missing test row object.");
    row[propertyName] = true;
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

static byte[] ReplaceArtifactSha(byte[] json, string artifactProperty, string sha256)
{
    JsonObject root = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("Malformed test manifest.");
    JsonObject artifact = root[artifactProperty]?.AsObject() ?? throw new InvalidDataException("Missing test artifact.");
    artifact["sha256"] = sha256;
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

static byte[] ReplaceTopString(byte[] json, string property, string replacement)
{
    JsonObject root = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("Malformed test JSON.");
    root[property] = replacement;
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

static byte[] ReplaceTopBoolean(byte[] json, string property, bool oldValue, bool newValue)
{
    JsonObject root = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("Malformed test JSON.");
    if (root[property] is not JsonValue current || !current.TryGetValue<bool>(out bool value) || value != oldValue)
        throw new InvalidDataException("Unexpected Boolean test property.");
    root[property] = newValue;
    return JsonSerializer.SerializeToUtf8Bytes(root);
}

static byte[] Flip(byte[] bytes) { byte[] copy = bytes.ToArray(); copy[^1] ^= 0x01; return copy; }
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static void ExpectRefusal(string label, byte[] run, byte[] capture, byte[] assets, byte[] csc, byte[] inventory,
    IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images, CSharpHlsTargetCscAnalyzerReconciliationPinsV1 pins)
{
    if (CSharpHlsTargetCscAnalyzerReconciliationDiagnosticReaderV1.TryRead(run, capture, assets, csc, inventory, images, pins, out _, out _))
        throw new InvalidOperationException("Expected refusal: " + label);
}

static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
