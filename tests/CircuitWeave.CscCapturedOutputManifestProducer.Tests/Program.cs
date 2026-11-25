using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn.Bridge;

string root = Path.Combine(Path.GetTempPath(), "cw-csc-output-manifest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int checks = 0;
JsonSerializerOptions ArgvJson = new(){Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
try
{
    Fixture good = Create(root);
    var produced = Produce(good);
    Must(produced.ParsedManifest.Outputs.Length == 3 && produced.Status == "CandidateOnly" &&
        produced.Execution == "NotEstablished" && produced.Provenance == "NotEstablished" && produced.Admission == "NotAdmitted",
        "emits strict three-role candidate with closed claims");
    Must(produced.ParsedManifest.ResourceOutputStatus == "NotPresent", "resource remains NotPresent without /win32res");
    Reject(good with { InventoryPin = Flip(good.InventoryPin) }, "stale output inventory pin");
    Reject(good with { Inventory = [] }, "missing output inventory");
    Reject(MutateInventory(good, rows => rows[1]["role"] = "pe"), "duplicate output role");
    Reject(MutateInventory(good, rows => rows[0]["path"] = Path.Combine(good.Workspace, "wrong.dll")), "wrong argv-derived output path");
    Reject(MutateInventory(good, rows => rows[0]["project"] = Path.Combine(good.Workspace, "Other.csproj")), "cross-project output row");
    Reject(MutateInventory(good, rows => rows[0]["bytes"] = (long)rows[0]["bytes"]! + 1), "altered output length");
    string pePath = Path.Combine(good.Workspace,"bin","Fixture.dll"); byte[] originalPe = File.ReadAllBytes(pePath);
    try { File.WriteAllBytes(pePath, [0xFF, 0x02, 0x03]); Reject(good, "altered output bytes at same length"); }
    finally { File.WriteAllBytes(pePath, originalPe); }
    Reject(good with { CrosswalkPin = Flip(good.CrosswalkPin) }, "stale crosswalk pin");
    Reject(good with { ComparisonPin = Flip(good.ComparisonPin) }, "stale comparison pin");
    Reject(good with { Profile = ChangeProfileArgv(good.Profile) }, "profile argv mismatch");
    Must(CscOutputManifestCommand.Run(["bridge","produce-csc-output-manifest","--unknown","x"]) == 2,
        "CLI rejects unknown flags");
    Must(CscOutputManifestCommand.Run(["bridge","produce-csc-output-manifest","--workspace","x","--workspace","y"]) == 2,
        "CLI rejects duplicate flags");
    Must(RejectExistingOutput(good), "CLI refuses to overwrite existing output");
    Console.WriteLine($"CSC OUTPUT MANIFEST PRODUCER PASS checks={checks} claim=CandidateOnly/NotEstablished/NotAdmitted");
    return 0;
}
finally { Directory.Delete(root, recursive: true); }

CscCapturedOutputManifestProducerV1.Produced Produce(Fixture f) => CscCapturedOutputManifestProducerV1.CreateCandidate(
    f.Workspace, f.CoreIndex, Sha(f.CoreIndex), Sha(f.Chunk), f.Profile, Sha(f.Profile), f.CaptureIndex,
    f.CaptureRoot, f.Inventory, f.InventoryPin, f.Crosswalk, f.CrosswalkPin, f.Comparison, f.ComparisonPin);
void Reject(Fixture f, string label)
{
    try { _ = Produce(f); throw new InvalidOperationException("FAIL expected refusal: " + label); }
    catch (Exception ex) when (ex is IOException or InvalidDataException) { checks++; Console.WriteLine("PASS rejects " + label); }
}
Fixture MutateInventory(Fixture f, Action<JsonArray> mutate)
{
    JsonObject obj = JsonNode.Parse(f.Inventory)!.AsObject(); mutate(obj["outputs"]!.AsArray());
    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(obj);
    return f with { Inventory = bytes, InventoryPin = Sha(bytes) };
}
bool RejectExistingOutput(Fixture f)
{
    string inputs = Path.Combine(f.Workspace,"cli-inputs"); Directory.CreateDirectory(inputs);
    string Write(string name, byte[] bytes) { string p=Path.Combine(inputs,name); File.WriteAllBytes(p,bytes); return p; }
    string index=Write("index.json",f.CoreIndex), profile=Write("profile.json",f.Profile), inventory=Write("inventory.json",f.Inventory),
        crosswalk=Write("crosswalk.json",f.Crosswalk), comparison=Write("comparison.json",f.Comparison), output=Path.Combine(inputs,"existing.json");
    File.WriteAllText(output,"keep");
    int rc=CscOutputManifestCommand.Run(["bridge","produce-csc-output-manifest","--workspace",f.Workspace,
        "--core-index",index,"--core-index-sha256",Sha(f.CoreIndex),"--core-closure-sha256",Sha(f.Chunk),
        "--csc-profile",profile,"--csc-profile-sha256",Sha(f.Profile),"--capture-index-sha256",f.CaptureIndex,
        "--capture-root-sha256",f.CaptureRoot,"--output-inventory",inventory,"--output-inventory-sha256",Sha(f.Inventory),
        "--task-crosswalk",crosswalk,"--task-crosswalk-sha256",Sha(f.Crosswalk),"--direct-comparison",comparison,
        "--direct-comparison-sha256",Sha(f.Comparison),"--output",output]);
    return rc == 2 && File.ReadAllText(output)=="keep";
}
byte[] ChangeProfileArgv(byte[] original)
{
    CscClosureProfileV1.Profile p = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(original)!;
    CscClosureProfileV1.Command c = p.Commands[0];
    var tokens = c.Argv.Select(t => t with { Token = t.Ordinal == 1 ? "/out:bin/changed.dll" : t.Token }).ToArray();
    string argv = Hash(JsonSerializer.SerializeToUtf8Bytes(tokens.Select(x => x.Token).ToArray(), ArgvJson));
    var changed = p with { Commands = [c with { Argv = tokens, ArgvSha256 = argv }] };
    return JsonSerializer.SerializeToUtf8Bytes(changed);
}

Fixture Create(string parent)
{
    string workspace = Path.Combine(parent, "owned"); Directory.CreateDirectory(workspace);
    string project = Path.Combine(workspace, "Fixture.csproj");
    string sourcePath = Path.Combine(workspace, "Fixture.cs"); byte[] source = "class Fixture {}"u8.ToArray(); File.WriteAllBytes(sourcePath, source);
    string[] argv = [sourcePath, "/out:bin/Fixture.dll", "/pdb:bin/Fixture.pdb", "/refout:bin/ref/Fixture.dll"];
    string node = project + "|primary";
    var tokens = argv.Select((token, i) => new CscClosureProfileV1.CommandToken(i, token,
        i == 0 ? "source" : "option", i == 0 ? 0 : null)).ToArray();
    string argvSha = Hash(JsonSerializer.SerializeToUtf8Bytes(argv, ArgvJson));
    string rawRoot = new string('B', 64).ToLowerInvariant(), rawIndex = new string('A', 64).ToLowerInvariant();
    byte[] chunk = Jsonl([new { Path = "base/Fixture.cs", Role = "source", Sha256 = Sha(source), Bytes = (long)source.Length }]);
    Directory.CreateDirectory(Path.Combine(workspace, "base")); File.WriteAllBytes(Path.Combine(workspace,"base","chunk.jsonl"), chunk);
    // Keep index row path and Core closure bytes aligned with the independently imported workspace.
    byte[] index = JsonSerializer.SerializeToUtf8Bytes(new { Schema = BridgeSegmentIndexImporterV2.Schema,
        Roots = new[] { new { TypeName = "Fixture", MethodName = "Run", MetadataToken = (int?)null, TypeArguments = Array.Empty<string>(), MethodArguments = Array.Empty<string>() } },
        Chunks = new[] { new { Path = "base/chunk.jsonl", Sha256 = Sha(chunk), Bytes = chunk.Length, Rows = 1 } }, ClosureSha256 = Sha(chunk) });
    string coreIndexSha = Sha(index).ToLowerInvariant(), coreClosure = Sha(chunk);
    // Imported row file is expected at base/Fixture.cs, with canonical source bytes.
    Directory.CreateDirectory(Path.Combine(workspace,"base")); File.WriteAllBytes(Path.Combine(workspace,"base","Fixture.cs"), source);
    CscClosureProfileV1.Profile profile = new(CscClosureProfileV1.Schema, "candidate-only", rawRoot, rawIndex,
        coreIndexSha, coreClosure.ToLowerInvariant(), [new(node,"primary",workspace,null,argvSha,tokens)],
        [new(0,node,"csc-source","source","Fixture.cs",sourcePath,"base/Fixture.cs", "source",source.Length,Sha(source))], [],
        [new(node,new string('E',64).ToLowerInvariant(),new string('D',64).ToLowerInvariant(),null)],
        new("NotEstablished","NotEstablished","NotAdmitted"));
    byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(profile);
    var outputRows = new List<object>();
    Add("pe", "bin/Fixture.dll", "01 02 03"u8.ToArray());
    Add("pdb", "bin/Fixture.pdb", "04 05"u8.ToArray());
    Add("refout", "bin/ref/Fixture.dll", "06 07 08"u8.ToArray());
    void Add(string role,string path,byte[] bytes) { string full=Path.Combine(workspace,path.Replace('/',Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full,bytes); outputRows.Add(new { project,role,path=full,bytes=(long)bytes.Length,sha256=Sha(bytes) }); }
    byte[] inventory = JsonSerializer.SerializeToUtf8Bytes(new { schema="circuitweave.pinned-golden-csc-project-output-hash-manifest/v1",status="CandidateOnly",
        goldenCommit=CscCapturedOutputManifestProducerV1.PinnedGoldenCommit,goldenTree=CscCapturedOutputManifestProducerV1.PinnedGoldenTree,
        sdk=CscCapturedOutputManifestProducerV1.PinnedSdk,cscTaskEvents=1,outputs=outputRows,limitation="Synthetic byte inventory; not Csc execution evidence." });
    string compilerSha = new string('E',64).ToLowerInvariant();
    object responseCounts = new { sources=1,references=0,analyzers=0,analyzerConfigs=0,embedded=0,additionalFiles=0,resources=0 };
    byte[] crosswalk = JsonSerializer.SerializeToUtf8Bytes(new { schema="circuitweave.pinned-golden-windows-csc-probe-crosswalk/v1",
        status="PASS_UNQUALIFIED_PINNED_RELEASE_CSC_TASK_PROCESS_RSP_CROSSWALK",goldenCommit=CscCapturedOutputManifestProducerV1.PinnedGoldenCommit,
        tree=CscCapturedOutputManifestProducerV1.PinnedGoldenTree,sdk=CscCapturedOutputManifestProducerV1.PinnedSdk,rootProject=project,
        allTaskEventsSucceeded=true,allCompilerPinsMatched=true,taskEventCount=1,probeProcessCount=1,
        rootResponse=new { compilerExeSha256=compilerSha,responseArgvCount=argv.Length,responseCounts },
        events=new[] { new { projectFile=project,taskSucceeded=true,responseArgvCount=argv.Length } } });
    byte[] comparison=JsonSerializer.SerializeToUtf8Bytes(new { schema="circuitweave.pe-method-il-comparison/v1",rightSha256=((dynamic)outputRows[0]).sha256,
        leftMethodDefinitions=1,rightMethodDefinitions=1,missingFromLeft=0,missingFromRight=0,methodBodyDifferences=0,signatureOrMethodFlagsDifferences=0 });
    // Serialize anonymous row's hash directly in comparison to avoid dynamic binder.
    JsonObject cmp=JsonNode.Parse(comparison)!.AsObject(); cmp["rightSha256"] = JsonNode.Parse(inventory)!["outputs"]![0]!["sha256"]!.DeepClone(); comparison=JsonSerializer.SerializeToUtf8Bytes(cmp);
    return new(workspace,index,profileBytes,inventory,Sha(inventory),crosswalk,Sha(crosswalk),comparison,Sha(comparison),rawIndex,rawRoot,chunk);
}
static byte[] Jsonl(IEnumerable<object> rows) { using var s=new MemoryStream(); foreach(var row in rows){s.Write(JsonSerializer.SerializeToUtf8Bytes(row));s.WriteByte((byte)'\n');} return s.ToArray(); }
static string Sha(ReadOnlySpan<byte> b)=>Convert.ToHexString(SHA256.HashData(b));
static string Hash(ReadOnlySpan<byte> b)=>Sha(b);
static string Flip(string s)=>(s[0]=='0'?'1':'0')+s[1..];
void Must(bool value,string label){if(!value)throw new InvalidOperationException("FAIL "+label);checks++;Console.WriteLine("PASS "+label);}
sealed record Fixture(string Workspace,byte[] CoreIndex,byte[] Profile,byte[] Inventory,string InventoryPin,byte[] Crosswalk,string CrosswalkPin,byte[] Comparison,string ComparisonPin,string CaptureIndex,string CaptureRoot,byte[] Chunk);
