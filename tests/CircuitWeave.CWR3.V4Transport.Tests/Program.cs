using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.RoslynSandbox;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

static void Must(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("V4 CLI transport fixture: " + label);
    Console.WriteLine("PASS " + label);
}

static void RefuseCandidate(Action action, string label)
{
    try { action(); }
    catch (InvalidDataException) { Must(true, label); return; }
    throw new InvalidOperationException("V4 CLI transport fixture: expected candidate resolver refusal: " + label);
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

string root = Path.Combine(Path.GetTempPath(), "cw-cwr3-v4-transport-" + Guid.NewGuid().ToString("N"));
string workspace = Path.Combine(root, "workspace");
string sessions = Path.Combine(root, "sessions-must-not-exist");
Directory.CreateDirectory(workspace);
try
{
    Package package = CreatePackage(workspace);
    string[] cliArgs = BuildCliArgs(root, workspace, sessions, package);

    (int exit, string stdout, string stderr) = RunCli(cliArgs);
    Must(exit == 2, "valid synthetic V4 transport stops with non-success exit before CWR3");
    Must(stdout.Length > 0, "valid V4 fixture reaches the CandidateOnly report: " + stderr.Trim());
    using (JsonDocument audit = JsonDocument.Parse(stdout))
    {
        JsonElement result = audit.RootElement;
        Must(result.GetProperty("schema").GetString() == "circuitweave.cwr3-v4-output-transport-audit/v1" &&
            result.GetProperty("status").GetString() == "CandidateOnly" &&
            result.GetProperty("cwr3Composition").GetString() == "NotRun",
            "complete V4 pins and generated PDB order yield transport-only CandidateOnly report");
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

    int omittedProfilePin = Array.IndexOf(cliArgs, "--csc-captured-compiler-output-profile-sha256");
    string[] partialV4 = cliArgs[..omittedProfilePin].Concat(cliArgs[(omittedProfilePin + 2)..]).ToArray();
    (int partialExit, string partialOut, string partialError) = RunCli(partialV4);
    Must(partialExit == 2 && partialOut.Length == 0 &&
        partialError.Contains("all output-index, output-closure, task-witness, V4-profile and generated-order pins are required together", StringComparison.Ordinal),
        "partial V4 pin group is rejected before importing or reporting");

    string[] changedIndexPin = (string[])cliArgs.Clone();
    int outputIndexPin = Array.IndexOf(changedIndexPin, "--bridge-v4-output-index-sha256");
    changedIndexPin[outputIndexPin + 1] = Wrong(package.OutputIndexSha256);
    (int badIndexExit, string badIndexOut, string badIndexError) = RunCli(changedIndexPin);
    Must(badIndexExit == 2 && badIndexOut.Length == 0 &&
        badIndexError.Contains("external pinned input SHA mismatch", StringComparison.Ordinal),
        "changed V4 output-index pin fails closed before the transport report");

    string[] changedWitnessPin = (string[])cliArgs.Clone();
    int witnessPinIndex = Array.IndexOf(changedWitnessPin, "--bridge-v4-task-output-witness-sha256");
    Must(witnessPinIndex >= 0, "task witness pin option exists");
    changedWitnessPin[witnessPinIndex + 1] = Wrong(package.TaskWitnessSha256);
    (int badPinExit, string badPinOut, string badPinError) = RunCli(changedWitnessPin);
    Must(badPinExit == 2 && badPinOut.Length == 0 &&
        badPinError.Contains("external pinned input SHA mismatch", StringComparison.Ordinal),
        "changed structural-witness pin fails closed before the transport report");
    Must(!Directory.Exists(sessions) && !Directory.EnumerateFiles(workspace, "stage-*.json", SearchOption.AllDirectories).Any(),
        "wrong witness pin also publishes no session or stage receipt");

    string[] changedProfilePin = (string[])cliArgs.Clone();
    int outputProfilePin = Array.IndexOf(changedProfilePin, "--csc-captured-compiler-output-profile-sha256");
    changedProfilePin[outputProfilePin + 1] = Wrong(package.OutputProfileSha256);
    (int badProfileExit, string badProfileOut, string badProfileError) = RunCli(changedProfilePin);
    Must(badProfileExit == 2 && badProfileOut.Length == 0 &&
        badProfileError.Contains("external pinned input SHA mismatch", StringComparison.Ordinal),
        "changed V4 output-profile pin fails closed before the transport report");

    string[] changedGeneratedOrderPin = (string[])cliArgs.Clone();
    int generatedOrderPin = Array.IndexOf(changedGeneratedOrderPin, "--generated-source-order-sha256");
    changedGeneratedOrderPin[generatedOrderPin + 1] = Wrong(package.GeneratedOrderSha256);
    (int badOrderPinExit, string badOrderPinOut, string badOrderPinError) = RunCli(changedGeneratedOrderPin);
    Must(badOrderPinExit == 2 && badOrderPinOut.Length == 0 &&
        badOrderPinError.Contains("external pinned input SHA mismatch", StringComparison.Ordinal),
        "changed generated-source-order pin fails closed before the transport report");

    string orderPath = changedGeneratedOrderPin[Array.IndexOf(changedGeneratedOrderPin, "--generated-source-order") + 1];
    JsonObject alteredOrder = JsonNode.Parse(package.GeneratedOrder)!.AsObject();
    alteredOrder["rows"]!.AsArray()[0]!["driverOrdinal"] = 1;
    byte[] alteredOrderBytes = JsonSerializer.SerializeToUtf8Bytes(alteredOrder);
    File.WriteAllBytes(orderPath, alteredOrderBytes);
    changedGeneratedOrderPin[generatedOrderPin + 1] = Sha(alteredOrderBytes);
    (int badOrderExit, string badOrderOut, string badOrderError) = RunCli(changedGeneratedOrderPin);
    Must(badOrderExit == 2 && badOrderOut.Length == 0 &&
        badOrderError.Contains("Driver output order row is missing, duplicated or differs from its captured generated-source row", StringComparison.Ordinal),
        "altered generated-source ordinal is rejected even when its external pin is updated: " + badOrderError.Trim());
    File.WriteAllBytes(orderPath, package.GeneratedOrder);
    Must(!Directory.Exists(sessions) && !Directory.EnumerateFiles(workspace, "stage-*.json", SearchOption.AllDirectories).Any(),
        "altered V4 pins and ordering publish no session or stage receipt");

    bool realPinnedProbe = RunRealPinnedCurrentCoreProbe(root, Must, RunCli);

    Console.WriteLine($"CWR3 V4 TRANSPORT CLI PASS checks=15 synthetic plus realPinnedProbe={realPinnedProbe} status=CandidateOnly composition=NotRun admission=NotAdmitted");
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
    const string outputPePath = "compiler/output.pe";
    const string outputPdbPath = "compiler/output.pdb";
    const string refoutPath = "outputs/refout.dll";
    const string sourceText = "namespace Fixture; public static class Entry { public static int Add(int x) => Generated.Value + x; }";
    const string generatedText = "namespace Fixture; internal static class Generated { internal const int Value = 7; }";
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    byte[] generatedBytes = Encoding.UTF8.GetBytes(generatedText);
    byte[] referenceBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
    byte[] analyzerConfigBytes = Encoding.UTF8.GetBytes("is_global = true\nbuild_property.FixtureFeature = enabled\n");
    byte[] additionalBytes = Encoding.UTF8.GetBytes("fixture additional input\n");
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
    string analyzerConfigPath = "configs/.editorconfig";
    string analyzerConfigObservedPath = Path.GetFullPath(Path.Combine(workspace, analyzerConfigPath));
    var analyzerConfigRow = (Path: analyzerConfigPath, Role: "metadata-only", Bytes: analyzerConfigBytes,
        ObservedPath: analyzerConfigObservedPath, Kind: "analyzer-config");
    string additionalPath = "additional/fixture.txt";
    string additionalObservedPath = Path.GetFullPath(Path.Combine(workspace, additionalPath));
    var additionalRow = (Path: additionalPath, Role: "metadata-only", Bytes: additionalBytes,
        ObservedPath: additionalObservedPath, Kind: "additional-file");
    var files = new[] { sourceRow, generatedRow, referenceRow, analyzerConfigRow, additionalRow }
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
    int referenceOrdinal = Array.FindIndex(files, x => x.Kind == "reference");
    string[] argv = ["/target:library", "/deterministic+", "/reference:" + referenceRow.ObservedPath,
        "/analyzerconfig:" + analyzerConfigObservedPath, "/additionalfile:" + additionalObservedPath,
        sourceRow.ObservedPath];
    string argvSha = Sha(JsonSerializer.SerializeToUtf8Bytes(argv,
        new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    string rawCaptureRootSha = Sha(Encoding.UTF8.GetBytes("synthetic raw closure"));
    string rawCaptureIndexSha = Sha(Encoding.UTF8.GetBytes("synthetic raw index"));
    CscClosureProfileV1.FileEntry[] closureFiles = files.Select((x, ordinal) => new CscClosureProfileV1.FileEntry(
        ordinal, nodeId, x.Kind, x.Role, x.Path, x.ObservedPath, x.Path,
        x.Role switch { "compiler-pdb" => "pdb-output", _ => x.Role },
        x.Bytes.LongLength, Sha(x.Bytes))).ToArray();
    CscClosureProfileV1.CommandToken[] argvTokens =
    [
        new(0, argv[0], "option", null), new(1, argv[1], "option", null),
        new(2, argv[2], "reference", referenceOrdinal),
        new(3, argv[3], "analyzer-config", Array.FindIndex(files, x => x.Kind == "analyzer-config")),
        new(4, argv[4], "additional", Array.FindIndex(files, x => x.Kind == "additional-file")),
        new(5, argv[5], "source", sourceOrdinal)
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

    CscCandidateInputResolverV1.Result candidateInputs = CscCandidateInputResolverV1.Resolve(new(
        workspace, baseIndex, baseIndexSha, baseClosureSha, closureProfile,
        closureProfileSha, nodeId));
    Must(candidateInputs.Status == "CandidateOnly" &&
        candidateInputs.Inputs.Select(x => x.TokenKind).SequenceEqual(["reference", "analyzer-config", "additional", "source"]) &&
        candidateInputs.Inputs.Select(x => x.TokenOrdinal).SequenceEqual([2, 3, 4, 5]) &&
        candidateInputs.Inputs[0].Bytes.AsSpan().SequenceEqual(referenceBytes) &&
        candidateInputs.Inputs[1].Bytes.AsSpan().SequenceEqual(analyzerConfigBytes) &&
        candidateInputs.Inputs[2].Bytes.AsSpan().SequenceEqual(additionalBytes) &&
        candidateInputs.Inputs[3].Bytes.AsSpan().SequenceEqual(sourceBytes) &&
        candidateInputs.Inputs[1].OriginalVirtualPath == analyzerConfigObservedPath &&
        candidateInputs.Inputs[2].OriginalVirtualPath == additionalObservedPath,
        "candidate resolver freezes file bytes in selected primary argv order with token/row provenance");
    Must(candidateInputs.GeneratedWitnesses.Length == 1 &&
        candidateInputs.GeneratedWitnesses[0].Bytes.AsSpan().SequenceEqual(generatedBytes) &&
        candidateInputs.Inputs.All(x => x.CoreRole != "generated-source") &&
        candidateInputs.Execution == "NotEstablished" && candidateInputs.Admission == "NotAdmitted",
        "generated source bytes remain separate output witnesses and candidate is never admitted");
    CscGeneratorProfileCrosswalkV1.Result syntheticProfile = CscGeneratorProfileCrosswalkV1.Derive(candidateInputs);
    Must(syntheticProfile.Status == "RefusedIncompleteProfile" && syntheticProfile.Profile is null,
        "Csc profile crosswalk refuses when synthetic argv omits required compiler settings");
    RoslynSandboxBlob compilerProfileBlob = new("profile/csc.json", "{}"u8, Sha("{}"u8));
    var limits = new RoslynSandboxLimits(50_000, 100_000, 1L << 30, 64, 30_000, 16, 1L << 20, 4L << 20);
    RoslynGeneratorSandboxRequest mappedRequest = CscCandidateSandboxRequestFactoryV1.Create(candidateInputs,
        compilerProfileBlob, new("roslyn", Sha("roslyn"u8)), new("runtime", Sha("runtime"u8)),
        new("driver", Sha("driver"u8)), limits);
    Must(mappedRequest.Sources.Length == 1 && mappedRequest.References.Length == 1 &&
        mappedRequest.AdditionalFiles.Length == 1 && mappedRequest.AnalyzerConfigs.Length == 1 &&
        mappedRequest.AnalyzerConfigs[0].Bytes.AsSpan().SequenceEqual(analyzerConfigBytes) &&
        mappedRequest.AnalyzerConfigs[0].VirtualPath == analyzerConfigObservedPath &&
        mappedRequest.AdditionalFiles[0].VirtualPath == additionalObservedPath,
        "candidate resolver rows map into the v3 sandbox request with analyzer-config bytes and virtual paths preserved");
    RoslynGeneratorSandboxRequest mappedWithEmbedded = CscCandidateSandboxRequestFactoryV1.Create(
        candidateInputs with { Inputs = candidateInputs.Inputs.Add(candidateInputs.Inputs[^1] with
            { TokenKind = "embedded", SandboxRelativePath = "embedded/fixture.cs" }) },
        compilerProfileBlob, new("roslyn", Sha("roslyn"u8)), new("runtime", Sha("runtime"u8)),
        new("driver", Sha("driver"u8)), limits);
    Must(mappedWithEmbedded.EmbeddedFiles.Length == 1 &&
        mappedWithEmbedded.EmbeddedFiles[0].VirtualPath == candidateInputs.Inputs[^1].OriginalVirtualPath,
        "embedded Csc bytes and original path are preserved as a separate, non-GeneratorDriver payload");
    RefuseCandidate(() => CscCandidateInputResolverV1.Resolve(new(
        workspace, baseIndex, baseIndexSha, baseClosureSha, closureProfile,
        closureProfileSha, "unknown-primary-node")),
        "candidate resolver refuses an unknown primary command selection");
    RefuseCandidate(() => CscCandidateInputResolverV1.Resolve(new(
        workspace, baseIndex, baseIndexSha, baseClosureSha, closureProfile,
        Wrong(closureProfileSha), nodeId)),
        "candidate resolver refuses a stale external Csc profile pin");
    string sourceWorkspacePath = Path.Combine(workspace, sourceRow.Path.Replace('/', Path.DirectorySeparatorChar));
    byte[] alteredSourceBytes = sourceBytes.ToArray();
    alteredSourceBytes[0] ^= 0x01;
    WriteFile(workspace, sourceRow.Path, alteredSourceBytes);
    try
    {
        RefuseCandidate(() => CscCandidateInputResolverV1.Resolve(new(
            workspace, baseIndex, baseIndexSha, baseClosureSha, closureProfile,
            closureProfileSha, nodeId)),
            "candidate resolver refuses workspace source bytes altered after the pinned rows were captured");
    }
    finally
    {
        File.WriteAllBytes(sourceWorkspacePath, sourceBytes);
    }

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

    WriteFile(workspace, outputPePath, peBytes);
    WriteFile(workspace, outputPdbPath, pdbBytes);
    WriteFile(workspace, refoutPath, refoutBytes);
    var outputRows = new[]
    {
        (Path: outputPePath, Role: "compiler-pe", Bytes: peBytes),
        (Path: outputPdbPath, Role: "compiler-pdb", Bytes: pdbBytes),
        (Path: refoutPath, Role: "compiler-refout", Bytes: refoutBytes)
    }.OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    byte[] outputChunk = Jsonl(outputRows.Select(x => (object)new
    {
        Path = x.Path, Role = x.Role, Sha256 = Sha(x.Bytes).ToUpperInvariant(), Bytes = (long)x.Bytes.Length
    }));
    WriteFile(workspace, "chunks/v4-output.jsonl", outputChunk);
    string taskCrosswalkSha = Sha(Encoding.UTF8.GetBytes("synthetic task crosswalk"));
    string directComparisonSha = Sha(Encoding.UTF8.GetBytes("synthetic direct comparison"));
    byte[] witnessBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV4.TaskOutputWitnessSchema,
        Disposition = "unqualified-software-output-observation",
        BaseIndexSha256 = rawCaptureIndexSha.ToUpperInvariant(),
        BaseClosureSha256 = rawCaptureRootSha.ToUpperInvariant(),
        PrimaryNodeId = nodeId,
        PrimaryArgvSha256 = argvSha.ToUpperInvariant(),
        ResourceOutputStatus = "NotPresent",
        TaskCrosswalkSha256 = taskCrosswalkSha.ToUpperInvariant(),
        DirectBuildComparisonSha256 = directComparisonSha.ToUpperInvariant(),
        Outputs = outputRows.Select(x => new
        { Role = x.Role, Path = x.Path, Bytes = (long)x.Bytes.Length, Sha256 = Sha(x.Bytes).ToUpperInvariant() }).ToArray(),
        TaskExecution = "NotEstablished", ResponseConsumption = "NotEstablished",
        Provenance = "NotEstablished", Admission = "NotAdmitted"
    });
    string witnessSha = Sha(witnessBytes);
    byte[] outputIndex = JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = BridgeSegmentIndexImporterV4.Schema,
        Disposition = "unqualified-software-output-observation",
        BaseIndexSha256 = rawCaptureIndexSha.ToUpperInvariant(),
        BaseClosureSha256 = rawCaptureRootSha.ToUpperInvariant(),
        TaskOutputWitnessSha256 = witnessSha.ToUpperInvariant(),
        PrimaryNodeId = nodeId,
        PrimaryArgvSha256 = argvSha.ToUpperInvariant(),
        ResourceOutputStatus = "NotPresent",
        TaskCrosswalkSha256 = taskCrosswalkSha.ToUpperInvariant(),
        DirectBuildComparisonSha256 = directComparisonSha.ToUpperInvariant(),
        Chunks = new[] { new { Path = "chunks/v4-output.jsonl", Sha256 = Sha(outputChunk).ToUpperInvariant(), Bytes = outputChunk.Length, Rows = outputRows.Length } },
        ClosureSha256 = Sha(outputChunk).ToUpperInvariant(), TaskExecution = "NotEstablished",
        ResponseConsumption = "NotEstablished", Provenance = "NotEstablished", Admission = "NotAdmitted"
    });
    string outputIndexSha = Sha(outputIndex), outputClosureSha = Sha(outputChunk);
    byte[] outputProfile = JsonSerializer.SerializeToUtf8Bytes(new CscCapturedCompilerOutputProfileV4.Profile(
        CscCapturedCompilerOutputProfileV4.Schema, "candidate-only", "NotEstablished", "NotEstablished",
        "NotAdmitted", "NotRun", closureProfileSha, baseIndexSha, baseClosureSha, orderSha,
        outputIndexSha, outputClosureSha, witnessSha, rawCaptureIndexSha, rawCaptureRootSha,
        nodeId, argvSha, ["compiler-pe", "compiler-pdb", "compiler-refout"],
        outputRows.Select(x => new CscCapturedCompilerOutputProfileV4.OutputRow(
            x.Role, x.Path, x.Bytes.LongLength, Sha(x.Bytes).ToUpperInvariant())).ToArray(), "NotPresent",
        taskCrosswalkSha, directComparisonSha));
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
    "--bridge-v4-output-index", WritePinned(Path.Combine(root, "v4-output-index.json"), p.OutputIndex),
    "--bridge-v4-output-index-sha256", p.OutputIndexSha256,
    "--bridge-v4-output-closure-sha256", p.OutputClosureSha256,
    "--bridge-v4-task-output-witness", WritePinned(Path.Combine(root, "task-output-witness.json"), p.TaskWitness),
    "--bridge-v4-task-output-witness-sha256", p.TaskWitnessSha256,
    "--csc-captured-compiler-output-profile", WritePinned(Path.Combine(root, "csc-compiler-output-v4.json"), p.OutputProfile),
    "--csc-captured-compiler-output-profile-sha256", p.OutputProfileSha256,
    "--generated-source-order", WritePinned(Path.Combine(root, "generated-order.json"), p.GeneratedOrder),
    "--generated-source-order-sha256", p.GeneratedOrderSha256
];

static string WritePinned(string path, byte[] bytes)
{
    File.WriteAllBytes(path, bytes);
    return Path.GetFullPath(path);
}

static bool RunRealPinnedCurrentCoreProbe(string tempRoot,
    Action<bool, string> must,
    Func<string[], (int ExitCode, string Stdout, string Stderr)> runCli)
{
    string? repositoryRoot = FindRepositoryRoot(Directory.GetCurrentDirectory()) ??
        FindRepositoryRoot(AppContext.BaseDirectory);
    if (repositoryRoot is null)
    {
        Console.WriteLine("SKIP real current-Core V2/V4 probe: repository root not found.");
        return false;
    }

    string artifacts = Path.Combine(repositoryRoot, "artifacts", "processor-20261114");
    string stageSource = Path.Combine(artifacts, "csc-v4-current-core-stage-20261124", "staged");
    string outputBundle = Path.Combine(artifacts, "csc-output-supplement-v4-20261123", "bridge-output-capture");
    string replayOutputRoot = Path.Combine(artifacts, "csc-output-supplement-v4-20261123",
        "standalone-csc-replay-exact-rc2-host");
    string generatedOrder = Path.Combine(artifacts, "csc-v4-real-profile-20261124", "generated-source-order.json");
    string outputProfile = Path.Combine(artifacts, "csc-output-supplement-v4-20261123",
        "csc-captured-compiler-output-profile-v4-candidate.json");
    string[] requiredFiles =
    [
        Path.Combine(stageSource, "index.json"), Path.Combine(stageSource, "csc-closure-profile.json"),
        Path.Combine(outputBundle, "index.json"), Path.Combine(outputBundle, "task-output-witness.json"),
        generatedOrder, outputProfile, Path.Combine(replayOutputRoot, "standalone-csc-replay-receipt.json")
    ];
    if (requiredFiles.Any(path => !File.Exists(path)))
    {
        Console.WriteLine("SKIP real current-Core V2/V4 probe: pinned local evidence files are absent.");
        return false;
    }

    string probeRoot = Path.Combine(tempRoot, "real-current-core-v2-v4");
    string workspace = Path.Combine(probeRoot, "workspace");
    string sessions = Path.Combine(probeRoot, "sessions-must-not-exist");
    CopyDirectory(stageSource, workspace);

    using JsonDocument outputIndexDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(outputBundle, "index.json")));
    JsonElement outputIndexRoot = outputIndexDoc.RootElement;
    JsonElement chunk = outputIndexRoot.GetProperty("Chunks")[0];
    string chunkRelative = chunk.GetProperty("Path").GetString()!;
    WriteFile(workspace, chunkRelative, File.ReadAllBytes(Path.Combine(outputBundle, chunkRelative)));
    using JsonDocument receiptDoc = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(replayOutputRoot, "standalone-csc-replay-receipt.json")));
    foreach (JsonElement output in receiptDoc.RootElement.GetProperty("Outputs").EnumerateArray())
    {
        string relative = output.GetProperty("Path").GetString()!;
        string source = Path.Combine(replayOutputRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        WriteFile(workspace, relative, File.ReadAllBytes(source));
    }

    string indexPath = Path.Combine(workspace, "index.json");
    string closureProfilePath = Path.Combine(workspace, "csc-closure-profile.json");
    string outputIndexPath = Path.Combine(outputBundle, "index.json");
    string witnessPath = Path.Combine(outputBundle, "task-output-witness.json");
    string generatedOrderPath = generatedOrder;
    string outputProfilePath = outputProfile;
    string indexSha = Sha(File.ReadAllBytes(indexPath));
    string closureSha;
    using (JsonDocument baseIndexDoc = JsonDocument.Parse(File.ReadAllBytes(indexPath)))
        closureSha = baseIndexDoc.RootElement.GetProperty("ClosureSha256").GetString()!.ToLowerInvariant();
    string closureProfileSha = Sha(File.ReadAllBytes(closureProfilePath));
    string outputIndexSha = Sha(File.ReadAllBytes(outputIndexPath));
    string outputClosureSha;
    using (JsonDocument outputIndexRootDoc = JsonDocument.Parse(File.ReadAllBytes(outputIndexPath)))
        outputClosureSha = outputIndexRootDoc.RootElement.GetProperty("ClosureSha256").GetString()!.ToLowerInvariant();
    string witnessSha = Sha(File.ReadAllBytes(witnessPath));
    string generatedOrderSha = Sha(File.ReadAllBytes(generatedOrderPath));
    string outputProfileSha = Sha(File.ReadAllBytes(outputProfilePath));

    byte[] pinnedIndexBytes = File.ReadAllBytes(indexPath);
    byte[] pinnedClosureProfileBytes = File.ReadAllBytes(closureProfilePath);
    using (JsonDocument profileDoc = JsonDocument.Parse(pinnedClosureProfileBytes))
    {
        JsonElement[] primaryCommands = profileDoc.RootElement.GetProperty("Commands").EnumerateArray()
            .Where(command => command.GetProperty("ProjectRole").GetString() == "primary").ToArray();
        must(primaryCommands.Length == 1,
            "real pinned Csc profile has one explicitly scoped primary command");
        string primaryNodeId = primaryCommands[0].GetProperty("NodeId").GetString()!;
        CscCandidateInputResolverV1.Result frozenInputs = CscCandidateInputResolverV1.Resolve(new(
            workspace, pinnedIndexBytes, indexSha, closureSha, pinnedClosureProfileBytes,
            closureProfileSha, primaryNodeId));
        must(frozenInputs.Status == "CandidateOnly" && frozenInputs.Inputs.Length > 0 &&
            frozenInputs.Inputs.Select(input => input.TokenOrdinal).SequenceEqual(
                frozenInputs.Inputs.Select(input => input.TokenOrdinal).Order()) &&
            frozenInputs.Inputs.Any(input => input.TokenKind == "source") &&
            frozenInputs.Inputs.Any(input => input.TokenKind == "reference") &&
            frozenInputs.GeneratedWitnesses.Length > 0 && frozenInputs.Execution == "NotEstablished" &&
            frozenInputs.Provenance == "NotEstablished" && frozenInputs.Admission == "NotAdmitted",
            "real pinned primary Csc argv resolves ordered, rehashed bytes and separate generated witnesses as CandidateOnly");
        CscGeneratorProfileCrosswalkV1.Result profileCrosswalk = CscGeneratorProfileCrosswalkV1.Derive(frozenInputs);
        CscReemitProfileAuditV1.Result reemitProfileAudit = CscReemitProfileAuditV1.Audit(frozenInputs, profileCrosswalk);
        must(reemitProfileAudit.Status == CscReemitProfileAuditV1.AuditStatus.CandidateOnly &&
            reemitProfileAudit.Profile is { Execution: "NotRun", IndependentReplay: "NotRun",
                CompositionAuthorized: false, Admission: "NotAdmitted", Scope: "MappingOnly" },
            "real pinned Csc argv and inputs map to a non-authorizing re-emission profile only");
        Console.WriteLine("CSC_REEMIT_PROFILE_AUDIT " + JsonSerializer.Serialize(new
        {
            reemitProfileAudit.Status,
            diagnostics = reemitProfileAudit.Diagnostics.Select(diagnostic => diagnostic.Code),
            rejectedTokens = frozenInputs.CommandTokens.Where(token => reemitProfileAudit.Diagnostics.Any(
                    diagnostic => diagnostic.Code.EndsWith(":" + token.Ordinal, StringComparison.Ordinal)))
                .Select(token => new { token.Ordinal, token.Kind, token.Token, token.CoreRowOrdinal })
        }));
        byte[] crosswalkProfileBytes = CscGeneratorProfileCrosswalkV1.Serialize(profileCrosswalk.Profile!);
        Console.WriteLine("CSC_PROFILE_CROSSWALK " + JsonSerializer.Serialize(new
        {
            profileCrosswalk.Schema, profileCrosswalk.Status,
            profileSha256 = Sha(crosswalkProfileBytes),
            profile = profileCrosswalk.Profile,
            emitterOnlyOptions = profileCrosswalk.EmitterOnlyOptions,
            unmodeledOptions = profileCrosswalk.GeneratorRelevantUnmodeledOptions,
            diagnostics = profileCrosswalk.Diagnostics
        }));
        must(profileCrosswalk.Status == "CandidateProfileDerived" && profileCrosswalk.Profile is not null &&
            profileCrosswalk.Profile.Schema == "circuitweave.roslyn-generator-profile/v3" &&
            profileCrosswalk.Profile.AssemblyName == "HybridCPU_ISE" &&
            profileCrosswalk.Profile.Features.SequenceEqual(["InterceptorsNamespaces=;Microsoft.Extensions.Validation.Generated"]) &&
            profileCrosswalk.Profile.Defines.Length > 0 &&
            profileCrosswalk.EmitterOnlyOptions.Any(option => option.StartsWith("/debug", StringComparison.OrdinalIgnoreCase)),
            "real Csc profile crosswalk derives v3 assembly, defines and parse feature while inventories emitter options separately");
        byte[] derivedCompilerProfileBytes = crosswalkProfileBytes;
        RoslynSandboxBlob candidateCompilerProfile = new("profile/csc.json", derivedCompilerProfileBytes,
            Sha(derivedCompilerProfileBytes));
        var candidateLimits = new RoslynSandboxLimits(50_000, 100_000, 1L << 30, 64,
            30_000, 4096, 256L << 20, 16L << 20);
        RoslynGeneratorSandboxRequest stagedCandidateRequest = CscCandidateSandboxRequestFactoryV1.Create(
            frozenInputs, candidateCompilerProfile, new("roslyn", Sha("roslyn"u8)),
            new("runtime", Sha("runtime"u8)), new("driver", Sha("driver"u8)), candidateLimits);
        must(stagedCandidateRequest.Sources.Length == 1104 && stagedCandidateRequest.References.Length == 180 &&
            stagedCandidateRequest.Analyzers.Length == 10 && stagedCandidateRequest.AnalyzerConfigs.Length == 2 &&
            stagedCandidateRequest.EmbeddedFiles.Length == 3 &&
            stagedCandidateRequest.AnalyzerConfigs.Any(config => config.VirtualPath.EndsWith(".editorconfig", StringComparison.OrdinalIgnoreCase)) &&
            stagedCandidateRequest.Sources.Select(input => input.SandboxRelativePath).SequenceEqual(
                stagedCandidateRequest.Sources.Select(input => input.SandboxRelativePath).Order(StringComparer.Ordinal)),
            "real pinned primary rows and strict Csc-derived v3 profile map into request with 2 configs and 3 embedded files");
    }

    string[] args =
    [
        "pipeline", "qualified-candidate",
        "--request", Path.Combine(probeRoot, "not-read-request.json"), "--request-sha256", new string('0', 64),
        "--manifest", Path.Combine(probeRoot, "not-read-manifest.json"), "--approved-manifest-sha256", new string('0', 64),
        "--lock", Path.Combine(probeRoot, "not-read-lock.json"), "--lock-sha256", new string('0', 64),
        "--index", indexPath, "--index-sha256", indexSha, "--closure-sha256", closureSha,
        "--bridge-workspace", workspace, "--assembly-name", "HybridCPU_ISE",
        "--binding-id", "probe-only", "--sessions-root", sessions,
        "--csc-closure-profile", closureProfilePath, "--csc-closure-profile-sha256", closureProfileSha,
        "--bridge-v4-output-index", outputIndexPath, "--bridge-v4-output-index-sha256", outputIndexSha,
        "--bridge-v4-output-closure-sha256", outputClosureSha,
        "--bridge-v4-task-output-witness", witnessPath, "--bridge-v4-task-output-witness-sha256", witnessSha,
        "--csc-captured-compiler-output-profile", outputProfilePath,
        "--csc-captured-compiler-output-profile-sha256", outputProfileSha,
        "--generated-source-order", generatedOrderPath, "--generated-source-order-sha256", generatedOrderSha,
        "--timeout-seconds", "600"
    ];

    (int exitCode, string stdout, string stderr) = runCli(args);
    must(exitCode == 2 && stdout.Length > 0,
        "real pinned current-Core V2 stage plus replay-produced V4 outputs reaches candidate-only CLI report: " + stderr.Trim());
    using (JsonDocument audit = JsonDocument.Parse(stdout))
    {
        JsonElement result = audit.RootElement;
        must(result.GetProperty("schema").GetString() == "circuitweave.cwr3-v4-output-transport-audit/v1" &&
            result.GetProperty("status").GetString() == "CandidateOnly" &&
            result.GetProperty("cwr3Composition").GetString() == "NotRun" &&
            result.GetProperty("independentReplay").GetString() == "NotRun" &&
            result.GetProperty("execution").GetString() == "NotEstablished" &&
            result.GetProperty("provenance").GetString() == "NotEstablished" &&
            result.GetProperty("admission").GetString() == "NotAdmitted",
            "real pinned V4 report remains non-authoritative and stops before CWR3");
    }
    must(stderr.Contains("refused before CWR3 composition", StringComparison.Ordinal) &&
        !Directory.Exists(sessions) &&
        !Directory.EnumerateFiles(workspace, "stage-*.json", SearchOption.AllDirectories).Any(),
        "real pinned V4 probe refuses without creating session or stage artifacts");
    return true;
}

static string? FindRepositoryRoot(string start)
{
    DirectoryInfo? current = new(Path.GetFullPath(start));
    while (current is not null)
    {
        if (File.Exists(Path.Combine(current.FullName, "src", "CircuitWeave.Cli", "CircuitWeave.Cli.csproj")))
            return current.FullName;
        current = current.Parent;
    }
    return null;
}

static void CopyDirectory(string source, string destination)
{
    Directory.CreateDirectory(destination);
    foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
    foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        string target = Path.Combine(destination, Path.GetRelativePath(source, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
}

sealed record Package(byte[] BaseIndex, string BaseIndexSha256, string BaseClosureSha256,
    byte[] ClosureProfile, string ClosureProfileSha256, byte[] GeneratedOrder,
    string GeneratedOrderSha256, byte[] OutputIndex, string OutputIndexSha256,
    string OutputClosureSha256, byte[] TaskWitness, string TaskWitnessSha256,
    byte[] OutputProfile, string OutputProfileSha256, string Workspace, string Dummy);

