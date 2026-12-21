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

// V3 is intentionally a separate preflight contract. Build its source and generator
// rows from the exact V2 closure and the independently validated V1 driver witness.
// The current Golden closure is expected to refuse because it lacks PE/PDB/refout and
// task-bound resource outputs; this proves no partial V2 package is treated as replay.
JsonSerializerOptions fixtureJson = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
CscClosureProfileV1.Profile closureProfile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(profile, fixtureJson) ??
    throw new InvalidDataException("Missing staged Csc closure profile.");
CscGeneratedSourceOrderV1.Manifest orderProfile = JsonSerializer.Deserialize<CscGeneratedSourceOrderV1.Manifest>(manifest, fixtureJson) ??
    throw new InvalidDataException("Missing generated-source order manifest.");
CscClosureProfileV1.Command primary = closureProfile.Commands.Single(x => x.ProjectRole == "primary");
Dictionary<int, CscClosureProfileV1.FileEntry> fileByOrdinal = closureProfile.Files.ToDictionary(x => x.CoreRowOrdinal);
CscCapturedGeneratedOutputProfileV3.SourceOperand[] sourceOperands = primary.Argv.Where(x => x.Kind == "source").Select((token, ordinal) =>
{
    if (token.CoreRowOrdinal is not int rowOrdinal || !fileByOrdinal.TryGetValue(rowOrdinal, out CscClosureProfileV1.FileEntry? file))
        throw new InvalidDataException("Unbound primary source operand in fixture input.");
    return new CscCapturedGeneratedOutputProfileV3.SourceOperand(ordinal, rowOrdinal,
        file.NodeId, file.LogicalPath, file.CorePath, file.Bytes, file.Sha256);
}).ToArray();
CscCapturedGeneratedOutputProfileV3.GeneratedOutput[] generatedOutputs = orderProfile.Rows.Select(row =>
    new CscCapturedGeneratedOutputProfileV3.GeneratedOutput(row.DriverOrdinal,
        row.CoreRowOrdinal, row.NodeId, row.LogicalPath, row.CorePath,
        row.CapturedBytes, row.CapturedSha256)).ToArray();
CscCapturedGeneratedOutputProfileV3.OutputRow[] v3Outputs = closureProfile.Files
    .Where(x => x.Kind is "compiler-pe" or "compiler-pdb" or "compiler-refout" or "win32-resource-output")
    .Select(x => new CscCapturedGeneratedOutputProfileV3.OutputRow(x.Kind,
        x.CoreRowOrdinal, x.NodeId, x.LogicalPath, x.CorePath, x.Bytes, x.Sha256)).ToArray();
CscCapturedGeneratedOutputProfileV3.Profile v3Profile = new CscCapturedGeneratedOutputProfileV3.Profile(
    CscCapturedGeneratedOutputProfileV3.Schema, "candidate-only", "NotEstablished",
    "NotEstablished", "NotAdmitted", "NotRun", profileSha.ToLowerInvariant(),
    indexSha.ToLowerInvariant(), closureSha.ToLowerInvariant(), manifestSha.ToLowerInvariant(),
    primary.NodeId, primary.ArgvSha256,
    ["compiler-pe", "compiler-pdb", "compiler-refout"], "NotPresent",
    sourceOperands, generatedOutputs, v3Outputs);
byte[] v3ProfileBytes = JsonSerializer.SerializeToUtf8Bytes(v3Profile);
string v3ProfileSha = Hash(v3ProfileBytes);
ExpectV3Refusal("Golden V3 package missing PE/PDB/refout/task resource outputs", () =>
    CscCapturedGeneratedOutputProfileV3.AuditBindings(v3ProfileBytes, v3ProfileSha,
        profile, profileSha, indexSha, closureSha, manifest, manifestSha));
CscCapturedGeneratedOutputProfileV3.Profile reorderedSources = v3Profile with { SourceOperands = sourceOperands.Reverse().ToArray() };
byte[] reorderedV3Bytes = JsonSerializer.SerializeToUtf8Bytes(reorderedSources);
ExpectV3Refusal("V3 refuses reordered Csc source operands", () =>
    CscCapturedGeneratedOutputProfileV3.AuditBindings(reorderedV3Bytes, Hash(reorderedV3Bytes),
        profile, profileSha, indexSha, closureSha, manifest, manifestSha));
CscCapturedGeneratedOutputProfileV3.Profile reorderedGenerated = v3Profile with { GeneratedOutputs = generatedOutputs.Reverse().ToArray() };
byte[] reorderedGeneratedBytes = JsonSerializer.SerializeToUtf8Bytes(reorderedGenerated);
ExpectV3Refusal("V3 refuses generated output order drift", () =>
    CscCapturedGeneratedOutputProfileV3.AuditBindings(reorderedGeneratedBytes,
        Hash(reorderedGeneratedBytes), profile, profileSha, indexSha, closureSha, manifest, manifestSha));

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

void ExpectV3Refusal(string name,
    Func<CscCapturedGeneratedOutputProfileV3.Result> action)
{
    try { _ = action(); }
    catch (InvalidDataException) { Check(true, name); return; }
    throw new InvalidOperationException("Expected fail-closed V3 refusal: " + name);
}

static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static string WrongSha(string sha) => (sha[0] == '0' ? "1" : "0") + sha[1..];
