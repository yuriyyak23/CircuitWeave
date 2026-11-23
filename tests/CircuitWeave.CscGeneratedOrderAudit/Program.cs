using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Frontend.Roslyn.Bridge;

if (args.Length != 10)
    throw new ArgumentException("Expected workspace, index, index SHA, closure SHA, profile, profile SHA, order manifest, manifest SHA, PDB, PDB SHA.");

string workspace = Path.GetFullPath(args[0]);
byte[] index = File.ReadAllBytes(args[1]);
string indexSha = args[2];
string closureSha = args[3];
byte[] profile = File.ReadAllBytes(args[4]);
string profileSha = args[5];
byte[] manifest = File.ReadAllBytes(args[6]);
string manifestSha = args[7];
byte[] pdb = File.ReadAllBytes(args[8]);
string pdbSha = args.Length > 9 ? args[9] : throw new ArgumentException("Expected PDB SHA-256.");

int checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + label);
    checks++;
    Console.WriteLine("PASS: " + label);
}

CscGeneratedSourceOrderV1.Result positive = CscGeneratedSourceOrderV1.Audit(workspace,
    profile, profileSha, index, indexSha, closureSha, manifest, manifestSha, pdb, pdbSha);
Check(positive.Status == "CandidateOnly" && positive.GeneratedSources == 50 &&
    positive.PdbGeneratedDocuments == 50 && positive.Admission == "NotAdmitted",
    "real pinned Golden generated-source rows and PDB order join");

ExpectRefusal("wrong external PDB pin", () => CscGeneratedSourceOrderV1.Audit(workspace,
    profile, profileSha, index, indexSha, closureSha, manifest, manifestSha, pdb,
    WrongSha(pdbSha)));

JsonNode parsed = JsonNode.Parse(manifest) ?? throw new InvalidDataException("Missing order manifest JSON.");
JsonArray rows = parsed["rows"]!.AsArray();
JsonNode first = rows[0]!.DeepClone();
rows[0] = rows[1]!.DeepClone();
rows[1] = first;
byte[] swapped = JsonSerializer.SerializeToUtf8Bytes(parsed, new JsonSerializerOptions { WriteIndented = true });
ExpectRefusal("reordered generated output rows", () => CscGeneratedSourceOrderV1.Audit(workspace,
    profile, profileSha, index, indexSha, closureSha, swapped, Hash(swapped), pdb, pdbSha));

parsed = JsonNode.Parse(manifest) ?? throw new InvalidDataException("Missing order manifest JSON.");
parsed["rows"]!.AsArray()[0]!["capturedSha256"] = WrongSha(
    parsed["rows"]!.AsArray()[0]!["capturedSha256"]!.GetValue<string>());
byte[] altered = JsonSerializer.SerializeToUtf8Bytes(parsed, new JsonSerializerOptions { WriteIndented = true });
ExpectRefusal("altered generated source hash", () => CscGeneratedSourceOrderV1.Audit(workspace,
    profile, profileSha, index, indexSha, closureSha, altered, Hash(altered), pdb, pdbSha));

parsed = JsonNode.Parse(manifest) ?? throw new InvalidDataException("Missing order manifest JSON.");
parsed["rows"]!.AsArray().RemoveAt(0);
byte[] missing = JsonSerializer.SerializeToUtf8Bytes(parsed, new JsonSerializerOptions { WriteIndented = true });
ExpectRefusal("missing generated source row", () => CscGeneratedSourceOrderV1.Audit(workspace,
    profile, profileSha, index, indexSha, closureSha, missing, Hash(missing), pdb, pdbSha));

Console.WriteLine($"CSC GENERATED ORDER AUDIT PASS checks={checks} rows={positive.GeneratedSources} pdbDocuments={positive.PdbGeneratedDocuments} status=CandidateOnly admission=NotAdmitted");

void ExpectRefusal(string name, Func<CscGeneratedSourceOrderV1.Result> action)
{
    try { _ = action(); }
    catch (InvalidDataException) { Check(true, name); return; }
    throw new InvalidOperationException("Expected fail-closed refusal: " + name);
}

static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static string WrongSha(string sha) => (sha[0] == '0' ? "1" : "0") + sha[1..];
