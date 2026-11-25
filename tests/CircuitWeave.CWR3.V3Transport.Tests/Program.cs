using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn.Bridge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

static void Must(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("V3 CLI transport fixture: " + label);
    Console.WriteLine("PASS " + label);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static string Wrong(string sha) => (sha[0] == '0' ? "1" : "0") + sha[1..];
static void WriteFile(string root, string relative, byte[] bytes)
{
    string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path, bytes);
}
static byte[] Jsonl(IEnumerable<object> rows)
{
    using var stream = new MemoryStream();
    foreach (object row in rows)
    {
        stream.Write(JsonSerializer.SerializeToUtf8Bytes(row));
        stream.WriteByte((byte)'\n');
    }
    return stream.ToArray();
}
static (int ExitCode, string Stdout, string Stderr) RunCli(string[] args)
{
    TextWriter stdout = Console.Out, stderr = Console.Error;
    using var outCapture = new StringWriter();
    using var errCapture = new StringWriter();
    Console.SetOut(outCapture);
    Console.SetError(errCapture);
    try
    {
        int exit = QualifiedBridgeCandidatePipeline.RunAsync(args).GetAwaiter().GetResult();
        return (exit, outCapture.ToString(), errCapture.ToString());
    }
    finally
    {
        Console.SetOut(stdout);
        Console.SetError(stderr);
    }
}

string root = Path.Combine(Path.GetTempPath(), "cw-cwr3-v3-transport-" + Guid.NewGuid().ToString("N"));
string workspace = Path.Combine(root, "workspace");
string sessions = Path.Combine(root, "sessions-must-not-exist");
Directory.CreateDirectory(workspace);
try
{
    Package package = CreatePackage(workspace);
    string[] cliArgs = BuildCliArgs(root, workspace, sessions, package);

    (int exit, string stdout, string stderr) = RunCli(cliArgs);
    Must(exit == 2, "valid synthetic V3 transport stops with non-success exit before CWR3");
    Must(stdout.Length > 0, "valid V3 fixture reaches the CandidateOnly report: " + stderr.Trim());
    using (JsonDocument audit = JsonDocument.Parse(stdout))
    {
        JsonElement result = audit.RootElement;
        Must(result.GetProperty("schema").GetString() == "circuitweave.cwr3-v3-output-transport-audit/v1" &&
            result.GetProperty("status").GetString() == "CandidateOnly" &&
            result.GetProperty("cwr3Composition").GetString() == "NotRun",
            "complete V3 pins and generated PDB order yield transport-only CandidateOnly report");
        Must(result.GetProperty("independentReplay").GetString() == "NotRun" &&
            result.GetProperty("execution").GetString() == "NotEstablished" &&
            result.GetProperty("provenance").GetString() == "NotEstablished" &&
            result.GetProperty("taskWitness").GetString() == "NotEstablished" &&
            result.GetProperty("admission").GetString() == "NotAdmitted",
            "no authority or independent replay is claimed");
    }
    Must(stderr.Contains("refused before CWR3 composition", StringComparison.Ordinal),
        "explicit unsupported replay-profile diagnostic is emitted");
    Must(!Directory.Exists(sessions) && !Directory.EnumerateFiles(workspace, "stage-*.json", SearchOption.AllDirectories).Any(),
        "no session or stage receipt was published");

    string[] changedWitnessPin = (string[])cliArgs.Clone();
    int witnessPinIndex = Array.IndexOf(changedWitnessPin, "--bridge-v3-task-output-witness-sha256");
    Must(witnessPinIndex >= 0, "task witness pin option exists");
    changedWitnessPin[witnessPinIndex + 1] = Wrong(package.TaskWitnessSha256);
    (int badPinExit, string badPinOut, string badPinError) = RunCli(changedWitnessPin);
    Must(badPinExit == 2 && badPinOut.Length == 0 &&
        badPinError.Contains("external pinned input SHA mismatch", StringComparison.Ordinal),
        "changed structural-witness pin fails closed before the transport report");
    Must(!Directory.Exists(sessions) && !Directory.EnumerateFiles(workspace, "stage-*.json", SearchOption.AllDirectories).Any(),
        "wrong witness pin also publishes no session or stage receipt");

    Console.WriteLine("CWR3 V3 TRANSPORT CLI PASS checks=9 status=CandidateOnly composition=NotRun admission=NotAdmitted");
    return 0;
}
finally
{
    Directory.Delete(root, recursive: true);
}

static Package CreatePackage(string workspace)
{
    const string nodeId = "Fixture.PrimaryCsc";
    const string sourcePath = "src/Main.cs";
    const string generatedPath = "generated/FixtureGenerator/Generated.g.cs";
    const string referencePath = "ref/System.Private.CoreLib.dll";
    const string pePath = "compiler/output.pe";
    const string pdbPath = "compiler/output.pdb";
    const string refoutPath = "outputs/refout.dll";
    const string sourceText = "namespace Fixture; public static class Entry { public static int Add(int x) => Generated.Value + x; }";
    const string generatedText = "namespace Fixture; internal static class Generated { internal const int Value = 7; }";
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    byte[] generatedBytes = Encoding.UTF8.GetBytes(generatedText);
    byte[] referenceBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
    string sourceObservedPath = Path.GetFullPath(Path.Combine(workspace, sourcePath));
    string generatedObservedPath = Path.GetFullPath(Path.Combine(workspace, generatedPath));
    SyntaxTree[] syntaxTrees =
    [
        CSharpSyntaxTree.ParseText(sourceText, new CSharpParseOptions(LanguageVersion.Preview), sourceObservedPath, Encoding.UTF8),
        CSharpSyntaxTree.ParseText(generatedText, new CSharpParseOptions(LanguageVersion.Preview), generatedObservedPath, Encoding.UTF8)
    ];
    CSharpCompilation compilation = CSharpCompilation.Create("Fixture.GeneratedAssembly", syntaxTrees,
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release, deterministic: true));
    using var peStream = new MemoryStream();
    using var pdbStream = new MemoryStream();
    EmitResult emit = compilation.Emit(peStream, pdbStream,
        options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
    if (!emit.Success)
        throw new InvalidOperationException("Synthetic compiler PE/PDB emission failed: " +
            string.Join("; ", emit.Diagnostics.Select(x => x.ToString())));
    byte[] peBytes = peStream.ToArray();
    byte[] pdbBytes = pdbStream.ToArray();
    using var refoutStream = new MemoryStream();
    EmitResult refEmit = compilation.Emit(refoutStream,
        options: new EmitOptions(metadataOnly: true, includePrivateMembers: false));
    if (!refEmit.Success)
        throw new InvalidOperationException("Synthetic compiler refout emission failed: " +
            string.Join("; ", refEmit.Diagnostics.Select(x => x.ToString())));
    byte[] refoutBytes = refoutStream.ToArray();

    var sourceRow = (Path: sourcePath, Role: "source", Bytes: sourceBytes, ObservedPath: sourceObservedPath, Kind: "csc-source");
    var generatedRow = (Path: generatedPath, Role: "generated-source", Bytes: generatedBytes, ObservedPath: generatedObservedPath, Kind: "generator-source");
    var referenceRow = (Path: referencePath, Role: "metadata-only", Bytes: referenceBytes,
        ObservedPath: Path.GetFullPath(Path.Combine(workspace, referencePath)), Kind: "reference");
    var peRow = (Path: pePath, Role: "compiler-pe", Bytes: peBytes,
        ObservedPath: Path.GetFullPath(Path.Combine(workspace, pePath)), Kind: "compiler-pe");
    var pdbRow = (Path: pdbPath, Role: "compiler-pdb", Bytes: pdbBytes,
        ObservedPath: Path.GetFullPath(Path.Combine(workspace, pdbPath)), Kind: "compiler-pdb");
    var files = new[] { sourceRow, generatedRow, referenceRow, peRow, pdbRow }
        .OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    foreach (var file in files) WriteFile(workspace, file.Path, file.Bytes);

    byte[] baseChunk = Jsonl(files.Select(x => (object)new
    {
        Path = x.Path, Role = x.Role, Sha256 = Sha(x.Bytes).ToUpperInvariant(), Bytes = (long)x.Bytes.Length
    }));
    WriteFile(workspace, "chunks/base-inputs.jsonl", baseChunk);
    byte[] baseIndex = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV2.Schema,
        Roots = new[] { new { TypeName = "Fixture.Entry", MethodName = "Add", MetadataToken = (int?)0x06000001,
            TypeArguments = Array.Empty<string>(), MethodArguments = Array.Empty<string>() } },
        Chunks = new[] { new { Path = "chunks/base-inputs.jsonl", Sha256 = Sha(baseChunk).ToUpperInvariant(), Bytes = baseChunk.Length, Rows = files.Length } },
        ClosureSha256 = Sha(baseChunk).ToUpperInvariant()
    });
    string baseIndexSha = Sha(baseIndex), baseClosureSha = Sha(baseChunk);

    int sourceOrdinal = Array.FindIndex(files, x => x.Role == "source");
    int generatedOrdinal = Array.FindIndex(files, x => x.Role == "generated-source");
    int referenceOrdinal = Array.FindIndex(files, x => x.Role == "metadata-only");
    int peOrdinal = Array.FindIndex(files, x => x.Role == "compiler-pe");
    int pdbOrdinal = Array.FindIndex(files, x => x.Role == "compiler-pdb");
    string[] argv = ["/target:library", "/deterministic+", "/reference:" + referenceRow.ObservedPath, sourceRow.ObservedPath];
    string argvSha = Sha(JsonSerializer.SerializeToUtf8Bytes(argv,
        new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    string rawCaptureRootSha = Sha(Encoding.UTF8.GetBytes("synthetic raw closure"));
    string rawCaptureIndexSha = Sha(Encoding.UTF8.GetBytes("synthetic raw index"));
    CscClosureProfileV1.FileEntry[] closureFiles = files.Select((x, ordinal) => new CscClosureProfileV1.FileEntry(
        ordinal, nodeId, x.Kind, x.Role, x.Path, x.ObservedPath, x.Path,
        x.Role switch { "compiler-pe" => "pe-output", "compiler-pdb" => "pdb-output", _ => x.Role },
        x.Bytes.LongLength, Sha(x.Bytes))).ToArray();
    CscClosureProfileV1.CommandToken[] argvTokens =
    [
        new(0, argv[0], "option", null), new(1, argv[1], "option", null),
        new(2, argv[2], "reference", referenceOrdinal), new(3, argv[3], "source", sourceOrdinal)
    ];
    byte[] closureProfile = JsonSerializer.SerializeToUtf8Bytes(new CscClosureProfileV1.Profile(
        CscClosureProfileV1.Schema, "candidate-only", rawCaptureRootSha,
        rawCaptureIndexSha, baseIndexSha, baseClosureSha,
        [new(nodeId, "primary", workspace, null, argvSha, argvTokens)], closureFiles,
        [new(nodeId, generatedOrdinal, generatedPath, generatedPath, generatedBytes.LongLength, Sha(generatedBytes))],
        [new(nodeId, Sha(File.ReadAllBytes(typeof(CSharpCompilation).Assembly.Location)),
            Sha(Encoding.UTF8.GetBytes("synthetic project")), null)],
        new("NotEstablished", "NotEstablished", "NotAdmitted")));
    string closureProfileSha = Sha(closureProfile);

    SourceText generatedSourceText = SourceText.From(generatedText, Encoding.UTF8);
    string sourceTextChecksum = Convert.ToHexString(generatedSourceText.GetChecksum().AsSpan());
    byte[] orderManifest = JsonSerializer.SerializeToUtf8Bytes(new CscGeneratedSourceOrderV1.Manifest(
        CscGeneratedSourceOrderV1.Schema, "candidate-only", "NotEstablished", "NotEstablished", "NotAdmitted",
        "6946ccab9d888f7dae0a4d8e18480f436138acd9", rawCaptureIndexSha,
        rawCaptureRootSha, baseIndexSha, baseClosureSha, closureProfileSha,
        Sha(pdbBytes), "Synthetic single generated document in a real portable PDB; order is independently re-read.",
        Sha(Encoding.UTF8.GetBytes("synthetic driver log")),
        [new(0, "FixtureGenerator", "Generated.g.cs", "FixtureGenerator/Generated.g.cs", Sha(generatedBytes), sourceTextChecksum,
            "Roslyn SourceText.GetChecksum output; observed digest width 20 bytes", generatedOrdinal, nodeId,
            generatedPath, generatedPath, generatedBytes.LongLength, Sha(generatedBytes), 0,
            generatedBytes.LongLength, true)]),
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    string orderSha = Sha(orderManifest);

    WriteFile(workspace, refoutPath, refoutBytes);
    byte[] outputChunk = Jsonl([new { Path = refoutPath, Role = "compiler-refout", Sha256 = Sha(refoutBytes).ToUpperInvariant(), Bytes = (long)refoutBytes.Length }]);
    WriteFile(workspace, "chunks/v3-output.jsonl", outputChunk);
    byte[] witnessBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV3.TaskOutputWitnessSchema,
        BaseIndexSha256 = baseIndexSha.ToUpperInvariant(),
        BaseClosureSha256 = baseClosureSha.ToUpperInvariant(),
        PrimaryNodeId = nodeId,
        PrimaryArgvSha256 = argvSha.ToUpperInvariant(),
        ResourceOutputStatus = "NotPresent",
        Outputs = new[]
        {
            new { Role = "compiler-pe", Path = pePath, Bytes = (long)peBytes.Length, Sha256 = Sha(peBytes).ToUpperInvariant() },
            new { Role = "compiler-pdb", Path = pdbPath, Bytes = (long)pdbBytes.Length, Sha256 = Sha(pdbBytes).ToUpperInvariant() },
            new { Role = "compiler-refout", Path = refoutPath, Bytes = (long)refoutBytes.Length, Sha256 = Sha(refoutBytes).ToUpperInvariant() }
        }
    });
    string witnessSha = Sha(witnessBytes);
    byte[] outputIndex = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV3.Schema,
        BaseIndexSha256 = baseIndexSha.ToUpperInvariant(),
        BaseClosureSha256 = baseClosureSha.ToUpperInvariant(),
        TaskOutputWitnessSha256 = witnessSha.ToUpperInvariant(),
        ResourceOutputStatus = "NotPresent",
        Chunks = new[] { new { Path = "chunks/v3-output.jsonl", Sha256 = Sha(outputChunk).ToUpperInvariant(), Bytes = outputChunk.Length, Rows = 1 } },
        ClosureSha256 = Sha(outputChunk).ToUpperInvariant()
    });
    string outputIndexSha = Sha(outputIndex), outputClosureSha = Sha(outputChunk);
    byte[] outputProfile = JsonSerializer.SerializeToUtf8Bytes(new CscCapturedGeneratedOutputProfileV3.Profile(
        CscCapturedGeneratedOutputProfileV3.Schema, "candidate-only", "NotEstablished", "NotEstablished",
        "NotAdmitted", "NotRun", closureProfileSha, baseIndexSha, baseClosureSha, orderSha,
        nodeId, argvSha, ["compiler-pe", "compiler-pdb", "compiler-refout"], "NotPresent",
        [new(0, sourceOrdinal, nodeId, sourcePath, sourcePath, sourceBytes.LongLength, Sha(sourceBytes))],
        [new(0, generatedOrdinal, nodeId, generatedPath, generatedPath, generatedBytes.LongLength, Sha(generatedBytes))],
        [new("compiler-pe", peOrdinal, nodeId, pePath, pePath, peBytes.LongLength, Sha(peBytes)),
         new("compiler-pdb", pdbOrdinal, nodeId, pdbPath, pdbPath, pdbBytes.LongLength, Sha(pdbBytes))],
        outputIndexSha.ToUpperInvariant(), outputClosureSha.ToUpperInvariant(), witnessSha.ToUpperInvariant(),
        [new("compiler-refout", refoutPath, refoutBytes.LongLength, Sha(refoutBytes))]));
    string outputProfileSha = Sha(outputProfile);

    return new Package(baseIndex, baseIndexSha, baseClosureSha, closureProfile, closureProfileSha,
        orderManifest, orderSha, outputIndex, outputIndexSha, outputClosureSha,
        witnessBytes, witnessSha, outputProfile, outputProfileSha, workspace,
        Sha(Encoding.UTF8.GetBytes("unused")));
}

static string[] BuildCliArgs(string root, string workspace, string sessions, Package p) =>
[
    "pipeline", "qualified-candidate",
    "--request", Path.Combine(root, "unused-request.json"), "--request-sha256", new string('0', 64),
    "--manifest", Path.Combine(root, "unused-manifest.json"), "--approved-manifest-sha256", new string('0', 64),
    "--lock", Path.Combine(root, "unused-lock.json"), "--lock-sha256", new string('0', 64),
    "--index", WritePinned(Path.Combine(root, "base-index.json"), p.BaseIndex),
    "--index-sha256", p.BaseIndexSha256, "--closure-sha256", p.BaseClosureSha256,
    "--bridge-workspace", workspace, "--assembly-name", "Synthetic.GeneratedAssembly",
    "--binding-id", "synthetic-binding", "--sessions-root", sessions,
    "--csc-closure-profile", WritePinned(Path.Combine(root, "csc-closure-profile.json"), p.ClosureProfile),
    "--csc-closure-profile-sha256", p.ClosureProfileSha256,
    "--bridge-v3-output-index", WritePinned(Path.Combine(root, "v3-output-index.json"), p.OutputIndex),
    "--bridge-v3-output-index-sha256", p.OutputIndexSha256,
    "--bridge-v3-output-closure-sha256", p.OutputClosureSha256,
    "--bridge-v3-task-output-witness", WritePinned(Path.Combine(root, "task-output-witness.json"), p.TaskWitness),
    "--bridge-v3-task-output-witness-sha256", p.TaskWitnessSha256,
    "--csc-captured-generated-output-profile", WritePinned(Path.Combine(root, "csc-generated-output-v3.json"), p.OutputProfile),
    "--csc-captured-generated-output-profile-sha256", p.OutputProfileSha256,
    "--generated-source-order", WritePinned(Path.Combine(root, "generated-order.json"), p.GeneratedOrder),
    "--generated-source-order-sha256", p.GeneratedOrderSha256
];

static string WritePinned(string path, byte[] bytes)
{
    File.WriteAllBytes(path, bytes);
    return Path.GetFullPath(path);
}

sealed record Package(byte[] BaseIndex, string BaseIndexSha256, string BaseClosureSha256,
    byte[] ClosureProfile, string ClosureProfileSha256, byte[] GeneratedOrder,
    string GeneratedOrderSha256, byte[] OutputIndex, string OutputIndexSha256,
    string OutputClosureSha256, byte[] TaskWitness, string TaskWitnessSha256,
    byte[] OutputProfile, string OutputProfileSha256, string Workspace, string Dummy);
