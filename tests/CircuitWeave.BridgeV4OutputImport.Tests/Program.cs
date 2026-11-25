using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn.Bridge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

string temp = Path.Combine(Path.GetTempPath(), "cw-bridge-v4-" + Guid.NewGuid().ToString("N"));
if (args.Length > 0)
{
    if (args.Length != 14 || args[0] != "--import-external-v4")
        throw new ArgumentException("Usage: --import-external-v4 <base-index> <base-index-sha> <base-closure-sha> <capture-root-sha> <capture-index-sha> <profile> <profile-sha> <workspace> <output-index> <output-closure-sha> <output-index-sha> <witness> <witness-sha>");
    BridgeV4OutputIndexRequest externalRequest = new(
        File.ReadAllBytes(args[1]), args[3].ToUpperInvariant(), args[2].ToUpperInvariant(),
        args[4].ToUpperInvariant(), args[5].ToUpperInvariant(), File.ReadAllBytes(args[6]),
        args[7].ToUpperInvariant(), args[8], File.ReadAllBytes(args[9]), args[10].ToUpperInvariant(),
        args[11].ToUpperInvariant(), File.ReadAllBytes(args[12]), args[13].ToUpperInvariant());
    BridgeV4OutputIndexResult external = BridgeSegmentIndexImporterV4.Import(externalRequest);
    Console.WriteLine($"EXTERNAL V4 IMPORT state={external.State} diagnostic={external.Diagnostic.Code} message={external.Diagnostic.Message} outputs={external.Outputs?.Count ?? 0} admission={external.Admission}");
    if (external.State != BridgeImportState.Candidate || external.Outputs is not { Count: 3 } ||
        external.Admission != "NotAdmitted" || external.Execution != "NotEstablished" ||
        external.Provenance != "NotEstablished")
        return 2;
    string Flip(string pin) => (pin[0] == '0' ? "1" : "0") + pin[1..];
    BridgeV4OutputIndexResult staleRawPin = BridgeSegmentIndexImporterV4.Import(
        externalRequest with { ExpectedCaptureIndexSha256 = Flip(externalRequest.ExpectedCaptureIndexSha256) });
    BridgeV4OutputIndexResult staleWitnessPin = BridgeSegmentIndexImporterV4.Import(
        externalRequest with { ExpectedTaskOutputWitnessSha256 = Flip(externalRequest.ExpectedTaskOutputWitnessSha256) });
    if (staleRawPin.State != BridgeImportState.Rejected || staleWitnessPin.State != BridgeImportState.Rejected)
        return 3;
    string outputPath = Path.Combine(externalRequest.OwnedWorkspace,
        external.Outputs[0].RelativePath.Replace('/', Path.DirectorySeparatorChar));
    byte[] originalPayload = File.ReadAllBytes(outputPath);
    byte[] alteredPayload = originalPayload.ToArray();
    alteredPayload[0] ^= 0x01;
    BridgeV4OutputIndexResult alteredPayloadResult;
    try
    {
        File.WriteAllBytes(outputPath, alteredPayload);
        alteredPayloadResult = BridgeSegmentIndexImporterV4.Import(externalRequest);
    }
    finally { File.WriteAllBytes(outputPath, originalPayload); }
    if (alteredPayloadResult.State != BridgeImportState.Rejected)
        return 4;
    Console.WriteLine("EXTERNAL V4 NEGATIVES staleRawPin=Rejected alteredPayload=Rejected staleWitnessPin=Rejected");
    return 0;
}
Directory.CreateDirectory(temp);
int checks = 0;
CompilerOutputs primaryCompilerOutputs = CompileCompilerOutputs("Fixture",
    "public static class Fixture { public static int Add() => 1; }");
CompilerOutputs alternateCompilerOutputs = CompileCompilerOutputs("AlternateFixture",
    "public static class AlternateFixture { public static int Add() => 2; }");
try
{
    Fixture good = Create(temp, "good");
    BridgeV4OutputIndexResult accepted = Import(good);
    Must(accepted.State == BridgeImportState.Candidate && accepted.Outputs is { Count: 3 } &&
        accepted.Outputs.Select(x => x.Role).SequenceEqual(["compiler-pe", "compiler-pdb", "compiler-refout"]) &&
        accepted.Execution == "NotEstablished" && accepted.Provenance == "NotEstablished" &&
        accepted.TaskWitness == "NotEstablished" && accepted.Admission == "NotAdmitted",
        "V4 imports all compiler outputs from supplement as candidate only");
    Fixture unicodeOrdinal = Create(temp, "unicode-ordinal", unicodeOrdinalPaths: true);
    BridgeV4OutputIndexResult unicodeAccepted = Import(unicodeOrdinal);
    Must(unicodeAccepted.State == BridgeImportState.Candidate,
        "V4 accepts supplementary/BMP output paths serialized in UTF-16 ordinal order");
    OutputManifestFixture manifestFixture = CreateOutputManifestFixture(temp);
    BridgeV4OutputManifestV1.Manifest parsedManifest = BridgeV4OutputManifestV1.Parse(
        manifestFixture.Bytes, Lower(Sha(manifestFixture.Bytes)), manifestFixture.BaseIndexSha,
        manifestFixture.BaseClosureSha, manifestFixture.Profile);
    Must(parsedManifest.Outputs.Length == 3 && parsedManifest.PrimaryNodeId == "Fixture.PrimaryCsc" &&
        parsedManifest.Outputs.Select(x => x.Role).Order(StringComparer.Ordinal).SequenceEqual(
            new[] { "compiler-pe", "compiler-pdb", "compiler-refout" }.Order(StringComparer.Ordinal)),
        "C# output-manifest parser binds three required roles to the pinned primary argv");
    Must(RejectsManifest(manifestFixture, Wrong(Lower(Sha(manifestFixture.Bytes))),
        manifestFixture.BaseIndexSha, manifestFixture.BaseClosureSha),
        "C# output-manifest parser rejects a stale external manifest pin");
    Must(RejectsManifest(manifestFixture with { Bytes = ChangeManifest(manifestFixture.Bytes,
            root => root["baseClosureSha256"] = Wrong(manifestFixture.BaseClosureSha)) },
        null, manifestFixture.BaseIndexSha, manifestFixture.BaseClosureSha),
        "C# output-manifest parser rejects a stale raw HardwareBridge capture closure binding");
    Must(RejectsManifest(manifestFixture with { Bytes = ChangeManifest(manifestFixture.Bytes,
            root => root["outputs"]![0]!["logicalPath"] = "outside.dll") },
        null, manifestFixture.BaseIndexSha, manifestFixture.BaseClosureSha),
        "C# output-manifest parser rejects output paths detached from primary argv");
    Fixture producerBase = Create(temp, "csharp-output-producer");
    ProducerRun producerRun = InvokeOutputProducer(producerBase, primaryCompilerOutputs,
        temp, staleManifestPin: false);
    try
    {
        if (producerRun.ExitCode != 0) Console.WriteLine("C# output producer refusal: " + producerRun.Error);
        Must(producerRun.ExitCode == 0 && producerRun.Receipt?.RootElement.GetProperty("status").GetString() == "CandidateOnly" &&
            producerRun.Receipt.RootElement.GetProperty("admission").GetString() == "NotAdmitted" &&
            producerRun.Receipt.RootElement.GetProperty("taskExecution").GetString() == "NotEstablished" &&
            File.Exists(producerRun.OutputIndex) && File.Exists(producerRun.OutputWitness) &&
            Directory.Exists(producerRun.OutputWorkspace),
            "C# producer snapshots pinned Csc outputs and passes independent V4 import candidate-only");
    }
    finally { CleanupProducerRun(producerRun); }
    ProducerRun staleManifestRun = InvokeOutputProducer(producerBase, primaryCompilerOutputs,
        temp, staleManifestPin: true);
    try
    {
        Must(staleManifestRun.ExitCode == 2 && staleManifestRun.Receipt is null &&
            !Directory.Exists(staleManifestRun.OutputWorkspace) && !File.Exists(staleManifestRun.OutputIndex),
            "C# producer refuses stale output manifest pin before creating snapshot workspace");
    }
    finally { CleanupProducerRun(staleManifestRun); }
    ProducerRun staleRawCaptureRun = InvokeOutputProducer(producerBase, primaryCompilerOutputs,
        temp, staleManifestPin: false, wrongRawCapturePin: true);
    try
    {
        if (!staleRawCaptureRun.Error.Contains("CWINT03_OUTPUT_MANIFEST", StringComparison.Ordinal))
            Console.WriteLine("Unexpected raw pin refusal: " + staleRawCaptureRun.Error);
        Must(staleRawCaptureRun.ExitCode == 2 && staleRawCaptureRun.Error.Contains("CWINT03_OUTPUT_MANIFEST", StringComparison.Ordinal) &&
            staleRawCaptureRun.Receipt is null,
            "C# producer refuses output supplement bound to the wrong raw capture pins");
    }
    finally { CleanupProducerRun(staleRawCaptureRun); }
    ProducerRun alteredOutputRun = InvokeOutputProducer(producerBase, primaryCompilerOutputs,
        temp, staleManifestPin: false, wrongOutputHash: true);
    try
    {
        Must(alteredOutputRun.ExitCode == 2 && alteredOutputRun.Error.Contains("changed or differs", StringComparison.Ordinal),
            "C# producer refuses output bytes changed from the external manifest hash");
    }
    finally { CleanupProducerRun(alteredOutputRun); }
    BridgeV4OutputIndexResult withResource = Import(Create(temp, "resource", resource: true));
    Must(withResource.State == BridgeImportState.Candidate && withResource.Outputs is { Count: 4 } &&
        withResource.Outputs.Any(x => x.Role == "win32-resource-output") && withResource.Admission == "NotAdmitted",
        "optional task resource is imported only when explicitly captured");

    Reject("missing explicit raw capture pins", good with { Request = good.Request with { ExpectedCaptureIndexSha256 = "" } });
    Reject("wrong raw capture index pin", good with { Request = good.Request with { ExpectedCaptureIndexSha256 = Wrong(good.Request.ExpectedCaptureIndexSha256) } });
    Reject("wrong raw capture root pin", good with { Request = good.Request with { ExpectedCaptureRootSha256 = Wrong(good.Request.ExpectedCaptureRootSha256) } });
    Reject("wrong V2 index pin", good with { Request = good.Request with { ExpectedBaseV2IndexSha256 = Wrong(good.Request.ExpectedBaseV2IndexSha256) } });
    Reject("wrong V2 closure pin", good with { Request = good.Request with { ExpectedBaseV2ClosureSha256 = Wrong(good.Request.ExpectedBaseV2ClosureSha256) } });
    Reject("wrong output index pin", good with { Request = good.Request with { ExpectedOutputIndexSha256 = Wrong(good.Request.ExpectedOutputIndexSha256) } });
    Reject("wrong output closure pin", good with { Request = good.Request with { ExpectedOutputClosureSha256 = Wrong(good.Request.ExpectedOutputClosureSha256) } });
    Reject("wrong witness pin", good with { Request = good.Request with { ExpectedTaskOutputWitnessSha256 = Wrong(good.Request.ExpectedTaskOutputWitnessSha256) } });
    Reject("wrong Csc profile pin", good with { Request = good.Request with { ExpectedCscClosureProfileSha256 = Wrong(good.Request.ExpectedCscClosureProfileSha256) } });
    Reject("authority-claim mutation in status fields", Create(temp, "wrong-status", wrongStatus: true));
    Reject("index parent pin bound to raw capture, not Core V2", Create(temp, "stale-parent", wrongOutputParent: true));
    Reject("primary command node mismatch", Create(temp, "wrong-node", wrongNode: true));
    Reject("primary argv digest mismatch", Create(temp, "wrong-argv", wrongArgv: true));
    Reject("missing refout role", Create(temp, "missing-refout", omitRefout: true));
    Reject("missing PE role", Create(temp, "missing-pe", omitPe: true));
    Reject("missing PDB role", Create(temp, "missing-pdb", omitPdb: true));
    Reject("PE portable PDB identity mismatch", Create(temp, "pdb-identity-mismatch", mismatchedPdb: true));
    Reject("PE refout assembly identity mismatch", Create(temp, "refout-identity-mismatch", mismatchedRefout: true));
    Reject("duplicate PE role", Create(temp, "duplicate-role", duplicatePe: true));
    Reject("unexpected role", Create(temp, "extra-role", extraRole: true));
    Reject("unsorted rows", Create(temp, "unsorted", reverseRows: true));
    Reject("unsafe output path", Create(temp, "unsafe", unsafePath: true));

    Fixture altered = Create(temp, "altered-output");
    File.WriteAllBytes(Path.Combine(altered.Workspace, "outputs/a.dll"), [0xCC, 0xDD]);
    Reject("altered output bytes", altered);
    Fixture alteredChunk = Create(temp, "altered-chunk");
    File.AppendAllText(Path.Combine(alteredChunk.Workspace, "v4/output-chunk.jsonl"), " ", Encoding.UTF8);
    Reject("altered chunk bytes", alteredChunk);
    Fixture alteredBase = Create(temp, "altered-base");
    File.WriteAllText(Path.Combine(alteredBase.Workspace, "base/Fixture.cs"), "altered");
    Reject("base closure drift", alteredBase);
    Fixture staleWitness = Create(temp, "stale-witness");
    Reject("malformed witness", staleWitness with { Request = staleWitness.Request with { TaskOutputWitnessBytes = Encoding.UTF8.GetBytes("{}") } });
    Fixture witnessRole = WithWitnessRows(staleWitness, rows => rows[0]!["Role"] = "compiler-pdb");
    Reject("witness role mismatch with recomputed witness and index pins", witnessRole);
    Fixture witnessPath = WithWitnessRows(staleWitness, rows => rows[0]!["Path"] = "outputs/other.dll");
    Reject("witness path mismatch with recomputed witness and index pins", witnessPath);
    Fixture witnessHash = WithWitnessRows(staleWitness, rows => rows[0]!["Sha256"] = Wrong((string)rows[0]!["Sha256"]!));
    Reject("witness output hash mismatch with recomputed witness and index pins", witnessHash);
    Fixture witnessLength = WithWitnessRows(staleWitness, rows => rows[0]!["Bytes"] = (long)rows[0]!["Bytes"]! + 1);
    Reject("witness output length mismatch with recomputed witness and index pins", witnessLength);
    Fixture witnessOrder = WithWitnessRows(staleWitness, rows =>
    {
        JsonNode first = rows[0]!.DeepClone();
        rows[0] = rows[1]!.DeepClone();
        rows[1] = first;
    });
    Reject("witness row order mismatch with recomputed witness and index pins", witnessOrder);

    Console.WriteLine($"BRIDGE V4 OUTPUT IMPORT PASS checks={checks} admission=NotAdmitted");
    return 0;
}
finally { Directory.Delete(temp, recursive: true); }

BridgeV4OutputIndexResult Import(Fixture f) => BridgeSegmentIndexImporterV4.Import(f.Request);
void Reject(string label, Fixture f) => Must(Import(f).State == BridgeImportState.Rejected, "rejects " + label);
bool RejectsManifest(OutputManifestFixture f, string? manifestSha, string baseIndex, string baseClosure)
{
    try
    {
        BridgeV4OutputManifestV1.Parse(f.Bytes, manifestSha ?? Lower(Sha(f.Bytes)), baseIndex,
            baseClosure, f.Profile);
        return false;
    }
    catch (InvalidDataException) { return true; }
}
ProducerRun InvokeOutputProducer(Fixture fixture, CompilerOutputs compilerOutputs,
    string testRoot, bool staleManifestPin, bool wrongRawCapturePin = false,
    bool wrongOutputHash = false)
{
    string inputs = Path.Combine(testRoot, "capture-inputs-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(inputs);
    string baseIndexPath = Path.Combine(inputs, "base-index.json");
    byte[] baseIndex = fixture.Request.BaseV2IndexBytes.ToArray();
    File.WriteAllBytes(baseIndexPath, baseIndex);
    CscClosureProfileV1.Profile profile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
        fixture.Request.CscClosureProfileBytes.Span) ?? throw new InvalidOperationException("Missing producer fixture profile.");
    CscClosureProfileV1.Command primary = profile.Commands.Single(x => x.ProjectRole == "primary");
    string[] argv = [primary.Argv[0].Token, "/out:outputs/a.dll", "/pdb:outputs/b.pdb", "/refout:outputs/c.dll"];
    CscClosureProfileV1.CommandToken[] tokens = argv.Select((token, ordinal) => ordinal == 0
        ? new CscClosureProfileV1.CommandToken(ordinal, token, "source", 0)
        : new CscClosureProfileV1.CommandToken(ordinal, token, "other", null)).ToArray();
    string argvSha = Lower(Sha(JsonSerializer.SerializeToUtf8Bytes(argv,
        new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })));
    profile = profile with { Commands = [primary with { Argv = tokens, ArgvSha256 = argvSha }] };
    byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(profile);
    string profilePath = Path.Combine(inputs, "csc-profile.json");
    File.WriteAllBytes(profilePath, profileBytes);
    byte[] pe = compilerOutputs.Pe, pdb = compilerOutputs.Pdb, refout = compilerOutputs.Refout;
    object[] outputs =
    [
        new { role = "compiler-pe", logicalPath = "outputs/a.dll", sourcePath = Path.Combine(fixture.Workspace, "outputs", "a.dll"), sha256 = Lower(Sha(pe)), bytes = (long)pe.Length },
        new { role = "compiler-pdb", logicalPath = "outputs/b.pdb", sourcePath = Path.Combine(fixture.Workspace, "outputs", "b.pdb"), sha256 = Lower(Sha(pdb)), bytes = (long)pdb.Length },
        new { role = "compiler-refout", logicalPath = "outputs/c.dll", sourcePath = Path.Combine(fixture.Workspace, "outputs", "c.dll"), sha256 = Lower(Sha(refout)), bytes = (long)refout.Length }
    ];
    byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = BridgeV4OutputManifestV1.Schema,
        disposition = "unqualified-software-output-observation",
        baseIndexSha256 = fixture.Request.ExpectedCaptureIndexSha256.ToLowerInvariant(),
        baseClosureSha256 = fixture.Request.ExpectedCaptureRootSha256.ToLowerInvariant(),
        primaryNodeId = primary.NodeId,
        primaryArgvSha256 = argvSha,
        taskCrosswalkSha256 = new string('6', 64),
        directBuildComparisonSha256 = new string('7', 64),
        resourceOutputStatus = "NotPresent",
        outputs
    });
    if (wrongOutputHash)
    {
        JsonObject altered = JsonNode.Parse(manifest)!.AsObject();
        altered["outputs"]![0]!["sha256"] = new string('0', 64);
        manifest = JsonSerializer.SerializeToUtf8Bytes(altered);
    }
    string manifestPath = Path.Combine(inputs, "output-manifest.json");
    File.WriteAllBytes(manifestPath, manifest);
    string stem = "cw-v4-command-" + Guid.NewGuid().ToString("N");
    string outWorkspace = Path.Combine(Path.GetTempPath(), stem);
    string outIndex = Path.Combine(Path.GetTempPath(), stem + ".index.json");
    string outWitness = Path.Combine(Path.GetTempPath(), stem + ".witness.json");
    string[] args =
    [
        "bridge", "capture-csc-outputs",
        "--base-workspace", fixture.Workspace,
        "--base-index", baseIndexPath,
        "--base-index-sha256", fixture.Request.ExpectedBaseV2IndexSha256,
        "--base-closure-sha256", fixture.Request.ExpectedBaseV2ClosureSha256,
        "--csc-profile", profilePath,
        "--csc-profile-sha256", Lower(Sha(profileBytes)),
        "--capture-root-sha256", fixture.Request.ExpectedCaptureRootSha256,
        "--capture-index-sha256", wrongRawCapturePin
            ? Wrong(fixture.Request.ExpectedCaptureIndexSha256) : fixture.Request.ExpectedCaptureIndexSha256,
        "--manifest", manifestPath,
        "--manifest-sha256", staleManifestPin ? Wrong(Lower(Sha(manifest))) : Lower(Sha(manifest)),
        "--output-workspace", outWorkspace,
        "--output-index", outIndex,
        "--output-witness", outWitness
    ];
    TextWriter priorOut = Console.Out, priorError = Console.Error;
    using var capturedOut = new StringWriter();
    using var capturedError = new StringWriter();
    int exit;
    try
    {
        Console.SetOut(capturedOut);
        Console.SetError(capturedError);
        exit = BridgeOutputCaptureCommand.Run(args);
    }
    finally { Console.SetOut(priorOut); Console.SetError(priorError); }
    JsonDocument? receipt = null;
    if (exit == 0) receipt = JsonDocument.Parse(capturedOut.ToString());
    return new(inputs, outWorkspace, outIndex, outWitness, exit, receipt, capturedError.ToString());
}
static void CleanupProducerRun(ProducerRun run)
{
    if (Directory.Exists(run.OutputWorkspace)) Directory.Delete(run.OutputWorkspace, recursive: true);
    foreach (string file in new[] { run.OutputIndex, run.OutputWitness })
        if (File.Exists(file)) File.Delete(file);
    if (Directory.Exists(run.InputDirectory)) Directory.Delete(run.InputDirectory, recursive: true);
    run.Receipt?.Dispose();
}
static byte[] ChangeManifest(byte[] bytes, Action<JsonObject> change)
{
    JsonObject root = JsonNode.Parse(bytes)!.AsObject();
    change(root);
    return JsonSerializer.SerializeToUtf8Bytes(root);
}
static OutputManifestFixture CreateOutputManifestFixture(string parent)
{
    string cwd = Path.Combine(parent, "manifest-primary");
    Directory.CreateDirectory(cwd);
    string baseIndex = new('A', 64), baseClosure = new('B', 64);
    string captureRoot = new('C', 64), captureIndex = new('D', 64);
    string[] argv = ["/out:bin/Fixture.dll", "/refout:bin/ref/Fixture.dll", "/pdb:bin/Fixture.pdb"];
    CscClosureProfileV1.CommandToken[] tokens = argv.Select((token, ordinal) =>
        new CscClosureProfileV1.CommandToken(ordinal, token, "option", null)).ToArray();
    string argvSha = Lower(Sha(JsonSerializer.SerializeToUtf8Bytes(argv,
        new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })));
    CscClosureProfileV1.Profile profile = new(CscClosureProfileV1.Schema, "candidate-only",
        captureRoot, captureIndex, baseIndex.ToLowerInvariant(), baseClosure.ToLowerInvariant(),
        [new("Fixture.PrimaryCsc", "primary", cwd, null, argvSha, tokens)], [], [], [],
        new("NotEstablished", "NotEstablished", "NotAdmitted"));
    object[] outputs =
    [
        new { role = "compiler-pe", logicalPath = "bin/Fixture.dll", sourcePath = Path.Combine(cwd, "bin", "Fixture.dll"), sha256 = new string('1', 64), bytes = 1L },
        new { role = "compiler-pdb", logicalPath = "bin/Fixture.pdb", sourcePath = Path.Combine(cwd, "bin", "Fixture.pdb"), sha256 = new string('2', 64), bytes = 1L },
        new { role = "compiler-refout", logicalPath = "bin/ref/Fixture.dll", sourcePath = Path.Combine(cwd, "bin", "ref", "Fixture.dll"), sha256 = new string('3', 64), bytes = 1L }
    ];
    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = BridgeV4OutputManifestV1.Schema,
        disposition = "unqualified-software-output-observation",
        baseIndexSha256 = captureIndex,
        baseClosureSha256 = captureRoot,
        primaryNodeId = "Fixture.PrimaryCsc",
        primaryArgvSha256 = argvSha,
        taskCrosswalkSha256 = new string('4', 64),
        directBuildComparisonSha256 = new string('5', 64),
        resourceOutputStatus = "NotPresent",
        outputs
    });
    return new(bytes, captureIndex, captureRoot, profile);
}
static Fixture WithWitnessRows(Fixture fixture, Action<JsonArray> mutate)
{
    JsonObject witness = JsonNode.Parse(fixture.Request.TaskOutputWitnessBytes.Span)!.AsObject();
    mutate(witness["Outputs"]!.AsArray());
    byte[] witnessBytes = JsonSerializer.SerializeToUtf8Bytes(witness);

    JsonObject index = JsonNode.Parse(fixture.Request.OutputIndexBytes.Span)!.AsObject();
    index["TaskOutputWitnessSha256"] = Sha(witnessBytes);
    byte[] indexBytes = JsonSerializer.SerializeToUtf8Bytes(index);
    BridgeV4OutputIndexRequest request = fixture.Request with
    {
        OutputIndexBytes = indexBytes,
        ExpectedOutputIndexSha256 = Sha(indexBytes),
        TaskOutputWitnessBytes = witnessBytes,
        ExpectedTaskOutputWitnessSha256 = Sha(witnessBytes)
    };
    return fixture with { Request = request };
}
void Must(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL " + label);
    checks++;
    Console.WriteLine("PASS " + label);
}

Fixture Create(string parent, string name, bool omitRefout = false, bool omitPe = false,
    bool omitPdb = false, bool duplicatePe = false,
    bool extraRole = false, bool reverseRows = false, bool unsafePath = false,
    bool wrongOutputParent = false, bool wrongNode = false, bool wrongArgv = false, bool resource = false,
    bool wrongStatus = false, bool mismatchedPdb = false, bool mismatchedRefout = false, bool unicodeOrdinalPaths = false)
{
    string workspace = Path.Combine(parent, name);
    Directory.CreateDirectory(workspace);
    const string rawIndex = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    const string rawRoot = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB";
    const string node = "Fixture.PrimaryCsc";
    byte[] source = Encoding.UTF8.GetBytes("public static class Fixture { public static int Add() => 1; }");
    string sourcePath = Path.Combine(workspace, "base/Fixture.cs");
    Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
    File.WriteAllBytes(sourcePath, source);
    byte[] baseChunk = Jsonl([new { Path = "base/Fixture.cs", Role = "source", Sha256 = Sha(source), Bytes = (long)source.Length }]);
    string baseChunkPath = Path.Combine(workspace, "base/base-chunk.jsonl");
    File.WriteAllBytes(baseChunkPath, baseChunk);
    string coreClosure = Sha(baseChunk);
    byte[] baseIndex = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV2.Schema,
        Roots = new[] { new { TypeName = "Fixture", MethodName = "Add", MetadataToken = (int?)null,
            TypeArguments = Array.Empty<string>(), MethodArguments = Array.Empty<string>() } },
        Chunks = new[] { new { Path = "base/base-chunk.jsonl", Sha256 = Sha(baseChunk), Bytes = baseChunk.Length, Rows = 1 } },
        ClosureSha256 = coreClosure
    });
    string coreIndexSha = Sha(baseIndex);

    CscClosureProfileV1.CommandToken[] tokens = [new(0, sourcePath, "source", 0)];
    string argvSha = Sha(JsonSerializer.SerializeToUtf8Bytes(tokens.Select(t => t.Token).ToArray(),
        new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    CscClosureProfileV1.Command command = new(wrongNode ? "Fixture.Other" : node, "primary", workspace, null,
        wrongArgv ? Wrong(argvSha) : argvSha, tokens);
    CscClosureProfileV1.FileEntry file = new(0, node, "csc-source", "source", "Fixture.cs", sourcePath,
        "base/Fixture.cs", "source", source.Length, Sha(source));
    CscClosureProfileV1.Profile closure = new(CscClosureProfileV1.Schema, "candidate-only", rawRoot,
        rawIndex, Lower(coreIndexSha), Lower(coreClosure), [command], [file], [],
        [new(node, Sha([1]), Sha([2]), null)], new("NotEstablished", "NotEstablished", "NotAdmitted"));
    byte[] cscProfile = JsonSerializer.SerializeToUtf8Bytes(closure);

    var fileRows = new List<(string Path, string Role, byte[] Bytes)>();
    if (!omitPe) fileRows.Add(("outputs/a.dll", "compiler-pe", primaryCompilerOutputs.Pe));
    if (!omitPdb) fileRows.Add(("outputs/b.pdb", "compiler-pdb",
        mismatchedPdb ? alternateCompilerOutputs.Pdb : primaryCompilerOutputs.Pdb));
    if (!omitRefout) fileRows.Add(("outputs/c.dll", "compiler-refout",
        mismatchedRefout ? alternateCompilerOutputs.Refout : primaryCompilerOutputs.Refout));
    if (resource) fileRows.Add(("outputs/resource.res", "win32-resource-output", [0, 0, 0, 1]));
    if (unicodeOrdinalPaths)
    {
        fileRows[0] = ("outputs/\uE000.dll", fileRows[0].Role, fileRows[0].Bytes);
        fileRows[1] = ("outputs/\U00010000.pdb", fileRows[1].Role, fileRows[1].Bytes);
    }
    if (duplicatePe) fileRows.Add(("outputs/z.dll", "compiler-pe", [0x4D, 0x5A, 3]));
    if (extraRole) fileRows.Add(("outputs/z.res", "unexpected-role", [1]));
    if (unsafePath) fileRows.Add(("../escape.dll", "compiler-refout", [1]));
    fileRows = reverseRows ? fileRows.OrderByDescending(x => x.Path, StringComparer.Ordinal).ToList() :
        fileRows.OrderBy(x => x.Path, StringComparer.Ordinal).ToList();

    var rows = new List<object>();
    foreach ((string path, string role, byte[] bytes) in fileRows)
    {
        if (!path.StartsWith("../", StringComparison.Ordinal))
        {
            string physical = Path.Combine(workspace, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(physical)!);
            File.WriteAllBytes(physical, bytes);
        }
        rows.Add(new { Path = path, Role = role, Sha256 = Sha(bytes), Bytes = (long)bytes.Length });
    }
    byte[] outputChunk = Jsonl(rows);
    string chunkPath = "v4/output-chunk.jsonl";
    string outputChunkFile = Path.Combine(workspace, chunkPath.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(outputChunkFile)!);
    File.WriteAllBytes(outputChunkFile, outputChunk);
    string outputClosure = Sha(outputChunk);
    string outputNode = wrongNode ? node : command.NodeId;
    string outputArgv = wrongArgv ? argvSha : command.ArgvSha256;
    byte[] witness = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV4.TaskOutputWitnessSchema,
        BaseIndexSha256 = rawIndex, BaseClosureSha256 = rawRoot,
        PrimaryNodeId = outputNode, PrimaryArgvSha256 = outputArgv,
        ResourceOutputStatus = resource ? "CapturedTaskOutput" : "NotPresent", TaskCrosswalkSha256 = Sha([4]),
        DirectBuildComparisonSha256 = Sha([5]),
        Outputs = fileRows.Select(x => new { Role = x.Role, Path = x.Path, Sha256 = Sha(x.Bytes), Bytes = (long)x.Bytes.Length }).ToArray(),
        Disposition = "unqualified-software-output-observation", TaskExecution = "NotEstablished",
        ResponseConsumption = "NotEstablished", Provenance = "NotEstablished", Admission = wrongStatus ? "Admitted" : "NotAdmitted"
    });
    byte[] outputIndex = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV4.Schema,
        BaseIndexSha256 = wrongOutputParent ? coreIndexSha : rawIndex,
        BaseClosureSha256 = wrongOutputParent ? coreClosure : rawRoot,
        TaskOutputWitnessSha256 = Sha(witness), PrimaryNodeId = outputNode,
        PrimaryArgvSha256 = outputArgv, ResourceOutputStatus = resource ? "CapturedTaskOutput" : "NotPresent",
        TaskCrosswalkSha256 = Sha([4]), DirectBuildComparisonSha256 = Sha([5]),
        Chunks = new[] { new { Path = chunkPath, Sha256 = Sha(outputChunk), Bytes = outputChunk.Length, Rows = rows.Count } },
        ClosureSha256 = outputClosure, Disposition = "unqualified-software-output-observation",
        TaskExecution = "NotEstablished", ResponseConsumption = "NotEstablished",
        Provenance = "NotEstablished", Admission = wrongStatus ? "Admitted" : "NotAdmitted"
    });
    var request = new BridgeV4OutputIndexRequest(baseIndex, coreClosure, coreIndexSha, rawRoot, rawIndex,
        cscProfile, Sha(cscProfile), workspace, outputIndex, outputClosure, Sha(outputIndex), witness, Sha(witness));
    return new(workspace, request);
}

static byte[] Jsonl(IEnumerable<object> rows)
{
    using var stream = new MemoryStream();
    foreach (object row in rows) { stream.Write(JsonSerializer.SerializeToUtf8Bytes(row)); stream.WriteByte((byte)'\n'); }
    return stream.ToArray();
}
static CompilerOutputs CompileCompilerOutputs(string assemblyName, string source)
{
    string[] frameworkPaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) ??
        throw new InvalidOperationException("Runtime reference inventory is unavailable.");
    MetadataReference[] references = frameworkPaths.Select(path => MetadataReference.CreateFromFile(path)).ToArray();
    SyntaxTree tree = CSharpSyntaxTree.ParseText(
        Microsoft.CodeAnalysis.Text.SourceText.From(source, Encoding.UTF8), path: "Fixture.cs");
    CSharpCompilation compilation = CSharpCompilation.Create(assemblyName, [tree], references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release).WithDeterministic(true));
    using var pe = new MemoryStream();
    using var pdb = new MemoryStream();
    EmitResult primary = compilation.Emit(pe, pdb,
        options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
    if (!primary.Success)
        throw new InvalidOperationException("PE/PDB test fixture failed: " +
            string.Join("; ", primary.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error)));
    using var refout = new MemoryStream();
    EmitResult reference = compilation.Emit(refout, options: new EmitOptions(metadataOnly: true));
    if (!reference.Success)
        throw new InvalidOperationException("Refout test fixture failed: " +
            string.Join("; ", reference.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error)));
    return new(pe.ToArray(), pdb.ToArray(), refout.ToArray());
}
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
static string Lower(string value) => value.ToLowerInvariant();
static string Wrong(string value) => (value[0] == '0' ? "1" : "0") + value[1..];
sealed record CompilerOutputs(byte[] Pe, byte[] Pdb, byte[] Refout);
sealed record Fixture(string Workspace, BridgeV4OutputIndexRequest Request);
sealed record OutputManifestFixture(byte[] Bytes, string BaseIndexSha, string BaseClosureSha,
    CscClosureProfileV1.Profile Profile);
sealed record ProducerRun(string InputDirectory, string OutputWorkspace, string OutputIndex,
    string OutputWitness, int ExitCode, JsonDocument? Receipt, string Error);
