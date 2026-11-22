using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Frontend.Roslyn.Bridge;

string root = Path.Combine(Path.GetTempPath(), "cw-generated-preflight-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    string workspace = Path.Combine(root, "workspace"); Directory.CreateDirectory(workspace);
    string original = Path.Combine(root, "original"); Directory.CreateDirectory(original);
    string generated = Path.Combine(original, "generated"); Directory.CreateDirectory(Path.Combine(generated, "nested"));
    string staged = Path.Combine(workspace, "stage"); Directory.CreateDirectory(staged);
    string snapshot = Path.Combine(workspace, "generated-snapshot"); Directory.CreateDirectory(Path.Combine(snapshot, "nested"));

    string sourceOrigin = Path.Combine(original, "source.cs");
    string referenceOrigin = Path.Combine(original, "reference.dll");
    string peOrigin = Path.Combine(original, "candidate.dll");
    string pdbOrigin = Path.Combine(original, "candidate.pdb");
    string generatedOrigin = Path.Combine(generated, "nested", "Model.g.cs");
    byte[] source = "class Input {}"u8.ToArray();
    byte[] reference = [1, 2, 3];
    byte[] pe = [4, 5]; byte[] pdb = [6, 7]; byte[] generatedBytes = "// generated fixture\n"u8.ToArray();
    File.WriteAllBytes(sourceOrigin, source); File.WriteAllBytes(referenceOrigin, reference);
    File.WriteAllBytes(peOrigin, pe); File.WriteAllBytes(pdbOrigin, pdb); File.WriteAllBytes(generatedOrigin, generatedBytes);
    File.WriteAllBytes(Path.Combine(snapshot, "nested", "Model.g.cs"), generatedBytes);

    string rsp = string.Join(' ', new[] { "/target:library", $"/out:\"{peOrigin}\"",
        $"/reference:\"{referenceOrigin}\"", $"/generatedfilesout:\"{generated}\"", $"\"{sourceOrigin}\"" });
    byte[][] inputs = [System.Text.Encoding.UTF8.GetBytes(rsp), source, reference, pe, pdb, generatedBytes];
    string[] roles = ["response", "source", "reference", "pe-output", "pdb-output", "generated-output"];
    string[] origins = [Path.Combine(original, "build.rsp"), sourceOrigin, referenceOrigin, peOrigin, pdbOrigin, generatedOrigin];
    string[] stageNames = ["response.rsp", "source.bin", "reference.bin", "pe.bin", "pdb.bin", "flat-generated.bin"];
    var entries = new List<object>();
    for (int i = 0; i < inputs.Length; i++)
    {
        File.WriteAllBytes(Path.Combine(staged, stageNames[i]), inputs[i]);
        entries.Add(new { ordinal = i, role = roles[i], path = "stage/" + stageNames[i], bytes = inputs[i].Length, sha256 = Sha(inputs[i]) });
    }
    byte[] inventory = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.csc-execution-inventory/v1", scope = "synthetic-test-only", entries });
    string inventoryPath = Path.Combine(workspace, "inventory.json"); File.WriteAllBytes(inventoryPath, inventory);

    object mappingObject = new
    {
        schema = "circuitweave.csc-origin-map/v1", baseDirectory = original, generatedOutputDirectory = generated,
        entries = origins.Select((path, ordinal) => new { ordinal, originalPath = path }).ToArray()
    };
    byte[] mapping = JsonSerializer.SerializeToUtf8Bytes(mappingObject);
    string mappingPath = Path.Combine(workspace, "mapping.json"); File.WriteAllBytes(mappingPath, mapping);
    byte[] set = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.generated-output-set/v1",
        entries = new[] { new { inventoryOrdinal = 5, path = "nested/Model.g.cs", bytes = generatedBytes.Length, sha256 = Sha(generatedBytes) } }
    });
    string setPath = Path.Combine(workspace, "generated-set.json"); File.WriteAllBytes(setPath, set);

    string roslynSha = Sha(File.ReadAllBytes(typeof(CommandLineParser).Assembly.Location));
    string csharpSha = Sha(File.ReadAllBytes(typeof(CSharpCommandLineParser).Assembly.Location));
    var result = Audit(mapping, mappingPath, inventoryPath, inventory, setPath, set, workspace, roslynSha, csharpSha);
    Must(result.Status == "CandidateOnly" && result.GeneratedFiles == 1 && result.GeneratedBytes == generatedBytes.Length &&
        result.Execution == "NotEstablished" && result.Ownership == "NotEstablished" && result.Admission == "NotAdmitted",
        "complete linked candidate and bounded result");
    Must(CscGeneratedOutputPreflightV1.HasOutputPathComponent("PePdbPathsMatched;GeneratedDirectoryMatched;NoRefOutputRequested", "GeneratedDirectoryMatched"),
        "exact generated-directory status token");
    Must(!CscGeneratedOutputPreflightV1.HasOutputPathComponent("PePdbPathsMatched;NotGeneratedDirectoryMatched;NoRefOutputRequested", "GeneratedDirectoryMatched") &&
        !CscGeneratedOutputPreflightV1.HasOutputPathComponent("PePdbPathsMatched;GeneratedDirectoryMatchedButNotCompared;NoRefOutputRequested", "GeneratedDirectoryMatched"),
        "reject qualified or negated generated-directory status tokens");
    Console.WriteLine("PASS generated-directory status requires an exact token");
    Console.WriteLine("PASS flattened stage path linked by ordinal, bytes and exact original relative path");

    origins[5] = Path.Combine(generated, "other", "Model.g.cs");
    byte[] alteredMapping = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.csc-origin-map/v1", baseDirectory = original, generatedOutputDirectory = generated,
        entries = origins.Select((path, ordinal) => new { ordinal, originalPath = path }).ToArray()
    });
    MustReject(() => Audit(alteredMapping, mappingPath, inventoryPath, inventory, setPath, set, workspace, roslynSha, csharpSha),
        "same-directory but wrong relative origin path");
    Console.WriteLine("PASS refuses generated set mapped to a different relative origin");
    return 0;
}
finally { Directory.Delete(root, recursive: true); }

static CscGeneratedOutputPreflightV1.Result Audit(byte[] mapping, string mappingPath, string inventoryPath,
    byte[] inventory, string setPath, byte[] set, string workspace, string roslynSha, string csharpSha) =>
    CscGeneratedOutputPreflightV1.Audit(workspace, inventoryPath, Sha(inventory), mapping, Sha(mapping),
        roslynSha, csharpSha, setPath, Sha(set), "generated-snapshot");

static void Must(bool condition, string label) { if (!condition) throw new Exception("FAIL: " + label); }
static void MustReject(Action action, string label)
{
    try { action(); } catch (InvalidDataException) { return; }
    throw new Exception("FAIL: accepted " + label);
}
static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
